using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>
/// No test in this assembly may reach Firebase or our server: the scene signs in when it loads. Nor may one touch the player's quest
/// progress; the one they get has the tutorial done and is not on its first start, so that the scene starts on the landing page.
/// The editor is silent meanwhile.
/// </summary>
[SetUpFixture]
public sealed class NoNetwork
{
    private string language; // the player's own choice
#if UNITY_EDITOR
    private bool muted;
#endif

    public static Account Offline() =>
        new(Path.Combine(Application.temporaryCachePath, "no-account.json"), (_, _, _, _, _) => Task.FromResult((0L, (string)null)));

    [OneTimeSetUp]
    public void Off()
    {
        Account.Current = Offline();
        Leaderboard.Current = Runs();
        QuestSave.Key = "test-quests";
        language = PlayerPrefs.GetString("language", null);
        Texts.Language = "en"; // the tests read the texts
        TutorialDone();
#if UNITY_EDITOR
        muted = UnityEditor.EditorUtility.audioMasterMute;
        UnityEditor.EditorUtility.audioMasterMute = true;
#endif
    }

    public static void TutorialDone()
    {
        QuestSave.FirstStart();
        PlayerPrefs.SetString(QuestSave.Key, string.Join(",", Quests.Tutorial.Challenges.Select(c => c.Id)));
    }

    /// <summary>As after the app was installed.</summary>
    public static void NewPlayer()
    {
        PlayerPrefs.DeleteKey(QuestSave.Key);
        PlayerPrefs.DeleteKey(QuestSave.Key + "-offered");
    }

    [OneTimeTearDown]
    public void On()
    {
        Account.Current = null;
        Leaderboard.Current = null;
        NewPlayer();
        QuestSave.Key = "quests";
        if (string.IsNullOrEmpty(language)) PlayerPrefs.DeleteKey("language");
        else PlayerPrefs.SetString("language", language);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.audioMasterMute = muted;
#endif
    }

    /// <summary>An empty queue in a folder of its own, so that no run of a test is ever uploaded.</summary>
    public static Leaderboard Runs(string board = "test", Func<DateTime> now = null)
    {
        if (Directory.Exists(RunsFolder)) Directory.Delete(RunsFolder, true);
        Directory.CreateDirectory(RunsFolder);
        return new Leaderboard(RunsFolder, board, now);
    }

    public static string RunsFolder => Path.Combine(Application.temporaryCachePath, "test-leaderboard");
}

/// <summary>Sign-in, a new token after the old one expired, and the name prompt, against a stand-in for Firebase and our server.</summary>
public sealed class AccountTests
{
    private string file;
    private DateTime now;
    private List<string> calls;    // what was asked for, in order
    private int accounts, tokens;  // made by the stand-in
    private bool online;
    private string refusedName;    // what our server answers to the name "x"
    private string refusal;        // Firebase's error to a refresh token, if any
    private string revoked;        // a token our server refuses
    private Task wait;             // holds sign-up answers back

    [SetUp]
    public void SetUp()
    {
        file = Path.Combine(Application.temporaryCachePath, "test-account.json");
        File.Delete(file);
        now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        calls = new List<string>();
        accounts = tokens = 0;
        online = true;
        refusal = revoked = null;
        refusedName = "{\"code\":\"name-length\",\"numbers\":[2,16]}";
        wait = Task.CompletedTask;
    }

    [TearDown]
    public void TearDown()
    {
        File.Delete(file);
        Time.captureDeltaTime = 0f;
        Account.Current = NoNetwork.Offline();
        Leaderboard.Current = NoNetwork.Runs();
        RunLog.FilePath = null;
    }

    /// <summary>The app as it is after a start: only the file is left of the last session.</summary>
    private Account Start() => new(file, Answer, () => now);

    /// <summary>Players are "refresh-1", "refresh-2" and so on; their tag is 1000 and that number.</summary>
    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token)
    {
        if (!online) { calls.Add("offline"); return (0, null); }
        if (url.StartsWith("https://identitytoolkit.googleapis.com/v1/accounts:signUp?key="))
        {
            calls.Add("sign up");
            await wait;
            accounts++;
            return (200, $"{{\"idToken\":\"id-{accounts}-{++tokens}\",\"refreshToken\":\"refresh-{accounts}\",\"expiresIn\":\"3600\",\"localId\":\"x\"}}");
        }
        if (url.StartsWith("https://securetoken.googleapis.com/v1/token?key="))
        {
            calls.Add("refresh");
            if (refusal != null) return (400, $"{{\"error\":{{\"code\":400,\"message\":\"{refusal}\"}}}}");
            Assert.That(contentType, Is.EqualTo("application/x-www-form-urlencoded"));
            string number = Regex.Match(body, "^grant_type=refresh_token&refresh_token=refresh-(\\d+)$").Groups[1].Value;
            return (200, $"{{\"id_token\":\"id-{number}-{++tokens}\",\"refresh_token\":\"refresh-{number}\",\"expires_in\":\"3600\"}}");
        }
        calls.Add(url.Substring(url.IndexOf("/v1", StringComparison.Ordinal)));
        if (url.EndsWith("/v1/tickets")) return (200, $"{{\"ticketId\":\"t\",\"board\":\"test\",\"mode\":\"endless\",\"seed\":1,\"rulesVersion\":{GameConfig.RulesVersion}}}");
        if (token == revoked) return (401, "");
        if (body != null && body.Contains("\"x\"")) return (400, refusedName);
        string name = body == null ? "Rider-4821" : Regex.Match(body, "\"name\":\"(.*)\"").Groups[1].Value;
        return (200, $"{{\"name\":\"{name}\",\"tag\":{1000 + int.Parse(token.Split('-')[1])}}}");
    }

    [Test]
    public async Task A_first_start_makes_an_account_and_the_next_start_is_the_same_player()
    {
        Account first = Start();
        Assert.That(await first.Connect());
        Assert.That(first.Player.ToString(), Is.EqualTo("Rider-4821 #1001"));

        Account second = Start();
        Assert.That(await second.Connect());
        Assert.That(second.Player.tag, Is.EqualTo(1001));
        Assert.That(calls, Is.EqualTo(new[] { "sign up", "/v1/player", "refresh", "/v1/player" }));
    }

    [Test]
    public async Task After_the_token_expired_a_new_one_is_fetched_for_the_same_player()
    {
        Account account = Start();
        await account.Connect();
        now += TimeSpan.FromMinutes(50);
        await account.Connect();
        Assert.That(calls, Has.No.Member("refresh"), "the token is still good");

        now += TimeSpan.FromMinutes(15);
        Assert.That(await account.Connect());
        Assert.That(account.Player.tag, Is.EqualTo(1001));
        Assert.That(calls, Is.EqualTo(new[] { "sign up", "/v1/player", "/v1/player", "refresh", "/v1/player" }));
    }

    [Test]
    public async Task A_token_the_server_refuses_is_replaced_once()
    {
        Account account = Start();
        revoked = "id-1-1";
        Assert.That(await account.Connect());
        Assert.That(calls, Is.EqualTo(new[] { "sign up", "/v1/player", "refresh", "/v1/player" }));
    }

    [Test]
    public async Task Calls_at_the_same_time_share_one_sign_up()
    {
        var gate = new TaskCompletionSource<bool>();
        wait = gate.Task;
        Account account = Start();
        Task<bool> one = account.Connect(), two = account.Connect();
        gate.SetResult(true);
        Assert.That(await one && await two);
        Assert.That(accounts, Is.EqualTo(1));
    }

    [Test]
    public async Task Without_a_connection_nothing_is_lost()
    {
        await Start().Connect();
        online = false;
        LogAssert.Expect(LogType.Warning, new Regex("Sign-in failed: 0"));
        Account account = Start();
        Assert.That(await account.Connect(), Is.False);
        online = true;
        Assert.That(await account.Connect());
        Assert.That(account.Player.tag, Is.EqualTo(1001));
    }

    [Test]
    public async Task Only_a_deleted_account_starts_over()
    {
        Account account = Start();
        await account.Connect();
        account.SetNameAsked();

        refusal = "USER_DISABLED";
        LogAssert.Expect(LogType.Warning, new Regex("USER_DISABLED"));
        Assert.That(await Start().Connect(), Is.False);
        Assert.That(accounts, Is.EqualTo(1));

        refusal = "USER_NOT_FOUND";
        account = Start();
        Assert.That(await account.Connect());
        Assert.That(account.Player.tag, Is.EqualTo(1002));
        Assert.That(account.NameAsked, Is.False);
    }

    [TestCase("{\"code\":\"name-length\",\"numbers\":[2,16]}", "Nimm 2 bis 16 Zeichen.")]
    [TestCase("{\"code\":\"name-no-letter\",\"numbers\":[]}", "Mindestens ein Buchstabe oder eine Ziffer.")]
    [TestCase("{\"code\":\"name-from-the-future\",\"numbers\":[7]}", "Dieser Name geht nicht. Probier einen anderen.")]
    [TestCase("{\"title\":\"Bad Request\"}", "Dieser Name geht nicht. Probier einen anderen.")]
    [TestCase("not JSON", "Dieser Name geht nicht. Probier einen anderen.")]
    public async Task A_refused_name_is_explained_in_the_chosen_language(string answer, string expected)
    {
        refusedName = answer;
        var label = new Label();
        Texts.Language = "de";
        try { label.Say(await Start().Rename("x")); }
        finally { Texts.Language = "en"; }
        Assert.That(label.text, Is.EqualTo(expected));
    }

    [UnityTest]
    public IEnumerator The_name_is_asked_once_before_the_first_ranked_run([Values(true, false)] bool accept)
    {
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "account-test-runs.jsonl");
        Account.Current = Start();
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        VisualElement prompt = ui.Q("name-prompt");
        yield return null;
        Assert.That(prompt.ClassListContains("show"), Is.False, "the menu pages come first");
        yield return Press(ui.Q("endless"));

        // A practice run does not need it.
        Simulation waiting = runner.Sim;
        yield return Press(ui.Q("practice"));
        yield return Press(ui.Q("play"));
        Assert.That(prompt.ClassListContains("show"), Is.False);
        Assert.That(runner.Sim, Is.Not.SameAs(waiting), "the practice run started");
        yield return EndRun(runner);
        yield return Press(ui.Q("home"));
        yield return Press(ui.Q("ranked"));

        Simulation first = runner.Sim;
        yield return Press(ui.Q("play"));
        Assert.That(prompt.ClassListContains("show"));
        Assert.That(runner.Sim, Is.SameAs(first), "the run waits for the answer");
        Assert.That(ui.Q<Button>("name-keep").text, Is.EqualTo("STAY RIDER-4821"));

        if (accept)
        {
            ui.Q<TextField>("name-field").value = "x";
            yield return Press(ui.Q("name-save"));
            Assert.That(ui.Q<Label>("name-problem").text, Is.EqualTo("Use 2 to 16 characters."));
            Assert.That(prompt.ClassListContains("show"));
            ui.Q<TextField>("name-field").value = "Dennis";
        }
        yield return Press(ui.Q(accept ? "name-save" : "name-keep"));
        Assert.That(prompt.ClassListContains("show"), Is.False);
        Assert.That(runner.Sim, Is.Not.SameAs(first), "the run started");
        Assert.That(Account.Current.Player.ToString(), Is.EqualTo(accept ? "Dennis #1001" : "Rider-4821 #1001"));

        Simulation second = runner.Sim;
        yield return EndRun(runner);
        yield return Press(ui.Q("settings-open"));
        Assert.That(ui.Q<Button>("version").text, Does.EndWith(Account.Current.Player.ToString()));
        yield return Press(ui.Q("settings-close"));
        yield return Press(ui.Q("retry"));
        Assert.That(prompt.ClassListContains("show"), Is.False, "asked only once");
        Assert.That(runner.Sim, Is.Not.SameAs(second));
        Assert.That(Start().NameAsked, "also after the next start of the app");
    }

    [UnityTest]
    public IEnumerator Without_a_connection_the_next_run_starts_at_once()
    {
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "account-test-runs.jsonl");
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        yield return null;
        Simulation waiting = runner.Sim;
        yield return Press(ui.Q("play"));
        Simulation first = runner.Sim;
        Assert.That(first, Is.Not.SameAs(waiting));
        yield return EndRun(runner);
        yield return Press(ui.Q("retry"));
        Assert.That(runner.Sim, Is.Not.SameAs(first));
    }

    /// <summary>Hands off, every track ends the run sooner or later.</summary>
    private static IEnumerator EndRun(GameRunner runner)
    {
        while (!runner.CanRestart) yield return null;
        yield return null;
    }

    /// <summary>As in <see cref="TrickAndHudTests"/>: submits like a keyboard, because virtual touches fail without focus.</summary>
    private static IEnumerator Press(VisualElement button)
    {
        using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = button;
            button.SendEvent(submit);
        }
        yield return null;
        yield return null;
    }
}
