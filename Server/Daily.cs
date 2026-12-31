using System.Security.Claims;
using System.Security.Cryptography;
using Game.Core;
using Microsoft.EntityFrameworkCore;

namespace Server;

/// <summary>The daily challenge of one date, from 00:00 to 24:00 UTC. Written once, at the first request of the day or in advance by the Owner (docs/server.md).</summary>
public sealed class Day
{
    public required DateOnly Date { get; init; }
    public required string ChallengeId { get; init; }
    public required uint Seed { get; init; }
    public required int[] Marks { get; init; }

    public DailyChallenge Challenge => new(ChallengeId, Seed, Marks);
}

/// <summary>Today's challenge and what the player has won. An app with another rules version must not start it: its run would be refused.</summary>
/// <param name="Best">The player's best result of the day, such as coins. Null until a run has counted: not after a game over, except in a One Heart.</param>
/// <param name="Medals">Of today's best run.</param>
/// <param name="Total">The medals of all days, today's included.</param>
/// <param name="Streak">Days in a row with a medal won on the day itself, up to today, or up to yesterday while today has none.</param>
/// <param name="Earlier">The days of this week before today, from Monday on. They can still be played.</param>
public sealed record DailyView(DateOnly Day, string ChallengeId, uint Seed, int[] Marks, int RulesVersion, int? Best, int Medals, int Total, int Streak, EarlierDay[] Earlier);

public sealed record EarlierDay(DateOnly Day, string ChallengeId, uint Seed, int[] Marks, int? Best, int Medals);

public static class DailyEndpoints
{
    private static readonly SemaphoreSlim Making = new(1);
    private const int MostTries = 50; // a few seeds in a hundred make no good challenge
    private static readonly Func<uint, DailyChallenge?>[] Kinds = [CoinHunt.Make, TrickJam.Make, OneHeart.Make];

    public static void MapDaily(this IEndpointRouteBuilder v1) =>
        v1.MapGet("/daily", async (ClaimsPrincipal user, ServerDb db, ILogger<Day> log) =>
        {
            var player = await db.PlayerFor(user);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var week = await db.DaysOfWeek(today, log);
            // The best run of a day counts, however many there are.
            var won = await db.Runs.Where(r => r.PlayerId == player.Id && r.Day != null).GroupBy(r => r.Day!.Value)
                .Select(runs => new { Day = runs.Key, Best = runs.Max(r => r.Goal), Medals = runs.Max(r => r.Medals) ?? 0, OnTheDay = runs.Max(r => r.Late ? 0 : r.Medals) > 0 })
                .ToDictionaryAsync(w => w.Day);
            var days = week.Select(d => new EarlierDay(d.Date, d.ChallengeId, d.Seed, d.Marks, won.GetValueOrDefault(d.Date)?.Best, won.GetValueOrDefault(d.Date)?.Medals ?? 0)).ToArray();
            var last = days[^1];
            return new DailyView(last.Day, last.ChallengeId, last.Seed, last.Marks, GameConfig.RulesVersion, last.Best, last.Medals, won.Values.Sum(w => w.Medals),
                Streak(won.Values.Where(w => w.OnTheDay).Select(w => w.Day).ToHashSet(), today), days[..^1]);
        });

    /// <summary>Monday to this date. A day nobody asked for has no challenge yet, so it gets one now: it can still be played.</summary>
    private static async Task<List<Day>> DaysOfWeek(this ServerDb db, DateOnly date, ILogger log)
    {
        var monday = Monday(date);
        var days = await db.Days.AsNoTracking().Where(d => d.Date >= monday && d.Date <= date).ToListAsync();
        for (var d = monday; d <= date; d = d.AddDays(1))
            if (days.All(known => known.Date != d)) days.Add(await db.MakeDay(d, log));
        return [.. days.OrderBy(d => d.Date)];
    }

    /// <summary>The kinds take turns by date. Null if this seed makes no good challenge.</summary>
    public static DailyChallenge? Make(DateOnly date, uint seed) => Kinds[date.DayNumber % Kinds.Length](seed);

    /// <summary>One at a time: it takes a second of computing, and after midnight everybody asks at once. Whoever had to wait finds the day made.</summary>
    private static async Task<Day> MakeDay(this ServerDb db, DateOnly date, ILogger log)
    {
        await Making.WaitAsync();
        try
        {
            if (await db.Days.AsNoTracking().SingleOrDefaultAsync(d => d.Date == date) is { } known) return known;
            log.LogInformation("Making the daily challenge of {Date}", date);
            return await db.WriteDay(date);
        }
        finally { Making.Release(); }
    }

    private static async Task<Day> WriteDay(this ServerDb db, DateOnly date)
    {
        var seed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
        DailyChallenge? made = null;
        for (var i = 0; made is null && i < MostTries; i++) made = Make(date, unchecked(seed + (uint)i));
        if (made is null) throw new InvalidOperationException($"No good daily challenge from seed {seed} on.");

        // During a deploy two servers run, and the Owner can write a day by hand: the database keeps the first, and everybody gets that one.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Days" ("Date", "ChallengeId", "Seed", "Marks") VALUES ({date}, {made.Id}, {(long)made.Seed}, {made.Marks.ToArray()})
            ON CONFLICT ("Date") DO NOTHING
            """);
        return await db.Days.AsNoTracking().SingleAsync(d => d.Date == date);
    }

    /// <param name="won">The days with a medal won on the day itself.</param>
    public static int Streak(IReadOnlySet<DateOnly> won, DateOnly today)
    {
        var last = won.Contains(today) ? today : today.AddDays(-1); // today can still be won
        var streak = 0;
        while (won.Contains(last.AddDays(-streak))) streak++;
        return streak;
    }

    /// <summary>Whether a run on the challenge of a date is taken now: played on that day or a later one of the same week, Monday to Sunday.</summary>
    public static bool TakesRun(DateOnly date, DateOnly played, DateTime now) => date <= played && Monday(date) == Monday(played) && IsOpen(played, now);

    private static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>A run can arrive from the start of the day it was played on until 24 hours after the end, because it may have been played offline.</summary>
    public static bool IsOpen(DateOnly date, DateTime now)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        return now >= start && now < start.AddHours(48);
    }
}
