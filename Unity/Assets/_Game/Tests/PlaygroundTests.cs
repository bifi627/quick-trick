#if UNITY_EDITOR // changes an outfit through the editor
using System.Collections;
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

/// <summary>Opens the art test from the menu, rides through it, checks that its jumps are those of the rules, and presses the buttons of its menu.</summary>
[Explicit("The art test is not in the released game. Run these when that scene or what it shows changes.")]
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
    public IEnumerator Every_button_of_the_looks_changes_something_and_the_game_as_it_is_is_one_tap_away()
    {
        yield return Open();
        VisualElement root = playground.GetComponent<UIDocument>().rootVisualElement;
        Button Named(string label) => root.Query<Button>().Where(b => b.text.StartsWith(label + ": ")).First();
        Assert.That(Shown("Rider look"), Is.EqualTo(new[] { "man" }), "starts with what the game has");
        Assert.That(Shown("Forest"), Is.EqualTo(new[] { "forest", "forest", "forest", "forest" }), "on all three stretches of scenery and the one behind the rider");
        Assert.That(Shown("Light and sky"), Is.EqualTo(new[] { "Day" }));
        Assert.That(Named("Smooth edges").text, Is.EqualTo("Smooth edges: 4x"), "read from the game's own settings");

        Hud hud = Object.FindAnyObjectByType<Hud>();
        Assert.That(hud.GetComponent<UIDocument>().rootVisualElement.Q("score").resolvedStyle.visibility, Is.EqualTo(Visibility.Hidden));
        Assert.That(hud.ScoreAt.x > 0.5f && hud.CoinAt.x > 0.5f, "coins and light fly to the right, as in the game");

        Press(Named("Forest"));
        Press(Named("Fog"));
        Assert.That(Shown("Forest"), Is.EqualTo(new[] { "some trees", "some trees", "some trees", "some trees" }));
        playground.Compare();
        Assert.That(Shown("Forest"), Is.EqualTo(new[] { "forest", "forest", "forest", "forest" }), "the game as it is");
        Assert.That(RenderSettings.fog);
        Press(Named("Light and sky"));
        playground.Compare();
        Assert.That(Shown("Forest"), Is.EqualTo(new[] { "some trees", "some trees", "some trees", "some trees" }), "back to what was chosen");
        Assert.That(Shown("Light and sky"), Is.EqualTo(new[] { "evening" }), "and to what was picked while the game was shown");
        Assert.That(RenderSettings.fog, Is.False);
        Slider fog = root.Query<Slider>().Where(s => s.lowValue == 100f && s.highValue == 300f).First();
        Assert.That(fog.value, Is.EqualTo(Object.FindAnyObjectByType<GroundView>().Sight), "the slider starts where the game has the fog");
        Press(root.Query<Button>().Where(b => b.text == "Looks").First());
        yield return null;
        yield return null;
        Assert.That(fog.Q("unity-drag-container").worldBound.width, Is.GreaterThan(root.worldBound.width * 0.7f), "wide enough for a finger");
        float today = fog.value;
        Button compare = root.Query<Button>().Where(b => b.text is "Show game" or "Show mine").First(); // pressed: from a button the slider hears of a change later
        fog.value = 290f;
        yield return null;
        Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(290f));
        Assert.That(runner.Sim.Objects.Max(o => o.Z) - runner.Sim.Distance, Is.GreaterThan(280f), "the track is filled that far here");
        Press(compare);
        yield return null;
        Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(today), "the game as it is");
        Press(compare);
        yield return null;
        Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(290f));
        Press(compare);
        fog.value = 150f; // picked while the game as it is is shown
        yield return null;
        Press(compare);
        yield return null;
        Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(150f));
        playground.ShowGame();
        yield return null;
        Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(today));
        Assert.That(Shown("Forest"), Is.EqualTo(new[] { "forest", "forest", "forest", "forest" }));

        Button[] options = root.Query<Button>().Where(b => b.text.Contains(": ")).ToList().ToArray();
        Assert.That(options.Length, Is.GreaterThanOrEqualTo(Object.FindObjectsByType<Variants>().Length + 10));
        foreach (Button button in options)
        {
            string before = button.text;
            Press(button);
            yield return null; // draws a frame with it
            Assert.That(button.text, Is.Not.EqualTo(before));
        }
    }

    [UnityTest]
    public IEnumerator Back_leads_to_a_normal_game_without_a_trace_of_the_test()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single); // closes the test another test has left open
        var settings = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        yield return Open();
        Assert.That(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline, Is.Not.SameAs(settings), "the switches change a copy");
        VisualElement root = playground.GetComponent<UIDocument>().rootVisualElement;
        foreach (Button button in root.Query<Button>().Where(b => b.text.Contains(": ")).ToList()) Press(button);
        playground.Ride(false);
        Press(root.Query<Button>().Where(b => b.text == "Back").First());
        yield return null;
        yield return null;
        Assert.That(Object.FindAnyObjectByType<Playground>() == null);
        Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
        Assert.That(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline, Is.SameAs(settings));
        Assert.That(RenderSettings.fog);
        Assert.That(Shown("Rider look").Concat(Shown("Light and sky")), Is.EqualTo(new[] { "man", "Day" }));
        runner = Object.FindAnyObjectByType<GameRunner>();
        Assert.That(runner.Waiting, "on the menu pages");
        Assert.That(Object.FindAnyObjectByType<SpeedFeel>().strength.view, Is.EqualTo(1f));
        runner.StartRun();
        yield return null;
        Assert.That(runner.Counts && Time.timeScale == 1f, "and a run counts again");
        Assert.That(Object.FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement.Q("score").resolvedStyle.visibility, Is.EqualTo(Visibility.Visible));
    }

    [UnityTest]
    public IEnumerator The_games_pause_can_be_used_and_aborting_there_leaves_the_test_too()
    {
        yield return Open();
        VisualElement game = Object.FindAnyObjectByType<PauseScreen>().GetComponent<UIDocument>().rootVisualElement;
        Button Reachable(string name)
        {
            Button button = game.Q<Button>(name);
            Assert.That(game.panel.Pick(button.worldBound.center), Is.SameAs(button), name + " gets the taps");
            return button;
        }
        Object.FindAnyObjectByType<PauseScreen>().Back(); // the back gesture
        for (int i = 0; i < 3; i++) yield return null; // laid out
        Assert.That(playground.Riding, Is.False);
        Press(Reachable("resume"));
        yield return new WaitForSecondsRealtime(3.2f);
        Assert.That(playground.Riding && !AudioListener.pause);
        VisualElement test = playground.GetComponent<UIDocument>().rootVisualElement;
        Button hold = test.Query<Button>().Where(b => b.text == "Stop and look around").First();
        Assert.That(test.panel.Pick(hold.worldBound.center), Is.SameAs(hold), "the test's menu is back");
        Press(hold);
        Assert.That(AudioListener.pause, "silent while held");
        Press(hold);
        Assert.That(playground.Riding && !AudioListener.pause);

        Object.FindAnyObjectByType<PauseScreen>().Back();
        for (int i = 0; i < 3; i++) yield return null;
        Press(Reachable("abort"));
        Press(Reachable("abort")); // asks once
        yield return null;
        yield return null;
        yield return null;
        Assert.That(Object.FindAnyObjectByType<Playground>() == null);
        Assert.That(Object.FindAnyObjectByType<GameRunner>().Waiting);
    }

    /// <summary>The versions that are drawn in the parts of the game with this name.</summary>
    private static string[] Shown(string part) => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
        .Where(one => one.name == part && one.GetComponent<Variants>() == null)
        .SelectMany(one => one.Cast<Transform>().Where(version => version.gameObject.activeSelf).Select(version => version.name)).ToArray();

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
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<RiderView>().faceSeconds = 0f; // the turn from the menu pages would count as a turn of the board
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        Press(Object.FindAnyObjectByType<SpeedMenu>().GetComponent<UIDocument>().rootVisualElement.Q<Button>("art-test"));
        yield return null;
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
            float highest = 0f, steepest = 0f, airFrames = 0f, offRamp = 100f;
            for (int frame = 0; rider.position.z < start + 200 * lap + 80; frame++)
            {
                Assert.That(frame, Is.LessThan(400), "200 m at 40 m/s take 5 s");
                yield return new WaitForEndOfFrame();
                if (!back && playground.Place is > 115f and < 125f) { back = true; runner.Sim.Step(-runner.Sim.X); } // the rail has pulled the rider aside
                if (playground.Place > 80f) continue; // the end of the lap before
                if (runner.Sim.State == RiderState.Air && airFrames++ == 0)
                    offRamp = Object.FindObjectsByType<Renderer>().Where(r => r.enabled && r.name.StartsWith("ramp_medium")).Min(r => Mathf.Abs(r.bounds.max.z - rider.position.z));
                highest = Mathf.Max(highest, rider.position.y);
                steepest = Mathf.Max(steepest, rider.forward.y);
            }
            Assert.That(highest, Is.InRange(2.95f, 3.04f), "metres: the ramp's 0.98 and the arc of 1.4 seconds"); // 0.98 + 6.3 * 6.3 / 20, and up to 0.06 more: at 40 m/s the first step ends up to 0.33 m past the lip
            Assert.That(steepest, Is.EqualTo(0.31f).Within(0.02f), "the board lies on the ramp"); // 0.98 m over 3 m
            Assert.That(airFrames / 60f, Is.EqualTo(config.MediumRamp.Air).Within(0.1), "seconds in the air");
            Assert.That(offRamp, Is.LessThan(0.7f), "a ramp is drawn where the jump starts, give or take a frame");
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
    public IEnumerator Each_object_is_drawn_once_wherever_the_held_rider_is_put()
    {
        yield return Open();
        playground.Ride(false);
        int Drawn(string model) => Object.FindObjectsByType<Renderer>().Count(r => r.enabled && r.name.StartsWith(model));
        for (float place = 95f; place <= 105f; place += 2f)
        {
            playground.Go(place, 25f);
            yield return new WaitForEndOfFrame();
            Assert.That(Drawn("rail_beam"), Is.EqualTo(runner.Sim.Objects.Count(o => o.Type == ObjectType.Rail)), $"rails at {place} m");
            Assert.That(Drawn("ramp_"), Is.EqualTo(runner.Sim.Objects.Count(o => o.Type == ObjectType.Ramp)), $"ramps at {place} m");
        }
        playground.Go(35f, 25f);
        yield return new WaitForEndOfFrame();
        Assert.That(Object.FindObjectsByType<Renderer>().Where(r => r.enabled && r.name.StartsWith("ramp_medium")).Min(r => Mathf.Abs(rider.position.z - r.bounds.max.z - 17f)),
            Is.LessThan(0.5f), "the ramp of the jump is still there, 17 m behind");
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
        Bounds rock = Object.FindObjectsByType<Renderer>().Where(r => r.enabled && r.name.StartsWith("rock_")).Select(r => r.bounds).OrderBy(b => Mathf.Abs(b.center.z - rider.position.z)).First();
        Assert.That(rider.position.z + TrackView.BoardNose, Is.EqualTo(rock.min.z).Within(0.6f), "the nose is at the rock, give or take a frame");
        for (int i = 0; i < 180; i++) yield return null;
        Assert.That(runner.Sim.State, Is.Not.EqualTo(RiderState.Over), "and the ride goes on");
        Assert.That(runner.Sim.Hearts, Is.EqualTo(3));

        playground.Go(130f, 25f); // a new ride: nothing about the crash can be asked after this
        TrackObject barrier = runner.Sim.Objects.First(o => o.Type == ObjectType.Barrier); // the next lap has one too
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
        Transform figure = rider.Find("Body/Figure"), torso = figure.Find("Hips/Torso"), board = figure.Find("Board");
        Transform look = figure.Find("Rider look");
        Variants looks = Object.FindObjectsByType<Variants>().Single(v => v.name == "Rider look");
        for (int i = 0; i < look.childCount; i++)
        {
            looks.Show(i);
            yield return new WaitForEndOfFrame();
            string name = look.GetChild(i).name;
            Transform[] bones = look.GetChild(i).GetComponentsInChildren<Transform>();
            Vector3 Bone(string bone) => bones.First(b => b.name == bone).position;
            foreach (var (side, along) in new[] { ("Left", 0.24f), ("Right", -0.24f) })
            {
                Vector3 foot = board.InverseTransformPoint(Bone(side + "Foot")); // the board lies along z, also when the trick tilts it
                Assert.That(foot.z, Is.EqualTo(along).Within(0.01f), $"{name}: {side} foot in its binding");
                Assert.That(foot.y, Is.InRange(0.08f, 0.22f), $"{name}: {side} ankle over the board");
            }
            foreach (var (side, arm) in new[] { ("Left", "ArmFront"), ("Right", "ArmBack") })
            {
                if (trick == Trick.Grab && side == "Right") continue; // that one holds the board
                Assert.That(Vector3.Angle(Bone(side + "ForeArm") - Bone(side + "Arm"), -torso.Find(arm).up), Is.LessThan(1f), $"{name}: {side} arm");
            }
            if (trick != Trick.Grab)
                Assert.That((board.localPosition, board.localRotation), Is.EqualTo((new Vector3(0f, -0.9f, 0f), Quaternion.identity)), "only the grab moves the board");
            else
                Assert.That(Vector3.Distance(Bone("RightHandIndex1"), board.TransformPoint(SkeletonRider.HoldAt)), Is.LessThan(0.05f), name + " has a hand at the board");
        }
    }

    [UnityTest]
    public IEnumerator Every_rider_wears_clothes_on_their_own_bones_and_shows_the_body_only_where_there_are_none()
    {
        yield return Open();
        Transform look = rider.Find("Body/Figure/Rider look");
        Skins.Skin[] skins = Skins.Read().artTest;
        Assert.That(look.Cast<Transform>().Select(one => one.name).ToArray(), Is.EqualTo(skins.Select(skin => skin.name).Prepend("man").ToArray()), "the game's man and the list; if not, run tools/unity.sh skins");
        foreach (Skins.Skin skin in skins) Assert.That(Skins.Wears(look.Find(skin.name), skin), skin.name + " wears what the list says; if not, run tools/unity.sh skins");
        // One without a jacket. The outfit is put on when a figure is first shown, so it can still be changed here.
        Transform cold = look.Find("woman");
        var pieces = new UnityEditor.SerializedObject(cold.GetComponent<Outfit>());
        Assert.That(pieces.FindProperty("pieces").GetArrayElementAtIndex(0).objectReferenceValue.name, Is.EqualTo("jacket_puffer"));
        pieces.FindProperty("pieces").GetArrayElementAtIndex(0).objectReferenceValue = null;
        pieces.ApplyModifiedPropertiesWithoutUndo();

        for (int i = 0; i <= look.childCount; i++)
        {
            int shown = i % look.childCount; // the first one again at the end, after one with a board of its own
            Object.FindObjectsByType<Variants>().Single(v => v.name == "Rider look").Show(shown);
            yield return new WaitForEndOfFrame();
            Transform figure = look.GetChild(shown);
            SkinnedMeshRenderer[] drawn = figure.GetComponentsInChildren<SkinnedMeshRenderer>();
            string[] worn = drawn.Where(r => r.transform.parent == figure).Select(r => r.name).ToArray();
            string[] slots = worn.Select(piece => piece.Split('_')[0]).ToArray();
            string[] body = drawn.Where(r => r.transform.parent != figure).Select(r => r.name).ToArray();
            Assert.That(slots, Is.Unique, figure.name);
            Skins.Skin chosen = skins.SingleOrDefault(skin => skin.name == figure.name); // none: the game's man
            if (chosen != null)
                Assert.That(worn, Is.EquivalentTo(chosen.Pieces.Where(piece => figure != cold || piece != "jacket_puffer").Where(piece => !chosen.pieces.Contains("hat_hood_") || !piece.StartsWith("hair_"))), figure.name + ": all pieces, but no ponytail in a hood");
            Assert.That(body, Is.EquivalentTo(new[] { "head", "jacket", "jacket_arms", "trousers", "trousers_legs", "boots", "gloves" }.Where(part =>
                !slots.Contains(part.Split('_')[0]) || (part.Contains('_') && worn.Any(piece => piece.StartsWith(part.Split('_')[0] + "_short_"))))), figure.name + ": what is drawn of the body");
            if (figure.name is "man" or "guard") Assert.That(body, Is.EqualTo(new[] { "head" }), figure.name + " has clothes all over");
            if (figure.name == "man in summer") Assert.That(body, Is.EquivalentTo(new[] { "head", "jacket_arms", "trousers_legs", "boots", "gloves" }), "bare arms, legs, feet and hands");
            Assert.That(rider.Find("Body/Figure/Board").GetComponent<MeshFilter>().sharedMesh.name,
                Is.EqualTo(string.IsNullOrEmpty(chosen?.board) ? "snowboard" : chosen.board), figure.name + ": the board of the outfit");
            foreach (SkinnedMeshRenderer one in drawn)
            {
                Assert.That(one.enabled, one.name);
                Assert.That(one.bones.Append(one.rootBone).All(bone => bone.IsChildOf(figure)), $"{figure.name}: {one.name} follows the bones of its wearer");
            }
        }
    }
}
#endif
