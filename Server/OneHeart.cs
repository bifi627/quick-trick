using Game.Core;

namespace Server;

/// <summary>
/// Makes a One Heart from a seed. The marks are always the same, because how far a player comes hardly depends on the track.
/// But a crowded track can have a place with no way through, so a bot has to reach the third mark first. See docs/server.md, "Daily challenge".
/// </summary>
public static class OneHeart
{
    // Metres, chosen by the Owner. Where they come from: docs/server.md.
    private static readonly int[] Marks = [500, 1500, 3000];

    /// <summary>The bot's run on the track of this seed, up to the third mark.</summary>
    public static Replay Ride(uint seed) => DailyBot.Ride(DailyChallenge.OneHeart, seed, Marks[2]);

    /// <summary>The challenge on this track, or null if the bot did not reach the third mark there: then take another seed.</summary>
    public static DailyChallenge? Make(uint seed) => Make(Ride(seed));

    /// <summary>The challenge this ride of the bot makes, or null.</summary>
    public static DailyChallenge? Make(Replay ride)
    {
        var challenge = new DailyChallenge(DailyChallenge.OneHeart, ride.Setup.Seed, Marks);
        var (end, _) = ride.Play(challenge.CreateRules()); // checked the way a player's run is
        return challenge.Medals(end) == 3 ? challenge : null;
    }
}
