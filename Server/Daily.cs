using System.Security.Claims;
using System.Security.Cryptography;
using Game.Core;
using Microsoft.EntityFrameworkCore;

namespace Server;

/// <summary>The daily challenge of one date, from 00:00 to 24:00 UTC. Written once, at the first request of the day or in advance by Dennis (docs/server.md).</summary>
public sealed class Day
{
    public required DateOnly Date { get; init; }
    public required string ChallengeId { get; init; }
    public required uint Seed { get; init; }
    public required int[] Marks { get; init; }

    public DailyChallenge Challenge => new(ChallengeId, Seed, Marks);
}

/// <summary>Today's challenge and what the player has won. An app with another rules version must not start it: its run would be refused.</summary>
/// <param name="Best">The player's best result of the day, such as coins. Null until a run has reached the finish line.</param>
/// <param name="Medals">Of today's best run.</param>
/// <param name="Total">The medals of all days, today's included.</param>
public sealed record DailyView(DateOnly Day, string ChallengeId, uint Seed, int[] Marks, int RulesVersion, int? Best, int Medals, int Total);

public static class DailyEndpoints
{
    private const int MostTries = 50; // about one seed in a hundred makes no good challenge

    public static void MapDaily(this IEndpointRouteBuilder v1) =>
        v1.MapGet("/daily", async (ClaimsPrincipal user, ServerDb db) =>
        {
            var player = await db.PlayerFor(user);
            var day = await db.DayFor(DateOnly.FromDateTime(DateTime.UtcNow));
            // The best run of a day counts, however many there are.
            var won = await db.Runs.Where(r => r.PlayerId == player.Id && r.Day != null).GroupBy(r => r.Day)
                .Select(runs => new { Day = runs.Key, Best = runs.Max(r => r.Goal), Medals = runs.Max(r => r.Medals) ?? 0 }).ToListAsync();
            var today = won.SingleOrDefault(w => w.Day == day.Date);
            return new DailyView(day.Date, day.ChallengeId, day.Seed, day.Marks, GameConfig.RulesVersion, today?.Best, today?.Medals ?? 0, won.Sum(w => w.Medals));
        }).RequireRateLimiting(PerPlayer.Policy);

    /// <summary>The challenge of this date, which is made now if there is none.</summary>
    public static async Task<Day> DayFor(this ServerDb db, DateOnly date)
    {
        if (await Stored() is { } known) return known;

        var seed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
        DailyChallenge? made = null;
        for (var i = 0; made is null && i < MostTries; i++) made = CoinHunt.Make(unchecked(seed + (uint)i));
        if (made is null) throw new InvalidOperationException($"No good daily challenge from seed {seed} on.");

        // The first requests of a day can arrive together: the database keeps one of their challenges, and everybody gets that one.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "Days" ("Date", "ChallengeId", "Seed", "Marks") VALUES ({date}, {made.Id}, {(long)made.Seed}, {made.Marks.ToArray()})
            ON CONFLICT ("Date") DO NOTHING
            """);
        return (await Stored())!;

        Task<Day?> Stored() => db.Days.AsNoTracking().SingleOrDefaultAsync(d => d.Date == date);
    }

    /// <summary>A run can arrive from the start of its day until 24 hours after the end, because it may have been played offline.</summary>
    public static bool IsOpen(DateOnly date, DateTime now)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        return now >= start && now < start.AddHours(48);
    }
}
