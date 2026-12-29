using System.Collections;
using System.IO;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>Plays the real scene with a virtual finger: a swipe becomes a trick, the HUD shows it, the run is saved and shown, and only the button restarts.</summary>
public sealed class TrickAndHudTests
{
    private Touchscreen screen;
    private InputSettings savedSettings;
    private string logFile;
    private int soundBefore;

    [SetUp]
    public void UseOwnRunLog()
    {
        logFile = Path.Combine(Application.temporaryCachePath, "test-runs.jsonl");
        File.WriteAllText(logFile, "{\"Score\":999999}\nbroken line"); // a best no hands-off run beats, and a write that was cut off
        RunLog.FilePath = logFile;
        soundBefore = PlayerPrefs.GetInt("sound", 1);
    }

    [Test]
    public void Swipe_direction_picks_the_trick()
    {
        Assert.That(GameRunner.SwipeToTrick(new Vector2(0, 100), 50), Is.EqualTo(Trick.Grab));
        Assert.That(GameRunner.SwipeToTrick(new Vector2(0, -100), 50), Is.EqualTo(Trick.Flip));
        Assert.That(GameRunner.SwipeToTrick(new Vector2(-100, 40), 50), Is.EqualTo(Trick.SpinLeft));
        Assert.That(GameRunner.SwipeToTrick(new Vector2(100, -40), 50), Is.EqualTo(Trick.SpinRight));
        Assert.That(GameRunner.SwipeToTrick(new Vector2(30, 30), 50), Is.Null, "too short to be a swipe");
    }

    [TearDown]
    public void CleanUp()
    {
        Time.captureDeltaTime = 0f;
        RunLog.FilePath = null; // back to the player's own
        File.Delete(logFile);
        string replays = Path.Combine(Path.GetDirectoryName(logFile), "replays");
        if (Directory.Exists(replays)) Directory.Delete(replays, true);
        PlayerPrefs.SetInt("sound", soundBefore);
        if (screen != null) InputSystem.RemoveDevice(screen);
        if (savedSettings != null)
        {
            InputSettings copy = InputSystem.settings;
            InputSystem.settings = savedSettings;
            savedSettings = null; // or the clean-up of a test that swaps nothing destroys them
            Object.Destroy(copy);
        }
    }

    [UnityTest]
    public IEnumerator A_swipe_held_through_takeoff_does_a_trick_the_hud_shows_and_the_end_screen_saves_the_run_and_restarts()
    {
        yield return LoadWithFinger();
        var runner = Object.FindAnyObjectByType<GameRunner>();
        runner.StartRun(); // instead of PLAY
        Transform body = GameObject.Find("Rider").transform.Find("Body");
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;

        // Swipe up from the middle of the screen, above the steering zone, while still on the ground before the first ramp.
        var start = new Vector2(Screen.width * 0.5f, Screen.height * 0.6f);
        Touch(TouchPhase.Began, start);
        yield return null;
        Touch(TouchPhase.Moved, start + new Vector2(0, Screen.width * 0.2f));
        yield return null;
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Ground), "the swipe was made on the ground");

        // The held swipe fires at takeoff.
        while (runner.Sim.State != RiderState.Air) yield return null;
        yield return null;
        Assert.That(runner.Sim.CurrentTrick, Is.EqualTo(Trick.Grab), "the swipe queued a grab at takeoff");
        yield return null;
        Assert.That(Quaternion.Angle(body.localRotation, Quaternion.identity), Is.GreaterThan(1f), "the body shows the grab");
        Touch(TouchPhase.Ended, start + new Vector2(0, Screen.width * 0.2f));

        while (runner.Sim.State == RiderState.Air) yield return null;
        yield return null; // the HUD draws the landing in this frame's LateUpdate
        Assert.That((ui.Q<Label>(className: "sign-word").text, ui.Q<Label>(className: "sign-points").text), Is.EqualTo(("CLEAN", "+100")));
        Assert.That(ui.Q<Label>("multiplier").text, Is.EqualTo("x2"));
        Assert.That(body.localRotation, Is.EqualTo(Quaternion.identity), "back upright after landing");

        // Steer a little with a second finger, for the replay.
        var thumb = new Vector2(Screen.width * 0.5f, Screen.height * 0.1f);
        Touch(TouchPhase.Began, thumb, 3);
        yield return null;
        for (int i = 1; i <= 10; i++)
        {
            Touch(TouchPhase.Moved, thumb + new Vector2(i * Screen.width * 0.007f, 0), 3);
            if (i == 4) Touch(TouchPhase.Began, start, 4); // a third one taps meanwhile
            if (i == 6) Touch(TouchPhase.Ended, start, 4);
            yield return null;
        }
        Touch(TouchPhase.Ended, thumb + new Vector2(Screen.width * 0.07f, 0), 3);
        yield return null;

        // Hands off, every track crashes the rider out sooner or later.
        while (runner.Sim.State != RiderState.Over) yield return null;
        yield return null;
        Assert.That(ui.Q("over").ClassListContains("show"), "game over screen is up");
        Assert.That(ui.Q<Label>("final-score").text, Is.EqualTo(((long)runner.Sim.Score).ToString()));
        Assert.That(ui.Q("outcome").resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "no new best");
        Assert.That(ui.Q("stats").childCount, Is.GreaterThan(5));
        string[] stats = ui.Q("stats").Query<Label>().ToList().Select(l => l.text).ToArray();
        Assert.That(stats, Does.Contain(runner.Record.Metres + " m").And.Contain(runner.Record.Seconds + " s"), "distance and time are only here");
        Assert.That(File.ReadAllLines(logFile), Has.Length.EqualTo(3), "the run was saved, once");
        RunLog.FilePath = logFile; // read it again from disk
        Assert.That(RunLog.Runs, Has.Count.EqualTo(2), "the broken line is skipped");
        Assert.That(RunLog.Runs[1].Metres, Is.EqualTo((int)runner.Sim.Distance));
        Assert.That(RunLog.Runs[1].Crashes + RunLog.Runs[1].Bails, Is.EqualTo(new GameConfig().Hearts));
        Assert.That(RunLog.Summary(), Does.Contain("seed " + RunLog.Runs[1].Seed));

        // The replay saved beside the log plays to the same end.
        Replay replay = Replay.Decode(File.ReadAllBytes(RunLog.ReplayPath(RunLog.Runs[1])));
        var (end, record) = replay.Play();
        Assert.That(end.StateHash(), Is.EqualTo(runner.Sim.StateHash()));
        Assert.That(replay.EndHash, Is.EqualTo(runner.Sim.StateHash()), "the file carries the device's own hash");
        record.Date = RunLog.Runs[1].Date;
        record.Version = RunLog.Runs[1].Version;
        Assert.That(JsonUtility.ToJson(record), Is.EqualTo(JsonUtility.ToJson(RunLog.Runs[1])));
        Assert.That(replay.Steering, Has.Some.Not.Zero, "the steering finger is in it");
        var kinds = replay.Inputs.ConvertAll(i => i.Kind);
        Assert.That(kinds.GetRange(0, 2), Is.EqualTo(new[] { InputKind.FingerDown, InputKind.SwipeStart }));
        Assert.That(kinds, Has.Member(InputKind.Grab));
        var fingers = replay.Inputs.FindAll(i => i.Kind is InputKind.FingerDown or InputKind.FingerUp);
        Assert.That(fingers.ConvertAll(i => i.Kind), Is.EqualTo(new[]
            { InputKind.FingerDown, InputKind.FingerUp, InputKind.FingerDown, InputKind.FingerDown, InputKind.FingerUp, InputKind.FingerUp }));
        Assert.That(fingers.ConvertAll(i => i.Steers), Is.EqualTo(new[] { false, false, true, false, false, true }), "the zone each touch began in");
        Assert.That(fingers[1].Finger, Is.EqualTo(fingers[0].Finger));
        Assert.That(fingers[3].Finger, Is.Not.EqualTo(fingers[2].Finger), "two fingers down at once can be told apart");
        Assert.That(fingers[4].Finger, Is.EqualTo(fingers[3].Finger), "the tap went up first");
        Assert.That(fingers[5].Finger, Is.EqualTo(fingers[2].Finger));
        Simulation ended = runner.Sim;

        yield return Press(ui.Q("retry"));
        Assert.That(runner.Sim, Is.SameAs(ended), "a tap right after the crash does not skip the end screen");

        for (float t = 0; t < 1f; t += Time.deltaTime) yield return null; // game time: slow motion runs after the last crash
        float volume = AudioListener.volume;
        yield return Press(ui.Q("settings-open"));
        Assert.That(ui.Q<Button>("version").text, Is.EqualTo("Version " + Application.version), "a tester can name the build");
        yield return Press(ui.Q("sound"));
        Assert.That(AudioListener.volume, Is.EqualTo(1f - volume), "the sound button switches");
        yield return Press(ui.Q("sound"));
        Assert.That(AudioListener.volume, Is.EqualTo(volume));
        yield return Press(ui.Q("settings-close"));
        yield return Tap();
        Assert.That(runner.Sim, Is.SameAs(ended), "a tap beside the buttons does nothing");
        yield return Press(ui.Q("retry"));
        Assert.That(runner.Sim, Is.Not.SameAs(ended), "the tap started a new run");
        yield return null;
        Assert.That(ui.Q("over").ClassListContains("show"), Is.False);
    }

    [UnityTest]
    public IEnumerator The_pegs_at_the_end_of_the_steering_zone_fade_only_while_a_finger_steers()
    {
        yield return LoadWithFinger();
        Object.FindAnyObjectByType<GameRunner>().StartRun(new FixedTrack());
        VisualElement[] pegs = Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Query(className: "steer-mark").ToList().ToArray();
        Assert.That(pegs, Has.Length.EqualTo(2));
        IEnumerator BothAre(float opacity, string why)
        {
            yield return new WaitForSecondsRealtime(0.6f); // the fade is over
            foreach (VisualElement peg in pegs) Assert.That(peg.resolvedStyle.opacity, Is.EqualTo(opacity).Within(0.01f), why);
        }
        yield return BothAre(1f, "no finger is down");

        Touch(TouchPhase.Began, new Vector2(Screen.width * 0.5f, Screen.height * 0.6f));
        yield return BothAre(1f, "a finger above the zone");
        var thumb = new Vector2(Screen.width * 0.5f, Screen.height * 0.1f);
        Touch(TouchPhase.Began, thumb, 2);
        yield return BothAre(0.3f, "a finger steers");
        Touch(TouchPhase.Ended, thumb, 2);
        yield return BothAre(1f, "it has lifted, the other one is still down");
    }

    /// <summary>The real scene with a virtual touchscreen, at a fixed frame rate.</summary>
    private IEnumerator LoadWithFinger()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        // The virtual touchscreen is a pointer, and by default pointer input reaches the game only while the Game view
        // has focus, so the test failed whenever the editor's focus was elsewhere. A copy of the settings, as Unity's own
        // InputTestFixture does, so the project's settings asset is never changed.
        savedSettings = InputSystem.settings;
        InputSettings settings = Object.Instantiate(savedSettings);
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings = settings;
        screen = InputSystem.AddDevice<Touchscreen>();
    }

    /// <summary>
    /// Submits a button as a keyboard or gamepad would. Not a virtual touch: UI Toolkit drops touches while the editor
    /// has no focus, so that would fail at random. A disabled button ignores it, as it ignores a finger.
    /// </summary>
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

    /// <summary>A finger down for one frame and up the next, in the middle of the screen, as the game sees it.</summary>
    private IEnumerator Tap()
    {
        var at = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Touch(TouchPhase.Began, at, 2);
        yield return null;
        Touch(TouchPhase.Ended, at, 2);
        yield return null;
    }

    private void Touch(TouchPhase phase, Vector2 position, int id = 1) =>
        InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
}
