#if QT_TEST // a scripting define of the build profile "Android Test" only, so the release build does not contain this
using System;
using System.IO;
using Game.Core;
using UnityEngine;

/// <summary>
/// Plays the replays in the folder "selfcheck" of the app's data and compares each end hash with the one in the file, to show that
/// this device calculates like .NET on x64. Runs when the app is started with -selfcheck; the commands are in docs/architecture.md, "Replays".
/// </summary>
public static class SelfCheck
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Run()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-selfcheck") < 0) return;
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); // one line per message in logcat
        Debug.Log($"SELFCHECK {SystemInfo.processorType}, {IntPtr.Size * 8} bit, {SystemInfo.deviceModel}, rules {GameConfig.RulesVersion}");
        int same = 0, all = 0;
        try
        {
            string[] files = Directory.GetFiles(Path.Combine(Application.persistentDataPath, "selfcheck"), "*.replay");
            all = files.Length;
            foreach (string file in files)
            {
                try
                {
                    Replay replay = Replay.Decode(File.ReadAllBytes(file));
                    ulong hash = replay.Play().End.StateHash();
                    if (hash == replay.EndHash) same++;
                    Debug.Log($"SELFCHECK {Path.GetFileName(file)}: {(hash == replay.EndHash ? "SAME" : "DIFFERENT")} file {replay.EndHash:x16} here {hash:x16}, {replay.Steering.Count} steps");
                }
                catch (Exception e) { Debug.Log($"SELFCHECK {Path.GetFileName(file)}: NOT PLAYED {e.Message}"); }
            }
        }
        catch (Exception e) { Debug.Log("SELFCHECK no replays: " + e.Message); }
        Debug.Log($"SELFCHECK {(all > 0 && same == all ? "PASSED" : "FAILED")}, {same} of {all} the same");
    }
}
#endif
