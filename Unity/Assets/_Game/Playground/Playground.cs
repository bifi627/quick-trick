using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Unity.Cinemachine;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// The art test: a menu on top of the running game. It starts a ride on a fixed track that repeats for ever, drawn by the game itself. Nothing ends
/// the ride, and it can be held at any moment, also in the middle of a trick, to look around.
/// The menu "Looks" has a button for each graphics feature and for each part of the game with <see cref="Variants"/>. What the game has now is read
/// from it, so nothing here has to follow a change of the game.
/// The scene with this is loaded beside the game's by TEST, "Art test" (<see cref="SpeedMenu"/>). "Back" loads the game anew.
/// Not in the release: the assembly is compiled only for the editor and with QT_TEST, and the scene is only in the build profile Android Test.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Playground : MonoBehaviour
{
    /// <summary>Metres after which the track starts again.</summary>
    private const float Lap = 200f;
    // The way to a place that nobody sees: longer than any jump, and than a rail when slow.
    private const float RideInSeconds = 2.7f, RideInMetres = 25f;
    private const float SightFrom = 100f, SightTo = 300f; // metres that the slider for the fog offers

    /// <summary>Metres per second.</summary>
    public float Speed { get; private set; } = 25f;
    public bool Riding => !runner.Paused;
    /// <summary>Metres from the start of the track.</summary>
    public float Place => Mathf.Repeat((float)start + rider.position.z, Lap);

    /// <summary>One of everything, and the things that are hard to tell apart next to each other. Places in metres from the middle and from the start.</summary>
    private static IEnumerable<TrackObject> Track(GameConfig config, double across)
    {
        TrackObject At(ObjectType type, double x, double z, double half, double air = 0, double length = 0) => new TrackObject(type, x / across, z, half, air, length: length);
        TrackObject Ramp(RampDef size, double x, double z) => At(ObjectType.Ramp, x, z, size.Half, size.Air);
        TrackObject Rail(double x, double z, double length) => At(ObjectType.Rail, x, z, config.RailHalf, config.RailAir(length), length);
        yield return Ramp(config.MediumRamp, 0, 18);
        yield return Ramp(config.SmallRamp, -2, 62);
        yield return Ramp(config.LargeRamp, 1.8, 62);
        yield return Ramp(config.SmallRamp, 0, 130);
        yield return Ramp(config.LargeRamp, 1.2, 174);
        yield return Rail(0.4, 90, 20);
        yield return Rail(-1.8, 150, 14);
        yield return At(ObjectType.Barrier, -2, 138, 1.8 / across);
        foreach (var (x, z) in new[] { (2.2, 24), (0.6, 38), (0, 72), (-2.4, 96), (1.2, 142), (-2.8, 187), (3.2, 192) }) yield return At(ObjectType.Rock, x, z, config.RockHalf);
        foreach (var (x, z) in new[] { (-3, 8), (-1.68, 30), (2.48, 78), (-2.8, 82), (3, 102), (2, 156), (-1, 180) }) yield return At(ObjectType.Tree, x, z, config.TreeHalf);
        for (int i = 0; i < 5; i++)
        {
            yield return At(ObjectType.Coin, -1.2 + 0.6 * i, 44 + 2.4 * i, config.CoinHalf);
            yield return At(ObjectType.Coin, 0.4 - 0.4 * i, 114 + 2.4 * i, config.CoinHalf);
        }
    }

    /// <summary>The track over and over. The rules count their metres from where the ride starts, which is <c>start</c> on the track.</summary>
    private sealed class Loop : ITrackSource
    {
        private readonly TrackObject[] pieces;
        private readonly double start;
        private int next;

        public Loop(IEnumerable<TrackObject> pieces, double start)
        {
            this.pieces = pieces.OrderBy(piece => piece.Z).ToArray();
            this.start = start;
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            for (; ; next++)
            {
                TrackObject o = pieces[next % pieces.Length];
                double z = o.Z + next / pieces.Length * Lap - start;
                if (z > upTo) return;
                if (z > 0) into.Add(new TrackObject(o.Type, o.X, z, o.Half, o.Air, length: o.Length));
            }
        }

        public void Peek(double upTo, List<TrackObject> into) { } // the rules already hold all that can be seen, see SpawnAhead in Go
    }

    /// <summary>A button of the menu: steps through its values.</summary>
    private sealed class Option
    {
        public string Label;
        public string[] Values;
        public int Today; // the value the game has
        public Action<int> Set;
        public Button Button;
        public int Shown { get; private set; }

        public void Show(int value)
        {
            Shown = value;
            Set(value);
            if (Button != null) Button.text = $"{Label}: {Values[value]}";
        }
    }

    private readonly List<Option> options = new List<Option>();
    private readonly List<VolumeComponent> effects = new List<VolumeComponent>();
    private ProfilerRecorder mainThread, renderThread, graphicsChip;
    private VisualElement lookPanel, ridePanel;
    private Button mode, compare;
    private int[] chosen; // the value of each option, while the game as it is is shown
    [Header("Flying bits")]
    [SerializeField] private Mesh lump;
    [SerializeField] private Material lumps, puffs;

    private Slider place, sight;
    private Action<float> showSight;
    private GroundView ground;
    private float gameSight, chosenSight;
    private Label frames;
    private UniversalRenderPipelineAsset quality;
    private RenderPipelineAsset qualityBefore;
    private GameRunner runner;
    private SpeedFeel speedFeel;
    private Camera cam;
    private CinemachineBrain brain; // moves the camera while riding
    private readonly RunRules rules = new RunRules(heartLoss: false) { Crashes = false };
    private Transform rider;
    private double start; // metres on the track where the rules' ride began
    private double aside; // -1 to 1: where the rider was held. A rail on the way to another place would pull them to it
    private float yaw, pitch = 15f, distance = 9f; // of the camera while looking around
    private VisualElement menu, popup; // popup: the game's word for a landing
    private VisualElement pauseScreen; // the game's, which opens with the back gesture
    private int finger = -1;
    private int counted;
    private float countedFor, slowest;

    private void Awake()
    {
        runner = FindAnyObjectByType<GameRunner>();
        if (!runner) // Play was pressed in this scene
        {
            Debug.LogError("The art test runs on top of the game: open Game.unity, press Play, then TEST and \"Art test\".");
            enabled = false;
            return;
        }
        rider = FindAnyObjectByType<RiderView>().transform;
        speedFeel = FindAnyObjectByType<SpeedFeel>();
        ground = FindAnyObjectByType<GroundView>();
        gameSight = ground.Sight;
        cam = Camera.main;
        brain = cam.GetComponent<CinemachineBrain>();

        // The switches change a copy, or the editor would write them into the project's asset.
        qualityBefore = QualitySettings.renderPipeline;
        quality = Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
        QualitySettings.renderPipeline = quality;
    }

    private void OnDestroy()
    {
        if (quality) QualitySettings.renderPipeline = qualityBefore;
    }

    private void OnDisable()
    {
        mainThread.Dispose();
        renderThread.Dispose();
        graphicsChip.Dispose();
    }

    private void Start()
    {
        mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time", 30);
        renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time", 30);
        graphicsChip = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time", 30);

        // The menu stands where the game has its numbers. The word for each landing stays.
        VisualElement game = FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement;
        foreach (string name in new[] { "hearts", "score", "numbers", "pause", "speed-open", "speed-menu" }) game.Q(name).style.display = DisplayStyle.None;
        pauseScreen = game.Q("pause-screen");
        popup = game.Q("popup");

        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        root.style.fontSize = 34;
        root.StretchToParentSize();
        root.pickingMode = PickingMode.Position; // drags beside the panels turn the camera
        root.RegisterCallback<PointerDownEvent>(e => { if (finger < 0 && e.target == root) finger = e.pointerId; });
        root.RegisterCallback<PointerMoveEvent>(e => { if (e.pointerId == finger) Drag(e.deltaPosition / root.layout.width); });
        root.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == finger) finger = -1; });
        root.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == finger) finger = -1; });

        // All at the top: the lower part of the screen steers, as in the game. A finger that comes down on a panel is not the run's.
        menu = new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, top = 110, left = 24, right = 24 } };
        root.Add(menu);
        VisualElement top = Panel(menu), controls = Panel(menu), looks = Panel(menu);
        looks.style.display = DisplayStyle.None;
        runner.OnPauseButton = at => root.panel.Pick(RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(at.x, Screen.height - at.y))) != root;

        frames = new Label { style = { flexGrow = 1 } };
        top.Add(frames);
        compare = new Button(Compare);
        top.Add(compare);
        top.Add(new Button(() => looks.style.display = looks.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { text = "Looks" });
        top.Add(new Button(Back) { text = "Back" });
        options.Clear();
        ExtendBack();
        AddVariants();
        AddFeatures();
        foreach (Option option in options)
        {
            option.Button = new Button(() =>
            {
                option.Show((option.Shown + 1) % option.Values.Length);
                if (chosen != null) chosen[options.IndexOf(option)] = option.Shown; // picked while the game as it is is shown
            });
            looks.Add(option.Button);
        }
        sight = Slide(looks, "Fog hides all at", SightFrom, SightTo, ground.Sight, v =>
        {
            ground.Sight = v;
            if (chosen != null) chosenSight = v; // picked while the game as it is is shown
        }, "0 'm'", out showSight);
        looks.Add(new Button(ShowGame) { text = "RESET" });
        looks.Query<Button>().ForEach(button => button.style.width = Length.Percent(48));
        ShowGame();

        ridePanel = new VisualElement();
        Slide(ridePanel, "Speed", 5f, 60f, Speed, v => Go(Place, v), "0 'm/s'", out _);
        lookPanel = new VisualElement();
        place = Slide(lookPanel, "Place", 0f, Lap, 0f, MoveTo, "0 'm'", out _);
        Slide(lookPanel, "Distance", 1.5f, 60f, distance, v => distance = v, "0.0 'm'", out _);
        mode = new Button(() => Ride(!Riding));
        Button crashes = null;
        crashes = new Button(() =>
        {
            rules.Crashes = !rules.Crashes;
            crashes.text = rules.Crashes ? "Crashes: on" : "Crashes: off";
        }) { text = "Crashes: off" };
        foreach (VisualElement part in new[] { ridePanel, lookPanel, mode, crashes })
        {
            part.style.width = Length.Percent(part is Button ? 48 : 100);
            controls.Add(part);
        }
        root.Query<Button>().ForEach(button => // the default look is made for a mouse
        {
            button.style.paddingTop = button.style.paddingBottom = 24;
            button.style.backgroundColor = new Color(0.24f, 0.32f, 0.44f);
        });
        Go(0f, Speed);
        Ride(true);
    }

    /// <summary>
    /// Starts the ride again so that the rider is at this place now, at this speed and as far to the side as before. The rules cannot jump
    /// there, so the rider has ridden the last stretch up to it, which nobody sees. A rail on that stretch still pulls them to it.
    /// </summary>
    public void Go(float place, float speed)
    {
        Speed = speed;
        double x = Riding ? runner.Sim.X : aside;
        int steps = Mathf.CeilToInt(Mathf.Max(RideInSeconds, RideInMetres / speed) / (float)Simulation.FixedStepSeconds);
        start = Mathf.Repeat(place - speed * steps * (float)Simulation.FixedStepSeconds, Lap);
        bool crashes = rules.Crashes;
        rules.Crashes = false; // or the way there could end at a rock
        var config = new GameConfig { BaseSpeed = speed, MaxSpeed = speed, SpeedGain = 0, LateGain = 0, LevelInterval = double.MaxValue, SpawnAhead = SightTo + 10, DespawnBehind = 60 }; // what was passed is still there for the look back
        runner.StartTrial(new Loop(Track(config, runner.SlopeHalfWidth), start), config, rules, x, steps);
        rules.Crashes = crashes;
    }

    private void Back() => SceneManager.LoadScene("Game");

    /// <summary>Everything as the game has it.</summary>
    public void ShowGame()
    {
        foreach (Option option in options) option.Show(option.Today);
        SetSight(gameSight);
        chosen = null;
        compare.text = "Show game";
    }

    /// <summary>Back and forth between the game as it is and what is chosen in the menu.</summary>
    public void Compare()
    {
        int[] mine = chosen;
        int[] now = options.Select(option => option.Shown).ToArray();
        float mySight = mine == null ? sight.value : chosenSight;
        ShowGame();
        if (mine == null)
        {
            chosen = now;
            chosenSight = mySight;
            compare.text = "Show mine";
        }
        else
        {
            for (int i = 0; i < mine.Length; i++) options[i].Show(mine[i]);
            SetSight(mySight);
        }
    }

    private void SetSight(float metres)
    {
        ground.Sight = metres;
        showSight(metres);
    }

    /// <summary>The game ends its slope a little behind the rider, where only the camera of this test looks.</summary>
    private static void ExtendBack()
    {
        Transform beside = GameObject.Find("/Beside").transform, ground = FindAnyObjectByType<GroundView>().transform;
        Instantiate(beside.GetChild(0), beside, false).localPosition = Vector3.back * (beside.GetChild(1).localPosition.z - beside.GetChild(0).localPosition.z);
        var more = new GameObject("Ground behind", typeof(MeshFilter), typeof(MeshRenderer)).transform;
        more.SetParent(ground, false);
        more.localPosition = Vector3.back * 10f; // the length of Unity's plane
        more.GetComponent<MeshFilter>().sharedMesh = ground.GetComponent<MeshFilter>().sharedMesh;
        more.GetComponent<Renderer>().sharedMaterial = ground.GetComponent<Renderer>().sharedMaterial;
    }

    private void AddVariants()
    {
        foreach (Variants one in FindObjectsByType<Variants>(FindObjectsInactive.Include).OrderBy(v => v.name))
        {
            one.Join();
            options.Add(new Option { Label = one.name, Values = one.Names, Set = one.Show });
        }
    }

    private void AddFeatures()
    {
        // What the game has now is the value to start from. One that is not in the list is put before it.
        void Add(string label, float[] values, Func<float> get, Action<float> set, Func<float, string> text)
        {
            if (!values.Contains(get())) values = values.Prepend(get()).ToArray();
            options.Add(new Option { Label = label, Values = values.Select(text).ToArray(), Today = Array.IndexOf(values, get()), Set = i => set(values[i]) });
        }
        void Switch(string label, Func<bool> get, Action<bool> set) => Add(label, new[] { 0f, 1f }, () => get() ? 1f : 0f, v => set(v > 0f), v => v > 0f ? "on" : "off");

        Light[] suns = FindObjectsByType<Light>(FindObjectsInactive.Include);
        Switch("Fog", () => RenderSettings.fog, on => RenderSettings.fog = on);
        Add("Shadows", new[] { 0f, 1024f, 2048f, 4096f }, () => quality.mainLightShadowmapResolution, v => // pixels across the picture the sun takes of the scene
        {
            foreach (Light sun in suns) sun.shadows = v == 0f ? LightShadows.None : LightShadows.Soft;
            if (v > 0f) quality.mainLightShadowmapResolution = (int)v;
        }, v => v == 0f ? "off" : $"{v}");
        Add("Shadows up to", new[] { 50f, 100f, 200f, 320f }, () => quality.shadowDistance, v => quality.shadowDistance = v, v => $"{v} m");
        Add("Smooth edges", new[] { 1f, 2f, 4f }, () => quality.msaaSampleCount, v => quality.msaaSampleCount = (int)v, v => v == 1f ? "off" : $"{v}x"); // samples per pixel at an edge
        Add("Resolution", new[] { 0.6f, 0.8f, 1f }, () => quality.renderScale, v => quality.renderScale = v, v => $"{v * 100f:0} %");
        Add("Wider when fast", new[] { 0f, 1f }, () => speedFeel.strength.view, v => speedFeel.strength.view = v, v => v == 0f ? "off" : $"{v * 100f:0} %");

        options.Add(new Option { Label = "Flying bits", Values = new[] { "squares", "lumps", "puffs" }, Set = ShowBits });

        effects.Clear();
        effects.AddRange(FindAnyObjectByType<Volume>().profile.components); // the profile is a copy, as with the quality above
        foreach (VolumeComponent effect in effects)
            Switch(effect.name.Replace("(Clone)", ""), () => effect.active, on =>
            {
                effect.active = on;
                // Without any effect the camera skips the extra step, which costs time even if it changes nothing.
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = effects.Any(e => e.active);
            });
    }

    private Material squares;

    /// <summary>What snow, sparks and coins throw around: flat squares as the game has them, small lumps with light on them, or soft clouds.</summary>
    private void ShowBits(int kind)
    {
        ParticleSystem bits = GameObject.Find("/Snow").GetComponent<ParticleSystem>();
        var look = bits.GetComponent<ParticleSystemRenderer>();
        if (!squares) squares = look.sharedMaterial;
        look.renderMode = kind == 1 ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
        look.mesh = kind == 1 ? lump : null;
        look.alignment = kind == 1 ? ParticleSystemRenderSpace.World : ParticleSystemRenderSpace.View;
        look.sharedMaterial = kind == 0 ? squares : kind == 1 ? lumps : puffs;

        var size = bits.sizeOverLifetime;
        size.enabled = kind > 0;
        size.size = kind == 1
            ? new ParticleSystem.MinMaxCurve(1.6f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 0.9f), new Keyframe(1f, 0f)))
            : new ParticleSystem.MinMaxCurve(5f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));
        var colour = bits.colorOverLifetime;
        colour.enabled = kind == 2;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var turn = bits.rotationOverLifetime;
        turn.enabled = kind == 1;
        turn.separateAxes = true;
        turn.x = turn.y = turn.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
    }

    public void Ride(bool riding)
    {
        aside = runner.Sim.X;
        runner.Paused = !riding;
        AudioListener.pause = !riding; // or a rail's scrape would go on
        brain.enabled = riding;
        popup.style.visibility = riding ? Visibility.Visible : Visibility.Hidden; // it would stay over the rider
        ridePanel.style.display = riding ? DisplayStyle.Flex : DisplayStyle.None;
        lookPanel.style.display = riding ? DisplayStyle.None : DisplayStyle.Flex;
        mode.text = riding ? "Stop and look around" : "Ride";
        place.value = Place;
        yaw = 0f;
    }

    /// <summary>To this place on the track. Who stops in the middle of a trick stays in it until then.</summary>
    private void MoveTo(float z)
    {
        if (!Mathf.Approximately(z, Place)) Go(z, Speed);
    }

    /// <param name="by">In screen widths, right and down.</param>
    private void Drag(Vector2 by)
    {
        if (Riding) return; // the runner reads the fingers itself
        yaw += by.x * 180f;
        pitch = Mathf.Clamp(pitch + by.y * 120f, 2f, 89f);
    }

    // LateUpdate: after GameRunner.Update has placed the rider.
    private void LateUpdate()
    {
        if (runner.Waiting) { Back(); return; } // the back gesture opens the game's pause, and ABORT RUN there leads here
        // While that is open, this one is gone: it lies over the game's and would take its taps.
        bool pause = pauseScreen.ClassListContains("show");
        VisualElement root = menu.parent;
        if (pause) finger = -1; // a hidden element does not hear that it is lifted
        root.style.display = pause ? DisplayStyle.None : DisplayStyle.Flex;
        if (!Riding && !pause)
        {
            Quaternion turn = Quaternion.Euler(pitch, yaw, 0f);
            cam.transform.SetPositionAndRotation(rider.position + Vector3.up - turn * Vector3.forward * distance, turn);
        }
        CountFrames(Time.unscaledDeltaTime);
    }

    private void CountFrames(float dt)
    {
        counted++;
        countedFor += dt;
        slowest = Mathf.Max(slowest, dt);
        if (countedFor < 1f) return;
        // The work in a frame, without the wait for the display. While it stays under the time a frame has, there is room for more.
        double cpu = Math.Max(Milliseconds(mainThread), Milliseconds(renderThread)), gpu = Milliseconds(graphicsChip);
        frames.text = $"{counted / countedFor:0} fps, longest {slowest * 1000f:0} ms\n"
            + $"CPU {cpu:0.0}, GPU {(gpu > 0 ? gpu.ToString("0.0") : "?")} of {1000f / Application.targetFrameRate:0.0} ms";
        counted = 0;
        countedFor = slowest = 0f;
    }

    /// <summary>The average of the last frames.</summary>
    private static double Milliseconds(ProfilerRecorder recorder)
    {
        double sum = 0;
        for (int i = 0; i < recorder.Count; i++) sum += recorder.GetSample(i).Value;
        return recorder.Count > 0 ? sum / recorder.Count / 1e6 : 0; // nanoseconds
    }

    private static VisualElement Panel(VisualElement root)
    {
        var panel = new VisualElement
        {
            style =
            {
                marginBottom = 12, paddingLeft = 24, paddingRight = 24, paddingTop = 16, paddingBottom = 16,
                flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center,
                backgroundColor = new Color(0.08f, 0.11f, 0.17f, 0.6f), color = Color.white,
            },
        };
        root.Add(panel);
        return panel;
    }

    /// <param name="show">Moves the slider from code without calling <paramref name="set"/>. After a tap on a button, a change of its value would only arrive later.</param>
    private static Slider Slide(VisualElement panel, string label, float from, float to, float value, Action<float> set, string format, out Action<float> show)
    {
        var text = new Label();
        var slider = new Slider(from, to) { value = value, style = { height = 90 } };
        VisualElement handle = slider.Q("unity-dragger");
        handle.style.width = handle.style.height = 70;
        handle.style.marginTop = -30; // its middle on the line
        void Show(float v) => text.text = $"{label}: {v.ToString(format)}";
        slider.RegisterValueChangedCallback(e => { set(e.newValue); Show(e.newValue); });
        Show(value);
        show = v => { slider.SetValueWithoutNotify(v); Show(v); };
        var line = new VisualElement { style = { width = Length.Percent(100) } }; // or a panel that wraps would make it as narrow as it can
        line.Add(text);
        line.Add(slider);
        panel.Add(line);
        return slider;
    }
}
