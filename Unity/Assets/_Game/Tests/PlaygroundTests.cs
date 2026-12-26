#if UNITY_EDITOR // only the editor can load a scene that is not in the build's list
using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>Rides through the art test scene, checks that its jumps are those of the rules, and presses the buttons of its menu.</summary>
public sealed class PlaygroundTests
{
    [TearDown]
    public void Restore()
    {
        Time.captureDeltaTime = 0f;
        if (screen != null) InputSystem.RemoveDevice(screen);
        if (savedSettings != null) InputSystem.settings = savedSettings;
        screen = null;
        savedSettings = null;
    }

    [UnityTest]
    public IEnumerator Every_button_of_the_looks_changes_something_and_the_whole_scene_can_look_as_today()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Playground/Playground.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        var playground = Object.FindAnyObjectByType<Playground>();
        Variants[] all = Object.FindObjectsByType<Variants>(FindObjectsInactive.Include);
        Assert.That(all.Count(v => v.name == "Rocks"), Is.EqualTo(4), "the stretch and its three copies");
        Assert.That(all.Select(Shown), Is.All.EqualTo(0), "starts with our picks");

        Variants edge = all.First(v => v.name == "Snow bank");
        Press(playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text.StartsWith("Snow bank: ")).First());
        Assert.That(Shown(edge), Is.EqualTo(1), "the button shows the next version");
        playground.Compare();
        foreach (Variants one in all) Assert.That(Shown(one), Is.EqualTo(one.Today), one.name);
        Assert.That(RenderSettings.fog, "as in the game");
        Assert.That(RenderSettings.skybox.name, Is.EqualTo("Sky"));
        Variants rocks = all.First(v => v.name == "Rocks");
        Press(playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text.StartsWith("Rocks: ")).First());
        playground.Compare();
        Assert.That(Shown(edge), Is.EqualTo(1), "back to what was chosen");
        Assert.That(Shown(rocks), Is.EqualTo(1), "and to what was picked while today was shown");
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

    private Touchscreen screen;
    private InputSettings savedSettings;
    private Playground playground;
    private GameRunner runner;
    private Transform rider;

    private IEnumerator Open()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Playground/Playground.unity", new LoadSceneParameters(LoadSceneMode.Single));
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        playground = Object.FindAnyObjectByType<Playground>();
        runner = Object.FindAnyObjectByType<GameRunner>();
        rider = GameObject.Find("Rider").transform;
    }

    [UnityTest]
    public IEnumerator The_ride_goes_over_the_drawn_ramp_as_in_the_game_and_starts_again_at_the_end()
    {
        int saved = RunLog.Runs.Count;
        yield return Open();
        while (playground.Place < 14f) yield return null;
        Vector3[] track = GameObject.Find("Marks").GetComponent<MeshFilter>().sharedMesh.vertices;
        Assert.That(track.Max(p => p.z) - track.Where(p => p.z > 0f).Min(p => p.z), Is.GreaterThan(10f), "the board leaves its track in the snow");
        var config = new GameConfig();
        playground.Go(0f, 40f);
        float start = rider.position.z; // of the first lap
        bool back = false;
        for (int lap = 0; lap < 2; lap++)
        {
            float highest = 0f, steepest = 0f, airFrames = 0f, lip = 0f;
            for (int frame = 0; rider.position.z < start + 200 * lap + 80; frame++)
            {
                Assert.That(frame, Is.LessThan(400), "200 m at 40 m/s take 5 s");
                yield return new WaitForEndOfFrame();
                if (!back && playground.Place is > 115f and < 125f) { back = true; runner.Sim.Step(-runner.Sim.X); } // the rail has pulled the rider aside
                if (playground.Place > 80f) continue; // the end of the lap before
                if (runner.Sim.State == RiderState.Air && airFrames++ == 0) lip = rider.position.z;
                highest = Mathf.Max(highest, rider.position.y);
                steepest = Mathf.Max(steepest, rider.forward.y);
            }
            Assert.That(highest, Is.InRange(2.95f, 3.04f), "metres: the ramp's 0.98 and the arc of 1.4 seconds"); // 0.98 + 6.3 * 6.3 / 20, and up to 0.06 more: at 40 m/s the first step ends up to 0.33 m past the lip
            Assert.That(steepest, Is.EqualTo(0.31f).Within(0.02f), "the board lies on the ramp"); // 0.98 m over 3 m
            Assert.That(airFrames / 60f, Is.EqualTo(config.MediumRamp.Air).Within(0.1), "seconds in the air");
            Assert.That(Object.FindObjectsByType<Renderer>().Where(r => r.name == "ramp_medium").Min(r => Mathf.Abs(r.bounds.max.z - lip)),
                Is.LessThan(0.7f), "a ramp is drawn where the jump starts, give or take a frame");
        }
        Assert.That(runner.Counts, Is.False);
        Assert.That(RunLog.Runs.Count, Is.EqualTo(saved), "nothing is saved");
    }

    [UnityTest]
    public IEnumerator Fingers_steer_and_swipe_as_in_the_game_but_not_from_the_menu()
    {
        yield return Open();
        // As InputTestFixture does it: touches arrive although the editor has no focus, and the project's settings stay as they are.
        savedSettings = InputSystem.settings;
        InputSettings settings = Object.Instantiate(savedSettings);
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings = settings;
        screen = InputSystem.AddDevice<Touchscreen>();

        yield return Drag(1, new Vector2(0.4f, 0.1f), new Vector2(0.5f, 0.1f));
        Assert.That(runner.Sim.X, Is.GreaterThan(0.1), "steers at the bottom");
        yield return Drag(2, new Vector2(0.5f, 0.1f), new Vector2(0.4f, 0.1f));

        while (runner.Sim.State != RiderState.Air) yield return null;
        Rect bar = playground.GetComponent<UIDocument>().rootVisualElement.Query<Label>().Where(l => l.text.StartsWith("Speed")).First().parent.worldBound;
        float height = 1f - bar.center.y / playground.GetComponent<UIDocument>().rootVisualElement.worldBound.height;
        yield return Drag(3, new Vector2(0.5f, height), new Vector2(0.5f, height - 0.2f));
        Assert.That(runner.Sim.CurrentTrick, Is.Null, "a swipe that starts on the menu is none");
        yield return Drag(4, new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.5f));
        Assert.That(runner.Sim.CurrentTrick, Is.EqualTo(Trick.Flip));
    }

    /// <summary>In shares of the screen, from the bottom left.</summary>
    private IEnumerator Drag(int id, Vector2 from, Vector2 to)
    {
        foreach (var (phase, at) in new[] { (TouchPhase.Began, from), (TouchPhase.Moved, to), (TouchPhase.Ended, to) })
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = at * new Vector2(Screen.width, Screen.height) });
            for (int i = 0; i < 6; i++) yield return null;
        }
    }

    [UnityTest]
    public IEnumerator A_trick_can_be_held_in_the_middle_and_goes_on()
    {
        yield return Open();
        while (runner.Sim.State != RiderState.Air) yield return null;
        Assert.That(runner.Sim.QueueTrick(Trick.Flip));
        while (runner.Sim.TrickProgress < 0.4) yield return null;
        playground.Ride(false);
        yield return null;
        Vector3 at = rider.position;
        Quaternion turn = rider.GetChild(0).localRotation;
        Assert.That(Quaternion.Angle(turn, Quaternion.identity), Is.GreaterThan(90f), "upside down");
        for (int i = 0; i < 10; i++) yield return null;
        Assert.That(rider.position, Is.EqualTo(at));
        Assert.That(rider.GetChild(0).localRotation, Is.EqualTo(turn));
        playground.Ride(true);
        while (runner.Sim.State == RiderState.Air) yield return null;
        Assert.That(runner.Sim.Multiplier, Is.EqualTo(2), "landed clean");
    }

    [UnityTest]
    public IEnumerator A_held_rider_can_be_put_on_a_ramp_on_a_rail_and_into_a_jump()
    {
        yield return Open();
        playground.Ride(false);
        playground.Go(17f, 25f);
        yield return new WaitForEndOfFrame();
        Assert.That(playground.Place, Is.EqualTo(17f).Within(0.2f));
        Assert.That(rider.position.y, Is.EqualTo(0.65f).Within(0.08f), "two thirds up the ramp");
        Assert.That(rider.forward.y, Is.EqualTo(0.31f).Within(0.02f), "and tilted with it");
        playground.Go(35f, 25f);
        yield return new WaitForEndOfFrame();
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Air));
        Assert.That(rider.position.y, Is.GreaterThan(2f));
        Transform figure = rider.GetChild(0).GetChild(0);
        Assert.That(figure.localPosition.y, Is.GreaterThan(0.1f), "in the pose of a jump: the crouch pulls the board up");

        playground.Go(105f, 25f); // the rail pulls the rider 0.4 m to the side
        yield return new WaitForEndOfFrame();
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Grind));
        Assert.That(rider.position.x, Is.EqualTo(0.4f).Within(0.01f));
        playground.Go(10f, 25f);
        Assert.That(rider.position.x, Is.Zero.Within(0.01f), "back where they were held");
        playground.Go(105f, 25f);
        float air = 0f;
        playground.Ride(true);
        while (playground.Place < 129f) { yield return null; if (runner.Sim.State == RiderState.Air) air += Time.deltaTime; }
        Assert.That(air, Is.EqualTo(new GameConfig().RailAir(20)).Within(0.1), "seconds in the air after the rail");
    }

    [UnityTest]
    public IEnumerator Rocks_stop_the_rider_only_when_the_button_says_so()
    {
        yield return Open();
        playground.Go(66f, 25f);
        while (playground.Place < 76f) { yield return null; Assert.That(runner.Sim.Stumble, Is.Zero, "through the rock at 73 m"); }
        Press(playground.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.text == "Crashes: off").First());
        playground.Go(66f, 25f);
        while (runner.Sim.Stumble == 0) { yield return null; Assert.That(playground.Place, Is.LessThan(76f)); }
        Bounds rock = Object.FindObjectsByType<Renderer>().Where(r => r.name == "rock_c").Select(r => r.bounds).OrderBy(b => Mathf.Abs(b.center.z - rider.position.z)).First();
        Assert.That(rider.position.z + TrackView.BoardNose, Is.EqualTo(rock.min.z).Within(0.6f), "the nose is at the rock, give or take a frame");
        for (int i = 0; i < 180; i++) yield return null;
        Assert.That(runner.Sim.State, Is.Not.EqualTo(RiderState.Over), "and the ride goes on");
        Assert.That(runner.Sim.Hearts, Is.EqualTo(3));

        playground.Go(130f, 25f); // a new ride: nothing about the crash can be asked after this
        TrackObject barrier = runner.Sim.Objects.Single(o => o.Type == ObjectType.Barrier);
        Assert.That(barrier.Half * 2 * runner.SlopeHalfWidth, Is.EqualTo(3.6).Within(0.01), "metres: the four pieces are one barrier");
    }

    [UnityTest]
    public IEnumerator Every_rider_takes_the_pose_of_the_trick_and_stays_on_the_board([Values(null, Trick.Grab, Trick.Flip, Trick.SpinLeft)] Trick? trick)
    {
        yield return Open();
        while (runner.Sim.State != RiderState.Air) yield return null;
        if (trick is Trick one)
        {
            Assert.That(runner.Sim.QueueTrick(one));
            while (runner.Sim.TrickProgress < 0.4) yield return null;
        }
        else for (int i = 0; i < 20; i++) yield return null;
        playground.Ride(false);
        Transform figure = rider.Find("Body/Figure"), torso = figure.Find("Hips/Torso");
        Variants look = figure.Find("Rider look").GetComponent<Variants>();
        for (int i = 0; i < look.transform.childCount; i++)
        {
            look.Show(i);
            yield return new WaitForEndOfFrame();
            string name = look.transform.GetChild(i).name;
            Transform[] bones = look.transform.GetChild(i).GetComponentsInChildren<Transform>();
            Vector3 Bone(string bone) => figure.InverseTransformPoint(bones.First(b => b.name == bone).position); // the board lies along z, its underside at -0.9
            foreach (var (side, along) in new[] { ("Left", 0.24f), ("Right", -0.24f) })
            {
                Vector3 foot = Bone(side + "Foot");
                Assert.That(foot.z, Is.EqualTo(along).Within(0.01f), $"{name}: {side} foot in its binding");
                Assert.That(foot.y, Is.InRange(-0.82f, -0.68f), $"{name}: {side} ankle over the board");
            }
            foreach (var (side, arm) in new[] { ("Left", "ArmFront"), ("Right", "ArmBack") })
                Assert.That(Vector3.Angle(figure.TransformDirection(Bone(side + "ForeArm") - Bone(side + "Arm")), -torso.Find(arm).up), Is.LessThan(1f), $"{name}: {side} arm");
            if (trick == Trick.Grab)
                Assert.That(Bone("LeftHandIndex3").y, Is.LessThan(-0.6f), name + " has a hand at the board");
        }
    }

    [UnityTest]
    public IEnumerator Every_rider_wears_clothes_on_their_own_bones_and_shows_the_body_only_where_there_are_none()
    {
        yield return Open();
        Transform look = rider.Find("Body/Figure/Rider look");
        // One without a jacket. The outfit is put on when a figure is first shown, so it can still be changed here.
        Transform cold = look.Find("woman");
        var pieces = new UnityEditor.SerializedObject(cold.GetComponent<Outfit>());
        Assert.That(pieces.FindProperty("pieces").GetArrayElementAtIndex(0).objectReferenceValue.name, Is.EqualTo("jacket_puffer"));
        pieces.FindProperty("pieces").GetArrayElementAtIndex(0).objectReferenceValue = null;
        pieces.ApplyModifiedPropertiesWithoutUndo();

        for (int i = 0; i < look.childCount; i++)
        {
            look.GetComponent<Variants>().Show(i);
            yield return new WaitForEndOfFrame();
            Transform figure = look.GetChild(i);
            SkinnedMeshRenderer[] drawn = figure.GetComponentsInChildren<SkinnedMeshRenderer>();
            string[] slots = drawn.Where(r => r.name.Contains('_')).Select(r => r.name.Split('_')[0]).ToArray();
            string[] body = drawn.Where(r => !r.name.Contains('_')).Select(r => r.name).ToArray();
            Assert.That(slots, Is.Unique, figure.name);
            Assert.That(new[] { "trousers", "boots", "gloves", "hat", "goggles" }, Is.SubsetOf(slots), figure.name);
            Assert.That(body, Is.EquivalentTo(figure == cold ? new[] { "head", "jacket" } : new[] { "head" }), figure.name + ": what is drawn of the body");
            foreach (SkinnedMeshRenderer one in drawn)
            {
                Assert.That(one.enabled, one.name);
                Assert.That(one.bones.Append(one.rootBone).All(bone => bone.IsChildOf(figure)), $"{figure.name}: {one.name} follows the bones of its wearer");
            }
        }
    }

    /// <summary>Sky, light and scenery are the same prefabs in both scenes. The rest of the picture is set in each of them.</summary>
    [UnityTest]
    public IEnumerator The_picture_is_made_with_the_same_settings_as_in_the_game()
    {
        yield return Open();
        string here = Picture();
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        yield return null;
        Assert.That(here, Is.EqualTo(Picture()));

        static string Picture()
        {
            Light sun = RenderSettings.sun;
            var pipeline = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            return string.Join("\n", RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance,
                RenderSettings.skybox.name, RenderSettings.ambientMode, RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor,
                RenderSettings.defaultReflectionMode, sun.color, sun.intensity, sun.shadows, sun.transform.rotation, Camera.main.farClipPlane,
                UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(Camera.main).renderPostProcessing,
                Object.FindAnyObjectByType<UnityEngine.Rendering.Volume>().sharedProfile.name,
                pipeline.msaaSampleCount, pipeline.renderScale, pipeline.mainLightShadowmapResolution, pipeline.shadowDistance);
        }
    }

    /// <summary>Both scenes have a runner of their own. A number changed in one Inspector only would make the test scene lie.</summary>
    [UnityTest]
    public IEnumerator The_runner_has_the_same_numbers_as_in_the_game()
    {
        yield return Open();
        string here = Numbers(runner);
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Assert.That(here, Is.EqualTo(Numbers(Object.FindAnyObjectByType<GameRunner>())));

        static string Numbers(GameRunner one)
        {
            var all = new System.Text.StringBuilder();
            var field = new UnityEditor.SerializedObject(one).GetIterator();
            while (field.NextVisible(true))
                if (field.propertyType == UnityEditor.SerializedPropertyType.Float) all.AppendLine($"{field.name} {field.floatValue}");
            Assert.That(all.Length, Is.GreaterThan(50));
            return all.ToString();
        }
    }
}
#endif
