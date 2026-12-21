using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>Plays the real scene with a virtual finger: a swipe becomes a trick, the HUD shows it, game over waits before a tap restarts.</summary>
public sealed class TrickAndHudTests
{
    private Touchscreen screen;
    private InputSettings savedSettings;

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
        if (screen != null) InputSystem.RemoveDevice(screen);
        if (savedSettings != null)
        {
            InputSettings copy = InputSystem.settings;
            InputSystem.settings = savedSettings;
            Object.Destroy(copy);
        }
    }

    [UnityTest]
    public IEnumerator A_swipe_held_through_takeoff_does_a_trick_the_hud_shows_and_game_over_waits_for_a_late_tap()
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
        var runner = Object.FindAnyObjectByType<GameRunner>();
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
        Assert.That(ui.Q<Label>("popup").text, Is.EqualTo("CLEAN +100"));
        Assert.That(ui.Q<Label>("multiplier").text, Is.EqualTo("x2"));
        Assert.That(body.localRotation, Is.EqualTo(Quaternion.identity), "back upright after landing");

        // Hands off, every track crashes the rider out sooner or later.
        while (runner.Sim.State != RiderState.Over) yield return null;
        yield return null;
        Assert.That(ui.Q("over").ClassListContains("show"), "game over screen is up");
        Assert.That(ui.Q<Label>("final-score").text, Is.EqualTo(((long)runner.Sim.Score).ToString()));
        Simulation ended = runner.Sim;

        yield return Tap();
        Assert.That(runner.Sim, Is.SameAs(ended), "a tap right after the crash does not skip the end screen");
        Assert.That(ui.Q("retry").ClassListContains("show"), Is.False);

        for (float t = 0; t < 1f; t += Time.deltaTime) yield return null; // game time: slow motion runs after the last crash
        Assert.That(ui.Q("retry").ClassListContains("show"), "retry prompt is up after the delay");
        yield return Tap();
        Assert.That(runner.Sim, Is.Not.SameAs(ended), "the tap started a new run");
        yield return null;
        Assert.That(ui.Q("over").ClassListContains("show"), Is.False);
    }

    /// <summary>A finger down for one frame and up the next, as the game sees it.</summary>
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
