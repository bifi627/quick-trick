using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>Rails (docs/design/rules-spec.md, "Rails"). At a flat 20 m/s and with a board that has no weight, so distances, airtimes and positions can be worked out by hand.</summary>
public class RailTests
{
    private const double Second = 20; // metres

    private static Simulation Sim(params TrackObject[] objects) =>
        new(new GameConfig { MaxSpeed = 20, SpeedGain = 0, LateGain = 0, SteerFollow = 120, EdgeGrip = 1e9 }, new FixedTrack(objects));
    private static TrackObject Rail(double z, double length = 20, double x = 0, double air = 0.8) =>
        new(ObjectType.Rail, x, z, 0.07, air: air, length: length);
    private static TrackObject Ramp(double z, double air = 1.4) => new(ObjectType.Ramp, 0, z, 0.19, air: air);

    /// <summary>Rides to <paramref name="until"/> metres. <paramref name="onEvent"/> sees each event as it happens and may queue tricks.</summary>
    private static List<GameEvent> Ride(Simulation sim, double until, Action<GameEvent>? onEvent = null)
    {
        var events = new List<GameEvent>();
        while (sim.Distance < until && sim.State != RiderState.Over)
        {
            sim.Step(0);
            foreach (GameEvent e in sim.Events) onEvent?.Invoke(e);
            events.AddRange(sim.Events);
            sim.Events.Clear();
        }
        return events;
    }

    private static void Steer(Simulation sim, double drag)
    {
        sim.Step(drag);
        sim.Events.Clear();
    }

    [Test]
    public void A_rail_alone_pays_by_the_metre_and_pops_but_does_not_raise_the_multiplier()
    {
        var sim = Sim(Rail(30));
        var events = Ride(sim, 80);

        events.Select(e => e.Type).Should().Equal(EventType.Grind, EventType.Pop, EventType.Land);
        events[1].Air.Should().BeApproximately(0.8, 1e-9);
        events[2].Score.Should().BeInRange(238, 242, "20 m at 12 points");
        events[2].Count.Should().Be(0);
        sim.Multiplier.Should().Be(1);
        sim.Score.Should().BeApproximately(sim.Distance + events[2].Score, 1e-9);
    }

    [Test]
    public void Tricks_before_and_after_a_rail_bank_together_with_its_points()
    {
        // The jump comes down 28 m after the ramp, at 58 m: 12 m of rail are left, worth 144.
        var sim = Sim(Ramp(30), Rail(50));
        var events = Ride(sim, 100, e =>
        {
            if (e.Type == EventType.Launch) sim.QueueTrick(Trick.Grab);
            if (e.Type == EventType.Pop) { sim.QueueTrick(Trick.Grab); sim.QueueTrick(Trick.SpinLeft); }
        });

        GameEvent land = events.Single(e => e.Type == EventType.Land);
        // The second grab pays half and adds no link: (100 + 50 + 250) x 1.25 + 144.
        land.Score.Should().BeInRange(642, 647);
        land.Count.Should().Be(3);
        sim.Multiplier.Should().Be(2);
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void A_bail_or_sloppy_landing_after_the_pop_loses_the_whole_combo()
    {
        foreach (var (second, ends) in new[] { (Trick.Flip, EventType.Bail), ((Trick?)null, EventType.Sloppy) })
        {
            var sim = Sim(Ramp(30), Rail(50));
            var events = Ride(sim, 90, e =>
            {
                if (e.Type == EventType.Launch) sim.QueueTrick(Trick.Grab);
                if (e.Type != EventType.Pop) return;
                sim.QueueTrick(Trick.Flip); // 0.9 s in 0.8 s of air
                if (second != null) sim.QueueTrick(second.Value);
            });

            events.Should().ContainSingle(e => e.Type == ends);
            events.Should().NotContain(e => e.Type == EventType.Land);
            sim.Score.Should().BeApproximately(sim.Distance, 1e-9);
        }
    }

    [Test]
    public void An_unfinished_trick_is_a_bail_on_a_rail_too()
    {
        var sim = Sim(Ramp(30), Rail(50));
        var events = Ride(sim, 90, e => { if (e.Type == EventType.Launch) for (int i = 0; i < 3; i++) sim.QueueTrick(Trick.Flip); });

        events.Should().NotContain(e => e.Type == EventType.Grind);
        sim.Hearts.Should().Be(2);
    }

    [Test]
    public void The_front_end_catches_a_rider_a_little_beside_it_and_ignores_one_further_off()
    {
        foreach (var (x, caught) in new[] { (0.15, true), (0.17, false) })
        {
            var sim = Sim(Rail(30));
            Steer(sim, x);
            Ride(sim, 40);

            sim.State.Should().Be(caught ? RiderState.Grind : RiderState.Ground);
            sim.X.Should().BeApproximately(caught ? 0 : x, 1e-3, "a caught rider slides to the middle");
            sim.Hearts.Should().Be(3);
        }
    }

    [Test]
    public void Steering_into_the_side_is_a_crash_even_when_one_step_goes_right_across()
    {
        foreach (double drag in new[] { -0.3, -0.8 })
        {
            var sim = Sim(Rail(30));
            Steer(sim, 0.4);
            Ride(sim, 35);
            sim.Step(drag);

            sim.Events.Should().ContainSingle(e => e.Type == EventType.Crash).Which.What.Should().Be(ObjectType.Rail);
            sim.Hearts.Should().Be(2);
        }
    }

    [Test]
    public void One_touch_costs_one_heart_however_long_the_rider_stays_on_the_rail()
    {
        var sim = Sim(Rail(30, length: 200));
        Steer(sim, 0.4);
        Ride(sim, 35);
        sim.Step(-0.4);
        Ride(sim, 200);

        sim.Hearts.Should().Be(2);
    }

    [Test]
    public void Behind_its_end_and_from_the_air_a_rail_has_no_side()
    {
        var sim = Sim(Rail(30));
        Steer(sim, 0.4);
        Ride(sim, 50.5);
        Steer(sim, -0.4);
        sim.Hearts.Should().Be(3);

        sim = Sim(Ramp(30, air: 2), Rail(35, x: 0.4)); // comes down at 70 m, behind the rail
        Ride(sim, 40);
        for (int i = 0; i < 10; i++) Steer(sim, 0.1);
        Ride(sim, 80);
        sim.X.Should().BeGreaterThan(0.6, "the rider flew across");
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void On_a_rail_the_rider_cannot_steer_or_crash_but_collects_coins()
    {
        var sim = Sim(Rail(30), new TrackObject(ObjectType.Rock, 0, 40, 0.085), new TrackObject(ObjectType.Coin, 0, 42, 0.085));
        Ride(sim, 35);
        for (int i = 0; i < 60; i++) sim.Step(0.05);

        sim.X.Should().Be(0);
        sim.State.Should().Be(RiderState.Grind);
        sim.Hearts.Should().Be(3);
        sim.Events.Should().ContainSingle(e => e.Type == EventType.Coin);
    }

    [Test]
    public void A_trick_cannot_be_queued_on_a_rail()
    {
        var sim = Sim(Rail(30));
        Ride(sim, 35);

        sim.QueueTrick(Trick.Grab).Should().BeFalse();
    }

    [Test]
    public void A_stumbling_rider_rides_past_the_front_end_without_harm()
    {
        // A glancing hit without the push aside: still stumbling at the rail, and right in front of it.
        var sim = new Simulation(new GameConfig { CrashPush = 0 }, new FixedTrack(new TrackObject(ObjectType.Rock, 0.11, 27, 0.085), Rail(30)));
        var events = Ride(sim, 60);

        events.Should().NotContain(e => e.Type == EventType.Grind);
        sim.Hearts.Should().Be(2, "only the rock counts");
    }

    [Test]
    public void The_pop_of_one_rail_can_land_on_the_next()
    {
        var sim = Sim(Rail(30), Rail(50 + 0.7 * Second));
        var events = Ride(sim, 110);

        events.Select(e => e.Type).Should().Equal(EventType.Grind, EventType.Pop, EventType.Grind, EventType.Pop, EventType.Land);
        events[^1].Score.Should().BeInRange(451, 461, "20 m of the first and 18 m of the second, banked once");
    }
}
