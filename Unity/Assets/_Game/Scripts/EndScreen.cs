using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The screen after a run: score, gap to the personal best, place on the leaderboard, what ended the run, the run's numbers, and the buttons.
/// After a challenge: whether it is done, what was missing, and the way on or back into it. After a daily run: its coins or points, the medals, and what the next
/// one still takes.</summary>
[RequireComponent(typeof(UIDocument))]
public sealed class EndScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;

    private VisualElement screen, stats, outcome, gap, earned, place, placeUp, why, missing, questDone, marks;
    private Label title, score, gapText, earnedText, placeMine, placeNext, rank, noRank, next;
    private Button retry, home, share;
    private RunRecord shown;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("over");
        stats = root.Q("stats");
        title = root.Q<Label>("over-title");
        score = root.Q<Label>("final-score");
        outcome = root.Q("outcome");
        gap = root.Q("gap");
        gapText = root.Q<Label>("gap-text");
        earned = root.Q("earned");
        earnedText = root.Q<Label>("earned-text");
        place = root.Q("place");
        placeUp = root.Q("place-up");
        placeMine = root.Q<Label>("place-mine");
        placeNext = root.Q<Label>("place-next");
        rank = root.Q<Label>("rank");
        noRank = root.Q<Label>("no-rank");
        why = root.Q("why");
        missing = root.Q("missing");
        marks = root.Q("over-marks");
        next = root.Q<Label>("next-run");
        questDone = root.Q("quest-done");
        retry = root.Q<Button>("retry");
        home = root.Q<Button>("home"); // MenuPages goes there
        share = root.Q<Button>("share");
        retry.clicked += Retry;
        share.clicked += ShareRuns;
        shown = null;
    }

    private void OnDisable()
    {
        retry.clicked -= Retry;
        share.clicked -= ShareRuns;
    }

    private void LateUpdate()
    {
        bool over = runner.Sim.State == RiderState.Over;
        screen.EnableInClassList("show", over);
        // All of them wait: a late steering tap must not leave the screen or open the share sheet either.
        retry.SetEnabled(runner.CanRestart);
        home.SetEnabled(runner.CanRestart);
        share.SetEnabled(runner.CanRestart);
        if (!over) return;
        if (shown != runner.Record) Fill(shown = runner.Record);
        if (runner.Daily != null) ShowMedals();
        if (!runner.IsEndless) return;
        next.Say(runner.NextRunNotice);
        next.parent.EnableInClassList("hide", next.text == "");
        ShowEarned();
        ShowPlace();
    }

    private void Retry()
    {
        if (runner.Daily != null && Leaderboard.Current.Daily?.FindOrToday(runner.DailyIsLate ? runner.Daily.day : null).Challenge == null) GetComponent<MenuPages>().Home(); // a new day that is not loaded yet: the page says so
        else if (runner.Challenge == null || !runner.Sim.Completed) runner.Restart();
        else if (Quests.After(runner.Challenge.Id) is Challenge following) runner.StartChallenge(following.Id);
        else if (runner.FinishedQuest?.Gates == Feature.Endless) GetComponent<MenuPages>().ToEndless();
        else GetComponent<MenuPages>().Home();
    }

    /// <summary>
    /// The day's medals, with this run's among them: they wait until the server has checked it, or are gone if it refused the run.
    /// Asked every frame, as the place on the leaderboard.
    /// </summary>
    private void ShowMedals()
    {
        Daily daily = runner.Daily;
        Daily known = Leaderboard.Current.Daily?.Find(daily.day); // the server's latest answer. In the next week there is none about this day any more
        daily = known ?? daily;
        int result = runner.Sim.GoalCounts[0], reached = daily.Reached(result);
        bool finished = runner.Sim.Completed;
        Hud.ShowMarks(marks, daily, finished ? result : null);
        rank.Say(!finished ? "daily-not-finished"
            : reached == 0 || daily.Has(reached - 1) ? null
            : !daily.Waits(reached - 1) ? "daily-refused"
            : known != null ? Leaderboard.Current.DailyNotice
            : Leaderboard.Current.Unsent ? "daily-waiting" : "last-stored");
        rank.EnableInClassList("hide", rank.text == "");
    }

    /// <summary>The coins that the player gets for this run: pale until the server has confirmed them, like medals, and gone if it refused the run.</summary>
    private void ShowEarned()
    {
        bool? paid = runner.Counts ? Leaderboard.Current.LastRunPaid : null;
        earned.EnableInClassList("hide", paid == null || runner.Record.Coins == 0);
        earned.EnableInClassList("waits", paid == false);
        earnedText.text = "+" + runner.Record.Coins;
    }

    /// <summary>The place on the leaderboard and what is missing to the next one. Asked every frame: the server's answer can come at any time.</summary>
    private void ShowPlace()
    {
        rank.Say(runner.Counts ? Leaderboard.Current.LastRunNotice : "not-saved");
        noRank.EnableInClassList("hide", !runner.Counts || !Leaderboard.Current.WithoutRankedRun);
        var standing = runner.Counts ? Leaderboard.Current.LastRunPlace : null;
        place.EnableInClassList("hide", standing == null);
        if (standing is not var (mine, isNew, ahead, behind)) return;
        placeMine.text = "#" + mine;
        placeMine.EnableInClassList("good", isNew);
        placeUp.EnableInClassList("hide", ahead == 0);
        placeNext.text = ahead == 0 ? "" : $"#{ahead}  {Behind(behind)}";
    }

    /// <summary>How far behind, such as "-120", or "=" when level.</summary>
    private static string Behind(int points) => points == 0 ? "=" : "-" + points;

    private void Fill(RunRecord run)
    {
        Challenge challenge = runner.Challenge;
        bool best = challenge == null && runner.Counts && run.Score > runner.BestBefore, done = challenge != null && runner.Sim.Completed;
        screen.EnableInClassList("challenge", challenge != null);
        outcome.EnableInClassList("i-trophy", best);
        foreach (string icon in new[] { "coins", "points", "flag" }) outcome.EnableInClassList("i-" + icon, runner.Daily?.Icon == icon);
        outcome.EnableInClassList("i-check", done);
        outcome.EnableInClassList("hide", !best && !done);
        rank.RemoveFromClassList("hide");
        Daily daily = runner.Daily;
        screen.EnableInClassList("daily", daily != null);
        title.Say(daily != null ? "daily-" + daily.challengeId : challenge != null || runner.Counts ? null : "test-run");
        title.EnableInClassList("hide", title.text == "");
        questDone.EnableInClassList("hide", runner.FinishedQuest == null);
        questDone.EnableInClassList("opens-endless", runner.FinishedQuest?.Gates == Feature.Endless);
        retry.EnableInClassList("i-retry", !done);
        retry.EnableInClassList("i-play", done);
        why.Clear();
        missing.Clear();
        if (challenge != null)
        {
            FillChallenge(runner.Sim);
            return;
        }
        score.text = (daily != null ? runner.Sim.GoalCounts[0] : run.Score).ToString();
        if (daily != null) FillDaily();
        gap.EnableInClassList("hide", best || !runner.Counts);
        gapText.text = best ? "" : Behind(runner.BestBefore - run.Score);
        if (run.EndedBy == "Bail") why.Add(Say("bailed", run.ShortBy));
        else if (run.EndedBy != "")
        {
            why.Add(Hud.Icon("heart-break"));
            why.Add(Hud.Icon(run.EndedBy)); // the name of an ObjectType, as the run log and the server store it
        }
        share.EnableInClassList("i-share", true);
        share.EnableInClassList("i-check", false);

        stats.Clear();
        Row("stat-distance", Say("metres", run.Metres));
        Row("stat-time", Say("seconds", run.Seconds));
        Row("stat-trick-points", run.TrickPoints);
        Row("stat-coin-points", run.CoinPoints);
        Row("stat-tricks", run.TricksLanded);
        Row("stat-longest-combo", run.LongestCombo);
        Row("stat-best-combo", run.BestJump);
        Row("stat-rails", run.Rails);
        Row("stat-perfect", $"{run.PerfectHits} / {run.Jumps}");
        Row("stat-landings", $"{run.Clean} / {run.Sloppy} / {run.Bails}");
        Row("stat-crashes", run.Crashes);
    }

    /// <summary>Each medal that this run has reached pops in, one after the other.</summary>
    private void FillDaily()
    {
        outcome.RemoveFromClassList("hide");
        ShowMedals();
        for (int i = 0; i < runner.MarksReached && runner.Sim.Completed; i++)
        {
            VisualElement medal = marks[i][0];
            medal.AddToClassList("small");
            medal.schedule.Execute(() => medal.RemoveFromClassList("small")).ExecuteLater(300 + 250 * i);
        }
    }

    private void FillChallenge(Simulation run)
    {
        if (run.Completed) why.Add(Say("challenge-" + runner.Challenge.Id));
        else if (run.Hearts <= 0) why.Add(Hud.Icon("heart-break"));
        for (int i = 0; i < run.GoalCounts.Count; i++)
        {
            Goal goal = runner.Challenge.Rules.Goals[i];
            if (run.GoalCounts[i] < goal.Count) missing.Add(Hud.GoalRow(goal, run.GoalCounts[i]));
        }
    }

    private static Label Say(string key, params object[] values)
    {
        var label = new Label();
        label.Say(key, values);
        return label;
    }

    private void Row(string key, object value) => Row(key, new Label(value.ToString()));

    private void Row(string key, Label value)
    {
        var row = new VisualElement();
        row.AddToClassList("row");
        row.Add(Say(key));
        row.Add(value);
        stats.Add(row);
    }

    private void ShareRuns()
    {
        if (Share.Text(RunLog.Summary())) return;
        share.EnableInClassList("i-share", false); // copied: nothing else shows it
        share.EnableInClassList("i-check", true);
    }
}
