using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>Daily runs (docs/design/rules-spec.md, "Daily runs").</summary>
public class DailyRunTests
{
    private static readonly RunRules Rules = DailyChallenge.RulesOf(DailyChallenge.CoinHunt);

    private static TrackObject Coin(double z) => new(ObjectType.Coin, 0, z, 0.085);
    private static TrackObject Rock(double z) => new(ObjectType.Rock, 0, z, 0.085);
    private static DailyChallenge Marks(params int[] marks) => new(DailyChallenge.CoinHunt, 5, marks);

    /// <summary>A Coin Hunt straight on, on a track made for the test.</summary>
    private static Simulation Ride(params TrackObject[] track)
    {
        var sim = new Simulation(new GameConfig(), new FixedTrack(track), Rules);
        while (sim.State != RiderState.Over) sim.Step(0);
        return sim;
    }

    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(2, 1)]
    [TestCase(3, 1)]
    [TestCase(4, 2)]
    [TestCase(6, 3)]
    [TestCase(9, 3)]
    public void The_run_goes_on_to_the_finish_line_and_each_mark_reached_there_is_a_medal(int coins, int medals)
    {
        Simulation sim = Ride([.. Enumerable.Range(1, coins).Select(i => Coin(i * 20))]);

        sim.Distance.Should().BeInRange(1500, 1501, "neither the third mark nor anything else ends it earlier; changing the length needs a higher RulesVersion");
        sim.Events[^1].Type.Should().Be(EventType.Finish);
        sim.GoalCounts.Should().Equal(coins);
        Marks(2, 4, 6).Medals(sim).Should().Be(medals);
    }

    [Test]
    public void Coins_give_no_medal_before_the_finish_line_and_none_after_a_game_over()
    {
        TrackObject[] track = [Coin(20), Coin(30), Coin(40), Rock(100), Rock(300), Rock(500)];
        var sim = new Simulation(new GameConfig(), new FixedTrack(track), Rules);
        while (sim.Distance < 50) sim.Step(0);
        sim.GoalCounts.Should().Equal(3);
        Marks(1, 2, 3).Medals(sim).Should().Be(0, "it still has to be brought home");

        while (sim.State != RiderState.Over) sim.Step(0);
        sim.Hearts.Should().Be(0);
        sim.GoalCounts.Should().Equal(3);
        Marks(1, 2, 3).Medals(sim).Should().Be(0);
        Marks(1, 2, 3).Medals(Ride(track[..^1])).Should().Be(3, "with one rock less a heart is left");
    }

    /// <summary>Goes on until there was a run that reached the finish line and one that did not: both must be the same when played again.</summary>
    [Test]
    public void A_replayed_daily_run_gives_the_same_result_and_end_hash()
    {
        var finished = new HashSet<bool>();
        for (uint seed = 1; seed <= 200 && finished.Count < 2; seed++)
        {
            var challenge = new DailyChallenge(DailyChallenge.CoinHunt, seed, 45, 55, 65);
            var (sim, record, replay) = ReplayTests.PlayBot(challenge.CreateSetup());
            Replay read = Replay.Decode(replay.Encode());
            var (end, again) = read.Play();

            read.Setup.Should().BeEquivalentTo(challenge.CreateSetup(), o => o.IncludingFields());
            end.StateHash().Should().Be(sim.StateHash()).And.Be(read.EndHash);
            again.Should().BeEquivalentTo(record, o => o.IncludingFields());
            end.GoalCounts.Should().Equal(sim.GoalCounts).And.Equal(record.Coins);
            challenge.Medals(end).Should().Be(challenge.Medals(sim));
            (end.Distance >= 1500).Should().Be(end.Hearts > 0);
            (record.EndedBy == "").Should().Be(end.Hearts > 0, "a crash on the way did not end a run that finished");
            finished.Add(end.Hearts > 0);
            TestContext.Out.WriteLine($"seed {seed}: {record.Metres} m, {record.Seconds} s, {record.Coins} coins, {end.Hearts} hearts, {challenge.Medals(end)} medals");
        }
        finished.Should().HaveCount(2);
    }

    [Test]
    public void The_track_and_the_numbers_are_those_of_an_endless_run_with_the_same_seed()
    {
        var daily = Marks(1, 2, 3).CreateSetup();
        var endless = new RunSetup { Seed = 5 };
        List<TrackObject> Track(RunSetup setup)
        {
            var objects = new List<TrackObject>();
            setup.CreateTrack(setup.CreateConfig()).Extend(1500, objects);
            return objects;
        }
        Track(daily).Should().BeEquivalentTo(Track(endless), o => o.IncludingFields().WithStrictOrdering());
        daily.CreateConfig().Should().BeEquivalentTo(endless.CreateConfig(), o => o.IncludingFields());
        Enum.GetValues<Trick>().Should().OnlyContain(trick => daily.CreateRules().Allows(trick));
        daily.CreateRules().HeartLoss.Should().BeTrue();
    }

    [TestCase(new[] { 10, 20 })]
    [TestCase(new[] { 0, 10, 20 })]
    [TestCase(new[] { 10, 10, 20 })]
    [TestCase(new[] { 10, 30, 20 })]
    public void Marks_that_make_no_sense_are_refused(int[] marks) => ((Action)(() => Marks(marks))).Should().Throw<ArgumentException>();

    // Trick Jam: 60 seconds for points from combos.

    private const double Minute = 1530; // about where the rider is after it

    private static TrackObject Ramp(double z, double air = 2.4) => new(ObjectType.Ramp, 0, z, 0.15, air);

    /// <summary>A Trick Jam straight on, with these tricks in every jump.</summary>
    private static (Simulation End, int Launches) Jam(DailyChallenge challenge, Trick[] tricks, params TrackObject[] track)
    {
        var sim = new Simulation(new GameConfig(), new FixedTrack(track), challenge.CreateRules());
        int launches = 0;
        while (sim.State != RiderState.Over)
        {
            sim.Events.Clear();
            sim.Step(0);
            if (!sim.Events.Any(e => e.Type == EventType.Launch)) continue;
            launches++;
            foreach (Trick trick in tricks) sim.QueueTrick(trick);
        }
        return (sim, launches);
    }

    private static DailyChallenge JamMarks(params int[] marks) => new(DailyChallenge.TrickJam, 5, marks);

    [Test]
    public void A_trick_jam_ends_after_60_seconds_and_only_banked_points_count()
    {
        var (sim, _) = Jam(JamMarks(500, 1800, 9000), [Trick.Flip], Coin(20), Ramp(100), Ramp(300));

        sim.Time.Should().BeApproximately(60, 0.01, "changing it needs a higher RulesVersion");
        sim.Distance.Should().BeApproximately(Minute, 10);
        sim.Completed.Should().BeTrue();
        sim.Events[^1].Type.Should().Be(EventType.Finish);
        sim.GoalCounts.Should().Equal(600 + 2 * 600);
        JamMarks(500, 1800, 9000).Medals(sim).Should().Be(2);
    }

    [Test]
    public void A_combo_that_is_open_when_the_time_is_over_still_lands_and_counts()
    {
        var (sim, _) = Jam(JamMarks(500, 5000, 9000), [Trick.Flip], Ramp(Minute - 20));
        sim.Time.Should().BeInRange(60.5, 62.5);
        sim.GoalCounts.Should().Equal(600);
        JamMarks(500, 5000, 9000).Medals(sim).Should().Be(1);

        (sim, _) = Jam(JamMarks(500, 5000, 9000), [Trick.Flip, Trick.Flip, Trick.Flip], Ramp(100), Ramp(Minute - 20));
        sim.Hearts.Should().Be(1, "both jumps were bails");
        sim.Completed.Should().BeFalse("there are no points");
        JamMarks(500, 5000, 9000).Medals(sim).Should().Be(0);
    }

    [Test]
    public void A_rail_that_is_ridden_when_the_time_is_over_still_belongs_to_the_combo()
    {
        var rail = new TrackObject(ObjectType.Rail, 0, Minute - 20, 0.07, 0.6, length: 40);
        var (sim, _) = Jam(JamMarks(100, 5000, 9000), [], rail);
        sim.Distance.Should().BeGreaterThan(rail.Z + rail.Length, "the run goes on to the landing after it");
        sim.Rail.Should().BeNull();
        sim.GoalCounts[0].Should().BeCloseTo(480, 10, "all 40 metres pay");
    }

    [Test]
    public void The_last_landing_ends_the_run_also_on_a_ramp()
    {
        var (sim, launches) = Jam(JamMarks(500, 5000, 9000), [Trick.Flip], Ramp(Minute - 20, 1.2), Ramp(Minute + 16));
        launches.Should().Be(2, "the first jump comes down on the second ramp");
        sim.Time.Should().BeInRange(60, 61.5);
        sim.GoalCounts.Should().Equal(600);
    }

    [Test]
    public void The_third_mark_ends_a_trick_jam_at_once()
    {
        var challenge = JamMarks(100, 200, 1800);
        var (sim, _) = Jam(challenge, [Trick.Flip], Ramp(100), Ramp(300), Ramp(500));
        sim.Distance.Should().BeInRange(300, 400);
        sim.Completed.Should().BeTrue();
        challenge.Medals(sim).Should().Be(3);
    }

    [Test]
    public void Points_give_no_medal_after_a_game_over()
    {
        TrackObject[] track = [Ramp(100), Rock(300), Rock(500), Rock(700)];
        var (sim, _) = Jam(JamMarks(100, 200, 9000), [Trick.Flip], track);
        sim.Hearts.Should().Be(0);
        sim.GoalCounts.Should().Equal(600);
        JamMarks(100, 200, 9000).Medals(sim).Should().Be(0);
        JamMarks(100, 200, 9000).Medals(Jam(JamMarks(100, 200, 9000), [Trick.Flip], track[..^1]).End).Should().Be(2);
    }

    [Test]
    public void A_replayed_trick_jam_gives_the_same_result_and_end_hash_however_it_ended()
    {
        var ends = new HashSet<string>();
        for (uint seed = 1; seed <= 300 && ends.Count < 3; seed++)
        {
            var challenge = new DailyChallenge(DailyChallenge.TrickJam, seed, 1000, 2000, seed % 2 == 0 ? 6000 : 99000);
            var (sim, record, replay) = ReplayTests.PlayBot(challenge.CreateSetup(), challenge.CreateRules());
            Replay read = Replay.Decode(replay.Encode());
            var (end, again) = read.Play(challenge.CreateRules());

            end.StateHash().Should().Be(sim.StateHash()).And.Be(read.EndHash);
            again.Should().BeEquivalentTo(record, o => o.IncludingFields());
            challenge.Medals(end).Should().Be(challenge.Medals(sim));
            string how = end.Hearts == 0 ? "game over" : challenge.Medals(end) == 3 ? "third mark" : "time";
            if (how == "third mark" && sim.Time < 60) read.Play().End.State.Should().NotBe(RiderState.Over, "only the marks say that the run was over");
            if (ends.Add(how)) TestContext.Out.WriteLine($"seed {seed}: {how} after {record.Seconds} s, {end.GoalCounts[0]} points, {end.Hearts} hearts");
        }
        ends.Should().HaveCount(3);
    }

    // One Heart: as far as possible, the first crash or bail ends it.

    private static DailyChallenge HeartMarks(params int[] marks) => new(DailyChallenge.OneHeart, 5, marks);

    private static Simulation OneHeart(DailyChallenge challenge, params TrackObject[] track)
    {
        var sim = new Simulation(challenge.CreateSetup().CreateConfig(), new FixedTrack(track), challenge.CreateRules());
        while (sim.State != RiderState.Over) sim.Step(0);
        return sim;
    }

    [Test]
    public void The_first_crash_ends_a_one_heart_and_the_metres_until_then_count()
    {
        var challenge = HeartMarks(100, 290, 900);
        Simulation sim = OneHeart(challenge, Coin(20), Rock(300), Rock(500));

        sim.Hearts.Should().Be(0);
        sim.Events[^1].Type.Should().Be(EventType.Over);
        sim.GoalCounts[0].Should().Be(300, "the metres of the crash");
        sim.Completed.Should().BeTrue("it is meant to end like this");
        challenge.Medals(sim).Should().Be(2);
    }

    [Test]
    public void The_third_mark_is_the_finish_line_of_a_one_heart()
    {
        var challenge = HeartMarks(100, 200, 900);
        Simulation sim = OneHeart(challenge, Rock(1000));

        sim.Distance.Should().BeInRange(900, 901);
        sim.Hearts.Should().Be(1);
        sim.Speed.Should().BeApproximately(34, 0.1, "changing the numbers of a kind needs a higher RulesVersion");
        sim.Time.Should().BeApproximately(28.8, 0.1);
        FasterEvents(new DailyChallenge(DailyChallenge.OneHeart, 5, 1, 2, 3000)).Should().Equal([500, 1000], "it is as fast as it gets at 750 m");

        static List<int> FasterEvents(DailyChallenge challenge)
        {
            var run = new Simulation(challenge.CreateSetup().CreateConfig(), new FixedTrack(), challenge.CreateRules());
            var at = new List<int>();
            while (run.State != RiderState.Over)
            {
                run.Events.Clear();
                run.Step(0);
                if (run.Events.Any(e => e.Type == EventType.Faster)) at.Add((int)run.Distance);
            }
            return at;
        }
        sim.Events[^1].Type.Should().Be(EventType.Finish);
        challenge.Medals(sim).Should().Be(3);
    }

    [Test]
    public void The_track_of_a_one_heart_has_no_ramps_or_rails_and_gets_more_crowded_until_750_metres()
    {
        double early = 0, level = 0, late = 0;
        for (uint seed = 1; seed <= 100; seed++)
        {
            var setup = new DailyChallenge(DailyChallenge.OneHeart, seed, 1, 2, 3).CreateSetup();
            var track = new List<TrackObject>();
            setup.CreateTrack(setup.CreateConfig()).Extend(3000, track);
            track.Should().NotContain(o => o.Type == ObjectType.Ramp || o.Type == ObjectType.Rail);
            double Obstacles(double from) => track.Count(o => o.Type != ObjectType.Coin && o.Z >= from && o.Z < from + 500);
            early += Obstacles(100);
            level += Obstacles(1000);
            late += Obstacles(2400);
        }
        level.Should().BeGreaterThan(early * 1.15);
        late.Should().BeApproximately(level, level * 0.05);

        var pinned = new DailyChallenge(DailyChallenge.OneHeart, 1, 1, 2, 3).CreateSetup();
        var objects = new List<TrackObject>();
        pinned.CreateTrack(pinned.CreateConfig()).Extend(3000, objects);
        (objects.Count, Math.Round(objects[^1].Z, 6)).Should().Be((920, 2992.998365), "another track needs a higher RulesVersion");
    }

    [Test]
    public void A_replayed_one_heart_gives_the_same_result_and_end_hash_however_it_ended()
    {
        var medals = new HashSet<int>();
        for (uint seed = 1; seed <= 300 && medals.Count < 4; seed++)
        {
            var challenge = new DailyChallenge(DailyChallenge.OneHeart, seed, 200, 500, 800);
            var (sim, _, replay) = ReplayTests.PlayBot(challenge.CreateSetup(), challenge.CreateRules());
            Replay read = Replay.Decode(replay.Encode());
            var (end, _) = read.Play(challenge.CreateRules());

            end.StateHash().Should().Be(sim.StateHash()).And.Be(read.EndHash);
            challenge.Medals(end).Should().Be(challenge.Medals(sim));
            (end.Hearts == 1).Should().Be(challenge.Medals(end) == 3, "only the third mark ends it with the heart left");
            medals.Add(challenge.Medals(end));
        }
        medals.Should().HaveCount(4);
    }
}
