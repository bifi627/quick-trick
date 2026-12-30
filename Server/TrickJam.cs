using Game.Core;

namespace Server;

/// <summary>Makes a Trick Jam from a seed, as <see cref="CoinHunt"/> makes a hunt: the marks are shares of the points a bot got on this track.</summary>
public static class TrickJam
{
    // Percent of the bot's points. It never bails and always finds the best combo that fits, so no player comes near it: the runs behind these numbers are in docs/server.md.
    private static readonly int[] Shares = [10, 20, 35];

    /// <summary>The bot's run on the track of this seed.</summary>
    public static Replay Ride(uint seed) => DailyBot.Ride(DailyChallenge.TrickJam, seed);

    /// <summary>The challenge on this track, or null if the bot lost a heart there: then take another seed.</summary>
    public static DailyChallenge? Make(uint seed) => Make(Ride(seed));

    /// <summary>The challenge this ride of the bot makes, or null.</summary>
    public static DailyChallenge? Make(Replay ride)
    {
        var (end, _) = ride.Play(); // checked the way a player's run is
        return end.Completed && end.Hearts == new GameConfig().Hearts ? new DailyChallenge(DailyChallenge.TrickJam, ride.Setup.Seed, Marks(end.GoalCounts[0])) : null;
    }

    /// <summary>The shares of this many points, to the nearest thousand.</summary>
    public static int[] Marks(int points) => [.. Shares.Select(share => (points / 100 * share + 500) / 1000 * 1000)];
}
