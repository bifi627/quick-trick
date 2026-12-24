using Game.Core;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The screen after a run: score, gap to the personal best, place on the leaderboard, what ended the run, the run's numbers, and the buttons.</summary>
[RequireComponent(typeof(UIDocument))]
public sealed class EndScreen : MonoBehaviour
{
    private const string SoundKey = "sound";

    [SerializeField] private GameRunner runner;
    [SerializeField] private NamePrompt namePrompt;

    private VisualElement screen, stats;
    private Label title, score, gap, rank, why, next;
    private Button retry, board, share, sound, version;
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
        retry = root.Q<Button>("retry");
        board = root.Q<Button>("board-open"); // BoardScreen opens the list
        share = root.Q<Button>("share");
        sound = root.Q<Button>("sound");
        version = root.Q<Button>("version");
        retry.clicked += Retry;
        share.clicked += ShareRuns;
        sound.clicked += ToggleSound;
        ApplySound();
        shown = null;
    }

    private void OnDisable()
    {
        retry.clicked -= Retry;
        share.clicked -= ShareRuns;
        sound.clicked -= ToggleSound;
    }

    private void LateUpdate()
    {
        bool over = runner.Sim.State == RiderState.Over;
        screen.EnableInClassList("show", over);
        // All of them wait: a late steering tap must not mute the game or open the share sheet either.
        retry.SetEnabled(runner.CanRestart);
        board.SetEnabled(runner.CanRestart);
        share.SetEnabled(runner.CanRestart);
        sound.SetEnabled(runner.CanRestart);
        if (!over) return;
        if (shown != runner.Record) Fill(shown = runner.Record);
        rank.text = runner.Counts ? Leaderboard.Current.LastRunNotice : ""; // the server's answer can come at any time
        next.text = "Next run - " + (runner.StartMetres > 0f ? "test: not ranked" : Leaderboard.Current.NextRunNotice);
    }

    private void Retry() => namePrompt.Before(runner.Restart);

    private void Fill(RunRecord run)
    {
        // The player only once the server has named them in this session, so a tester can see that it did.
        version.text = "Version " + Application.version + (Account.Current.Player is Player player ? " - " + player : "");
        bool best = runner.Counts && run.Score > runner.BestBefore;
        title.text = best ? "NEW BEST" : runner.Counts ? "RUN OVER" : "TEST RUN";
        title.EnableInClassList("good", best);
        score.text = run.Score.ToString();
        gap.text = !runner.Counts ? "Not saved" : best ? "" : run.Score == runner.BestBefore ? "Level with your best" : $"{runner.BestBefore - run.Score} short of your best";
        why.text = run.EndedBy == "Bail" ? $"Bailed: the tricks needed {run.ShortBy:0.00} s more air" : $"Hit a {run.EndedBy.ToLowerInvariant()}";
        share.text = "SHARE RESULTS";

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

    private void ToggleSound()
    {
        PlayerPrefs.SetInt(SoundKey, 1 - PlayerPrefs.GetInt(SoundKey, 1));
        PlayerPrefs.Save();
        ApplySound();
    }

    private void ApplySound()
    {
        bool on = PlayerPrefs.GetInt(SoundKey, 1) == 1;
        AudioListener.volume = on ? 1f : 0f;
        sound.text = on ? "SOUND ON" : "SOUND OFF";
    }
}
