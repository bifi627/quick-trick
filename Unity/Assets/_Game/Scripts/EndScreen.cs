using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The screen after a run: score, gap to the personal best, place on the leaderboard, what ended the run, the run's numbers, and the buttons.
/// After a challenge: whether it is done, what was missing, and the way on or back into it. After a daily run: its coins.</summary>
[RequireComponent(typeof(UIDocument))]
public sealed class EndScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;

    private VisualElement screen, stats, outcome, gap, place, placeUp, why, missing, questDone;
    private Label title, score, gapText, placeMine, placeNext, rank, noRank, next;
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
        place = root.Q("place");
        placeUp = root.Q("place-up");
        placeMine = root.Q<Label>("place-mine");
        placeNext = root.Q<Label>("place-next");
        rank = root.Q<Label>("rank");
        noRank = root.Q<Label>("no-rank");
        why = root.Q("why");
        missing = root.Q("missing");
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
        if (!runner.IsEndless) return;
        next.Say(runner.NextRunNotice);
        next.parent.EnableInClassList("hide", next.text == "");
        ShowPlace();
    }

    private void Retry()
    {
        if (runner.Daily != null && Leaderboard.Current.Daily?.Challenge == null) GetComponent<MenuPages>().Home(); // a new day that is not loaded yet: the page says so
        else if (runner.Challenge == null || !runner.Sim.Completed) runner.Restart();
        else if (Quests.After(runner.Challenge.Id) is Challenge following) runner.StartChallenge(following.Id);
        else if (runner.FinishedQuest?.Gates == Feature.Endless) GetComponent<MenuPages>().ToEndless();
        else GetComponent<MenuPages>().Home();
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
        outcome.EnableInClassList("i-check", done);
        outcome.EnableInClassList("hide", !best && !done);
        // ponytail: marks and medals are the next step of #114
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
