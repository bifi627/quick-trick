using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;
using EventType = Game.Core.EventType;

/// <summary>
/// Shows score, multiplier, hearts, time and distance of the run, a short word for each landing, and where the steering zone ends.
/// Reads the run after <see cref="GameRunner"/> has stepped it; never changes it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Hud : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("Seconds a pop-up word stays on screen.")]
    [SerializeField] private float popupSeconds = 0.9f;

    private Label score, multiplier, time, distance, popup;
    private VisualElement hearts;
    private Simulation shownRun;
    private float popupLeft;
    private int shownGrind;
    private float holdLeft; // seconds the current word is safe from the grind count

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        score = root.Q<Label>("score");
        multiplier = root.Q<Label>("multiplier");
        time = root.Q<Label>("time");
        distance = root.Q<Label>("distance");
        popup = root.Q<Label>("popup");
        hearts = root.Q("hearts");
        root.Q("steer-line").style.bottom = Length.Percent(runner.SteerZone * 100f);
        shownRun = null;
    }

    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun) NewRun(sim);

        // Assigning the same text again costs nothing: UI Toolkit only redraws on a change.
        score.text = ((long)sim.Score).ToString();
        multiplier.text = "x" + sim.Multiplier;
        time.text = $"{(int)sim.Time / 60}:{(int)sim.Time % 60:00}";
        distance.text = $"{(int)sim.Distance} m";
        for (int i = 0; i < hearts.childCount; i++) hearts[i].EnableInClassList("lost", i >= sim.Hearts);

        foreach (GameEvent e in sim.Events) Show(e);
        if (sim.State == RiderState.Grind) ShowGrind((int)(sim.GrindPoints * sim.Multiplier));
        popupLeft -= Time.deltaTime;
        holdLeft -= Time.deltaTime;
        if (popupLeft <= 0) popup.RemoveFromClassList("show");
    }

    /// <summary>What the rails of the open combo are worth so far. Counts up while riding one; nothing is banked until the landing.</summary>
    private void ShowGrind(int points)
    {
        if (points == shownGrind || holdLeft > 0) return;
        Pop($"GRIND +{points}", null);
        shownGrind = points;
        holdLeft = 0;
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
        popupLeft = holdLeft = 0;
    }

    private void Show(GameEvent e)
    {
        switch (e.Type)
        {
            // Coming down on a ramp near its lip lands and launches in one step: how the landing went matters more.
            case EventType.Launch when e.Quality == HitQuality.Perfect && !shownRun.Events.Exists(IsLanding): Pop("PERFECT", "good"); break;
            case EventType.Trick: Pop(Name(e.Trick), null); break;
            case EventType.Land when e.Score > 0: Pop($"CLEAN +{e.Score}", "good"); break;
            case EventType.Line: Pop($"LINE +{e.Score}", "good"); break;
            case EventType.Sloppy: Pop("SLOPPY", "bad"); break;
            case EventType.Bail: Pop("BAIL", "bad"); break;
            case EventType.Crash: Pop("CRASH", "bad"); break;
        }
    }

    private static bool IsLanding(GameEvent e) =>
        e.Type == EventType.Sloppy || e.Type == EventType.Bail || (e.Type == EventType.Land && e.Score > 0);

    private void Pop(string text, string tone)
    {
        popup.text = text;
        popup.EnableInClassList("good", tone == "good");
        popup.EnableInClassList("bad", tone == "bad");
        popup.AddToClassList("show");
        popupLeft = popupSeconds;
        holdLeft = 0.4f;
    }

    private static string Name(Trick trick) => trick switch
    {
        Trick.Grab => "GRAB",
        Trick.Flip => "FLIP",
        _ => "SPIN",
    };
}
