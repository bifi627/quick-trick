using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class ScriptedRunTests
{
    // Four coins in a line, a ramp, then three rocks in the rider's path.
    private static FixedTrack Track() => new(
        new TrackObject(ObjectType.Coin, 0, 20.0, 0.085, line: 1, lineSize: 4),
        new TrackObject(ObjectType.Coin, 0, 22.4, 0.085, line: 1, lineSize: 4),
        new TrackObject(ObjectType.Coin, 0, 24.8, 0.085, line: 1, lineSize: 4),
        new TrackObject(ObjectType.Coin, 0, 27.2, 0.085, line: 1, lineSize: 4),
        new TrackObject(ObjectType.Ramp, 0, 60, 0.19, air: 1.4),
        new TrackObject(ObjectType.Rock, 0, 150, 0.085),
        new TrackObject(ObjectType.Tree, 0, 250, 0.06),
        new TrackObject(ObjectType.Barrier, -0.5, 350, 0.5),
        new TrackObject(ObjectType.Rock, 0.5, 400, 0.085)); // off the rider's line, never touched

    private static (Simulation sim, List<GameEvent> events) Play()
    {
        var sim = new Simulation(new GameConfig(), Track());
        var events = new List<GameEvent>();
        for (int i = 0; i < 120 * 60 && sim.State != RiderState.Over; i++)
        {
            sim.Step(0);
            // Flip then Grab on leaving the ramp: (600 + 100) x 1.25 = 875.
            if (sim.Events.Any(e => e.Type == EventType.Launch)) { sim.QueueTrick(Trick.Flip); sim.QueueTrick(Trick.Grab); }
            events.AddRange(sim.Events);
            sim.Events.Clear();
        }
        return (sim, events);
    }

    [Test]
    public void A_scripted_run_plays_to_game_over()
    {
        var (sim, events) = Play();

        sim.State.Should().Be(RiderState.Over);
        sim.Hearts.Should().Be(0);
        events.Count(e => e.Type == EventType.Coin).Should().Be(4);
        events.Single(e => e.Type == EventType.Line).Score.Should().Be(200);
        events.Single(e => e.Type == EventType.Land).Score.Should().Be(875);
        events.Where(e => e.Type == EventType.Crash).Select(e => e.What)
            .Should().Equal(ObjectType.Rock, ObjectType.Tree, ObjectType.Barrier);
        events[^1].Type.Should().Be(EventType.Over);
        // a point per metre, 4 coins at 40, the line bonus, the combo
        sim.Score.Should().BeApproximately(sim.Distance + 4 * 40 + 200 + 875, 1e-9);
        sim.Distance.Should().BeInRange(350, 351);
    }

    [Test]
    public void The_same_run_twice_gives_the_same_result()
    {
        Play().sim.Score.Should().Be(Play().sim.Score);
    }

    [Test]
    public void Seeded_random_matches_the_prototype_generator()
    {
        // seed 1: (1 * 1664525 + 1013904223) / 2^32
        new SeededRandom(1).NextDouble().Should().Be(1015568748 / 4294967296.0);
    }

    [Test]
    public void A_ramp_and_a_hazard_touched_in_the_same_step_launch_the_rider()
    {
        // A large ramp with its guard rock: at x = 0.19 the rider is inside both.
        var sim = new Simulation(new GameConfig(), new FixedTrack(
            new TrackObject(ObjectType.Rock, 0.32, 30, 0.085),
            new TrackObject(ObjectType.Ramp, 0, 30, 0.15, air: 2.4)));
        sim.Step(0.19);
        while (sim.State == RiderState.Ground && sim.Distance < 40) sim.Step(0);

        sim.State.Should().Be(RiderState.Air);
        sim.Hearts.Should().Be(3);
        sim.Events.Should().ContainSingle(e => e.Type == EventType.Launch).Which.Quality.Should().Be(HitQuality.Edge);
    }

    [Test]
    public void A_flat_speed_config_runs_at_that_speed()
    {
        var sim = new Simulation(new GameConfig { MaxSpeed = 20, SpeedGain = 0, LateGain = 0 }, new FixedTrack());
        for (int i = 0; i < 120; i++) sim.Step(0);

        sim.Speed.Should().Be(20);
        sim.Distance.Should().BeApproximately(20, 1e-9);
    }

    [Test]
    public void Changing_the_config_does_not_alter_a_run_that_has_started()
    {
        var config = new GameConfig();
        var sim = new Simulation(config, new FixedTrack());
        config.BaseSpeed = 1000;
        config.Flip.Points = 1;
        sim.Step(0);

        sim.Cruise.Should().Be(20);
    }
}
