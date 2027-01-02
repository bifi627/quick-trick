using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Game.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Server.Tests;

/// <summary>The daily challenge: its days, the check of its runs, and medals (docs/server.md, "Daily challenge").</summary>
public partial class ServerTests
{
    private const uint HuntSeed = 1; // on this track there is a ride of each kind in Hunts
    private static readonly DailyChallenge Hunt = CoinHunt.Make(HuntSeed)!;
    private static readonly Lazy<(Replay Bot, Replay TwoMedals, Replay GameOver)> Hunts = new(FindHunts);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [TestCase("2026-12-29T23:59:59.9", false)]
    [TestCase("2026-12-30T00:00:00", true)]
    [TestCase("2026-12-31T23:59:59.9", true)] // 24 hours after the end
    [TestCase("2027-01-01T00:00:00", false)]
    public void A_day_takes_runs_from_its_start_until_24_hours_after_its_end(string now, bool open) =>
        DailyEndpoints.IsOpen(new DateOnly(2026, 12, 30), DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(open);

    // 30 December 2026 is a Wednesday.
    [TestCase("2026-12-30", "2026-12-30", "2026-12-30T12:00", true)]
    [TestCase("2026-12-28", "2026-12-30", "2026-12-30T12:00", true)]  // Monday's, missed
    [TestCase("2026-12-28", "2027-01-03", "2027-01-04T23:59", true)]  // on Sunday, offline
    [TestCase("2026-12-28", "2027-01-03", "2027-01-05T00:00", false)] // too late to arrive
    [TestCase("2026-12-28", "2027-01-04", "2027-01-04T12:00", false)] // the next week
    [TestCase("2026-12-27", "2026-12-28", "2026-12-28T12:00", false)] // the week before
    [TestCase("2026-12-31", "2026-12-30", "2026-12-30T12:00", false)] // not begun
    [TestCase("2026-12-30", "2026-12-31", "2026-12-30T12:00", false)] // played in the future
    public void A_missed_day_can_be_played_until_its_week_is_over(string day, string played, string now, bool taken) =>
        DailyEndpoints.TakesRun(DateOnly.Parse(day), DateOnly.Parse(played), DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(taken);

    [TestCase(0)]
    [TestCase(1, 0)]
    [TestCase(1, -1)]          // today can still be won
    [TestCase(0, -2, -3)]      // yesterday was missed
    [TestCase(3, 0, -1, -2, -4)]
    [TestCase(8, -1, -2, -3, -4, -5, -6, -7, -8)] // longer than a week
    public void The_streak_is_the_days_in_a_row_up_to_today_or_yesterday(int streak, params int[] won) =>
        DailyEndpoints.Streak(won.Select(Today.AddDays).ToHashSet(), Today).Should().Be(streak);

    [Test]
    public void The_three_kinds_take_turns() => // seed 7 is good for all three
        Enumerable.Range(0, 4).Select(i => DailyEndpoints.Make(new DateOnly(2026, 12, 31).AddDays(i), 7)!.Id).Should().Equal("coin-hunt", "trick-jam", "one-heart", "coin-hunt");

    [Test]
    public async Task The_earlier_days_of_the_week_are_given_out_with_what_the_player_won()
    {
        await SetHunts();
        var client = Client(Token("weekly"));
        await Hunted(client, Hunts.Value.TwoMedals, Today.AddDays(-1));

        var view = await Daily(client);

        int before = ((int)Today.DayOfWeek + 6) % 7; // days since Monday
        view.Earlier.Select(d => d.Day).Should().Equal(Enumerable.Range(1, before).Select(i => Today.AddDays(-i)).Reverse());
        view.Earlier.Should().OnlyContain(d => d.Marks.Length == 3);
        if (before == 0) return; // on a Monday, yesterday is in the week before
        view.Earlier[^1].Should().BeEquivalentTo(new { ChallengeId = "coin-hunt", Seed = HuntSeed, Best = Hunts.Value.TwoMedals.Play().End.GoalCounts[0], Medals = 2 });
        view.Earlier.SkipLast(1).Should().OnlyContain(d => d.Medals == 0 && d.Best == null && d.ChallengeId == DailyEndpoints.Make(d.Day, d.Seed)!.Id);
    }

    [Test]
    public async Task A_late_medal_counts_for_the_total_and_not_for_the_streak()
    {
        await SetHunts();
        await SetDay(Today.AddDays(-2), HuntSeed, [.. Hunt.Marks]);
        // The day before the one it was played on, both in the same week. On a Monday, the run was played yesterday.
        var played = Today.DayOfWeek == DayOfWeek.Monday ? Today.AddDays(-1) : Today;
        var missed = played.AddDays(-1);
        var client = Client(Token("late medals"));

        (await Hunted(client, Hunts.Value.TwoMedals, missed, played)).Should().Be(2);
        (await Won()).Should().Be((2, 0));

        await Hunted(client, Hunts.Value.TwoMedals, played, played);
        (await Won()).Should().Be((4, 1), "the day itself was won, the one before only late");

        async Task<(int, int)> Won() { var view = await Daily(client); return (view.Total, view.Streak); }
    }

    [Test]
    public async Task A_phone_whose_clock_is_ahead_loses_nothing()
    {
        await SetHunts();
        var client = Client(Token("fast clock"));

        (await Hunted(client, Hunts.Value.TwoMedals, Today, Today.AddDays(1))).Should().Be(2);

        (await Daily(client)).Streak.Should().Be(1, "it was played today");
    }

    [Test]
    public async Task An_offline_run_sent_after_midnight_keeps_the_streak()
    {
        await SetHunts();
        var client = Client(Token("streak"));
        await Hunted(client, Hunts.Value.TwoMedals, Today);
        (await Daily(client)).Streak.Should().Be(1);

        await Hunted(client, Hunts.Value.TwoMedals, Today.AddDays(-1), Today.AddDays(-1));

        (await Daily(client)).Streak.Should().Be(2);
    }

    [Test]
    public async Task All_players_get_the_same_challenge_also_when_they_ask_together_first()
    {
        await RemoveDays();
        _log.Infos.Clear();
        var views = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Daily(Client(Token("early " + i)))));

        DailyView first = views[0];
        views.Should().AllBeEquivalentTo(first);
        var made = DailyEndpoints.Make(Today, first.Seed)!;
        first.Should().BeEquivalentTo(new { Day = Today, ChallengeId = made.Id, GameConfig.RulesVersion, Best = (int?)null, Medals = 0, Total = 0 });
        first.Marks.Should().Equal(made.Marks, "they were made for this very track");
        (await Daily(Client(Token("late")))).Should().BeEquivalentTo(first);
        (await WithDb(db => db.Days.CountAsync())).Should().Be(first.Earlier.Length + 1, "each day of the week has one");
        _log.Infos.Count(l => l.StartsWith("Making the daily challenge")).Should().Be(first.Earlier.Length + 1, "making one is expensive, so nobody makes one that somebody else is making");
    }

    [Test]
    public async Task A_day_written_in_advance_is_served_and_one_that_makes_no_sense_cannot_be_written()
    {
        await RemoveDays();
        await SetDay(Today, 42, 10, 20, 30);
        var view = await Daily(Client(Token("replaced day")));
        view.Should().BeEquivalentTo(new { Seed = 42u, Marks = new[] { 10, 20, 30 } });

        foreach (int[] marks in new int[][] { [10, 20], [10, 20, 20], [0, 20, 30], [30, 20, 10] })
            (await ((Func<Task>)(() => SetDay(Today.AddDays(5), 1, marks))).Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be("CK_Days_Marks");
    }

    [Test]
    public async Task The_best_run_of_a_day_counts_and_the_days_add_up()
    {
        await SetHunts();
        var (bot, two, gameOver) = Hunts.Value;
        var client = Client(Token("hunter"));
        int coins = two.Play().End.GoalCounts[0], most = bot.Play().End.GoalCounts[0];

        (await Hunted(client, gameOver, Today)).Should().Be(0);
        (await Won()).Should().Be((null, 0, 0), "a game over does not count, although the run had the coins for a medal");
        (await Hunted(client, two, Today)).Should().Be(2);
        (await Won()).Should().Be((coins, 2, 2));
        (await Hunted(client, bot, Today)).Should().Be(3);
        (await Won()).Should().Be((most, 3, 3), "only the third medal is new");
        (await Hunted(client, two, Today)).Should().Be(2);
        (await Won()).Should().Be((most, 3, 3), "a worse run takes nothing away");
        (await Hunted(client, two, Today.AddDays(-1))).Should().Be(2, "it was played offline yesterday");
        (await Won()).Should().Be((most, 3, 5));

        (await Daily(Client(Token("somebody else")))).Should().BeEquivalentTo(new { Best = (int?)null, Medals = 0, Total = 0 });

        async Task<(int?, int, int)> Won() { var view = await Daily(client); return (view.Best, view.Medals, view.Total); }
    }

    [Test]
    public async Task A_daily_run_sent_twice_counts_once_and_gets_the_same_answer()
    {
        await SetHunts();
        var client = Client(Token("daily twice"));
        var id = Guid.NewGuid();
        var answers = new[] { await UploadDaily(client, Hunts.Value.TwoMedals, Today, id), await UploadDaily(client, Hunts.Value.TwoMedals, Today, id) };

        answers[0].Status.Should().Be(HttpStatusCode.OK, answers[0].Body);
        answers[1].Should().Be(answers[0]);
        (await Daily(client)).Total.Should().Be(2);
    }

    [Test]
    public async Task A_daily_run_is_on_no_board_and_an_endless_one_has_no_medals()
    {
        await SetHunts();
        var client = Client(Token("not ranked"));
        await Hunted(client, Hunts.Value.Bot, Today);
        (await client.GetFromJsonAsync<BoardView>("/v1/boards/test"))!.Me.Should().BeNull();

        var (_, body) = await Upload(client, Guid.NewGuid(), Bot(1));
        body.Should().NotContain("medals", "the answer for other runs is as before");
        (await Daily(client)).Total.Should().Be(3);
    }

    [Test]
    public async Task A_trick_jam_that_ended_at_the_third_mark_gets_all_three_medals()
    {
        var jam = TrickJam.Make(7)!;
        var setup = jam.CreateSetup();
        var config = setup.CreateConfig();
        var bot = TrickJam.Ride(7);
        var recorder = new RunRecorder(new Simulation(config, setup.CreateTrack(config), jam.CreateRules()), setup);
        for (int i = 0, next = 0; recorder.Replay.EndHash == 0; i++)
        {
            for (; next < bot.Inputs.Count && bot.Inputs[next].Step == i; next++) recorder.QueueTrick((Trick)bot.Inputs[next].Kind);
            recorder.Step(bot.Steering[i] * Replay.SteerUnit);
        }
        recorder.Replay.Steering.Count.Should().BeLessThan(bot.Steering.Count, "the bot goes on after the third mark");
        await RemoveDays();
        await SetDay(Today, jam.Id, jam.Seed, [.. jam.Marks]);
        var client = Client(Token("jammer"));

        (await Hunted(client, recorder.Replay, Today)).Should().Be(3);

        (await Daily(client)).Should().BeEquivalentTo(new { ChallengeId = "trick-jam", Medals = 3, Total = 3 });
    }

    [Test]
    public async Task A_one_heart_counts_after_the_game_over()
    {
        var challenge = OneHeart.Make(15)!;
        var setup = challenge.CreateSetup();
        var config = setup.CreateConfig();
        var bot = OneHeart.Ride(15);
        var sim = new Simulation(config, setup.CreateTrack(config), challenge.CreateRules());
        var recorder = new RunRecorder(sim, setup);
        for (int i = 0; sim.State != RiderState.Over; i++) recorder.Step(sim.Distance < 600 ? bot.Steering[i] * Replay.SteerUnit : 0); // then straight into the next obstacle
        sim.Hearts.Should().Be(0);
        sim.Distance.Should().BeInRange(600, 1500);
        await RemoveDays();
        await SetDay(Today, challenge.Id, challenge.Seed, [.. challenge.Marks]);
        var client = Client(Token("one heart"));

        (await Hunted(client, recorder.Replay, Today)).Should().Be(1);

        (await Daily(client)).Should().BeEquivalentTo(new { ChallengeId = "one-heart", Best = (int)sim.Distance, Medals = 1, Total = 1 });
    }

    [TestCase("other seed", "The run is not of that day's challenge.")]
    [TestCase("other challenge", "The run is not of that day's challenge.")]
    [TestCase("day nobody was given", "The run is not of that day's challenge.")]
    [TestCase("two days ago", "The day of the run is over or has not begun.")]
    [TestCase("tomorrow", "The day of the run is over or has not begun.")]
    [TestCase("no day", "The run is of another mode.")]
    [TestCase("endless", "The run is of another mode.")]
    [TestCase("ticket", "The run is of another mode.")]
    [TestCase("start", "The run did not start like a normal run.")]
    [TestCase("unfinished", "The run does not end in game over.")]
    public async Task A_daily_run_that_does_not_fit_is_refused(string flaw, string why)
    {
        await SetHunts();
        await SetDay(Today.AddDays(-2), HuntSeed, [.. Hunt.Marks]);
        await SetDay(Today.AddDays(1), HuntSeed, [.. Hunt.Marks]);
        var client = Client(Token("daily " + flaw));
        var replay = Replay.Decode(Hunts.Value.Bot.Encode());
        DateOnly? day = Today;
        switch (flaw)
        {
            case "other seed": replay.Setup.Seed++; break;
            case "other challenge": replay.Setup.ChallengeId = "other"; break;
            case "day nobody was given": day = Today.AddDays(-1); await RemoveDays(); break;
            case "two days ago": day = Today.AddDays(-2); break;
            case "tomorrow": day = Today.AddDays(1); break;
            case "no day": day = null; break;
            case "endless": replay = Bot(1); break;
            case "ticket": replay.Setup.TicketId = (await TicketFor(client, "test")).ToString(); break;
            case "start": replay.Setup.StartMetres = 1; break;
            case "unfinished": Cut(replay, 1000); break;
        }
        if (flaw == "ticket") // of the same track, so that only the mode is wrong
            await WithDb(db => db.Tickets.Where(t => t.Id == Guid.Parse(replay.Setup.TicketId)).ExecuteUpdateAsync(set => set.SetProperty(t => t.Seed, HuntSeed)));

        var (status, body) = await UploadDaily(client, replay, day);

        status.Should().Be(HttpStatusCode.UnprocessableEntity);
        JsonSerializer.Deserialize<JsonElement>(body).GetProperty("detail").GetString().Should().Be(why);
        (await Daily(client)).Total.Should().Be(0);
    }

    [Test]
    public async Task Medals_go_with_their_player()
    {
        await SetHunts();
        var client = Client(Token("daily leaver"));
        await Hunted(client, Hunts.Value.Bot, Today);
        (await client.DeleteAsync("/v1/player")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await Daily(Client(Token("daily leaver", login: DateTime.UtcNow.AddMinutes(1))))).Total.Should().Be(0);
    }

    private static async Task<DailyView> Daily(HttpClient client) => (await client.GetFromJsonAsync<DailyView>("/v1/daily"))!;

    private static async Task<(HttpStatusCode Status, string Body)> UploadDaily(HttpClient client, Replay replay, DateOnly? day, Guid? id = null, DateOnly? playedOn = null, string board = "test")
    {
        var answer = await client.PutAsJsonAsync($"/v1/runs/{id ?? Guid.NewGuid()}", new { board, version = "1.2.3", platform = "Android", replay = replay.Encode(), day, playedOn });
        return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
    }

    /// <summary>Sends a run that must be taken, and returns the medals in the answer.</summary>
    private static async Task<int> Hunted(HttpClient client, Replay replay, DateOnly day, DateOnly? playedOn = null)
    {
        var (status, body) = await UploadDaily(client, replay, day, playedOn: playedOn);
        status.Should().Be(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("medals").GetInt32();
    }

    /// <summary>Today and yesterday get the track that <see cref="Hunts"/> are on.</summary>
    private async Task SetHunts()
    {
        await RemoveDays();
        await SetDay(Today, HuntSeed, [.. Hunt.Marks]);
        await SetDay(Today.AddDays(-1), HuntSeed, [.. Hunt.Marks]);
    }

    private Task<int> RemoveDays() => WithDb(async db =>
    {
        await db.Runs.Where(r => r.Day != null).ExecuteDeleteAsync();
        return await db.Days.ExecuteDeleteAsync();
    });

    /// <summary>As the Owner would, by hand.</summary>
    private Task<int> SetDay(DateOnly day, uint seed, params int[] marks) => SetDay(day, DailyChallenge.CoinHunt, seed, marks);

    private Task<int> SetDay(DateOnly day, string kind, uint seed, params int[] marks) => WithDb(db => db.Database.ExecuteSqlAsync(
        $"""INSERT INTO "Days" ("Date", "ChallengeId", "Seed", "Marks") VALUES ({day}, {kind}, {(long)seed}, {marks})"""));

    /// <summary>The bot's ride, one that lets go of the board near the end and gets two medals, and one that lets go earlier and dies with coins enough for one.</summary>
    private static (Replay, Replay, Replay) FindHunts()
    {
        var bot = CoinHunt.Ride(HuntSeed);
        var rides = Enumerable.Range(1, 70).Select(i => LetGo(bot.Steering.Count - i * 100)).ToList();
        return (bot, rides.First(r => Hunt.Medals(r.Play().End) == 2),
            rides.First(r => r.Play().End is { Hearts: 0 } end && end.GoalCounts[0] >= Hunt.Marks[0]));

        Replay LetGo(int step)
        {
            var setup = Hunt.CreateSetup();
            var config = setup.CreateConfig();
            var sim = new Simulation(config, setup.CreateTrack(config), setup.CreateRules());
            var recorder = new RunRecorder(sim, setup);
            for (int i = 0; sim.State != RiderState.Over; i++) recorder.Step(i < step ? bot.Steering[i] * Replay.SteerUnit : 0);
            return recorder.Replay;
        }
    }
}
