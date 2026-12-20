using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>Where the track comes from. The rules only ever see plain objects, whoever made them.</summary>
    public interface ITrackSource
    {
        /// <summary>Appends every object up to <paramref name="upTo"/> metres that has not been handed out yet.</summary>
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
    /// An endless track: the same pattern again every <c>length</c> metres. One instance per run.
    /// Stands in until the chunk generator exists (milestone 1, step 3).
    /// </summary>
    public sealed class LoopTrack : ITrackSource
    {
        private const int LineIdsPerLap = 1000; // keeps coin lines of different laps apart

        private readonly TrackObject[] pattern;
        private readonly double length;
        private int next; // counts across laps: lap = next / pattern.Length

        /// <param name="length">Metres per lap. Every object's Z must lie in 0 (inclusive) to length (exclusive).</param>
        public LoopTrack(double length, params TrackObject[] pattern)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
            this.length = length;
            this.pattern = (TrackObject[])pattern.Clone();
            Array.Sort(this.pattern, (a, b) => a.Z.CompareTo(b.Z));
            foreach (TrackObject o in this.pattern)
                if (o.Z < 0 || o.Z >= length) throw new ArgumentOutOfRangeException(nameof(pattern), "Z must lie within one lap.");
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            if (pattern.Length == 0) return;
            while (true)
            {
                int lap = next / pattern.Length;
                TrackObject o = pattern[next % pattern.Length];
                double z = o.Z + lap * length;
                if (!(z <= upTo)) return; // written this way so a NaN distance ends the loop too
                into.Add(new TrackObject(o.Type, o.X, z, o.Half, o.Air,
                    o.Line == 0 ? 0 : o.Line + lap * LineIdsPerLap, o.LineSize));
                next++;
            }
        }

        /// <summary>
        /// The hand-written lap for the grey-box run: every ramp size and every obstacle type once.
        /// Sizes are from the rules spec ("Ramps and airtime", "Obstacles").
        /// </summary>
        public static LoopTrack GreyBox()
        {
            const double coin = 0.085, rock = 0.085, tree = 0.06;
            return new LoopTrack(220,
                new TrackObject(ObjectType.Ramp, 0, 25, 0.19, air: 1.4),            // medium, straight ahead
                new TrackObject(ObjectType.Coin, -0.4, 70.0, coin, line: 1, lineSize: 5),
                new TrackObject(ObjectType.Coin, -0.4, 72.4, coin, line: 1, lineSize: 5),
                new TrackObject(ObjectType.Coin, -0.4, 74.8, coin, line: 1, lineSize: 5),
                new TrackObject(ObjectType.Coin, -0.4, 77.2, coin, line: 1, lineSize: 5),
                new TrackObject(ObjectType.Coin, -0.4, 79.6, coin, line: 1, lineSize: 5),
                new TrackObject(ObjectType.Rock, 0.1, 95, rock),
                new TrackObject(ObjectType.Rock, -0.5, 95, rock),
                new TrackObject(ObjectType.Ramp, 0.45, 115, 0.20, air: 0.9),        // small
                new TrackObject(ObjectType.Tree, -0.3, 140, tree),
                new TrackObject(ObjectType.Tree, -0.15, 141, tree),
                new TrackObject(ObjectType.Tree, 0.6, 140, tree),
                new TrackObject(ObjectType.Rock, -0.72, 160, rock),                 // guards of the large ramp
                new TrackObject(ObjectType.Ramp, -0.4, 160, 0.15, air: 2.4),        // large
                new TrackObject(ObjectType.Rock, -0.08, 160, rock),
                new TrackObject(ObjectType.Barrier, -0.55, 185, 0.45),              // closes the left side
                new TrackObject(ObjectType.Coin, 0.5, 200.0, coin, line: 2, lineSize: 4),
                new TrackObject(ObjectType.Coin, 0.5, 202.4, coin, line: 2, lineSize: 4),
                new TrackObject(ObjectType.Coin, 0.5, 204.8, coin, line: 2, lineSize: 4),
                new TrackObject(ObjectType.Coin, 0.5, 207.2, coin, line: 2, lineSize: 4));
        }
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
