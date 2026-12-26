using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// Drives the test scene for the art: the game's own rider, movement and tricks on the stretch of track, which repeats for ever. Nothing ends the
/// ride, and it can be held at any moment, also in the middle of a trick, to look around.
/// The menu "Looks" has a button for each graphics feature and for each object with <see cref="Variants"/>.
/// Not in the release: the assembly is compiled only for the editor and with QT_TEST, and the scene is only in the build profile Android Test.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Playground : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private RiderView riderView;
    [SerializeField] private SpeedFeel speedFeel;
    [SerializeField] private Transform stretch;
    [SerializeField] private Camera cam;
    [Tooltip("Post-processing: effects on the finished picture. Each one gets a button.")]
    [SerializeField] private Volume volume;
    [Tooltip("Metres after which the stretch starts again. Copies stand before and behind it, so the seam is not seen.")]
    [SerializeField] private float length = 200f;

    // ponytail: the numbers of FeelView and Follow Camera in Game.unity, copied. Move them to a shared asset if they drift apart.
    private static readonly Vector3 RideOffset = new Vector3(0f, 6f, -8f);
    private const float RidePitch = 17f, RideView = 70f, RushZoom = 14f, RushCloser = 0.18f;
    // The way to a place that nobody sees: longer than any jump, and than a rail when slow.
    private const float RideInSeconds = 2.7f, RideInMetres = 25f;

    /// <summary>Metres per second.</summary>
    public float Speed { get; private set; } = 25f;
    public bool Riding => !runner.Paused;
    /// <summary>Metres from the start of the stretch.</summary>
    public float Place => Mathf.Repeat((float)start + rider.position.z, length);

    /// <summary>The stretch over and over. The rules count their metres from where the ride starts, which is <c>start</c> on the stretch.</summary>
    private sealed class Loop : ITrackSource
    {
        private readonly TrackObject[] pieces;
        private readonly double length, start;
        private int next;

        public Loop(IEnumerable<TrackObject> pieces, double length, double start)
        {
            this.pieces = pieces.OrderBy(piece => piece.Z).ToArray();
            this.length = length;
            this.start = start;
        }

        public void Extend(double upTo, List<TrackObject> into)
        {
            for (; ; next++)
            {
                TrackObject o = pieces[next % pieces.Length];
                double z = o.Z + next / pieces.Length * length - start;
                if (z > upTo) return;
                if (z > 0) into.Add(new TrackObject(o.Type, o.X, z, o.Half, o.Air, length: o.Length));
            }
        }
    }

    /// <summary>A button of the menu: steps through its values.</summary>
    private sealed class Option
    {
        public string Label;
        public string[] Values;
        public int Ours, Today; // values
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
    private int[] chosen; // the value of each option, while the game of today is shown
    private Slider place;
    private Label frames;
    private UniversalRenderPipelineAsset quality;
    private RenderPipelineAsset qualityBefore;
    private readonly RunRules rules = new RunRules(heartLoss: false) { Crashes = false };
    private Transform rider;
    private Transform[] copies;
    private TrackObject[] track;
    private double start; // metres on the stretch where the rules' ride began
    private double aside; // -1 to 1: where the rider was held. A rail on the way to another place would pull them to it
    private float yaw, pitch = 15f, distance = 9f; // of the camera while looking around
    private bool widens = true;
    private int finger = -1;
    private int counted;
    private float countedFor, slowest;

    private void Awake()
    {
        rider = riderView.transform;
        riderView.FacesCamera = false;
        riderView.faceSeconds = 0f;
        track = ReadTrack().ToArray();
        copies = new[] { stretch, Instantiate(stretch), Instantiate(stretch), Instantiate(stretch) };

        // The switches change a copy, or the editor would write them into the project's asset.
        qualityBefore = QualitySettings.renderPipeline;
        quality = Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
        quality.volumeProfile = null; // the effects of Unity's template; they would come along with the first of ours
        QualitySettings.renderPipeline = quality;
    }

    private void OnDestroy() => QualitySettings.renderPipeline = qualityBefore;

    private void OnDisable()
    {
        mainThread.Dispose();
        renderThread.Dispose();
        graphicsChip.Dispose();
        runner.OnPauseButton = null;
        Time.timeScale = 1f; // global: must not outlive this scene
    }

    // Start and not Awake: by now the runner has set up its own run, which this one replaces.
    private void Start()
    {
        mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time", 30);
        renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time", 30);
        graphicsChip = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time", 30);

        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        root.style.fontSize = 34;
        root.StretchToParentSize();
        root.pickingMode = PickingMode.Position; // drags beside the panels turn the camera
        root.RegisterCallback<PointerDownEvent>(e => { if (finger < 0 && e.target == root) finger = e.pointerId; });
        root.RegisterCallback<PointerMoveEvent>(e => { if (e.pointerId == finger) Drag(e.deltaPosition / root.layout.width); });
        root.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == finger) finger = -1; });
        root.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == finger) finger = -1; });

        // All at the top: the lower part of the screen steers, as in the game. A finger that comes down on a panel is not the run's.
        var menu = new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, top = 110, left = 24, right = 24 } };
        root.Add(menu);
        VisualElement top = Panel(menu), controls = Panel(menu), looks = Panel(menu);
        looks.style.display = DisplayStyle.None;
        runner.OnPauseButton = at => root.panel.Pick(RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(at.x, Screen.height - at.y))) != root;

        frames = new Label { style = { flexGrow = 1 } };
        top.Add(frames);
        compare = new Button(Compare);
        top.Add(compare);
        top.Add(new Button(() => looks.style.display = looks.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { text = "Looks" });
#if !UNITY_EDITOR // the editor opens this scene directly
        top.Add(new Button(() => SceneManager.LoadScene(0)) { text = "Back" });
#endif
        options.Clear();
        AddVariants();
        AddFeatures();
        foreach (Option option in options)
        {
            option.Button = new Button(() =>
            {
                option.Show((option.Shown + 1) % option.Values.Length);
                if (chosen != null) chosen[options.IndexOf(option)] = option.Shown; // picked while the game of today is shown
            });
            looks.Add(option.Button);
        }
        looks.Add(new Button(() => ShowAll(today: false)) { text = "RESET" });
        looks.Query<Button>().ForEach(button => button.style.width = Length.Percent(48));
        ShowAll(today: false);

        ridePanel = new VisualElement();
        Slide(ridePanel, "Speed", 5f, 60f, Speed, v => Go(Place, v), "0 'm/s'");
        lookPanel = new VisualElement();
        place = Slide(lookPanel, "Place", 0f, length, 0f, MoveTo, "0 'm'");
        Slide(lookPanel, "Distance", 1.5f, 60f, distance, v => distance = v, "0.0 'm'");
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
    /// What the rules need to know, read from the models of the game's look, so there is one place to arrange the stretch. Coins are left out:
    /// they do not change the ride. Places are undone the way <see cref="TrackView"/> draws them.
    /// </summary>
    private IEnumerable<TrackObject> ReadTrack()
    {
        var config = new GameConfig();
        double across = runner.SlopeHalfWidth;
        IEnumerable<Transform> Models(string kind) => stretch.Find($"{kind}/{Variants.TodayName}").Cast<Transform>();
        foreach (Transform one in Models("Ramps"))
        {
            RampDef size = one.name.StartsWith("ramp_small") ? config.SmallRamp : one.name.StartsWith("ramp_medium") ? config.MediumRamp : config.LargeRamp;
            yield return new TrackObject(ObjectType.Ramp, one.position.x / across, one.position.z, size.Half, size.Air);
        }
        foreach (Transform one in Models("Rails"))
        {
            Transform beam = one.Find("rail_beam"); // one metre of model, stretched
            double metres = Math.Round(beam.forward.z * beam.localScale.z, 1);
            yield return new TrackObject(ObjectType.Rail, one.position.x / across, one.position.z, config.RailHalf, config.RailAir(metres), length: metres);
        }
        foreach (Transform one in Models("Rocks"))
            yield return new TrackObject(ObjectType.Rock, one.position.x / across, one.position.z - TrackView.BoardNose - config.RockHalf * across, config.RockHalf);
        foreach (Transform one in Models("Trees"))
            yield return new TrackObject(ObjectType.Tree, one.position.x / across, one.position.z - TrackView.BoardNose - config.TreeHalf * across, config.TreeHalf);
        // The pieces side by side are one barrier: the rules make its ends round.
        foreach (var pieces in Models("Barrier").GroupBy(one => one.position.z))
        {
            float left = pieces.Min(one => one.position.x - one.localScale.x / 2f), right = pieces.Max(one => one.position.x + one.localScale.x / 2f);
            yield return new TrackObject(ObjectType.Barrier, (left + right) / 2f / across, pieces.Key - TrackView.BoardNose - 0.2, (right - left) / 2f / across);
        }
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
        start = Mathf.Repeat(place - speed * steps * (float)Simulation.FixedStepSeconds, length);
        bool crashes = rules.Crashes;
        rules.Crashes = false; // or the way there could end at a rock
        runner.StartTrial(new Loop(track, length, start), new GameConfig { BaseSpeed = speed, MaxSpeed = speed, SpeedGain = 0, LateGain = 0, LevelInterval = double.MaxValue }, rules, x, steps);
        rules.Crashes = crashes;
        MoveStretch();
    }

    /// <summary>One copy behind the rider and two ahead. A lap moves only the copy that was passed.</summary>
    private void MoveStretch()
    {
        int lap = Mathf.FloorToInt(((float)start + rider.position.z) / length);
        for (int i = 0; i < copies.Length; i++)
            copies[i].position = Vector3.forward * (length * (i + copies.Length * Mathf.CeilToInt((lap - 1f - i) / copies.Length)) - (float)start);
    }

    /// <summary>The whole scene as the game looks now, or as we plan it.</summary>
    public void ShowAll(bool today)
    {
        foreach (Option option in options) option.Show(today ? option.Today : option.Ours);
        chosen = null;
        compare.text = "Show today";
    }

    /// <summary>Back and forth between the game of today and what is chosen in the menu.</summary>
    public void Compare()
    {
        int[] mine = chosen;
        int[] now = options.Select(option => option.Shown).ToArray();
        ShowAll(today: true);
        if (mine == null)
        {
            chosen = now;
            compare.text = "Show mine";
        }
        else for (int i = 0; i < mine.Length; i++) options[i].Show(mine[i]);
    }

    /// <summary>One button per name. The copies of the stretch have the same names, so they change together.</summary>
    private void AddVariants()
    {
        foreach (var same in FindObjectsByType<Variants>(FindObjectsInactive.Include).GroupBy(v => v.name).OrderBy(g => g.Key))
        {
            Variants[] all = same.ToArray();
            options.Add(new Option { Label = same.Key, Values = all[0].Names, Today = all[0].Today, Set = i => { foreach (Variants one in all) one.Show(i); } });
        }
    }

    private void AddFeatures()
    {
        void Add(string label, string[] values, int ours, int today, Action<int> set) =>
            options.Add(new Option { Label = label, Values = values, Ours = ours, Today = today, Set = set });
        string[] offOn = { "off", "on" };

        Light[] suns = FindObjectsByType<Light>(FindObjectsInactive.Include);
        Add("Fog", offOn, 1, 0, i => RenderSettings.fog = i == 1);
        Add("Shadows", new[] { "off", "1024", "2048", "4096" }, 3, 1, i => // pixels across the picture the sun takes of the scene
        {
            foreach (Light sun in suns) sun.shadows = i == 0 ? LightShadows.None : LightShadows.Soft;
            if (i > 0) quality.mainLightShadowmapResolution = 512 << i;
        });
        Add("Shadows up to", new[] { "50 m", "100 m" }, 1, 0, i => quality.shadowDistance = 50 << i);
        Add("Smooth edges", new[] { "off", "2x", "4x" }, 2, 0, i => quality.msaaSampleCount = 1 << i); // samples per pixel at an edge
        Add("Resolution", new[] { "80 %", "100 %", "60 %" }, 1, 0, i => quality.renderScale = new[] { 0.8f, 1f, 0.6f }[i]);
        Add("Wider when fast", offOn, 1, 1, i => widens = i == 1);

        effects.Clear();
        effects.AddRange(volume.profile.components); // the profile is a copy, as with the quality above
        foreach (VolumeComponent effect in effects) // our pick is whether it is ticked in the asset
            Add(effect.name.Replace("(Clone)", ""), offOn, effect.active ? 1 : 0, 0, i =>
            {
                effect.active = i == 1;
                // Without any effect the camera skips the extra step, which costs time even if it changes nothing.
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = effects.Any(e => e.active);
            });
    }

    public void Ride(bool riding)
    {
        aside = runner.Sim.X;
        runner.Paused = !riding;
        Time.timeScale = riding ? 1f : 0f; // in the game FeelView does this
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
        MoveStretch();

        // The faster, the wider and closer, as FeelView does it.
        float rush = Riding && widens ? speedFeel.Rush : 0f;
        cam.fieldOfView = RideView + rush * RushZoom;
        Quaternion turn = Quaternion.Euler(Riding ? RidePitch : pitch, Riding ? 0f : yaw, 0f);
        cam.transform.SetPositionAndRotation(
            Riding ? rider.position + RideOffset * (1f - rush * RushCloser) : rider.position + Vector3.up - turn * Vector3.forward * distance, turn);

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

    private static Slider Slide(VisualElement panel, string label, float from, float to, float value, Action<float> set, string format)
    {
        var text = new Label();
        var slider = new Slider(from, to) { value = value, style = { height = 90 } };
        VisualElement handle = slider.Q("unity-dragger");
        handle.style.width = handle.style.height = 70;
        handle.style.marginTop = -30; // its middle on the line
        void Show(float v) => text.text = $"{label}: {v.ToString(format)}";
        slider.RegisterValueChangedCallback(e => { set(e.newValue); Show(e.newValue); });
        Show(value);
        panel.Add(text);
        panel.Add(slider);
        return slider;
    }
}
