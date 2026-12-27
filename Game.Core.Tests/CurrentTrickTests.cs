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

    [Test]
    public void The_open_combo_counts_up_to_what_its_landing_pays_before_the_multiplier()
    {
        var cfg = new GameConfig();
        var sim = new Simulation(cfg, new FixedTrack(new TrackObject(ObjectType.Ramp, 0, 10, 0.19, air: 1.4), new TrackObject(ObjectType.Ramp, 0, 60, 0.19, air: 3)));
        double grab = cfg.Def(Trick.Grab).Points, spin = cfg.Def(Trick.SpinLeft).Points;

        Jump(Trick.Grab);
        for (int i = 0; i < 18; i++) sim.Step(0);
        sim.ComboPoints.Should().BeApproximately(grab / 2, 1e-6, "half of the running trick is done");
        Land().Should().Be((int)grab);

        // At x2: a second kind of trick raises the first one too, and a repeat is worth less.
        Jump(Trick.Grab, Trick.SpinLeft, Trick.SpinLeft);
        double last = 0;
        while (sim.State == RiderState.Air && sim.CurrentTrick != null)
        {
            sim.ComboPoints.Should().BeGreaterThanOrEqualTo(last, "it only grows");
            last = sim.ComboPoints;
            sim.Step(0);
        }
        double all = (grab + spin + spin * cfg.RepeatDecay) * (1 + cfg.ChainBonus);
        sim.State.Should().Be(RiderState.Air, "all three fit into the jump");
        sim.ComboPoints.Should().BeApproximately(all, 1e-6);
        Land().Should().Be((int)(all * 2 + 0.5));

        void Jump(params Trick[] tricks)
        {
            while (sim.State != RiderState.Air) sim.Step(0);
            sim.ComboPoints.Should().Be(0, "a new combo is empty");
            foreach (Trick trick in tricks) sim.QueueTrick(trick).Should().BeTrue();
        }

        int Land()
        {
            sim.Events.Clear();
            while (sim.State == RiderState.Air) sim.Step(0);
            return sim.Events.Single(e => e.Type == EventType.Land).Score;
        }
    }
}
