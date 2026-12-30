using Game.Core;

namespace Server;

/// <summary>
/// Makes a Coin Hunt from a seed: a bot plans the way with the most coins, rides it in the real rules, and the marks are shares
/// of what it collected. So every mark can be reached, because somebody has reached it. See docs/server.md, "Daily challenge".
/// </summary>
public static class CoinHunt
{
    /// <summary>A bot that collects fewer makes no challenge: the track has too little to hunt.</summary>
    public const int FewestCoins = 80;
    private static readonly int[] Shares = [45, 75, 100]; // percent of the bot's coins

    /// <summary>The bot's run on the track of this seed.</summary>
    public static Replay Ride(uint seed) => DailyBot.Ride(DailyChallenge.CoinHunt, seed);

    /// <summary>The challenge on this track, or null if it does not make a good one: then take another seed.</summary>
    public static DailyChallenge? Make(uint seed) => Make(Ride(seed));

    /// <summary>The challenge this ride of the bot makes, or null.</summary>
    public static DailyChallenge? Make(Replay ride)
    {
        var (end, _) = ride.Play(); // checked the way a player's run is
        if (!end.Completed || end.Hearts < new GameConfig().Hearts || end.GoalCounts[0] < FewestCoins) return null;
        return Marks(end.GoalCounts[0]) is { } marks ? new DailyChallenge(DailyChallenge.CoinHunt, ride.Setup.Seed, marks) : null;
    }

    /// <summary>The shares of this many coins, to the nearest ten but never more than there were. Null if they are not three different marks.</summary>
    public static int[]? Marks(int coins)
    {
        var marks = Shares.Select(share => Math.Min((coins * share + 500) / 1000 * 10, coins / 10 * 10)).ToArray();
        return marks[0] > 0 && marks[0] < marks[1] && marks[1] < marks[2] ? marks : null;
    }
}
