#:project ../Server/Server.csproj
// Makes a Coin Hunt and prints the SQL that puts it on a day (docs/server.md, "Replacing a daily challenge").
// dotnet run tools/coin-hunt.cs -- <date, such as 2027-01-06> <seed>
using Server;

if (args.Length != 2 || !DateOnly.TryParseExact(args[0], "yyyy-MM-dd", out var date) || !uint.TryParse(args[1], out uint seed))
{
    Console.Error.WriteLine("Usage: dotnet run tools/coin-hunt.cs -- <yyyy-MM-dd> <seed>");
    return 1;
}
if (date <= DateOnly.FromDateTime(DateTime.UtcNow))
{
    Console.Error.WriteLine($"{args[0]} has begun or is over. Only a later day can be replaced.");
    return 1;
}
if (CoinHunt.Make(seed) is not { } hunt)
{
    Console.Error.WriteLine($"Seed {seed} makes no good Coin Hunt. Try another one.");
    return 1;
}
Console.WriteLine($$"""
    INSERT INTO "Days" ("Date", "ChallengeId", "Seed", "Marks") VALUES ('{{date:yyyy-MM-dd}}', '{{hunt.Id}}', {{hunt.Seed}}, '{{{string.Join(",", hunt.Marks)}}}')
    ON CONFLICT ("Date") DO UPDATE SET "ChallengeId" = excluded."ChallengeId", "Seed" = excluded."Seed", "Marks" = excluded."Marks" WHERE "Days"."Date" > (now() AT TIME ZONE 'UTC')::date;
    """);
return 0;
