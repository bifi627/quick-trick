using Game.Core;
using UnityEngine;

/// <summary>
/// Keeps the player's quest progress on the phone. In PlayerPrefs like the settings: it is one short text, and Android's backup takes it
/// to a new phone, unlike the account.
/// </summary>
public static class QuestSave
{
    /// <summary>Where it is kept. Tests use another place, so they never touch the player's progress.</summary>
    public static string Key = "quests";

    public static QuestProgress Load() => new(Quests.All, PlayerPrefs.GetString(Key, ""));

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

    private static void Save(QuestProgress progress)
    {
        PlayerPrefs.SetString(Key, progress.ToString());
        PlayerPrefs.Save(); // at once: Android may end the app without telling it
    }
}
