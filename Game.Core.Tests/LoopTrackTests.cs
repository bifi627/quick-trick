using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class LoopTrackTests
{
    [Test]
    public void The_pattern_repeats_every_lap_with_its_own_coin_lines()
    {
        var track = new LoopTrack(100,
            new TrackObject(ObjectType.Coin, 0, 60, 0.085, line: 1, lineSize: 1),
            new TrackObject(ObjectType.Ramp, 0.2, 10, 0.19, air: 1.4));
        var objects = new List<TrackObject>();

        track.Extend(50, objects);
        track.Extend(260, objects); // handed out in pieces, nothing twice

        objects.Select(o => o.Z).Should().Equal(10, 60, 110, 160, 210, 260);
        objects[4].Air.Should().Be(1.4);
        objects.Where(o => o.Type == ObjectType.Coin).Select(o => o.Line).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void A_hands_off_grey_box_run_passes_the_first_lap_and_ends()
    {
        var sim = new Simulation(new GameConfig(), LoopTrack.GreyBox());
        for (int i = 0; i < 120 * 300 && sim.State != RiderState.Over; i++) sim.Step(0);

        sim.State.Should().Be(RiderState.Over);
        sim.Distance.Should().BeGreaterThan(220);
    }
}
