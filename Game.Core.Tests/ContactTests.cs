using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>What the board does when it meets a ramp or an obstacle (docs/design/rules-spec.md, "Ramps and airtime" and "What a crash does").</summary>
public class ContactTests
{
    // A board without weight, which reaches the finger within the step, so a test can put it to the hundredth. SteeringTests has the real one.
    private static readonly GameConfig Config = new() { MaxSpeed = 20, SpeedGain = 0, LateGain = 0, SteerFollow = 120, EdgeGrip = 1e9 };

    private static Simulation Sim(params TrackObject[] objects) => new(Config, new FixedTrack(objects));
    /// <summary>Lip at <paramref name="z"/>, 1 m high there, so the board gets onto its side on the first 0.9 of its 3 m.</summary>
    private static TrackObject Ramp(double z) => new(ObjectType.Ramp, 0, z, 0.19, air: 1 / 0.7);

    private static List<GameEvent> Ride(Simulation sim, double until)
    {
        int first = sim.Events.Count;
        while (sim.Distance < until && sim.State != RiderState.Over) sim.Step(0);
        return sim.Events.Skip(first).ToList();
    }

    [Test]
    public void A_ramp_is_ridden_from_its_front_end_to_its_lip()
    {
        TrackObject ramp = Ramp(30);
        var sim = Sim(ramp);
        Ride(sim, 26.8);
        sim.Ramp.Should().BeNull();
        Ride(sim, 28.5);
        sim.Ramp.Should().BeSameAs(ramp);
        Config.RampTop(ramp, 28.5).Should().BeApproximately(0.5, 1e-9);
        Ride(sim, 30.1);
        sim.State.Should().Be(RiderState.Air);
        sim.Ramp.Should().BeNull();
    }

    [Test]
    public void The_low_part_of_a_ramps_side_lets_the_board_on_and_the_high_part_is_a_crash()
    {
        foreach (var (at, getsOn) in new[] { (27.4, true), (28.5, false) })
        {
            var sim = Sim(Ramp(30));
            sim.Step(0.4);
            Ride(sim, at);
            sim.Step(-0.3);

            sim.Hearts.Should().Be(getsOn ? 3 : 2);
            if (getsOn) { Ride(sim, 30.1); sim.State.Should().Be(RiderState.Air); continue; }
            sim.Events.Should().ContainSingle(e => e.Type == EventType.Crash).Which.What.Should().Be(ObjectType.Ramp);
            sim.X.Should().BeApproximately(0.245, 1e-9, "the side stops the board");
            Ride(sim, 31).Should().NotContain(e => e.Type == EventType.Launch);
            sim.X.Should().BeGreaterThan(0.3, "and pushes it off");
        }
    }

    [Test]
    public void Sliding_off_a_ramps_side_gives_no_jump_and_no_harm()
    {
        var sim = Sim(Ramp(30));
        Ride(sim, 28.5);
        sim.Step(0.4);
        Ride(sim, 35).Should().BeEmpty();
        sim.Ramp.Should().BeNull();
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void A_blinking_rider_passes_through_the_high_side_without_getting_on()
    {
        var sim = Sim(new TrackObject(ObjectType.Rock, 0.5, 20, 0.085), Ramp(30));
        sim.Step(0.62); // a glancing hit, so the rider reaches the ramp while still protected
        Ride(sim, 28.5);
        sim.Invulnerable.Should().BeGreaterThan(0);
        for (int i = 0; i < 3; i++) sim.Step(-sim.X);
        Ride(sim, 32);

        sim.Hearts.Should().Be(2);
        sim.State.Should().Be(RiderState.Ground);
    }

    [Test]
    public void Coming_down_on_a_ramp_rides_it_to_its_lip()
    {
        // 1.4 s at 20 m/s: down at 58 m, on a ramp that starts at 57 m.
        var sim = Sim(new TrackObject(ObjectType.Ramp, 0, 30, 0.19, air: 1.4), Ramp(60));
        Ride(sim, 61).Select(e => e.Type).Should().Equal(EventType.Launch, EventType.Land, EventType.Launch);
    }

    [Test]
    public void A_jump_that_would_end_just_past_a_lip_lands_on_that_ramp_and_keeps_its_air()
    {
        // The first jump lasts to 58 m. At 56 m 0.1 s are left, at 50 m 0.4 s.
        foreach (var (lip, caught) in new[] { (56, true), (50, false) })
        {
            var sim = Sim(new TrackObject(ObjectType.Ramp, 0, 30, 0.19, air: 1.4), Ramp(lip));
            Ride(sim, 30.1);
            // 1.4 s of tricks: they only fit if the air left at the lip still counts.
            foreach (Trick t in new[] { Trick.SpinLeft, Trick.SpinLeft, Trick.Grab }) sim.QueueTrick(t);
            var events = Ride(sim, 60);

            events.Select(e => e.Type).Where(t => t != EventType.Trick)
                .Should().Equal(caught ? new[] { EventType.Land, EventType.Launch } : new[] { EventType.Land });
            events.Single(e => e.Type == EventType.Land).Count.Should().Be(3);
        }
    }

    [Test]
    public void Drifting_over_the_edge_of_a_ramp_by_a_hair_and_back_is_no_crash()
    {
        var sim = Sim(Ramp(30));
        sim.Step(0.244);
        Ride(sim, 28.5);
        sim.Step(0.002);
        sim.Step(-0.003);
        Ride(sim, 30.1).Should().ContainSingle(e => e.Type == EventType.Launch);
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void A_head_on_hit_throws_the_rider_back_a_little_and_the_run_goes_on()
    {
        var sim = Sim(new TrackObject(ObjectType.Rock, 0, 30, 0.085));
        Ride(sim, 30);
        double hit = sim.Distance, back = hit;
        sim.Speed.Should().BeApproximately(-4, 1e-9);
        for (int i = 0; i < 120; i++) { sim.Step(0); back = Math.Min(back, sim.Distance); }

        (hit - back).Should().BeInRange(0.7, 1.1);
        sim.X.Should().Be(0);
        Ride(sim, 60).Should().BeEmpty("the rock is passed before the protection ends");
        sim.Hearts.Should().Be(2);
        sim.Score.Should().BeApproximately(sim.Distance, 1e-9, "the metres slid back are not paid twice");
    }

    [Test]
    public void A_glancing_hit_keeps_most_of_the_speed_and_pushes_to_the_side_it_was_on()
    {
        foreach (int side in new[] { -1, 1 })
        {
            var sim = Sim(new TrackObject(ObjectType.Tree, 0, 30, 0.085));
            sim.Step(side * 0.13); // the touch reaches 0.14
            Ride(sim, 30);
            sim.Speed.Should().BeGreaterThan(16);
            Ride(sim, 40);
            (sim.X * side).Should().BeGreaterThan(0.18);
        }
    }

    [Test]
    public void A_barrier_is_flat_so_only_its_ends_can_be_grazed()
    {
        foreach (var (x, glancing) in new[] { (0.35, false), (0.45, true) })
        {
            var sim = Sim(new TrackObject(ObjectType.Barrier, 0, 30, 0.4));
            sim.Step(x);
            Ride(sim, 30);
            sim.Hearts.Should().Be(2);
            (sim.Speed > 12).Should().Be(glancing);
        }
    }
}
