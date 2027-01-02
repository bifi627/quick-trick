using System;
using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;
using EventType = Game.Core.EventType;

/// <summary>
/// Shows score, multiplier, hearts and coins of the run, beside the rider what the open combo is worth and what its landing pays, the goals of a
/// challenge or the marks of a daily one, small signs for a perfect take-off, a finished line of coins and a lost heart, where the steering zone ends, and a challenge's prompt.
/// Reads the run after <see cref="GameRunner"/> has stepped it; never changes it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Hud : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("Seconds the sign beside the rider shows the result of a landing before it breaks, and the score's seconds to count its points.")]
    [SerializeField] private float landedSeconds = 0.55f, countSeconds = 0.3f;
    [Tooltip("Seconds the points of a line of coins are shown.")]
    [SerializeField] private float bonusSeconds = 0.9f;

    /// <summary>The points of a landing leave their place beside the rider. Whoever carries them calls <see cref="Arrive"/> with them at the score.</summary>
    public event Action<GameEvent> Paid;

    /// <summary>From here on each second of the clock shows and sounds.</summary>
    public const int LastSeconds = 10;

    private const float StartNoticeSeconds = 3f; // of the run

    private Label startNotice, score, multiplier, promptLine, lineBonus, clock, coinCount;
    private VisualElement hearts, goals, goalRows, prompt, finger, combo, coin, boost, steerLine, medalPop, bigMedals;
    private Sign sign;
    private Simulation shownRun;
    private float bonusLeft;
    private bool perfect; // the take-off of this jump
    private IVisualElementScheduledItem unbumpScore, unbumpMultiplier, unbumpCombo, unbumpCoin, unbumpClock, hideMedals;
    private string comboWord;
    private int shownMultiplier;
    private int coins; // that have arrived
    private float comboLeft; // seconds the result of the last landing stays
    private GameEvent? landed; // its points are still beside the rider
    private double waiting, counting; // points of the score that are not shown yet: not arrived, and arrived but not counted
    private double countSpeed; // points per second

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        startNotice = root.Q<Label>("start-notice");
        score = root.Q<Label>("score");
        multiplier = root.Q<Label>("multiplier");
        clock = root.Q<Label>("clock");
        coin = root.Q("coin");
        coinCount = root.Q<Label>("coin-count");
        combo = root.Q("combo");
        combo.Clear(); // enabled once more
        sign = new Sign(combo);
        boost = root.Q("boost");
        lineBonus = root.Q<Label>("line-bonus");
        goals = root.Q("goals");
        goalRows = root.Q("goal-rows");
        hearts = root.Q("hearts");
        prompt = root.Q("prompt");
        promptLine = root.Q<Label>("prompt-line");
        finger = root.Q("finger");
        medalPop = root.Q("medal-pop");
        bigMedals = medalPop[0];
        steerLine = root.Q("steer-line");
        steerLine.style.bottom = Length.Percent(runner.SteerZone * 100f);
        shownRun = null;
    }

    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun) NewRun(sim);

        // Assigning the same text again costs nothing: UI Toolkit only redraws on a change.
        multiplier.text = "x" + sim.Multiplier;
        multiplier.style.unityBackgroundImageTintColor = TrickView.Steps[Mathf.Min(sim.Multiplier, TrickView.Steps.Length) - 1];
        bool taught = runner.Challenge?.TeachesMultiplier == true;
        multiplier.EnableInClassList("taught", taught);
        if (sim.Multiplier > shownMultiplier || (taught && sim.Multiplier != shownMultiplier)) Bump(multiplier, ref unbumpMultiplier, taught ? 500 : 90);
        shownMultiplier = sim.Multiplier;
        for (int i = 0; i < hearts.childCount; i++) hearts[i].EnableInClassList("lost", i >= sim.Hearts);

        clock.EnableInClassList("hide", runner.SecondsLeft == null);
        if (runner.SecondsLeft is int left && clock.text != left.ToString())
        {
            clock.text = left.ToString();
            clock.EnableInClassList("last", left <= LastSeconds);
            if (left <= LastSeconds) Bump(clock, ref unbumpClock);
        }

        startNotice.Say(runner.StartNotice);
        startNotice.EnableInClassList("show", runner.StartNotice != null && sim.Time < StartNoticeSeconds);

        bool allMet = true;
        for (int i = 0; i < goalRows.childCount && runner.Challenge != null; i++)
        {
            Goal goal = runner.Challenge.Rules.Goals[i];
            ShowCount(goalRows[i].Q<Label>(), goal, sim.GoalCounts[i]);
            allMet &= sim.GoalCounts[i] >= goal.Count;
        }
        goals.EnableInClassList("met", allMet && runner.Challenge != null && !double.IsInfinity(runner.Challenge.Rules.FinishAt));
        if (runner.Daily != null) ShowMarks(sim.GoalCounts[0]);
        goals.EnableInClassList("all-marks", runner.MarksReached == 3);
        goals.EnableInClassList("hide", runner.IsEndless);
        coin.EnableInClassList("counts", runner.IsEndless); // a challenge about coins has them in its goal
        coinCount.text = coins.ToString();
        ShowPrompt();
        steerLine.EnableInClassList("steering", runner.Steering);

        foreach (GameEvent e in sim.Events) Show(e);
        ShowCombo(sim);
        counting = Math.Max(0, counting - countSpeed * Time.deltaTime);
        double points = runner.Daily?.IsTheScore == true ? sim.GoalCounts[0] : sim.Score;
        score.text = ((long)(points - waiting - counting)).ToString();
        lineBonus.EnableInClassList("show", (bonusLeft -= Time.deltaTime) > 0);
    }

    /// <summary>The result against the next mark, or alone after the last one, and a medal for each mark reached. A new one is shown large for a moment.</summary>
    private void ShowMarks(int result)
    {
        int reached = runner.MarksReached;
        for (int i = 0; i < 3; i++)
        {
            ShowMedal(goalRows[0][i], i < reached, false);
            ShowMedal(bigMedals[i], i < reached, false);
        }
        goalRows.Q<Label>().text = reached < 3 ? $"{result} / {runner.Daily.marks[reached]}" : result.ToString();
        if (!runner.NewMark) return;
        for (int i = 0; i < 3; i++) bigMedals[i].EnableInClassList("new", i == reached - 1);
        medalPop.AddToClassList("show");
        hideMedals ??= medalPop.schedule.Execute(() => medalPop.RemoveFromClassList("show"));
        hideMedals.ExecuteLater(1200);
    }

    /// <summary>A medal is dark until it is won, and pale while the server has not confirmed it.</summary>
    public static void ShowMedal(VisualElement medal, bool won, bool waits)
    {
        medal.EnableInClassList("won", won);
        medal.EnableInClassList("waits", waits);
    }

    /// <summary>The three marks of a daily challenge with their medals. After a finished run also what it was short of the next medal.</summary>
    /// <param name="into">An empty element, or one that this has filled before.</param>
    /// <param name="result">Of the run, or null.</param>
    public static void ShowMarks(VisualElement into, Daily daily, int? result = null)
    {
        for (int i = into.childCount; i < 3; i++)
        {
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("daily-mark");
            mark.Add(Medal());
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("line");
            line.Add(new VisualElement { pickingMode = PickingMode.Ignore });
            line.Add(new Label { pickingMode = PickingMode.Ignore });
            mark.Add(line);
            var behind = new Label { pickingMode = PickingMode.Ignore };
            behind.AddToClassList("behind");
            mark.Add(behind);
            into.Add(mark);
        }
        into.EnableInClassList("points", daily.ForPoints);
        bool next = result != null; // the first medal that is still missing
        for (int i = 0; i < 3; i++)
        {
            bool missing = !daily.Has(i) && !daily.Waits(i);
            ShowMedal(into[i][0], daily.Has(i), daily.Waits(i));
            into[i][1][0].ClearClassList(); // it may show another day now
            into[i][1][0].AddToClassList("pic");
            into[i][1][0].AddToClassList("i-" + daily.Icon);
            into[i].Q<Label>().text = daily.marks[i].ToString();
            into[i].Q<Label>(className: "behind").text = next && missing && result < daily.marks[i] ? "-" + (daily.marks[i] - result) : "";
            next &= !missing;
        }
    }

    public static VisualElement Medal()
    {
        VisualElement medal = Icon("medal");
        medal.AddToClassList("medal");
        return medal;
    }

    /// <summary>Counts up while tricks and rails run. The result of a landing stays for a moment, or until the next combo has something to show.</summary>
    private void ShowCombo(Simulation sim)
    {
        bool open = sim.State is RiderState.Air or RiderState.Grind && (sim.CurrentTrick != null || sim.ComboPoints > 0);
        if (open)
        {
            Pay();
            if (sim.State == RiderState.Grind) comboWord = "pop-grind";
            else if (sim.CurrentTrick is Trick trick) comboWord = Name(trick);
            sign.Show(comboWord, ((int)sim.ComboPoints).ToString(), null);
            comboLeft = 0;
        }
        else if (sign.Breaking)
        {
            sign.Step(Time.deltaTime);
            if (!sign.Breaking) Pay();
        }
        else if (comboLeft > 0 && (comboLeft -= Time.deltaTime) <= 0) sign.Break(gather: landed != null);
        bool shown = (open || comboLeft > 0 || sign.Breaking) && runner.Prompt == null; // a prompt needs its place
        combo.EnableInClassList("show", shown);
        perfect &= sim.State == RiderState.Air;
        boost.EnableInClassList("show", perfect && runner.Prompt == null);
        boost.EnableInClassList("corner", shown);
    }

    private void Pay()
    {
        if (landed is not GameEvent e) return;
        landed = null;
        Paid?.Invoke(e);
    }

    /// <summary>The points of a landing are at the score, which counts them.</summary>
    public void Arrive(int points)
    {
        waiting -= points;
        counting += points;
        countSpeed = counting / countSeconds;
        Bump(score, ref unbumpScore);
    }

    /// <summary>A coin has arrived.</summary>
    public void ArriveCoin()
    {
        coins++;
        Bump(coin, ref unbumpCoin);
    }

    /// <summary>Where things that fly to or from the HUD start and end: shares of the picture from the left and from below.</summary>
    public Vector2 ScoreAt => At(score);
    public Vector2 CoinAt => At(coin);
    public Vector2 ComboAt => At(combo);

    private static Vector2 At(VisualElement element)
    {
        Rect box = element.worldBound, all = element.panel.visualTree.worldBound;
        return new Vector2(box.center.x / all.width, 1f - box.center.y / all.height);
    }

    /// <summary>One pulse. When they come faster than that it stays large, and does not flicker.</summary>
    public static void Bump(VisualElement element, ref IVisualElementScheduledItem end, long milliseconds = 90)
    {
        element.AddToClassList("bump");
        end ??= element.schedule.Execute(() => element.RemoveFromClassList("bump"));
        end.ExecuteLater(milliseconds);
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
        if (runner.Daily != null)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("line");
            for (int i = 0; i < 3; i++) row.Add(Medal());
            row.Add(Icon(runner.Daily.Icon));
            row.Add(new Label { pickingMode = PickingMode.Ignore });
            goalRows.Add(row);
        }
        medalPop.RemoveFromClassList("show");
        bonusLeft = comboLeft = 0;
        perfect = false;
        sign.Hide();
        waiting = counting = coins = 0;
        landed = null;
        shownMultiplier = sim.Multiplier;
    }

    private void Show(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch: perfect = e.Quality == HitQuality.Perfect; break;
            case EventType.Trick: Bump(combo, ref unbumpCombo); break; // one more trick is done
            case EventType.Land when e.Score > 0:
                Pay(); // the one before, if it still waits
                landed = e;
                waiting += e.Score;
                Land("pop-clean", "+" + e.Score, "good");
                break;
            case EventType.Line when runner.Daily?.IsTheScore != true:
                lineBonus.text = "+" + e.Score;
                bonusLeft = bonusSeconds;
                Bump(coin, ref unbumpCoin);
                break;
            case EventType.Sloppy: Lose("pop-sloppy"); break;
            case EventType.Bail: Lose("pop-bail"); BreakHeart(); break;
            case EventType.Crash: BreakHeart(); break;
        }
    }

    /// <summary>The heart that was just lost falls out of its place in two halves.</summary>
    private void BreakHeart()
    {
        if (shownRun.Hearts >= hearts.childCount) return; // this run costs none
        var halves = new VisualElement { pickingMode = PickingMode.Ignore };
        halves.AddToClassList("heart-break");
        hearts[shownRun.Hearts].Add(halves);
        halves.schedule.Execute(() => halves.AddToClassList("fall")).ExecuteLater(20); // a transition needs a frame before it
        halves.schedule.Execute(halves.RemoveFromHierarchy).ExecuteLater(900);
    }

    private void Lose(string word)
    {
        string lost = comboLeft > 0 || sign.Breaking ? "0" : sign.Points; // the sign can still show the landing before, if the trick began just now
        Pay();
        Land(word, lost, "bad");
    }

    private void Land(string word, string points, string tone)
    {
        sign.Show(word, points, tone);
        Bump(combo, ref unbumpCombo);
        comboLeft = landedSeconds;
    }

    private static string Name(Trick trick) => trick switch
    {
        Trick.Grab => "pop-grab",
        Trick.Flip => "pop-flip",
        _ => "pop-spin",
    };
}
