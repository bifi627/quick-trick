namespace Game.Core
{
    /// <summary>
    /// Every number the rules use. Values are the prototype's placeholders (docs/design/rules-spec.md).
    /// Public fields so the object can later be loaded from JSON on both sides of the Unity boundary.
    /// </summary>
    public sealed class GameConfig
    {
        /// <summary>
        /// Raise this whenever the same inputs could give a different result: any number below, any change to the track or to
        /// the rules. Then record the committed replays again (docs/architecture.md, "Replays").
        /// </summary>
        public const int RulesVersion = 2;

        // Health and failure
        public int Hearts = 3;
        public double BailSpeed = 0.5;      // speed factor after a bail
        public double Stumble = 0.6;        // seconds of weak steering and no speed recovery after a hit
        public double StumbleSteer = 0.4;
        public double Invulnerable = 1.5;   // seconds after a hit in which nothing can crash the rider
        public double LandSafe = 0.35;      // seconds after any landing in which nothing can crash the rider

        // Crashes (rules spec, "What a crash does to the movement")
        public double CrashBounce = 4;      // m/s backwards after a head-on hit
        public double BounceDrag = 4;       // how fast the snow stops a rider sliding backwards
        public double CrashPush = 0.25;     // slope half-widths a hit at 45 degrees pushes the rider aside; the most there is
        public double PushDrag = 8;         // how fast that push fades
        public double SideHit = 0.9;        // the side of a ramp or rail counts as this glancing: 0 is head-on, 1 a mere touch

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
        public double SteerFollow = 30;     // how fast the board closes the gap to where the finger wants it; higher is more direct
        public double EdgeGrip = 62.5;      // the hardest the board can speed up or brake sideways, in slope half-widths per second squared; lower is heavier

        // Ramps and airtime: air = ramp.Air * (AirSpeedBase + AirSpeedShare * min(AirSpeedCap, speed / cruise)) * hit
        public double Sweet = 0.25;         // centre share of a ramp that gives full air ("Perfect")
        public double GoodHit = 0.65;       // up to here "Good", beyond "Edge"
        public double EdgeAir = 0.6;        // air factor at the very edge
        public double AirSpeedBase = 0.55;
        public double AirSpeedShare = 0.45;
        public double AirSpeedCap = 1.1;

        public double RampLength = 3;       // metres from the front end up to the lip
        public double RampRise = 0.7;       // metres of height at the lip per second of airtime
        public double RampStep = 0.3;       // the board climbs onto a ramp's side up to this height; above it the side is a wall
        public double RampSlack = 0.02;     // a rider on a ramp may drift this far past the edge before they slide off
        public double RampCatch = 0.25;     // a jump with at most this many seconds left at a ramp's lip has come down on that ramp

        // Rails
        public double GrindPoints = 12;     // per metre, into the open combo
        public double RailCatch = 0.088;    // a rider this far beside a rail's edge still gets on at its front end or when landing; more than RiderHalf
        public double RailLandEarly = 0.5;  // landing up to this many metres before the front end still catches the rail
        public double RailLandLeft = 2;     // a landing needs at least this many metres of rail left
        public double RailPull = 20;        // how fast the rider slides to the middle of the rail after getting on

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

        // Track rows (RowTrack). Shares and chances run from 0 to 1.
        public double RowGapMin = 11;       // metres between rows at BaseSpeed; grows with the square root of speed
        public double RowGapMax = 17;
        public double RampRows = 36;        // the four row kinds are weights: 36 to 20 to 36 to 8
        public double CoinRows = 20;
        public double HazardRows = 36;
        public double RailRows = 8;         // from RailsFrom on
        public RampDef SmallRamp = new RampDef(0.9, 0.20);
        public RampDef MediumRamp = new RampDef(1.4, 0.19);
        public RampDef LargeRamp = new RampDef(2.4, 0.15);
        public double RampAirSpread = 0.2;  // each ramp gets its airtime plus or minus this share
        public double RampPair = 0.35;      // chance of a small and a large ramp side by side
        public double SmallShare = 0.4;     // of single ramps; the rest after small and medium are large
        public double MediumShare = 0.35;
        public double RampCoins = 0.4;      // chance of coins beside a small or medium ramp
        public double RampRock = 0.5;       // chance of a rock beside it, if there are no coins
        public double RailsFrom = 250;      // metres
        public double RailHalf = 0.07;
        public double RailMin = 14;         // metres, a rail on its own
        public double RailMax = 30;
        public double LandingRail = 0.35;   // chance of a rail where the jump off a small or medium ramp comes down
        public double LandingRailStart = 0.55; // share of the jump's distance after which that rail starts; an edge hit still reaches it
        public double LandingRailShare = 0.6;  // its length: this share of the jump's distance
        public double LandingRailExtra = 8;    // plus this many metres
        public double RailAirMin = 0.6;     // seconds of pop at the end of a rail of RailMin metres: a spin just fits
        public double RailAirMax = 1.2;     // of a rail of RailAirFull metres or more; the longer the rail, the more air
        public double RailAirFull = 40;
        public double RailClear = 0.25;     // no ramp, obstacle or stray coin line closer to a rail's edge than this
        public double RailClearBefore = 8;  // metres before the front end that are kept clear as well
        public double BarrierFrom = 250;    // metres
        public double SideBarrier = 0.18;   // share of hazard rows, once barriers appear
        public double GapBarrier = 0.12;
        public double SideBarrierHalfMin = 0.4;
        public double SideBarrierHalfMax = 0.55;
        public double BarrierGapHalf = 0.25; // half the opening between two barriers
        public double RockShare = 0.3;      // of hazard rows; trees get what is left
        public double StraightCoins = 0.34; // share of coin rows; waves get what is left
        public double DiagonalCoins = 0.33;
        public double CoinHalf = 0.085;
        public double RockHalf = 0.085;
        public double TreeHalf = 0.06;
        public double ThirdTree = 0.5;      // chances of one more than the least number
        public double FourthTree = 0.4;
        public double FourthTreeFrom = 600; // metres
        public double SecondRock = 0.55;
        public double ThirdRock = 0.3;
        public double ThirdRockFrom = 400;  // metres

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

        /// <summary>Metres from the snow to the ramp's surface at this distance: 0 at its front end, highest at the lip.</summary>
        public double RampTop(TrackObject ramp, double distance) =>
            RampRise * ramp.Air * System.Math.Max(0, System.Math.Min(1, 1 + (distance - ramp.Z) / RampLength));

        /// <summary>Airtime of the pop at the end of a rail of this length.</summary>
        public double RailAir(double length)
        {
            double share = (length - RailMin) / (RailAirFull - RailMin);
            return RailAirMin + (RailAirMax - RailAirMin) * System.Math.Max(0, System.Math.Min(1, share));
        }

        /// <summary>A run takes its own copy, so changing a config never alters a run that has already started.</summary>
        public GameConfig Clone()
        {
            var copy = (GameConfig)MemberwiseClone();
            copy.Grab = new TrickDef(Grab.Duration, Grab.Points);
            copy.Spin = new TrickDef(Spin.Duration, Spin.Points);
            copy.Flip = new TrickDef(Flip.Duration, Flip.Points);
            copy.SmallRamp = new RampDef(SmallRamp.Air, SmallRamp.Half);
            copy.MediumRamp = new RampDef(MediumRamp.Air, MediumRamp.Half);
            copy.LargeRamp = new RampDef(LargeRamp.Air, LargeRamp.Half);
            return copy;
        }

        public double TrickPoints(System.Collections.Generic.IReadOnlyList<Trick> tricks) => TrickPoints(tricks, tricks.Count);

        /// <summary>What the first tricks of a combo are worth before the multiplier.</summary>
        public double TrickPoints(System.Collections.Generic.IReadOnlyList<Trick> tricks, int count)
        {
            // Repeats pay less: each further use of the same trick in one combo is worth RepeatDecay of the one before.
            // The chain bonus only grows when a trick differs from the one right before it.
            double sum = 0;
            int chain = 0;
            for (int i = 0; i < count; i++)
            {
                TrickDef def = Def(tricks[i]);
                double points = def.Points;
                for (int j = 0; j < i; j++) if (Def(tricks[j]) == def) points *= RepeatDecay;
                sum += points;
                if (i == 0 || Def(tricks[i - 1]) != def) chain++;
            }
            return sum * (1 + ChainBonus * (chain - 1));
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

    public sealed class RampDef
    {
        public double Air;
        public double Half;

        public RampDef(double air, double half)
        {
            Air = air;
            Half = half;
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
