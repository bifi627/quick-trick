using System.Collections;
using System.Collections.Generic;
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
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>The menu pages, the settings, the pause and the way back, against a stand-in for our server.</summary>
public sealed class MenuTests
{
    private bool online;
    private string serversDay, week; // week: the earlier days as the server answers them, and the streak
    private Task ticketWait; // holds the answers with a ticket back
    private int tickets, wonToday; // wonToday: medals, once a daily run was uploaded
    private int thirdMark;
    private string kind, firstMarks;
    private bool refuseRuns;
    private string uploaded; // the body of the last upload
    private int soundBefore, vibrationBefore;
    private Keyboard keyboard;
    private Touchscreen touchscreen;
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
        tickets = wonToday = 0;
        ticketWait = Task.CompletedTask;
        thirdMark = 100;
        (kind, firstMarks) = (DailyChallenge.CoinHunt, "40,70");
        serversDay = week = null;
        refuseRuns = false;
        uploaded = null;
        soundBefore = PlayerPrefs.GetInt("sound", 1);
        vibrationBefore = PlayerPrefs.GetInt("vibration", 1);
        File.Delete(LogFile);
        File.Delete(AccountFile);
        RunLog.FilePath = LogFile;
        Leaderboard.Current = NoNetwork.Runs();
        Account.Current = new Account(AccountFile, Answer);
        Account.Current.SetOffered();
        LogAssert.ignoreFailingMessages = true;
    }

    [TearDown]
    public void TearDown()
    {
        Time.captureDeltaTime = 0f;
        Texts.Language = "en";
        NoNetwork.TutorialDone();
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
        if (touchscreen != null) InputSystem.RemoveDevice(touchscreen);
        touchscreen = null;
        if (savedSettings == null) return;
        InputSettings copy = InputSystem.settings;
        InputSystem.settings = savedSettings;
        savedSettings = null;
        Object.Destroy(copy);
    }

    private async Task<(long, string)> Answer(string method, string url, string contentType, string body, string token, string replaced)
    {
        if (online && url.EndsWith("/v1/tickets")) await ticketWait;
        return await AnswerNow(url, body);
    }

    private Task<(long, string)> AnswerNow(string url, string body)
    {
        if (!online) return Task.FromResult((0L, (string)null));
        string answer = "{\"name\":\"Rider-4821\",\"tag\":1000,\"balance\":1234}";
        if (url.Contains("googleapis.com")) answer = "{\"idToken\":\"id\",\"refreshToken\":\"refresh\",\"expiresIn\":\"36000000\"}";
        else if (url.EndsWith("/v1/tickets"))
            answer = $"{{\"ticketId\":\"t{++tickets}\",\"board\":\"test\",\"mode\":\"endless\",\"seed\":7,\"rulesVersion\":{GameConfig.RulesVersion}}}";
        else if (url.Contains("/v1/runs/"))
        {
            uploaded = body;
            if (refuseRuns) return Task.FromResult((422L, "{}"));
            answer = "{\"score\":1,\"ranked\":false,\"balance\":1291}";
            if (body.Contains("\"day\"")) wonToday = 2;
        }
        else if (url.EndsWith("/v1/daily")) // seed 54: Ride gets to the finish with 93 coins
            answer = $"{{\"day\":\"{serversDay ?? System.DateTime.UtcNow.ToString("yyyy-MM-dd")}\",{week}\"challengeId\":\"{kind}\",\"seed\":54,\"marks\":[{firstMarks},{thirdMark}],\"rulesVersion\":{GameConfig.RulesVersion},"
                + $"\"best\":{(wonToday == 0 ? "null" : "93")},\"medals\":{wonToday},\"total\":{37 + wonToday}}}";
        else if (url.Contains("/v1/boards/"))
            answer = "{\"me\":{\"place\":2,\"run\":\"x\"},\"rows\":[{\"place\":1,\"name\":\"A\",\"tag\":1001,\"score\":900},{\"place\":2,\"name\":\"B\",\"tag\":1002,\"score\":800}]}";
        return Task.FromResult((200L, answer));
    }

    [UnityTest]
    public IEnumerator The_pages_lead_into_a_run_and_home_and_the_back_gesture_lead_back()
    {
        yield return Load();
        ShortCountdown();
        Assert.That(Shown("landing") && !Shown("mode"));
        Assert.That((Displayed("settings-open"), Displayed("board-open"), Displayed("hud")), Is.EqualTo((true, false, false)));

        yield return Press("endless");
        Assert.That(!Shown("landing") && Shown("mode"));
        Assert.That(Displayed("board-open"));
        yield return Back();
        Assert.That(Shown("landing") && !Shown("mode"), "back from the mode page");
        yield return Press("endless");
        yield return Press("mode-back");
        Assert.That(Shown("landing") && !Shown("mode"), "the back button does the same");

        yield return Press("endless");
        yield return Press("settings-open");
        yield return Press("change-name");
        Assert.That(Shown("name-prompt") && Shown("settings"));
        Assert.That((Seen("name-prompt"), Seen("settings"), Seen("mode")), Is.EqualTo((true, false, false)), "nothing shows behind it");
        yield return Back();
        Assert.That(!Shown("name-prompt") && Shown("settings"), "back from the name");
        Assert.That((Seen("settings"), Seen("mode")), Is.EqualTo((true, false)));
        yield return Back();
        Assert.That(!Shown("settings") && Shown("mode"), "back from the settings");
        Assert.That(Seen("mode") && Seen("corner"));
        yield return Press("board-open");
        Assert.That((Shown("board"), Seen("mode")), Is.EqualTo((true, false)));
        yield return Back();
        Assert.That(!Shown("board") && Shown("mode"), "back from the list");

        yield return Press("play");
        Assert.That(!Shown("mode") && Displayed("hud") && !Displayed("corner"));
        Simulation run = runner.Sim;
        yield return Back();
        Assert.That((runner.Sim, runner.Waiting), Is.EqualTo((run, false)), "the run is still there");
        Assert.That(Shown("pause-screen") && runner.Paused, "back pauses it");
        yield return Back();
        yield return Countdown(1f);
        yield return Quickly(() => runner.Sim.State == RiderState.Over);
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
        yield return Quickly(() => runner.CanRestart);
        yield return Back();
        Assert.That(Shown("mode"), "back from the end screen");
    }

    [UnityTest]
    public IEnumerator The_buttons_without_a_word_show_their_icon()
    {
        yield return Load();
        foreach (var (buttons, icon) in new[]
        {
            ("play resume daily-play", "Play"), ("retry", "Retry"), ("home", "Home"), ("share", "Share"), ("pause", "Pause"), ("board-open", "Pedestal"),
            ("settings-open pause-settings", "Cog"), ("settings-close board-close mode-back daily-back quests-back warning-back", "Back"),
        })
            foreach (string button in buttons.Split(' '))
            {
                for (VisualElement part = ui.Q(button); part != null; part = part.parent) part.style.display = DisplayStyle.Flex; // most of them are on hidden pages
                yield return null;
                Assert.That(Look(button), Is.EqualTo($"[{icon}]"), button);
            }
        yield return Press("endless");
        yield return Press("settings-open");
        string sound = Look("sound"), vibration = Look("vibration");
        yield return Press("sound");
        yield return Press("vibration");
        var other = new System.Func<string, string>(icon => icon.Contains("Off") ? icon.Replace("Off", "") : icon.Replace("]", "Off]"));
        Assert.That((Look("sound"), Look("vibration")), Is.EqualTo((other(sound), other(vibration))));
    }

    [UnityTest]
    public IEnumerator Everything_that_can_end_a_run_has_a_picture()
    {
        yield return Load();
        ObjectType[] obstacles = System.Enum.GetValues(typeof(ObjectType)).Cast<ObjectType>().Where(type => type != ObjectType.Coin).ToArray();
        foreach (ObjectType type in obstacles) ui.Add(Hud.Icon(type.ToString()));
        yield return null;
        yield return null;
        Assert.That(ui.Children().Skip(ui.childCount - obstacles.Length).Select(Look), Is.EqualTo(obstacles.Select(type => $"[{type}]")));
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
    public IEnumerator The_camera_stays_close_on_the_menu_pages_and_moves_only_between_them_and_a_run()
    {
        yield return Load();
        ShortCountdown();
        Transform rider = GameObject.Find("Rider").transform, head = rider.GetComponentsInChildren<Transform>().Single(t => t.name == "Head");
        var end = new WaitForEndOfFrame(); // after the camera has moved
        float Distance() => Vector3.Distance(Camera.main.transform.position, rider.position);
        float Facing() => Vector3.Dot(head.forward, Vector3.back); // where the eyes look: 1 is the camera, -1 the track
        yield return end;
        float close = Distance();
        Assert.That(Facing(), Is.GreaterThan(0.9f), "looks at the player on the landing page");

        yield return Press("endless");
        yield return end;
        Assert.That(Facing(), Is.GreaterThan(0f), "turns, and does not jump");
        yield return new WaitForSecondsRealtime(1f);
        yield return end;
        Assert.That(Facing(), Is.LessThan(-0.5f), "faces the track on the mode page");
        Assert.That(Distance(), Is.EqualTo(close).Within(0.01f), "the camera stays");
        yield return Back();
        yield return new WaitForSecondsRealtime(1f);
        Assert.That(Facing(), Is.GreaterThan(0.9f), "back turns the rider back");
        yield return Press("endless");
        yield return new WaitForSecondsRealtime(1f);

        yield return Press("play");
        yield return end;
        Assert.That(runner.Paused, Is.False, "the run starts at once");
        Assert.That(Distance(), Is.LessThan(close + 1.5f), "and the camera begins where it was");
        yield return Press("pause");
        ulong still = runner.Sim.StateHash();
        yield return new WaitForSecondsRealtime(1.2f);
        yield return end;
        float far = Distance();
        Assert.That(far, Is.GreaterThan(close + 3f), "a pause during the move does not hold the camera");
        Assert.That(runner.Sim.StateHash(), Is.EqualTo(still), "but it holds the run");
        yield return Press("resume");
        yield return Countdown(1f);

        yield return Quickly(() => runner.CanRestart);
        yield return null;
        yield return Press("retry");
        yield return end;
        Assert.That(runner.Paused, Is.False);
        Assert.That(Distance(), Is.EqualTo(far).Within(0.5f), "retry starts in the run's view");

        yield return Quickly(() => runner.CanRestart);
        yield return null;
        yield return Press("home");
        yield return end;
        Assert.That(Distance(), Is.GreaterThan(close + 3f), "home begins in the run's view");
        Assert.That(Facing(), Is.LessThan(0f));
        yield return new WaitForSecondsRealtime(1.2f);
        yield return end;
        Assert.That(Distance(), Is.EqualTo(close).Within(0.01f), "and ends close to the rider");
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
            yield return Quickly(() => runner.CanRestart);
            yield return null;
            Assert.That(uploaded, Is.Not.Null, "the server gets it");
            Assert.That(Uploaded().Setup.TicketId, Is.Empty);
            Assert.That((Look("rank"), Look("place")), Is.EqualTo(("Practice: not ranked", "[Pedestal] #2 [Up] #1  -100")));
            Assert.That((runner.Record.Coins > 0, Look("earned")), Is.EqualTo((true, "")), "the coins of a practice run are not kept");
            Assert.That(ui.Q<Label>("next-run").text, Is.EqualTo("Practice: not ranked"));
            Assert.That(Look("why"), Is.EqualTo($"[HeartBreak] [{runner.Record.EndedBy}]"), "nobody steers and nobody jumps for a trick: it ends at an obstacle");
            if (run == 0) yield return Press("retry");
        }
        Assert.That(tickets, Is.Zero);
        yield return Press("home");
        Assert.That(Chosen, Is.EqualTo("practice"));
        yield return Press("ranked");
        yield return Press("play");
        Assert.That(runner.Record.Seed, Is.EqualTo(7), "the ticket's track");
    }

    [UnityTest]
    public IEnumerator Touches_during_a_pause_and_the_countdown_reach_neither_the_run_nor_its_replay()
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");

        // A swipe that starts on the pause button. The finger stays down, so on the ground it would wait for the next ramp.
        Vector2 button = At(ui.Q("pause"));
        yield return Touch(1, TouchPhase.Began, button);
        yield return Touch(1, TouchPhase.Moved, button - At(0f, 0.2f));
        yield return null;
        yield return Touch(1, TouchPhase.Ended, button - At(0f, 0.2f));

        yield return Touch(2, TouchPhase.Began, At(0.5f, 0.1f)); // the thumb, which stays down through the pause
        yield return Touch(2, TouchPhase.Moved, At(0.52f, 0.1f));
        for (int i = 0; i < 20; i++) yield return null; // until the board has followed
        yield return Press("pause");
        Assert.That(Shown("pause-screen") && runner.Paused);
        ulong still = runner.Sim.StateHash();
        yield return Touch(2, TouchPhase.Moved, At(0.9f, 0.1f));
        yield return Touch(3, TouchPhase.Began, At(0.5f, 0.6f)); // a whole swipe
        yield return Touch(3, TouchPhase.Moved, At(0.5f, 0.8f));
        yield return Touch(3, TouchPhase.Ended, At(0.5f, 0.8f));
        yield return Press("pause-settings");
        yield return Back();
        Assert.That(Shown("pause-screen") && !Shown("settings"), "back from the settings");

        yield return Press("resume");
        yield return Touch(2, TouchPhase.Moved, At(0.1f, 0.1f));
        yield return Touch(4, TouchPhase.Began, At(0.5f, 0.6f)); // a swipe that is held until the run goes on
        yield return Touch(4, TouchPhase.Moved, At(0.5f, 0.8f));
        SendToBackground();
        yield return null;
        Assert.That(ui.Q("resume").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the background ends the countdown");
        yield return Press("resume");
        Assert.That(runner.Sim.StateHash(), Is.EqualTo(still));
        yield return Countdown();

        double x = runner.Sim.X;
        yield return null;
        yield return null;
        Assert.That(runner.Sim.X, Is.EqualTo(x).Within(0.001), "the thumb is still, wherever it went meanwhile");
        yield return Touch(2, TouchPhase.Moved, At(0.14f, 0.1f));
        yield return null;
        Assert.That(runner.Sim.X, Is.GreaterThan(x + 0.01), "and steers on from there");
        yield return Touch(4, TouchPhase.Ended, At(0.5f, 0.8f));
        yield return Touch(2, TouchPhase.Ended, At(0.14f, 0.1f));

        while (!runner.CanRestart) yield return null;
        Replay replay = Uploaded();
        Assert.That(replay.Setup.TicketId, Is.EqualTo("t1"));
        var (end, record) = replay.Play();
        Assert.That((end.StateHash(), replay.EndHash), Is.EqualTo((runner.Sim.StateHash(), runner.Sim.StateHash())));
        Assert.That(record.Score, Is.EqualTo(runner.Record.Score));
        // The pause lifts the thumb and both held fingers go down anew after it. Nothing of the button's finger, no swipe and no trick.
        Assert.That(replay.Inputs.Select(i => (i.Kind, i.Steers)), Is.EquivalentTo(new[]
        {
            (InputKind.FingerDown, true), (InputKind.FingerUp, true),
            (InputKind.FingerDown, true), (InputKind.FingerDown, false), (InputKind.SwipeStart, false),
            (InputKind.FingerUp, false), (InputKind.FingerUp, true),
        }));
    }

    [UnityTest]
    public IEnumerator Abort_asks_once_drops_the_run_and_the_next_one_has_its_own_ticket()
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        for (int i = 0; i < 10; i++) yield return null;
        SendToBackground();
        yield return null;
        Assert.That(Shown("pause-screen") && runner.Paused && AudioListener.pause);
        yield return Press("abort");
        Assert.That(Shown("pause-screen") && !runner.Waiting, "asks first");
        yield return Back();
        yield return Back();
        Assert.That(ui.Q<Button>("abort").text, Is.EqualTo("ABORT RUN"), "asks again after a countdown that back stopped");
        yield return Press("abort");
        yield return Press("abort");
        Assert.That(Shown("mode") && !Shown("pause-screen") && runner.Waiting && !AudioListener.pause);
        Assert.That((RunLog.Runs.Count, uploaded), Is.EqualTo((0, (string)null)));

        yield return Press("play");
        Assert.That(runner.Paused, Is.False);
        yield return Quickly(() => runner.CanRestart);
        Assert.That(Uploaded().Setup.TicketId, Is.EqualTo("t2"), "the first ticket went with the dropped run");
        Assert.That(RunLog.Runs.Count, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator Abort_names_the_coins_that_are_lost_only_in_a_run_that_earns_them()
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        Assert.That(runner.Record.Coins, Is.Zero);
        yield return Aborts("RUN IS LOST - TAP AGAIN", "no coins yet");
        yield return Press("play");
        yield return Quickly(() => runner.Record.Coins > 0);
        yield return Aborts(runner.Record.Coins == 1 ? "RUN AND 1 COIN LOST - TAP AGAIN" : $"RUN AND {runner.Record.Coins} COINS LOST - TAP AGAIN", "ranked");

        yield return Press("practice");
        yield return Press("play");
        runner.Record.Coins = 5;
        yield return Aborts("RUN IS LOST - TAP AGAIN", "practice");
        yield return Press("ranked");
        yield return Press("mode-back");
        yield return Press("daily");
        yield return Press("daily-play");
        runner.Record.Coins = 5;
        yield return Aborts("RUN IS LOST - TAP AGAIN", "daily");
        yield return Press("daily-back");
        yield return Press("quests");
        yield return Press("challenge-steer");
        runner.Record.Coins = 5;
        yield return Aborts("RUN IS LOST - TAP AGAIN", "quest");

        IEnumerator Aborts(string question, string why)
        {
            yield return Press("pause");
            yield return Press("abort");
            Assert.That(ui.Q<Button>("abort").text, Is.EqualTo(question), why);
            yield return Press("abort");
            Assert.That(runner.Waiting, why);
        }
    }

    [UnityTest]
    public IEnumerator The_menu_shows_the_balance_also_without_a_connection()
    {
        online = false;
        yield return Load();
        Assert.That(Displayed("balance"), Is.False, "not known yet");
        online = true;
        yield return Account.Current.Connect();
        yield return null;
        yield return null;
        Assert.That(Look("balance"), Is.EqualTo("[Plate] [Coin] 1234"));

        online = false;
        Account.Current = new Account(AccountFile, Answer); // a start of the app
        yield return Load();
        Assert.That((Look("balance"), Account.Current.Player), Is.EqualTo(("[Plate] [Coin] 1234", (Player)null)));
        yield return Press("endless");
        Assert.That(Displayed("balance"));
        yield return Press("mode-back");
        yield return Press("quests");
        Assert.That(Displayed("balance"), Is.False, "the title is there");
    }

    [UnityTest]
    public IEnumerator The_end_screen_shows_the_coins_of_a_ranked_run_as_waiting_until_the_server_has_it([Values] bool refused)
    {
        refuseRuns = refused;
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        online = false;
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        string coins = $"[Coin] +{runner.Record.Coins}";
        Assert.That(runner.Record.Coins, Is.Positive);
        Assert.That((Look("earned"), ui.Q("earned").ClassListContains("waits"), Look("balance")), Is.EqualTo((coins, true, "[Plate] [Coin] 1234")));

        online = true;
        yield return Leaderboard.Current.Sync(); // as every 30 seconds
        yield return null;
        yield return null;
        if (refused)
        {
            Assert.That((Look("earned"), Look("balance")), Is.EqualTo(("", "[Plate] [Coin] 1234")));
            yield break;
        }
        Assert.That((Look("earned"), ui.Q("earned").ClassListContains("waits"), Look("balance")), Is.EqualTo((coins, false, "[Plate] [Coin] 1234")), "they have to get there first");
        yield return CoinsFlyToTheSign();
    }

    [UnityTest]
    public IEnumerator The_sign_counts_the_coins_of_a_run_also_if_the_server_answers_at_once()
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        yield return Quickly(() => runner.Sim.State == RiderState.Over);
        ui.Q("settings").AddToClassList("show");
        for (int i = 0; i < 60; i++) yield return null;
        Assert.That(FlyingCoins(), Is.Empty, "nobody would see them behind the settings");
        ui.Q("settings").RemoveFromClassList("show");
        yield return CoinsFlyToTheSign();

        yield return Quickly(() => runner.CanRestart);
        yield return Press("home");
        Assert.That(Look("balance"), Is.EqualTo("[Plate] [Coin] 1291"));
    }

    [UnityTest]
    public IEnumerator Who_leaves_the_end_screen_while_coins_fly_sees_the_whole_balance()
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        yield return Quickly(() => runner.Sim.State == RiderState.Over);
        while (!FlyingCoins().Any()) yield return null;
        GameObject.FindAnyObjectByType<MenuPages>().Home();
        yield return null;
        yield return null;
        Assert.That(Look("balance"), Is.EqualTo("[Plate] [Coin] 1291"));
    }

    private IEnumerable<VisualElement> FlyingCoins() => ui.Query(className: "flying-coin").ToList().Where(coin => coin.resolvedStyle.display == DisplayStyle.Flex);

    /// <summary>From the coins of the run to the sign, whose number goes up from 1234 to 1291 as they arrive.</summary>
    private IEnumerator CoinsFlyToTheSign()
    {
        VisualElement sign = ui.Q("balance"), end = sign.Q(className: "coin"), start = ui.Q("earned")[0];
        int last = 1234, most = 0, steps = 0;
        bool bumped = false, flew = false;
        Vector2? first = null;
        Vector2 latest = default;
        float began = Time.time; // stands still for a moment after the last crash
        while (last < 1291 || FlyingCoins().Any())
        {
            Assert.That(Time.time - began, Is.LessThan(2f));
            int shown = int.Parse(ui.Q<Label>("balance-text").text);
            Assert.That(shown, Is.InRange(last, 1291));
            if (shown > last) { steps++; Assert.That(flew, "no coin has arrived yet"); }
            last = shown;
            VisualElement[] flying = FlyingCoins().ToArray();
            flew |= flying.Length > 0;
            most = Mathf.Max(most, flying.Length);
            if (flying.Length > 0 && !float.IsNaN(flying[^1].worldBound.x))
            {
                first ??= flying[0].worldBound.center;
                latest = flying[^1].worldBound.center;
            }
            bumped |= sign.ClassListContains("bump");
            yield return null;
        }
        Assert.That((most > 1, steps > 2, bumped), Is.EqualTo((runner.Record.Coins > 1, true, true)));
        Assert.That(Vector2.Distance(first.Value, start.worldBound.center), Is.LessThan(60f), "it starts at the coins of the run");
        Assert.That(Vector2.Distance(latest, end.worldBound.center), Is.LessThan(250f), "a frame before it arrives");
        yield return null;
        yield return null;
        Assert.That((Look("balance"), sign.Query(className: "flying-coin").ToList().Count), Is.EqualTo(("[Plate] [Coin] 1291", 0)));
    }

    [UnityTest]
    public IEnumerator The_background_leaves_a_run_alone_that_the_test_menu_holds()
    {
        yield return Load();
        SendToBackground();
        yield return null;
        Assert.That(Shown("pause-screen"), Is.False, "no run, no pause");
        yield return Press("play");
        yield return Press("speed-open");
        SendToBackground();
        yield return null;
        Assert.That((Shown("pause-screen"), runner.Paused), Is.EqualTo((false, true)));
        yield return Press("speed-close");
        Assert.That(runner.Paused, Is.False);
    }

    [UnityTest]
    public IEnumerator A_challenge_has_its_own_rules_leaves_no_trace_and_is_played_again_when_not_met()
    {
        yield return Load();
        yield return Press("quests");
        Assert.That(Shown("quests-page") && !Shown("landing") && !Displayed("board-open"));
        yield return Back();
        Assert.That(Shown("landing") && !Shown("quests-page"), "back from the Quests page");
        yield return Press("quests");
        yield return Press("challenge-steer");
        Assert.That((Shown("quests-page"), Displayed("hud"), runner.Waiting), Is.EqualTo((false, true, false)));
        Assert.That(Look("goals"), Is.EqualTo("[Coin] 0 / 20"));
        yield return Steer(0.3f); // the first line of coins is at 0.3 and the second is not

        Simulation run = runner.Sim;
        ((List<TrackObject>)run.Objects).Add(new TrackObject(ObjectType.Rock, 0.3, 100, 0.085)); // the challenge itself has nothing to hit
        while (runner.Record.Crashes == 0) yield return null;
        yield return null;
        Assert.That(run.Hearts, Is.EqualTo(runner.Config.Hearts), "costs no heart");
        Assert.That(Look("goals"), Is.EqualTo("[Coin] 5 / 20"));
        Assert.That(new[] { Trick.Grab, Trick.SpinLeft, Trick.SpinRight, Trick.Flip }.Any(run.Allows), Is.False);
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That(run.Distance, Is.InRange(460, 461), "ends at the finish line");
        Assert.That(run.Completed, Is.False);
        Assert.That((Look("outcome"), Look("why"), Look("missing")), Is.EqualTo(("", "", $"[Coin] {run.GoalCounts[0]} / 20")), "not the rock");
        Assert.That(Displayed("final-score") || Displayed("stats") || Displayed("share") || Displayed("rank") || Displayed("board-open"), Is.False);
        Assert.That(run.Score, Is.GreaterThan(400));
        Assert.That((RunLog.Runs.Count, RunLog.Best, uploaded), Is.EqualTo((0, 0, (string)null)));

        Assert.That(Look("retry"), Is.EqualTo("[Retry]"));
        yield return Press("retry");
        Assert.That(runner.Sim, Is.Not.SameAs(run));
        Assert.That((runner.Challenge?.Id, runner.Waiting, Shown("over")), Is.EqualTo(("steer", false, false)));
        Assert.That((runner.Sim.Speed, runner.Sim.Allows(Trick.Grab)), Is.EqualTo((20d, false)), "with its rules again");

        // Endless afterwards is as ever: the run gets a ticket and counts.
        Assert.That(tickets, Is.Zero, "a quest run asks for none");
        yield return Press("pause");
        yield return Press("abort");
        yield return Press("abort");
        Assert.That(Shown("quests-page") && runner.Waiting, "abort leads to the page the challenge came from");
        yield return Back();
        yield return Press("endless");
        yield return Press("play");
        Assert.That((runner.Challenge, runner.Record.Seed, Displayed("goals")), Is.EqualTo(((Challenge)null, 7u, false)));
        Assert.That(FinishShown(), Is.False, "endless has no finish line");
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That(Look("outcome"), Is.EqualTo("[Trophy]"), "a quest run was not one");
        Assert.That((Look("retry"), Displayed("final-score"), RunLog.Runs.Count), Is.EqualTo(("[Retry]", true, 1)));
        Assert.That(Uploaded().Setup.TicketId, Is.EqualTo("t1"));
    }

    [UnityTest]
    public IEnumerator A_new_player_starts_in_the_tutorial_once_and_continue_leads_from_challenge_to_challenge_and_on_to_endless()
    {
        NoNetwork.NewPlayer();
        yield return Load();
        Assert.That((runner.Challenge?.Id, runner.Waiting, Shown("landing"), Displayed("hud")), Is.EqualTo(("steer", false, false, true)));
        Assert.That(Displayed("hearts"), Is.False, "it costs none");
        yield return Steer(0.3f);
        Ride(until: () => runner.Sim.GoalCounts[0] == 19);
        yield return null;
        Assert.That(Look("goals"), Is.EqualTo("[Coin] 19 / 20"));
        Ride(until: () => runner.Sim.GoalCounts[0] == 20);
        yield return null;
        Assert.That(Look("goals"), Is.EqualTo("Get to the finish!"));
        Ride(until: () => runner.Sim.Distance >= 400);
        yield return null;
        Assert.That(GameObject.Find("Finish").transform.position.z, Is.EqualTo(460f), "the line is where the run ends");
        Assert.That(FinishShown());
        yield return RideToTheEnd();
        Assert.That((runner.Sim.Completed, Look("outcome"), Look("why"), Look("missing"), Look("retry")), Is.EqualTo((true, "[Check]", "Steer", "", "[Play]")));
        Assert.That(Displayed("quest-done"), Is.False, "the tutorial goes on");
        yield return Press("retry");
        Assert.That((runner.Challenge?.Id, runner.Waiting, Shown("over")), Is.EqualTo(("obstacles", false, false)));
        Assert.That((RunLog.Runs.Count, uploaded), Is.EqualTo((0, (string)null)));

        yield return Abort();
        Assert.That(Shown("landing") && runner.Waiting, "the first start is left for the landing page");
        Assert.That(ui.Q<Label>("quests-note").text, Is.EqualTo("Tutorial 1 / 6"));
        yield return Load();
        Assert.That(Shown("landing") && runner.Waiting, "the app was closed: it does not start by itself again, although it is unfinished");
        yield return Press("quests");
        Assert.That(Look("quest-tutorial"), Is.EqualTo("Tutorial 1 / 6"));
        Assert.That(Buttons(), Is.EqualTo(new[]
        {
            ("Steer [Check]", true), ("Obstacles", true), ("Ramp [Lock]", false), ("Grab [Lock]", false), ("Spin [Lock]", false), ("Flip [Lock]", false),
            ("Combo [Lock]", false), ("Multiplier [Lock]", false), ("Real run [Lock]", false),
        }));
        Assert.That(Look("quest-combos"), Is.EqualTo("Combos 0 / 3 [Lock]"));
        runner.StartChallenge("grab");
        yield return Press("challenge-ramp");
        Assert.That(runner.Waiting, "a locked challenge does not start");

        yield return Press("challenge-obstacles");
        yield return Abort();
        Assert.That(Shown("quests-page"), "back to the page it was started from");
        yield return Press("challenge-obstacles");
        foreach (string next in new[] { "ramp", "grab", "spin", "flip" })
        {
            yield return RideToTheEnd();
            yield return Press("retry");
            Assert.That(runner.Challenge?.Id, Is.EqualTo(next));
        }
        yield return RideToTheEnd();
        Assert.That(Displayed("quest-done"));
        yield return Press("retry");
        Assert.That(Shown("mode") && runner.Waiting && !Shown("over"), "on to endless");
        yield return Press("play");
        Assert.That(Displayed("hearts"), "a run that costs hearts shows them");

        yield return Load();
        Assert.That(Shown("landing") && runner.Waiting);
        yield return Press("endless");
        Assert.That(Shown("mode"), "without a warning");
        yield return Back();
        yield return Press("quests");
        Assert.That(Look("quest-tutorial"), Is.EqualTo("Tutorial 6 / 6 [Check]"));
        Assert.That(ui.Q("skip-tutorial"), Is.Null, "there is nothing left to skip");
        yield return Press("challenge-flip"); // the last one, which finished it
        yield return RideToTheEnd();
        Assert.That(Displayed("quest-done"), Is.False, "that is news only once");
        yield return Press("retry");
        Assert.That(Shown("quests-page") && runner.Waiting);
    }

    [UnityTest]
    public IEnumerator Endless_warns_until_the_tutorial_is_finished_or_skipped()
    {
        NoNetwork.NewPlayer();
        QuestSave.FirstStart(); // an earlier start, left at once
        yield return Load();
        yield return Press("endless");
        Assert.That((Shown("warning"), Shown("mode"), Shown("landing")), Is.EqualTo((true, false, false)));
        Assert.That(ui.Q<Button>("warning-play").text, Is.EqualTo("PLAY TUTORIAL"));
        yield return Press("warning-skip");
        Assert.That(Shown("warning"), "asks first");
        yield return Back();
        Assert.That(Shown("landing") && !Shown("warning"), "back from the warning");
        yield return Press("endless");
        Assert.That(ui.Q<Button>("warning-skip").text, Is.EqualTo("SKIP TUTORIAL"), "asks again");

        yield return Press("warning-play");
        Assert.That((runner.Challenge?.Id, Shown("warning")), Is.EqualTo(("steer", false)));
        yield return RideToTheEnd();
        yield return Press("home");
        Assert.That(Shown("landing"));
        yield return Press("endless");
        Assert.That(ui.Q<Button>("warning-play").text, Is.EqualTo("CONTINUE TUTORIAL"));
        yield return Press("warning-play");
        Assert.That(runner.Challenge?.Id, Is.EqualTo("obstacles"), "the next open one");
        yield return Abort();

        yield return Press("endless");
        yield return Press("warning-skip");
        yield return Press("warning-skip");
        Assert.That(Shown("mode") && !Shown("warning"));
        yield return Load();
        Assert.That(ui.Q<Label>("quests-note").text, Is.EqualTo("Combos 0 / 3"), "the next quest is the current one");
        yield return Press("endless");
        Assert.That(Shown("mode"), "no warning after that");
        yield return Press("play");
        Assert.That((runner.Challenge, runner.Waiting), Is.EqualTo(((Challenge)null, false)));
    }

    [UnityTest]
    public IEnumerator An_open_tutorial_is_skipped_on_the_Quests_page_after_a_second_tap()
    {
        NoNetwork.NewPlayer();
        QuestSave.FirstStart();
        QuestSave.Complete("steer");
        yield return Load();
        yield return Press("quests");
        yield return Press("skip-tutorial");
        Assert.That(QuestSave.Load().State(Quests.Tutorial), Is.EqualTo(ProgressState.Open), "asks first");
        yield return Press("skip-tutorial");
        Assert.That(Look("quest-tutorial"), Is.EqualTo("Tutorial 1 / 6 [Skipped]"));
        Assert.That(Buttons(), Is.EqualTo(new[] { ("Steer [Check]", true), ("Obstacles", true), ("Ramp", true), ("Grab", true), ("Spin", true), ("Flip", true),
            ("Combo", true), ("Multiplier [Lock]", false), ("Real run [Lock]", false) }));
        Assert.That(ui.Q("skip-combos"), Is.Null, "an ordinary quest has no skip");
        yield return Press("challenge-grab");
        Assert.That(runner.Challenge?.Id, Is.EqualTo("grab"));
    }

    [UnityTest]
    public IEnumerator The_daily_challenge_is_loaded_ridden_offline_and_its_medals_come_with_the_connection()
    {
        yield return Load();
        Assert.That(Look("daily"), Is.EqualTo("DAILY CHALLENGE Coin Hunt [Medal] [Medal] [Medal]"));
        Assert.That(Medals("daily"), Is.EqualTo(", , "));
        yield return Press("daily");
        Assert.That((Shown("daily-page"), Shown("landing"), Displayed("board-open")), Is.EqualTo((true, false, false)));
        Assert.That(Look("daily-page"), Is.EqualTo($"DAILY CHALLENGE [Back] [Medal] 37 {Look("daily-week")} Coin Hunt [Medal] [Coin] 40 [Medal] [Coin] 70 [Medal] [Coin] 100 [Play]"));
        yield return Press("daily-back");
        Assert.That(Shown("landing"));
        yield return Press("daily");
        yield return Back();
        Assert.That(Shown("landing"));

        online = false;
        yield return Press("daily");
        yield return Press("daily-play");
        Assert.That((runner.Daily?.challengeId, runner.Counts, runner.Record.Seed, Displayed("hud")), Is.EqualTo(("coin-hunt", false, 54u, true)));
        Assert.That(Look("goals"), Is.EqualTo("[Medal] [Medal] [Medal] [Coin] 0 / 40"));
        Ride(until: () => runner.Sim.GoalCounts[0] >= 40);
        yield return null;
        yield return null; // this goes on before the frame has drawn the HUD
        Assert.That((Medals("goal-rows"), Shown("medal-pop"), Medals("medal-pop")), Is.EqualTo(("won, , ", true, "won, , ")));
        Assert.That(Look("goals"), Does.EndWith(" / 70"));
        yield return RideToTheEnd();
        Assert.That(FinishShown());
        Assert.That((ui.Q<Label>("over-title").text, ui.Q<Label>("final-score").text), Is.EqualTo(("Coin Hunt", "93")));
        Assert.That(new[] { "gap", "place", "no-rank", "stats", "next", "share", "board-open", "why" }.Where(name => Look(name) != ""), Is.Empty);
        Assert.That((RunLog.Runs.Count, uploaded), Is.EqualTo((0, (string)null)));
        Assert.That((Look("over-marks"), Medals("over-marks")), Is.EqualTo(("[Medal] [Coin] 40 [Medal] [Coin] 70 [Medal] [Coin] 100 -7", "waits, waits, ")));
        Assert.That(Look("rank"), Is.EqualTo("Your new medals come with the connection"));
        Leaderboard before = Leaderboard.Current;
        Leaderboard.Current = new Leaderboard(Path.Combine(Application.temporaryCachePath, "none"), "test"); // after midnight, with the run sent
        yield return null;
        yield return null;
        Assert.That((Look("rank"), Medals("over-marks")), Is.EqualTo(("Your run is stored", "waits, waits, ")), "nothing about the new day");
        Leaderboard.Current = before;
        yield return Press("retry");
        Assert.That((runner.Daily?.challengeId, runner.Record.Seed, runner.Sim.Distance < 5), Is.EqualTo(("coin-hunt", 54u, true)), "the same track again");
        yield return Abort();
        Assert.That(Shown("daily-page"), "where the run was started");
        Assert.That(Medals("daily-marks"), Is.EqualTo("waits, waits, "));
        Assert.That((ui.Q<Label>("daily-total").text, Look("daily-best"), Look("daily-notice")), Is.EqualTo(("37", "Your best: 93", "Your new medals come with the connection")));

        online = true;
        runner.SyncSeconds = 0f;
        yield return null;
        yield return null;
        Assert.That((Medals("daily-marks"), ui.Q<Label>("daily-total").text, Look("daily-notice")), Is.EqualTo(("won, won, ", "39", "")));
        Assert.That((Uploaded().Setup.Mode, Uploaded().Setup.Seed), Is.EqualTo((RunSetup.Daily, 54u)));
        yield return Press("daily-back");
        Assert.That(Medals("daily"), Is.EqualTo("won, won, "));

        online = false;
        yield return Press("daily");
        yield return Press("daily-play");
        yield return RideToTheEnd();
        Leaderboard.Current = NoNetwork.Runs(); // the next day, not loaded yet
        yield return Press("retry");
        Assert.That((Shown("daily-page"), runner.Waiting, Look("daily-notice")), Is.EqualTo((true, true, "Loads with a connection")), "not the track of the day before");
    }

    [UnityTest]
    public IEnumerator The_week_shows_the_medals_and_a_missed_day_can_be_played()
    {
        serversDay = "2026-12-30"; // a Wednesday
        string Earlier(string day, int seed, int medals) => $"{{\"day\":\"{day}\",\"challengeId\":\"coin-hunt\",\"seed\":{seed},\"marks\":[50,90,130],\"best\":{(medals == 0 ? "null" : "95")},\"medals\":{medals}}}";
        week = $"\"streak\":4,\"earlier\":[{Earlier("2026-12-28", 54, 0)},{Earlier("2026-12-29", 55, 2)}],";
        yield return Load();
        yield return Press("daily");
        Assert.That(ui.Q<Label>("daily-streak").text, Is.EqualTo("4"));
        Assert.That(ui.Query<Button>(className: "day").ToList().Select(day => (day.Q<Label>().text, day.enabledSelf)), Is.EqualTo(new[]
            { ("Mo", true), ("Tu", true), ("We", true), ("Th", false), ("Fr", false), ("Sa", false), ("Su", false) }));
        Assert.That((Medals("day-1"), Medals("day-2"), Medals("day-3"), ChosenDay()), Is.EqualTo((", , ", "won, won, ", ", , ", "day-3")));

        yield return Press("day-2");
        Assert.That((ChosenDay(), Look("daily-best"), Medals("daily-marks"), Look("daily-notice")), Is.EqualTo(("day-2", "Your best: 95", "won, won, ", "Counts for medals, not for the streak")));
        yield return Press("day-3");
        Assert.That((ChosenDay(), Look("daily-best"), Look("daily-notice")), Is.EqualTo(("day-3", "", "")));
        yield return Press("day-1");
        yield return Press("daily-play");
        Assert.That((runner.Record.Seed, runner.DailyIsLate), Is.EqualTo((54u, true)));
        online = false;
        yield return RideToTheEnd();
        Assert.That((Medals("over-marks"), Look("rank")), Is.EqualTo(("waits, waits, ", "Your new medals come with the connection")));
        yield return Press("retry");
        Assert.That((runner.Record.Seed, runner.DailyIsLate, runner.Sim.Distance < 5), Is.EqualTo((54u, true, true)), "the missed one again");
        yield return Abort();
        Assert.That((Shown("daily-page"), ChosenDay(), Medals("day-1"), Medals("day-3")), Is.EqualTo((true, "day-1", "waits, waits, ", ", , ")));

        online = true;
        runner.SyncSeconds = 0f;
        yield return null;
        yield return null;
        Assert.That(uploaded, Does.Contain("\"day\":\"2026-12-28\"").And.Contain("\"playedOn\":\"2026-12-30\""));
        yield return Press("daily-back");
        yield return Press("daily");
        Assert.That(ChosenDay(), Is.EqualTo("day-3"), "the card leads to today");
        yield return Press("daily-play");
        Assert.That((runner.Daily.day, runner.DailyIsLate), Is.EqualTo(("2026-12-30", false)));
    }

    [UnityTest]
    public IEnumerator A_trick_jam_has_a_clock_counts_points_and_ends_at_the_third_mark()
    {
        (kind, firstMarks, thirdMark) = (DailyChallenge.TrickJam, "500,2000", 5000);
        yield return Load();
        yield return Press("daily");
        Assert.That(Look("daily-marks"), Is.EqualTo("[Medal] [Snowboarder] 500 [Medal] [Snowboarder] 2000 [Medal] [Snowboarder] 5000"));
        online = false;
        yield return Press("daily-play");
        Assert.That((ui.Q<Label>("clock").text, Look("goals")), Is.EqualTo(("60", "[Medal] [Medal] [Medal] [Snowboarder] 0 / 500")));
        Ride(until: () => runner.Sim.GoalCounts[0] >= 2000);
        yield return null;
        yield return null; // this goes on before the frame has drawn the HUD
        Assert.That((Medals("goal-rows"), Shown("medal-pop"), ui.Q<Label>("clock").text), Is.EqualTo(("won, won, ", true, runner.SecondsLeft.ToString())));
        yield return Quickly(() => ui.Q<Label>("score").text == runner.Sim.GoalCounts[0].ToString()); // no coins and metres, once the landing's points have arrived
        Ride(until: () => runner.Sim.GoalCounts[0] >= 5000);
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That((runner.Sim.Time < 60, runner.Sim.Completed), Is.EqualTo((true, true)));
        Assert.That((Look("over-title"), Look("outcome"), Look("final-score")), Is.EqualTo(("Trick Jam", "[Snowboarder]", runner.Sim.GoalCounts[0].ToString())));
        Assert.That((Medals("over-marks"), Look("rank")), Is.EqualTo(("waits, waits, waits", "Your new medals come with the connection")));
        yield return Press("home");
        Assert.That((Shown("daily-page"), Look("daily-best")), Is.EqualTo((true, $"Your best: {Leaderboard.Current.Daily.Best}")));
        yield return Press("daily-back");
        yield return Press("endless");
        yield return Press("play");
        Assert.That((Displayed("clock"), Displayed("goals")), Is.EqualTo((false, false)), "nothing is left in an endless run");
    }

    [UnityTest]
    public IEnumerator A_trick_jam_ends_when_the_time_is_over()
    {
        (kind, firstMarks, thirdMark) = (DailyChallenge.TrickJam, "500,2000", 900000);
        yield return Load();
        yield return Press("daily");
        online = false;
        yield return Press("daily-play");
        Ride(until: () => runner.Sim.Time >= 57);
        yield return null;
        yield return null;
        Assert.That((ui.Q<Label>("clock").text, ui.Q("clock").ClassListContains("last")), Is.EqualTo(("3", true)));
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That(runner.Sim.Time, Is.InRange(59.9, 64));
        Assert.That((runner.Sim.Hearts > 0, Medals("over-marks")), Is.EqualTo((true, "waits, waits, ")));
        Assert.That(Look("over-marks"), Does.EndWith($"900000 -{900000 - runner.Sim.GoalCounts[0]}"));
    }

    [UnityTest]
    public IEnumerator A_one_heart_counts_metres_and_its_medals_stay_after_the_crash()
    {
        (kind, firstMarks, thirdMark) = (DailyChallenge.OneHeart, "20,40", 3000);
        yield return Load();
        yield return Press("daily");
        Assert.That(Look("daily-marks"), Is.EqualTo("[Medal] [Flag] 20 [Medal] [Flag] 40 [Medal] [Flag] 3000"));
        online = false;
        yield return Press("daily-play");
        Assert.That((ui.Q("hearts").childCount, Displayed("clock"), Medals("goal-rows")), Is.EqualTo((1, false, ", , ")));
        for (int i = 0; i < 1000 && runner.Sim.Distance < 45; i++) runner.Sim.Step(0);
        yield return null;
        yield return null; // this goes on before the frame has drawn the HUD
        Assert.That((Medals("goal-rows"), Shown("medal-pop")), Is.EqualTo(("won, won, ", true)));
        yield return Quickly(() => runner.CanRestart); // straight on, into the rock that every track begins with
        yield return null;
        int metres = runner.Sim.GoalCounts[0];
        Assert.That((runner.Sim.Hearts, metres), Is.EqualTo((0, (int)runner.Sim.Distance)));
        Assert.That((ui.Q<Label>("score").text, runner.Sim.Score > metres + 1), Is.EqualTo((metres.ToString(), true)), "metres alone, although a coin was picked up");
        Assert.That((Look("over-title"), Look("outcome"), Look("final-score"), Look("why")), Is.EqualTo(("One Heart", "[Flag]", metres.ToString(), "[HeartBreak] [Rock]")));
        Assert.That((Medals("over-marks"), Look("rank")), Is.EqualTo(("waits, waits, ", "Your new medals come with the connection")));
        Assert.That(Look("over-marks"), Does.EndWith($"3000 -{3000 - metres}"));
        yield return Press("home");
        Assert.That((Shown("daily-page"), Look("daily-best")), Is.EqualTo((true, $"Your best: {metres}")));
    }

    [UnityTest]
    public IEnumerator A_day_of_a_kind_that_this_version_does_not_know_asks_for_the_update_and_leaves_the_others()
    {
        serversDay = "2026-12-30"; // a Wednesday
        kind = "tree-hug";
        string Earlier(string day, string kind) => $"{{\"day\":\"{day}\",\"challengeId\":\"{kind}\",\"seed\":54,\"marks\":[50,90,130],\"best\":null,\"medals\":0}}";
        week = $"\"streak\":0,\"earlier\":[{Earlier("2026-12-28", "coin-hunt")},{Earlier("2026-12-29", "tree-hug")}],";
        yield return Load();
        yield return Press("daily");
        foreach (string day in new[] { "day-3", "day-2" })
        {
            yield return Press(day);
            Assert.That((ChosenDay(), Look("daily-notice"), Displayed("daily-marks"), ui.Q("daily-play").enabledSelf), Is.EqualTo((day, "Update needed to play", false, false)));
        }
        yield return Press("day-1");
        Assert.That((ChosenDay(), Look("daily-notice"), Displayed("daily-marks"), ui.Q("daily-play").enabledSelf), Is.EqualTo(("day-1", "Counts for medals, not for the streak", true, true)));
        online = false;
        yield return Press("daily-play");
        yield return RideToTheEnd();
        yield return Press("retry");
        Assert.That((runner.Waiting, runner.Daily?.day), Is.EqualTo((false, "2026-12-28")), "the same day again");
    }

    private string ChosenDay() => string.Join(" ", ui.Query(className: "day").Where(day => day.ClassListContains("chosen")).ToList().Select(day => day.name));

    [UnityTest]
    public IEnumerator On_the_end_screen_the_medals_turn_gold_once_the_server_has_checked_the_run_and_go_if_it_refuses([Values] bool refused)
    {
        refuseRuns = refused;
        yield return Load();
        yield return Press("daily");
        yield return Press("daily-play");
        yield return RideToTheEnd();
        Assert.That((Medals("over-marks"), Look("rank")), Is.EqualTo(refused ? (", , ", "Not counted: the server refused the run") : ("won, won, ", "")));
        yield return Press("home");
        Assert.That(Medals("daily-marks"), Is.EqualTo(refused ? ", , " : "won, won, "));
        yield return Press("daily-back");
        yield return Press("endless");
        yield return Press("play");
        Assert.That(Displayed("goals"), Is.False, "nothing is left in an endless run");
        yield return Quickly(() => runner.CanRestart);
        Assert.That((Displayed("stats"), Displayed("over-marks"), Look("outcome")), Is.EqualTo((true, false, "[Trophy]")));
    }

    [UnityTest]
    public IEnumerator After_the_third_mark_the_run_goes_on_to_the_finish_and_without_it_there_are_no_medals()
    {
        thirdMark = 80;
        yield return Load();
        yield return Press("daily");
        yield return Press("daily-play");
        Ride(until: () => runner.Sim.GoalCounts[0] >= 80);
        yield return null;
        yield return null; // this goes on before the frame has drawn the HUD
        Assert.That((Medals("goal-rows"), runner.Sim.State == RiderState.Over), Is.EqualTo(("won, won, won", false)));
        Assert.That(Look("goals"), Is.EqualTo($"[Medal] [Medal] [Medal] [Coin] {runner.Sim.GoalCounts[0]} Get to the finish!"));
        yield return Abort();

        online = false; // the stand-in server gives every daily run medals
        yield return Press("daily-play");
        while (runner.Sim.Hearts > 1) runner.Sim.Step(0); // into everything that stands in the way
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That(runner.Sim.Hearts, Is.Zero);
        Assert.That((Medals("over-marks"), Look("rank")), Is.EqualTo((", , ", "Medals only count if you make it to the end")));
        Assert.That(Look("why"), Does.StartWith("[HeartBreak]"));
        Assert.That(Look("over-marks"), Does.Not.Contain("-"), "the finish was missing, not coins");
    }

    private string Medals(string name) => string.Join(", ", ui.Q(name).Query(className: "medal").ToList().Select(medal => string.Join(" ", medal.GetClasses().Intersect(new[] { "won", "waits" }))));

    [UnityTest]
    public IEnumerator Without_todays_challenge_the_page_says_why_and_starts_nothing()
    {
        online = false;
        yield return Load();
        Assert.That(Look("daily"), Is.EqualTo("DAILY CHALLENGE One track a day, three medals"));
        yield return Press("daily");
        Assert.That(Look("daily-page"), Is.EqualTo("DAILY CHALLENGE [Back] Loads with a connection [Play]"));
        Assert.That(ui.Q("daily-play").enabledSelf, Is.False);
        online = true;
        yield return Press("daily-back");
        yield return Press("daily");
        Assert.That(ui.Q("daily-play").enabledSelf, "opening the page asks again");
    }

    [UnityTest]
    public IEnumerator The_daily_challenge_opens_with_the_tutorial()
    {
        NoNetwork.NewPlayer();
        QuestSave.FirstStart();
        yield return Load();
        yield return Press("daily");
        Assert.That((Shown("warning"), Shown("daily-page")), Is.EqualTo((true, false)));
        yield return Press("warning-skip");
        yield return Press("warning-skip");
        Assert.That((Shown("warning"), Shown("daily-page"), ui.Q("daily-play").enabledSelf), Is.EqualTo((false, true, true)), "not the page of endless");
    }

    /// <summary>Plays the running challenge at once, instead of 20 seconds of virtual touches: to the next coin or ramp, with the tricks the goals ask for.</summary>
    private void Ride(System.Func<bool> until)
    {
        Simulation run = runner.Sim;
        while (!until())
        {
            Assert.That(run.State, Is.Not.EqualTo(RiderState.Over), "the ride ended too early"); // or this would go on for ever
            TrackObject next = run.Objects.FirstOrDefault(o => o.Type is ObjectType.Coin or ObjectType.Ramp && o.Z > run.Distance);
            run.Step(((next?.X ?? run.X) - run.X) * 0.06);
            if (run.State != RiderState.Air || run.AirElapsed > 0) continue;
            // The trick that the goals have the least of, if there is one and it fits.
            var (goal, _) = runner.Rules.Goals.Select((goal, i) => (goal, count: run.GoalCounts[i])).OrderBy(g => g.count).First();
            if (goal.Kind == GoalKind.CleanLanding && runner.Config.Def(goal.Trick).Duration <= run.AirTotal) run.QueueTrick(goal.Trick);
            if (goal.Kind is GoalKind.Combo or GoalKind.Multiplier or GoalKind.Points)
            {
                run.QueueTrick(Trick.Grab);
                if (runner.Config.Grab.Duration + runner.Config.Spin.Duration <= run.AirTotal) run.QueueTrick(Trick.SpinLeft);
            }
        }
    }

    private IEnumerator RideToTheEnd()
    {
        Ride(until: () => runner.Sim.Distance >= runner.Rules.FinishAt - 1); // the game itself takes the last step, as it does for a player
        while (!runner.CanRestart)
        {
            if (runner.Prompt != null) yield return Steer(0.3f); // the ride went past its place
            yield return null;
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator After_the_tutorial_the_progress_can_be_linked_to_an_address()
    {
        File.Delete(AccountFile);
        Account.Current = new Account(AccountFile, Answer); // was not offered it yet
        QuestSave.FirstStart();
        PlayerPrefs.SetString(QuestSave.Key, string.Join(",", Quests.Tutorial.Challenges.Select(c => c.Id).Where(id => id != "flip")));
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-flip");
        yield return RideToTheEnd();
        Assert.That((Displayed("quest-done"), Shown("offer")), Is.EqualTo((true, false)), "the finished quest comes first");
        for (float left = 3f; left > 0f; left -= Time.deltaTime) yield return null;
        Assert.That((Shown("offer"), Seen("offer"), Seen("over")), Is.EqualTo((true, true, false)), "nothing shows behind it");

        yield return Press("offer-login");
        Assert.That((Shown("login"), Seen("login"), Seen("offer")), Is.EqualTo((true, true, false)));
        yield return Back();
        Assert.That((Shown("login"), Shown("offer")), Is.EqualTo((false, true)), "back from the form");
        yield return Press("offer-login");
        yield return Press("login-submit");
        Assert.That(ui.Q<Label>("login-problem").text, Is.EqualTo("Enter your address and a password."));
        ui.Q<TextField>("login-email").value = "rider@example.com";
        ui.Q<TextField>("login-password").value = "secret-1";
        yield return Press("login-submit");
        Assert.That(ui.Q<Label>("login-note").text, Does.Contain("rider@example.com"));
        Assert.That((Displayed("login-submit"), Displayed("login-email"), ui.Q<TextField>("login-password").value), Is.EqualTo((false, false, "")));
        yield return Press("login-close");
        Assert.That((Shown("login"), Shown("offer"), Shown("over"), Account.Current.Offered), Is.EqualTo((false, false, true, true)));
        yield return Press("retry");
        Assert.That(Shown("mode"), "on to endless");
    }

    private IEnumerator Abort()
    {
        yield return Press("pause");
        yield return Press("abort");
        yield return Press("abort");
    }

    [UnityTest]
    public IEnumerator The_swipe_prompt_holds_the_run_in_the_air_until_a_swipe_up_grabs()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-grab");
        while (runner.Prompt == null) yield return null; // the first ramp is straight ahead
        yield return null;
        Simulation run = runner.Sim;
        Assert.That((run.State, run.CurrentTrick), Is.EqualTo((RiderState.Air, (Trick?)null)));
        Assert.That(run.AirElapsed / run.AirTotal, Is.InRange(0.25, 0.3));
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Swipe up here to Grab"));
        float line = ui.Q("steer-line").worldBound.center.y;
        Assert.That(ui.Q("prompt").worldBound.yMax, Is.EqualTo(line).Within(2f), "from the steering zone");
        Assert.That(ui.Q("prompt").worldBound.yMin, Is.EqualTo(0f).Within(2f), "to the top: a swipe can start anywhere there");
        ulong still = run.StateHash();
        float top = float.MaxValue, bottom = 0f;
        for (float start = Time.unscaledTime; Time.unscaledTime < start + 1.2f;)
        {
            top = Mathf.Min(top, ui.Q("finger").worldBound.center.y);
            bottom = Mathf.Max(bottom, ui.Q("finger").worldBound.center.y);
            yield return null;
        }
        Assert.That(bottom - top, Is.GreaterThan(100f), "the finger moves");
        Assert.That(bottom, Is.LessThan(line), "and starts where a swipe has to start");
        Vector3 rider = Camera.main.WorldToViewportPoint(GameObject.Find("Rider").transform.position);
        Assert.That(ui.Q("finger").worldBound.xMin, Is.GreaterThan(rider.x * ui.worldBound.width + 50f), "beside the rider");

        // Not in the steering zone, not sideways.
        yield return Touch(1, TouchPhase.Began, At(0.5f, 0.1f));
        yield return Touch(1, TouchPhase.Moved, At(0.5f, 0.5f));
        yield return Touch(1, TouchPhase.Ended, At(0.5f, 0.5f));
        yield return Touch(2, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(2, TouchPhase.Moved, At(0.8f, 0.5f));
        yield return Touch(2, TouchPhase.Ended, At(0.8f, 0.5f));
        yield return null;
        Assert.That((runner.Prompt != null, run.StateHash()), Is.EqualTo((true, still)));

        yield return Touch(3, TouchPhase.Began, At(0.5f, 0.4f));
        yield return Touch(3, TouchPhase.Moved, At(0.5f, 0.6f));
        Assert.That((runner.Paused, run.State, run.CurrentTrick), Is.EqualTo((false, RiderState.Air, (Trick?)Trick.Grab)));
        yield return Touch(3, TouchPhase.Ended, At(0.5f, 0.6f));
        while (run.State == RiderState.Air) yield return null;
        yield return null;
        Assert.That(Look("goals"), Is.EqualTo("1 / 3 clean Grabs"));
        yield return Touch(4, TouchPhase.Began, At(0.5f, 0.1f)); // to the second ramp
        yield return Touch(4, TouchPhase.Moved, At(0.5f - 0.3f / 1.3f / 2f, 0.1f));
        yield return Touch(4, TouchPhase.Ended, At(0.5f - 0.3f / 1.3f / 2f, 0.1f));
        while (run.State != RiderState.Air) yield return null;
        while (runner.Prompt == null) { Assert.That(run.State, Is.EqualTo(RiderState.Air), "asks again in a jump without a Grab"); yield return null; }
        Assert.That(run.AirTotal - run.AirElapsed, Is.InRange(0.3, 0.32), "as late as a Grab still fits");
        yield return Touch(5, TouchPhase.Began, At(0.5f, 0.4f));
        yield return Touch(5, TouchPhase.Moved, At(0.5f, 0.6f));
        yield return Touch(5, TouchPhase.Ended, At(0.5f, 0.6f));
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null, "once in a jump"); yield return null; }
        yield return null;
        Assert.That(run.GoalCounts[0], Is.EqualTo(2), "there is still air for the Grab");
    }

    [UnityTest]
    public IEnumerator The_Spin_challenge_asks_for_the_left_Spin_until_its_goal_is_met_and_then_for_the_right_one()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-spin");
        while (runner.Prompt == null) yield return null;
        yield return null;
        Simulation run = runner.Sim;
        Assert.That(run.AirElapsed / run.AirTotal, Is.InRange(0.25, 0.3));
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Swipe left to Spin"));
        Assert.That(ui.Q("goals").worldBound.Overlaps(ui.Q("numbers").worldBound), Is.False, "two goals are the widest text there");
        Assert.That(ui.Q("goals").worldBound.Overlaps(ui.Q("combo").worldBound), Is.False);
        yield return FingerMoves(new Vector2(-1f, 0f));
        yield return Touch(1, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(1, TouchPhase.Moved, At(0.7f, 0.5f)); // and stays down
        Assert.That(runner.Prompt, Is.Not.Null, "the other direction is another trick");
        yield return Swipe(2, new Vector2(-0.2f, 0f));
        Assert.That(run.QueuedSeconds, Is.LessThan(runner.Config.Spin.Duration), "only the Spin that was asked for");
        yield return Touch(1, TouchPhase.Ended, At(0.7f, 0.5f));
        Assert.That((runner.Prompt, run.CurrentTrick), Is.EqualTo(((Prompt)null, (Trick?)Trick.SpinLeft)));

        Ride(until: () => run.State == RiderState.Ground && run.GoalCounts[0] == 2);
        Assert.That(run.GoalCounts[1], Is.LessThan(2));
        Ride(until: () => run.Distance >= 265); // to the ramp straight ahead
        yield return Touch(3, TouchPhase.Began, At(0.7f, 0.5f));
        yield return Touch(3, TouchPhase.Moved, At(0.5f, 0.5f)); // on the ground: a left Spin fires at takeoff
        while (runner.Prompt == null) { Assert.That(run.Distance, Is.LessThan(300)); yield return null; }
        yield return Touch(3, TouchPhase.Ended, At(0.5f, 0.5f));
        Assert.That((run.State, run.CurrentTrick, ui.Q<Label>("prompt-line").text), Is.EqualTo((RiderState.Air, (Trick?)Trick.SpinLeft, "Swipe right to Spin")));
        yield return FingerMoves(new Vector2(1f, 0f));
        int right = run.GoalCounts[1];
        yield return Swipe(4, new Vector2(0.2f, 0f));
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null); yield return null; }
        yield return null;
        Assert.That((run.GoalCounts[0], run.GoalCounts[1]), Is.EqualTo((3, right + 1)), "both fit in the jump");

        Ride(until: () => run.Distance >= 340);
        while (run.State != RiderState.Air) yield return null;
        run.QueueTrick(Trick.SpinLeft);
        run.QueueTrick(Trick.SpinLeft);
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null, "a third Spin does not fit"); yield return null; }
    }

    [UnityTest]
    public IEnumerator The_Flip_prompt_comes_on_large_ramps_and_not_on_small_ones()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-flip");
        while (runner.Prompt == null) yield return null;
        yield return null;
        Simulation run = runner.Sim;
        Assert.That(run.AirElapsed / run.AirTotal, Is.InRange(0.25, 0.3));
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("High ramp: swipe down to Flip"));
        yield return FingerMoves(new Vector2(0f, 1f));
        yield return Swipe(1, new Vector2(0f, -0.1f));
        Assert.That((runner.Prompt, run.CurrentTrick), Is.EqualTo(((Prompt)null, (Trick?)Trick.Flip)));

        Ride(until: () => run.Distance >= 138);
        while (run.State != RiderState.Air) yield return null;
        Assert.That(run.AirTotal, Is.LessThan(runner.Config.Flip.Duration));
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null, "a small ramp"); yield return null; }

        Ride(until: () => run.Distance >= 205);
        while (runner.Prompt == null) { Assert.That(run.Distance, Is.LessThan(258)); yield return null; }
        Assert.That(run.AirTotal - run.AirElapsed, Is.InRange(0.9, 0.92), "as late as a Flip still fits");
        yield return Swipe(2, new Vector2(0f, -0.1f));
        while (run.State == RiderState.Air) yield return null;
        yield return null;
        Assert.That(Look("goals"), Is.EqualTo("2 / 3 clean Flips"));
    }

    [UnityTest]
    public IEnumerator The_Combo_challenge_asks_for_two_tricks_in_one_jump_and_only_for_what_is_missing()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-combo");
        while (runner.Prompt == null) yield return null;
        yield return null;
        Simulation run = runner.Sim;
        Assert.That(run.AirElapsed / run.AirTotal, Is.InRange(0.25, 0.3));
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Two tricks: swipe left to Spin"));
        Assert.That(Look("goals"), Is.EqualTo("0 / 3 combos of 2+ tricks"));
        foreach (string box in new[] { "prompt-line", "goals" })
            Assert.That(ui.Q(box).worldBound.xMin >= 0f && ui.Q(box).worldBound.xMax <= ui.worldBound.xMax, box + " fits on the screen");
        yield return Swipe(1, new Vector2(-0.2f, 0f));
        yield return null;
        Assert.That((runner.Prompt?.Gesture, run.CurrentTrick, run.State), Is.EqualTo(((Gesture?)Gesture.SwipeUp, (Trick?)Trick.SpinLeft, RiderState.Air)), "the second one at once, in the same jump");
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Same jump: swipe up to Grab"));
        yield return Swipe(2, new Vector2(0f, 0.1f));
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null); yield return null; }
        yield return null;
        Assert.That(Look("goals"), Is.EqualTo("1 / 3 combos of 2+ tricks"));

        // Later jumps: as late as both tricks still fit, and the second one after the first.
        Ride(until: () => run.Distance >= 205);
        int before = run.GoalCounts[0];
        while (runner.Prompt == null) { Assert.That(run.Distance, Is.LessThan(258)); yield return null; }
        Assert.That((runner.Prompt.Gesture, run.ComboTricks), Is.EqualTo((Gesture.SwipeLeft, 0)));
        Assert.That(run.AirTotal - run.AirElapsed, Is.InRange(0.85, 0.87));
        yield return Swipe(3, new Vector2(-0.2f, 0f));
        while (runner.Prompt == null) { Assert.That(run.State, Is.EqualTo(RiderState.Air)); yield return null; }
        yield return Swipe(4, new Vector2(0f, 0.1f));
        while (run.State == RiderState.Air) yield return null;
        yield return null;
        Assert.That(run.GoalCounts[0], Is.EqualTo(before + 1), "there was still air for both");

        // A player who did one trick is asked for the other only, whichever they did.
        Ride(until: () => run.Distance >= 345);
        while (run.State != RiderState.Air) yield return null;
        run.QueueTrick(Trick.Flip);
        while (runner.Prompt == null) { Assert.That(run.State, Is.EqualTo(RiderState.Air)); yield return null; }
        Assert.That(runner.Prompt.Gesture, Is.EqualTo(Gesture.SwipeUp));
        yield return Swipe(5, new Vector2(0f, 0.1f));

        // And one who did two is not asked.
        Ride(until: () => run.Distance >= 425);
        while (run.State != RiderState.Air) yield return null;
        run.QueueTrick(Trick.Grab);
        run.QueueTrick(Trick.Grab);
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null); yield return null; }
    }

    [UnityTest]
    public IEnumerator The_Multiplier_challenge_explains_every_step_to_x3_and_makes_the_player_lose_it_once()
    {
        QuestSave.Complete("combo");
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-multiplier");
        Simulation run = runner.Sim;
        yield return Jump("x1 becomes x2", early: true, 0.1f, "CLEAN +100");
        yield return Jump("x2 becomes x3", early: true, 0.1f, "CLEAN +200");
        yield return Jump("Do it anyway: back to x1", early: true, -0.1f, "BAIL");
        Assert.That(run.Hearts, Is.EqualTo(3));
        yield return Jump("x1 becomes x2", early: false, 0.1f, "CLEAN +100");
        yield return Jump("x2 becomes x3", early: false, 0.1f, "CLEAN +200");
        yield return Jump("A bail takes you back to x1", early: true, 0.1f, "CLEAN +300");
        yield return ToTheNextRamp();
        while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null, "nothing new at x4"); yield return null; }

        IEnumerator ToTheNextRamp()
        {
            Ride(until: () => run.State == RiderState.Ground && run.Objects.Any(o => o.Type == ObjectType.Ramp && o.Z > run.Distance && o.Z - run.Distance < 4));
            while (run.State != RiderState.Air) yield return null;
        }

        IEnumerator Jump(string line, bool early, float swipe, string word)
        {
            yield return ToTheNextRamp();
            while (runner.Prompt == null) { Assert.That(run.State, Is.EqualTo(RiderState.Air), line); yield return null; }
            yield return null;
            Assert.That(ui.Q<Label>("prompt-line").text, Does.EndWith("\n" + line));
            Assert.That(run.AirElapsed / run.AirTotal, early ? Is.InRange(0.25, 0.32) : Is.GreaterThan(0.6), line);
            Rect text = ui.Q("prompt-line").worldBound;
            Assert.That(text.xMin >= 0f && text.xMax <= ui.worldBound.xMax, "fits on the screen");
            yield return Swipe(1, new Vector2(0f, swipe));
            while (run.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null, "once in a jump"); yield return null; }
            yield return null;
            Assert.That($"{ui.Q<Label>(className: "sign-word").text} {ui.Q<Label>(className: "sign-points").text}", Does.StartWith(word));
            Label star = ui.Q<Label>("multiplier");
            Assert.That((star.text, star.ClassListContains("taught"), star.ClassListContains("bump")), Is.EqualTo(($"x{run.Multiplier}", true, true)), "the star shows what has changed");
        }
    }

    [UnityTest]
    public IEnumerator The_low_ramp_asks_for_the_bail_also_after_a_trick_of_the_player_but_not_at_x1([Values(true, false)] bool tricks)
    {
        QuestSave.Complete("combo");
        yield return Load();
        runner.StartChallenge("multiplier");
        Simulation run = runner.Sim;
        if (tricks) Ride(until: () => run.State == RiderState.Ground && run.Distance >= 196);
        else while (run.Distance < 196) run.Step(0);
        while (run.State != RiderState.Air) yield return null;
        if (tricks) run.QueueTrick(Trick.Grab);
        while (runner.Prompt == null) { Assert.That(run.State, Is.EqualTo(RiderState.Air)); yield return null; }
        Assert.That((run.Multiplier, runner.Prompt.Gesture), Is.EqualTo(tricks ? (3, Gesture.SwipeDown) : (1, Gesture.SwipeUp)));
        if (!tricks) yield break;
        yield return Swipe(1, new Vector2(0f, -0.1f));
        Ride(until: () => run.State == RiderState.Ground && run.Distance >= 261);
        while (runner.Prompt == null) { Assert.That(run.Distance, Is.LessThan(300)); yield return null; }
        Assert.That((run.Multiplier, run.AirElapsed / run.AirTotal < 0.35), Is.EqualTo((1, true)), "early: the player did the first tricks unasked and has not seen it");
    }

    [UnityTest]
    public IEnumerator The_Combos_quest_leads_to_a_run_with_hearts_that_can_be_lost_and_leaves_no_trace()
    {
        yield return Load(); // the tutorial is done
        Assert.That(ui.Q<Label>("quests-note").text, Is.EqualTo("Combos 0 / 3"));
        yield return Press("quests");
        yield return Press("challenge-combo");
        yield return RideToTheEnd();
        yield return Press("retry");
        Assert.That((runner.Challenge?.Id, Displayed("hearts")), Is.EqualTo(("multiplier", false)));
        Assert.That(ui.Q("goals").worldBound.Overlaps(ui.Q("numbers").worldBound) || ui.Q("goals").worldBound.Overlaps(ui.Q("combo").worldBound), Is.False);
        yield return RideToTheEnd();
        Assert.That(Displayed("quest-done"), Is.False);
        yield return Press("retry");

        Assert.That((runner.Challenge?.Id, Displayed("hearts"), ui.Q("hearts").childCount), Is.EqualTo(("real-run", true, 3)));
        Simulation run = runner.Sim;
        yield return Quickly(() => runner.CanRestart); // hands off, to the end
        yield return null;
        Assert.That((run.Hearts, run.Completed), Is.EqualTo((0, false)));
        Assert.That((Look("outcome"), Look("why"), Look("missing"), Look("retry")), Is.EqualTo(("", "[HeartBreak]", "[Snowboarder] 0 / 10000", "[Retry]")));
        Assert.That(FinishShown(), Is.False, "a generated track has no finish line");
        yield return Press("retry");
        Assert.That((runner.Challenge?.Id, runner.Sim.Hearts, runner.Sim == run), Is.EqualTo(("real-run", 3, false)));

        run = runner.Sim;
        while (run.State != RiderState.Over)
        {
            Ride(until: () =>
            {
                ((List<TrackObject>)run.Objects).RemoveAll(o => o.Type is not (ObjectType.Coin or ObjectType.Ramp)); // it does not steer around anything
                return run.State == RiderState.Air && run.AirTotal - run.AirElapsed < 0.015;
            });
            yield return null; // the game itself takes the step that lands, as it does for a player
        }
        Assert.That((run.Completed, run.GoalCounts[0] >= runner.Challenge.Rules.Goals[0].Count), Is.EqualTo((true, true)));
        while (!runner.CanRestart) yield return null;
        yield return null;
        Assert.That((Look("outcome"), Look("quest-done")), Is.EqualTo(("[Check]", "[Medal]")));
        Assert.That(run.Score, Is.GreaterThan(1000));
        Assert.That((RunLog.Runs.Count, RunLog.Best, uploaded, runner.Counts), Is.EqualTo((0, 0, (string)null, false)), "neither the lost run nor the won one");
        yield return Press("retry");
        Assert.That(Shown("quests-page") && runner.Waiting);

        yield return Load();
        Assert.That(ui.Q<Label>("quests-note").text, Is.EqualTo("Combos 3 / 3"));
        yield return Press("quests");
        Assert.That((Look("quest-tutorial"), Look("quest-combos")), Is.EqualTo(("Tutorial 6 / 6 [Check]", "Combos 3 / 3 [Check]")));
    }

    [UnityTest]
    public IEnumerator The_Quests_page_scrolls_on_a_short_screen_down_to_its_last_button()
    {
        NoNetwork.NewPlayer(); // the longest page: with the button to skip
        QuestSave.FirstStart();
        yield return Load();
        yield return ShortScreen();
        yield return Press("quests");
        var list = ui.Q<ScrollView>("quest-list");
        VisualElement last = ui.Q("challenge-real-run");
        Assert.That(list.worldBound.yMax, Is.LessThanOrEqualTo(1920f));
        Assert.That(list.worldBound.yMin, Is.GreaterThanOrEqualTo(ui.Q("quests-page").Q<Label>(className: "page-title").worldBound.yMax));
        Assert.That(last.worldBound.yMax, Is.GreaterThan(list.worldBound.yMax), "there is more than fits");
        list.ScrollTo(last);
        yield return null;
        yield return null;
        Assert.That(last.worldBound.yMax, Is.LessThanOrEqualTo(list.worldBound.yMax + 1f));
        Assert.That(ui.Q("quest-tutorial").worldBound.width, Is.LessThanOrEqualTo(list.contentViewport.worldBound.width));
    }

    /// <summary>The prompt covers all above the steering zone, and its finger goes far enough this way and stays in there. Down is positive.</summary>
    private IEnumerator FingerMoves(Vector2 way)
    {
        VisualElement prompt = ui.Q("prompt"), finger = ui.Q("finger");
        Assert.That(prompt.worldBound.yMax, Is.EqualTo(ui.Q("steer-line").worldBound.center.y).Within(2f));
        Assert.That(prompt.worldBound.yMin, Is.EqualTo(0f).Within(2f));
        Vector2 last = finger.worldBound.center;
        float there = 0f, back = 0f;
        for (float start = Time.unscaledTime; Time.unscaledTime < start + 1.2f;)
        {
            yield return null;
            Vector2 now = finger.worldBound.center;
            float step = Vector2.Dot(now - last, way);
            if (step > 0f) there += step; else back = Mathf.Min(back, step);
            Assert.That(Mathf.Abs(Vector2.Dot(now - last, new Vector2(way.y, way.x))), Is.LessThan(1f), "straight");
            Assert.That(prompt.worldBound.Contains(now));
            last = now;
        }
        Assert.That(there, Is.GreaterThan(100f));
        Assert.That(back, Is.LessThan(-100f), "jumps back to the start in one go");
    }

    /// <summary>One finger from the middle of the screen, by a share of its width and height.</summary>
    private IEnumerator Swipe(int id, Vector2 travel)
    {
        yield return Touch(id, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(id, TouchPhase.Moved, At(0.5f + travel.x, 0.5f + travel.y));
        yield return Touch(id, TouchPhase.Ended, At(0.5f + travel.x, 0.5f + travel.y));
    }

    [UnityTest]
    public IEnumerator Steering_above_the_zone_brings_the_steer_prompt_back_where_steering_is_taught([Values("obstacles", "grab")] string id)
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-" + id);
        bool taught = id == "obstacles";
        if (taught) yield return Steer(0.3f);
        else while (runner.Sim.Distance < 10) yield return null;
        yield return null;

        yield return Touch(1, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(1, TouchPhase.Moved, At(0.5f, 0.7f)); // up is no steering
        yield return Touch(1, TouchPhase.Ended, At(0.5f, 0.7f));
        yield return null;
        Assert.That(runner.Prompt, Is.Null);
        yield return Touch(2, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(2, TouchPhase.Moved, At(0.7f, 0.5f));
        yield return null;
        Assert.That((runner.Paused, Shown("prompt")), Is.EqualTo((taught, taught)));
        yield return Touch(2, TouchPhase.Moved, At(0.3f, 0.5f)); // the same finger goes on in the wrong place
        yield return Touch(2, TouchPhase.Ended, At(0.3f, 0.5f));
        if (!taught) yield break;
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Drag left and right down here"));
        Assert.That(runner.Paused, "still held");

        double x = runner.Sim.X;
        yield return Steer(-0.3f);
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That((runner.Paused, runner.Sim.X < x - 0.2), Is.EqualTo((false, true)), "the right place steers and the run goes on");

        yield return Touch(3, TouchPhase.Began, At(0.5f, 0.1f)); // the thumb rests in the zone, a second finger drags above it and stays down
        yield return Touch(4, TouchPhase.Began, At(0.5f, 0.5f));
        yield return Touch(4, TouchPhase.Moved, At(0.7f, 0.5f));
        yield return null;
        Assert.That(runner.Paused);
        yield return Touch(3, TouchPhase.Moved, At(0.7f, 0.1f));
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That(runner.Paused, Is.False, "the finger that stays down does not ask again");
        yield return Touch(3, TouchPhase.Ended, At(0.7f, 0.1f));
        yield return Touch(4, TouchPhase.Ended, At(0.7f, 0.5f));
    }

    [UnityTest]
    public IEnumerator A_player_who_grabs_unasked_is_not_asked()
    {
        yield return Load();
        yield return Press("quests");
        yield return Press("challenge-grab");
        yield return Touch(1, TouchPhase.Began, At(0.5f, 0.4f)); // on the ground: fires at takeoff
        yield return Touch(1, TouchPhase.Moved, At(0.5f, 0.6f));
        while (runner.Sim.State != RiderState.Air) yield return null;
        yield return Touch(1, TouchPhase.Ended, At(0.5f, 0.6f));
        while (runner.Sim.State == RiderState.Air) { Assert.That(runner.Prompt, Is.Null); yield return null; }
        Assert.That(runner.Sim.GoalCounts[0], Is.EqualTo(1));
    }

    private (string, bool)[] Buttons() => ui.Q("quest-list").Query<Button>().Where(b => b.name.StartsWith("challenge-")).ToList().Select(b => (Look(b), b.enabledSelf)).ToArray();

    [UnityTest]
    public IEnumerator A_prompt_holds_the_run_through_a_pause_until_its_input_is_made_and_that_input_steers()
    {
        yield return Load();
        ShortCountdown();
        yield return Press("quests");
        yield return Press("challenge-steer");
        while (runner.Prompt == null) yield return null;
        yield return null;
        Assert.That(runner.Sim.Distance, Is.InRange(10, 11));
        Assert.That(Shown("prompt"));
        Assert.That(ui.Q<Label>("prompt-line").text, Is.EqualTo("Drag left and right down here"));
        Assert.That(ui.Q("finger").worldBound.yMin, Is.GreaterThan(ui.Q("steer-line").worldBound.center.y), "in the steering zone");
        float finger = ui.Q("finger").worldBound.x;
        ulong still = runner.Sim.StateHash();
        void Holds(string why) => Assert.That((runner.Paused, runner.Sim.StateHash()), Is.EqualTo((true, still)), why);

        // Neither a tap in the zone nor a drag above it is the input.
        yield return Touch(1, TouchPhase.Began, At(0.5f, 0.1f));
        yield return Touch(1, TouchPhase.Ended, At(0.5f, 0.1f));
        yield return Touch(2, TouchPhase.Began, At(0.5f, 0.6f));
        yield return Touch(2, TouchPhase.Moved, At(0.8f, 0.6f));
        yield return Touch(2, TouchPhase.Ended, At(0.8f, 0.6f));
        yield return null;
        Holds("other touches");
        for (float until = Time.unscaledTime + 1f; ui.Q("finger").worldBound.x == finger && Time.unscaledTime < until;) yield return null; // it may be turning
        Assert.That(ui.Q("finger").worldBound.x, Is.Not.EqualTo(finger), "the finger moves while time stands still");

        yield return Press("pause");
        Assert.That(Shown("pause-screen") && !Shown("prompt"));
        yield return Touch(3, TouchPhase.Began, At(0.5f, 0.1f)); // the right input at the wrong time; the finger stays down
        yield return Touch(3, TouchPhase.Moved, At(0.9f, 0.1f));
        yield return Press("resume");
        yield return null;
        Assert.That(!Shown("pause-screen") && Shown("prompt"), "back to the prompt, without a countdown");
        Holds("the drag during the pause");
        SendToBackground();
        yield return null;
        Assert.That(Shown("pause-screen"), "the background pauses during a prompt too");
        yield return Back();
        Assert.That(!Shown("pause-screen") && Shown("prompt"), "the back gesture closes the pause");
        yield return Press("speed-open");
        yield return Press("speed-close");
        Holds("the pauses");

        yield return Touch(3, TouchPhase.Moved, At(0.8f, 0.1f)); // the same finger, 0.1 to the left of where the pause left it
        yield return null;
        Assert.That((runner.Paused, runner.Prompt, Shown("prompt")), Is.EqualTo((false, (Prompt)null, false)));
        for (int i = 0; i < 30; i++) yield return null;
        Assert.That(runner.Sim.Distance, Is.GreaterThan(20));
        Assert.That(runner.Sim.X, Is.EqualTo(-0.26).Within(0.01), "all of the drag counts: 0.1 screens are 0.2 half-widths, times 1.3");

        // A pause after the prompt counts down as ever.
        yield return Press("pause");
        still = runner.Sim.StateHash();
        yield return Press("resume");
        yield return Countdown(1f);
    }

    private static bool FinishShown() => GameObject.Find("Finish").GetComponentsInChildren<Renderer>().Any(r => r.enabled);

    /// <summary>Waits for the prompt and drags the rider to this place.</summary>
    private IEnumerator Steer(float x)
    {
        while (runner.Prompt == null) yield return null;
        yield return Touch(9, TouchPhase.Began, At(0.5f, 0.1f));
        yield return Touch(9, TouchPhase.Moved, At(0.5f + x / 1.3f / 2f, 0.1f));
        yield return Touch(9, TouchPhase.Ended, At(0.5f + x / 1.3f / 2f, 0.1f));
    }

    [UnityTest]
    public IEnumerator The_marks_at_the_edges_are_where_steering_ends()
    {
        yield return Load();
        yield return Press("play");
        Vector2 line = At(ui.Q("steer-line"));
        foreach (var (id, y, steers) in new[] { (1, line.y + 3f, false), (2, line.y - 3f, true) })
        {
            double x = runner.Sim.X;
            yield return Touch(id, TouchPhase.Began, new Vector2(line.x, y));
            yield return Touch(id, TouchPhase.Moved, new Vector2(line.x + Screen.width * 0.03f, y));
            yield return Touch(id, TouchPhase.Ended, new Vector2(line.x + Screen.width * 0.03f, y));
            yield return null;
            Assert.That(runner.Sim.X > x, Is.EqualTo(steers), $"at {y}, the line is at {line.y}");
        }
    }

    [UnityTest]
    public IEnumerator Without_a_connection_a_ranked_run_starts_at_once_and_says_that_it_is_not_ranked()
    {
        online = false;
        yield return Load();
        yield return Press("endless");
        Assert.That((Chosen, Look("kind-note")), Is.EqualTo(("ranked", "Ranked if connected")), "before the run nobody knows");
        yield return Press("play");
        Assert.That((runner.Waiting, runner.Asking, runner.EarnsCoins, StartNotice()), Is.EqualTo((false, false, false, "No connection: not ranked")));

        online = true;
        yield return Press("pause");
        yield return Press("abort");
        yield return Press("abort");
        yield return Press("play");
        Assert.That((runner.Record.Seed, runner.EarnsCoins, StartNotice()), Is.EqualTo((7u, true, "Ranked")));
        yield return Quickly(() => runner.Sim.Time > 3.1);
        yield return null;
        Assert.That(StartNotice(), Is.Empty, "only at the start");

        yield return Press("pause");
        yield return Press("abort");
        yield return Press("abort");
        yield return Press("practice");
        yield return null;
        Assert.That(Look("kind-note"), Is.Empty);
        yield return Press("play");
        Assert.That(StartNotice(), Is.EqualTo("Practice: not ranked"));
    }

    private string StartNotice() => Shown("start-notice") ? ui.Q<Label>("start-notice").text : "";

    [UnityTest]
    public IEnumerator A_ticket_that_takes_9_seconds_still_gives_a_ranked_run()
    {
        yield return Load();
        yield return Press("endless");
        Assert.That(runner.TicketSeconds, Is.EqualTo(10f));
        var answer = new TaskCompletionSource<bool>();
        ticketWait = answer.Task;
        yield return Press("play");
        Assert.That((runner.Waiting, runner.Asking, Shown("asking"), Seen("start-unranked")), Is.EqualTo((true, true, true, false)), "nothing flashes up");
        yield return new WaitForSecondsRealtime(1.2f);
        Assert.That((Seen("start-unranked"), Look("asking")), Is.EqualTo((true, "Connecting ... START UNRANKED")));
        yield return new WaitForSecondsRealtime(7.8f);
        Assert.That(runner.Waiting, "still waits");
        answer.SetResult(true);
        yield return null;
        yield return null;
        Assert.That((runner.Waiting, runner.Asking, Shown("asking"), runner.Record.Seed, StartNotice()), Is.EqualTo((false, false, false, 7u, "Ranked")));
    }

    [UnityTest]
    public IEnumerator A_retry_without_an_answer_starts_unranked_and_a_ticket_that_comes_later_is_thrown_away([Values] bool impatient)
    {
        yield return Load();
        yield return Press("endless");
        yield return Press("play");
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        runner.TicketSeconds = 2f; // not waited for in full
        var answer = new TaskCompletionSource<bool>();
        ticketWait = answer.Task;
        Simulation over = runner.Sim;
        yield return Press("retry");
        float start = Time.unscaledTime;
        Assert.That((runner.Sim == over, runner.Asking, Shown("over")), Is.EqualTo((true, true, true)));
        if (impatient)
        {
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Press("start-unranked");
        }
        else while (runner.Asking) yield return null;
        yield return null;
        Assert.That(Time.unscaledTime - start, impatient ? Is.LessThan(2f) : Is.InRange(1.9f, 3f));
        Assert.That((runner.Waiting, runner.EarnsCoins, StartNotice()), Is.EqualTo((false, false, "No connection: not ranked")));

        Simulation unranked = runner.Sim;
        uint seed = runner.Record.Seed;
        answer.SetResult(true);
        yield return null;
        yield return null;
        Assert.That((runner.Sim == unranked, tickets), Is.EqualTo((true, 2)), "the late one does not touch the run");
        uploaded = null;
        yield return Quickly(() => runner.CanRestart);
        yield return null;
        Assert.That((Uploaded().Setup.TicketId, Uploaded().Setup.Seed), Is.EqualTo(("", seed)));
        Assert.That(Look("rank"), Does.StartWith("Not ranked: no connection at the start"));

        yield return Press("retry");
        Assert.That((tickets, runner.EarnsCoins), Is.EqualTo((3, true)), "the next run asks for its own");
    }

    [UnityTest]
    public IEnumerator Back_and_leaving_the_app_drop_the_run_that_waits_for_its_ticket([Values] bool away)
    {
        yield return Load();
        yield return Press("endless");
        var answer = new TaskCompletionSource<bool>();
        ticketWait = answer.Task;
        yield return Press("play");
        if (away) SendToBackground();
        else yield return Back();
        yield return null;
        Assert.That((runner.Asking, Shown("asking"), Shown("mode"), Shown("pause-screen")), Is.EqualTo((false, false, true, false)));
        answer.SetResult(true);
        yield return null;
        yield return null;
        Assert.That(runner.Waiting, "nothing starts while nobody waits for it");
        yield return Press("play");
        Assert.That((runner.Waiting, tickets), Is.EqualTo((false, 2)));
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
        Assert.That((Look("sound"), Look("vibration")), Is.EqualTo(("[SoundOff]", "[VibrationOff]")));
    }

    [UnityTest]
    public IEnumerator On_a_short_screen_nothing_of_the_end_screen_is_cut_off([Values("practice", "ranked", "not sent")] string run)
    {
        yield return Load();
        yield return ShortScreen();
        runner.Practice = run == "practice"; // the text about the place with the most lines, or without a connection the one with the longest line
        runner.StartRun();
        online = run != "not sent";
        yield return Quickly(() => runner.CanRestart);
        runner.Record.Coins = 9999;
        foreach (string language in new[] { "en", "de", "ru" })
        {
            Texts.Language = language; // as the settings do it
            Texts.SayAgain(ui);
            yield return null;
            yield return null;
            string coins = run == "practice" ? "" : "[Coin] +9999", rank = run switch { "practice" => Texts.Get("practice-unranked"), "ranked" => "", _ => Texts.Get("last-not-sent") };
            Assert.That(Look("earned") + Look("rank") + Look("place"), run == "not sent" ? Is.EqualTo(coins + rank) : Does.StartWith(coins + rank + "[Pedestal]"));
            Rect screen = ui.worldBound, icons = ui.Q("corner").worldBound, stats = ui.Q("stats").worldBound;
            Assert.That((screen.width, screen.height), Is.EqualTo((1080f, 1920f)));
            foreach (VisualElement part in ui.Q("over").Children().Append(ui.Q("corner")).Append(ui.Q("home")).Append(ui.Q("share")))
            {
                Rect r = part.worldBound;
                Assert.That(r.yMin >= 0f && r.yMax <= screen.yMax && r.xMin >= 0f && r.xMax <= screen.xMax, $"{part.name} {r}");
            }
            // A text on one line can be wider than its label. One in a hidden line has no size.
            List<TextElement> texts = ui.Q("over").Query<TextElement>().Where(t => t.resolvedStyle.whiteSpace == WhiteSpace.NoWrap && !Hidden(t)).ToList();
            Assert.That(texts.Count, Is.GreaterThan(20), "the score, the rows of numbers and more");
            foreach (TextElement text in texts)
            {
                float width = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                Assert.That(width, Is.LessThanOrEqualTo(text.contentRect.width + 1f), text.text);
            }
            Assert.That(ui.Q("stats").Children().Last().worldBound.yMax, Is.LessThanOrEqualTo(stats.yMax + 0.5f), "all rows of numbers");
            Assert.That(ui.Q("over-title").worldBound.Overlaps(icons), Is.False, "the title is clear of the icons");
            Assert.That(Look("outcome"), Is.EqualTo("[Trophy]"));
            Assert.That(ui.Q("outcome").worldBound.Overlaps(icons), Is.False, "the trophy too");
            Assert.That(ui.Q("final-score").worldBound.Overlaps(icons), Is.False, "the score too");
        }
    }

    /// <summary>Lays the UI out at 1080 x 1920, whatever the size of the Game view.</summary>
    private IEnumerator ShortScreen()
    {
        target = new RenderTexture(1080, 1920, 24);
        var document = Object.FindAnyObjectByType<UIDocument>();
        PanelSettings settings = Object.Instantiate(document.panelSettings);
        settings.targetTexture = target;
        document.panelSettings = settings;
        yield return null;
        ui = document.rootVisualElement;
    }

    private Replay Uploaded() =>
        Replay.Decode(System.Convert.FromBase64String(Regex.Match(uploaded, "\"replay\":\"(.*?)\"").Groups[1].Value));

    private string Chosen => string.Join(",", ui.Q("kind").Query(className: "chosen").ToList().Select(b => b.name));

    /// <summary>What a player sees of an element: its images as [file name] and its texts, in order. Empty if it is hidden.</summary>
    private string Look(string name) => Look(ui.Q(name));

    /// <summary>Texts and pictures as the player sees them, without the boards behind them.</summary>
    private static string Look(VisualElement element) => string.Join(" ", Parts(element));

    private static IEnumerable<string> Parts(VisualElement element)
    {
        if (element.resolvedStyle.display == DisplayStyle.None) yield break;
        if (element is TextElement { text: { Length: > 0 } text }) yield return text;
        if (element.resolvedStyle.backgroundImage.texture is Texture2D image && image.name != "Goal" && !image.name.StartsWith("Board")) yield return $"[{image.name}]";
        foreach (string part in element.Children().SelectMany(Parts)) yield return part;
    }

    private bool Shown(string name) => ui.Q(name).ClassListContains("show");

    private bool Seen(string name) => !Hidden(ui.Q(name)) && ui.Q(name).resolvedStyle.visibility == Visibility.Visible;

    private static bool Hidden(VisualElement element) => element != null && (element.resolvedStyle.display == DisplayStyle.None || Hidden(element.parent));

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
        UseVirtualDevices();
        keyboard ??= InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
    }

    private void UseVirtualDevices()
    {
        if (savedSettings != null) return;
        savedSettings = InputSystem.settings;
        InputSettings settings = Object.Instantiate(savedSettings);
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings = settings;
    }

    private IEnumerator Touch(int id, TouchPhase phase, Vector2 position)
    {
        UseVirtualDevices();
        touchscreen ??= InputSystem.AddDevice<Touchscreen>();
        InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = id, phase = phase, position = position });
        yield return null;
    }

    private static Vector2 At(float x, float y) => new(Screen.width * x, Screen.height * y);

    /// <summary>Where the middle of an element is, as a finger sees it.</summary>
    private Vector2 At(VisualElement element)
    {
        Vector2 middle = element.worldBound.center, size = ui.worldBound.size;
        return At(middle.x / size.x, 1f - middle.y / size.y);
    }

    private static void SendToBackground() => Object.FindAnyObjectByType<PauseScreen>().SendMessage("OnApplicationPause", true);

    /// <summary>Waits in the longest frames that the game takes at once, so in the fewest. For a part of a run where nobody touches the screen.</summary>
    private static IEnumerator Quickly(System.Func<bool> until)
    {
        float frame = Time.captureDeltaTime;
        Time.captureDeltaTime = 0.1f;
        while (!until()) yield return null;
        Time.captureDeltaTime = frame;
    }

    /// <summary>For tests of something else. <see cref="Touches_during_a_pause_and_the_countdown_reach_neither_the_run_nor_its_replay"/> waits for the real one.</summary>
    private static void ShortCountdown() => Object.FindAnyObjectByType<PauseScreen>().CountdownSeconds = 1f;

    /// <summary>Waits until the countdown is over, and checks that the run stands still meanwhile.</summary>
    private IEnumerator Countdown(float seconds = 3f)
    {
        Assert.That(ui.Q<Label>("countdown").text, Is.EqualTo(Mathf.CeilToInt(seconds).ToString()));
        ulong still = runner.Sim.StateHash();
        float start = Time.unscaledTime;
        while (Shown("pause-screen"))
        {
            Assert.That(runner.Paused && runner.Sim.StateHash() == still);
            yield return null;
        }
        Assert.That(Time.unscaledTime - start, Is.EqualTo(seconds).Within(0.5f));
        Assert.That(runner.Paused, Is.False);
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
