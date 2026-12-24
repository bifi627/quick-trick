using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>The menu pages, the settings and the way back, against a stand-in for our server.</summary>
public sealed class MenuTests
{
    private bool online;
    private int tickets;
    private string uploaded; // the body of the last upload
    private int soundBefore, vibrationBefore;
    private Keyboard keyboard;
    private InputSettings savedSettings;
    private RenderTexture target;
    private GameRunner runner;
    private VisualElement ui;

    private static string AccountFile => Path.Combine(Application.temporaryCachePath, "menu-test-account.json");
    private static string LogFile => Path.Combine(Application.temporaryCachePath, "menu-test-runs.jsonl");

    [SetUp]
    public void SetUp()
    {
        online = true;
        tickets = 0;
        uploaded = null;
        soundBefore = PlayerPrefs.GetInt("sound", 1);
        vibrationBefore = PlayerPrefs.GetInt("vibration", 1);
        File.Delete(LogFile);
        File.Delete(AccountFile);
        RunLog.FilePath = LogFile;
        Leaderboard.Current = NoNetwork.Runs();
        Account.Current = new Account(AccountFile, Answer);
        Account.Current.SetNameAsked();
        LogAssert.ignoreFailingMessages = true;
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        RunLog.FilePath = null;
        File.Delete(LogFile);
        File.Delete(AccountFile);
        Account.Current = NoNetwork.Offline();
        Leaderboard.Current = NoNetwork.Runs();
        PlayerPrefs.SetInt("sound", soundBefore);
        PlayerPrefs.SetInt("vibration", vibrationBefore);
        Vibration.On = vibrationBefore == 1;
        if (target != null) Object.Destroy(target);
        if (keyboard != null) InputSystem.RemoveDevice(keyboard);
        keyboard = null;
        if (savedSettings == null) return;
        InputSettings copy = InputSystem.settings;
        InputSystem.settings = savedSettings;
        savedSettings = null;
        Object.Destroy(copy);
    }

    private Task<(long, string)> Answer(string method, string url, string contentType, string body, string token)
    {
        if (!online) return Task.FromResult((0L, (string)null));
        string answer = "{\"name\":\"Rider-4821\",\"tag\":1000}";
        if (url.Contains("googleapis.com")) answer = "{\"idToken\":\"id\",\"refreshToken\":\"refresh\",\"expiresIn\":\"36000000\"}";
        else if (url.EndsWith("/v1/tickets"))
            answer = $"{{\"ticketId\":\"t{++tickets}\",\"board\":\"test\",\"mode\":\"endless\",\"seed\":7,\"rulesVersion\":{GameConfig.RulesVersion}}}";
        else if (url.Contains("/v1/runs/"))
        {
            uploaded = body;
            answer = "{\"score\":1,\"ranked\":false}";
        }
        else if (url.Contains("/v1/boards/"))
            answer = "{\"me\":{\"place\":2,\"run\":\"x\"},\"rows\":[{\"place\":1,\"name\":\"A\",\"tag\":1001,\"score\":900},{\"place\":2,\"name\":\"B\",\"tag\":1002,\"score\":800}]}";
        return Task.FromResult((200L, answer));
    }

    [UnityTest]
    public IEnumerator The_pages_lead_into_a_run_and_home_and_the_back_gesture_lead_back()
    {
        yield return Load();
        Assert.That(Shown("landing") && !Shown("mode"));
        Assert.That((Displayed("settings-open"), Displayed("board-open"), Displayed("hud")), Is.EqualTo((true, false, false)));

        yield return Press("endless");
        Assert.That(!Shown("landing") && Shown("mode"));
        Assert.That(Displayed("board-open"));
        yield return Back();
        Assert.That(Shown("landing") && !Shown("mode"), "back from the mode page");

        yield return Press("endless");
        yield return Press("settings-open");
        yield return Press("change-name");
        Assert.That(Shown("name-prompt") && Shown("settings"));
        yield return Back();
        Assert.That(!Shown("name-prompt") && Shown("settings"), "back from the name");
        yield return Back();
        Assert.That(!Shown("settings") && Shown("mode"), "back from the settings");
        yield return Press("board-open");
        Assert.That(Shown("board"));
        yield return Back();
        Assert.That(!Shown("board") && Shown("mode"), "back from the list");

        yield return Press("play");
        Assert.That(!Shown("mode") && Displayed("hud") && !Displayed("corner"));
        Simulation run = runner.Sim;
        yield return Back();
        Assert.That((runner.Sim, runner.Waiting), Is.EqualTo((run, false)), "a run goes on");
        while (runner.Sim.State != RiderState.Over) yield return null;
        yield return null;
        yield return Press("settings-open");
        yield return Back();
        Assert.That(Shown("over") && !Shown("settings"), "a late tap right after the crash does nothing");

        while (!runner.CanRestart) yield return null;
        yield return null;
        yield return Press("home");
        Assert.That(Shown("mode") && !Shown("over") && runner.Waiting);
        float still = (float)runner.Sim.Distance;
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That((float)runner.Sim.Distance, Is.EqualTo(still), "the scene stands still again");

        yield return Press("play");
        while (!runner.CanRestart) yield return null;
        yield return Back();
        Assert.That(Shown("mode"), "back from the end screen");
    }

    [UnityTest]
    public IEnumerator Home_shows_the_rider_in_the_middle_again()
    {
        yield return Load();
        yield return Press("play");
        for (int i = 0; i < 100; i++) runner.Sim.Step(0.02); // to the edge of the slope
        for (int i = 0; i < 20; i++) yield return null;
        float x = Camera.main.transform.position.x;
        Assert.That(x, Is.GreaterThan(1f), "the camera followed");
        Object.FindAnyObjectByType<MenuPages>().Home();
        yield return null;
        yield return null;
        Assert.That(Camera.main.transform.position.x, Is.EqualTo(0f).Within(0.01f));
    }

    [UnityTest]
    public IEnumerator A_practice_run_takes_no_ticket_and_retry_stays_practice()
    {
        yield return Load();
        yield return Press("endless");
        Assert.That(Chosen, Is.EqualTo("ranked"));
        yield return Press("practice");
        Assert.That(Chosen, Is.EqualTo("practice"));
        yield return Press("play");
        for (int run = 0; run < 2; run++)
        {
            uploaded = null;
            while (!runner.CanRestart) yield return null;
            yield return null;
            Assert.That(uploaded, Is.Not.Null, "the server gets it");
            string replay = Regex.Match(uploaded, "\"replay\":\"(.*?)\"").Groups[1].Value;
            Assert.That(Replay.Decode(System.Convert.FromBase64String(replay)).Setup.TicketId, Is.Empty);
            Assert.That(ui.Q<Label>("rank").text, Does.StartWith("Practice: not ranked\n#2 on the leaderboard"));
            Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Next run - Practice: not ranked"));
            if (run == 0) yield return Press("retry");
        }
        Assert.That((tickets, Leaderboard.Current.HasTicket), Is.EqualTo((1, true)), "the ticket is still there for a ranked run");
        yield return Press("home");
        Assert.That(Chosen, Is.EqualTo("practice"));
        yield return Press("ranked");
        yield return Press("play");
        Assert.That(runner.Record.Seed, Is.EqualTo(7), "the ticket's track");
    }

    [UnityTest]
    public IEnumerator Without_a_connection_the_toggle_is_locked_on_practice_and_unlocks_by_itself()
    {
        online = false;
        yield return Load();
        yield return Press("endless");
        yield return null;
        Assert.That((Chosen, ui.Q("ranked").enabledInHierarchy), Is.EqualTo(("practice", false)));
        Assert.That(ui.Q<Label>("kind-note").text, Is.EqualTo("Offline: not ranked"));
        yield return Press("practice"); // it is chosen already

        online = true;
        yield return Leaderboard.Current.Sync(); // as every 30 seconds
        yield return null;
        yield return null;
        Assert.That(ui.Q("ranked").enabledInHierarchy);
        Assert.That(ui.Q<Label>("kind-note").text, Is.Empty);
        Assert.That(Chosen, Is.EqualTo("ranked"), "it unlocks to what the player had chosen before");
    }

    [UnityTest]
    public IEnumerator Sound_and_vibration_are_remembered()
    {
        PlayerPrefs.SetInt("sound", 1);
        PlayerPrefs.SetInt("vibration", 1);
        yield return Load();
        Assert.That((AudioListener.volume, Vibration.On), Is.EqualTo((1f, true)));
        yield return Press("settings-open");
        yield return Press("sound");
        yield return Press("vibration");
        Assert.That((AudioListener.volume, Vibration.On), Is.EqualTo((0f, false)));

        AudioListener.volume = 1f; // as in a fresh start of the app
        Vibration.On = true;
        yield return Load();
        Assert.That((AudioListener.volume, Vibration.On), Is.EqualTo((0f, false)));
        Assert.That((ui.Q<Button>("sound").text, ui.Q<Button>("vibration").text), Is.EqualTo(("SOUND OFF", "VIBRATION OFF")));
    }

    [UnityTest]
    public IEnumerator On_a_short_screen_nothing_of_the_end_screen_is_cut_off([Values(true, false)] bool practice)
    {
        yield return Load();
        target = new RenderTexture(1080, 1920, 24);
        var document = Object.FindAnyObjectByType<UIDocument>();
        PanelSettings settings = Object.Instantiate(document.panelSettings);
        settings.targetTexture = target;
        document.panelSettings = settings;
        yield return null;
        ui = document.rootVisualElement;
        runner.Practice = practice; // the text about the place with the most lines, or without a connection the one with the longest line
        runner.StartRun();
        online = practice;
        while (!runner.CanRestart) yield return null;
        yield return null;
        yield return null;

        Assert.That(ui.Q<Label>("rank").text, practice ? Has.Exactly(2).EqualTo('\n') : Does.StartWith("Not sent yet"));
        Rect screen = ui.worldBound, icons = ui.Q("corner").worldBound, stats = ui.Q("stats").worldBound;
        Assert.That((screen.width, screen.height), Is.EqualTo((1080f, 1920f)));
        foreach (VisualElement part in ui.Q("over").Children().Append(ui.Q("corner")).Append(ui.Q("home")).Append(ui.Q("share")))
        {
            Rect r = part.worldBound;
            Assert.That(r.yMin >= 0f && r.yMax <= screen.yMax && r.xMin >= 0f && r.xMax <= screen.xMax, $"{part.name} {r}");
        }
        // A text on one line can be wider than its label.
        foreach (TextElement text in ui.Q("over").Query<TextElement>().Where(t => t.resolvedStyle.whiteSpace == WhiteSpace.NoWrap).ToList())
        {
            float width = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
            Assert.That(width, Is.LessThanOrEqualTo(text.contentRect.width + 1f), text.text);
        }
        Assert.That(ui.Q("stats").Children().Last().worldBound.yMax, Is.LessThanOrEqualTo(stats.yMax + 0.5f), "all rows of numbers");
        Assert.That(ui.Q("over-title").worldBound.Overlaps(icons), Is.False, "the title is clear of the icons");
        Assert.That(ui.Q("final-score").worldBound.Overlaps(icons), Is.False, "the score too");
    }

    private string Chosen => string.Join(",", ui.Q("kind").Query(className: "chosen").ToList().Select(b => b.name));

    private bool Shown(string name) => ui.Q(name).ClassListContains("show");

    private bool Displayed(string name) => ui.Q(name).resolvedStyle.display == DisplayStyle.Flex;

    private IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        yield return null;
        yield return null;
    }

    /// <summary>The Escape key, which is how Android's back gesture arrives. The settings are swapped as in <see cref="TrickAndHudTests"/>.</summary>
    private IEnumerator Back()
    {
        if (keyboard == null)
        {
            savedSettings = InputSystem.settings;
            InputSettings settings = Object.Instantiate(savedSettings);
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings = settings;
            keyboard = InputSystem.AddDevice<Keyboard>();
        }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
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
