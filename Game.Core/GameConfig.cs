namespace Game.Core
{
    /// <summary>
    /// Every number the rules use. Values are the prototype's placeholders (docs/design/rules-spec.md).
    /// Public fields so the object can later be loaded from JSON on both sides of the Unity boundary.
    /// </summary>
    public sealed class GameConfig
    {
        // Health and failure
        public int Hearts = 3;
        public double BailSpeed = 0.5;      // speed factor after a bail or crash
        public double Stumble = 0.6;        // seconds of weak steering and no speed recovery after a hit
        public double StumbleSteer = 0.4;
        public double Invulnerable = 1.5;   // seconds after a hit in which nothing can crash the rider
        public double LandSafe = 0.35;      // seconds after any landing in which nothing can crash the rider

        // Speed and distance
        public double BaseSpeed = 20;
        public double MaxSpeed = 44;
        public double SpeedGain = 0.008;    // m/s per metre up to MaxSpeed
        public double LateGain = 0.005;     // m/s per metre after that, no ceiling
        public double SpeedEase = 1.5;      // how fast actual speed follows cruise speed
        public double LevelInterval = 500;  // metres between "faster" events

        // Steering
        public double RiderHalf = 0.055;
        public double AirSteer = 0.7;

        // Ramps and airtime: air = ramp.Air * (AirSpeedBase + AirSpeedShare * min(AirSpeedCap, speed / cruise)) * hit
        public double Sweet = 0.25;         // centre share of a ramp that gives full air ("Perfect")
        public double GoodHit = 0.65;       // up to here "Good", beyond "Edge"
        public double EdgeAir = 0.6;        // air factor at the very edge
        public double AirSpeedBase = 0.55;
        public double AirSpeedShare = 0.45;
        public double AirSpeedCap = 1.1;

        // Tricks
        public TrickDef Grab = new TrickDef(0.30, 100);
        public TrickDef Spin = new TrickDef(0.55, 250);
        public TrickDef Flip = new TrickDef(0.90, 600);
        public int MaxQueue = 6;

        // Landing
        public double Grace = 0.06;         // a last trick this close to done counts as landed
        public double SloppyAt = 0.7;       // a last trick at least this far done is sloppy, not a bail
        public int SloppyMultLoss = 1;
        public double SloppySpeed = 0.85;

        // Scoring
        public int MultMax = 5;
        public double ChainBonus = 0.25;
        public double RepeatDecay = 0.5;
        public int CoinPoints = 40;
        public int LineBonus = 200;

        // World
        public double SpawnAhead = 70;      // metres ahead of the rider that the track is filled to
        public double DespawnBehind = 4;

        /// <summary>
        /// The speed the rider eases toward at this distance. It never stops rising: fast up to MaxSpeed, then a slower
        /// climb with no ceiling, so every run ends.
        /// </summary>
        public double CruiseAt(double distance)
        {
            // A flat-speed config (MaxSpeed == BaseSpeed, SpeedGain 0) would divide 0 by 0 here.
            double capDist = MaxSpeed == BaseSpeed ? 0 : (MaxSpeed - BaseSpeed) / SpeedGain;
            return distance < capDist ? BaseSpeed + distance * SpeedGain : MaxSpeed + (distance - capDist) * LateGain;
        }

        /// <summary>A run takes its own copy, so changing a config never alters a run that has already started.</summary>
        public GameConfig Clone()
        {
            var copy = (GameConfig)MemberwiseClone();
            copy.Grab = new TrickDef(Grab.Duration, Grab.Points);
            copy.Spin = new TrickDef(Spin.Duration, Spin.Points);
            copy.Flip = new TrickDef(Flip.Duration, Flip.Points);
            return copy;
        }

        /// <summary>Spin left and spin right are the same trick for scoring.</summary>
        public TrickDef Def(Trick trick)
        {
            switch (trick)
            {
                case Trick.Grab: return Grab;
                case Trick.Flip: return Flip;
                default: return Spin;
            }
        }
    }

    public sealed class TrickDef
    {
        public double Duration;
        public int Points;

        public TrickDef(double duration, int points)
        {
            Duration = duration;
            Points = points;
        }
    }
}
