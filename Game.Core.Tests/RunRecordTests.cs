using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class RunRecordTests
{
    [Test]
    public void A_run_is_counted_and_its_points_add_up()
    {
        // Straight on: a jump, a coin line, a second jump, then rocks until the run is over.
        var sim = new Simulation(new GameConfig(), new FixedTrack(
            new TrackObject(ObjectType.Ramp, 0, 10, 0.19, air: 1.4),
            new TrackObject(ObjectType.Coin, 0, 60, 0.085, line: 1, lineSize: 2),
            new TrackObject(ObjectType.Coin, 0, 62, 0.085, line: 1, lineSize: 2),
            new TrackObject(ObjectType.Ramp, 0, 70, 0.19, air: 1.4),
            new TrackObject(ObjectType.Rock, 0, 200, 0.085),
            new TrackObject(ObjectType.Tree, 0, 300, 0.06)));
        var record = new RunRecord();
        int jump = 0;
        bool wasAir = false;
        while (sim.State != RiderState.Over && sim.Time < 60)
        {
            sim.Step(0);
            bool air = sim.State == RiderState.Air;
            if (air && !wasAir)
            {
                sim.QueueTrick(Trick.Flip);
                sim.QueueTrick(jump++ == 0 ? Trick.Grab : Trick.Flip); // the second flip never fits
            }
            wasAir = air;
            record.Add(sim.Events);
            sim.Events.Clear();
        }
        record.Finish(sim);

        sim.State.Should().Be(RiderState.Over);
        record.Jumps.Should().Be(2);
        record.PerfectHits.Should().Be(2);
        record.Clean.Should().Be(1);
        record.TricksLanded.Should().Be(2);
        record.LongestCombo.Should().Be(2);
        record.TrickPoints.Should().Be(875);
        record.BestJump.Should().Be(875);
        record.Coins.Should().Be(2);
        record.FullLines.Should().Be(1);
        record.CoinPoints.Should().Be((40 + 40 + 200) * 2, "the first landing raised the multiplier to 2");
        record.Bails.Should().Be(1);
        record.Crashes.Should().Be(2);
        record.EndedBy.Should().Be("Tree");
        record.ShortBy.Should().Be(0);
        record.Score.Should().BeCloseTo(record.TrickPoints + record.CoinPoints + record.Metres, 1);
    }
}
