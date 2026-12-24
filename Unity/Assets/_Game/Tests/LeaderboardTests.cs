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

    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token)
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
        return (200L, "{\"name\":\"Rider-4821\",\"tag\":1000}");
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
        online = false;
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        Assert.That(runner.Record.Seed, Is.EqualTo(4000000001), "the ticket's track");

        while (!runner.CanRestart) yield return null;
        Assert.That((RunLog.Runs.Count, Waiting, uploads.Count), Is.EqualTo((1, 1, 0)));
        Simulation first = runner.Sim;
        Account.Current.SetNameAsked();
        ui.Q<Button>("retry").SetEnabled(true);
        yield return Press(ui.Q("retry"));
        Assert.That(runner.Sim, Is.Not.SameAs(first), "retry works without a connection");

        online = true;
        float start = Time.unscaledTime;
        while (uploads.Count == 0 && Time.unscaledTime < start + 35f) yield return null; // by itself, within the retry time
        yield return null;
        // The second run may be over by now and among them.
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
        Assert.That(ui.Q<Label>("why").text, Does.EndWith("\nUpdate to appear on the leaderboard"));
        Assert.That((uploads.Count, Waiting), Is.EqualTo((0, 0)));
    }

    [UnityTest]
    public IEnumerator Going_back_to_the_normal_start_speed_asks_for_the_name_before_the_run()
    {
        Leaderboard.Current = board;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        runner.StartMetres = 3000f; // the last step of the menu's list; the next tap is 0
        runner.StartRun();
        Simulation fast = runner.Sim;
        yield return Press(ui.Q("speed-open"));
        yield return Press(ui.Q("speed-menu").Query<Button>().ToList().First(b => b.text.StartsWith("Start speed")));
        yield return Press(ui.Q("speed-close"));

        Assert.That(ui.Q("name-prompt").ClassListContains("show"));
        Assert.That((runner.Sim, runner.Paused), Is.EqualTo((fast, true)), "the old run stands still under the prompt");
        yield return Press(ui.Q("name-keep"));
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
