using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The screen after a run: score, gap to the personal best, place on the leaderboard, what ended the run, the run's numbers, and the buttons.
/// After a challenge: whether it is done, what was missing, and the way on or back into it.</summary>
[RequireComponent(typeof(UIDocument))]
public sealed class EndScreen : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private NamePrompt namePrompt;

    private VisualElement screen, stats;
    private Label title, score, gap, rank, why, next, opened;
    private Button retry, home, share;
    private RunRecord shown;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        screen = root.Q("over");
        stats = root.Q("stats");
        title = root.Q<Label>("over-title");
        score = root.Q<Label>("final-score");
        gap = root.Q<Label>("gap");
        rank = root.Q<Label>("rank");
        why = root.Q<Label>("why");
        next = root.Q<Label>("next-run");
        opened = root.Q<Label>("quest-done");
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
        if (runner.Challenge != null) return;
        rank.text = runner.Counts ? Leaderboard.Current.LastRunNotice : ""; // the server's answer can come at any time
        next.text = "Next run - " + runner.NextRunNotice;
    }

    private void Retry()
    {
        if (runner.Challenge == null) namePrompt.Before(runner.NextIsRanked, runner.Restart);
        else if (!runner.Sim.Completed) runner.Restart();
        else if (Quests.After(runner.Challenge.Id) is Challenge following) runner.StartChallenge(following.Id);
        else if (runner.FinishedQuest?.Gates == Feature.Endless) GetComponent<MenuPages>().ToEndless();
        else GetComponent<MenuPages>().Home();
    }

    private void Fill(RunRecord run)
    {
        screen.EnableInClassList("challenge", runner.Challenge != null);
        opened.text = runner.FinishedQuest is not Quest quest ? "" : quest.Gates == Feature.Endless ? "ENDLESS IS OPEN" : "QUEST DONE";
        opened.EnableInClassList("hide", opened.text == "");
        retry.text = "RETRY";
        if (runner.Challenge != null)
        {
            FillChallenge(runner.Sim);
            return;
        }
        bool best = runner.Counts && run.Score > runner.BestBefore;
        title.text = best ? "NEW BEST" : runner.Counts ? "RUN OVER" : "TEST RUN";
        title.EnableInClassList("good", best);
        score.text = run.Score.ToString();
        gap.text = !runner.Counts ? "Not saved" : best ? "" : run.Score == runner.BestBefore ? "Level with your best" : $"{runner.BestBefore - run.Score} short of your best";
        why.text = run.EndedBy == "Bail" ? $"Bailed: the tricks needed {run.ShortBy:0.00} s more air" : $"Hit a {run.EndedBy.ToLowerInvariant()}";
        share.text = "SHARE";

        stats.Clear();
        Row("Distance", run.Metres + " m");
        Row("Time", run.Seconds + " s");
        Row("Points from combos", run.TrickPoints);
        Row("Points from coins", run.CoinPoints);
        Row("Tricks landed", run.TricksLanded);
        Row("Longest combo", run.LongestCombo);
        Row("Best combo", run.BestJump);
        Row("Rails ridden", run.Rails);
        Row("Perfect hits", $"{run.PerfectHits} of {run.Jumps}");
        Row("Clean / sloppy / bails", $"{run.Clean} / {run.Sloppy} / {run.Bails}");
        Row("Obstacles hit", run.Crashes);
    }

    private void FillChallenge(Simulation run)
    {
        title.text = run.Completed ? "DONE" : "NOT YET";
        title.EnableInClassList("good", run.Completed);
        why.text = run.Completed ? runner.Challenge.Name : (run.Hearts <= 0 ? "Out of hearts\n" : "") + "Only " + Hud.Goals(runner, onlyMissing: true, "\nand ");
        retry.text = run.Completed ? "CONTINUE" : "PLAY AGAIN";
    }

    private void Row(string name, object value)
    {
        var row = new VisualElement();
        row.AddToClassList("row");
        row.Add(new Label(name));
        row.Add(new Label(value.ToString()));
        stats.Add(row);
    }

    private void ShareRuns()
    {
        Share.Text(RunLog.Summary());
        if (Application.platform != RuntimePlatform.Android) share.text = "COPIED";
    }
}
