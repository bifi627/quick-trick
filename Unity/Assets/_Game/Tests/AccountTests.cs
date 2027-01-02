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
    private static FileStream testLock;
    private string language; // the player's own choice
#if UNITY_EDITOR
    private bool muted;
#endif

    public static Account Offline() =>
        new(Path.Combine(Application.temporaryCachePath, "no-account.json"), (_, _, _, _, _, _) => Task.FromResult((0L, (string)null)));

    [OneTimeSetUp]
    public void Off()
    {
        // The editors of all checkouts share PlayerPrefs and the folder of the test files: a second run would break both. The system frees the
        // file when an editor dies. Not in temporaryCachePath: that one is different while the test build's profile is active.
        try { testLock = new FileStream(Path.Combine(Path.GetTempPath(), "quick-trick-play-mode-tests.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Assert.Fail("Another editor is running the Play Mode tests. Wait until it is done, then try again."); }
        Application.quitting += Unlock; // Play Mode ends, also when the run is cancelled: On does not come then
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
        if (testLock == null) return; // Off changed nothing, and the key below would still be that of the player's own progress
        Account.Current = null;
        Leaderboard.Current = null;
        NewPlayer();
        QuestSave.Key = "quests";
        if (string.IsNullOrEmpty(language)) PlayerPrefs.DeleteKey("language");
        else PlayerPrefs.SetString("language", language);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.audioMasterMute = muted;
#endif
        Unlock();
    }

    private static void Unlock()
    {
        Application.quitting -= Unlock;
        testLock?.Dispose();
        testLock = null;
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

/// <summary>Sign-in, a new token after the old one expired, the email login and the screens for it, against a stand-in for Firebase and our server.</summary>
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
    private Task playerWait;       // holds the answers to /v1/player back
    private Dictionary<string, (int Account, string Password)> logins; // by address, a Google account without a password
    private Dictionary<int, List<string>> quests; // on the server, by account
    private List<string> replaced; // the pairs of tokens our server got
    private bool serverDown;
    private string busy;           // the part of our server that answers 503
    private Task refreshWait, linkWait; // hold these answers back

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
        wait = playerWait = Task.CompletedTask;
        logins = new Dictionary<string, (int, string)>();
        quests = new Dictionary<int, List<string>>();
        replaced = new List<string>();
        serverDown = false;
        busy = null;
        refreshWait = linkWait = Task.CompletedTask;
    }

    [TearDown]
    public void TearDown()
    {
        File.Delete(file);
        Time.captureDeltaTime = 0f;
        Account.Current = NoNetwork.Offline();
        Leaderboard.Current = NoNetwork.Runs();
        GoogleLogin.Ask = null;
        RunLog.FilePath = null;
        NoNetwork.TutorialDone();
    }

    /// <summary>The app as it is after a start: only the file is left of the last session.</summary>
    private Account Start() => new(file, Answer, () => now);

    /// <summary>Players are "refresh-1", "refresh-2" and so on, "refresh-1-login" once an address is linked; their tag is 1000 and the number.</summary>
    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token, string replaced)
    {
        if (!online) { calls.Add("offline"); return (0, null); }
        string Field(string name) => Regex.Match(body ?? "", $"\"{name}\":\"([^\"]*)\"").Groups[1].Value;
        (long, string) Refuse(string code) => (400, $"{{\"error\":{{\"code\":400,\"message\":\"{code}\"}}}}");
        (long, string) SignedIn(int account) =>
            (200, $"{{\"idToken\":\"id-{account}-{++tokens}\",\"refreshToken\":\"refresh-{account}-login\",\"expiresIn\":\"3600\",\"localId\":\"uid-{account}\"}}");
        const string firebase = "https://identitytoolkit.googleapis.com/v1/accounts:";
        if (url.StartsWith(firebase + "signUp?key=") && Field("idToken") != "")
        {
            calls.Add("link");
            await linkWait;
            if (!Field("email").Contains("@")) return Refuse("INVALID_EMAIL");
            if (Field("password").Length < 6) return Refuse("WEAK_PASSWORD : Password should be at least 6 characters");
            if (logins.ContainsKey(Field("email"))) return Refuse("EMAIL_EXISTS");
            int account = int.Parse(Field("idToken").Split('-')[1]);
            logins[Field("email")] = (account, Field("password"));
            return SignedIn(account);
        }
        if (url.StartsWith(firebase + "signInWithPassword?key="))
        {
            calls.Add("log in");
            return logins.TryGetValue(Field("email"), out var login) && login.Password == Field("password") ? SignedIn(login.Account) : Refuse("INVALID_LOGIN_CREDENTIALS");
        }
        if (url.StartsWith(firebase + "signInWithIdp?key="))
        {
            bool linking = body.Contains("\"idToken\""); // Firebase refuses an empty one
            calls.Add(linking ? "link Google" : "sign in with Google");
            if (linking && Field("idToken") == "") return Refuse("INVALID_ID_TOKEN");
            string address = Regex.Match(Field("postBody"), "^id_token=google:(.*)&providerId=google.com$").Groups[1].Value;
            if (address == "" || Field("requestUri") == "") return Refuse("INVALID_IDP_RESPONSE : no token");
            bool known = logins.TryGetValue(address, out var login);
            if (linking && known) return Refuse(login.Password == null ? "FEDERATED_USER_ID_ALREADY_LINKED" : "EMAIL_EXISTS");
            int account = known ? login.Account : linking ? int.Parse(Field("idToken").Split('-')[1]) : ++accounts;
            logins[address] = (account, null); // an address that was not confirmed loses its password
            (long status, string answer) = SignedIn(account);
            return (status, answer.Replace("}", $",\"email\":\"{address}\"{(known || linking ? "" : ",\"isNewUser\":true")}}}"));
        }
        if (url.StartsWith(firebase + "sendOobCode?key=")) { calls.Add("mail " + Field("requestType")); return (200, "{}"); }
        if (url.StartsWith(firebase + "delete?key="))
        {
            calls.Add("delete " + Field("idToken").Split('-')[1]);
            return busy == "Firebase's deletion" ? (0, null) : (200, "{}");
        }
        if (url.StartsWith(firebase + "signUp?key=") && Field("email") != "")
        {
            calls.Add("sign up with address");
            await linkWait;
            if (logins.ContainsKey(Field("email"))) return Refuse("EMAIL_EXISTS");
            logins[Field("email")] = (++accounts, Field("password"));
            return SignedIn(accounts);
        }
        if (url.StartsWith(firebase + "signUp?key="))
        {
            calls.Add("sign up");
            await wait;
            accounts++;
            return (200, $"{{\"idToken\":\"id-{accounts}-{++tokens}\",\"refreshToken\":\"refresh-{accounts}\",\"expiresIn\":\"3600\",\"localId\":\"uid-{accounts}\"}}");
        }
        if (url.StartsWith("https://securetoken.googleapis.com/v1/token?key="))
        {
            calls.Add("refresh");
            await refreshWait;
            if (refusal != null) return (400, $"{{\"error\":{{\"code\":400,\"message\":\"{refusal}\"}}}}");
            Assert.That(contentType, Is.EqualTo("application/x-www-form-urlencoded"));
            string number = Regex.Match(body, "^grant_type=refresh_token&refresh_token=refresh-(\\d+)(-login)?$").Groups[1].Value;
            bool linked = body.EndsWith("-login");
            if (!linked && logins.Values.Any(l => l.Account == int.Parse(number))) return Refuse("TOKEN_EXPIRED"); // as Firebase does
            return (200, $"{{\"id_token\":\"id-{number}-{++tokens}\",\"refresh_token\":\"refresh-{number}{(linked ? "-login" : "")}\",\"expires_in\":\"3600\",\"user_id\":\"uid-{number}\"}}");
        }
        calls.Add((method == "DELETE" ? "DELETE " : "") + url.Substring(url.IndexOf("/v1", StringComparison.Ordinal)));
        if (url.EndsWith("/v1/tickets")) return (200, $"{{\"ticketId\":\"t\",\"board\":\"test\",\"mode\":\"endless\",\"seed\":1,\"rulesVersion\":{GameConfig.RulesVersion}}}");
        if (serverDown || (busy != null && url.Contains(busy))) return (503, "");
        if (token == revoked) return (401, "");
        if (method == "DELETE") return (204, "");
        if (url.EndsWith("/v1/player")) await playerWait;
        if (url.EndsWith("/v1/player/replaced")) this.replaced.Add($"{replaced} by {token}");
        if (url.EndsWith("/v1/player/quests"))
        {
            int account = int.Parse(token.Split('-')[1]);
            if (!quests.ContainsKey(account)) quests[account] = new List<string>();
            quests[account] = quests[account].Union(Regex.Match(body, "\\[(.*)\\]").Groups[1].Value.Split(',').Select(q => q.Trim('"')).Where(q => q != "")).ToList();
            return (200, "{\"quests\":[" + string.Join(",", quests[account].Select(q => $"\"{q}\"")) + "]}");
        }
        if (url.Contains("/v1/runs/")) return (200, "{\"score\":1,\"ranked\":true}");
        if (url.EndsWith("/v1/daily")) // the medals are the number of the player
            return (200, $"{{\"day\":\"2026-01-01\",\"challengeId\":\"coin-hunt\",\"seed\":1,\"marks\":[40,70,100],\"rulesVersion\":{GameConfig.RulesVersion},\"best\":null,\"medals\":0,\"total\":{token.Split('-')[1]}}}");
        if (url.Contains("/v1/boards/")) return (200, "{\"me\":{\"place\":1,\"run\":\"x\"},\"rows\":[{\"place\":1,\"name\":\"A\",\"tag\":1001,\"score\":900}]}");
        if (body != null && body.Contains("\"x\"")) return (400, refusedName);
        string name = body == null ? "Rider-4821" : Regex.Match(body, "\"name\":\"(.*)\"").Groups[1].Value;
        int player = int.Parse(token.Split('-')[1]); // player 1 has 501 coins, player 2 has 502
        return (200, $"{{\"name\":\"{name}\",\"tag\":{1000 + player},\"balance\":{500 + player}}}");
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
        account.SetOffered();

        refusal = "USER_DISABLED";
        LogAssert.Expect(LogType.Warning, new Regex("USER_DISABLED"));
        Assert.That(await Start().Connect(), Is.False);
        Assert.That(accounts, Is.EqualTo(1));

        refusal = "USER_NOT_FOUND";
        account = Start();
        Assert.That(await account.Connect());
        Assert.That(account.Player.tag, Is.EqualTo(1002));
        Assert.That(account.Offered, Is.False);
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

    private const string Address = "rider@example.com", Password = "secret-1";

    /// <summary>A save with a finished tutorial that another device has linked to the address, as account 1.</summary>
    private async Task OtherDevice()
    {
        Account other = WithPlayer();
        await other.Connect();
        Assert.That(await other.LogIn(Address, Password), Is.Null);
        quests[1] = new List<string> { "steer", "-tutorial" };
        File.Delete(file);
        calls.Clear();
    }

    /// <summary>A device with an anonymous account and no progress. Versions before #120 created it at the start.</summary>
    private Account WithPlayer()
    {
        if (!File.Exists(file)) File.WriteAllText(file, $"{{\"refreshToken\":\"refresh-{++accounts}\",\"uid\":\"uid-{accounts}\"}}");
        return Installed();
    }

    /// <summary>As in the app, where quests, tickets and runs belong to the one account there is. Without a file there is none yet, as after the installation.</summary>
    private Account Installed()
    {
        RunLog.FilePath = Path.Combine(Application.temporaryCachePath, "account-test", "runs.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(RunLog.FilePath));
        RunLog.Clear();
        QuestSave.Forget();
        NoNetwork.NewPlayer();
        return Account.Current = Start();
    }

    [Test]
    public async Task Linking_an_address_keeps_the_player()
    {
        Account account = WithPlayer();
        await account.Connect();

        Assert.That(await account.LogIn($" {Address} ", Password), Is.Null);

        Assert.That((account.Email, account.NeedsLogin, account.SaveWaiting), Is.EqualTo((Address, false, false)));
        Assert.That(calls, Is.EqualTo(new[] { "refresh", "/v1/player", "link", "mail VERIFY_EMAIL" }));
        account = Start();
        Assert.That(await account.Connect(), "the old sign-in has ended, the new one is saved");
        Assert.That((account.Player.tag, account.Email), Is.EqualTo((1001, Address)));
    }

    [Test]
    public async Task A_sign_in_that_was_on_its_way_while_the_address_was_linked_does_not_undo_it()
    {
        await Start().Connect();
        Account account = WithPlayer();
        await account.Connect();
        TaskCompletionSource<bool> link = new(), refresh = new();
        (linkWait, refreshWait) = (link.Task, refresh.Task);
        Task<Message> linking = account.LogIn(Address, Password);
        revoked = "id-1-2"; // so the server sends the game for a new token, still with the old sign-in
        Task<bool> connecting = account.Connect();
        Assert.That(calls.Last(), Is.EqualTo("refresh"));

        link.SetResult(true);
        Assert.That(await linking, Is.Null);
        refresh.SetResult(true);

        Assert.That(await connecting, "goes on with the new sign-in");
        Assert.That(account.NeedsLogin, Is.False);
        Assert.That(File.ReadAllText(file), Does.Contain("refresh-1-login"));
    }

    [Test]
    public async Task An_address_with_a_save_replaces_this_device_only_after_a_second_yes()
    {
        await OtherDevice();
        Account account = WithPlayer();
        await account.Connect();
        QuestSave.Complete("steer");
        RunLog.Add(new RunRecord { Score = 5, EndedBy = "Bail" });

        Message answer = await account.LogIn(Address, Password);

        Assert.That((answer.Key, account.SaveWaiting, account.Email, account.Player.tag), Is.EqualTo(("login-has-save", true, "", 1002)));
        Assert.That((await Reconnected()).Player.tag, Is.EqualTo(1002), "nothing has changed yet");
        account.DropSave();
        Assert.That((await account.TakeSave())?.Key, Is.EqualTo("no-connection"), "there is none to take any more");
        Assert.That(replaced, Is.Empty);

        await account.LogIn(Address, Password);
        Assert.That(await account.TakeSave(), Is.Null);

        Assert.That((account.Player.tag, account.Email, account.NeedsLogin, account.Offered), Is.EqualTo((1001, Address, false, true)));
        Assert.That(replaced.Single(), Does.Match("^id-2-\\d+ by id-1-\\d+$"));
        Assert.That(calls, Has.Member("delete 2"), "Firebase's anonymous account is of no use any more");
        Assert.That(PlayerPrefs.GetString(QuestSave.Key), Is.EqualTo("steer,-tutorial"));
        Assert.That(quests[1], Is.EqualTo(new[] { "steer", "-tutorial" }));
        Assert.That(RunLog.Runs.Count, Is.EqualTo(1), "the log stays with the device");
        Assert.That((await Reconnected()).Player.tag, Is.EqualTo(1001), "also after the next start");
    }

    [Test]
    public async Task After_taking_a_save_the_daily_challenge_shows_its_medals_and_none_of_this_device()
    {
        LogAssert.ignoreFailingMessages = true; // warns about the run
        await OtherDevice();
        Account account = WithPlayer();
        Leaderboard board = Leaderboard.Current = NoNetwork.Runs("test", () => now);
        await account.Connect();
        await board.Sync();
        busy = "/v1/runs/";
        board.AddDaily(new Replay(board.Daily.Challenge.CreateSetup()), board.Daily, 75);
        await board.Sync();
        Assert.That((board.Daily.total, board.Daily.Waits(1)), Is.EqualTo((2, true)));

        await account.LogIn(Address, Password);
        Assert.That(await account.TakeSave(), Is.Null);
        await board.Sync();
        Assert.That((board.Daily.total, board.Daily.Waits(0), board.Daily.Best, board.Unsent), Is.EqualTo((1, false, 0, false)));

        Assert.That(await account.SignOut(), Is.Null);
        Assert.That((board.Daily, new Leaderboard(NoNetwork.RunsFolder, "test", () => now).Daily), Is.EqualTo(((DailyWeek)null, (DailyWeek)null)), "a player who signed out leaves none either");
    }

    private async Task<Account> Reconnected()
    {
        Account next = Start();
        await next.Connect();
        return next;
    }

    [Test]
    public async Task A_save_that_cannot_be_taken_now_changes_nothing()
    {
        await OtherDevice();
        Account account = WithPlayer();
        await account.Connect();
        QuestSave.Complete("steer");
        await account.LogIn(Address, Password);
        serverDown = true;

        Assert.That((await account.TakeSave()).Key, Is.EqualTo("no-connection"));

        Assert.That((account.Email, account.SaveWaiting, PlayerPrefs.GetString(QuestSave.Key)), Is.EqualTo(("", true, "steer")));
        Assert.That(calls, Has.No.Member("delete 2"));
        serverDown = false;
        Assert.That(await account.TakeSave(), Is.Null, "a second try works");
    }

    [Test]
    public async Task What_the_old_player_asked_for_does_not_reach_the_new_one()
    {
        await OtherDevice();
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        var gate = new TaskCompletionSource<bool>();
        playerWait = gate.Task;
        Task<bool> late = account.Connect();
        Assert.That(await account.TakeSave(), Is.Null);
        gate.SetResult(true);
        Assert.That(await late, Is.False);
        Assert.That(account.Player.tag, Is.EqualTo(1001));
    }

    [TestCase("/v1/runs/")]
    [TestCase("/v1/player/quests")]
    public async Task Signing_out_waits_until_the_server_has_everything(string part)
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        busy = part;
        LogAssert.ignoreFailingMessages = true; // warns about the run
        Leaderboard.Current.Add(new Replay(new RunSetup()));
        QuestSave.Complete("steer");

        Assert.That((await account.SignOut())?.Key, Is.EqualTo("no-connection"));
        Assert.That((account.Email, account.Player.tag, PlayerPrefs.GetString(QuestSave.Key)), Is.EqualTo((Address, 1001, "steer")));
        Assert.That(Leaderboard.Current.Unsent, Is.EqualTo(part == "/v1/runs/"), "the run is kept");

        busy = null;
        Assert.That(await account.SignOut(), Is.Null);
        Assert.That(quests[1], Is.EqualTo(new[] { "steer" }));
    }

    [Test]
    public async Task After_minutes_without_a_request_the_server_is_woken_and_an_old_token_renewed()
    {
        Account account = WithPlayer();
        account.WarmUp();
        Assert.That(calls, Is.Empty, "the start of the app sends requests of its own");
        await account.Connect();
        calls.Clear();

        now += TimeSpan.FromMinutes(2);
        account.WarmUp();
        Assert.That(calls, Is.Empty, "still awake");
        now += TimeSpan.FromMinutes(2);
        online = false;
        account.WarmUp();
        online = true;
        calls.Clear();
        account.WarmUp();
        account.WarmUp();
        Assert.That(calls, Is.EqualTo(new[] { "/v1/player" }), "a request without an answer woke nobody");

        now += TimeSpan.FromMinutes(50); // the token is good for an hour, and 54 minutes have passed
        await account.Send("GET", "/v1/daily");
        calls.Clear();
        now += TimeSpan.FromMinutes(2);
        account.WarmUp();
        Assert.That(calls, Is.EqualTo(new[] { "refresh", "/v1/player" }), "awake, but the token would be renewed when the run starts");
    }

    [UnityTest]
    public IEnumerator Coming_back_to_the_app_and_opening_endless_wake_the_server([Values] bool back)
    {
        WithPlayer();
        NoNetwork.TutorialDone();
        Leaderboard.Current = NoNetwork.Runs("test", () => now);
        yield return Load();
        Assert.That(calls, Does.Contain("/v1/player").And.Contain("/v1/daily"), "the start of the app");
        calls.Clear();
        now += TimeSpan.FromMinutes(70);

        if (back) runner.SendMessage("OnApplicationFocus", true);
        else yield return Press(ui.Q("endless"));
        Assert.That(calls, Is.EqualTo(new[] { "refresh", "/v1/player" }));
        calls.Clear();
        if (back) yield return Press(ui.Q("endless"));
        yield return Press(ui.Q("play"));
        Assert.That((calls.FirstOrDefault(), runner.EarnsCoins), Is.EqualTo(("/v1/tickets", true)), "only the ticket is left to wait for");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task An_account_is_created_with_the_first_progress_and_not_before(bool skip)
    {
        Account account = Installed();
        Assert.That(await account.Connect(), Is.False);
        await Leaderboard.Current.Sync();
        await QuestSave.Sync();
        Assert.That(calls, Is.Empty);

        if (skip) QuestSave.Skip(Quests.Tutorial);
        else QuestSave.Complete("steer");

        Assert.That((account.Player?.tag, accounts), Is.EqualTo(((int?)1001, 1)));
        Assert.That(quests[1], Is.Not.Empty);
    }

    [Test]
    public async Task Progress_made_offline_gets_its_account_later()
    {
        online = false;
        LogAssert.ignoreFailingMessages = true; // warns about the sign-up
        Installed();
        QuestSave.Complete("steer");
        online = true;
        Account account = Account.Current = Start();
        Assert.That(await account.Connect());
        await QuestSave.Sync();
        Assert.That(quests[1], Is.EqualTo(new[] { "steer" }));
    }

    [TestCase("")]
    [TestCase("steer")] // played offline, so there is no account for it yet
    public async Task Without_an_account_a_login_opens_the_save_without_a_question(string offline)
    {
        await OtherDevice();
        quests[1] = new List<string> { "-tutorial" };
        Account account = Installed();
        online = false;
        LogAssert.ignoreFailingMessages = true; // warns about the sign-up
        if (offline != "") QuestSave.Complete(offline);
        online = true;

        Assert.That((await account.LogIn(Address, "something else")).Key, Is.EqualTo("login-wrong"));
        Assert.That((account.Email, account.Uid), Is.EqualTo(("", (string)null)));
        Assert.That(await account.LogIn(Address, Password), Is.Null);

        Assert.That((account.Player.tag, account.Email, account.Linked, accounts), Is.EqualTo((1001, Address, false, 1)));
        Assert.That(replaced, Is.Empty);
        Assert.That(quests[1], Is.EquivalentTo(new[] { "-tutorial", offline }.Where(q => q != "")));
        Assert.That(PlayerPrefs.GetString(QuestSave.Key).Split(','), Is.EquivalentTo(quests[1]));
    }

    [Test]
    public async Task Without_an_account_a_new_address_creates_only_one()
    {
        Account account = Installed();
        var gate = new TaskCompletionSource<bool>();
        linkWait = gate.Task;
        Task<Message> login = account.LogIn(Address, Password);
        QuestSave.Complete("steer"); // would create an account
        Task<bool> meanwhile = account.Connect();
        gate.SetResult(true);

        Assert.That(await login, Is.Null);
        Assert.That(await meanwhile);
        Assert.That((account.Player.tag, account.Email, account.Linked, accounts), Is.EqualTo((1001, Address, true, 1)));
        Assert.That(calls, Has.No.Member("sign up"));
        Assert.That((await Reconnected()).Email, Is.EqualTo(Address));
    }

    [Test]
    public async Task A_login_waits_for_an_account_that_is_being_created()
    {
        await OtherDevice();
        Account account = Installed();
        var gate = new TaskCompletionSource<bool>();
        wait = gate.Task;
        QuestSave.Complete("steer");
        Task<bool> connecting = account.Connect();
        Task<Message> login = account.LogIn(Address, Password);
        gate.SetResult(true);
        Assert.That(await connecting);
        Assert.That((await login)?.Key, Is.EqualTo("login-has-save"), "there is a player to give up now");
    }

    [Test]
    public async Task The_balance_stays_without_a_connection_and_belongs_to_the_player()
    {
        await OtherDevice();
        Account account = WithPlayer(); // its file is from a version that knew no balance
        Assert.That(account.Balance, Is.Null, "0 would look like a loss");
        await account.Connect();
        Assert.That(account.Balance, Is.EqualTo(502));
        online = false;
        Assert.That(Start().Balance, Is.EqualTo(502), "after a start of the app without a connection");

        online = true;
        await account.LogIn(Address, Password);
        Assert.That(account.Balance, Is.EqualTo(502), "the save is not taken yet");
        Assert.That(await account.TakeSave(), Is.Null);
        Assert.That((account.Balance, Start().Balance), Is.EqualTo(((int?)501, (int?)501)), "that of the save");

        Assert.That(await account.SignOut(), Is.Null);
        Assert.That((account.Balance, Start().Balance), Is.EqualTo(((int?)null, (int?)null)));
    }

    [Test]
    public async Task An_answer_about_the_player_that_was_asked_for_before_a_run_was_paid_does_not_undo_it()
    {
        Account account = WithPlayer();
        var slow = new TaskCompletionSource<bool>();
        playerWait = slow.Task;
        Task<bool> connecting = account.Connect();
        account.TakeBalance("{\"score\":1,\"ranked\":true,\"balance\":900}");
        slow.SetResult(true);
        Assert.That(await connecting);
        Assert.That((account.Balance, account.Player.tag), Is.EqualTo(((int?)900, 1001)));

        await account.Connect();
        Assert.That(account.Balance, Is.EqualTo(501), "what is asked for later counts, also if it is less");
        account.TakeBalance("{\"score\":1,\"ranked\":true}");
        account.TakeBalance("<html>hotel</html>");
        Assert.That(account.Balance, Is.EqualTo(501), "an answer without a balance changes nothing");
    }

    [Test]
    public async Task Signing_out_starts_a_new_player_and_signing_in_again_brings_the_save_back()
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        QuestSave.Complete("steer");
        RunLog.Add(new RunRecord { Score = 5, EndedBy = "Bail" });

        online = false;
        now += TimeSpan.FromHours(2);
        LogAssert.Expect(LogType.Warning, new Regex("Sign-in failed: 0"));
        Assert.That((await account.SignOut()).Key, Is.EqualTo("no-connection"));
        Assert.That((account.Email, PlayerPrefs.GetString(QuestSave.Key)), Is.EqualTo((Address, "steer")));
        online = true;

        Assert.That(await account.SignOut(), Is.Null);
        Assert.That(await account.Connect(), Is.False, "as after the installation: no player yet");
        Assert.That((account.Player, account.Uid, account.Email, account.Offered), Is.EqualTo(((Player)null, (string)null, "", false)));
        Assert.That((PlayerPrefs.GetString(QuestSave.Key, ""), RunLog.Runs.Count), Is.EqualTo(("", 0)));

        Assert.That(await account.LogIn(Address, Password), Is.Null);
        Assert.That((account.Player.tag, PlayerPrefs.GetString(QuestSave.Key)), Is.EqualTo((1001, "steer")));
    }

    [TestCase(null)]
    [TestCase("Google")]
    [TestCase("password")]
    public async Task Deleting_the_account_leaves_nothing_and_asks_for_the_login_again(string login)
    {
        Account account = WithPlayer();
        await account.Connect();
        if (login == "Google") await account.LogInWithGoogle(Google);
        if (login == "password") await account.LogIn(Address, Password);
        QuestSave.Complete("steer");
        RunLog.Add(new RunRecord { Score = 5, EndedBy = "Bail" });
        Task<Message> Delete() => login switch { null => account.Delete(), "Google" => account.DeleteWithGoogle(Google), _ => account.Delete($" {Address} ", Password) };

        foreach (string part in new[] { "/v1/player", "Firebase's deletion" }) // each half can fail, and the player tries again
        {
            busy = part;
            Assert.That((await Delete())?.Key, Is.EqualTo("no-connection"));
            Assert.That((account.Uid, PlayerPrefs.GetString(QuestSave.Key), RunLog.Runs.Count), Is.EqualTo(("uid-1", "steer", 1)));
        }
        busy = null;
        calls.Clear();
        Assert.That(await Delete(), Is.Null);

        var expected = new List<string> { "DELETE /v1/player", "delete 1" }; // in this order: without the login nobody could ask our server again
        if (login != null) expected.Insert(0, login == "Google" ? "sign in with Google" : "log in");
        Assert.That(calls, Is.EqualTo(expected));
        Assert.That((account.Player, account.Uid, account.Email, account.Offered), Is.EqualTo(((Player)null, (string)null, "", false)));
        Assert.That((PlayerPrefs.GetString(QuestSave.Key, ""), RunLog.Runs.Count), Is.EqualTo(("", 0)));
        Assert.That(Start().Uid, Is.Null, "also after the next start of the app");
    }

    [Test]
    public async Task Only_the_login_of_this_device_deletes_its_account()
    {
        await OtherDevice();
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn("second@example.com", Password);
        calls.Clear();

        Assert.That((await account.Delete(Address, Password)).Key, Is.EqualTo("login-delete-other"));
        Assert.That((await account.Delete("second@example.com", Password + "x")).Key, Is.EqualTo("login-wrong"));
        Assert.That((await account.Delete("second@example.com", "")).Key, Is.EqualTo("login-incomplete"));
        Assert.That((await account.DeleteWithGoogle("google:new@example.com")).Key, Is.EqualTo("login-delete-other"));
        Assert.That(calls, Is.EqualTo(new[] { "log in", "log in", "sign in with Google", "delete 3" }), "only the account that Google's login has just made");
        Assert.That((account.Email, account.Player.tag), Is.EqualTo(("second@example.com", 1002)));
    }

    [Test]
    public async Task Signing_in_again_brings_what_was_done_elsewhere_meanwhile()
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        Assert.That(await account.SignOut(), Is.Null);
        quests[1] = new List<string> { "steer" };
        Assert.That(await account.LogIn(Address, Password), Is.Null);
        Assert.That(PlayerPrefs.GetString(QuestSave.Key), Is.EqualTo("steer"));
    }

    [Test]
    public async Task After_a_new_password_elsewhere_the_same_player_signs_in_again_without_a_question()
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        QuestSave.Complete("steer");
        logins[Address] = (1, "secret-2");
        refusal = "TOKEN_EXPIRED";
        now += TimeSpan.FromHours(2);
        LogAssert.Expect(LogType.Warning, new Regex("TOKEN_EXPIRED"));
        Assert.That(await account.Connect(), Is.False);
        Assert.That((account.Email, account.NeedsLogin), Is.EqualTo((Address, true)));

        account = Account.Current = Start(); // the name is not known after a restart
        LogAssert.Expect(LogType.Warning, new Regex("TOKEN_EXPIRED"));
        Assert.That(await account.LogIn(Address, "secret-2"), Is.Null);
        Assert.That(account.Player?.name, Is.EqualTo("Rider-4821"), "for the welcome");

        refusal = null;
        Assert.That(await account.Connect());
        Assert.That((account.Player.tag, account.NeedsLogin, PlayerPrefs.GetString(QuestSave.Key)), Is.EqualTo((1001, false, "steer")));
        Assert.That(replaced, Is.Empty);
    }

    [TestCase("", "secret-1", "login-incomplete")]
    [TestCase("rider@example.com", "", "login-incomplete")]
    [TestCase("rider", "secret-1", "login-bad-address")]
    [TestCase("new@example.com", "12345", "login-weak")]
    [TestCase("rider@example.com", "something else", "login-wrong")]
    public async Task A_refused_login_is_explained_and_changes_nothing(string address, string password, string expected)
    {
        await OtherDevice();
        Account account = WithPlayer();
        await account.Connect();
        Assert.That((await account.LogIn(address, password)).Key, Is.EqualTo(expected));
        Assert.That((account.Email, account.SaveWaiting, account.Player.tag), Is.EqualTo(("", false, 1002)));
    }

    [Test]
    public async Task A_new_password_is_asked_for_by_mail()
    {
        Account account = Start();
        Assert.That((await account.ResetPassword(" ")).Key, Is.EqualTo("login-no-address"));
        Assert.That((await account.ResetPassword(Address)).Key, Is.EqualTo("login-reset-sent"));
        online = false;
        Assert.That((await account.ResetPassword(Address)).Key, Is.EqualTo("no-connection"));
        Assert.That(calls, Is.EqualTo(new[] { "mail PASSWORD_RESET", "offline" }));
    }

    [Test]
    public async Task The_file_of_the_last_version_is_still_the_same_player()
    {
        await Start().Connect();
        File.WriteAllText(file, "{\"refreshToken\":\"refresh-1\",\"nameAsked\":true}");
        Account account = Start();
        Assert.That(await account.Connect());
        Assert.That((account.Player.tag, account.Email, account.Uid, account.Offered), Is.EqualTo((1001, "", "uid-1", false)));
    }

    private GameRunner runner;
    private VisualElement ui;

    private const string Google = "google:" + Address; // the ID token for the stand-in

    [Test]
    public async Task Linking_a_Google_account_keeps_the_player()
    {
        Account account = WithPlayer();
        await account.Connect();

        Assert.That(await account.LogInWithGoogle(Google), Is.Null);

        Assert.That((account.Email, account.NeedsLogin, account.Linked), Is.EqualTo((Address, false, true)));
        Assert.That(calls, Is.EqualTo(new[] { "refresh", "/v1/player", "link Google" }), "Google has confirmed the address, so there is no mail");
        account = Start();
        Assert.That(await account.Connect());
        Assert.That((account.Player.tag, account.Email), Is.EqualTo((1001, Address)));
    }

    [TestCase(null)]
    [TestCase(Password)] // the same address, but linked with a password
    public async Task A_Google_account_with_a_save_replaces_this_device_only_after_a_second_yes(string password)
    {
        await OtherDevice();
        logins[Address] = (1, password);
        Account account = WithPlayer();
        await account.Connect();
        QuestSave.Complete("steer");

        Assert.That((await account.LogInWithGoogle(Google)).Key, Is.EqualTo("login-has-save"));
        Assert.That((account.SaveWaiting, account.Email, account.Player.tag), Is.EqualTo((true, "", 1002)));
        Assert.That(replaced, Is.Empty);
        Assert.That(await account.TakeSave(), Is.Null);

        Assert.That((account.Player.tag, account.Email, account.Linked), Is.EqualTo((1001, Address, false)));
        Assert.That(replaced.Single(), Does.Match("^id-2-\\d+ by id-1-\\d+$"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Without_an_account_Google_opens_the_save_or_creates_one(bool known)
    {
        if (known) await OtherDevice();
        Account account = Installed();

        Assert.That(await account.LogInWithGoogle(Google), Is.Null);

        Assert.That((account.Player.tag, account.Email, account.Linked, accounts), Is.EqualTo((1001, Address, !known, 1)));
        Assert.That(calls.Take(2), Is.EqualTo(new[] { "sign in with Google", "/v1/player" }).Or.EqualTo(new[] { "sign in with Google", "/v1/daily" }));
        Assert.That((await Reconnected()).Email, Is.EqualTo(Address));
    }

    [Test]
    public async Task A_player_whose_sign_in_ended_comes_back_with_Google_without_a_question()
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogInWithGoogle(Google);
        refusal = "TOKEN_EXPIRED";
        now += TimeSpan.FromHours(2);
        LogAssert.Expect(LogType.Warning, new Regex("TOKEN_EXPIRED"));
        Assert.That(await account.Connect(), Is.False);
        LogAssert.Expect(LogType.Warning, new Regex("TOKEN_EXPIRED"));

        Assert.That(await account.LogInWithGoogle(Google), Is.Null);

        Assert.That((account.Player.tag, account.NeedsLogin, account.Linked), Is.EqualTo((1001, false, false)));
        Assert.That(replaced, Is.Empty);
    }

    [Test]
    public async Task A_new_Google_account_does_not_replace_a_player_whose_sign_in_ended()
    {
        Account account = WithPlayer();
        await account.Connect();
        await account.LogIn(Address, Password);
        QuestSave.Complete("steer");
        refusal = "TOKEN_EXPIRED";
        now += TimeSpan.FromHours(2);
        LogAssert.ignoreFailingMessages = true; // warns about the sign-in
        Assert.That(await account.Connect(), Is.False);
        online = false;
        Assert.That(await account.Connect(), Is.False);
        Assert.That(account.NeedsLogin, "still, although no answer came this time");
        online = true;

        Assert.That((await account.LogInWithGoogle("google:new@example.com")).Key, Is.EqualTo("login-google-new"));

        Assert.That((account.SaveWaiting, account.Email, account.Uid), Is.EqualTo((false, Address, "uid-1")));
        Assert.That(PlayerPrefs.GetString(QuestSave.Key), Is.EqualTo("steer"));
        Assert.That(calls.Last(), Is.EqualTo("delete 2"), "the account Firebase made for it");
    }

    [Test]
    public async Task A_Google_token_Firebase_refuses_changes_nothing()
    {
        Account account = WithPlayer();
        await account.Connect();
        Assert.That((await account.LogInWithGoogle("bad")).Key, Is.EqualTo("login-other"));
        online = false;
        Assert.That((await account.LogInWithGoogle(Google)).Key, Is.EqualTo("no-connection"));
        Assert.That((account.Email, account.SaveWaiting, account.Player.tag), Is.EqualTo(("", false, 1001)));
    }

    [UnityTest]
    public IEnumerator The_form_has_a_Google_button_where_there_is_a_dialog_for_it()
    {
        WithPlayer();
        QuestSave.FirstStart();
        yield return Load();
        yield return Press(ui.Q("settings-open"));
        yield return Press(ui.Q("settings-login"));
        Assert.That(ui.Q("login-google").resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "none in the editor");
        yield return Press(ui.Q("login-close"));

        TaskCompletionSource<string> dialog = null;
        GoogleLogin.Ask = () => (dialog = new TaskCompletionSource<string>()).Task;
        yield return Press(ui.Q("settings-login"));
        Assert.That(ui.Q("login-google").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(ui.Q("login-google").Q<Label>().resolvedStyle.color.grayscale, Is.LessThan(0.3f), "dark on the white board");
        yield return Press(ui.Q("login-google"));
        Assert.That((ui.Q("login-google").enabledSelf, ui.Q("login-close").enabledSelf), Is.EqualTo((false, false)), "locked while the dialog is open");
        dialog.SetResult(""); // closed by the player
        yield return null;
        yield return null;
        Assert.That((ui.Q("login-google").enabledSelf, ui.Q<Label>("login-problem").text), Is.EqualTo((true, "")));

        yield return Press(ui.Q("login-google"));
        dialog.SetResult(null);
        yield return null;
        yield return null;
        Assert.That((ui.Q("login-google").enabledSelf, ui.Q<Label>("login-problem").text), Is.EqualTo((true, "This did not work. Please try again later.")));

        yield return Press(ui.Q("login-google"));
        LogAssert.Expect(LogType.Exception, new Regex("from Java"));
        dialog.SetException(new Exception("from Java"));
        yield return null;
        yield return null;
        Assert.That(ui.Q("login-google").enabledSelf);

        yield return Press(ui.Q("login-google"));
        dialog.SetResult(Google);
        yield return null;
        yield return null;
        Assert.That(ui.Q<Label>("login-note").text, Is.EqualTo($"Connected with {Address}."));
        Assert.That(ui.Q("login-google").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        yield return Press(ui.Q("login-close"));
        Assert.That(ui.Q<Label>("settings-address").text, Is.EqualTo(Address));
    }

    private IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        yield return null;
        yield return null;
    }

    private bool Shown(string name) => ui.Q(name).ClassListContains("show");

    private static IEnumerator Seconds(float seconds)
    {
        for (float left = seconds; left > 0f; left -= Time.deltaTime) yield return null;
    }

    [UnityTest]
    public IEnumerator The_offer_comes_once_after_the_first_ranked_run_and_never_before_a_run()
    {
        WithPlayer();
        NoNetwork.TutorialDone();
        Leaderboard.Current = NoNetwork.Runs();
        yield return Load();
        yield return Press(ui.Q("endless"));
        yield return null;
        Simulation waiting = runner.Sim;
        yield return Press(ui.Q("play"));
        Assert.That(runner.Sim, Is.Not.SameAs(waiting), "the run starts at once");
        Assert.That((Shown("offer"), Shown("name-prompt")), Is.EqualTo((false, false)));

        yield return EndRun(runner);
        Assert.That(Shown("offer"), Is.False, "the score comes first");
        yield return Seconds(2.2f);
        Assert.That(Shown("offer"));
        Assert.That(ui.Q("offer").enabledSelf, Is.False, "a late tap must not answer it");
        yield return Seconds(0.8f);
        Assert.That(ui.Q<Label>("offer-player").text, Is.EqualTo("Rider-4821 #1001"));

        yield return Press(ui.Q("offer-name"));
        ui.Q<TextField>("name-field").value = "x";
        yield return Press(ui.Q("name-save"));
        Assert.That(ui.Q<Label>("name-problem").text, Is.EqualTo("Use 2 to 16 characters."));
        ui.Q<TextField>("name-field").value = "Rider";
        yield return Press(ui.Q("name-save"));
        Assert.That((Shown("name-prompt"), Shown("offer"), ui.Q<Label>("offer-player").text), Is.EqualTo((false, true, "Rider #1001")));

        yield return Press(ui.Q("offer-close"));
        Assert.That(Shown("offer"), Is.False);
        yield return Seconds(3f);
        Assert.That(Shown("offer"), Is.False, "asked only once");
        Assert.That(Start().Offered, "also after the next start of the app");
    }

    [UnityTest]
    public IEnumerator The_settings_change_to_an_existing_save_and_sign_out()
    {
        Task other = OtherDevice();
        while (!other.IsCompleted) yield return null;
        WithPlayer();
        QuestSave.FirstStart();
        yield return Load();
        yield return Press(ui.Q("settings-open"));
        Assert.That((ui.Q("sign-out").resolvedStyle.display, ui.Q("settings-login").resolvedStyle.display), Is.EqualTo((DisplayStyle.None, DisplayStyle.Flex)));
        yield return Press(ui.Q("settings-login"));
        ui.Q<TextField>("login-email").value = Address;
        ui.Q<TextField>("login-password").value = Password;
        yield return Press(ui.Q("login-submit"));
        Assert.That((Account.Current.SaveWaiting, ui.Q<Button>("login-submit").text), Is.EqualTo((true, "LOAD IT - TAP AGAIN")));
        ui.Q<TextField>("login-password").value = Password + "x";
        yield return null;
        Assert.That((Account.Current.SaveWaiting, ui.Q<Button>("login-submit").text), Is.EqualTo((false, "CONTINUE")), "another password, another question");
        ui.Q<TextField>("login-password").value = Password;
        yield return Press(ui.Q("login-submit"));
        yield return Press(ui.Q("login-submit"));
        yield return null;
        Assert.That(ui.Q<Label>("login-note").text, Is.EqualTo("Welcome back, Rider-4821!"));
        yield return Press(ui.Q("login-close"));
        Assert.That((ui.Q<Label>("settings-address").text, Account.Current.Player.tag), Is.EqualTo((Address, 1001)));
        Assert.That((ui.Q("sign-out").resolvedStyle.display, ui.Q("settings-login").resolvedStyle.display), Is.EqualTo((DisplayStyle.Flex, DisplayStyle.None)));
        yield return Press(ui.Q("settings-close"));
        yield return Press(ui.Q("endless"));
        Assert.That(Shown("mode"), "the save has the tutorial done");

        yield return Press(ui.Q("settings-open"));
        yield return Press(ui.Q("sign-out"));
        Assert.That(Account.Current.Email, Is.EqualTo(Address), "asks first");
        yield return Press(ui.Q("sign-out"));
        yield return null;
        yield return null;
        Assert.That((Account.Current.Email, Account.Current.Player), Is.EqualTo(("", (Player)null)));
        yield return Press(ui.Q("settings-close"));
        Assert.That(Shown("landing"));
        yield return Press(ui.Q("endless"));
        Assert.That(Shown("warning"), "a new player has the tutorial before them");
    }

    [UnityTest]
    public IEnumerator Looking_at_the_game_creates_no_account_and_skipping_the_tutorial_opens_ranked()
    {
        Installed();
        yield return Load();
        Assert.That(runner.Challenge?.Id, Is.EqualTo(Quests.Tutorial.Challenges[0].Id));
        yield return Press(ui.Q("pause"));
        yield return Press(ui.Q("abort"));
        yield return Press(ui.Q("abort"));
        yield return Press(ui.Q("settings-open"));
        Assert.That((ui.Q("change-name").enabledSelf, ui.Q("settings-login").resolvedStyle.display), Is.EqualTo((false, DisplayStyle.Flex)));
        yield return Press(ui.Q("settings-close"));
        yield return Press(ui.Q("endless"));
        Assert.That(calls, Is.Empty);

        yield return Press(ui.Q("warning-skip"));
        yield return Press(ui.Q("warning-skip"));
        Assert.That((accounts, Shown("mode"), runner.NextIsRanked), Is.EqualTo((1, true, true)));
        yield return Press(ui.Q("play"));
        Assert.That(calls.Count(call => call == "/v1/tickets"), Is.EqualTo(1), "for the run that has started");
    }

    [UnityTest]
    public IEnumerator The_settings_delete_the_account()
    {
        Account account = WithPlayer();
        NoNetwork.TutorialDone();
        yield return Load();
        yield return Press(ui.Q("settings-open"));
        yield return Press(ui.Q("delete-account"));
        Assert.That(ui.Q<Label>("login-note").text, Does.StartWith("This deletes your name").And.EndsWith("leaderboard."));
        Assert.That(ui.Q<Button>("login-submit").text, Is.EqualTo("DELETE FOR GOOD"));
        Assert.That((ui.Q("login-email").resolvedStyle.display, ui.Q("login-reset").resolvedStyle.display), Is.EqualTo((DisplayStyle.None, DisplayStyle.None)), "no login to ask for");
        yield return Press(ui.Q("login-close"));
        Assert.That(account.Uid, Is.EqualTo("uid-1"), "nothing has happened");

        yield return Press(ui.Q("settings-login"));
        Assert.That((ui.Q<Button>("login-submit").text, ui.Q("login-email").resolvedStyle.display), Is.EqualTo(("CONTINUE", DisplayStyle.Flex)));
        ui.Q<TextField>("login-email").value = Address;
        ui.Q<TextField>("login-password").value = Password;
        yield return Press(ui.Q("login-submit"));
        yield return Press(ui.Q("login-close"));

        yield return Press(ui.Q("delete-account"));
        Assert.That(ui.Q<Label>("login-note").text, Does.EndWith("To confirm, log in again."));
        Assert.That((ui.Q<TextField>("login-email").value, ui.Q<TextField>("login-password").value), Is.EqualTo((Address, "")));
        yield return Press(ui.Q("login-submit"));
        Assert.That((ui.Q<Label>("login-problem").text, account.Uid), Is.EqualTo(("Enter your address and a password.", "uid-1")));
        ui.Q<TextField>("login-password").value = Password;
        yield return Press(ui.Q("login-submit"));
        yield return null;
        Assert.That((ui.Q<Label>("login-note").text, ui.Q("login-submit").resolvedStyle.display), Is.EqualTo(("Everything is deleted. This device starts anew.", DisplayStyle.None)));
        yield return Press(ui.Q("login-close"));
        Assert.That((account.Uid, ui.Q("delete-account").resolvedStyle.display), Is.EqualTo(((string)null, DisplayStyle.None)), "nothing left to delete");
        yield return Press(ui.Q("settings-close"));
        Assert.That(Shown("landing"));
        yield return Press(ui.Q("endless"));
        Assert.That(Shown("warning"), "a new player has the tutorial before them");
    }

    [UnityTest]
    public IEnumerator Signing_out_in_a_paused_run_drops_the_run()
    {
        Account account = WithPlayer();
        NoNetwork.TutorialDone();
        Task<bool> connected = account.Connect();
        while (!connected.IsCompleted) yield return null;
        Task<Message> linked = account.LogIn(Address, Password);
        while (!linked.IsCompleted) yield return null;
        yield return Load();
        yield return Press(ui.Q("endless"));
        yield return Press(ui.Q("play"));
        yield return Press(ui.Q("pause"));
        yield return Press(ui.Q("pause-settings"));
        yield return Press(ui.Q("sign-out"));
        yield return Press(ui.Q("sign-out"));
        yield return null;
        yield return Press(ui.Q("settings-close"));
        Assert.That((Shown("pause-screen"), Shown("landing"), runner.Waiting), Is.EqualTo((false, true, true)));
        runner.StartRun();
        Assert.That(runner.Paused, Is.False, "nothing holds the next run");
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
        Time.captureDeltaTime = 0.1f; // the longest frame the game takes at once, so the fewest frames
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
