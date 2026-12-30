using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Game.Core;

/// <summary>
/// The daily challenge of one day as the server describes it, with what this player has won.
/// Only the server grants medals: what a run has reached here is <see cref="ridden"/> until it answers.
/// </summary>
[Serializable]
public class Daily
{
    // The field names are those of the JSON: JsonUtility cannot map them. It makes 0 of a best that is null.
    public string day, challengeId;
    public uint seed;
    public int[] marks;
    public int best, medals;
    public int ridden; // ours: the best result of the finished runs that the server has not answered yet

    /// <summary>What to play, or null if this version of the app cannot: its rules are not the server's, or it does not know the kind.</summary>
    public DailyChallenge Challenge { get; internal set; }

    /// <summary>The goal is points from combos.</summary>
    public bool ForPoints => challengeId == DailyChallenge.TrickJam;

    /// <summary>In the run the goal's count is the score: nothing else counts, so another number would only confuse. A Coin Hunt keeps the usual one.</summary>
    public bool IsTheScore => challengeId != DailyChallenge.CoinHunt;

    /// <summary>The icon of what the goal counts, for <see cref="Hud.Icon"/>.</summary>
    public string Icon => challengeId switch { DailyChallenge.TrickJam => "points", DailyChallenge.OneHeart => "flag", _ => "coins" };

    /// <summary>The player's best result of the day, 0 without a finished run.</summary>
    public int Best => Math.Max(best, ridden);

    /// <summary>How many marks a result reaches.</summary>
    public int Reached(int result) => marks.Count(mark => mark <= result);

    /// <summary>The server has granted the medal for this mark, 0 to 2.</summary>
    public bool Has(int mark) => mark < medals;

    /// <summary>The mark is reached, but the server has not said so yet.</summary>
    public bool Waits(int mark) => !Has(mark) && ridden >= marks[mark];

    /// <summary>0 for Monday to 6 for Sunday.</summary>
    public int Weekday => ((int)Date.DayOfWeek + 6) % 7;

    private DateTime Date => DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) ? date : default;

    internal bool IsComplete => Date != default && marks is { Length: 3 };
}

/// <summary>Today's challenge, with the days of this week before it, which can still be played. <see cref="Leaderboard"/> fetches it and keeps it on the phone.</summary>
[Serializable]
public sealed class DailyWeek : Daily
{
    public int rulesVersion, total, streak;
    public Daily[] earlier; // from Monday on

    /// <summary>Monday to today.</summary>
    public IEnumerable<Daily> Days => earlier.Append(this);

    /// <summary>The challenge of this date, or null if it is not of this week.</summary>
    public Daily Find(string date) => Days.FirstOrDefault(d => d.day == date);

    /// <summary>The one of this date, or today's if there is none of it.</summary>
    public Daily FindOrToday(string date) => Find(date) ?? this;

    /// <summary>Null for anything that is not a daily challenge.</summary>
    public static DailyWeek Parse(string json)
    {
        if (Account.Parse<DailyWeek>(json) is not { } week || !week.IsComplete) return null;
        week.earlier = week.earlier?.Where(day => day.IsComplete).ToArray() ?? Array.Empty<Daily>();
        if (week.rulesVersion != GameConfig.RulesVersion) return week;
        foreach (Daily day in week.Days)
            try { day.Challenge = new DailyChallenge(day.challengeId, day.seed, day.marks); }
            catch (Exception e) when (e is NotSupportedException or ArgumentException) { } // newer than this app
        return week;
    }
}
