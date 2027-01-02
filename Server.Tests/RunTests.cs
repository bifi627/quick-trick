using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AwesomeAssertions;
using Game.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Server.Tests;

/// <summary>Tickets and uploads. The runs are the committed replays of Game.Core.Tests, whose scores are written down in expected.txt.</summary>
public partial class ServerTests
{
    private const int RequestsPerHour = 20;
    private const int RefusedPerHour = 15;
    private const uint BotSeed = 1; // of bot-1.replay

    private readonly LogCapture _log = new();

    [TestCase("test")]
    [TestCase("endless")]
    public async Task A_run_with_a_ticket_is_ranked_on_the_tickets_board_with_the_servers_score(string board)
    {
        var client = Client(Token("ranked " + board));
        var ticket = await TicketFor(client, board);
        var replay = Bot(1, ticket);

        // The board of the upload does not count when there is a ticket.
        var (status, answer) = await Upload(client, Guid.NewGuid(), replay, board == "test" ? "endless" : "test");

        status.Should().Be(HttpStatusCode.OK, answer);
        var run = await RunOf(ticket);
        run.Should().BeEquivalentTo(new { Board = board, Ranked = true, GameConfig.RulesVersion, Platform = "Android" });
        run.Record.Should().BeEquivalentTo(new { Score = ExpectedScore(1), Metres = 5161, Seed = BotSeed, Version = "1.2.3", Tricks = "grab,spin,flip" },
            o => o.IncludingFields());
        run.Record.EndedBy.Should().NotBeEmpty();
        run.Replay.Should().Equal(replay.Encode());
        JsonSerializer.Deserialize<JsonElement>(answer).GetProperty("score").GetInt32().Should().Be(ExpectedScore(1));
        (await WithDb(db => db.Tickets.SingleAsync(t => t.Id == ticket))).UsedAt.Should().NotBeNull();
        _log.Warnings.Should().NotContain(w => w.Contains(run.Id.ToString()), "both computed the same end");
    }

    [Test]
    public async Task Tickets_have_different_seeds_and_the_current_rules()
    {
        var client = Client(Token("collector"));
        var tickets = new List<TicketView>();
        for (var i = 0; i < 5; i++)
            tickets.Add((await (await client.PostAsJsonAsync("/v1/tickets", new { board = "test" })).Content.ReadFromJsonAsync<TicketView>())!);

        tickets.Select(t => t.Seed).Should().OnlyHaveUniqueItems();
        tickets.Should().OnlyContain(t => t.Board == "test" && t.Mode == "endless" && t.ChallengeId == "" && t.RulesVersion == GameConfig.RulesVersion);
        (await client.PostAsJsonAsync("/v1/tickets", new { board = "other" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task A_player_gets_only_so_many_tickets_an_hour_and_others_are_not_affected()
    {
        var client = Client(Token("greedy"));
        for (var i = 0; i < RequestsPerHour; i++) await TicketFor(client, "test");

        (await client.PostAsJsonAsync("/v1/tickets", new { board = "test" })).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await client.PutAsync("/v1/player", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        await TicketFor(Client(Token("modest")), "test");
    }

    [TestCase("PUT", "/v1/player")]
    [TestCase("PUT", "/v1/player/name")]
    [TestCase("PUT", "/v1/player/quests")]
    [TestCase("PUT", "/v1/player/replaced")]
    [TestCase("DELETE", "/v1/player")]
    public async Task The_limit_is_for_every_request_about_the_player_too(string method, string path)
    {
        var client = Client(Token("restless " + method + path));
        for (var i = 0; i < RequestsPerHour; i++) (await Ask()).Should().NotBe(HttpStatusCode.TooManyRequests);

        (await Ask()).Should().Be(HttpStatusCode.TooManyRequests);

        async Task<HttpStatusCode> Ask() => (await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { name = "Rider" }) })).StatusCode;
    }

    [Test]
    public async Task A_run_without_a_ticket_is_stored_unranked_on_the_board_it_names()
    {
        var id = Guid.NewGuid();
        var (status, answer) = await Upload(Client(Token("offline")), id, Bot(1), "test");

        status.Should().Be(HttpStatusCode.OK, answer);
        var run = await WithDb(db => db.Runs.SingleAsync(r => r.Id == id));
        run.Should().BeEquivalentTo(new { Board = "test", Ranked = false, TicketId = (Guid?)null });
        run.Record.Score.Should().Be(ExpectedScore(1));
    }

    [TestCase("of another player", "The ticket is not one of this player.")]
    [TestCase("made up", "The ticket is not one of this player.")]
    [TestCase("used", "The ticket is used.")]
    [TestCase("expired", "The ticket is expired.")]
    [TestCase("too early", "The run is longer than the time since its ticket was given out.")]
    [TestCase("of old rules", "The ticket is for old rules.")]
    public async Task A_run_with_a_bad_ticket_is_refused(string flaw, string why)
    {
        var client = Client(Token("bad ticket"));
        var ticket = await TicketFor(flaw == "of another player" ? Client(Token("victim")) : client, "test");
        if (flaw == "used") (await Upload(client, Guid.NewGuid(), Bot(1, ticket))).Status.Should().Be(HttpStatusCode.OK);
        await WithDb(async db =>
        {
            var stored = db.Tickets.Where(t => t.Id == ticket);
            return flaw switch
            {
                "expired" => await stored.ExecuteUpdateAsync(set => set.SetProperty(t => t.IssuedAt, DateTime.UtcNow.AddHours(-24).AddMinutes(-1))),
                "too early" => await stored.ExecuteUpdateAsync(set => set.SetProperty(t => t.IssuedAt, DateTime.UtcNow.AddSeconds(-10))),
                "of old rules" => await stored.ExecuteUpdateAsync(set => set.SetProperty(t => t.RulesVersion, GameConfig.RulesVersion - 1)),
                _ => 0,
            };
        });

        await ShouldBeRefused(client, Bot(1, flaw == "made up" ? Guid.NewGuid() : ticket), why);
    }

    [Test]
    public async Task A_run_of_old_rules_is_refused_and_one_of_newer_rules_may_come_back()
    {
        var client = Client(Token("versions"));
        await ShouldBeRefused(client, Bot(1, change: r => r.Setup.RulesVersion--), "The run was played with old rules.");
        (await Upload(client, Guid.NewGuid(), Bot(1, change: r => r.Setup.RulesVersion++))).Status.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Test]
    public async Task A_changed_replay_is_refused_and_does_not_use_the_ticket()
    {
        var client = Client(Token("cheater"));
        var ticket = await TicketFor(client, "test");
        await ShouldBeRefused(client, Bot(1, ticket, r => r.Setup.Seed = 99), "The run was played with another seed than the ticket's.");

        // Inputs cut off or changed, with the ticket still unused afterwards.
        await ShouldBeRefused(client, Bot(1, ticket, r => r.Steering.RemoveRange(1000, r.Steering.Count - 1000)), "The replay is damaged."); // inputs after the end
        await ShouldBeRefused(client, Bot(1, ticket, r => Cut(r, 1000)), "The run does not end in game over.");
        await ShouldBeRefused(client, Bot(1, ticket, r => r.Setup.Mode = "daily"), "The run is of another mode.");
        await ShouldBeRefused(client, Bot(1, ticket, r => r.Setup.ChallengeId = "c"), "The run is of another mode.");
        (await WithDb(db => db.Tickets.SingleAsync(t => t.Id == ticket))).UsedAt.Should().BeNull("a refused run does not use the ticket");
    }

    [Test]
    public async Task A_run_with_changed_start_conditions_is_refused()
    {
        var client = Client(Token("fast"));
        await ShouldBeRefused(client, Bot(4), "The run did not start like a normal run."); // recorded with the start speed of 2,000 m
        await ShouldBeRefused(client, Bot(1, change: r => r.Setup.Tricks = "grab"), "The run did not start like a normal run.");
    }

    [Test]
    public async Task A_run_over_the_longest_time_is_refused_however_it_ends()
    {
        // Played, it would be a good run: the steps after game over change nothing.
        var replay = Bot(1, change: r => r.Steering.AddRange(new int[30 * 60 * 120 + 1 - r.Steering.Count]));
        await ShouldBeRefused(Client(Token("marathon")), replay, "The run is too long.");
    }

    [Test]
    public async Task What_comes_after_the_end_of_a_run_is_not_stored()
    {
        var client = Client(Token("padder"));
        var honest = Bot(1);
        int steps = honest.Steering.Count;
        var id = Guid.NewGuid();
        var padded = Bot(1, change: r =>
        {
            r.Inputs.Add(new ReplayInput(steps, InputKind.FingerDown)); // right after the last step
            r.Steering.AddRange(Enumerable.Range(0, 100_000).Select(i => i * 7919 % 127));
            r.Inputs.Add(new ReplayInput(steps + 50_000, InputKind.FingerDown));
        });

        var (status, answer) = await Upload(client, id, padded);

        status.Should().Be(HttpStatusCode.OK, answer);
        var run = await WithDb(db => db.Runs.SingleAsync(r => r.Id == id));
        run.Record.Score.Should().Be(ExpectedScore(1));
        var stored = Replay.Decode(run.Replay);
        stored.Steering.Should().Equal(honest.Steering);
        stored.Inputs.Should().Equal(honest.Inputs);
        stored.EndHash.Should().Be(honest.EndHash);

        // Behind the packed data, where nobody reads it.
        var behind = Guid.NewGuid();
        byte[] file = [.. honest.Encode(), .. new byte[1000]];
        (await client.PutAsJsonAsync($"/v1/runs/{behind}", new { board = "test", version = "1", platform = "x", replay = file })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDb(db => db.Runs.SingleAsync(r => r.Id == behind))).Replay.Should().Equal(honest.Encode());
    }

    [Test]
    public async Task A_player_can_store_only_so_much_within_a_day_and_others_are_not_affected()
    {
        var client = Client(Token("hoarder"));
        var full = Guid.NewGuid();
        (await Upload(client, full, Bot(1))).Status.Should().Be(HttpStatusCode.OK);
        await WithDb(db => db.Runs.Where(r => r.Id == full).ExecuteUpdateAsync(set => set.SetProperty(r => r.Replay, new byte[8 * 1024 * 1024])));
        var next = Guid.NewGuid();

        (await Upload(client, next, Bot(1))).Status.Should().Be(HttpStatusCode.TooManyRequests, "the app keeps the run and sends it again later");
        (await Upload(client, full, Bot(1))).Status.Should().Be(HttpStatusCode.OK, "it is stored already");
        (await Upload(Client(Token("frugal")), Guid.NewGuid(), Bot(1))).Status.Should().Be(HttpStatusCode.OK);

        await WithDb(db => db.Runs.Where(r => r.Id == full).ExecuteUpdateAsync(set => set.SetProperty(r => r.ReceivedAt, DateTime.UtcNow.AddHours(-25))));
        (await Upload(client, next, Bot(1))).Status.Should().Be(HttpStatusCode.OK);
    }

    [TestCase("oldest first")]
    [TestCase("newest first")]
    [TestCase("at the same moment")]
    public async Task Runs_on_tickets_taken_together_cannot_overlap(string order)
    {
        var client = Client(Token("parallel " + order));
        // Time for one and a half runs, so each of them alone would be fine.
        Guid[] tickets = [await TicketFrom(client, 1.5 * BotSeconds), await TicketFrom(client, 1.5 * BotSeconds - 1)];
        if (order == "newest first") Array.Reverse(tickets);

        var first = Upload(client, Guid.NewGuid(), Bot(1, tickets[0]));
        if (order != "at the same moment") (await first).Status.Should().Be(HttpStatusCode.OK);
        var second = Upload(client, Guid.NewGuid(), Bot(1, tickets[1]));
        var answers = await Task.WhenAll(first, second);

        answers.Select(a => a.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        answers.Single(a => a.Status != HttpStatusCode.OK).Body.Should().Contain("runs overlap");
        var left = await WithDb(db => db.Tickets.Where(t => tickets.Contains(t.Id)).SingleAsync(t => t.UsedAt == null));

        // Once there was time for both, the other one may come.
        await WithDb(db => db.Tickets.Where(t => tickets.Contains(t.Id)).ExecuteUpdateAsync(set => set.SetProperty(t => t.IssuedAt, t => t.IssuedAt.AddSeconds(-0.6 * BotSeconds))));
        (await Upload(client, Guid.NewGuid(), Bot(1, left.Id))).Status.Should().Be(HttpStatusCode.OK);
    }

    [TestCase(0, 1, 2)]
    [TestCase(2, 1, 0)]
    [TestCase(1, 2, 0)]
    public async Task Runs_played_one_after_another_are_accepted_in_any_order(params int[] order)
    {
        var client = Client(Token("busy " + string.Concat(order)));
        // Each ticket was fetched when its run started, with a second between two runs.
        var tickets = new List<Guid>();
        for (var i = 3; i > 0; i--) tickets.Add(await TicketFrom(client, i * (BotSeconds + 1)));

        foreach (var i in order)
        {
            var (status, body) = await Upload(client, Guid.NewGuid(), Bot(1, tickets[i]));
            status.Should().Be(HttpStatusCode.OK, body);
        }
    }

    [Test]
    public async Task A_player_gets_only_so_many_tickets_a_day_and_others_are_not_affected()
    {
        var client = Client(Token("seed shopper"));
        var first = await TicketFor(client, "test");
        await WithDb(async db =>
        {
            var player = (await db.Tickets.SingleAsync(t => t.Id == first)).PlayerId;
            db.Tickets.AddRange(Enumerable.Range(0, new RunLimits().TicketsPerDay - 2).Select(_ => new Ticket { PlayerId = player, Board = "endless", Seed = 1 }));
            return await db.SaveChangesAsync();
        });

        // One is left, for several that ask together.
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Ask()));
        answers.Should().ContainSingle(a => a == HttpStatusCode.OK);
        answers.Where(a => a != HttpStatusCode.OK).Should().OnlyContain(a => a == HttpStatusCode.TooManyRequests);
        await TicketFor(Client(Token("one-ticket player")), "test");

        await WithDb(async db =>
        {
            var player = (await db.Tickets.SingleAsync(t => t.Id == first)).PlayerId;
            return await db.Tickets.Where(t => t.PlayerId == player).ExecuteUpdateAsync(set => set.SetProperty(t => t.IssuedAt, t => t.IssuedAt.AddDays(-1)));
        });
        (await Ask()).Should().Be(HttpStatusCode.OK, "a day has passed");

        async Task<HttpStatusCode> Ask() => (await client.PostAsJsonAsync("/v1/tickets", new { board = "test" })).StatusCode;
    }

    [Test]
    public async Task After_many_refused_replays_a_player_has_to_wait_without_taking_a_slot()
    {
        var client = Client(Token("stubborn"));
        var stored = Guid.NewGuid();
        (await Upload(client, stored, Bot(1))).Status.Should().Be(HttpStatusCode.OK);
        for (var i = 0; i < RefusedPerHour; i++) await ShouldBeRefused(client, Bot(1, change: r => Cut(r, 1000)), "The run does not end in game over.");

        var slots = _server!.Services.GetRequiredService<ReplaySlots>();
        await slots.WaitAsync();
        await slots.WaitAsync();
        try
        {
            (await Upload(client, Guid.NewGuid(), Bot(1))).Status.Should().Be(HttpStatusCode.TooManyRequests, "it did not get as far as the slots, which are all taken");
            (await Upload(Client(Token("other")), Guid.NewGuid(), Bot(1))).Status.Should().Be(HttpStatusCode.ServiceUnavailable, "it waited for a slot");
        }
        finally { slots.Release(2); }
        (await Upload(client, stored, Bot(1))).Status.Should().Be(HttpStatusCode.OK, "it is stored already");
        (await Upload(Client(Token("other")), Guid.NewGuid(), Bot(1))).Status.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task A_request_over_the_size_limit_is_refused()
    {
        // The in-memory test server knows no size limit, so this needs the real one.
        await using var server = Factory();
        server.UseKestrel(0);
        server.StartServer();
        var client = server.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token("big"));

        (await Send(256 * 1024 + 1)).Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await Send(256 * 1024)).Should().Be(HttpStatusCode.UnprocessableEntity, "it was read, and is no replay");

        async Task<HttpStatusCode> Send(int bytes)
        {
            const string start = """{"board":"test","version":"1","platform":"x","replay":"AAAA"}""";
            using var body = new StringContent(start.PadRight(bytes), null, "application/json");
            return (await client.PutAsync($"/v1/runs/{Guid.NewGuid()}", body)).StatusCode;
        }
    }

    [Test]
    public async Task With_all_replay_slots_taken_an_upload_is_asked_to_try_again()
    {
        var client = Client(Token("queue"));
        var slots = _server!.Services.GetRequiredService<ReplaySlots>();
        var id = Guid.NewGuid();
        slots.CurrentCount.Should().Be(2);
        await slots.WaitAsync();
        await slots.WaitAsync();
        try { (await Upload(client, id, Bot(1))).Status.Should().Be(HttpStatusCode.ServiceUnavailable); }
        finally { slots.Release(2); }
        (await Upload(client, id, Bot(1))).Status.Should().Be(HttpStatusCode.OK);
        slots.CurrentCount.Should().Be(2, "every upload gives its slot back");
    }

    [Test]
    public async Task A_run_whose_end_hash_differs_is_stored_with_the_servers_score_and_logged()
    {
        var client = Client(Token("other processor"));
        var ticket = await TicketFor(client, "test");
        var replay = Bot(1, ticket, r => r.EndHash = 0xABC);

        (await Upload(client, Guid.NewGuid(), replay)).Status.Should().Be(HttpStatusCode.OK);

        var run = await RunOf(ticket);
        run.Ranked.Should().BeTrue();
        run.Record.Score.Should().Be(ExpectedScore(1));
        Replay.Decode(run.Replay).EndHash.Should().Be(0xABC);
        _log.Warnings.Should().ContainSingle(w => w.Contains(run.Id.ToString())).Which.Should().Contain("0000000000000abc").And.Contain("8ec944f060322748");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_run_that_ends_only_on_the_phone_is_refused_and_logged(bool phoneSawAnEnd)
    {
        var id = Guid.NewGuid();
        var replay = Bot(1, change: r => { Cut(r, 1000); if (!phoneSawAnEnd) r.EndHash = 0; });

        await ShouldBeRefused(Client(Token("drift")), replay, "The run does not end in game over.", id);

        _log.Warnings.Count(w => w.Contains(id.ToString())).Should().Be(phoneSawAnEnd ? 1 : 0, "an unfinished run is no mismatch");
        (await WithDb(db => db.Runs.AnyAsync(r => r.Id == id))).Should().BeFalse();
    }

    [Test]
    public async Task The_same_upload_twice_stores_one_run([Values] bool together)
    {
        var client = Client(Token("twice " + together));
        var ticket = await TicketFor(client, "test");
        var id = Guid.NewGuid();
        var first = Upload(client, id, Bot(1, ticket));
        if (!together) await first;
        var second = Upload(client, id, Bot(1, ticket));

        var answers = await Task.WhenAll(first, second);

        answers[0].Status.Should().Be(HttpStatusCode.OK, answers[0].Body);
        answers[1].Should().Be(answers[0]);
        (await WithDb(db => db.Runs.CountAsync(r => r.TicketId == ticket))).Should().Be(1);
        await ShouldBeRefused(Client(Token("thief")), Bot(1), "The run id is taken.", id);
    }

    [Test]
    public async Task Two_runs_with_one_ticket_at_the_same_time_store_one()
    {
        var client = Client(Token("double"));
        var ticket = await TicketFor(client, "test");

        var answers = await Task.WhenAll(Upload(client, Guid.NewGuid(), Bot(1, ticket)), Upload(client, Guid.NewGuid(), Bot(1, ticket)));

        answers.Select(a => a.Status).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        (await WithDb(db => db.Runs.CountAsync(r => r.TicketId == ticket))).Should().Be(1);
    }

    [Test]
    public async Task An_incomplete_or_damaged_upload_is_refused()
    {
        var client = Client(Token("broken"));
        var replay = Bot(1).Encode();
        (await Send(new { board = "test", version = "1", platform = "x" })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Send(new { board = "other", version = "1", platform = "x", replay })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Send(new { board = "test", version = "1\0", platform = "x", replay })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Send(new { board = "test", version = "1", platform = new string('x', 33), replay })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Send(new { board = "test", version = "1", platform = "x", replay = replay[..500] })).Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Send(new { board = "test", version = "1", platform = "x", replay = "not base64" })).Should().Be(HttpStatusCode.BadRequest);

        async Task<HttpStatusCode> Send(object body) => (await client.PutAsJsonAsync($"/v1/runs/{Guid.NewGuid()}", body)).StatusCode;
    }

    private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "Game.Core.Tests", "Replays");

    private static Replay Bot(int number, Guid? ticket = null, Action<Replay>? change = null)
    {
        var replay = Replay.Decode(File.ReadAllBytes(Path.Combine(Folder(), $"bot-{number}.replay")));
        replay.Setup.TicketId = ticket?.ToString() ?? "";
        change?.Invoke(replay);
        return replay;
    }

    private static void Cut(Replay replay, int steps)
    {
        replay.Steering.RemoveRange(steps, replay.Steering.Count - steps);
        replay.Inputs.RemoveAll(i => i.Step > steps);
    }

    private static int ExpectedScore(int number) => (int)double.Parse(
        File.ReadLines(Path.Combine(Folder(), "expected.txt")).Single(l => l.StartsWith($"bot-{number}.replay ")).Split(' ')[2], CultureInfo.InvariantCulture);

    /// <summary>A ticket as if given out ten minutes ago, for the track of bot-1.</summary>
    private async Task<Guid> TicketFor(HttpClient client, string board)
    {
        var answer = await client.PostAsJsonAsync("/v1/tickets", new { board });
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        var id = (await answer.Content.ReadFromJsonAsync<TicketView>())!.TicketId;
        await WithDb(db => db.Tickets.Where(t => t.Id == id).ExecuteUpdateAsync(set => set
            .SetProperty(t => t.Seed, BotSeed).SetProperty(t => t.IssuedAt, DateTime.UtcNow.AddMinutes(-10))));
        return id;
    }

    private static double BotSeconds => Bot(1).Steering.Count * Simulation.FixedStepSeconds;

    /// <summary>The same, as if given out that many seconds ago.</summary>
    private async Task<Guid> TicketFrom(HttpClient client, double secondsAgo)
    {
        var id = await TicketFor(client, "test");
        await WithDb(db => db.Tickets.Where(t => t.Id == id).ExecuteUpdateAsync(set => set.SetProperty(t => t.IssuedAt, DateTime.UtcNow.AddSeconds(-secondsAgo))));
        return id;
    }

    private static async Task<(HttpStatusCode Status, string Body)> Upload(HttpClient client, Guid id, Replay replay, string board = "test")
    {
        var answer = await client.PutAsJsonAsync($"/v1/runs/{id}", new { board, version = "1.2.3", platform = "Android", replay = replay.Encode() });
        return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
    }

    private async Task ShouldBeRefused(HttpClient client, Replay replay, string why, Guid? id = null)
    {
        var run = id ?? Guid.NewGuid();
        var (status, body) = await Upload(client, run, replay);
        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        JsonSerializer.Deserialize<JsonElement>(body).GetProperty("detail").GetString().Should().Be(why);
        if (id is null) (await WithDb(db => db.Runs.AnyAsync(r => r.Id == run))).Should().BeFalse();
    }

    private Task<Run> RunOf(Guid ticket) => WithDb(db => db.Runs.SingleAsync(r => r.TicketId == ticket));

    private async Task<T> WithDb<T>(Func<ServerDb, Task<T>> work)
    {
        await using var scope = _server!.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<ServerDb>());
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Warnings { get; } = new();
        public ConcurrentQueue<string> Infos { get; } = new();
        public ILogger CreateLogger(string category) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Information;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> format)
        {
            if (IsEnabled(level)) (level == LogLevel.Information ? Infos : Warnings).Enqueue(format(state, e));
        }
        public void Dispose() { }
    }
}
