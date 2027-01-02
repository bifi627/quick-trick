using System.Security.Claims;
using System.Security.Cryptography;
using Game.Core;
using Microsoft.EntityFrameworkCore;

namespace Server;

/// <summary>A seed the server gave to one player for one ranked run.</summary>
public sealed class Ticket
{
    public Guid Id { get; init; }
    public required int PlayerId { get; init; }
    public required string Board { get; init; }
    public string Mode { get; init; } = RunSetup.Endless;
    public string ChallengeId { get; init; } = "";
    public required uint Seed { get; init; }
    public int RulesVersion { get; init; } = GameConfig.RulesVersion;
    public DateTime IssuedAt { get; init; } = DateTime.UtcNow;
    public DateTime? UsedAt { get; set; }
}

public static class Boards
{
    public const string Endless = "endless";
    public const string Test = "test"; // runs of the editor and the test build

    public static bool Exists(string? board) => board is Endless or Test;
}

public sealed record TicketRequest(string? Board);

/// <summary>What the app needs to start the run. With another rules version than its own it must not use the ticket.</summary>
public sealed record TicketView(Guid TicketId, string Board, string Mode, string ChallengeId, uint Seed, int RulesVersion);

public static class TicketEndpoints
{
    public static void MapTickets(this IEndpointRouteBuilder v1) =>
        v1.MapPost("/tickets", async (TicketRequest request, ClaimsPrincipal user, ServerDb db, RunLimits limits) =>
        {
            if (!Boards.Exists(request.Board)) return Results.Problem("Unknown board.", statusCode: StatusCodes.Status400BadRequest);

            var player = await db.PlayerFor(user);
            await using var change = await db.LockPlayer(player.Id); // or requests at the same time would all find room for one more
            var yesterday = DateTime.UtcNow.AddDays(-1);
            if (await db.Tickets.CountAsync(t => t.PlayerId == player.Id && t.IssuedAt > yesterday) >= limits.TicketsPerDay)
                return Results.Problem("The player has taken too many tickets within a day.", statusCode: StatusCodes.Status429TooManyRequests);

            // Not Random: nobody may be able to work out the next seed from earlier ones.
            var seed = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
            var ticket = new Ticket { PlayerId = player.Id, Board = request.Board!, Seed = seed };
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync();
            await change.CommitAsync();
            return Results.Ok(new TicketView(ticket.Id, ticket.Board, ticket.Mode, ticket.ChallengeId, ticket.Seed, ticket.RulesVersion));
        });
}
