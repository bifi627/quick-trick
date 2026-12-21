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
        private readonly List<TrackObject> objects = new List<TrackObject>();
        private readonly List<Trick> queue = new List<Trick>();
        private readonly Dictionary<int, int> lineGot = new Dictionary<int, int>();
        private int queueIndex;       // the trick currently being performed
        private double trickElapsed;  // seconds into that trick
        private double nextLevel;

        public Simulation(GameConfig config, ITrackSource track)
        {
            cfg = config.Clone();
            this.track = track;
            Speed = Cruise = cfg.BaseSpeed;
            Hearts = cfg.Hearts;
            Multiplier = 1;
            nextLevel = cfg.LevelInterval;
            track.Extend(cfg.SpawnAhead, objects);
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

        /// <summary>The trick being performed right now, or null. Read-only view for the presentation layer.</summary>
        public Trick? CurrentTrick => State == RiderState.Air && queueIndex < queue.Count ? queue[queueIndex] : (Trick?)null;
        /// <summary>How far <see cref="CurrentTrick"/> is done, 0 to 1. 0 when there is none.</summary>
        public double TrickProgress => CurrentTrick is Trick t ? trickElapsed / cfg.Def(t).Duration : 0;

        /// <summary>Everything currently on the track near the rider.</summary>
        public IReadOnlyList<TrackObject> Objects => objects;

        /// <summary>Filled by <see cref="Step"/>. The presentation layer reads it and clears it.</summary>
        public List<GameEvent> Events { get; } = new List<GameEvent>();

        /// <summary>Queues a trick. Only possible in the air and while the queue has room.</summary>
        public bool QueueTrick(Trick trick)
        {
            if (State != RiderState.Air || queue.Count - queueIndex >= cfg.MaxQueue) return false;
            queue.Add(trick);
            return true;
        }

        /// <summary>Advances the run by <see cref="FixedStepSeconds"/>. <paramref name="drag"/> is the sideways input for this step, in slope half-widths.</summary>
        public void Step(double drag)
        {
            if (State == RiderState.Over) return;
            const double dt = FixedStepSeconds;
            Time += dt;

            // Speed never stops rising: fast up to MaxSpeed, then a slower climb with no ceiling, so every run ends.
            // A flat-speed config (MaxSpeed == BaseSpeed, SpeedGain 0) would divide 0 by 0 here.
            double capDist = cfg.MaxSpeed == cfg.BaseSpeed ? 0 : (cfg.MaxSpeed - cfg.BaseSpeed) / cfg.SpeedGain;
            Cruise = Distance < capDist
                ? cfg.BaseSpeed + Distance * cfg.SpeedGain
                : cfg.MaxSpeed + (Distance - capDist) * cfg.LateGain;
            if (Distance >= nextLevel)
            {
                nextLevel += cfg.LevelInterval;
                Events.Add(new GameEvent(EventType.Faster));
            }
            if (Stumble > 0) Stumble -= dt;
            else Speed += (Cruise - Speed) * Math.Min(1, dt * cfg.SpeedEase);
            Invulnerable = Math.Max(0, Invulnerable - dt);

            double before = Distance;
            double dz = Speed * dt;
            Distance += dz;
            Score += dz;

            if (State == RiderState.Ground) X += drag * (Stumble > 0 ? cfg.StumbleSteer : 1);
            else X += drag * cfg.AirSteer;
            X = Math.Max(-1, Math.Min(1, X));

            TrackObject? hitRamp = null;
            ObjectType? hitHazard = null;
            for (int i = 0; i < objects.Count; i++)
            {
                TrackObject o = objects[i];
                if (o.Z <= Distance - cfg.DespawnBehind)
                {
                    objects.RemoveAt(i--);
                    if (o.Line != 0) { lineGot[o.Line] = LineBroken; ForgetLineIfGone(o.Line); } // a coin got away
                    continue;
                }
                bool crossed = o.Z > before && o.Z <= Distance;
                if (!crossed || Math.Abs(o.X - X) >= o.Half + cfg.RiderHalf) continue;
                if (o.Type == ObjectType.Coin)
                {
                    objects.RemoveAt(i--);
                    Collect(o);
                }
                else if (State == RiderState.Ground) // nothing can hurt the rider in the air
                {
                    if (o.Type != ObjectType.Ramp) hitHazard = o.Type;
                    else if (hitRamp == null) hitRamp = o;
                }
            }
            track.Extend(Distance + cfg.SpawnAhead, objects);

            // Rule: touching a ramp and a hazard in the same step is a jump, not a crash (rules spec, "Ramps and airtime").
            if (hitRamp != null) { Launch(hitRamp); return; }
            if (hitHazard != null && Invulnerable <= 0) { Hurt(EventType.Crash, what: hitHazard.Value); return; }

            if (State != RiderState.Air) return;
            if (queueIndex < queue.Count)
            {
                trickElapsed += dt;
                while (queueIndex < queue.Count && trickElapsed >= cfg.Def(queue[queueIndex]).Duration)
                {
                    TrickDef done = cfg.Def(queue[queueIndex]);
                    trickElapsed -= done.Duration;
                    Events.Add(new GameEvent(EventType.Trick, score: done.Points, trick: queue[queueIndex]));
                    queueIndex++;
                }
                if (queueIndex >= queue.Count) trickElapsed = 0;
            }
            AirElapsed += dt;
            if (AirElapsed >= AirTotal) Land();
        }

        private void Collect(TrackObject coin)
        {
            Score += cfg.CoinPoints * Multiplier;
            Events.Add(new GameEvent(EventType.Coin));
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
            // A rider who just crashed and is slow gets less air.
            double ratio = Math.Min(cfg.AirSpeedCap, Speed / Cruise);

            State = RiderState.Air;
            AirElapsed = 0;
            AirTotal = ramp.Air * (cfg.AirSpeedBase + cfg.AirSpeedShare * ratio) * hit;
            queue.Clear();
            queueIndex = 0;
            trickElapsed = 0;
            Events.Add(new GameEvent(EventType.Launch, quality: quality, air: AirTotal));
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
            if (landing == Landing.Clean)
            {
                Invulnerable = Math.Max(Invulnerable, cfg.LandSafe);
                Bank();
                return;
            }

            // How much more air the queue needed.
            double shortBy = -trickElapsed;
            for (int i = queueIndex; i < queue.Count; i++) shortBy += cfg.Def(queue[i]).Duration;

            if (landing == Landing.Sloppy)
            {
                // No heart lost, but the combo's points are gone.
                Multiplier = Math.Max(1, Multiplier - cfg.SloppyMultLoss);
                Speed *= cfg.SloppySpeed;
                Invulnerable = Math.Max(Invulnerable, cfg.LandSafe);
                Events.Add(new GameEvent(EventType.Sloppy, @short: shortBy));
            }
            else Hurt(EventType.Bail, shortBy);
        }

        private void Bank()
        {
            int n = queue.Count;
            if (n == 0) { Events.Add(new GameEvent(EventType.Land, multiplier: Multiplier)); return; }

            // Repeats pay less: each further use of the same trick in one combo is worth RepeatDecay of the one before.
            // The chain bonus only grows when a trick differs from the one right before it.
            double sum = 0;
            int chain = 0;
            for (int i = 0; i < n; i++)
            {
                TrickDef def = cfg.Def(queue[i]);
                double points = def.Points;
                for (int j = 0; j < i; j++) if (cfg.Def(queue[j]) == def) points *= cfg.RepeatDecay;
                sum += points;
                if (i == 0 || cfg.Def(queue[i - 1]) != def) chain++;
            }
            double raw = sum * (1 + cfg.ChainBonus * (chain - 1));
            int banked = (int)Math.Floor(raw * Multiplier + 0.5); // rounds halves up like the prototype; Math.Round would round to even
            Score += banked;
            Events.Add(new GameEvent(EventType.Land, score: banked, count: n, multiplier: Multiplier));
            Multiplier = Math.Min(cfg.MultMax, Multiplier + 1);
        }

        private void Hurt(EventType kind, double shortBy = 0, ObjectType what = default)
        {
            Hearts--;
            Multiplier = 1;
            Speed *= cfg.BailSpeed;
            Stumble = cfg.Stumble;
            Invulnerable = cfg.Invulnerable;
            Events.Add(new GameEvent(kind, @short: shortBy, what: what));
            if (Hearts > 0) return;
            State = RiderState.Over;
            Events.Add(new GameEvent(EventType.Over));
        }
    }
}
