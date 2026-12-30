#:project ../Server/Server.csproj
// Makes a daily challenge and prints the SQL that puts it on a day (docs/server.md, "Replacing a daily challenge").
// dotnet run tools/daily.cs -- <date, such as 2027-01-06> <coin-hunt, trick-jam or one-heart> <seed>
using Game.Core;
using Server;

Func<uint, DailyChallenge?>? make = args.ElementAtOrDefault(1) switch { DailyChallenge.CoinHunt => CoinHunt.Make, DailyChallenge.TrickJam => TrickJam.Make, DailyChallenge.OneHeart => OneHeart.Make, _ => null };
if (args.Length != 3 || make is null || !DateOnly.TryParseExact(args[0], "yyyy-MM-dd", out var date) || !uint.TryParse(args[2], out uint seed))
{
    Console.Error.WriteLine("Usage: dotnet run tools/daily.cs -- <yyyy-MM-dd> <coin-hunt|trick-jam|one-heart> <seed>");
    return 1;
}
if (date <= DateOnly.FromDateTime(DateTime.UtcNow))
{
    Console.Error.WriteLine($"{args[0]} has begun or is over. Only a later day can be replaced.");
    return 1;
}
if (make(seed) is not { } made)
{
    Console.Error.WriteLine($"Seed {seed} makes no good {args[1]}. Try another one.");
    return 1;
}
Console.WriteLine($$"""
    INSERT INTO "Days" ("Date", "ChallengeId", "Seed", "Marks") VALUES ('{{date:yyyy-MM-dd}}', '{{made.Id}}', {{made.Seed}}, '{{{string.Join(",", made.Marks)}}}')
    ON CONFLICT ("Date") DO UPDATE SET "ChallengeId" = excluded."ChallengeId", "Seed" = excluded."Seed", "Marks" = excluded."Marks" WHERE "Days"."Date" > (now() AT TIME ZONE 'UTC')::date;
    """);
return 0;
