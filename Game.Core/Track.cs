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

        /// <summary>
        /// Appends the objects that <see cref="Extend"/> will hand out next, up to there: the same ones, which it still hands out later.
        /// Only for the eye. However far somebody looks, the run stays the same.
        /// </summary>
        void Peek(double upTo, List<TrackObject> objects);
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

        public void Peek(double upTo, List<TrackObject> into)
        {
            for (int i = next; i < objects.Length && objects[i].Z <= upTo; i++) into.Add(objects[i]);
        }
    }

    /// <summary>
    /// The prototype's endless track: rows of ramps, coins, rails or obstacles picked by chance, wider apart as speed rises.
    /// Left out: snowballs and heart pickups (not in milestone 1). One instance per run.
    /// The same seed gives the same track, however the run is played.
    /// Chances, sizes and distances are in <see cref="GameConfig"/>; how a row is laid out (sideways positions, coins per line) is here.
    /// </summary>
    public sealed class RowTrack : ITrackSource
    {
        private const double CoinSpacing = 2.4;
        private const double CoinLead = 3; // coins beside a ramp start this far before it

        private readonly IRandom random;
        private readonly GameConfig cfg;
        private readonly double crowding, crowdedAt;
        private double nextRow = 30;
        private readonly Queue<(double Z, List<TrackObject> Objects)> peeked = new Queue<(double, List<TrackObject>)>(); // rows laid out but not handed out yet
        private int rows;
        private int lines;
        private double coinsUntil; // where the last coin line ends
        private readonly List<TrackObject> rails = new List<TrackObject>(); // that later rows may still overlap

        /// <param name="crowding">How much closer the rows get, per metre: 0.001 puts twice as many on the track at 1,000 m, three times at 2,000 m.</param>
        /// <param name="crowdedAt">The metres from which on they stay as close as they are.</param>
        public RowTrack(IRandom random, GameConfig config, double crowding = 0, double crowdedAt = double.PositiveInfinity)
        {
            this.crowding = crowding;
            this.crowdedAt = crowdedAt;
            this.random = random;
            cfg = config.Clone();
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            LayOut(upTo);
            while (peeked.Count > 0 && peeked.Peek().Z - CoinLead <= upTo) into.AddRange(peeked.Dequeue().Objects);
        }

        public void Peek(double upTo, List<TrackObject> into)
        {
            LayOut(upTo);
            foreach (var row in peeked)
            {
                if (row.Z - CoinLead > upTo) return;
                into.AddRange(row.Objects);
            }
        }

        private void LayOut(double upTo)
        {
            while (nextRow - CoinLead <= upTo)
            {
                var row = new List<TrackObject>();
                peeked.Enqueue((nextRow, row));
                double length = Row(nextRow, row);
                double gap = Between(cfg.RowGapMin, cfg.RowGapMax) * Math.Sqrt(cfg.CruiseAt(nextRow) / cfg.BaseSpeed) / (1 + crowding * Math.Min(nextRow, crowdedAt));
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
                case 4:
                    if (cfg.RampRows > 0) into.Add(new TrackObject(ObjectType.Ramp, 0, z, cfg.MediumRamp.Half, cfg.MediumRamp.Air)); // else nothing
                    return 0;
                case 2: return CoinLine(-0.3, 0.3, z, 5, 0, into);
                case 3: Rock(0, z, into); return 0;
            }
            rails.RemoveAll(o => o.Z + o.Length < z - CoinLead);
            double railRows = z > cfg.RailsFrom ? cfg.RailRows : 0;
            double r = random.NextDouble() * (cfg.RampRows + cfg.CoinRows + cfg.HazardRows + railRows);
            if (r < cfg.RampRows) { RampRow(z, into); return 0; }
            if (r < cfg.RampRows + cfg.CoinRows) return CoinRow(z, into);
            if (r >= cfg.RampRows + cfg.CoinRows + cfg.HazardRows) return RailRow(z, into);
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
            TrackObject? ramp = Ramp(size < cfg.SmallShare ? cfg.SmallRamp : cfg.MediumRamp, x, z, into);
            if (z > cfg.RailsFrom && Chance(cfg.LandingRail))
            {
                // A rail where the jump comes down: it starts before the landing of a clipped ramp and ends well after a perfect one.
                double off = Between(-0.25, 0.25);
                if (ramp == null) return;
                double jump = cfg.CruiseAt(z) * ramp.Air;
                Rail(Clamp(x + off, 0.85), z + jump * cfg.LandingRailStart,
                    jump * cfg.LandingRailShare + cfg.LandingRailExtra, into);
                return;
            }

            double other = x > 0 ? -1 : 1;
            if (Chance(cfg.RampCoins))
            {
                // coins on the far side: take the jump or take the line
                double coins = other * Between(0.45, 0.8);
                CoinLine(coins, coins, z - CoinLead, 4, 0, into);
            }
            else if (Chance(cfg.RampRock)) Rock(x + other * Between(0.5, 0.8), z, into);
        }

        /// <summary>A rail on its own with a few coins on it.</summary>
        private double RailRow(double z, List<TrackObject> into)
        {
            double x = Between(-0.8, 0.8), length = Between(cfg.RailMin, cfg.RailMax);
            if (Rail(x, z, length, into)) CoinLine(x, x, z + 3, 4, 0, into, onRail: true);
            return length * 0.5;
        }

        private bool Rail(double x, double z, double length, List<TrackObject> into)
        {
            var rail = new TrackObject(ObjectType.Rail, x, z, cfg.RailHalf, air: cfg.RailAir(length), length: length);
            if (z < coinsUntil) return false; // the end of a coin line may lie in this row
            if (!Place(rail, into)) return false;
            rails.Add(rail);
            return true;
        }

        /// <summary>
        /// Adds the object unless it would stand on or right beside a rail of an earlier row: the rider can neither steer
        /// off a rail nor cross it, so what is next to one must leave room.
        /// </summary>
        private bool Place(TrackObject o, List<TrackObject> into)
        {
            if (NearRail(o)) return false;
            into.Add(o);
            return true;
        }

        private bool NearRail(TrackObject o)
        {
            foreach (TrackObject rail in rails)
                if (o.Z + o.Length > rail.Z - cfg.RailClearBefore && o.Z < rail.Z + rail.Length
                    && Math.Abs(o.X - rail.X) < o.Half + rail.Half + cfg.RailClear) return true;
            return false;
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
                Place(new TrackObject(ObjectType.Barrier, Side() * (1 - half), z, half), into);
            }
            else if (z > cfg.BarrierFrom && r < cfg.SideBarrier + cfg.GapBarrier)
            {
                // two barriers with a gap to thread
                double gapHalf = cfg.BarrierGapHalf;
                double gap = Between(-0.5, 0.5);
                double left = (gap - gapHalf + 1) / 2, right = (1 - gap - gapHalf) / 2;
                Place(new TrackObject(ObjectType.Barrier, -1 + left, z, left), into);
                Place(new TrackObject(ObjectType.Barrier, 1 - right, z, right), into);
            }
            else if (r < 1 - cfg.RockShare)
            {
                int count = 2 + (Chance(cfg.ThirdTree) ? 1 : 0) + (z > cfg.FourthTreeFrom && Chance(cfg.FourthTree) ? 1 : 0);
                foreach (double x in Spread(count, 0.3))
                    Place(new TrackObject(ObjectType.Tree, x, z + random.NextDouble() * 3, cfg.TreeHalf), into);
            }
            else
            {
                int count = 1 + (Chance(cfg.SecondRock) ? 1 : 0) + (z > cfg.ThirdRockFrom && Chance(cfg.ThirdRock) ? 1 : 0);
                foreach (double x in Spread(count, 0.34)) Rock(x, z, into);
            }
        }

        // Ramps of one size differ in airtime. The view draws a ramp taller the more air it gives.
        private TrackObject? Ramp(RampDef size, double x, double z, List<TrackObject> into)
        {
            var ramp = new TrackObject(ObjectType.Ramp, x, z, size.Half, size.Air * Between(1 - cfg.RampAirSpread, 1 + cfg.RampAirSpread));
            return Place(ramp, into) ? ramp : null;
        }

        private void LargeRamp(double x, double z, List<TrackObject> into)
        {
            if (Ramp(cfg.LargeRamp, x, z, into) == null) return;
            Rock(x - 0.32, z, into);
            Rock(x + 0.32, z, into);
        }

        private void Rock(double x, double z, List<TrackObject> into)
        {
            if (Math.Abs(x) <= 1) Place(new TrackObject(ObjectType.Rock, x, z, cfg.RockHalf), into);
        }

        /// <summary>
        /// Adds a line of coins and returns the least distance to the next row, which may overlap its end.
        /// A line that would lead into a rail's side is left out whole, or its bonus could not be reached.
        /// </summary>
        private double CoinLine(double from, double to, double z, int count, double wave, List<TrackObject> into, bool onRail = false)
        {
            int first = into.Count;
            lines++;
            for (int i = 0; i < count; i++)
            {
                double u = i / (count - 1.0);
                double x = Clamp(from + (to - from) * u + Sine(u) * wave, 0.92);
                var coin = new TrackObject(ObjectType.Coin, x, z + i * CoinSpacing, cfg.CoinHalf, line: lines, lineSize: count);
                if (onRail) into.Add(coin);
                else if (!Place(coin, into)) { into.RemoveRange(first, into.Count - first); break; }
            }
            coinsUntil = z + (count - 1) * CoinSpacing;
            return (count - 1) * CoinSpacing * 0.6;
        }

        /// <summary>
        /// The sine of a turn, from 0 to 1. Not <see cref="Math.Sin"/>: that comes from each platform's own maths library, and the
        /// phone and the server must place a coin on the same bit. Additions and multiplications are the same everywhere.
        /// </summary>
        public static double Sine(double turn)
        {
            double x = (turn < 0.25 ? turn : turn < 0.75 ? 0.5 - turn : turn - 1) * (2 * Math.PI); // -90 to 90 degrees, where the series is short
            double xx = x * x, sum = 1.0 / 6227020800; // 13!
            sum = sum * xx - 1.0 / 39916800;
            sum = sum * xx + 1.0 / 362880;
            sum = sum * xx - 1.0 / 5040;
            sum = sum * xx + 1.0 / 120;
            sum = sum * xx - 1.0 / 6;
            return sum * xx * x + x;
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
