#if UNITY_EDITOR // only the editor can load a scene that is not in the build's list
using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Rides through the art test scene, checks that its jumps are those of the rules, and presses the buttons of its menu.</summary>
public sealed class PlaygroundTests
{
    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator Every_button_of_the_looks_changes_something_and_the_whole_scene_can_look_as_today()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Playground/Playground.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        var playground = Object.FindAnyObjectByType<Playground>();
        Variants[] all = Object.FindObjectsByType<Variants>(FindObjectsInactive.Include);
        Assert.That(all.Count(v => v.name == "Rocks"), Is.EqualTo(4), "the stretch and its three copies");
        Assert.That(all.Select(Shown), Is.All.EqualTo(0), "starts with our picks");

        Variants edge = all.First(v => v.name == "Edge");
        Press(playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text.StartsWith("Edge: ")).First());
        Assert.That(Shown(edge), Is.EqualTo(1), "the button shows the next version");
        playground.Compare();
        foreach (Variants one in all) Assert.That(Shown(one), Is.EqualTo(one.Today), one.name);
        Assert.That(RenderSettings.fog, Is.False);
        Assert.That(RenderSettings.skybox.name, Is.EqualTo("Default-Skybox"));
        Variants rocks = all.First(v => v.name == "Rocks");
        Press(playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text.StartsWith("Rocks: ")).First());
        playground.Compare();
        Assert.That(Shown(edge), Is.EqualTo(1), "back to what was chosen");
        Assert.That(Shown(rocks), Is.EqualTo(2), "and to what was picked while today was shown");
        playground.ShowAll(today: false);
        Assert.That(all.Select(Shown), Is.All.EqualTo(0));

        var root = playground.GetComponent<UIDocument>().rootVisualElement;
        Button[] options = root.Query<Button>().Where(b => b.text.Contains(": ")).ToList().ToArray();
        Assert.That(options.Length, Is.GreaterThanOrEqualTo(all.Select(v => v.name).Distinct().Count() + 10));
        foreach (Button button in options)
        {
            string before = button.text;
            Press(button);
            yield return null; // draws a frame with it
            Assert.That(button.text, Is.Not.EqualTo(before));
        }
    }

    /// <summary>The place of the version that is shown; the number of versions if none is.</summary>
    private static int Shown(Variants one)
    {
        bool[] on = one.transform.Cast<Transform>().Select(t => t.gameObject.activeSelf).ToArray();
        Assert.That(on.Count(o => o), Is.LessThanOrEqualTo(1), one.name);
        return System.Array.IndexOf(on, true) is var i && i < 0 ? on.Length : i;
    }

    private static void Press(Button button)
    {
        using NavigationSubmitEvent press = NavigationSubmitEvent.GetPooled();
        press.target = button;
        button.SendEvent(press);
    }

    [UnityTest]
    public IEnumerator The_ride_jumps_off_the_ramp_starts_again_at_the_end_and_can_be_stopped()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Playground/Playground.unity", new LoadSceneParameters(LoadSceneMode.Single));
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        var playground = Object.FindAnyObjectByType<Playground>();
        Transform rider = GameObject.Find("Rider").transform;

        var config = new GameConfig();
        double lip = config.RampRise * config.MediumRamp.Air;
        Assert.That(Physics.Raycast(new Vector3(0f, 5f, 17.99f), Vector3.down, out RaycastHit hit, 10f), Is.True, "a ramp ends at 18 m");
        Assert.That(hit.point.y, Is.EqualTo(lip).Within(0.02), "height of the medium ramp's lip");

        playground.Speed = 40f;
        float highest = 0f, before = 0f, airFrames = 0f;
        for (int frame = 0; rider.position.z >= before; frame++)
        {
            Assert.That(frame, Is.LessThan(400), "200 m at 40 m/s take 5 s");
            before = rider.position.z;
            yield return null;
            if (before > 80f) continue;
            highest = Mathf.Max(highest, rider.position.y);
            if (rider.position.y > 0.01f && rider.position.z > 18f) airFrames++;
        }
        Assert.That(highest, Is.EqualTo(2.96f).Within(0.05f), "metres: the ramp's 0.98 and the arc of 1.4 seconds"); // 0.98 + 6.3 * 6.3 / 20
        Assert.That(airFrames / 60f, Is.EqualTo(config.MediumRamp.Air).Within(0.1), "seconds in the air");
        Assert.That(rider.position.z, Is.LessThan(1f), "back at the start");

        rider.position = new Vector3(0.4f, 0f, 85f); // the 20 m rail from 90 m on
        airFrames = 0f;
        for (int frame = 0; rider.position.z < 160f; frame++)
        {
            Assert.That(frame, Is.LessThan(200), "75 m at 40 m/s take 2 s");
            yield return null;
            if (rider.position.y > 0.01f && rider.position.z > 110f) airFrames++;
        }
        Assert.That(airFrames / 60f, Is.EqualTo(config.RailAir(20)).Within(0.1), "seconds in the air after the rail");

        playground.Ride(false);
        Vector3 stopped = rider.position;
        yield return null;
        yield return null;
        Assert.That(rider.position, Is.EqualTo(stopped));
    }
}
#endif
