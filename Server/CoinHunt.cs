using Game.Core;

namespace Server;

/// <summary>
/// Makes a Coin Hunt from a seed: a bot plans the line with the most coins, rides it in the real rules, and the marks are shares
/// of what it collected. So every mark can be reached, because somebody has reached it. See docs/server.md, "Daily challenge".
/// </summary>
public static class CoinHunt
{
    /// <summary>How fast the bot steers at most, in slope half-widths per second. A guess at what a person does; #116 can measure it.</summary>
    private const double Steering = 1.5;
    /// <summary>A bot that collects fewer makes no challenge: the track has too little to hunt.</summary>
    public const int FewestCoins = 80;
    private static readonly int[] Shares = [40, 65, 90]; // percent of the bot's coins

    // The grid of the plan: metres along the track, slope half-widths across it.
    private const double Dz = 0.6, Dx = 0.01;
    private const int Columns = 201;
    private const double Margin = 0.03;    // half-widths the bot keeps to spare, at coins and at obstacles
    private const double Avoid = 30;       // what touching an obstacle costs in the plan, in coins
    private const double SteeringCost = 0.01; // coins per half-width, so that the bot goes straight where it makes no difference
    private const double Reaction = 0.035; // seconds the board follows behind the finger, so the bot steers that much ahead

    /// <summary>The challenge on this track, or null if it does not make a good one: then take another seed.</summary>
    public static DailyChallenge? Make(uint seed)
    {
        var (end, _) = Ride(seed).Play(); // checked the way a player's run is
        if (!end.Completed || end.Hearts < new GameConfig().Hearts || end.GoalCounts[0] < FewestCoins) return null;
        return Marks(end.GoalCounts[0]) is { } marks ? new DailyChallenge(DailyChallenge.CoinHunt, seed, marks) : null;
    }

    /// <summary>The shares of this many coins, to the nearest ten but never more than there were. Null if they are not three different marks.</summary>
    public static int[]? Marks(int coins)
    {
        var marks = Shares.Select(share => Math.Min((coins * share + 500) / 1000 * 10, coins / 10 * 10)).ToArray();
        return marks[0] > 0 && marks[0] < marks[1] && marks[1] < marks[2] ? marks : null;
    }

    /// <summary>The bot's run on the track of this seed.</summary>
    public static Replay Ride(uint seed)
    {
        var setup = new RunSetup { Mode = RunSetup.Daily, ChallengeId = DailyChallenge.CoinHunt, Seed = seed };
        var config = setup.CreateConfig();
        var rules = setup.CreateRules();
        double[] line = Line(config, setup.CreateTrack(config), rules.FinishAt);

        var sim = new Simulation(config, setup.CreateTrack(config), rules);
        var recorder = new RunRecorder(sim, setup);
        double finger = 0;
        while (sim.State != RiderState.Over)
        {
            double at = (sim.Distance + sim.Speed * Reaction) / Dz;
            int row = Math.Clamp((int)at, 0, line.Length - 2);
            double want = line[row] + (line[row + 1] - line[row]) * Math.Clamp(at - row, 0, 1);
            // A hit or a jump moves the point the finger holds, and nobody outside sees where to: start again from the rider.
            if (sim.Stumble > 0 || sim.State != RiderState.Ground) finger = sim.X;
            recorder.Step(want - finger);
            finger = want;
            sim.Events.Clear();
        }
        return recorder.Replay;
    }

    /// <summary>
    /// Where to be at every <see cref="Dz"/> metres for the most coins, without touching anything else. From the finish line back,
    /// each place on the grid gets the coins still to be had from there on, and which place in the next row leads to them.
    /// It stays on the snow. Coins on rails and above ramps are left out, so a good player can beat it.
    /// </summary>
    private static double[] Line(GameConfig config, ITrackSource track, double finish)
    {
        int rows = (int)(finish / Dz) + 2;
        var worth = new double[rows, Columns]; // of being there: coins, minus what must not be touched
        var objects = new List<TrackObject>();
        track.Extend(finish, objects);
        foreach (var o in objects)
        {
            double touch = o.Half + config.RiderHalf;
            switch (o.Type)
            {
                case ObjectType.Coin:
                    int row = (int)Math.Round(o.Z / Dz);
                    Add(row, row, o.X, touch - Margin, 1);
                    break;
                case ObjectType.Ramp: Block(o.Z - config.RampLength, o.Z, o.X, touch); break;
                case ObjectType.Rail: Block(o.Z, o.Z + o.Length, o.X, o.Half + config.RailCatch); break;
                default: Block(o.Z, o.Z, o.X, touch); break;
            }
        }

        var next = new int[rows, Columns];
        double reachable = 0; // columns the steering allows from one row to the next; what is cut off counts for the next row
        for (int row = rows - 2; row >= 0; row--)
        {
            reachable += Steering * Dz / config.CruiseAt(row * Dz) / Dx;
            int reach = (int)reachable;
            reachable -= reach;
            for (int from = 0; from < Columns; from++)
            {
                double most = double.MinValue;
                for (int to = Math.Max(0, from - reach); to <= Math.Min(Columns - 1, from + reach); to++)
                {
                    double value = worth[row + 1, to] - Math.Abs(to - from) * Dx * SteeringCost;
                    if (value <= most) continue;
                    most = value;
                    next[row, from] = to;
                }
                worth[row, from] += most;
            }
        }

        var line = new double[rows];
        for (int row = 0, column = Columns / 2; row < rows; column = next[row++, column]) line[row] = -1 + column * Dx;
        return line;

        void Block(double from, double to, double x, double half) =>
            Add((int)Math.Floor(from / Dz), (int)Math.Ceiling(to / Dz), x, half + Margin, -Avoid);

        void Add(int from, int to, double x, double half, double value)
        {
            for (int row = Math.Max(0, from); row <= Math.Min(rows - 1, to); row++)
                for (int column = 0; column < Columns; column++)
                    if (Math.Abs(-1 + column * Dx - x) < half) worth[row, column] += value;
        }
    }
}
