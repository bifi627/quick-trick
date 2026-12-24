using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Plays the real scene slow and fast and checks that speed shows, that the 500 m kick comes and goes, and that the test menu works.</summary>
public sealed class SpeedTests
{
    private GameRunner runner;
    private SpeedFeel speed;

    private int menuBefore; // the editor's own choice, -1 when never made

    [SetUp]
    public void ForgetMenuChoice()
    {
        menuBefore = PlayerPrefs.GetInt("test-menu", -1);
        PlayerPrefs.DeleteKey("test-menu");
    }

    [TearDown]
    public void Restore()
    {
        Time.captureDeltaTime = 0f;
        if (menuBefore < 0) PlayerPrefs.DeleteKey("test-menu");
        else PlayerPrefs.SetInt("test-menu", menuBefore);
    }

    [UnityTest]
    public IEnumerator A_fast_run_widens_the_view_brings_the_camera_closer_and_passes_poles_on_both_sides()
    {
        yield return Load();
        Transform rider = GameObject.Find("Rider").transform;
        Object.FindAnyObjectByType<FeelView>().menuSeconds = 0f; // the way out from the menu pages changes view and distance too
        runner.StartRun(new FixedTrack());
        yield return Frames(60);
        float slowView = Camera.main.fieldOfView, slowDistance = rider.position.z - Camera.main.transform.position.z;

        runner.StartMetres = 3000f;
        runner.StartRun(new FixedTrack());
        yield return Frames(90);
        Assert.That(runner.Sim.Speed, Is.EqualTo(44).Within(0.5), "the speed of 3,000 m");
        Assert.That(runner.Counts, Is.False, "a run that starts fast is not saved");
        Assert.That(Camera.main.fieldOfView, Is.GreaterThan(slowView + 8f));
        Assert.That(rider.position.z - Camera.main.transform.position.z, Is.LessThan(slowDistance - 0.8f));
        Assert.That(GameObject.Find("Streaks").GetComponent<ParticleSystem>().particleCount, Is.GreaterThan(10));

        Renderer[] near = GameObject.Find("Poles").GetComponentsInChildren<Renderer>()
            .Where(p => p.enabled && Mathf.Abs(p.transform.position.z - rider.position.z) < 20f).ToArray();
        Assert.That(near.Count(p => p.transform.position.x < -runner.SlopeHalfWidth), Is.InRange(4, 6), "poles on the left");
        Assert.That(near.Count(p => p.transform.position.x > runner.SlopeHalfWidth), Is.InRange(4, 6), "poles on the right");

        speed.strength = new SpeedFeel.Strengths { view = 0f, poles = 0f };
        yield return Frames(2);
        Assert.That(Camera.main.fieldOfView, Is.LessThan(slowView), "each effect can be switched off");
        Assert.That(GameObject.Find("Poles").GetComponentsInChildren<Renderer>().Any(p => p.enabled), Is.False);
    }

    [UnityTest]
    public IEnumerator Every_500_m_the_rush_jumps_up_for_a_moment_without_a_word_on_screen()
    {
        yield return Load();
        var popup = Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q<Label>("popup");
        runner.StartRun(new FixedTrack());
        Time.captureDeltaTime = 1f / 20f;
        while (runner.Sim.Distance < 495) yield return null;
        Time.captureDeltaTime = 1f / 60f;
        float before = speed.Rush, last = before, most = 0f;
        for (float s = 0f; s < 3f; s += Time.deltaTime)
        {
            yield return new WaitForEndOfFrame();
            Assert.That(speed.Rush - last, Is.LessThan(0.1f), "eased, not a jump");
            Assert.That(popup.ClassListContains("show"), Is.False, "no word");
            last = speed.Rush;
            most = Mathf.Max(most, last);
        }
        Assert.That(most, Is.GreaterThan(before + 0.25f), "the kick");
        Assert.That(speed.Rush, Is.LessThan(before + 0.05f), "is over again");
    }

    [UnityTest]
    public IEnumerator The_test_menu_stops_the_run_changes_an_effect_and_starts_a_fast_run()
    {
        yield return Load();
        VisualElement root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        runner.StartRun(new FixedTrack());
        yield return Frames(30);

        Press(root.Q<Button>("speed-open"));
        yield return Frames(2);
        double distance = runner.Sim.Distance;
        yield return Frames(30);
        Assert.That(runner.Sim.Distance, Is.EqualTo(distance), "the run stands still while the menu is open");

        Button[] rows = root.Q("speed-menu").Query<Button>().ToList().ToArray();
        Button poles = rows.First(b => b.text.StartsWith("Poles"));
        Press(poles);
        Assert.That(speed.strength.poles, Is.EqualTo(1.5f));
        Assert.That(poles.text, Is.EqualTo("Poles: 150 %"));

        Press(rows.First(b => b.text.StartsWith("Start speed")));
        Press(root.Q<Button>("speed-close"));
        yield return Frames(5);
        Assert.That(runner.Sim.Speed, Is.EqualTo(28).Within(0.2), "the speed of 1,000 m");
        Assert.That(runner.Sim.Distance, Is.GreaterThan(0).And.LessThan(10), "a new run, and it moves");
    }

    [UnityTest]
    public IEnumerator Seven_quick_taps_on_the_version_hide_and_show_the_test_menu_and_the_choice_is_kept()
    {
        yield return Load();
        yield return TapVersion(6);
        Assert.That(MenuShown, Is.True, "six taps do nothing");
        yield return new WaitForSecondsRealtime(1.1f);
        yield return TapVersion(6);
        Assert.That(MenuShown, Is.True, "a pause starts the count again");
        yield return TapVersion(1);
        Assert.That(MenuShown, Is.False, "the seventh tap hides it");

        yield return Load();
        Assert.That(MenuShown, Is.False, "still hidden after a restart");
        yield return TapVersion(7);
        Assert.That(MenuShown, Is.True, "seven more bring it back");

        Press(Root.Q<Button>("speed-open"));
        Press(Root.Q("speed-menu").Query<Button>().ToList().First(b => b.text.StartsWith("Start speed")));
        Press(Root.Q<Button>("speed-close"));
        Simulation run = runner.Sim;
        yield return TapVersion(7);
        Assert.That(runner.Sim, Is.SameAs(run), "hiding the menu after a changed start speed starts no run");
    }

    private static VisualElement Root => Object.FindAnyObjectByType<UIDocument>().rootVisualElement;

    private static bool MenuShown => Root.Q("speed-open").resolvedStyle.display == DisplayStyle.Flex;

    private static IEnumerator TapVersion(int times)
    {
        for (int i = 0; i < times; i++) Press(Root.Q<Button>("version"));
        yield return Frames(2);
    }

    private IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        runner.StartRun(); // instead of PLAY
        speed = Object.FindAnyObjectByType<SpeedFeel>();
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++) yield return null;
        yield return new WaitForEndOfFrame();
    }

    private static void Press(Button button)
    {
        using NavigationSubmitEvent press = NavigationSubmitEvent.GetPooled();
        press.target = button;
        button.SendEvent(press);
    }
}
