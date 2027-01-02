using System.Security.Claims;
using System.Text.Json.Serialization;
using Game.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Server;

/// <summary>A finished run. Its numbers are the server's own, from playing the replay again.</summary>
public sealed class Run
{
    public Guid Id { get; init; } // chosen by the app, so that sending a run twice stores it once
    public required int PlayerId { get; init; }
    public required string Board { get; init; }
    /// <summary>Played with a ticket. Only these count for the leaderboard.</summary>
    public required bool Ranked { get; init; }
    public Guid? TicketId { get; init; }
    public required int RulesVersion { get; init; }
    public required string Platform { get; init; }
    /// <summary>A daily run: the day whose challenge it played, as the app says. Null for any other run.</summary>
    public DateOnly? Day { get; init; }
    /// <summary>A daily run that was played on a later day of the week. Its medals count for the total, not for the streak.</summary>
    public bool Late { get; init; }
    /// <summary>A daily run: what it reached of the goal, such as coins. Null if it does not count, because it ended in game over and is no One Heart.</summary>
    public int? Goal { get; init; }
    /// <summary>A daily run: the medals it has won, 0 to 3.</summary>
    public int? Medals { get; init; }
    public DateTime ReceivedAt { get; init; } = DateTime.UtcNow;
    public required RunRecord Record { get; init; }
    /// <summary>What the app sent, without what comes after the end of the run.</summary>
    public required byte[] Replay { get; init; }
}

/// <summary>The ticket's id is in the replay. The board counts only without a ticket: a ticket has its own.</summary>
/// <param name="Day">The day whose challenge was played. Only for a daily run, which has no ticket.</param>
/// <param name="PlayedOn">The day it was played on, in UTC like all days. Apps that offer only today's challenge leave it out: then it is the same day.</param>
public sealed record RunUpload(string? Board, string? Version, string? Platform, byte[]? Replay, DateOnly? Day = null, DateOnly? PlayedOn = null);

/// <param name="Balance">The player's coins, those of this run included if it counts.</param>
/// <param name="Medals">What this run has won. Left out if it is not a daily one.</param>
public sealed record RunView(int Score, bool Ranked, int Balance, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Medals);

/// <summary>
/// Answers to an upload: 200 stored (now or earlier), 401, 408, 429 or 5xx try again later, any other 4xx refused for good.
/// </summary>
public static class RunEndpoints
{
    public const int LabelLength = 32; // of app version and platform
    private static readonly TimeSpan SlotWait = TimeSpan.FromSeconds(2);

    public static void MapRuns(this IEndpointRouteBuilder v1) =>
        v1.MapPut("/runs/{id:guid}", async (Guid id, RunUpload upload, ClaimsPrincipal user, ServerDb db, RunLimits limits, ReplaySlots slots, RefusedReplays refused, ILogger<Run> log) =>
        {
            var player = await db.PlayerFor(user);
            if (await Stored() is { } known) return known;
            if (id == Guid.Empty || !Boards.Exists(upload.Board) || !IsLabel(upload.Version) || !IsLabel(upload.Platform) || upload.Replay is null)
                return Refuse("The upload is not complete.");
            var yesterday = DateTime.UtcNow.AddDays(-1);
            if (await db.Runs.Where(r => r.PlayerId == player.Id && r.ReceivedAt > yesterday).SumAsync(r => (long)r.Replay.Length) >= limits.ReplayBytesPerDay)
                return Results.Problem("The player has sent too much within a day.", statusCode: StatusCodes.Status429TooManyRequests);
            if (refused.TooMany(player.Id)) return Results.Problem("Too many runs of the player were refused within an hour.", statusCode: StatusCodes.Status429TooManyRequests);

            if (!await slots.WaitAsync(SlotWait)) return TryAgain("The server is busy.");
            Replay replay;
            Ticket? ticket = null;
            Day? day = null;
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            // A phone's clock can be ahead, but no run comes from the future.
            var played = upload.PlayedOn > today ? today : upload.PlayedOn ?? upload.Day;
            Simulation end;
            RunRecord record;
            try
            {
                // Unpacking can take as much memory as playing takes time, so it needs a slot too.
                try { replay = Replay.Decode(upload.Replay); }
                catch (InvalidDataException) { return Refuse("The replay is damaged."); }

                var setup = replay.Setup;
                if (setup.RulesVersion > GameConfig.RulesVersion) return TryAgain("The server does not have these rules yet."); // the app was faster than the deploy
                if (setup.RulesVersion < GameConfig.RulesVersion) return Refuse("The run was played with old rules.");
                // The unlocked tricks do not affect the rules yet, so nobody would notice a wrong claim.
                if (setup.StartMetres != 0 || setup.Tricks != new RunSetup().Tricks) return Refuse("The run did not start like a normal run.");
                var length = TimeSpan.FromSeconds(replay.Steering.Count * Simulation.FixedStepSeconds);
                if (length > TimeSpan.FromMinutes(limits.RunMinutes)) return Refuse("The run is too long.");

                if (setup.TicketId != "")
                {
                    ticket = Guid.TryParse(setup.TicketId, out var ticketId) ? await db.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId) : null;
                    if (ticket is null || ticket.PlayerId != player.Id) return Refuse("The ticket is not one of this player.");
                    if (ticket.UsedAt is not null) return await Stored() ?? Refuse("The ticket is used."); // used by this very upload, arriving twice
                    if (ticket.RulesVersion != GameConfig.RulesVersion) return Refuse("The ticket is for old rules.");
                    var age = DateTime.UtcNow - ticket.IssuedAt;
                    if (age > TimeSpan.FromHours(limits.TicketHours)) return Refuse("The ticket is expired.");
                    if (age < length) return Refuse("The run is longer than the time since its ticket was given out.");
                    if (setup.Seed != ticket.Seed) return Refuse("The run was played with another seed than the ticket's.");
                }
                if (upload.Day is { } date)
                {
                    if (ticket is not null || setup.Mode != RunSetup.Daily) return Refuse("The run is of another mode.");
                    if (!DailyEndpoints.TakesRun(date, played!.Value, DateTime.UtcNow)) return Refuse("The day of the run is over or has not begun.");
                    day = await db.Days.AsNoTracking().SingleOrDefaultAsync(d => d.Date == date);
                    if (day is null || setup.Seed != day.Seed || setup.ChallengeId != day.ChallengeId) return Refuse("The run is not of that day's challenge.");
                }
                else if (setup.Mode != (ticket?.Mode ?? RunSetup.Endless) || setup.ChallengeId != (ticket?.ChallengeId ?? "")) return Refuse("The run is of another mode.");

                (end, record) = replay.Play(day?.Challenge.CreateRules());
            }
            finally { slots.Release(); }

            // Before the check for game over: a phone that calculates differently may see an end where we see none. 0 means that the phone saw none either.
            if (end.StateHash() != replay.EndHash && (replay.EndHash != 0 || end.State == RiderState.Over))
                log.LogWarning("Replay mismatch: run {Run} of player {Player}, app {Version} on {Platform}, ended {Phone:x16} there and {Server:x16} here",
                    id, player.Id, upload.Version, upload.Platform, replay.EndHash, end.StateHash());
            if (end.State != RiderState.Over) return Refuse("The run does not end in game over.");

            // Nothing plays what comes after the end, so it could be anything. A phone that calculates differently may have seen a later end; its run counts.
            var steps = (int)Math.Round(end.Time / Simulation.FixedStepSeconds);
            replay.Steering.RemoveRange(steps, replay.Steering.Count - steps);
            replay.Inputs.RemoveAll(i => i.Step >= steps);

            record.Version = upload.Version!;
            var medals = day?.Challenge.Medals(end);
            db.Runs.Add(new Run
            {
                Id = id,
                PlayerId = player.Id,
                Board = ticket?.Board ?? upload.Board!,
                Ranked = ticket is not null,
                TicketId = ticket?.Id,
                Day = day?.Date,
                Late = day is not null && played > day.Date,
                Goal = day is not null && end.Completed ? end.GoalCounts[0] : null,
                Medals = medals,
                RulesVersion = GameConfig.RulesVersion,
                Platform = upload.Platform!,
                Record = record,
                Replay = replay.Encode(), // not the bytes that came: they can hold more than Decode reads
            });
            await using (var change = await db.LockPlayer(player.Id))
            {
                if (ticket is not null)
                {
                    if (await Stored() is { } meanwhile) return meanwhile; // the same upload arrived twice; counted twice, it could overlap with itself
                    if (await db.Overlaps(ticket, record.Seconds)) return Refuse("The player's runs overlap: they are longer than the time since their tickets were given out.");
                    ticket.UsedAt = DateTime.UtcNow;
                }
                try { await db.SaveChangesAsync(); }
                catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Another upload with this run id or this ticket was faster.
                    await change.RollbackAsync();
                    return await Stored() ?? Refuse("The ticket is used.");
                }
                await change.CommitAsync();
            }
            return Results.Ok(new RunView(record.Score, ticket is not null, await db.BalanceOf(player.Id), medals));

            async Task<IResult?> Stored()
            {
                var run = await db.Runs.Where(r => r.Id == id).Select(r => new { r.PlayerId, r.Record.Score, r.Ranked, r.Medals }).SingleOrDefaultAsync();
                if (run is null) return null;
                return run.PlayerId == player.Id ? Results.Ok(new RunView(run.Score, run.Ranked, await db.BalanceOf(player.Id), run.Medals)) : Refuse("The run id is taken.");
            }

            IResult Refuse(string why)
            {
                refused.Count(player.Id);
                log.LogInformation("Run {Run} of player {Player} refused: {Why}", id, player.Id, why);
                return Results.Problem(why, statusCode: StatusCodes.Status422UnprocessableEntity);
            }
        });

    /// <summary>
    /// Whether a run on this ticket cannot have been played one after the other with the player's stored ones. A run starts after its ticket was given out, so since
    /// any ticket the runs on it and on later ones took no more time than has passed. All tickets up to this run's are checked, or tickets taken together and used
    /// oldest first would get through. Runs taken off the board count too.
    /// </summary>
    private static async Task<bool> Overlaps(this ServerDb db, Ticket ticket, int seconds)
    {
        var runs = await (from r in db.Runs join t in db.Tickets on r.TicketId equals t.Id where r.PlayerId == ticket.PlayerId select new { t.IssuedAt, r.Record.Seconds }).ToListAsync();
        runs.Add(new { ticket.IssuedAt, Seconds = seconds });
        var (now, played) = (DateTime.UtcNow, 0L);
        foreach (var run in runs.OrderByDescending(r => r.IssuedAt))
        {
            played += run.Seconds; // whole seconds, rounded down: never more than was played
            if (run.IssuedAt <= ticket.IssuedAt && TimeSpan.FromSeconds(played) > now - run.IssuedAt) return true;
        }
        return false;
    }

    private static IResult TryAgain(string why) => Results.Problem(why, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static bool IsLabel(string? text) => text is { Length: > 0 and <= LabelLength } && text.All(c => c is >= ' ' and <= '~');
}
