using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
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
    private (long, string)? noTicket; // the answer to those who ask for one, if they get none
    private Func<string> standings;  // the board as the server has it, null for no answer
    private Func<string> daily;      // the same for today's challenge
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
        standings = daily = null;
        noTicket = null;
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
            if (noTicket is { } other) return other;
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
        if (method == "GET" && url.EndsWith("/v1/daily")) return daily == null ? (503L, "") : (200L, daily());
        string player = url.EndsWith("/v1/player/name") ? Regex.Match(body, "\"name\":\"(.*)\"").Groups[1].Value : "Rider-4821";
        return (200L, $"{{\"name\":\"{player}\",\"tag\":1000}}");
    }

    private static Replay Sent(string body) =>
        Replay.Decode(Convert.FromBase64String(Regex.Match(body, "\"replay\":\"(.*?)\"").Groups[1].Value));

    private static int Waiting => Directory.Exists(Queue) ? Directory.GetFiles(Queue).Length : 0;
    private static string Queue => Path.Combine(NoNetwork.RunsFolder, "uploads");

    /// <summary>The start of a run, as the game makes it: ranked if the server gives out a ticket.</summary>
    private async Task<RunSetup> NextRun() => await board.AskForTicket(CancellationToken.None) ?? new RunSetup();

    [Test]
    public async Task Each_run_gets_its_own_ticket_and_none_is_fetched_in_advance()
    {
        await board.Sync();
        Assert.That(asked, Is.Empty);
        RunSetup first = await NextRun();
        await board.Sync();
        Assert.That(asked.Count, Is.EqualTo(1));
        RunSetup second = await NextRun();

        Assert.That((first.TicketId, first.Seed), Is.EqualTo(("t1", 4000000001)));
        Assert.That((second.TicketId, second.Seed), Is.EqualTo(("t2", 4000000002)));
    }

    [Test]
    public async Task A_slow_upload_does_not_hold_up_the_next_ticket()
    {
        var slow = new TaskCompletionSource<bool>();
        wait = slow.Task;
        board.Add(new Replay(await NextRun()));
        Assert.That((await NextRun()).TicketId, Is.EqualTo("t2"));
        slow.SetResult(true);
        await board.Sync();
        Assert.That((uploads.Count, Waiting), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task A_ticket_that_an_older_version_fetched_in_advance_is_deleted()
    {
        string old = Path.Combine(NoNetwork.RunsFolder, "ticket.json");
        File.WriteAllText(old, $"{{\"ticketId\":\"old\",\"board\":\"test\",\"mode\":\"endless\",\"seed\":1,\"rulesVersion\":{rules},\"fetched\":{now.Ticks}}}");
        board = Reopened();
        Assert.That(File.Exists(old), Is.False);
        Assert.That((await NextRun()).TicketId, Is.EqualTo("t1"));
    }

    [Test]
    public async Task A_server_that_is_waking_up_is_asked_again_until_the_run_stops_waiting([Values(502, 503, 404)] long status)
    {
        noTicket = (status, "waking up");
        Task<RunSetup> waiting = board.AskForTicket(CancellationToken.None);
        while (asked.Count < 2) await Awaitable.NextFrameAsync();
        noTicket = null;
        Assert.That((await waiting).TicketId, Is.EqualTo("t1"));

        noTicket = (status, "waking up");
        var stop = new CancellationTokenSource();
        waiting = board.AskForTicket(stop.Token);
        stop.Cancel();
        int before = asked.Count;
        Assert.That((await waiting, asked.Count), Is.EqualTo(((RunSetup)null, before)));
    }

    [Test]
    public async Task Without_a_connection_or_after_any_other_answer_there_is_no_ticket_at_once([Values(0, 200, 400, 401, 429)] long status)
    {
        LogAssert.ignoreFailingMessages = true;
        noTicket = (status, "<html>hotel</html>");
        Task<RunSetup> answered = board.AskForTicket(CancellationToken.None);
        Assert.That((answered.IsCompleted, await answered), Is.EqualTo((true, (RunSetup)null)));
    }

    [Test]
    public async Task An_app_with_older_rules_plays_without_tickets_and_knows_it_and_one_with_newer_rules_waits_for_the_server()
    {
        rules = GameConfig.RulesVersion - 1;
        Assert.That((await NextRun()).TicketId, Is.Empty);
        Assert.That(board.Outdated, Is.False, "the server is the old one");

        rules = GameConfig.RulesVersion + 1;
        Assert.That((await NextRun()).TicketId, Is.Empty);
        Assert.That(board.Outdated);
        int before = asked.Count;
        await NextRun();
        Assert.That(asked.Count, Is.EqualTo(before), "no need to ask again");

        // The answer with the daily challenge says it too, before the first run.
        board = NoNetwork.Runs("test", () => now);
        daily = () => Day("2026-01-01", version: rules);
        Assert.That(board.Outdated, Is.False);
        await board.Sync();
        Assert.That(board.Outdated);
    }

    [TestCase(true, false, "test")]
    [TestCase(false, true, "test")]
    [TestCase(false, false, "endless")]
    public async Task Test_runs_go_to_their_own_board(bool editor, bool testBuild, string expected)
    {
        board = NoNetwork.Runs(Leaderboard.BoardFor(editor, testBuild), () => now);
        board.Add(new Replay(await NextRun()));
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

    /// <summary>A day's challenge as the server answers it, with the marks 40, 70 and 100.</summary>
    private static string Day(string day, string best = "null", int medals = 0, int total = 0, int? version = null, string kind = DailyChallenge.CoinHunt, string earlier = "") =>
        $"{{\"day\":\"{day}\",\"challengeId\":\"{kind}\",\"seed\":4000000000,\"marks\":[40,70,100],\"rulesVersion\":{version ?? GameConfig.RulesVersion},"
        + $"\"best\":{best},\"medals\":{medals},\"total\":{total},\"earlier\":[{earlier}]}}";

    private Leaderboard Reopened() => new(NoNetwork.RunsFolder, "test", () => now);

    [Test]
    public async Task Todays_challenge_is_loaded_once_and_played_without_a_connection_until_midnight()
    {
        LogAssert.ignoreFailingMessages = true;
        Assert.That((board.Daily, board.DailyNotice), Is.EqualTo(((DailyWeek)null, "daily-offline")));
        int asked = 0;
        daily = () => { asked++; return Day("2026-01-01", "57", 1, 37); };
        await board.Sync();
        await board.Sync();
        Assert.That(asked, Is.EqualTo(1));

        online = false;
        board = Reopened();
        Assert.That(board.Daily.Challenge.Marks, Is.EqualTo(new[] { 40, 70, 100 }));
        Assert.That((board.Daily.Challenge.Seed, board.DailyNotice), Is.EqualTo((4000000000, (string)null)));
        Assert.That((board.Daily.Best, board.Daily.total, board.Daily.Has(0), board.Daily.Has(1)), Is.EqualTo((57, 37, true, false)));

        now = new DateTime(2026, 1, 1, 23, 59, 59, DateTimeKind.Utc);
        Assert.That(board.Daily, Is.Not.Null);
        now += TimeSpan.FromSeconds(1);
        Assert.That(board.Daily, Is.Null);

        online = true;
        daily = () => Day("2026-01-02", total: 37);
        await board.Sync();
        Assert.That((board.Daily.day, board.Daily.Best, board.Daily.Has(0)), Is.EqualTo(("2026-01-02", 0, false)));
    }

    [Test]
    public async Task On_a_phone_with_a_wrong_date_the_servers_day_counts_while_there_is_a_connection()
    {
        daily = () => Day("2026-01-02");
        await board.Sync();
        Assert.That(board.Daily?.day, Is.EqualTo("2026-01-02"));
        now += TimeSpan.FromMinutes(2);
        Assert.That(board.Daily, Is.Null);
        await board.Sync();
        Assert.That(board.Daily?.day, Is.EqualTo("2026-01-02"));
    }

    [Test]
    public async Task A_challenge_that_this_version_cannot_play_shows_the_medals_and_asks_for_the_update([Values("newer rules", "tree-hug")] string what)
    {
        daily = () => what == "newer rules" ? Day("2026-01-01", total: 37, version: GameConfig.RulesVersion + 1) : Day("2026-01-01", total: 37, kind: what);
        await board.Sync();
        Assert.That((board.Daily.Challenge, board.Daily.total, board.DailyNotice), Is.EqualTo(((DailyChallenge)null, 37, "daily-outdated")));
    }

    [Test]
    public void A_challenge_loaded_before_the_app_was_updated_does_not_ask_for_an_update()
    {
        File.WriteAllText(Path.Combine(NoNetwork.RunsFolder, "daily.json"), Day("2026-01-01", version: GameConfig.RulesVersion - 1));
        Assert.That(Reopened().DailyNotice, Is.EqualTo("daily-offline"));
    }

    [Test]
    public async Task Medals_of_a_run_without_a_connection_wait_until_the_server_has_checked_it([Values] bool refused)
    {
        LogAssert.ignoreFailingMessages = true;
        daily = () => Day("2026-01-01", "45", 1, 10);
        await board.Sync();
        online = false;
        board.AddDaily(new Replay(board.Daily.Challenge.CreateSetup()), board.Daily, 75);
        board.AddDaily(new Replay(board.Daily.Challenge.CreateSetup()), board.Daily, 50);
        await board.Sync();
        board = Reopened();
        foreach (bool answered in new[] { false, true })
        {
            Assert.That((board.Daily.Has(0), board.Daily.Has(1), board.Daily.Waits(0), board.Daily.Waits(1), board.Daily.Waits(2)), Is.EqualTo((true, false, false, true, false)));
            Assert.That((board.Daily.Best, board.Daily.total, board.DailyNotice), Is.EqualTo((75, 10, "daily-waiting")), "not in the total yet");
            // Then the server answers, but takes no runs.
            online = true;
            answer = (429, "");
            if (!answered) await board.Sync();
        }

        answer = refused ? (422, "{}") : (200, "{\"score\":1,\"ranked\":false,\"medals\":2}");
        if (!refused) daily = () => Day("2026-01-01", "75", 2, 11);
        await board.Sync();
        Assert.That((board.Daily.Best, board.Daily.Has(1), board.Daily.Waits(1), board.Daily.total, board.DailyNotice), Is.EqualTo((refused ? 45 : 75, !refused, false, refused ? 10 : 11, (string)null)));
        Assert.That(uploads.Select(run => Regex.Match(run.Body, "\"day\":\"(.*?)\"").Groups[1].Value), Is.Not.Empty.And.All.EqualTo("2026-01-01"));
    }

    [Test]
    public async Task Medals_of_a_missed_day_wait_on_that_day_and_its_run_says_when_it_was_played()
    {
        LogAssert.ignoreFailingMessages = true;
        now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        daily = () => Day("2026-01-01", earlier: Day("2025-12-31", "45", 1));
        await board.Sync();
        online = false;
        board.AddDaily(new Replay(board.Daily.earlier[0].Challenge.CreateSetup()), board.Daily.earlier[0], 75, "2026-01-01");
        await board.Sync();
        board = Reopened();
        Assert.That((board.Daily.earlier[0].Waits(1), board.Daily.Waits(0), board.DailyNotice), Is.EqualTo((true, false, "daily-waiting")));

        online = true;
        daily = () => Day("2026-01-01", earlier: Day("2025-12-31", "75", 2));
        await board.Sync();
        Assert.That((board.Daily.earlier[0].Has(1), board.Daily.earlier[0].Waits(1), board.DailyNotice), Is.EqualTo((true, false, (string)null)));
        Assert.That(uploads.Last().Body, Does.Contain("\"day\":\"2025-12-31\"").And.Contain("\"playedOn\":\"2026-01-01\""));
    }

    [Test]
    public async Task After_midnight_a_run_that_was_not_sent_yet_waits_on_its_own_day()
    {
        LogAssert.ignoreFailingMessages = true;
        daily = () => Day("2026-01-01");
        await board.Sync();
        online = false;
        board.AddDaily(new Replay(board.Daily.Challenge.CreateSetup()), board.Daily, 75);
        await board.Sync();

        now = new DateTime(2026, 1, 2, 0, 0, 1, DateTimeKind.Utc);
        online = true;
        answer = (429, ""); // the server answers, but takes no runs
        daily = () => Day("2026-01-02", earlier: Day("2026-01-01"));
        await board.Sync();

        Assert.That((board.Daily.earlier[0].Waits(1), board.Daily.Waits(0), board.DailyNotice), Is.EqualTo((true, false, "daily-waiting")));
        Assert.That(uploads.Last().Body, Does.Contain("\"playedOn\":\"2026-01-01\""));
    }

    [Test]
    public async Task Only_a_daily_run_names_a_day_and_it_does_not_touch_what_is_told_about_the_last_endless_one()
    {
        daily = () => Day("2026-01-01");
        standings = () => Standings(3, "an earlier run", (2, 900), (3, 800));
        await board.Sync();
        board.Add(new Replay(await NextRun()), practice: true);
        await board.Sync();
        string told = board.LastRunNotice;
        board.AddDaily(new Replay(board.Daily.Challenge.CreateSetup()), board.Daily, 0);
        await board.Sync();
        Assert.That(uploads.Select(run => run.Body.Contains("\"day\"")), Is.EqualTo(new[] { false, true }), "the server refuses an empty one");
        Assert.That((board.LastRunNotice, board.LastRunPlace.Value.Place, board.Daily.Best), Is.EqualTo((told, 3, 0)));
        Assert.That(Sent(uploads[1].Body).Setup.Mode, Is.EqualTo(RunSetup.Daily));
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
        board.Add(new Replay(await NextRun()));
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(("last-sending", ((int, bool, int, int)?)null)));
        slow.SetResult(true);
        await board.Sync();
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(12, true, 11, 300))));

        // The next run is weaker: the place stays that of the best one.
        standings = () => Standings(2, uploads[0].Id, (1, 4700), (2, 4700));
        board.Add(new Replay(await NextRun()));
        await board.Sync();
        Assert.That(uploads.Count, Is.EqualTo(2));
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(2, false, 1, 0))));

        standings = () => Standings(1, uploads[2].Id, (1, 9000), (2, 4700));
        board.Add(new Replay(await NextRun()));
        await board.Sync();
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(((string)null, ((int, bool, int, int)?)(1, true, 0, 0))));
    }

    [Test]
    public async Task The_coins_of_a_ranked_run_wait_for_the_server_and_other_runs_earn_none()
    {
        LogAssert.ignoreFailingMessages = true;
        Assert.That(board.LastRunPaid, Is.Null, "no run yet");
        await board.Sync();
        var slow = new TaskCompletionSource<bool>();
        wait = slow.Task;
        answer = (200, "{\"score\":1,\"ranked\":true,\"balance\":1057}");
        board.Add(new Replay(await NextRun()));
        Assert.That((board.LastRunPaid, Account.Current.Balance), Is.EqualTo(((bool?)false, (int?)null)));
        slow.SetResult(true);
        await board.Sync();
        Assert.That((board.LastRunPaid, Account.Current.Balance), Is.EqualTo(((bool?)true, (int?)1057)));

        board.Add(new Replay(new RunSetup()), practice: true);
        await board.Sync();
        Assert.That(board.LastRunPaid, Is.Null, "practice, stored by the server too");

        answer = (422, "{\"balance\":5}");
        board.Add(new Replay(await NextRun()));
        await board.Sync();
        Assert.That((board.LastRunPaid, Account.Current.Balance), Is.EqualTo(((bool?)null, (int?)1057)), "refused");
    }

    [Test]
    public async Task A_run_that_does_not_count_says_why_and_still_shows_the_place()
    {
        LogAssert.ignoreFailingMessages = true;
        online = false;
        board.Add(new Replay(await NextRun()));
        await board.Sync();
        Assert.That(board.LastRunNotice, Is.EqualTo("last-offline"));

        online = true;
        standings = () => Standings(3, "an earlier run", (2, 900), (3, 800));
        await board.Sync();
        Assert.That((board.LastRunNotice, board.LastRunPlace), Is.EqualTo(("last-offline", ((int, bool, int, int)?)(3, false, 2, 100))));

        answer = (422, "{}");
        standings = () => Standings(0, null);
        board.Add(new Replay(await NextRun()));
        await board.Sync();
        Assert.That((board.LastRunNotice, board.WithoutRankedRun), Is.EqualTo(("last-refused", true)));

        rules = GameConfig.RulesVersion + 1; // a run with an older ticket, sent after the server was updated
        await NextRun();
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
        ui.Q<TextField>("name-field").value = "Rider";
        yield return Press(ui.Q("name-save"));
        Assert.That(ui.Q("name-prompt").ClassListContains("show"), Is.False);
        Assert.That(ui.Q("settings").ClassListContains("show"), "back in the settings");
        Assert.That(Account.Current.Player.name, Is.EqualTo("Rider"));
    }

    [UnityTest]
    public IEnumerator A_ranked_run_that_loses_the_connection_ends_normally_and_is_uploaded_later()
    {
        LogAssert.ignoreFailingMessages = true;
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "leaderboard-test-runs.jsonl");
        File.Delete(RunLog.FilePath);
        Leaderboard.Current = board;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        Account.Current.SetOffered();
        yield return Press(ui.Q("endless"));
        Assert.That(ui.Q("ranked").ClassListContains("chosen"));
        yield return Press(ui.Q("play"));
        Assert.That(runner.Record.Seed, Is.EqualTo(4000000001), "the ticket's track");
        online = false;

        Time.captureDeltaTime = 0.1f; // the longest frame the game takes at once, so the fewest frames
        while (!runner.CanRestart) yield return null;
        Time.captureDeltaTime = 1f / 30f;
        Assert.That((RunLog.Runs.Count, Waiting, uploads.Count), Is.EqualTo((1, 1, 0)));
        yield return null;
        Assert.That(ui.Q<Label>("rank").text, Is.EqualTo("Not sent yet: your place comes with the connection"));
        Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Ranked if connected"));
        Simulation first = runner.Sim;
        ui.Q<Button>("retry").SetEnabled(true);
        yield return Press(ui.Q("retry"));
        Assert.That((runner.Sim == first, runner.EarnsCoins, ui.Q<Label>("start-notice").text), Is.EqualTo((false, false, "No connection: not ranked")), "retry starts at once without a connection");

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
        Task answered = NextRun(); // the answer with the daily challenge says it too, see above
        while (!answered.IsCompleted) yield return null;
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
