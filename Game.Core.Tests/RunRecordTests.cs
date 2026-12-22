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

    [Test]
    public void Points_from_a_rail_without_a_trick_count_as_combo_points_not_as_coins()
    {
        var sim = new Simulation(new GameConfig(), new FixedTrack(new TrackObject(ObjectType.Rail, 0, 30, 0.07, air: 0.8, length: 20)));
        var record = new RunRecord();
        while (sim.Distance < 90) sim.Step(0);
        record.Add(sim.Events);
        record.Finish(sim);

        record.Rails.Should().Be(1);
        record.TrickPoints.Should().BeInRange(238, 243);
        record.CoinPoints.Should().Be(0);
        record.Clean.Should().Be(0, "no trick was landed");
        record.Jumps.Should().Be(0, "a pop is not a ramp jump, or it would spoil the share of perfect hits");
    }
}
