using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Server;

/// <summary>Somebody who has the app. The id is also the number tag shown after the name ("Dennis #1000"), so no two players look the same.</summary>
public sealed class Player
{
    public int Id { get; init; }
    public required string FirebaseUid { get; init; }
    public required string Name { get; set; }
    public DateTime Created { get; init; }
}

/// <summary>What the app gets to see of a player.</summary>
public sealed record PlayerView(string Name, int Tag);

public sealed record NameRequest(string? Name);

public static class PlayerEndpoints
{
    public static void MapPlayer(this IEndpointRouteBuilder v1)
    {
        // Both create the player if needed, so the app can call them in any order and repeat them.
        v1.MapPut("/player", async (ClaimsPrincipal user, ServerDb db) => View(await db.PlayerFor(user)));

        v1.MapPut("/player/name", async (NameRequest request, ClaimsPrincipal user, ServerDb db) =>
        {
            if (!PlayerName.TryClean(request.Name, out var name, out var problem))
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);

            var player = await db.PlayerFor(user);
            player.Name = name;
            await db.SaveChangesAsync();
            return Results.Ok(View(player));
        });
    }

    /// <summary>The player behind a checked token. A new one gets a generated name, which stays if they decline to choose one.</summary>
    public static async Task<Player> PlayerFor(this ServerDb db, ClaimsPrincipal user)
    {
        var uid = user.FindFirstValue("sub")!;
        if (await db.Players.SingleOrDefaultAsync(p => p.FirebaseUid == uid) is { } known) return known;

        // Two first requests can arrive together: the database keeps one of them.
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Players" ("FirebaseUid", "Name") VALUES ({uid}, {PlayerName.Generate()}) ON CONFLICT ("FirebaseUid") DO NOTHING""");
        return await db.Players.SingleAsync(p => p.FirebaseUid == uid);
    }

    private static PlayerView View(Player player) => new(player.Name, player.Id);
}
