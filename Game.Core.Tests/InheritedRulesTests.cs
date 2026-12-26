using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>
/// Behaviour the port inherited from the prototype without it being written down anywhere.
/// Each test pins what the rules do today and matches a row in docs/design/rules-spec.md, "Inherited behaviours".
/// A failing test here means a rule changed: update the spec row together with the test.
/// </summary>
public class InheritedRulesTests
{
    private static Simulation Sim(params TrackObject[] objects) => new(new GameConfig(), new FixedTrack(objects));
    private static TrackObject Ramp(double z, double air = 1.4) => new(ObjectType.Ramp, 0, z, 0.19, air: air);
    private static TrackObject Rock(double z, double x = 0) => new(ObjectType.Rock, x, z, 0.085);
    private static TrackObject Coin(double z, int line = 0, int lineSize = 0) => new(ObjectType.Coin, 0, z, 0.085, line: line, lineSize: lineSize);

    /// <summary>Rides straight to <paramref name="until"/> metres. <paramref name="afterStep"/> runs after each step, before its events are collected.</summary>
    private static List<GameEvent> Ride(Simulation sim, double until, Action? afterStep = null)
    {
        var events = new List<GameEvent>();
        while (sim.Distance < until && sim.State != RiderState.Over)
        {
            sim.Step(0);
            afterStep?.Invoke();
            events.AddRange(sim.Events);
            sim.Events.Clear();
        }
        return events;
    }

    private static bool Launched(Simulation sim) => sim.Events.Any(e => e.Type == EventType.Launch);

    [Test]
    public void A_hazard_crossed_in_the_air_does_not_hurt()
    {
        var sim = Sim(Ramp(30), Rock(45));
        var events = Ride(sim, 70);

        events.Should().NotContain(e => e.Type == EventType.Crash);
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void A_coin_is_collected_in_the_air()
    {
        var sim = Sim(Ramp(30), Coin(45));
        RiderState? stateAtCoin = null;
        Ride(sim, 70, () => { if (sim.Events.Any(e => e.Type == EventType.Coin)) stateAtCoin = sim.State; });

        stateAtCoin.Should().Be(RiderState.Air);
    }

    [Test]
    public void A_hazard_passed_while_invulnerable_is_passed_for_good()
    {
        var sim = Sim(Rock(50), Rock(55));
        var events = Ride(sim, 80);

        events.Count(e => e.Type == EventType.Crash).Should().Be(1);
        sim.Hearts.Should().Be(2);
    }

    [Test]
    public void Two_hazards_touched_in_the_same_step_cost_one_heart()
    {
        var sim = Sim(Rock(50, 0.05), Rock(50, -0.05));
        Ride(sim, 60);

        sim.Hearts.Should().Be(2);
    }

    [Test]
    public void A_ramp_still_launches_a_stumbling_rider_but_with_less_air()
    {
        // A glancing hit without the push aside: slow, still stumbling and still in the middle of the ramp.
        var sim = new Simulation(new GameConfig { CrashPush = 0 }, new FixedTrack(Rock(50, 0.11), Ramp(55)));
        double stumbleAtLaunch = 0;
        var events = Ride(sim, 60, () => { if (Launched(sim)) stumbleAtLaunch = sim.Stumble; });

        stumbleAtLaunch.Should().BeGreaterThan(0);
        // the same ramp gives 1.397 s at full speed (golden cases)
        events.Single(e => e.Type == EventType.Launch).Air.Should().BeLessThan(1.2);
    }

    [Test]
    public void A_trick_cannot_be_queued_on_the_ground()
    {
        Sim().QueueTrick(Trick.Grab).Should().BeFalse();
    }

    [Test]
    public void The_queue_limit_counts_waiting_tricks_not_tricks_per_jump()
    {
        var sim = Sim(Ramp(30, air: 2.4));
        bool seventhRefused = false, seventhAcceptedLater = false;
        var events = Ride(sim, 100, () =>
        {
            if (Launched(sim))
            {
                for (int i = 0; i < 6; i++) sim.QueueTrick(Trick.Grab).Should().BeTrue();
                seventhRefused = !sim.QueueTrick(Trick.Grab);
            }
            else if (!seventhAcceptedLater && sim.Events.Any(e => e.Type == EventType.Trick))
                seventhAcceptedLater = sim.QueueTrick(Trick.Grab);
        });

        seventhRefused.Should().BeTrue();
        seventhAcceptedLater.Should().BeTrue();
        events.Single(e => e.Type == EventType.Land).Count.Should().Be(7);
    }

    [Test]
    public void A_trick_finished_by_the_grace_window_scores_but_fires_no_trick_event()
    {
        // Flip + Spin needs 1.45 s; the jump has 1.397 s. The Spin is 0.053 s short, inside the 0.06 s grace.
        var sim = Sim(Ramp(30));
        var events = Ride(sim, 70, () => { if (Launched(sim)) { sim.QueueTrick(Trick.Flip); sim.QueueTrick(Trick.SpinLeft); } });

        events.Where(e => e.Type == EventType.Trick).Select(e => e.Trick).Should().Equal(Trick.Flip);
        var land = events.Single(e => e.Type == EventType.Land);
        land.Count.Should().Be(2);
        land.Score.Should().Be(1063);
    }

    [Test]
    public void Tricks_finished_before_a_bail_pay_nothing()
    {
        var sim = Sim(Ramp(30));
        var events = Ride(sim, 70, () => { if (Launched(sim)) { sim.QueueTrick(Trick.Flip); sim.QueueTrick(Trick.Flip); } });

        events.Should().Contain(e => e.Type == EventType.Trick).And.Contain(e => e.Type == EventType.Bail);
        sim.Score.Should().BeApproximately(sim.Distance, 1e-9);
    }

    [Test]
    public void A_sloppy_landing_lowers_the_multiplier_by_one_and_does_not_reset_it()
    {
        var sim = Sim(Ramp(30), Ramp(130), Ramp(230));
        int jumps = 0;
        bool flipQueued = false;
        var events = Ride(sim, 290, () =>
        {
            if (Launched(sim) && ++jumps < 3) sim.QueueTrick(Trick.Grab);
            // third jump: start the Flip so late that it is about 80% done at touchdown
            if (jumps == 3 && !flipQueued && sim.State == RiderState.Air && sim.AirTotal - sim.AirElapsed <= 0.75)
                flipQueued = sim.QueueTrick(Trick.Flip);
        });

        events.Should().ContainSingle(e => e.Type == EventType.Sloppy);
        sim.Multiplier.Should().Be(2); // 1, then 2 and 3 after the two Grabs, then down one
    }

    [Test]
    public void A_jump_without_tricks_leaves_the_multiplier_alone()
    {
        var sim = Sim(Ramp(30), Ramp(130));
        int jumps = 0;
        var events = Ride(sim, 190, () => { if (Launched(sim) && ++jumps == 1) sim.QueueTrick(Trick.Grab); });

        events.Where(e => e.Type == EventType.Land).Select(e => e.Count).Should().Equal(1, 0);
        sim.Multiplier.Should().Be(2);
    }

    [Test]
    public void A_line_id_used_again_later_in_the_run_counts_from_zero()
    {
        // Three lines of three share id 1, as laps of a repeating track do. The rider at x = 0 misses
        // the first coin of the first line and the last coin of the second, and takes the third whole.
        TrackObject Off(double z) => new(ObjectType.Coin, 0.5, z, 0.085, line: 1, lineSize: 3);
        var sim = new Simulation(new GameConfig(), new FixedTrack(
            Off(10), Coin(12, 1, 3), Coin(14, 1, 3),
            Coin(110, 1, 3), Coin(112, 1, 3), Off(114),
            Coin(210, 1, 3), Coin(212, 1, 3), Coin(214, 1, 3)));
        while (sim.Distance < 230) sim.Step(0);

        sim.Events.Count(e => e.Type == EventType.Coin).Should().Be(7);
        sim.Events.Should().ContainSingle(e => e.Type == EventType.Line);
        sim.Events.FindIndex(e => e.Type == EventType.Line).Should().Be(sim.Events.Count - 1, "only the whole third line pays");
    }

    [Test]
    public void Coins_and_the_line_bonus_pay_the_multiplier_of_the_moment_and_metres_pay_none()
    {
        var sim = Sim(Ramp(30), Coin(100, 1, 2), Coin(102.4, 1, 2));
        var events = Ride(sim, 110, () => { if (Launched(sim)) sim.QueueTrick(Trick.Grab); });

        events.Single(e => e.Type == EventType.Line).Score.Should().Be(400);
        // metres unmultiplied, the Grab at x1, then two coins and the line at x2
        sim.Score.Should().BeApproximately(sim.Distance + 100 + 2 * 80 + 400, 1e-9);
    }

    [Test]
    public void Without_crashes_the_rider_goes_through_everything_until_they_are_switched_on()
    {
        // Rocks, and then a rail that is steered into from the side.
        var rules = new RunRules { Crashes = false };
        var sim = new Simulation(new GameConfig(), new FixedTrack(new TrackObject(ObjectType.Rock, 0, 20, 0.085),
            new TrackObject(ObjectType.Rail, 0.4, 25, 0.07, air: 1, length: 40), new TrackObject(ObjectType.Rock, 0.8, 90, 0.085)), rules);
        while (sim.Distance < 80) sim.Step(sim.Distance > 40 && sim.X < 0.75 ? 0.01 : 0);

        sim.X.Should().BeGreaterThan(0.6, "past the rail");
        sim.Events.Should().NotContain(e => e.Type == EventType.Crash);
        rules.Crashes = true;
        while (sim.Distance < 88) sim.Step(0.8 - sim.X > 0.01 ? 0.001 : 0);
        for (int i = 0; i < 60; i++) sim.Step(0);
        sim.Events.Should().ContainSingle(e => e.Type == EventType.Crash);
    }
}
