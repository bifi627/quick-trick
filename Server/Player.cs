using System.Security.Claims;
using Game.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;

namespace Server;

/// <summary>Somebody who has the app. The id is also the number tag shown after the name ("Rider #1000"), so no two players look the same.</summary>
public sealed class Player
{
    public int Id { get; init; }
    public required string FirebaseUid { get; init; }
    public required string Name { get; set; }
    public DateTime Created { get; init; }
    /// <summary>The entries of the app's quest progress: done challenges, and finished or skipped tutorials with a minus before the id.</summary>
    public string[] Quests { get; init; } = [];
    /// <summary>The player whose login this one's device changed to. Deleting the other deletes this one too. Null again if this one still asks for something.</summary>
    public int? ReplacedById { get; init; }
}

/// <summary>What the app gets to see of a player.</summary>
/// <param name="Balance">The coins they have, see <see cref="PlayerEndpoints.BalanceOf"/>.</param>
public sealed record PlayerView(string Name, int Tag, int Balance);

public sealed record NameRequest(string? Name);

/// <summary>Quest progress, in both directions.</summary>
public sealed record QuestsView(string?[]? Quests);

public static class PlayerEndpoints
{
    /// <summary>The scheme that checks the token of a player who is to be replaced, and the header it comes in.</summary>
    public const string Replaced = "Replaced-Player";

    /// <summary>Every entry that <see cref="QuestProgress"/> can save.</summary>
    private static readonly string[] KnownQuests = [.. Quests.All.SelectMany(q => q.Challenges.Select(c => c.Id).Append("-" + q.Id))];

    public static void MapPlayer(this IEndpointRouteBuilder v1)
    {
        // All but the last create the player if needed, so the app can call them in any order and repeat them.
        v1.MapPut("/player", async (ClaimsPrincipal user, ServerDb db) => await db.View(await db.PlayerFor(user)));

        v1.MapPut("/player/name", async (NameRequest request, ClaimsPrincipal user, ServerDb db) =>
        {
            if (!PlayerName.TryClean(request.Name, out var name, out var problem))
                return Results.BadRequest(problem);

            var player = await db.PlayerFor(user);
            player.Name = name;
            await db.SaveChangesAsync();
            return Results.Ok(await db.View(player));
        });

        // Adds to what is stored and answers with all of it. Nothing is ever taken away, so devices can send in any order.
        v1.MapPut("/player/quests", async (QuestsView request, ClaimsPrincipal user, ServerDb db) =>
        {
            // Only what this server knows, which also limits what a player can store. An app that is ahead keeps the rest and sends it again.
            var sent = KnownQuests.Intersect(request.Quests ?? []).ToArray();
            var player = await db.PlayerFor(user);
            // One statement, so that two devices at the same time do not lose an entry.
            var all = await db.Database.SqlQuery<string[]>($"""
                UPDATE "Players" SET "Quests" = "Quests" || ARRAY(SELECT unnest({sent}) EXCEPT SELECT unnest("Quests"))
                WHERE "Id" = {player.Id} RETURNING "Quests" AS "Value"
                """).ToListAsync();
            return new QuestsView(all.Single());
        });

        // A device changes from its own anonymous player to the login's. It has to prove that it is both.
        v1.MapPut("/player/replaced", async (HttpContext http, ClaimsPrincipal user, ServerDb db) =>
        {
            var replaced = (await http.AuthenticateAsync(Replaced)).Principal;
            // Never a player with a login: somebody could still sign in as that one. It also rules out that two replace each other.
            if (replaced is null || !IsAnonymous(replaced) || IsAnonymous(user))
                return Results.Problem("Only a login can replace a player, and only an anonymous one.", statusCode: StatusCodes.Status400BadRequest);

            var player = await db.PlayerFor(user);
            var uid = replaced.FindFirstValue("sub");
            await db.Players.Where(p => p.FirebaseUid == uid && p.Id != player.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReplacedById, player.Id));
            return Results.Ok(await db.View(player));
        });

        // The database deletes the player's runs and tickets with them, and the players they replaced with theirs.
        v1.MapDelete("/player", async (ClaimsPrincipal user, ServerDb db, IMemoryCache cache) =>
        {
            var uid = user.FindFirstValue("sub");
            cache.Set(DeletedKey(uid), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), TimeSpan.FromHours(2));
            await db.Players.Where(p => p.FirebaseUid == uid).ExecuteDeleteAsync();
            return Results.NoContent();
        });
    }

    /// <summary>
    /// Refuses a token from before its player was deleted. It is good for up to an hour more, and another device that is still running would create the
    /// player again. After a new login the account may be used, in case only our half of the deletion worked.
    /// </summary>
    // ponytail: in memory, so a restart within that hour forgets it. A table, if that ever matters.
    public static async ValueTask<object?> RefuseDeleted(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var (http, user) = (context.HttpContext, context.HttpContext.User);
        var deleted = http.RequestServices.GetRequiredService<IMemoryCache>().TryGetValue(DeletedKey(user.FindFirstValue("sub")), out long at);
        _ = long.TryParse(user.FindFirstValue("auth_time"), out var login); // when they signed in, also in a token that was renewed since
        return deleted && login <= at && !HttpMethods.IsDelete(http.Request.Method) ? Results.Unauthorized() : await next(context);
    }

    private static object DeletedKey(string? uid) => (nameof(RefuseDeleted), uid);

    /// <summary>Firebase marks the tokens of an account without a login.</summary>
    private static bool IsAnonymous(ClaimsPrincipal user) => user.FindFirstValue("provider_id") == "anonymous";

    /// <summary>The player behind a checked token. A new one gets a generated name, which stays if they decline to choose one.</summary>
    public static async Task<Player> PlayerFor(this ServerDb db, ClaimsPrincipal user)
    {
        var uid = user.FindFirstValue("sub")!;
        if (await db.Players.SingleOrDefaultAsync(p => p.FirebaseUid == uid) is { } known)
        {
            // The device never got our answer and is still this player, so deleting the other must not take this one along.
            if (known.ReplacedById is not null)
                await db.Players.Where(p => p.Id == known.Id).ExecuteUpdateAsync(set => set.SetProperty(p => p.ReplacedById, (int?)null));
            return known;
        }

        // Two first requests can arrive together: the database keeps one of them.
        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Players" ("FirebaseUid", "Name") VALUES ({uid}, {PlayerName.Generate()}) ON CONFLICT ("FirebaseUid") DO NOTHING""");
        return await db.Players.SingleAsync(p => p.FirebaseUid == uid);
    }

    /// <summary>Starts a transaction that others of this player wait for, so that nothing is added between a check and what depends on it.</summary>
    public static async Task<IDbContextTransaction> LockPlayer(this ServerDb db, int player)
    {
        var change = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Players" WHERE "Id" = {player} FOR NO KEY UPDATE""");
        return change;
    }

    /// <summary>
    /// The coins of all ranked endless runs. Without a ticket the app picks the track, and everybody can repeat a daily one, so a track with many coins could be farmed there.
    /// </summary>
    public static Task<int> BalanceOf(this ServerDb db, int player) =>
        db.Runs.Where(r => r.PlayerId == player && r.Board == Boards.Endless && r.Ranked).SumAsync(r => r.Record.Coins);

    private static async Task<PlayerView> View(this ServerDb db, Player player) => new(player.Name, player.Id, await db.BalanceOf(player.Id));
}
