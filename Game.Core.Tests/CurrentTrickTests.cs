using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class CurrentTrickTests
{
    [Test]
    public void The_running_trick_and_its_progress_follow_the_queue()
    {
        var sim = new Simulation(new GameConfig(), new FixedTrack(new TrackObject(ObjectType.Ramp, 0, 10, 0.19, air: 1.4)));
        while (sim.State == RiderState.Ground) sim.Step(0);
        sim.CurrentTrick.Should().BeNull();

        sim.QueueTrick(Trick.Grab).Should().BeTrue();
        sim.QueueTrick(Trick.SpinLeft).Should().BeTrue();
        sim.CurrentTrick.Should().Be(Trick.Grab);

        for (int i = 0; i < 18; i++) sim.Step(0); // 0.15 s of a 0.30 s grab
        sim.TrickProgress.Should().BeApproximately(0.5, 1e-9);

        for (int i = 0; i < 18; i++) sim.Step(0); // grab done, spin starts
        sim.CurrentTrick.Should().Be(Trick.SpinLeft);
        sim.TrickProgress.Should().BeApproximately(0, 1e-9);

        while (sim.State == RiderState.Air) sim.Step(0);
        sim.CurrentTrick.Should().BeNull();
        sim.TrickProgress.Should().Be(0);
    }
}
