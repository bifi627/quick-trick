using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>Tickets and the upload queue, against a stand-in for our server.</summary>
public sealed class LeaderboardTests
{
    private string account;
    private DateTime now;
    private bool online;
    private int tickets, rules;
    private (long, string) answer;   // to an upload
    private Func<string> standings;  // the board as the server has it, null for no answer
    private Task wait;               // holds the answers to uploads back
    private List<string> asked;      // the bodies of the ticket requests
    private List<(string Id, string Body)> uploads;
    private Leaderboard board;

    [SetUp]
    public void SetUp()
    {
        account = Path.Combine(Application.temporaryCachePath, "test-account.json");
        File.Delete(account);
        now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        wait = Task.CompletedTask;
        online = true;
        tickets = 0;
        rules = GameConfig.RulesVersion;
        standings = null;
        answer = (200, "{\"score\":1,\"ranked\":true}");
        asked = new List<string>();
        uploads = new List<(string, string)>();
        Account.Current = new Account(account, Answer, () => now);
        board = NoNetwork.Runs("test", () => now);
    }

    [TearDown]
    public void TearDown()
    {
        File.Delete(account);
        Time.captureDeltaTime = 0f;
        RunLog.FilePath = null;
        Account.Current = NoNetwork.Offline();
        Leaderboard.Current = NoNetwork.Runs();
    }

    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token, string replaced)
    {
        if (!online) return (0L, (string)null);
        if (url.Contains("googleapis.com")) return (200L, "{\"idToken\":\"id\",\"refreshToken\":\"refresh\",\"expiresIn\":\"36000000\"}");
        if (method == "POST" && url.EndsWith("/v1/tickets"))
        {
            asked.Add(body);
            string name = Regex.Match(body, "\"board\":\"(.*?)\"").Groups[1].Value;
            return (200L, $"{{\"ticketId\":\"t{++tickets}\",\"board\":\"{name}\",\"mode\":\"endless\",\"challengeId\":\"\",\"seed\":{4000000000 + tickets},\"rulesVersion\":{rules}}}");
        }
        if (method == "PUT" && url.Contains("/v1/runs/"))
        {
            uploads.Add((url.Substring(url.LastIndexOf('/') + 1), body));
            await wait;
            return answer;
        }
        if (method == "GET" && url.EndsWith("/v1/boards/test")) return standings == null ? (503L, "") : (200L, standings());
        string player = url.EndsWith("/v1/player/name") ? Regex.Match(body, "\"name\":\"(.*)\"").Groups[1].Value : "Rider-4821";
        return (200L, $"{{\"name\":\"{player}\",\"tag\":1000}}");
    }

    private static Replay Sent(string body) =>
        Replay.Decode(Convert.FromBase64String(Regex.Match(body, "\"replay\":\"(.*?)\"").Groups[1].Value));

    private static int Waiting => Directory.Exists(Queue) ? Directory.GetFiles(Queue).Length : 0;
    private static string Queue => Path.Combine(NoNetwork.RunsFolder, "uploads");

    [Test]
    public async Task Each_run_gets_its_own_ticket_and_the_next_one_is_fetched_meanwhile()
    {
        await board.Sync();
        RunSetup first = board.NextRun();
        await board.Sync();
        RunSetup second = board.NextRun();

        Assert.That((first.TicketId, first.Seed), Is.EqualTo(("t1", 4000000001)));
        Assert.That((second.TicketId, second.Seed), Is.EqualTo(("t2", 4000000002)));
    }

    [Test]
    public async Task A_slow_upload_does_not_hold_up_the_next_ticket()
    {
        await board.Sync();
        var slow = new TaskCompletionSource<bool>();
        wait = slow.Task;
        board.Add(new Replay(board.NextRun()));
        Assert.That(board.NextRun().TicketId, Is.EqualTo("t2"));
        Assert.That(board.NextRun().TicketId, Is.EqualTo("t3"));
        slow.SetResult(true);
        await board.Sync();
        Assert.That((uploads.Count, Waiting), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task A_ticket_survives_a_restart_but_not_its_use_or_a_day()
    {
        await board.Sync();
        online = false;
        LogAssert.ignoreFailingMessages = true;
        Assert.That(Restart().NextRun().TicketId, Is.EqualTo("t1"));
        Assert.That(Restart().NextRun().TicketId, Is.Empty, "used");

        online = true;
        await (board = Restart()).Sync();
        online = false;
        now += TimeSpan.FromHours(23.5);
        Assert.That(board.NextRun().TicketId, Is.Empty, "too old to be uploaded in time");

        Leaderboard Restart() => new(NoNetwork.RunsFolder, "test", () => now);
    }

    [Test]
    public async Task An_app_with_older_rules_plays_without_tickets_and_knows_it_and_one_with_newer_rules_waits_for_the_server()
    {
        rules = GameConfig.RulesVersion - 1;
        await board.Sync();
        Assert.That(board.Outdated, Is.False, "the server is the old one");
        Assert.That(board.NextRun().TicketId, Is.Empty);

        await board.Sync();
        rules = GameConfig.RulesVersion + 1;
        await board.Sync();
        Assert.That(board.Outdated);
        Assert.That(board.NextRun().TicketId, Is.Empty);
    }

    [TestCase(true, false, "test")]
    [TestCase(false, true, "test")]
    [TestCase(false, false, "endless")]
    public async Task Test_runs_go_to_their_own_board(bool editor, bool testBuild, string expected)
    {
        board = NoNetwork.Runs(Leaderboard.BoardFor(editor, testBuild), () => now);
        await board.Sync();
        board.Add(new Replay(board.NextRun()));
        await board.Sync();

        Assert.That(asked, Is.Not.Empty.And.All.EqualTo($"{{\"board\":\"{expected}\"}}"));
        Assert.That(uploads.Single().Body, Does.Contain($"\"board\":\"{expected}\"").And.Contain($"\"version\":\"{Application.version}\""));
    }

    [Test]
    public async Task A_run_waits_for_the_connection_and_is_sent_under_the_same_id_until_the_server_has_it()
    {
        online = false;
        LogAssert.ignoreFailingMessages = true;
        board.Add(new Replay(new RunSetup { TicketId = "t9" }));
        await board.Sync();
        Assert.That((uploads.Count, Waiting), Is.EqualTo((0, 1)));

        online = true;
        board = new Leaderboard(NoNetwork.RunsFolder, "test", () => now); // the app was closed meanwhile
        foreach ((long, string) later in new[] { (503L, "busy"), (404L, "Application not found"), (200L, "<html>hotel</html>"), (429L, "") })
        {
            answer = later;
            await board.Sync();
            Assert.That(Waiting, Is.EqualTo(1), later.ToString());
        }
        answer = (200, "{\"score\":1,\"ranked\":true}");
        await board.Sync();
        await board.Sync();

        Assert.That(Waiting, Is.Zero);
        Assert.That(uploads.Count, Is.EqualTo(5));
        Assert.That(uploads.Distinct().Count(), Is.EqualTo(1));
        Assert.That(Guid.TryParse(uploads[0].Id, out _));
        Assert.That(Sent(uploads[0].Body).Setup.TicketId, Is.EqualTo("t9"));
    }

    [Test]
    public async Task A_refused_run_is_not_sent_again_and_does_not_hold_up_the_next([Values(400, 413, 422)] long status)
    {
        answer = (status, "{\"detail\":\"no\"}");
        LogAssert.Expect(LogType.Warning, new Regex("refused"));
        LogAssert.Expect(LogType.Warning, new Regex("refused"));
        board.Add(new Replay(new RunSetup()));
        board.Add(new Replay(new RunSetup()));
        await board.Sync();
        await board.Sync();
        Assert.That((uploads.Count, Waiting), Is.EqualTo((2, 0)));
    }

    /// <summary>A board as the server answers it: places with their scores, and the player's own place and run.</summary>
    private static string Standings(int mine, string run, params (int Place, int Score)[] rows) =>
        $"{{\"me\":{(mine == 0 ? "null" : $"{{\"place\":{mine},\"run\":\"{run}\"}}")},\"rows\":["
        + string.Join(",", rows.Select(r => $"{{\"place\":{r.Place},\"name\":\"P{r.Place}\",\"tag\":{1000 + r.Place},\"score\":{r.Score}}}")) + "]}";

    [Test]
    public async Task After_a_ranked_run_the_place_the_gap_and_a_new_best_are_told()
    {
        await board.Sync();
        var slow = new TaskCompletionSource<bool>();
        wait = slow.Task;
        standings = () => Standings(12, uploads[0].Id, (11, 5000), (12, 4700));
        board.Add(new Replay(board.NextRun()));
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(("last-sending", ((int, bool, int, int)?)null)));
        slow.SetResult(true);
        await board.Sync();
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(12, true, 11, 300))));

        // The next run is weaker: the place stays that of the best one.
        standings = () => Standings(2, uploads[0].Id, (1, 4700), (2, 4700));
        board.Add(new Replay(board.NextRun()));
        await board.Sync();
        Assert.That(uploads.Count, Is.EqualTo(2));
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(2, false, 1, 0))));

        standings = () => Standings(1, uploads[2].Id, (1, 9000), (2, 4700));
        board.Add(new Replay(board.NextRun()));
        await board.Sync();
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(1, true, 0, 0))));
    }

    [Test]
    public async Task A_run_that_does_not_count_says_why_and_still_shows_the_place()
    {
        LogAssert.ignoreFailingMessages = true;
        online = false;
        Assert.That(board.NextRunNotice, Is.EqualTo("next-offline"));
        board.Add(new Replay(board.NextRun()));
        await board.Sync();
        Assert.That(board.LastRunNotice, Is.EqualTo("last-offline"));

        online = true;
        standings = () => Standings(3, "an earlier run", (2, 900), (3, 800));
        await board.Sync();
        Assert.That(board.NextRunNotice, Is.EqualTo("next-ranked"));
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(("last-offline", ((int, bool, int, int)?)(3, false, 2, 100))));

        answer = (422, "{}");
        standings = () => Standings(0, null);
        board.Add(new Replay(board.NextRun()));
        await board.Sync();
        Assert.That((board.LastRunNotice, board.WithoutRankedRun), Is.EqualTo(("last-refused", true)));

        rules = GameConfig.RulesVersion + 1; // a run with an older ticket, sent after the server was updated
        board.NextRun();
        await board.Sync();
        Assert.That((board.LastRunNotice, board.WithoutRankedRun), Is.EqualTo(("last-outdated", true)));
    }

    [UnityTest]
    public IEnumerator The_list_shows_the_top_and_me_and_the_name_can_be_changed_in_the_settings()
    {
        LogAssert.ignoreFailingMessages = true;
        Leaderboard.Current = board;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        VisualElement list = ui.Q("board");
        var rows = ui.Q<ScrollView>("board-rows");

        yield return Press(ui.Q("endless"));
        yield return Press(ui.Q("board-open"));
        Assert.That(list.ClassListContains("show"));
        Assert.That((ui.Q<Label>("board-note").text, rows.childCount), Is.EqualTo(("No connection. Please try again.", 0)));
        yield return Press(ui.Q("board-close"));
        Assert.That(list.ClassListContains("show"), Is.False);

        standings = () => Standings(62, "x", Enumerable.Range(1, 50).Concat(Enumerable.Range(57, 11)).Select(i => (i, 1000 - i)).ToArray());
        yield return Press(ui.Q("board-open"));
        yield return null;
        yield return null;
        Assert.That(rows.childCount, Is.EqualTo(61));
        VisualElement mine = rows.Query(className: "me").ToList().Single();
        Assert.That(mine.Query<Label>().ToList().Select(l => l.text), Is.EqualTo(new[] { "62", "P62 #1062", "938" }));
        Assert.That(rows.Query(className: "after-gap").ToList().Single().Q<Label>().text, Is.EqualTo("57"));
        Assert.That(rows.contentViewport.worldBound.Contains(mine.worldBound.center), "scrolled to my line");

        yield return Press(ui.Q("board-close"));
        yield return Press(ui.Q("settings-open"));
        yield return Press(ui.Q("change-name"));
        Assert.That(ui.Q("name-prompt").ClassListContains("show"));
        ui.Q<TextField>("name-field").value = "Dennis";
        yield return Press(ui.Q("name-save"));
        Assert.That(ui.Q("name-prompt").ClassListContains("show"), Is.False);
        Assert.That(ui.Q("settings").ClassListContains("show"), "back in the settings");
        Assert.That(Account.Current.Player.name, Is.EqualTo("Dennis"));
    }

    [UnityTest]
    public IEnumerator A_ranked_run_that_loses_the_connection_ends_normally_and_is_uploaded_later()
    {
        LogAssert.ignoreFailingMessages = true;
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "leaderboard-test-runs.jsonl");
        File.Delete(RunLog.FilePath);
        Task fetched = board.Sync();
        while (!fetched.IsCompleted) yield return null;
        Leaderboard.Current = board;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        online = false;
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        Account.Current.SetOffered();
        yield return Press(ui.Q("endless"));
        Assert.That(ui.Q("ranked").ClassListContains("chosen"));
        yield return Press(ui.Q("play"));
        Assert.That(runner.Record.Seed, Is.EqualTo(4000000001), "the ticket's track");

        Time.captureDeltaTime = 0.1f; // the longest frame the game takes at once, so the fewest frames
        while (!runner.CanRestart) yield return null;
        Time.captureDeltaTime = 1f / 30f;
        Assert.That((RunLog.Runs.Count, Waiting, uploads.Count), Is.EqualTo((1, 1, 0)));
        yield return null;
        Assert.That(ui.Q<Label>("rank").text, Is.EqualTo("Not sent yet: your place comes with the connection"));
        Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Offline: not ranked"));
        Simulation first = runner.Sim;
        ui.Q<Button>("retry").SetEnabled(true);
        yield return Press(ui.Q("retry"));
        Assert.That(runner.Sim, Is.Not.SameAs(first), "retry works without a connection");

        runner.Paused = true; // the second run must not end: that sends what is waiting, too
        online = true;
        for (int i = 0; i < 5; i++) yield return null;
        Assert.That((runner.SyncSeconds, uploads.Count), Is.EqualTo((30f, 0)), "nothing else sends it, and the retry comes after half a minute");
        runner.SyncSeconds = 1f; // not waited for in real time
        float start = Time.unscaledTime;
        while (uploads.Count == 0 && Time.unscaledTime < start + 5f) yield return null;
        Assert.That(uploads, Is.Not.Empty, "sent by itself within the retry time");
        yield return null;
        Replay sent = uploads.Select(u => Sent(u.Body)).Single(r => r.Setup.TicketId == "t1");
        var (end, record) = sent.Play();
        Assert.That(end.State, Is.EqualTo(RiderState.Over));
        Assert.That(record.Score, Is.EqualTo(RunLog.Runs[0].Score));
    }

    [UnityTest]
    public IEnumerator An_outdated_app_says_so_and_a_fast_run_is_not_uploaded()
    {
        rules = GameConfig.RulesVersion + 1;
        Leaderboard.Current = board;
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "leaderboard-test-runs.jsonl");
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        runner.StartMetres = 3000f;
        runner.StartRun();
        while (!runner.CanRestart) yield return null;
        yield return null;
        Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Test: not ranked"));
        runner.StartMetres = 0f;
        yield return null;
        Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Update needed: not ranked"));
        Assert.That((uploads.Count, Waiting), Is.EqualTo((0, 0)));
    }

    [UnityTest]
    public IEnumerator Going_back_to_the_normal_start_speed_starts_a_new_run()
    {
        Leaderboard.Current = board;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        yield return null;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        runner.StartMetres = 3000f; // the last step of the menu's list; the next tap is 0
        runner.StartRun();
        Simulation fast = runner.Sim;
        yield return Press(ui.Q("speed-open"));
        yield return Press(ui.Q("speed-menu").Query<Button>().ToList().First(b => b.text.StartsWith("Start speed")));
        yield return Press(ui.Q("speed-close"));

        Assert.That(ui.Q("name-prompt").ClassListContains("show"), Is.False);
        Assert.That(runner.Sim, Is.Not.SameAs(fast));
        Assert.That((runner.Paused, runner.Counts), Is.EqualTo((false, true)));
    }

    private static IEnumerator Press(VisualElement button)
    {
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = button;
            button.SendEvent(submit);
        }
        yield return null;
        yield return null;
    }
}
