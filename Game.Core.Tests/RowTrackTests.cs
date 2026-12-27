using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

public class RowTrackTests
{
    // Neighbouring seeds give nearly the same first draw, so spread them over the whole range.
    private static IEnumerable<uint> Seeds(uint count)
    {
        for (uint i = 0; i < count; i++) yield return unchecked(i * 2654435769u);
    }

    private static List<TrackObject> Build(uint seed, double length, double piece)
    {
        var track = new RowTrack(new SeededRandom(seed), new GameConfig());
        var objects = new List<TrackObject>();
        for (double z = 0; z < length; z += piece) track.Extend(z, objects);
        track.Extend(length, objects);
        return objects;
    }

    private static IEnumerable<(ObjectType, double, double, double, double, int, int)> Values(List<TrackObject> objects) =>
        objects.Select(o => (o.Type, o.X, o.Z, o.Half, o.Air, o.Line, o.LineSize));

    [Test]
    public void The_same_seed_gives_the_same_track_and_another_seed_a_different_one()
    {
        // Handed out in small and in large pieces: the player's speed must not change the track.
        Values(Build(7, 3000, 0.2)).Should().Equal(Values(Build(7, 3000, 500)));
        Values(Build(7, 3000, 500)).Should().NotEqual(Values(Build(8, 3000, 500)));
    }

    /// <summary>The view looks to the end of the fog. A ranked run is replayed on the server, where nobody looks.</summary>
    [Test]
    public void Looking_ahead_shows_what_will_come_and_changes_nothing_in_a_run()
    {
        foreach (uint seed in Seeds(20))
        {
            var config = new GameConfig { Hearts = 50 };
            Simulation Start() => new(config, new RowTrack(new SeededRandom(seed), config));
            Simulation looked = Start(), blind = Start();
            var coming = new List<TrackObject>();
            var seen = new HashSet<TrackObject>(looked.Objects);
            int came = 0;
            for (int i = 0; i < 120 * 60; i++)
            {
                coming.Clear();
                looked.Peek(150 + i % 100, coming);
                seen.UnionWith(coming);
                foreach (Simulation sim in new[] { looked, blind }) sim.Step(((i / 100) % 3 - 1) * 0.004);
                if (i % 120 != 0) continue;
                coming.Max(o => o.Z).Should().BeGreaterThan(looked.Distance + 100);
                looked.Objects.Should().OnlyHaveUniqueItems();
                foreach (TrackObject o in looked.Objects) { seen.Should().Contain(o, "it was shown before the rules had it"); came++; }
                looked.StateHash().Should().Be(blind.StateHash(), $"seed {seed}, step {i}");
            }
            came.Should().BePositive();
            looked.StateHash().Should().Be(blind.StateHash(), $"seed {seed}");
        }
    }

    [Test]
    public void Every_run_opens_with_a_ramp_coins_a_rock_and_a_ramp()
    {
        foreach (uint seed in Seeds(200))
            Build(seed, 200, 200).Take(8).Select(o => o.Type).Should().Equal(
                ObjectType.Ramp, ObjectType.Coin, ObjectType.Coin, ObjectType.Coin, ObjectType.Coin, ObjectType.Coin,
                ObjectType.Rock, ObjectType.Ramp);
    }

    [Test]
    public void Tracks_are_well_formed_and_never_closed_across_the_slope()
    {
        double rider = new GameConfig().RiderHalf;
        foreach (uint seed in Seeds(500))
        {
            List<TrackObject> objects = Build(seed, 4000, 4000);
            objects.Should().OnlyContain(o => Math.Abs(o.X) <= 1 && o.Half > 0);
            objects.Select(o => o.Type).Distinct().Should().HaveCount(6, "seed {0} should use every object type", seed);
            objects.Where(o => o.Type == ObjectType.Barrier).Should().OnlyContain(o => o.Z > 250);
            foreach (var line in objects.Where(o => o.Line != 0).GroupBy(o => o.Line))
                line.Should().OnlyContain(o => o.LineSize == line.Count());

            // Hazards of one row lie within 3 m, rows at least 11 m apart.
            List<TrackObject> hazards = objects.Where(o => o.Type is ObjectType.Rock or ObjectType.Tree or ObjectType.Barrier).ToList();
            foreach (TrackObject first in hazards)
            {
                var row = hazards.Where(o => o.Z >= first.Z && o.Z <= first.Z + 3).ToList();
                bool open = Enumerable.Range(-100, 201).Any(i => row.All(o => Math.Abs(o.X - i / 100.0) >= o.Half + rider));
                open.Should().BeTrue("seed {0} must leave a way through at {1} m", seed, first.Z);
            }
        }
    }

    [Test]
    public void Rails_start_after_the_opening_have_free_sides_and_pop_higher_the_longer_they_are()
    {
        double riderWidth = 2 * new GameConfig().RiderHalf;
        var lengthAndAir = new List<(double Length, double Air)>();
        int behindRamps = 0;
        foreach (uint seed in Seeds(150))
        {
            List<TrackObject> objects = Build(seed, 4000, 4000);
            foreach (TrackObject rail in objects.Where(o => o.Type == ObjectType.Rail))
            {
                rail.Z.Should().BeGreaterThan(250);
                lengthAndAir.Add((rail.Length, rail.Air));
                if (objects.Any(o => o.Type == ObjectType.Ramp && o.Z < rail.Z && o.Z > rail.Z - 50 && Math.Abs(o.X - rail.X) <= 0.25)) behindRamps++;

                // The rider can neither cross a rail nor leave it, so there must be room between it and whatever is beside it.
                List<TrackObject> beside = objects.Where(o => o != rail && o.Z + o.Length > rail.Z && o.Z < rail.Z + rail.Length).ToList();
                beside.Where(o => o.Type != ObjectType.Coin).Should().OnlyContain(
                    o => Math.Abs(o.X - rail.X) - o.Half - rail.Half > riderWidth, "seed {0}, rail at {1} m", seed, rail.Z);
                // Coins lie on the rail or clear of it, never where fetching one means hitting the side.
                beside.Where(o => o.Type == ObjectType.Coin).Should().OnlyContain(
                    o => o.X == rail.X || Math.Abs(o.X - rail.X) - rail.Half > riderWidth, "seed {0}, rail at {1} m", seed, rail.Z);
            }
        }
        lengthAndAir.Should().HaveCountGreaterThan(1500);
        behindRamps.Should().BeGreaterThan(300, "some rails wait where a jump comes down");
        lengthAndAir.Sort();
        lengthAndAir.Select(r => r.Air).Should().BeInAscendingOrder();
        lengthAndAir[0].Air.Should().BeInRange(0.6, 0.62);
        lengthAndAir[^1].Air.Should().Be(1.2);
    }

    [Test]
    public void Hands_off_runs_survive_the_opening_and_end()
    {
        foreach (uint seed in Seeds(500))
        {
            var config = new GameConfig();
            var sim = new Simulation(config, new RowTrack(new SeededRandom(seed), config));
            for (int i = 0; i < 120 * 4; i++) sim.Step(0);
            sim.Hearts.Should().Be(config.Hearts, "the opening is harmless with seed {0}", seed);
            for (int i = 0; i < 120 * 600 && sim.State != RiderState.Over; i++) sim.Step(0);
            sim.State.Should().Be(RiderState.Over, "seed {0} must end", seed);
        }
    }
}
