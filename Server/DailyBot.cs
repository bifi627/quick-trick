using Game.Core;

namespace Server;

/// <summary>Plans the best way over a whole track and rides it in the real rules, to set the marks of a daily challenge. See docs/server.md, "Daily challenge".</summary>
public static class DailyBot
{
    /// <summary>How fast the bot steers at most, in slope half-widths per second. A guess at what a person does; #116 can measure it.</summary>
    private const double Steering = 1.5;
    /// <summary>The same limit when it is off its plan, such as after a rail it did not mean to take.</summary>
    private const double CatchUp = 2.5;
    private const double SpareAir = 0.08; // seconds of a jump that the bot leaves without a trick

    // The grid of the plan: metres along the track, slope half-widths across it.
    private const double Dz = 0.6, Dx = 0.01;
    private const int Columns = 201;
    private const double Margin = 0.03;    // half-widths the bot keeps to spare, at coins and at obstacles
    private const double Avoid = 30;       // what touching an obstacle costs in the plan, in coins
    private const double SteeringCost = 0.01; // coins per half-width, so that the bot goes straight where it makes no difference
    private const double Reaction = 0.035; // seconds the board follows behind the finger, so the bot steers that much ahead

    /// <summary>The bot's run of this kind of daily challenge on the track of this seed.</summary>
    /// <param name="third">The third mark, if it is to end there. A run on distance needs one.</param>
    public static Replay Ride(string kind, uint seed, int third = int.MaxValue)
    {
        var setup = new RunSetup { Mode = RunSetup.Daily, ChallengeId = kind, Seed = seed };
        var config = setup.CreateConfig();
        var rules = DailyChallenge.RulesOf(kind, third);
        var goal = rules.Goals[0].Kind;
        bool forPoints = goal == GoalKind.Points;
        double[] line = Line(config, setup.CreateTrack(config), double.IsInfinity(rules.FinishAt) ? DistanceAfter(rules.Seconds, config) : rules.FinishAt, goal);

        var sim = new Simulation(config, setup.CreateTrack(config), rules);
        var recorder = new RunRecorder(sim, setup);
        var combo = new List<Trick>();
        double finger = 0;
        while (sim.State != RiderState.Over)
        {
            double at = (sim.Distance + sim.Speed * Reaction) / Dz;
            int row = Math.Clamp((int)at, 0, line.Length - 2);
            double want = line[row] + (line[row + 1] - line[row]) * Math.Clamp(at - row, 0, 1);
            var before = sim.State;
            double most = CatchUp * Simulation.FixedStepSeconds;
            want = finger + Math.Clamp(want - finger, -most, most);
            recorder.Step((want - finger) / (before == RiderState.Air ? config.AirSteer : 1));
            // A rail or a hit moves the point the finger holds: start again from the rider.
            finger = before == RiderState.Grind || sim.State == RiderState.Grind || sim.Stumble > 0 ? sim.X : want;
            foreach (var e in sim.Events)
            {
                if (e.Type == EventType.Launch || e.Type == EventType.Grind && before == RiderState.Ground) combo.Clear();
                if (!forPoints || e.Type is not (EventType.Launch or EventType.Pop)) continue;
                int done = combo.Count;
                combo = BestTricks(config, combo, sim.AirTotal);
                foreach (var trick in combo.Skip(done)) recorder.QueueTrick(trick);
            }
            sim.Events.Clear();
        }
        return recorder.Replay;
    }

    /// <summary>How far a rider comes in this time without a crash.</summary>
    private static double DistanceAfter(double seconds, GameConfig config)
    {
        var sim = new Simulation(config, new FixedTrack());
        while (sim.Time < seconds) sim.Step(0);
        return sim.Distance;
    }

    /// <summary>The combo so far with the tricks that make the most of this much more air.</summary>
    private static List<Trick> BestTricks(GameConfig config, List<Trick> combo, double air)
    {
        var tricks = new List<Trick>(combo);
        List<Trick> best = combo;
        double most = config.TrickPoints(combo);
        Add(air - SpareAir);
        return best;

        void Add(double left)
        {
            foreach (var trick in (Trick[])[Trick.Grab, Trick.SpinLeft, Trick.Flip])
            {
                double seconds = config.Def(trick).Duration;
                if (seconds > left || tricks.Count - combo.Count == config.MaxQueue) continue;
                tricks.Add(trick);
                if (config.TrickPoints(tricks) is var points && points > most) (most, best) = (points, [.. tricks]);
                Add(left - seconds);
                tricks.RemoveAt(tricks.Count - 1);
            }
        }
    }

    /// <summary>
    /// Where to be at every <see cref="Dz"/> metres for the most coins, or for the most points from combos, or only to come through, without a crash. From the end back,
    /// each place on the grid gets what is still to be had from there on, and the way that leads to it: a place in the next row, or a whole jump
    /// or rail. Points are in thousands and before the multiplier, which a bot that lands everything has at its highest after four jumps.
    /// Ramps are only planned in the middle, where they give full air.
    /// </summary>
    private static double[] Line(GameConfig config, ITrackSource track, double finish, GoalKind goal)
    {
        bool forPoints = goal == GoalKind.Points;
        int rows = (int)(finish / Dz) + 2;
        double[][] coins = Grid<double>(), block = Grid<double>(); // block: what it costs to be there on the snow
        var lips = Grid<bool>();
        var onRail = Grid<TrackObject?>(); // where a rider gets on: at the front end, or coming down
        var jumps = new List<(double X, double Half, double Air)>[rows];
        var objects = new List<TrackObject>();
        track.Extend(finish, objects);
        foreach (var o in objects)
        {
            int row = (int)(o.Z / Dz), end = (int)((o.Z + o.Length) / Dz) + 1;
            double touch = o.Half + config.RiderHalf;
            switch (o.Type)
            {
                case ObjectType.Coin:
                    row = (int)Math.Round(o.Z / Dz);
                    Each(row, row, o.X, touch - Margin, (r, c) => coins[r][c] += goal == GoalKind.Coins ? 1 : 0);
                    break;
                case ObjectType.Ramp:
                    double middle = touch * config.Sweet - Margin;
                    Each((int)((o.Z - config.RampLength) / Dz), end, o.X, touch + Margin, (r, c) => block[r][c] -= Off(c, o.X) < middle ? 0 : Avoid);
                    Each(end, end, o.X, touch, (r, c) => lips[r][c] = true);
                    if (end < rows) (jumps[end] ??= []).Add((o.X, middle, o.Air));
                    break;
                case ObjectType.Rail:
                    double on = o.Half + config.RailCatch;
                    Each(row, end, o.X, on + Margin, (r, c) => block[r][c] -= r <= row + 1 && Off(c, o.X) < on - Margin ? 0 : Avoid);
                    Each(row + 1, (int)((o.Z + o.Length - config.RailLandLeft) / Dz) - 1, o.X, on - Margin, (r, c) => onRail[r][c] = o);
                    if (end < rows) (jumps[end] ??= []).Add((o.X, Dx, o.Air));
                    break;
                default: Each(row, row + 1, o.X, touch + Margin, (r, c) => block[r][c] -= Avoid); break;
            }
        }

        var worth = Grid<double>(); // the coins or points from there on, minus what must not be touched on the way
        var ways = Grid<int[]>();   // the columns of the next rows: one on the snow, all up to the landing for a jump, all up to the end for a rail
        double part = 0;
        for (int row = rows - 2; row >= 0; row--)
        {
            double[] ahead = [.. worth[row + 1].Zip(block[row + 1], (w, b) => w + b)];
            int reach = Reach(row, 1, ref part);
            for (int c = 0; c < Columns; c++)
            {
                (double most, int to) = Best(ahead, c, reach);
                worth[row][c] = most + coins[row][c];
                ways[row][c] = [to];
            }
            foreach (var jump in jumps[row] ?? []) Fly(row, jump.X, jump.Half, jump.Air);
            for (int c = 0; c < Columns; c++)
            {
                if (onRail[row][c] is not { } rail) continue;
                int middle = (int)Math.Round((rail.X + 1) / Dx), end = Math.Min(rows - 1, (int)((rail.Z + rail.Length) / Dz) + 1);
                worth[row][c] = coins[row][c] + worth[end][middle] + (forPoints ? rail.Length * config.GrindPoints / 1000 : 0);
                for (int r = row + 1; r < end; r++) worth[row][c] += coins[r][middle];
                ways[row][c] = [.. Enumerable.Repeat(middle, end - row)];
            }
        }

        var line = new double[rows];
        for (int row = 0, column = Columns / 2; row < rows - 1;)
            foreach (int to in ways[row][column]) line[++row] = -1 + (column = to) * Dx;
        return line;

        // The best way through the air from a lip or the end of a rail. Nothing can be hit there, nor in the first moment after the landing.
        void Fly(int row, double x, double half, double air)
        {
            double speed = config.CruiseAt(row * Dz) / Dz; // rows per second
            double points = forPoints ? config.TrickPoints(BestTricks(config, [], air)) / 1000 : 0;
            int end = Math.Min(rows - 1, row + (int)Math.Round(air * speed));
            double[] value = worth[end];
            var next = new int[end - row][];
            double part = 0;
            for (int r = end - 1; r >= row; r--)
            {
                int reach = Reach(r, config.AirSteer, ref part);
                double[] now = new double[Columns];
                next[r - row] = new int[Columns];
                for (int c = 0; c < Columns; c++)
                {
                    (now[c], next[r - row][c]) = Best(value, c, reach);
                    now[c] += coins[r][c];
                    // In its last moments a jump that crosses a lip ends there, with the next jump.
                    if (r > row && lips[r][c] && end - r < config.RampCatch * speed) (now[c], next[r - row][c]) = (worth[r][c] + block[r][c], -1);
                }
                value = now;
            }
            Each(row, row, x, half, (_, c) =>
            {
                worth[row][c] = value[c] + points;
                var way = new List<int>();
                for (int to = c; way.Count < next.Length && (to = next[way.Count][to]) >= 0;) way.Add(to);
                ways[row][c] = [.. way];
            });
        }

        // How many columns the steering allows from this row to the next. What is cut off counts for the row after.
        int Reach(int row, double share, ref double part)
        {
            part += Steering * share * Dz / config.CruiseAt(row * Dz) / Dx;
            int whole = (int)part;
            part -= whole;
            return whole;
        }

        static (double, int) Best(double[] values, int from, int reach)
        {
            (double Most, int To) best = (double.MinValue, from);
            for (int to = Math.Max(0, from - reach); to <= Math.Min(Columns - 1, from + reach); to++)
            {
                double value = values[to] - Math.Abs(to - from) * Dx * SteeringCost;
                if (value > best.Most) best = (value, to);
            }
            return best;
        }

        static double Off(int column, double x) => Math.Abs(-1 + column * Dx - x);

        void Each(int from, int to, double x, double half, Action<int, int> act)
        {
            for (int row = Math.Max(0, from); row <= Math.Min(rows - 1, to); row++)
                for (int column = 0; column < Columns; column++)
                    if (Off(column, x) < half) act(row, column);
        }

        T[][] Grid<T>() => [.. Enumerable.Range(0, rows).Select(_ => new T[Columns])];
    }
}
