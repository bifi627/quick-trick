#:project ../Game.Core/Game.Core.csproj
// Plays replays again and compares each end state with the hash its device stored in the file (docs/architecture.md, "Replays").
// dotnet run tools/check-replay.cs -- [--third <third mark of the day, for a Trick Jam: reaching it ends the run>] <file or folder>...
using System.Runtime.InteropServices;
using Game.Core;

int? third = args is ["--third", var mark, ..] ? int.Parse(mark) : null;
string[] files = args.Skip(third is null ? 0 : 2).SelectMany(a => Directory.Exists(a) ? Directory.GetFiles(a, "*.replay") : [a]).ToArray();
int same = 0;
Console.WriteLine($".NET {Environment.Version}, {RuntimeInformation.ProcessArchitecture}, rules {GameConfig.RulesVersion}");
foreach (string file in files)
{
    string result;
    try
    {
        Replay replay = Replay.Decode(File.ReadAllBytes(file));
        var (end, record) = replay.Play(third is int enough && replay.Setup.ChallengeId == DailyChallenge.TrickJam ? DailyChallenge.RulesOf(replay.Setup.ChallengeId, enough) : null);
        bool finished = replay.EndHash != 0, ok = finished && end.StateHash() == replay.EndHash;
        if (ok) same++;
        result = $"{(ok ? "SAME" : finished ? "DIFFERENT" : "UNFINISHED")} device {replay.EndHash:x16} here {end.StateHash():x16}, "
            + $"{replay.Steering.Count} steps, {record.Seconds} s, {record.Metres} m, {record.Score} points";
    }
    catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException)
    {
        result = "NOT PLAYED " + e.Message;
    }
    Console.WriteLine($"{Path.GetFileName(file)}: {result}");
}
Console.WriteLine($"{same} of {files.Length} the same");
return files.Length > 0 && same == files.Length ? 0 : 1;
