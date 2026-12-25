using System;
using System.Linq;
using Unity.Localization;
using Unity.Localization.Editor;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Brings Texts.json into Unity's string tables whenever the file changes. The file is where texts are edited: one line per text, with its
/// languages side by side. The tables beside it are what the game ships; Unity writes every Cyrillic letter in them as a code.
/// </summary>
public sealed class TextsImporter : AssetPostprocessor
{
    private const string Source = "Assets/_Game/Texts/Texts.json", Table = "Texts";

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Contains(Source)) Import();
    }

    [MenuItem("Tools/Import texts")]
    public static void Import()
    {
        Text[] texts = JsonUtility.FromJson<File>(System.IO.File.ReadAllText(Source)).texts;
        ResourceTableCollection collection = LocalizationEditorSettings.GetCollection(Table);
        if (collection == null)
        {
            Debug.LogError($"The string tables of {Source} are missing. Restore them from git and run Tools > Import texts.");
            return;
        }
        SharedTableData keys = collection.SharedData;
        foreach (string gone in keys.Entries.Select(e => e.Key).Except(texts.Select(t => t.key)).ToList())
        {
            long id = keys.GetId(gone);
            foreach (ResourceTable table in collection.Tables) table.RemoveEntry(id);
            keys.RemoveKey(gone);
        }
        foreach (Locale locale in LocalizationSettings.Instance.AvailableLocales)
        {
            ResourceTable table = collection.GetTable(locale.Identifier) ?? LocalizationEditorSettings.AddTable(collection, locale);
            foreach (Text text in texts) table.AddStringEntry(text.key, text.In(locale.Code), text.en.Contains('{')); // with a placeholder it is a Smart String
            EditorUtility.SetDirty(table);
        }
        keys.SetKeyOrder(texts.Select(t => keys.GetId(t.key)).ToList());
        EditorUtility.SetDirty(keys);
        AssetDatabase.SaveAssets();
        Debug.Log($"{texts.Length} texts imported");
    }

    // The field names are those of the JSON.
    [Serializable] private sealed class File { public Text[] texts; }

    [Serializable]
    private sealed class Text
    {
        public string key, en, de, ru;

        public string In(string code) => code switch { "en" => en, "de" => de, "ru" => ru, _ => throw new ArgumentException($"Texts.json has no language '{code}'.") };
    }
}
