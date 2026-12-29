using System;
using System.Linq;
using System.Threading.Tasks;
using Game.Core;
using UnityEngine;

/// <summary>
/// Keeps the player's quest progress on the phone, and with the server for their other devices. In PlayerPrefs like the settings: it is one
/// short text, and Android's backup takes it to a new phone, unlike the account.
/// </summary>
public static class QuestSave
{
    /// <summary>Where it is kept. Tests use another place, so they never touch the player's progress.</summary>
    public static string Key = "quests";

    private static Task syncing;
    private static string syncedWith; // the uid whose progress on the server is known to hold the text below
    private static string synced;

    /// <summary>Counts up when progress of another device came in, so that a page knows it has to show it.</summary>
    public static int Received { get; private set; }

    public static QuestProgress Load() => new(Quests.All, Text);

    private static string Text => PlayerPrefs.GetString(Key, "");

    /// <summary>Saves a challenge as done. Returns the quest it finished, or null.</summary>
    public static Quest Complete(string challengeId)
    {
        QuestProgress progress = Load();
        Quest finished = progress.Complete(challengeId);
        Save(progress);
        return finished;
    }

    /// <summary>Skips an open tutorial and saves that.</summary>
    public static void Skip(Quest quest)
    {
        QuestProgress progress = Load();
        progress.Skip(quest);
        Save(progress);
    }

    /// <summary>True on the first call on this phone, false ever after: the app starts in the tutorial only once.</summary>
    public static bool FirstStart()
    {
        if (PlayerPrefs.HasKey(Key + "-offered")) return false;
        PlayerPrefs.SetInt(Key + "-offered", 1);
        PlayerPrefs.Save();
        return true;
    }

    /// <summary>There is progress to keep.</summary>
    public static bool Any => Text != "";

    /// <summary>The server is not known to have all of the progress.</summary>
    public static bool Unsent => Account.Current.Uid == null || Account.Current.Uid != syncedWith || Text != synced;

    /// <summary>
    /// Sends the progress to the server and adds what the player's other devices have done. Nothing is ever taken away on either side. Cheap when
    /// the server has everything; what fails is left for the next call.
    /// </summary>
    public static Task Sync() => syncing is { IsCompleted: false } ? syncing : syncing = Send();

    private static async Task Send()
    {
        Account account = Account.Current;
        string sent = Text;
        if (!Unsent) return;
        var (status, body) = await account.Send("PUT", "/v1/player/quests", JsonUtility.ToJson(new Entries { quests = Split(sent) }));
        if (status != 200 || Account.Parse<Entries>(body)?.quests is not { } stored || account != Account.Current) return;

        // Compared with the progress as it is now: a challenge may have ended meanwhile. The server leaves out what it does not know, so ours stays.
        string before = Text, after = string.Join(",", Split(before).Union(stored));
        if (after != before)
        {
            Save(after);
            Received++;
        }
        if (before != sent) return; // the next call sends the rest
        syncedWith = account.Uid;
        synced = after;
    }

    /// <summary>Another player takes over this device and starts without progress. Theirs comes with the next <see cref="Sync"/>.</summary>
    public static void Forget()
    {
        syncedWith = null; // who comes back later has to ask again: another device may have added something
        syncing = null; // Account does not let the answer to an earlier player through
        PlayerPrefs.DeleteKey(Key);
        PlayerPrefs.Save();
        Received++;
    }

    private static string[] Split(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static void Save(QuestProgress progress)
    {
        Save(progress.ToString());
        _ = Sync();
        if (Account.Current.Player != null) return;
        // The first progress creates the player. Their next run may be a ranked one, and that needs a ticket before it starts.
        _ = Account.Current.Connect();
        _ = Leaderboard.Current.Sync();
    }

    private static void Save(string text)
    {
        PlayerPrefs.SetString(Key, text);
        PlayerPrefs.Save(); // at once: Android may end the app without telling it
    }

    [Serializable] private sealed class Entries { public string[] quests; } // the names are those of the JSON
}
