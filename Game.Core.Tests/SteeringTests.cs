using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>The board's sideways weight (docs/design/rules-spec.md, "Steering").</summary>
public class SteeringTests
{
    private static Simulation Sim(params TrackObject[] objects) => new(new GameConfig(), new FixedTrack(objects));

    private static List<double> Ride(Simulation sim, double seconds, double dragPerStep = 0)
    {
        var xs = new List<double>();
        for (int i = 0; i < seconds * 120; i++) { sim.Step(dragPerStep); xs.Add(sim.X); }
        return xs;
    }

    [Test]
    public void A_flick_is_followed_with_a_delay_arrives_in_full_and_never_swings_past()
    {
        foreach (double flick in new[] { 0.1, -0.1, 0.9 })
        {
            var sim = Sim();
            sim.Step(flick);
            Math.Abs(sim.X).Should().BeLessThan(0.01, "the board has to get moving first");
            List<double> xs = Ride(sim, 0.6);

            xs[^1].Should().BeApproximately(flick, 0.001);
            xs.Max(Math.Abs).Should().BeLessThan(Math.Abs(flick) + 0.005);
        }
    }

    [Test]
    public void The_board_glides_on_for_a_moment_when_the_finger_stops()
    {
        var sim = Sim();
        double x = Ride(sim, 0.25, 0.01)[^1]; // 1.2 half-widths per second
        List<double> after = Ride(sim, 0.4);

        (after[0] - x).Should().BeGreaterThan(0.005, "it does not stop dead");
        after[^1].Should().BeApproximately(0.3, 0.001, "and ends where the finger is");
    }

    [Test]
    public void A_sideways_glide_carries_on_through_the_takeoff()
    {
        var sim = Sim(new TrackObject(ObjectType.Ramp, 0.2, 20, 0.19, air: 1.4));
        while (sim.State == RiderState.Ground) sim.Step(sim.Distance > 17.5 ? 0.008 : 0);
        double lip = sim.X;
        sim.Step(0);
        (sim.X - lip).Should().BeGreaterThan(0.005);
    }

    [Test]
    public void A_crash_takes_the_sideways_speed_and_the_finger_starts_from_there()
    {
        var sim = Sim(new TrackObject(ObjectType.Barrier, 0, 20, 0.6));
        while (sim.Hearts == 3) sim.Step(sim.Distance > 19 ? 0.02 : 0);
        double hit = sim.X;
        hit.Should().BeGreaterThan(0);
        Ride(sim, 1);
        sim.X.Should().Be(hit, "a head-on hit pushes to no side");
    }
}
