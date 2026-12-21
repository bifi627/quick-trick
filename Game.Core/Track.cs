using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>Where the track comes from. The rules only ever see plain objects, whoever made them.</summary>
    public interface ITrackSource
    {
        /// <summary>
        /// Appends every object up to <paramref name="upTo"/> metres that has not been handed out yet.
        /// May hand out objects a little further on, so that a coin line always arrives whole.
        /// </summary>
        void Extend(double upTo, List<TrackObject> objects);
    }

    /// <summary>A track given as a list. One instance per run: it remembers how far it has been handed out.</summary>
    public sealed class FixedTrack : ITrackSource
    {
        private readonly TrackObject[] objects;
        private int next;

        public FixedTrack(params TrackObject[] objects)
        {
            this.objects = (TrackObject[])objects.Clone();
            Array.Sort(this.objects, (a, b) => a.Z.CompareTo(b.Z));
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            while (next < objects.Length && objects[next].Z <= upTo) into.Add(objects[next++]);
        }
    }

    /// <summary>
    /// The prototype's endless track: rows of ramps, coins or obstacles picked by chance, wider apart as speed rises.
    /// Left out: rails, snowballs and heart pickups (not in milestone 1). One instance per run.
    /// The same seed gives the same track, however the run is played.
    /// Chances, sizes and distances are in <see cref="GameConfig"/>; how a row is laid out (sideways positions, coins per line) is here.
    /// </summary>
    public sealed class RowTrack : ITrackSource
    {
        private const double CoinSpacing = 2.4;
        private const double CoinLead = 3; // coins beside a ramp start this far before it

        private readonly IRandom random;
        private readonly GameConfig cfg;
        private double nextRow = 30;
        private int rows;
        private int lines;

        public RowTrack(IRandom random, GameConfig config)
        {
            this.random = random;
            cfg = config.Clone();
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            while (nextRow - CoinLead <= upTo)
            {
                double length = Row(nextRow, into);
                double gap = Between(cfg.RowGapMin, cfg.RowGapMax) * Math.Sqrt(cfg.CruiseAt(nextRow) / cfg.BaseSpeed);
                nextRow += Math.Max(gap, length);
            }
        }

        /// <summary>Adds one row and returns the least distance to the next one.</summary>
        private double Row(double z, List<TrackObject> into)
        {
            // Every run opens the same way: ramp, coins, rock, ramp.
            switch (++rows)
            {
                case 1:
                case 4: into.Add(new TrackObject(ObjectType.Ramp, 0, z, cfg.MediumRamp.Half, cfg.MediumRamp.Air)); return 0;
                case 2: return CoinLine(-0.3, 0.3, z, 5, 0, into);
                case 3: Rock(0, z, into); return 0;
            }
            double r = random.NextDouble() * (cfg.RampRows + cfg.CoinRows + cfg.HazardRows);
            if (r < cfg.RampRows) { RampRow(z, into); return 0; }
            if (r < cfg.RampRows + cfg.CoinRows) return CoinRow(z, into);
            HazardRow(z, into);
            return 0;
        }

        private void RampRow(double z, List<TrackObject> into)
        {
            if (Chance(cfg.RampPair))
            {
                // a choice: small ramp on one side, large one on the other
                double side = Side();
                Ramp(cfg.SmallRamp, side * Between(0.35, 0.75), z, into);
                LargeRamp(-side * Between(0.35, 0.65), z, into);
                return;
            }
            double size = random.NextDouble();
            double x = Between(-0.68, 0.68);
            if (size >= cfg.SmallShare + cfg.MediumShare) { LargeRamp(x, z, into); return; }
            Ramp(size < cfg.SmallShare ? cfg.SmallRamp : cfg.MediumRamp, x, z, into);

            double other = x > 0 ? -1 : 1;
            if (Chance(cfg.RampCoins))
            {
                // coins on the far side: take the jump or take the line
                double coins = other * Between(0.45, 0.8);
                CoinLine(coins, coins, z - CoinLead, 4, 0, into);
            }
            else if (Chance(cfg.RampRock)) Rock(x + other * Between(0.5, 0.8), z, into);
        }

        private double CoinRow(double z, List<TrackObject> into)
        {
            double x = Between(-0.8, 0.8), shape = random.NextDouble();
            int count = 5 + (int)(random.NextDouble() * 4);
            if (shape < cfg.StraightCoins) return CoinLine(x, x, z, count, 0, into);
            if (shape < cfg.StraightCoins + cfg.DiagonalCoins) return CoinLine(x, Clamp(x + Side() * Between(0.5, 1.1), 0.85), z, count, 0, into);
            return CoinLine(x * 0.5, x * 0.5, z, count + 2, 0.4, into);
        }

        private void HazardRow(double z, List<TrackObject> into)
        {
            double r = random.NextDouble();
            if (z > cfg.BarrierFrom && r < cfg.SideBarrier)
            {
                // closes one side
                double half = Between(cfg.SideBarrierHalfMin, cfg.SideBarrierHalfMax);
                into.Add(new TrackObject(ObjectType.Barrier, Side() * (1 - half), z, half));
            }
            else if (z > cfg.BarrierFrom && r < cfg.SideBarrier + cfg.GapBarrier)
            {
                // two barriers with a gap to thread
                double gapHalf = cfg.BarrierGapHalf;
                double gap = Between(-0.5, 0.5);
                double left = (gap - gapHalf + 1) / 2, right = (1 - gap - gapHalf) / 2;
                into.Add(new TrackObject(ObjectType.Barrier, -1 + left, z, left));
                into.Add(new TrackObject(ObjectType.Barrier, 1 - right, z, right));
            }
            else if (r < 1 - cfg.RockShare)
            {
                int count = 2 + (Chance(cfg.ThirdTree) ? 1 : 0) + (z > cfg.FourthTreeFrom && Chance(cfg.FourthTree) ? 1 : 0);
                foreach (double x in Spread(count, 0.3))
                    into.Add(new TrackObject(ObjectType.Tree, x, z + random.NextDouble() * 3, cfg.TreeHalf));
            }
            else
            {
                int count = 1 + (Chance(cfg.SecondRock) ? 1 : 0) + (z > cfg.ThirdRockFrom && Chance(cfg.ThirdRock) ? 1 : 0);
                foreach (double x in Spread(count, 0.34)) Rock(x, z, into);
            }
        }

        // Ramps of one size differ in airtime. The view draws a ramp taller the more air it gives.
        private void Ramp(RampDef size, double x, double z, List<TrackObject> into) =>
            into.Add(new TrackObject(ObjectType.Ramp, x, z, size.Half, size.Air * Between(1 - cfg.RampAirSpread, 1 + cfg.RampAirSpread)));

        private void LargeRamp(double x, double z, List<TrackObject> into)
        {
            Ramp(cfg.LargeRamp, x, z, into);
            Rock(x - 0.32, z, into);
            Rock(x + 0.32, z, into);
        }

        private void Rock(double x, double z, List<TrackObject> into)
        {
            if (Math.Abs(x) <= 1) into.Add(new TrackObject(ObjectType.Rock, x, z, cfg.RockHalf));
        }

        /// <summary>Adds a line of coins and returns the least distance to the next row, which may overlap its end.</summary>
        private double CoinLine(double from, double to, double z, int count, double wave, List<TrackObject> into)
        {
            lines++;
            for (int i = 0; i < count; i++)
            {
                double u = i / (count - 1.0);
                double x = Clamp(from + (to - from) * u + Math.Sin(u * Math.PI * 2) * wave, 0.92);
                into.Add(new TrackObject(ObjectType.Coin, x, z + i * CoinSpacing, cfg.CoinHalf, line: lines, lineSize: count));
            }
            return (count - 1) * CoinSpacing * 0.6;
        }

        /// <summary>Up to <paramref name="count"/> positions, each further than <paramref name="apart"/> from the others.</summary>
        private List<double> Spread(int count, double apart)
        {
            var xs = new List<double>();
            for (int tries = 0; xs.Count < count && tries < 30; tries++)
            {
                double x = Between(-0.95, 0.95);
                if (xs.TrueForAll(other => Math.Abs(other - x) > apart)) xs.Add(x);
            }
            return xs;
        }

        private bool Chance(double p) => random.NextDouble() < p;
        private double Side() => Chance(0.5) ? -1 : 1;
        private double Between(double min, double max) => min + random.NextDouble() * (max - min);
        private static double Clamp(double x, double limit) => Math.Max(-limit, Math.Min(limit, x));
    }

    /// <summary>The only source of randomness allowed in the rules and in track generation.</summary>
    public interface IRandom
    {
        /// <summary>A value from 0 (inclusive) to 1 (exclusive).</summary>
        double NextDouble();
    }

    /// <summary>The same generator the prototype's golden cases and simulated playtests use, so seeds carry over.</summary>
    public sealed class SeededRandom : IRandom
    {
        private uint seed;

        public SeededRandom(uint seed)
        {
            this.seed = seed;
        }

        public double NextDouble()
        {
            unchecked { seed = seed * 1664525u + 1013904223u; }
            return seed / 4294967296.0;
        }
    }
}
