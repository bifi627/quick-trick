using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Server;

/// <summary>One line of the board: a player's best ranked run.</summary>
public sealed record BoardRow(int Place, string Name, int Tag, int Score);

/// <summary>Where the asking player stands. The run id tells the app whether the run it just sent is the one that counts.</summary>
public sealed record BoardMe(int Place, Guid Run);

/// <summary>The top of the board and the players around the asking one, by place; there is a gap between the two when they are far apart.</summary>
/// <param name="Me">Null without a ranked run on this board.</param>
public sealed record BoardView(BoardMe? Me, IEnumerable<BoardRow> Rows);

public static class BoardEndpoints
{
    public const int Top = 50;
    public const int Around = 5; // on each side

    public static void MapBoards(this IEndpointRouteBuilder v1) =>
        v1.MapGet("/boards/{board}", async (string board, ClaimsPrincipal user, ServerDb db) =>
        {
            if (!Boards.Exists(board)) return Results.Problem("Unknown board.", statusCode: StatusCodes.Status404NotFound);
            return Results.Ok(await db.BoardFor((await db.PlayerFor(user)).Id, board));
        }).RequireRateLimiting(PerPlayer.Policy);

    // ponytail: places every player on each request, helped by the index IX_Runs_Board. Cache it for some seconds when that gets slow.
    /// <summary>Equal scores: the earlier run is ahead, so every player has a place of their own.</summary>
    public static async Task<BoardView> BoardFor(this ServerDb db, int player, string board)
    {
        var lines = await db.Database.SqlQuery<Line>($"""
            WITH best AS (
                SELECT DISTINCT ON ("PlayerId") "PlayerId", "Score", "ReceivedAt", "Id" FROM "Runs"
                WHERE "Board" = {board} AND "Ranked"
                ORDER BY "PlayerId", "Score" DESC, "ReceivedAt", "Id"),
            placed AS (SELECT *, (row_number() OVER (ORDER BY "Score" DESC, "ReceivedAt", "Id"))::int AS "Place" FROM best),
            me AS (SELECT "Place" FROM placed WHERE "PlayerId" = {player})
            SELECT "Place", "Name", "PlayerId" AS "Tag", "Score", placed."Id" AS "Run"
            FROM placed JOIN "Players" ON "Players"."Id" = "PlayerId"
            WHERE "Place" <= {Top} OR abs("Place" - (SELECT "Place" FROM me)) <= {Around}
            """).OrderBy(l => l.Place).ToListAsync();
        var me = lines.SingleOrDefault(l => l.Tag == player);
        return new BoardView(me is null ? null : new BoardMe(me.Place, me.Run), lines.Select(l => new BoardRow(l.Place, l.Name, l.Tag, l.Score)));
    }

    private sealed record Line(int Place, string Name, int Tag, int Score, Guid Run);
}
