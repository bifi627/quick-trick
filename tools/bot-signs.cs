#:project ../Server/Server.csproj
// Lists the top runs of the board with the signs that a program played them (docs/server.md, "Looking for runs a bot has played"). Only reads; changes nothing.
// DATABASE_PUBLIC_URL=<from Railway> dotnet run tools/bot-signs.cs [-- <player's number, for all ranked runs of one player>]
using System.Globalization;
using Game.Core;
using Npgsql;
using Server;

const int Top = 50, Richest = 10;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int player = 0;
if (args.Length > 1 || args.Length == 1 && !int.TryParse(args[0], out player) || !Uri.TryCreate(Environment.GetEnvironmentVariable("DATABASE_PUBLIC_URL"), UriKind.Absolute, out var url))
{
    Console.Error.WriteLine("Usage: DATABASE_PUBLIC_URL=postgresql://... dotnet run tools/bot-signs.cs [-- <player's number>]");
    return 1;
}
string[] login = url.UserInfo.Split(':', 2);
var address = new NpgsqlConnectionStringBuilder // Npgsql does not read the format of the url
{
    Host = url.Host, Port = url.Port, Database = url.AbsolutePath.Trim('/'), Username = Uri.UnescapeDataString(login[0]), Password = Uri.UnescapeDataString(login.ElementAtOrDefault(1) ?? ""),
    Options = "-c default_transaction_read_only=on",
};
await using var db = new NpgsqlConnection(address.ConnectionString);
await db.OpenAsync();
// Each player's best run, in the order of the board, and the run with the most coins of those who have earned the most.
await using var query = new NpgsqlCommand($"""
    WITH ranked AS (SELECT * FROM "Runs" WHERE "Board" = '{Boards.Endless}' AND "Ranked"),
    best AS (SELECT DISTINCT ON ("PlayerId") "Id", "Score", "ReceivedAt" FROM ranked ORDER BY "PlayerId", "Score" DESC, "ReceivedAt", "Id"),
    top AS (SELECT "Id" FROM best ORDER BY "Score" DESC, "ReceivedAt", "Id" LIMIT {Top}),
    richest AS (SELECT "PlayerId" FROM ranked GROUP BY "PlayerId" ORDER BY sum("Coins") DESC, "PlayerId" LIMIT {Richest}),
    coins AS (SELECT DISTINCT ON ("PlayerId") "Id" FROM ranked JOIN richest USING ("PlayerId") ORDER BY "PlayerId", "Coins" DESC, "ReceivedAt", "Id")
    SELECT r."Id", r."PlayerId", r."Score", r."Metres", r."Coins", r."Version", r."Seconds", extract(epoch FROM r."ReceivedAt" - t."IssuedAt")::float8, r."Replay"
    FROM ranked r JOIN "Tickets" t ON t."Id" = r."TicketId"
    WHERE CASE WHEN $1 = 0 THEN r."Id" IN (SELECT "Id" FROM top UNION SELECT "Id" FROM coins) ELSE r."PlayerId" = $1 END
    ORDER BY r."Score" DESC, r."ReceivedAt", r."Id"
    """, db) { Parameters = { new() { Value = player } } };
await using var runs = await query.ExecuteReaderAsync();
int count = 0, flagged = 0, notPlayed = 0;
Console.WriteLine($"{"run",-36}  player    score  metres  coins   seconds  then waited  app");
while (await runs.ReadAsync())
{
    string found;
    try
    {
        var signs = BotSigns.Of(Replay.Decode(runs.GetFieldValue<byte[]>(8)));
        if (signs.Count > 0) flagged++;
        found = string.Concat(signs.Select(s => "\n    LOOK: " + s));
    }
    catch (Exception e) when (e is NotSupportedException or InvalidDataException) // old rules, or a replay that was emptied to save space
    {
        notPlayed++;
        found = "\n    NOT PLAYED: " + e.Message;
    }
    count++;
    int seconds = runs.GetInt32(6);
    Console.WriteLine($"{runs.GetGuid(0)}  #{runs.GetInt32(1),-6} {runs.GetInt32(2),7} {runs.GetInt32(3),7} {runs.GetInt32(4),6} {seconds,9} {runs.GetDouble(7) - seconds,10:0} s  {runs.GetString(5)}{found}");
}
Console.WriteLine($"{count} runs, {flagged} to look at, {notPlayed} not played");
return 0;
