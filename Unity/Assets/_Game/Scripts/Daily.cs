using System;
using System.Linq;
using Game.Core;

/// <summary>
/// The daily challenge of one day as the server describes it, with what this player has won. <see cref="Leaderboard"/> fetches it and keeps it on
/// the phone. Only the server grants medals: what a run has reached here is <see cref="ridden"/> until it answers.
/// </summary>
[Serializable]
public sealed class Daily
{
    // The field names are those of the JSON: JsonUtility cannot map them. It makes 0 of a best that is null.
    public string day, challengeId;
    public uint seed;
    public int[] marks;
    public int rulesVersion, best, medals, total;
    public int ridden; // ours: the best result of the finished runs that the server has not answered yet

    /// <summary>What to play, or null if this version of the app cannot: its rules are not the server's, or it does not know the kind.</summary>
    public DailyChallenge Challenge { get; private set; }

    /// <summary>The player's best result of the day, 0 without a finished run.</summary>
    public int Best => Math.Max(best, ridden);

    /// <summary>How many marks a result reaches.</summary>
    public int Reached(int result) => marks.Count(mark => mark <= result);

    /// <summary>The server has granted the medal for this mark, 0 to 2.</summary>
    public bool Has(int mark) => mark < medals;

    /// <summary>The mark is reached, but the server has not said so yet.</summary>
    public bool Waits(int mark) => !Has(mark) && ridden >= marks[mark];

    /// <summary>Null for anything that is not a daily challenge.</summary>
    public static Daily Parse(string json)
    {
        if (Account.Parse<Daily>(json) is not { day: { Length: > 0 }, marks: { Length: 3 } } daily) return null;
        if (daily.rulesVersion != GameConfig.RulesVersion) return daily;
        try { daily.Challenge = new DailyChallenge(daily.challengeId, daily.seed, daily.marks); }
        catch (Exception e) when (e is NotSupportedException or ArgumentException) { } // newer than this app
        return daily;
    }
}
