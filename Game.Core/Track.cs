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
