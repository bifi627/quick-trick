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
}
