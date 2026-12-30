namespace Game.Core
{
    /// <summary>Over: the run has ended, by game over or, in a quest or daily run, by <see cref="EventType.Finish"/>.</summary>
    public enum RiderState { Ground, Air, Grind, Over }

    public enum Trick { Grab, SpinLeft, SpinRight, Flip }

    public enum ObjectType { Ramp, Coin, Rock, Tree, Barrier, Rail }

    public enum HitQuality { Perfect, Good, Edge }

    public enum EventType { Launch, Trick, Land, Sloppy, Bail, Crash, Coin, Line, Faster, Over, Grind, Pop, Finish }

    /// <summary>
    /// Something on the track. X runs from -1 (left edge) to 1 (right edge), Z is metres from the start of the run.
    /// Immutable, so a track can be shared between runs.
    /// </summary>
    public sealed class TrackObject
    {
        public readonly ObjectType Type;
        public readonly double X;
        /// <summary>Ramps: the lip, their high end. Everything else: the front.</summary>
        public readonly double Z;
        public readonly double Half;
        /// <summary>Ramps: airtime in seconds for a centred hit at cruise speed. Rails: airtime of the pop at their end.</summary>
        public readonly double Air;
        /// <summary>Rails: metres from the front end, which is at Z, to the far end. 0 for everything else; a ramp's is in GameConfig.</summary>
        public readonly double Length;
        /// <summary>
        /// Coins: id of the line the coin belongs to, 0 for none. An id may be used again later in a run,
        /// but not while a coin of the earlier line is still on the track.
        /// </summary>
        public readonly int Line;
        /// <summary>Coins: number of coins in that line. Collecting all of them pays the line bonus.</summary>
        public readonly int LineSize;

        public TrackObject(ObjectType type, double x, double z, double half, double air = 0, int line = 0, int lineSize = 0, double length = 0)
        {
            Type = type;
            X = x;
            Z = z;
            Half = half;
            Air = air;
            Line = line;
            LineSize = lineSize;
            Length = length;
        }
    }

    /// <summary>
    /// What happened in a step, for the presentation layer to animate. A struct, so a step allocates nothing.
    /// Only the fields that fit the type are set.
    /// </summary>
    public readonly struct GameEvent
    {
        public readonly EventType Type;
        /// <summary>Land: points banked. Line: bonus paid. Trick: the trick's base points.</summary>
        public readonly int Score;
        /// <summary>Land: number of tricks in the combo. 0 with a score when only a rail was ridden.</summary>
        public readonly int Count;
        /// <summary>Land: the multiplier the combo was banked with.</summary>
        public readonly int Multiplier;
        /// <summary>Trick: which trick finished.</summary>
        public readonly Trick Trick;
        /// <summary>Land: which tricks the combo had, a bit for each: 1 shifted left by the number of the <see cref="Core.Trick"/>.</summary>
        public readonly int Tricks;
        /// <summary>Launch: how well the ramp was hit.</summary>
        public readonly HitQuality Quality;
        /// <summary>Launch, Pop: total airtime of the jump in seconds.</summary>
        public readonly double Air;
        /// <summary>Sloppy, Bail: seconds of air the queued tricks were short of.</summary>
        public readonly double Short;
        /// <summary>Crash: what was hit.</summary>
        public readonly ObjectType What;
        /// <summary>Coin: the one that was collected.</summary>
        public readonly TrackObject? Taken;

        public GameEvent(EventType type, int score = 0, int count = 0, int multiplier = 0, Trick trick = default,
            HitQuality quality = default, double air = 0, double @short = 0, ObjectType what = default, int tricks = 0, TrackObject? taken = null)
        {
            Type = type;
            Score = score;
            Count = count;
            Multiplier = multiplier;
            Trick = trick;
            Quality = quality;
            Air = air;
            Short = @short;
            What = what;
            Tricks = tricks;
            Taken = taken;
        }
    }
}
