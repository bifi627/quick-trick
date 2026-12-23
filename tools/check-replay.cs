#:project ../Game.Core/Game.Core.csproj
// Plays replays again and compares each end state with the hash its device stored in the file (docs/architecture.md, "Replays").
// dotnet run tools/check-replay.cs -- <file or folder>...
using System.Runtime.InteropServices;
using Game.Core;

string[] files = args.SelectMany(a => Directory.Exists(a) ? Directory.GetFiles(a, "*.replay") : [a]).ToArray();
int same = 0;
Console.WriteLine($".NET {Environment.Version}, {RuntimeInformation.ProcessArchitecture}, rules {GameConfig.RulesVersion}");
foreach (string file in files)
{
    string result;
    try
    {
        Replay replay = Replay.Decode(File.ReadAllBytes(file));
        var (end, record) = replay.Play();
        bool ok = end.State == RiderState.Over && end.StateHash() == replay.EndHash;
        if (ok) same++;
        result = $"{(ok ? "SAME" : end.State == RiderState.Over ? "DIFFERENT" : "UNFINISHED")} device {replay.EndHash:x16} here {end.StateHash():x16}, "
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
