using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using NUnit.Framework;
using Unity.Localization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>The three languages: every text is there, reads right with its numbers, fits on the screen and changes with the switch.</summary>
public sealed class TextTests
{
    private static readonly string[] Languages = { "en", "de", "ru" };

    [Serializable] private sealed class Source { public Line[] texts; }
    [Serializable] private sealed class Line { public string key, en, de, ru; }

    private static Line[] Written => JsonUtility.FromJson<Source>(File.ReadAllText(Path.Combine(Application.dataPath, "_Game/Texts/Texts.json"))).texts;

    private RenderTexture target;

    [TearDown]
    public void TearDown()
    {
        Texts.Language = "en";
        Time.captureDeltaTime = 0f;
        if (target != null) Object.Destroy(target);
        NoNetwork.TutorialDone();
        File.Delete(Path.Combine(Application.temporaryCachePath, "no-account.json")); // it has a balance now
        Account.Current = NoNetwork.Offline();
        RunLog.FilePath = null;
    }

    [Test]
    public void Every_text_is_there_in_every_language_with_the_same_placeholders()
    {
        Line[] written = Written;
        Assert.That(written.Select(line => line.key), Is.Unique);
        Assert.That(LocalizationSettings.Instance.AvailableLocales.Select(l => l.Code), Is.EqualTo(Languages));
        foreach (string language in Languages)
        {
            ResourceTable table = LocalizationSettings.ResourceDatabase.GetTable("Texts", LocalizationSettings.Instance.GetLocale(language));
            Assert.That(table.Entries.Count, Is.EqualTo(written.Length), language);
            foreach (Line line in written)
            {
                string text = table.GetEntry<StringEntry>(line.key)?.Value;
                Assert.That(text, Is.Not.Null.And.Not.Empty, $"{language} {line.key}");
                Assert.That(text, Is.EqualTo(language == "en" ? line.en : language == "de" ? line.de : line.ru), $"{line.key}: run Tools > Import texts");
                Assert.That(Placeholders(text), Is.EqualTo(Placeholders(line.en)), $"{language} {line.key}");
                // With numbers in it: a wrong count of plural forms fails here.
                object[] numbers = Enumerable.Range(1, 17).Cast<object>().ToArray();
                Texts.Language = language;
                Assert.That(Texts.Get(line.key, numbers), Does.Not.Contain("{"), $"{language} {line.key}");
            }
        }
    }

    private static IEnumerable<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)(:0\.0+)?").Select(match => match.Value).Distinct().OrderBy(p => p);

    [Test]
    public void Everything_that_the_rules_and_the_code_can_say_has_a_text()
    {
        IEnumerable<Challenge> challenges = Quests.All.SelectMany(quest => quest.Challenges);
        string[] keys = Quests.All.Select(quest => "quest-" + quest.Id)
            .Concat(Quests.All.Where(quest => quest.Gates != null).Select(quest => "skip-" + quest.Id))
            .Concat(challenges.Select(challenge => "challenge-" + challenge.Id))
            .Concat(new[] { DailyChallenge.CoinHunt, DailyChallenge.TrickJam, DailyChallenge.OneHeart }.Select(kind => "daily-" + kind))
            .Concat(Enumerable.Range(1, 7).Select(day => "weekday-" + day))
            .Concat(challenges.SelectMany(challenge => challenge.Prompts).Select(prompt => prompt.Text))
            .Concat(challenges.SelectMany(challenge => challenge.Rules.Goals).Select(goal => goal.Sentence(1)?.Key))
            .Concat(Enum.GetNames(typeof(ObjectType)).Where(type => type != "Coin").Append("Bail").Select(end => "ended-" + end.ToLowerInvariant()))
            .Where(key => key != null).ToArray();
        Assert.That(keys.Length, Is.GreaterThan(30));
        foreach (string key in keys) Assert.That(Texts.Has(key), key);
        foreach (string file in Directory.GetFiles(Path.Combine(Application.dataPath, "_Game/Scripts"), "*.cs"))
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"(?:Say|Get|Pop|Row|Message)\(""([a-z0-9-]+[a-z0-9])"""))
                Assert.That(Texts.Has(match.Groups[1].Value), $"{Path.GetFileName(file)}: {match.Groups[1].Value}");
        foreach (Match match in Regex.Matches(File.ReadAllText(Path.Combine(Application.dataPath, "_Game/UI/Hud.uxml")), @"entry=""([^""]*)"""))
            Assert.That(Texts.Has(match.Groups[1].Value), "Hud.uxml: " + match.Groups[1].Value);
    }

    [TestCase("en", 1, "0 / 1 clean landing at x3+", "0 / 1 combo of 2+ tricks", "0 / 1 clean Grab")]
    [TestCase("en", 2, "0 / 2 clean landings at x3+", "0 / 2 combos of 2+ tricks", "0 / 2 clean Grabs")]
    [TestCase("de", 1, "0 / 1 saubere Landung ab x3", "0 / 1 Combo mit 2+ Tricks", "0 / 1 sauberer Grab")]
    [TestCase("de", 2, "0 / 2 saubere Landungen ab x3", "0 / 2 Combos mit 2+ Tricks", "0 / 2 saubere Grabs")]
    [TestCase("ru", 1, "0 / 1 чистое приземление при x3+", "0 / 1 комбо из 2+ трюков", "0 / 1 чистый Grab")]
    [TestCase("ru", 2, "0 / 2 чистых приземления при x3+", "0 / 2 комбо из 2+ трюков", "0 / 2 чистых Grab")]
    [TestCase("ru", 5, "0 / 5 чистых приземлений при x3+", "0 / 5 комбо из 2+ трюков", "0 / 5 чистых Grab")]
    [TestCase("ru", 21, "0 / 21 чистое приземление при x3+", "0 / 21 комбо из 2+ трюков", "0 / 21 чистый Grab")]
    public void The_goals_that_are_sentences_have_real_plurals(string language, int count, string multiplier, string combo, string grab)
    {
        Texts.Language = language;
        var label = new Label();
        string Said(Goal goal) { label.Say(goal.Sentence(0)); return label.text; }
        Assert.That(Said(new Goal(GoalKind.Multiplier, count, atLeast: 3)), Is.EqualTo(multiplier));
        Assert.That(Said(new Goal(GoalKind.Combo, count, atLeast: 2)), Is.EqualTo(combo));
        Assert.That(Said(new Goal(GoalKind.CleanLanding, count, Trick.Grab)), Is.EqualTo(grab));
    }

    [Test]
    public void Numbers_and_the_shared_text_follow_the_chosen_language()
    {
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "text-test-runs.jsonl");
        File.WriteAllText(RunLog.FilePath, "{\"Score\":1234,\"Seed\":7,\"EndedBy\":\"Bail\"}\n{\"Score\":5,\"EndedBy\":\"Something\"}\n");
        foreach (var (language, air, head, end) in new[]
        {
            ("en", "0.25", "Runs: 2, best: 1234", "ended by bail"), ("de", "0,25", "Fahrten: 2, Bestwert: 1234", "Ende durch Sturz"),
            ("ru", "0,25", "Заездов: 2, рекорд: 1234", "конец: падение"),
        })
        {
            Texts.Language = language;
            Assert.That(Texts.Get("bailed", 0.251), Does.Contain($" {air} "));
            Assert.That(RunLog.Summary(), Does.StartWith($"Quick Trick\n{head}\n#1: ").And.Contain(end).And.Contain("Something").And.EndWith("\n"));
        }
        File.Delete(RunLog.FilePath);
    }

    [UnityTest]
    public IEnumerator The_switch_changes_all_that_is_shown_at_once_and_is_remembered()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("settings-open");
        Assert.That(ui.Q("languages").Query<Button>().ToList().Select(b => b.text), Is.EqualTo(new[] { "English", "Deutsch", "Русский" }));
        foreach (var (language, title, quest, version) in new[]
        {
            ("ru", "НАСТРОЙКИ", "Обучение 6 / 6", "Версия "), ("de", "EINSTELLUNGEN", "Tutorial 6 / 6", "Version "), ("en", "SETTINGS", "Tutorial 6 / 6", "Version "),
        })
        {
            yield return Press("lang-" + language);
            Assert.That(ui.Q<Label>("settings-title").text, Is.EqualTo(title));
            Assert.That(ui.Q<Label>("quest-tutorial").text, Is.EqualTo(quest), "under the settings");
            Assert.That(ui.Q<Button>("version").text, Does.StartWith(version));
            Assert.That(ui.Q("languages").Query(className: "chosen").ToList().Select(b => b.name), Is.EqualTo(new[] { "lang-" + language }));
            Assert.That(PlayerPrefs.GetString("language"), Is.EqualTo(language));
            Assert.That(LocalizationSettings.Instance.EvaluateStartupLocale(_ => true).Code, Is.EqualTo(language), "what the next start of the app takes");
        }
    }

    [UnityTest]
    public IEnumerator After_a_start_of_the_app_the_settings_mark_the_remembered_language()
    {
        LocalizationSettings started = LocalizationSettings.Instance;
        LocalizationSettings.Instance = Object.Instantiate(started); // has not looked for the language yet, as after a start
        try
        {
            Assert.That(LocalizationSettings.Instance.IsInitialized, Is.False);
            PlayerPrefs.SetString("language", "de");
            yield return Load();
            Assert.That(Texts.Language, Is.EqualTo("de"));
            Assert.That(ui.Q("languages").Query(className: "chosen").ToList().Select(b => b.name), Is.EqualTo(new[] { "lang-de" }));
        }
        finally
        {
            LocalizationSettings.Instance = started;
        }
    }

    [Test]
    public void Without_a_choice_the_phone_decides_and_English_is_for_all_other_languages()
    {
        LocalizationSettings settings = LocalizationSettings.Instance;
        Assert.That(settings.StartupSelectors.Select(s => s.GetType()), Is.EqualTo(new[] { typeof(PlayerPrefLocaleSelector), typeof(SystemLocaleSelector) }));
        Assert.That(settings.ProjectLocale.Code, Is.EqualTo("en"), "what is taken when no selector finds one");
        PlayerPrefs.DeleteKey("language");
        Assert.That(settings.StartupSelectors[0].GetStartupLocale(settings), Is.Null);
        Texts.Language = Texts.Language;
        Assert.That(settings.StartupSelectors[0].GetStartupLocale(settings)?.Code, Is.EqualTo("en"), "choosing the language that is shown is a choice too");
    }

    [UnityTest]
    public IEnumerator Nothing_is_cut_off_on_any_page([ValueSource(nameof(Languages))] string language)
    {
        Texts.Language = language;
        cutOff.Clear();
        NoNetwork.NewPlayer();
        QuestSave.FirstStart();
        yield return Load();
        target = new RenderTexture(1080, 1920, 24);
        var document = Object.FindAnyObjectByType<UIDocument>();
        PanelSettings panel = Object.Instantiate(document.panelSettings);
        panel.targetTexture = target;
        document.panelSettings = panel;
        yield return null;
        ui = document.rootVisualElement;
        Account.Current.TakeBalance("{\"balance\":9999999}"); // the sign grows with the number
        yield return Fits("landing");
        yield return Press("endless");
        yield return Fits("warning");
        yield return Press("warning-skip");
        yield return Fits("warning, second tap");
        yield return Press("warning-back");
        yield return Press("quests");
        yield return Fits("quests");
        yield return Press("skip-tutorial");
        yield return Fits("quests, second tap");
        yield return Press("quests-back");
        yield return Press("settings-open");
        yield return Fits("settings");
        // With a login, and all that can stand there at once. The panel sets these every frame.
        const string address = "averyveryverylongnamewithoutanybreaks@averylonghost.example.com";
        var settings = Object.FindAnyObjectByType<SettingsPanel>();
        settings.enabled = false;
        ui.Q("settings").AddToClassList("show");
        foreach (string name in new[] { "settings-address", "settings-login", "sign-out", "delete-account", "settings-problem" }) ui.Q(name).RemoveFromClassList("hide");
        ui.Q<Label>("settings-address").text = address;
        ui.Q<Label>("settings-problem").Say("no-connection");
        foreach (string key in new[] { "sign-out", "sign-out-sure" })
        {
            ui.Q<Button>("sign-out").Say(key);
            yield return Fits(key);
        }
        settings.enabled = true;
        GoogleLogin.Ask = () => System.Threading.Tasks.Task.FromResult(""); // with the button that the editor does not have
        yield return Press("settings-login");
        GoogleLogin.Ask = null;
        yield return Fits("login");
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("login-") && key != "login-title"))
        {
            bool button = key is "login-sure" or "login-delete-sure", above = key is "login-note" or "login-linked" or "login-google-linked" or "login-welcome" or "login-delete-note" or "login-delete-again" or "login-delete-done";
            if (button) ui.Q<Button>("login-submit").Say(key);
            else ui.Q<Label>(above ? "login-note" : "login-problem").Say(key, key switch { "login-weak" => 6, "login-welcome" => "WWWWWWWWWWWWWWWW", _ => address });
            yield return Fits(key);
        }
        yield return Press("login-close");
        yield return Press("settings-close");
        ui.Q("offer").AddToClassList("show");
        yield return null; // LoginScreen writes the player each frame
        yield return Fits("offer");
        ui.Q("offer").RemoveFromClassList("show");
        yield return Press("board-open");
        yield return Fits("board");
        yield return Press("board-close");
        QuestSave.Skip(Quests.Tutorial);
        yield return Press("daily");
        Object.FindAnyObjectByType<MenuPages>().enabled = false;
        foreach (string name in new[] { "daily-name", "daily-best", "daily-notice", "daily-marks", "daily-week" }) ui.Q(name).RemoveFromClassList("hide");
        Daily Day(string kind, string marks) => DailyWeek.Parse($"{{\"day\":\"2026-01-01\",\"challengeId\":\"{kind}\",\"marks\":[{marks}]}}");
        Daily hunt = Day(DailyChallenge.CoinHunt, "1000,2000,3000"), day = Day(DailyChallenge.TrickJam, "10000,60000,100000");
        ui.Q("landing").AddToClassList("show"); // the card too: it lies behind the page
        Hud.ShowMarks(ui.Q("daily-marks"), hunt);
        yield return Fits("marks of a Coin Hunt");
        Hud.ShowMarks(ui.Q("daily-marks"), day);
        Assert.That(ui.Q("daily-marks").Query<Label>().Where(label => label.text.EndsWith("000")).ToList().Count, Is.EqualTo(3));
        ui.Q<Label>("daily-total").text = "1000";
        ui.Q<Label>("daily-streak").text = "365";
        foreach (string name in new[] { "daily-total", "daily-streak" }) ui.Q(name).parent.RemoveFromClassList("hide");
        ui.Q<Label>("daily-best").Say("daily-best", 170000);
        string[] kinds = { "daily-" + DailyChallenge.CoinHunt, "daily-" + DailyChallenge.TrickJam, "daily-" + DailyChallenge.OneHeart };
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("daily-") && key != "daily-best"))
        {
            foreach (string name in new[] { "daily-name", "daily-notice", "daily-note" }) ui.Q<Label>(name).Say(kinds.Contains(key) || name == "daily-notice" || (name == "daily-note" && key is "daily-note" or "daily-outdated") ? key : null); // the card has no other
            foreach (VisualElement medal in ui.Q("daily").Query(className: "medal").ToList()) medal.EnableInClassList("hide", !kinds.Contains(key));
            yield return Fits(key);
        }
        ui.Q("asking").AddToClassList("show");
        ui.Q("asking").AddToClassList("slow");
        yield return Fits("waiting for the ticket");
        Object.FindAnyObjectByType<MenuPages>().enabled = true;
        yield return Press("daily-back");
        yield return Press("endless");
        yield return Fits("endless");

        // The prompts, the goals and the sign beside the rider, all in one run.
        yield return Press("play");
        Label line = ui.Q<Label>("prompt-line"), word = ui.Q<Label>(className: "sign-word");
        VisualElement goals = ui.Q("goals"), combo = ui.Q("combo");
        runner.enabled = false;
        Object.FindAnyObjectByType<Hud>().enabled = false;
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("next-") || key is "now-ranked" or "practice-unranked"))
        {
            ui.Q<Label>("start-notice").Say(key);
            yield return Fits("start of a run, " + key);
        }
        combo.AddToClassList("show");
        word.style.visibility = Visibility.Visible;
        ui.Q<Label>(className: "sign-points").text = "+99999";
        ui.Q<Label>("coin-count").text = "9999";
        goals.RemoveFromClassList("hide");
        ui.Q("prompt").AddToClassList("show");
        foreach (Challenge challenge in Quests.All.SelectMany(quest => quest.Challenges))
        {
            ui.Q("goal-rows").Clear();
            foreach (Goal goal in challenge.Rules.Goals) ui.Q("goal-rows").Add(Hud.GoalRow(goal, 0));
            foreach (Prompt prompt in challenge.Prompts.DefaultIfEmpty(Prompt.Steer))
            {
                line.Say(prompt.Text);
                yield return Fits("run of " + challenge.Id);
                if (goals.worldBound.Overlaps(combo.worldBound) || goals.worldBound.Overlaps(ui.Q("numbers").worldBound)) cutOff.Add($"goals of {challenge.Id} cover something");
            }
        }
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("pop-")))
        {
            word.Say(key);
            yield return Fits(key);
        }
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("problem-") || key == "no-connection"))
        {
            ui.Q("name-prompt").AddToClassList("show");
            ui.Q<Button>("name-keep").Say("keep-name", "WWWWWWWWWWWWWWWW"); // the longest name in the widest letter
            ui.Q<Label>("name-problem").Say(key, 2, 16);
            yield return Fits(key);
        }
        ui.Q("name-prompt").RemoveFromClassList("show");
        ui.Q("pause-screen").AddToClassList("show");
        foreach (string key in new[] { "abort", "abort-sure", "abort-coins" })
        {
            ui.Q<Button>("abort").Say(key, 9999);
            yield return Fits(key);
        }
        ui.Q("pause-screen").RemoveFromClassList("show");
        // The end screen's own test has its rows. Here all that can stand under them, and a goal that was missed.
        Object.FindAnyObjectByType<EndScreen>().enabled = false; // it would hide this again at once
        ui.Q("over").AddToClassList("show");
        ui.Q("quest-done").AddToClassList("opens-endless");
        foreach (string key in Written.Select(text => text.key).Where(key => key.StartsWith("last-") || key.StartsWith("next-") || key is "bailed" or "not-saved" or "practice-unranked"))
        {
            ui.Q<Label>("rank").Say(key, 0.25);
            ui.Q<Label>("next-run").Say(key.StartsWith("last-") ? null : key, 0.25); // those are only about the run that is over
            ui.Q("why").Clear();
            var why = new Label();
            why.Say(key, 0.25);
            ui.Q("why").Add(why);
            yield return Fits(key);
        }
        // After a daily run.
        ui.Q("over").AddToClassList("daily");
        Hud.ShowMarks(ui.Q("over-marks"), hunt, 1);
        ui.Q<Label>("over-title").Say("daily-" + DailyChallenge.CoinHunt);
        yield return Fits("end of a Coin Hunt");
        ui.Q<Label>("over-title").Say("daily-" + DailyChallenge.OneHeart);
        yield return Fits("end of a One Heart");
        Hud.ShowMarks(ui.Q("over-marks"), day, 1);
        ui.Q<Label>("over-title").Say("daily-" + DailyChallenge.TrickJam);
        ui.Q<Label>("final-score").text = "100000";
        Assert.That(ui.Q("over-marks").Query<Label>().Where(label => label.text == "-9999").ToList().Count, Is.EqualTo(1));
        foreach (string key in new[] { "daily-not-finished", "daily-refused", "daily-waiting", "last-sending", "last-stored" })
        {
            ui.Q<Label>("rank").Say(key);
            yield return Fits("daily run, " + key);
            Assert.That(Hidden(ui.Q("over-marks")) || Hidden(ui.Q("rank")), Is.False);
        }
        ui.Q("over").RemoveFromClassList("daily");
        ui.Q("over").AddToClassList("challenge");
        foreach (Goal goal in Quests.All.SelectMany(quest => quest.Challenges).SelectMany(challenge => challenge.Rules.Goals))
        {
            ui.Q("missing").Clear();
            ui.Q("missing").Add(Hud.GoalRow(goal, 0));
            yield return Fits("missed " + goal.Kind);
        }
        Assert.That(cutOff.Distinct(), Is.Empty);
    }

    private readonly List<string> cutOff = new();

    /// <summary>Notes every text that shows and does not fit: it has to be on the screen and have the room it needs.</summary>
    private IEnumerator Fits(string where)
    {
        yield return null;
        yield return null;
        List<TextElement> texts = ui.Query<TextElement>().Where(text => text.text != "" && !Hidden(text)).ToList();
        Assert.That(texts, Is.Not.Empty, where);
        Rect screen = ui.worldBound;
        foreach (TextElement text in texts)
        {
            string what = $"{where}: '{text.text}' in {text.name} {text.worldBound}";
            if (text.worldBound.xMin < 0f || text.worldBound.xMax > screen.xMax + 0.5f) cutOff.Add($"not on the screen, {what}");
            // Where lines may break, the longest word has to fit; else the whole line. An address breaks anywhere, so only its height counts.
            bool wraps = text.resolvedStyle.whiteSpace == WhiteSpace.Normal;
            foreach (string part in text.text.Split(wraps ? new[] { ' ', '\n' } : new[] { '\n' }).Where(part => !wraps || !part.Contains('@')))
                if (text.MeasureTextSize(part, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x > text.contentRect.width + 1f)
                    cutOff.Add($"too wide, {what}");
            float height = text.MeasureTextSize(text.text, text.contentRect.width + 1f, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined).y;
            if (height > text.contentRect.height + 1f) cutOff.Add($"too high, {what}");
        }
    }

    private static bool Hidden(VisualElement element) => element != null && (element.resolvedStyle.display == DisplayStyle.None || Hidden(element.parent));

    private GameRunner runner;
    private VisualElement ui;

    private IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        yield return null;
        yield return null;
    }

    /// <summary>As in <see cref="TrickAndHudTests"/>: submits like a keyboard, because virtual touches fail without focus.</summary>
    private IEnumerator Press(string button)
    {
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = ui.Q(button);
            ui.Q(button).SendEvent(submit);
        }
        yield return null;
        yield return null;
    }
}
