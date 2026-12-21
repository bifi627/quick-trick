using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;
using EventType = Game.Core.EventType;

/// <summary>
/// Shows score, multiplier and hearts, a short word for each landing and the game over screen.
/// Reads the run after <see cref="GameRunner"/> has stepped it; never changes it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Hud : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("Seconds a pop-up word stays on screen.")]
    [SerializeField] private float popupSeconds = 0.9f;

    private Label score, multiplier, popup, finalScore, retry;
    private VisualElement hearts, over;
    private Simulation shownRun;
    private float popupLeft;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        score = root.Q<Label>("score");
        multiplier = root.Q<Label>("multiplier");
        popup = root.Q<Label>("popup");
        finalScore = root.Q<Label>("final-score");
        retry = root.Q<Label>("retry");
        hearts = root.Q("hearts");
        over = root.Q("over");
        shownRun = null;
    }

    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun) NewRun(sim);

        // Assigning the same text again costs nothing: UI Toolkit only redraws on a change.
        score.text = ((long)sim.Score).ToString();
        multiplier.text = "x" + sim.Multiplier;
        for (int i = 0; i < hearts.childCount; i++) hearts[i].EnableInClassList("lost", i >= sim.Hearts);

        foreach (GameEvent e in sim.Events) Show(e);
        popupLeft -= Time.deltaTime;
        if (popupLeft <= 0) popup.RemoveFromClassList("show");

        over.EnableInClassList("show", sim.State == RiderState.Over);
        retry.EnableInClassList("show", runner.CanRestart);
    }

    private void NewRun(Simulation sim)
    {
        shownRun = sim;
        hearts.Clear();
        for (int i = 0; i < sim.Hearts; i++)
        {
            var heart = new VisualElement { pickingMode = PickingMode.Ignore };
            heart.AddToClassList("heart");
            hearts.Add(heart);
        }
        popupLeft = 0;
    }

    private void Show(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch when e.Quality == HitQuality.Perfect: Pop("PERFECT", "good"); break;
            case EventType.Faster: Pop("FASTER", null); break;
            case EventType.Trick: Pop(Name(e.Trick), null); break;
            case EventType.Land when e.Count > 0: Pop($"CLEAN +{e.Score}", "good"); break;
            case EventType.Line: Pop($"LINE +{e.Score}", "good"); break;
            case EventType.Sloppy: Pop("SLOPPY", "bad"); break;
            case EventType.Bail: Pop("BAIL", "bad"); break;
            case EventType.Crash: Pop("CRASH", "bad"); break;
            case EventType.Over: finalScore.text = ((long)shownRun.Score).ToString(); break;
        }
    }

    private void Pop(string text, string tone)
    {
        popup.text = text;
        popup.EnableInClassList("good", tone == "good");
        popup.EnableInClassList("bad", tone == "bad");
        popup.AddToClassList("show");
        popupLeft = popupSeconds;
    }

    private static string Name(Trick trick) => trick switch
    {
        Trick.Grab => "GRAB",
        Trick.Flip => "FLIP",
        _ => "SPIN",
    };
}
