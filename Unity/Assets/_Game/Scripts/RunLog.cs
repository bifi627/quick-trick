using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game.Core;
using UnityEngine;

/// <summary>Every finished run on this device: one JSON object per line in one file, so a broken line costs one run only.</summary>
public static class RunLog
{
    private static string path;
    private static List<RunRecord> runs;

    /// <summary>The file. Tests point it elsewhere, so they never write into the player's log.</summary>
    public static string FilePath
    {
        get => path ??= Path.Combine(Application.persistentDataPath, "runs.jsonl");
        set { path = value; runs = null; }
    }

    /// <summary>One file per saved run, named after the date and seed of its line in the log.</summary>
    public static string ReplayPath(RunRecord run) =>
        Path.Combine(Path.GetDirectoryName(FilePath), "replays", $"{run.Date.Replace(":", "")}-{run.Seed}.replay");

    /// <summary>Oldest first.</summary>
    public static IReadOnlyList<RunRecord> Runs => runs ??= Load();

    /// <summary>Highest score so far, 0 without runs.</summary>
    public static int Best
    {
        get
        {
            int best = 0;
            foreach (RunRecord run in Runs) best = Math.Max(best, run.Score);
            return best;
        }
    }

    // ponytail: replays are deleted only with the log, when the player signs out. About 3 KB per minute of play; drop old ones if that adds up; the uploads are separate files.
    public static void Add(RunRecord run, Replay replay = null)
    {
        runs ??= Load();
        runs.Add(run);
        // The line break comes first: if the last write was cut off, this run still gets a line of its own.
        try
        {
            File.AppendAllText(FilePath, "\n" + JsonUtility.ToJson(run));
            if (replay == null) return;
            string file = ReplayPath(run);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, replay.Encode());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Run or its replay not saved: " + e.Message); // a full disk must not stop the game
        }
    }

    /// <summary>Deletes the log and the replays.</summary>
    public static void Clear()
    {
        runs = null;
        try
        {
            File.Delete(FilePath);
            string replays = Path.Combine(Path.GetDirectoryName(FilePath), "replays");
            if (Directory.Exists(replays)) Directory.Delete(replays, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Run log not deleted: " + e.Message);
        }
    }

    /// <summary>The latest runs as text in the chosen language, for a playtester to send back.</summary>
    public static string Summary(int count = 10)
    {
        var text = new StringBuilder(Texts.Get("share-head", Runs.Count, Best)).Append('\n');
        for (int i = Math.Max(0, Runs.Count - count); i < Runs.Count; i++)
        {
            RunRecord r = Runs[i];
            string end = "ended-" + r.EndedBy.ToLowerInvariant(); // the log keeps the English word
            text.Append(Texts.Get("share-run", i + 1, r.Score, r.Seconds, r.Metres, r.TricksLanded, r.LongestCombo, r.Clean, r.Sloppy, r.Bails, r.Crashes,
                r.Rails, r.Coins, Texts.Has(end) ? Texts.Get(end) : r.EndedBy, r.Controls, r.Tricks, r.Version, r.Seed)).Append('\n');
        }
        return text.ToString();
    }

    private static List<RunRecord> Load()
    {
        var loaded = new List<RunRecord>();
        if (!File.Exists(FilePath)) return loaded;
        try
        {
            foreach (string line in File.ReadLines(FilePath))
            {
                try { if (JsonUtility.FromJson<RunRecord>(line) is RunRecord run) loaded.Add(run); }
                catch (ArgumentException) { } // a line cut off by a crash or a full disk
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Run log not readable: " + e.Message);
        }
        return loaded;
    }
}
