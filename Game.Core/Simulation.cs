using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// One run: its state and the step function. Ported from the prototype's sim block
    /// (reference/prototype/index.html); the order of operations inside <see cref="Step"/> follows it
    /// exactly, because the golden cases depend on it.
    /// Uses double throughout, like the JavaScript it was ported from. Positions are metres from the start
    /// of the run, where the prototype moved objects toward a rider standing at zero.
    /// </summary>
    public sealed class Simulation
    {
        /// <summary>The rules always advance by this much, whatever the frame rate.</summary>
        public const double FixedStepSeconds = 1.0 / 120.0;

        private readonly GameConfig cfg;
        private readonly ITrackSource track;
        private readonly RunRules rules;
        private readonly int[] goalCounts; // how far each of the rules' goals is
        private readonly List<TrackObject> objects = new List<TrackObject>();
        private readonly List<Trick> queue = new List<Trick>(); // every trick of the open combo, over all its jumps
        private readonly Dictionary<int, int> lineGot = new Dictionary<int, int>();
        private int queueIndex;       // the trick currently being performed
        private double trickElapsed;  // seconds into that trick
        private double nextLevel;
        private double push;          // sideways speed left from a crash, in slope half-widths per second
        private double steerTo;       // where the finger wants the board
        private double side;          // sideways speed of the board on its way there, in slope half-widths per second

        /// <param name="rules">Null for a normal endless run.</param>
        public Simulation(GameConfig config, ITrackSource track, RunRules? rules = null)
        {
            cfg = config.Clone();
            this.track = track;
            this.rules = rules ?? new RunRules();
            goalCounts = new int[this.rules.Goals.Count];
            Speed = Cruise = cfg.BaseSpeed;
            Hearts = cfg.Hearts;
            Multiplier = 1;
            nextLevel = cfg.LevelInterval;
            track.Extend(cfg.SpawnAhead, objects);
            Ramp = RampUnder();
        }

        public RiderState State { get; private set; }
        /// <summary>Sideways position, -1 (left edge) to 1 (right edge).</summary>
        public double X { get; private set; }
        /// <summary>Metres travelled.</summary>
        public double Distance { get; private set; }
        public double Time { get; private set; }
        public double Speed { get; private set; }
        public double Cruise { get; private set; }
        public int Hearts { get; private set; }
        /// <summary>Includes a point per metre, so it is fractional. Round down for display.</summary>
        public double Score { get; private set; }
        public int Multiplier { get; private set; }
        public double Stumble { get; private set; }
        public double Invulnerable { get; private set; }
        /// <summary>Seconds into the current jump, and its total airtime. Only meaningful in the air.</summary>
        public double AirElapsed { get; private set; }
        public double AirTotal { get; private set; }

        /// <summary>A quest or daily run ended with all of its goals met. After a game over only with <see cref="RunRules.GameOverCounts"/>.</summary>
        public bool Completed { get; private set; }

        /// <summary>How far each of the rules' goals is: how often it has happened, the points banked or the metres, in the same order.</summary>
        public IReadOnlyList<int> GoalCounts => goalCounts;

        /// <summary>The ramp the rider is on, on the way up to its lip, or null.</summary>
        public TrackObject? Ramp { get; private set; }
        /// <summary>The rail being ridden, or null.</summary>
        public TrackObject? Rail { get; private set; }
        /// <summary>Points the rails of the open combo have earned so far, before the multiplier.</summary>
        public double GrindPoints { get; private set; }

        /// <summary>The trick being performed right now, or null. Read-only view for the presentation layer.</summary>
        public Trick? CurrentTrick => State == RiderState.Air && queueIndex < queue.Count ? queue[queueIndex] : (Trick?)null;
        /// <summary>How far <see cref="CurrentTrick"/> is done, 0 to 1. 0 when there is none.</summary>
        public double TrickProgress => CurrentTrick is Trick t ? trickElapsed / cfg.Def(t).Duration : 0;

        /// <summary>Seconds the tricks of this jump still need, the running one included. Only meaningful in the air.</summary>
        public double QueuedSeconds
        {
            get
            {
                double seconds = -trickElapsed;
                for (int i = queueIndex; i < queue.Count; i++) seconds += cfg.Def(queue[i]).Duration;
                return seconds;
            }
        }

        /// <summary>How many tricks the open combo has so far, waiting ones included. Only meaningful in the air.</summary>
        public int ComboTricks => queue.Count;

        /// <summary>Points of the open combo before the multiplier: its finished tricks, its rails, and of the running trick the share that is done.
        /// Landed clean, this times the multiplier is what it pays. Only meaningful in the air and on a rail.</summary>
        public double ComboPoints
        {
            get
            {
                double done = Points(queueIndex);
                return CurrentTrick == null ? done : done + (Points(queueIndex + 1) - done) * TrickProgress;
            }
        }

        /// <summary>Everything currently on the track near the rider.</summary>
        public IReadOnlyList<TrackObject> Objects => objects;
        /// <summary>Appends what comes after <see cref="Objects"/>, up to so many metres ahead of the rider. For the view: the rules do not know these yet.</summary>
        public void Peek(double metres, List<TrackObject> into) => track.Peek(Distance + metres, into);

        /// <summary>Filled by <see cref="Step"/>. The presentation layer reads it and clears it.</summary>
        public List<GameEvent> Events { get; } = new List<GameEvent>();

        /// <summary>False if the trick is locked in this run: <see cref="QueueTrick"/> refuses it wherever the rider is.</summary>
        public bool Allows(Trick trick) => rules.Allows(trick);

        /// <summary>Queues a trick. Only possible in the air, while the queue has room and if the run allows the trick.</summary>
        public bool QueueTrick(Trick trick)
        {
            if (!Allows(trick) || State != RiderState.Air || queue.Count - queueIndex >= cfg.MaxQueue) return false;
            queue.Add(trick);
            return true;
        }

        /// <summary>Advances the run by <see cref="FixedStepSeconds"/>. <paramref name="drag"/> is the sideways input for this step, in slope half-widths.</summary>
        public void Step(double drag)
        {
            if (State == RiderState.Over) return;
            int before = Events.Count;
            Advance(drag);
            bool comboOver = State == RiderState.Ground;
            for (int j = before; j < Events.Count; j++) // also when the rider came down on a ramp, which is the next jump at once
                comboOver |= Events[j].Type == EventType.Land || Events[j].Type == EventType.Sloppy || Events[j].Type == EventType.Bail;
            for (int i = 0; i < goalCounts.Length; i++)
            {
                for (int j = before; j < Events.Count; j++) goalCounts[i] += rules.Goals[i].Adds(Events[j]);
                if (rules.Goals[i].Kind == GoalKind.Metres) goalCounts[i] = Math.Max(goalCounts[i], (int)Distance); // a crash throws the rider back
            }

            bool met = goalCounts.Length > 0;
            for (int i = 0; i < goalCounts.Length; i++) met &= goalCounts[i] >= rules.Goals[i].Count;
            if (State == RiderState.Over) // game over, whatever else this step brought
            {
                Completed = met && rules.GameOverCounts;
                return;
            }
            bool ends = double.IsInfinity(rules.FinishAt) && double.IsInfinity(rules.Seconds) ? met
                : Distance >= rules.FinishAt || (Time >= rules.Seconds && comboOver) || (goalCounts.Length > 0 && goalCounts[0] >= rules.Enough);
            if (!ends) return;
            State = RiderState.Over;
            Completed = met;
            Events.Add(new GameEvent(EventType.Finish));
        }

        private void Advance(double drag)
        {
            const double dt = FixedStepSeconds;
            Time += dt;

            Cruise = cfg.CruiseAt(Distance);
            if (Distance >= nextLevel)
            {
                nextLevel += cfg.LevelInterval;
                if (Cruise > cfg.CruiseAt(Distance - cfg.LevelInterval)) Events.Add(new GameEvent(EventType.Faster)); // a One Heart stops getting faster
            }
            if (Stumble > 0)
            {
                Stumble -= dt;
                if (Speed < 0) Speed -= Speed * Math.Min(1, dt * cfg.BounceDrag);
            }
            else Speed += (Cruise - Speed) * Math.Min(1, dt * cfg.SpeedEase);
            Invulnerable = Math.Max(0, Invulnerable - dt);

            double before = Distance;
            double dz = Speed * dt;
            Distance += dz;
            Score += dz;

            double xBefore = X;
            if (State == RiderState.Grind) PlaceAt(X + (Rail!.X - X) * Math.Min(1, dt * cfg.RailPull)); // locked to the rail
            else Steer(drag * (State == RiderState.Air ? cfg.AirSteer : Stumble > 0 ? cfg.StumbleSteer : 1), State == RiderState.Ground ? push * dt : 0);
            push -= push * Math.Min(1, dt * cfg.PushDrag);
            if (Ramp != null && !OnRamp(Ramp, cfg.RampSlack)) Ramp = null; // off its side, or thrown back down

            TrackObject? hitRamp = null;
            TrackObject? railFront = null;
            TrackObject? hitHazard = null;
            for (int i = 0; i < objects.Count; i++)
            {
                TrackObject o = objects[i];
                if (o.Z + o.Length <= Distance - cfg.DespawnBehind)
                {
                    objects.RemoveAt(i--);
                    if (o.Line != 0) { lineGot[o.Line] = LineBroken; ForgetLineIfGone(o.Line); } // a coin got away
                    continue;
                }
                bool crossed = o.Z > before && o.Z <= Distance;
                if (o.Type == ObjectType.Rail)
                {
                    if (State != RiderState.Ground) continue;
                    if (crossed) { if (Stumble <= 0 && OnRail(o)) railFront = o; }
                    else if (o.Z <= before && o.Z + o.Length > Distance && RodeIntoSide(o, xBefore)) hitHazard = o;
                    continue;
                }
                if (o.Type == ObjectType.Ramp)
                {
                    if (State == RiderState.Air && crossed && OnRamp(o) && AirTotal - AirElapsed <= cfg.RampCatch) hitRamp = o;
                    if (State != RiderState.Ground || o.Z <= before) continue;
                    double front = o.Z - cfg.RampLength;
                    if (Ramp == null && front <= Distance)
                    {
                        if (front > before || cfg.RampTop(o, Distance) <= cfg.RampStep) { if (OnRamp(o)) Ramp = o; }
                        else if (RodeIntoSide(o, xBefore)) hitHazard = o;
                    }
                    if (crossed && Ramp == o) hitRamp = o;
                    continue;
                }
                if (!crossed || Math.Abs(o.X - X) >= o.Half + cfg.RiderHalf) continue;
                if (o.Type == ObjectType.Coin)
                {
                    objects.RemoveAt(i--);
                    Collect(o);
                }
                else if (State == RiderState.Ground) hitHazard = o; // nothing can hurt the rider in the air
            }
            track.Extend(Distance + cfg.SpawnAhead, objects);

            // Rule: a rider on a ramp who touches a hazard in the step that reaches the lip jumps and does not crash (rules spec, "Ramps and airtime").
            if (hitRamp != null)
            {
                if (State == RiderState.Air)
                {
                    PerformTricks(AirTotal - AirElapsed); // the ramp came early; the tricks still get all the air of the jump
                    Land();
                    if (State != RiderState.Ground) return;
                }
                Launch(hitRamp);
                return;
            }
            if (railFront != null) { OpenCombo(); Mount(railFront); return; }
            if (hitHazard != null && rules.Crashes && Invulnerable <= 0) { Crash(hitHazard, xBefore); return; }

            if (State == RiderState.Grind)
            {
                GrindPoints += dz * cfg.GrindPoints;
                if (Distance >= Rail!.Z + Rail.Length) Pop();
                return;
            }
            if (State != RiderState.Air) return;
            PerformTricks(dt);
            AirElapsed += dt;
            if (AirElapsed >= AirTotal) Land();
        }

        /// <summary>
        /// The board has weight: it chases the point the finger moves, speeding up and braking no harder than its edges grip.
        /// It brakes in time for a point that stands still; when the finger turns back quickly, the board carries on outward for a moment.
        /// </summary>
        private void Steer(double drag, double shove)
        {
            steerTo = Math.Max(-1, Math.Min(1, steerTo + drag + shove));
            X = Math.Max(-1, Math.Min(1, X + shove));
            double gap = steerTo - X, far = Math.Abs(gap), most = cfg.EdgeGrip * FixedStepSeconds;
            // Far away the speed is what the grip can still brake in time; the last bit eases in. The two meet where easing in takes all the grip.
            double ease = cfg.EdgeGrip / (cfg.SteerFollow * cfg.SteerFollow);
            double wanted = Math.Sign(gap) * (far < ease ? far * cfg.SteerFollow : Math.Sqrt(2 * cfg.EdgeGrip * (far - ease / 2)));
            side += Math.Max(-most, Math.Min(most, wanted - side));
            X = Math.Max(-1, Math.Min(1, X + side * FixedStepSeconds));
        }

        /// <summary>Puts the rider somewhere without any sideways speed, and the finger's target with them.</summary>
        private void PlaceAt(double x)
        {
            X = steerTo = x;
            side = 0;
        }

        private void PerformTricks(double seconds)
        {
            if (queueIndex >= queue.Count) return;
            trickElapsed += seconds;
            while (queueIndex < queue.Count && trickElapsed >= cfg.Def(queue[queueIndex]).Duration)
            {
                TrickDef done = cfg.Def(queue[queueIndex]);
                trickElapsed -= done.Duration;
                Events.Add(new GameEvent(EventType.Trick, score: done.Points, trick: queue[queueIndex]));
                queueIndex++;
            }
            if (queueIndex >= queue.Count) trickElapsed = 0;
        }

        private void Collect(TrackObject coin)
        {
            Score += cfg.CoinPoints * Multiplier;
            Events.Add(new GameEvent(EventType.Coin, taken: coin));
            if (coin.Line == 0) return;
            lineGot.TryGetValue(coin.Line, out int got);
            lineGot[coin.Line] = ++got; // a broken line stays far below any LineSize
            if (got == coin.LineSize)
            {
                int bonus = cfg.LineBonus * Multiplier;
                Score += bonus;
                Events.Add(new GameEvent(EventType.Line, score: bonus));
            }
            ForgetLineIfGone(coin.Line);
        }

        /// <summary>
        /// One number for the whole state, to compare a run with its replay on another machine. Every bit counts.
        /// Built from values in a fixed order (64-bit FNV-1a, a word at a time).
        /// </summary>
        public ulong StateHash()
        {
            ulong hash = 14695981039346656037;
            void Add(long value) { unchecked { hash = (hash ^ (ulong)value) * 1099511628211; hash ^= hash >> 32; } }
            void AddDouble(double value) => Add(BitConverter.DoubleToInt64Bits(value));

            Add((long)State);
            Add(Hearts);
            Add(Multiplier);
            Add(queueIndex);
            Add(queue.Count);
            foreach (Trick trick in queue) Add((long)trick);
            foreach (double value in new[] { X, Distance, Time, Speed, Cruise, Score, Stumble, Invulnerable, AirElapsed, AirTotal,
                GrindPoints, trickElapsed, nextLevel, push, steerTo, side, Ramp?.Z ?? -1, Rail?.Z ?? -1 }) AddDouble(value);
            Add(objects.Count);
            foreach (TrackObject o in objects)
            {
                Add((long)o.Type);
                foreach (double value in new[] { o.X, o.Z, o.Half, o.Air, o.Length }) AddDouble(value);
                Add(o.Line);
                Add(o.LineSize);
                Add(lineGot.TryGetValue(o.Line, out int got) ? got : 0); // a count is only kept while a coin of its line is here
            }
            return hash;
        }

        private const int LineBroken = int.MinValue / 2;

        /// <summary>
        /// Drops a line's count once none of its coins is left on the track, so a track source may use
        /// the same line id again later in the run (a repeated lap, a reused chunk).
        /// </summary>
        private void ForgetLineIfGone(int line)
        {
            for (int i = 0; i < objects.Count; i++) if (objects[i].Line == line) return;
            lineGot.Remove(line);
        }

        private void Launch(TrackObject ramp)
        {
            // Where the ramp is hit matters: full air in the centre strip, falling to EdgeAir at the edge.
            double off = Math.Min(1, Math.Abs(ramp.X - X) / (ramp.Half + cfg.RiderHalf));
            double hit = off <= cfg.Sweet ? 1 : 1 - (1 - cfg.EdgeAir) * (off - cfg.Sweet) / (1 - cfg.Sweet);
            HitQuality quality = off <= cfg.Sweet ? HitQuality.Perfect : off <= cfg.GoodHit ? HitQuality.Good : HitQuality.Edge;
            OpenCombo();
            StartAir(ramp.Air * hit);
            Events.Add(new GameEvent(EventType.Launch, quality: quality, air: AirTotal));
        }

        private void StartAir(double air)
        {
            // A rider who just crashed and is slow gets less air.
            double ratio = Math.Min(cfg.AirSpeedCap, Speed / Cruise);
            State = RiderState.Air;
            Ramp = null;
            AirElapsed = 0;
            AirTotal = air * (cfg.AirSpeedBase + cfg.AirSpeedShare * ratio);
            trickElapsed = 0;
        }

        /// <summary>Called when the rider leaves the snow. A rail does not end the combo, so the tricks of its jumps stay in one queue.</summary>
        private void OpenCombo()
        {
            queue.Clear();
            queueIndex = 0;
            GrindPoints = 0;
        }

        private bool OnRail(TrackObject rail) => Math.Abs(rail.X - X) < rail.Half + cfg.RailCatch;

        private bool OnRamp(TrackObject ramp, double slack = 0, double ahead = 0) =>
            Distance + ahead >= ramp.Z - cfg.RampLength && Math.Abs(ramp.X - X) < ramp.Half + cfg.RiderHalf + slack;

        /// <summary>The ramp whose surface is below the rider, or null. A rider who comes down there is on it.</summary>
        /// <param name="ahead">Also finds a ramp whose front end is up to this many metres ahead: the board's nose reaches it before the rider does.</param>
        public TrackObject? RampUnder(double ahead = 0)
        {
            foreach (TrackObject o in objects)
                if (o.Type == ObjectType.Ramp && o.Z > Distance && OnRamp(o, 0, ahead)) return o;
            return null;
        }

        /// <summary>
        /// Only the step in which the rider reaches the side of a rail or ramp counts, also when it takes them right across. So a
        /// rider who touched it while invulnerable is not hit again when that runs out, as with any other obstacle.
        /// </summary>
        private bool RodeIntoSide(TrackObject o, double xBefore)
        {
            double reach = o.Half + cfg.RiderHalf, from = xBefore - o.X, to = X - o.X;
            return Math.Abs(from) >= reach && (Math.Abs(to) < reach || from * to < 0);
        }

        /// <summary>The rail a rider who touches down here lands on, or null.</summary>
        public TrackObject? RailUnder()
        {
            foreach (TrackObject o in objects)
                if (o.Type == ObjectType.Rail && o.Z <= Distance + cfg.RailLandEarly
                    && o.Z + o.Length > Distance + cfg.RailLandLeft && OnRail(o)) return o;
            return null;
        }

        private void Mount(TrackObject rail)
        {
            State = RiderState.Grind;
            Ramp = null;
            Rail = rail;
            Events.Add(new GameEvent(EventType.Grind));
        }

        /// <summary>The end of a rail: a small jump that belongs to the same combo.</summary>
        private void Pop()
        {
            StartAir(Rail!.Air);
            Rail = null;
            Events.Add(new GameEvent(EventType.Pop, air: AirTotal));
        }

        private enum Landing { Clean, Sloppy, Bail }

        /// <summary>
        /// The time-based landing rule. Kept apart from <see cref="Land"/> so the degree-based rule of the
        /// physics variant (rules spec, "Physics test variant") can be tried here without touching the rest.
        /// </summary>
        private Landing Judge()
        {
            int last = queue.Count - 1;
            if (queueIndex > last) return Landing.Clean;
            if (queueIndex < last) return Landing.Bail;
            double duration = cfg.Def(queue[last]).Duration;
            if (duration - trickElapsed <= cfg.Grace) return Landing.Clean; // a hair from finishing counts as landed
            return trickElapsed / duration >= cfg.SloppyAt ? Landing.Sloppy : Landing.Bail;
        }

        private void Land()
        {
            Landing landing = Judge();
            State = RiderState.Ground;
            Ramp = RampUnder();
            if (landing == Landing.Clean)
            {
                queueIndex = queue.Count; // the last trick may have been a hair short
                if (RailUnder() is TrackObject rail) { Mount(rail); return; }
                Invulnerable = Math.Max(Invulnerable, cfg.LandSafe);
                Bank();
                return;
            }

            // How much more air the queue needed.
            double shortBy = QueuedSeconds;

            if (landing == Landing.Sloppy)
            {
                // No heart lost, but the combo's points are gone.
                Multiplier = Math.Max(1, Multiplier - cfg.SloppyMultLoss);
                Speed *= cfg.SloppySpeed;
                Invulnerable = Math.Max(Invulnerable, cfg.LandSafe);
                Events.Add(new GameEvent(EventType.Sloppy, @short: shortBy));
            }
            else
            {
                Speed *= cfg.BailSpeed;
                Hurt(EventType.Bail, shortBy);
            }
        }

        private void Bank()
        {
            int n = queue.Count;
            if (n == 0 && GrindPoints <= 0) { Events.Add(new GameEvent(EventType.Land, multiplier: Multiplier)); return; }

            int tricks = 0;
            for (int i = 0; i < n; i++) tricks |= 1 << (int)queue[i];
            int banked = (int)Math.Floor(Points(n) * Multiplier + 0.5); // rounds halves up like the prototype; Math.Round would round to even
            Score += banked;
            Events.Add(new GameEvent(EventType.Land, score: banked, count: n, multiplier: Multiplier, tricks: tricks));
            if (n > 0) Multiplier = Math.Min(cfg.MultMax, Multiplier + 1); // a rail alone pays, but safe riding must not build the multiplier
        }

        /// <summary>What the first tricks of the open combo and its rails are worth before the multiplier.</summary>
        private double Points(int n) => cfg.TrickPoints(queue, n) + GrindPoints;

        /// <summary>
        /// The rider keeps the part of their speed that runs along the surface they hit and loses the part that runs into it.
        /// Rocks and trees are round, so where they are hit decides how it is split; a barrier is flat with round ends.
        /// </summary>
        private void Crash(TrackObject o, double xBefore)
        {
            double off; // -1 to 1: 0 is head-on, the ends are a mere touch on that side
            double reach = o.Half + cfg.RiderHalf;
            if (o.Type == ObjectType.Ramp || o.Type == ObjectType.Rail)
            {
                double from = xBefore < o.X ? -1 : 1;
                X = o.X + from * reach; // stopped by the side, however far the step would have gone
                off = from * cfg.SideHit;
            }
            else
            {
                double flat = o.Type == ObjectType.Barrier ? o.Half : 0;
                off = Math.Sign(X - o.X) * Math.Max(0, Math.Abs(X - o.X) - flat) / (reach - flat);
            }
            PlaceAt(X); // the hit takes the sideways speed
            double along = off * off; // off is the sine of the angle, and the speed along the surface points partly sideways
            Speed = Speed * along - cfg.CrashBounce * (1 - along);
            push = cfg.CrashPush * cfg.PushDrag * 2 * off * Math.Sqrt(1 - along);
            Hurt(EventType.Crash, what: o.Type);
        }

        private void Hurt(EventType kind, double shortBy = 0, ObjectType what = default)
        {
            if (rules.HeartLoss) Hearts--;
            Multiplier = 1;
            Stumble = cfg.Stumble;
            Invulnerable = cfg.Invulnerable;
            Events.Add(new GameEvent(kind, @short: shortBy, what: what));
            if (Hearts > 0) return;
            State = RiderState.Over;
            Events.Add(new GameEvent(EventType.Over));
        }
    }
}
