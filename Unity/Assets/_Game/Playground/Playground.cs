using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// Drives the test scene for the art: rides the stretch of track in a loop without rules, so nothing crashes or ends, or stands still to look around.
/// Not in the release: the assembly is compiled only for the editor and with QT_TEST, and the scene is only in the build profile Android Test.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class Playground : MonoBehaviour
{
    [SerializeField] private Transform stretch, rider;
    [SerializeField] private Camera cam;
    [SerializeField] private Light sun;
    [Tooltip("Metres after which the stretch starts again. Copies stand before and behind it, so the seam is not seen.")]
    [SerializeField] private float length = 200f;

    // ponytail: the numbers of FeelView, SpeedFeel and Follow Camera in Game.unity, copied. Move them to a shared asset if they drift apart.
    private static readonly Vector3 RideOffset = new Vector3(0f, 6f, -8f);
    private const float RidePitch = 17f, RideView = 70f, Slow = 20f, Fast = 44f, RushCurve = 0.6f, RushZoom = 14f, RushCloser = 0.18f;
    private const float Gravity = 10f, HalfWidth = 4f;

    /// <summary>Metres per second.</summary>
    public float Speed { get; set; } = 25f;
    public bool Riding { get; private set; }

    private VisualElement lookPanel, ridePanel;
    private Button mode;
    private Slider place;
    private Label frames;
    private UniversalRenderPipelineAsset quality;
    private RenderPipelineAsset qualityBefore;
    private float yaw, pitch = 15f, distance = 9f; // of the camera while looking around
    private float fall;                            // metres per second upward
    private Collider under;                        // the ramp or rail the rider stands on
    private int finger = -1;
    private int counted;
    private float countedFor, slowest;

    private void Awake()
    {
        Application.targetFrameRate = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value); // as GameRunner
        Time.timeScale = 1f; // the game's menu holds it at 0
        foreach (int copy in new[] { -1, 1, 2 }) Instantiate(stretch, Vector3.forward * (length * copy), Quaternion.identity);

        // The switches change a copy, or the editor would write them into the project's asset.
        qualityBefore = QualitySettings.renderPipeline;
        quality = Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
        QualitySettings.renderPipeline = quality;
    }

    private void OnDestroy() => QualitySettings.renderPipeline = qualityBefore;

    private void OnEnable()
    {
        VisualElement root = GetComponent<UIDocument>().rootVisualElement;
        root.style.fontSize = 36;
        root.StretchToParentSize();
        root.pickingMode = PickingMode.Position; // drags beside the panels steer or turn the camera
        root.RegisterCallback<PointerDownEvent>(e => { if (finger < 0 && e.target == root) finger = e.pointerId; });
        root.RegisterCallback<PointerMoveEvent>(e => { if (e.pointerId == finger) Drag(e.deltaPosition / root.layout.width); });
        root.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == finger) finger = -1; });
        root.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == finger) finger = -1; });

        VisualElement top = Panel(root), bottom = Panel(root);
        top.style.top = 110;
        bottom.style.bottom = 60;

        frames = new Label { style = { flexGrow = 1 } };
        top.Add(frames);
        Switch(top, "Fog", RenderSettings.fog, on => RenderSettings.fog = on);
        Switch(top, "Shadows", sun.shadows != LightShadows.None, on => sun.shadows = on ? LightShadows.Soft : LightShadows.None);
        // Both against stairs on slanted edges: four samples per pixel at an edge, and as many pixels as the phone has.
        float scaleBefore = quality.renderScale;
        int samplesBefore = quality.msaaSampleCount;
        Switch(top, "Smooth edges", false, on =>
        {
            quality.msaaSampleCount = on ? 4 : samplesBefore;
            quality.renderScale = on ? 1f : scaleBefore;
        });
#if !UNITY_EDITOR // the editor opens this scene directly
        top.Add(new Button(() => SceneManager.LoadScene(0)) { text = "Back" });
#endif

        ridePanel = new VisualElement();
        Slide(ridePanel, "Speed", 5f, 60f, Speed, v => Speed = v, "0 'm/s'");
        lookPanel = new VisualElement();
        place = Slide(lookPanel, "Place", 0f, length, rider.position.z, MoveTo, "0 'm'");
        Slide(lookPanel, "Distance", 1.5f, 60f, distance, v => distance = v, "0.0 'm'");
        mode = new Button(() => Ride(!Riding));
        foreach (VisualElement part in new[] { ridePanel, lookPanel, mode })
        {
            part.style.width = Length.Percent(100);
            bottom.Add(part);
        }
        root.Query<Button>().ForEach(button => // the default look is made for a mouse
        {
            button.style.paddingTop = button.style.paddingBottom = 24;
            button.style.backgroundColor = new Color(0.24f, 0.32f, 0.44f);
        });
        Ride(true);
    }

    public void Ride(bool riding)
    {
        Riding = riding;
        ridePanel.style.display = riding ? DisplayStyle.Flex : DisplayStyle.None;
        lookPanel.style.display = riding ? DisplayStyle.None : DisplayStyle.Flex;
        mode.text = riding ? "Stop and look around" : "Ride";
        place.value = rider.position.z;
        yaw = 0f;
    }

    /// <summary>To this place on the track. Who stops in the middle of a jump stays in the air until then.</summary>
    private void MoveTo(float z)
    {
        if (Mathf.Approximately(z, rider.position.z)) return;
        rider.position = new Vector3(rider.position.x, 0f, z);
        fall = 0f;
        under = null;
    }

    /// <param name="by">In screen widths, right and down.</param>
    private void Drag(Vector2 by)
    {
        if (Riding)
        {
            Vector3 at = rider.position;
            at.x = Mathf.Clamp(at.x + by.x * 2.6f * HalfWidth, -HalfWidth, HalfWidth); // steerRatio 1.3 per half screen, as in the game
            rider.position = at;
            return;
        }
        yaw += by.x * 180f;
        pitch = Mathf.Clamp(pitch + by.y * 120f, 2f, 89f);
    }

    private void Update()
    {
        if (Riding) Move(Time.deltaTime);

        // The faster, the wider and closer, as FeelView does it.
        float rush = Riding ? Mathf.Pow(Mathf.InverseLerp(Slow, Fast, Speed), RushCurve) : 0f;
        cam.fieldOfView = RideView + rush * RushZoom;
        Quaternion turn = Quaternion.Euler(Riding ? RidePitch : pitch, Riding ? 0f : yaw, 0f);
        cam.transform.SetPositionAndRotation(
            Riding ? rider.position + RideOffset * (1f - rush * RushCloser) : rider.position + Vector3.up - turn * Vector3.forward * distance, turn);

        CountFrames(Time.unscaledDeltaTime);
    }

    /// <summary>Along the track, up what stands in the way if it can be ridden, and through the air behind it.</summary>
    private void Move(float dt)
    {
        Vector3 at = rider.position;
        at.z += Speed * dt;
        if (at.z >= length) at.z -= length;
        // Only ramps and rails have a collider.
        Collider below = Physics.Raycast(new Vector3(at.x, at.y + 1.5f, at.z), Vector3.down, out RaycastHit hit, 10f) ? hit.collider : null;
        float ground = below ? hit.point.y : 0f;
        if (under && below != under && at.z > under.bounds.max.z) // over the end: the jump the rules give, 1 second of air per 0.7 m it climbed
        {
            float top = under.bounds.max.y, air = (top - (under is BoxCollider ? 0.2f : 0f)) / 0.7f; // the box is a rail; it starts 0.2 m up (TrackView)
            at.y = top;
            fall = Gravity * air / 2f - top / air;
        }
        at.y += (fall - Gravity * dt / 2f) * dt;
        fall -= Gravity * dt;
        under = null;
        if (at.y <= ground)
        {
            at.y = ground;
            fall = 0f;
            under = below;
        }
        rider.position = at;
    }

    private void CountFrames(float dt)
    {
        counted++;
        countedFor += dt;
        slowest = Mathf.Max(slowest, dt);
        if (countedFor < 1f) return;
        frames.text = $"{counted / countedFor:0} fps\n{slowest * 1000f:0} ms max";
        counted = 0;
        countedFor = slowest = 0f;
    }

    private static VisualElement Panel(VisualElement root)
    {
        var panel = new VisualElement
        {
            style =
            {
                position = Position.Absolute, left = 24, right = 24, paddingLeft = 24, paddingRight = 24, paddingTop = 16, paddingBottom = 16,
                flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center,
                backgroundColor = new Color(0.08f, 0.11f, 0.17f, 0.6f), color = Color.white,
            },
        };
        root.Add(panel);
        return panel;
    }

    private static void Switch(VisualElement panel, string label, bool on, Action<bool> set)
    {
        var button = new Button();
        void Show() => button.text = $"{label}: {(on ? "on" : "off")}";
        button.clicked += () => { on = !on; set(on); Show(); };
        Show();
        panel.Add(button);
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
