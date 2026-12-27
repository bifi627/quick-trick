using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;
using EventType = Game.Core.EventType;

/// <summary>
/// Shows score, multiplier, hearts, time and distance of the run, the goals of a challenge, a short word for each landing, where the
/// steering zone ends, and a challenge's prompt.
/// Reads the run after <see cref="GameRunner"/> has stepped it; never changes it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Hud : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("Seconds a pop-up word stays on screen.")]
    [SerializeField] private float popupSeconds = 0.9f;

    private Label score, multiplier, time, distance, popup, promptLine;
    private VisualElement hearts, goals, goalRows, prompt, finger;
    private Simulation shownRun;
    private float popupLeft;
    private IVisualElementScheduledItem unbumpScore, unbumpMultiplier, unbumpPopup;
    private int shownGrind;
    private int shownMultiplier;
    private float holdLeft; // seconds the current word is safe from the grind count

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        score = root.Q<Label>("score");
        multiplier = root.Q<Label>("multiplier");
        time = root.Q<Label>("time");
        distance = root.Q<Label>("distance");
        popup = root.Q<Label>("popup");
        goals = root.Q("goals");
        goalRows = root.Q("goal-rows");
        hearts = root.Q("hearts");
        prompt = root.Q("prompt");
        promptLine = root.Q<Label>("prompt-line");
        finger = root.Q("finger");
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
        multiplier.style.fontSize = 56 + 8 * sim.Multiplier;
        multiplier.style.color = TrickView.Steps[Mathf.Min(sim.Multiplier, TrickView.Steps.Length) - 1];
        if (sim.Multiplier > shownMultiplier) Bump(multiplier, ref unbumpMultiplier);
        time.text = $"{(int)sim.Time / 60}:{(int)sim.Time % 60:00}";
        distance.Say("metres", (int)sim.Distance);
        for (int i = 0; i < hearts.childCount; i++) hearts[i].EnableInClassList("lost", i >= sim.Hearts);

        bool allMet = true;
        for (int i = 0; i < goalRows.childCount; i++)
        {
            Goal goal = runner.Challenge.Rules.Goals[i];
            ShowCount(goalRows[i].Q<Label>(), goal, sim.GoalCounts[i]);
            allMet &= sim.GoalCounts[i] >= goal.Count;
        }
        goals.EnableInClassList("met", allMet && runner.Challenge != null && !double.IsInfinity(runner.Challenge.Rules.FinishAt));
        goals.EnableInClassList("hide", runner.Challenge == null);
        ShowPrompt();

        foreach (GameEvent e in sim.Events) Show(e);
        // Where the multiplier is taught, the landing or hit that changed it says so.
        if (sim.Multiplier != shownMultiplier && runner.Challenge?.TeachesMultiplier == true) popup.text += $"\nx{sim.Multiplier}"; // in the good or the bad colour of the word
        shownMultiplier = sim.Multiplier;
        if (sim.State == RiderState.Grind) ShowGrind((int)(sim.GrindPoints * sim.Multiplier));
        popupLeft -= Time.deltaTime;
        holdLeft -= Time.deltaTime;
        if (popupLeft <= 0) popup.RemoveFromClassList("show");
    }

    /// <summary>A coin has arrived.</summary>
    public void BumpScore()
    {
        Bump(score, ref unbumpScore);
    }

    /// <summary>One pulse. When they come faster than that it stays large, and does not flicker.</summary>
    private static void Bump(Label label, ref IVisualElementScheduledItem end)
    {
        label.AddToClassList("bump");
        end ??= label.schedule.Execute(() => label.RemoveFromClassList("bump"));
        end.ExecuteLater(90);
    }

    /// <summary>A goal with its progress: a plain count beside the icon of its kind, any other as a sentence.</summary>
    public static VisualElement GoalRow(Goal goal, int count)
    {
        var row = new VisualElement { pickingMode = PickingMode.Ignore };
        row.AddToClassList("line");
        if (goal.Sentence(count) == null) row.Add(Icon(goal.Kind.ToString()));
        var text = new Label { pickingMode = PickingMode.Ignore };
        ShowCount(text, goal, count);
        row.Add(text);
        return row;
    }

    private static void ShowCount(Label label, Goal goal, int count)
    {
        if (goal.Sentence(count) is Message sentence) label.Say(sentence);
        else label.text = $"{count} / {goal.Count}";
    }

    /// <summary>An icon to put beside a text. Hud.uss has a class for each, such as i-coins.</summary>
    public static VisualElement Icon(string name)
    {
        var icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("pic");
        icon.AddToClassList("i-" + name.ToLowerInvariant());
        return icon;
    }

    /// <summary>The line and a finger that makes the gesture, where the player has to make it.</summary>
    private void ShowPrompt()
    {
        bool shown = runner.Prompt != null && !runner.InMenu;
        prompt.EnableInClassList("show", shown);
        if (!shown) return;
        promptLine.Say(runner.Prompt.Text);
        Gesture gesture = runner.Prompt.Gesture;
        bool swipe = gesture != Gesture.Steer;
        prompt.EnableInClassList("swipe", swipe);
        prompt.EnableInClassList("vertical", gesture is Gesture.SwipeUp or Gesture.SwipeDown);
        // Marks all of the screen where the gesture can start: the steering zone, or everything above it.
        prompt.style.bottom = Length.Percent(swipe ? runner.SteerZone * 100f : 0f);
        prompt.style.height = Length.Percent((swipe ? 1f - runner.SteerZone : runner.SteerZone) * 100f);
        float time = Time.unscaledTime; // the game's own time stands still
        float there = 100f * Mathf.SmoothStep(0f, 1f, Mathf.Repeat(time, 1f)); // a swipe goes one way, again and again
        (float left, float top) = gesture switch
        {
            Gesture.SwipeUp => (50f, 100f - there),
            Gesture.SwipeDown => (50f, there),
            Gesture.SwipeLeft => (100f - there, 50f),
            Gesture.SwipeRight => (there, 50f),
            _ => (50f + 50f * Mathf.Sin(time * 3f), 50f),
        };
        finger.style.left = Length.Percent(left);
        finger.style.top = Length.Percent(top);
    }

    /// <summary>What the rails of the open combo are worth so far. Counts up while riding one; nothing is banked until the landing.</summary>
    private void ShowGrind(int points)
    {
        if (points == shownGrind || holdLeft > 0) return;
        Pop("pop-grind", null, points);
        shownGrind = points;
        holdLeft = 0;
    }

    private void NewRun(Simulation sim)
    {
        shownRun = sim;
        hearts.Clear();
        hearts.EnableInClassList("hide", runner.Challenge?.Rules.HeartLoss == false);
        for (int i = 0; i < sim.Hearts; i++)
        {
            var heart = new VisualElement { pickingMode = PickingMode.Ignore };
            heart.AddToClassList("heart");
            hearts.Add(heart);
        }
        goalRows.Clear();
        if (runner.Challenge != null)
            foreach (Goal goal in runner.Challenge.Rules.Goals) goalRows.Add(GoalRow(goal, 0));
        popupLeft = holdLeft = 0;
        shownMultiplier = sim.Multiplier;
    }

    private void Show(GameEvent e)
    {
        switch (e.Type)
        {
            // Coming down on a ramp near its lip lands and launches in one step: how the landing went matters more.
            case EventType.Launch when e.Quality == HitQuality.Perfect && !shownRun.Events.Exists(IsLanding): Pop("pop-perfect", "good"); break;
            case EventType.Trick: Pop(Name(e.Trick), null); Bump(popup, ref unbumpPopup); break; // a second trick in a row is seen to be a new one
            case EventType.Land when e.Score > 0: Pop("pop-clean", "good", e.Score); break;
            case EventType.Line: Pop("pop-line", "good", e.Score); break;
            case EventType.Sloppy: Pop("pop-sloppy", "bad"); break;
            case EventType.Bail: Pop("pop-bail", "bad"); break;
            case EventType.Crash: Pop("pop-crash", "bad"); break;
        }
    }

    private static bool IsLanding(GameEvent e) =>
        e.Type == EventType.Sloppy || e.Type == EventType.Bail || (e.Type == EventType.Land && e.Score > 0);

    private void Pop(string key, string tone, params object[] values)
    {
        popup.Say(key, values);
        popup.EnableInClassList("good", tone == "good");
        popup.EnableInClassList("bad", tone == "bad");
        popup.AddToClassList("show");
        popupLeft = popupSeconds;
        holdLeft = 0.4f;
    }

    private static string Name(Trick trick) => trick switch
    {
        Trick.Grab => "pop-grab",
        Trick.Flip => "pop-flip",
        _ => "pop-spin",
    };
}
