using System.Linq;
using Game.Core;
using Unity.Localization;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The texts of the game in the chosen language, by key. They are written in Texts.json; docs/architecture.md, "Texts", says how.
/// A text that never changes is bound to its key in Hud.uxml instead.
/// </summary>
public static class Texts
{
    private const string Table = "Texts";

    /// <summary>What an element was told to say, so that it can say it again in another language.</summary>
    private sealed class Said
    {
        public string Key, Text;
        public object[] Values;
    }

    /// <summary>The code of the chosen language, such as "de". Unity remembers it: the key "language" in PlayerPrefs, set in Localization.asset.</summary>
    public static string Language
    {
        get
        {
            // Unity looks for the language when it needs the first text. Before that it would answer "en" here, whatever was chosen.
            LocalizationSettings.ResourceDatabase.GetTable(Table);
            return LocalizationSettings.SelectedLocale.Code;
        }
        set
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.Instance.GetLocale(value);
            PlayerPrefs.SetString("language", value); // Unity does not, if it is the language that is already shown
            PlayerPrefs.Save(); // at once: Android may end the app without telling it
        }
    }

    /// <param name="values">For the placeholders {0}, {1} and so on.</param>
    public static string Get(string key, params object[] values)
    {
        string text = LocalizationSettings.ResourceDatabase.GetLocalizedString(Table, key, args: values);
        if (text != null) return text;
        Debug.LogError($"No text for '{key}'");
        return key;
    }

    public static bool Has(string key) => LocalizationSettings.ResourceDatabase.GetTable(Table)?.SharedData.GetEntry(key) != null;

    /// <summary>Shows a text, or nothing for null. Cheap when it is the same as before, so it can be called every frame.</summary>
    public static void Say(this TextElement element, string key, params object[] values)
    {
        if (key == null)
        {
            element.userData = null;
            element.text = "";
            return;
        }
        if (element.userData is Said said && said.Key == key && said.Text == element.text && said.Values.SequenceEqual(values)) return;
        element.text = Get(key, values);
        element.userData = new Said { Key = key, Values = values, Text = element.text };
    }

    public static void Say(this TextElement element, Message message) => element.Say(message?.Key, Values(message));

    /// <summary>Says everything under this element again, after the language has changed. The bound texts follow by themselves.</summary>
    public static void SayAgain(VisualElement root) => root.Query<TextElement>().ForEach(element =>
    {
        if (element.userData is not Said said) return;
        element.userData = null;
        element.Say(said.Key, said.Values);
    });

    private static object[] Values(Message message) => message?.Numbers.Cast<object>().ToArray();
}
