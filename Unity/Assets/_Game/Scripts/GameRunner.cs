using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

/// <summary>
/// Owns the run. Each frame it turns touches into steering, advances the rules in fixed steps
/// and places the rider between the last two steps. It never decides a game outcome.
/// </summary>
public sealed class GameRunner : MonoBehaviour
{
    [SerializeField] private Transform rider;
    [SerializeField] private Transform ground;

    [Header("Feel")]
    [Tooltip("Metres from the middle of the slope to its edge. The rules count sideways position in these.")]
    [SerializeField] private float slopeHalfWidth = 4f;
    [Tooltip("Slope half-widths the rider moves per screen half-width of finger travel.")]
    [SerializeField] private float steerRatio = 1.3f;
    [Tooltip("Share of the screen height, from the bottom, where a touch steers.")]
    [SerializeField, Range(0f, 1f)] private float steerZone = 0.25f;
    [Tooltip("Only for the look of a jump: height = jumpGravity * airtime squared / 8.")]
    [SerializeField] private float jumpGravity = 10f;

    [Header("Ground")]
    [SerializeField] private float groundLength = 200f;
    [SerializeField] private float groundBehind = 20f;
    [SerializeField] private float checkerSize = 2f;

    private const float MaxFrameSeconds = 0.1f; // a longer frame slows the game down instead of running a burst of steps

    public Simulation Sim { get; private set; }
    public float SlopeHalfWidth => slopeHalfWidth;

    private double accumulator;
    private double pendingDrag;
    private Vector3 previous, current;
    private int steerTouch = -1;
    private float steerLastX;
    private bool simulatedTouch;

    private void Awake()
    {
        // Android renders at 30 fps unless told otherwise (checked: Application.targetFrameRate, Unity 6000.6 docs).
        Application.targetFrameRate = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);

        var checker = new Texture2D(2, 2) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        var a = new Color(0.82f, 0.84f, 0.88f);
        var b = new Color(0.70f, 0.72f, 0.77f);
        checker.SetPixels(new[] { a, b, b, a });
        checker.Apply();
        Material material = ground.GetComponent<Renderer>().material;
        material.mainTexture = checker;
        // Unity's plane is 10 m across; the texture is two checks across.
        ground.localScale = new Vector3(slopeHalfWidth * 2f / 10f, 1f, groundLength / 10f);
        material.mainTextureScale = new Vector2(slopeHalfWidth / checkerSize, groundLength / (2f * checkerSize));

        StartRun();
    }

    private void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        // No touchscreen (editor, Windows build): the mouse acts as a finger.
        simulatedTouch = Touchscreen.current == null;
        if (simulatedTouch) TouchSimulation.Enable();
    }

    private void OnDisable()
    {
        if (simulatedTouch) TouchSimulation.Disable();
        EnhancedTouchSupport.Disable();
    }

    private void StartRun()
    {
        Sim = new Simulation(new GameConfig(), LoopTrack.GreyBox());
        accumulator = 0;
        pendingDrag = 0;
        previous = current = Snapshot();
    }

    private void Update()
    {
        bool tapped = ReadTouches();
        if (Sim.State == RiderState.Over && tapped) StartRun();

        accumulator += Mathf.Min(Time.deltaTime, MaxFrameSeconds);
        int steps = (int)(accumulator / Simulation.FixedStepSeconds);
        if (steps > 0)
        {
            double dragPerStep = pendingDrag / steps;
            pendingDrag = 0;
            for (int i = 0; i < steps; i++)
            {
                previous = current;
                Sim.Step(dragPerStep);
                current = Snapshot();
            }
            accumulator -= steps * Simulation.FixedStepSeconds;
        }
        Sim.Events.Clear(); // nothing shows events yet

        float alpha = (float)(accumulator / Simulation.FixedStepSeconds);
        rider.position = Vector3.Lerp(previous, current, alpha);

        // The ground jumps ahead by whole checker pairs, so the pattern looks fixed to the world.
        float period = 2f * checkerSize;
        float z = Mathf.Floor(rider.position.z / period) * period;
        ground.position = new Vector3(0f, 0f, z + groundLength / 2f - groundBehind);
    }

    /// <summary>Adds this frame's steering to <see cref="pendingDrag"/>. Returns true when a finger went down.</summary>
    private bool ReadTouches()
    {
        bool tapped = false;
        bool steering = false;
        foreach (Touch touch in Touch.activeTouches)
        {
            tapped |= touch.began;
            if (steering || touch.startScreenPosition.y > Screen.height * steerZone) continue;
            steering = true;
            float x = touch.screenPosition.x;
            // Own bookkeeping instead of touch.delta: several touch events can arrive within one frame.
            if (touch.touchId != steerTouch) { steerTouch = touch.touchId; steerLastX = x; }
            pendingDrag += (x - steerLastX) / (Screen.width * 0.5f) * steerRatio;
            steerLastX = x;
        }
        if (!steering) steerTouch = -1;
        return tapped;
    }

    // ponytail: world position as float from the run start. Precise to a few mm at 30 km; shift the origin if runs get longer.
    private Vector3 Snapshot()
    {
        float height = 0f;
        if (Sim.State == RiderState.Air && Sim.AirTotal > 0)
        {
            float t = (float)(Sim.AirElapsed / Sim.AirTotal);
            float top = jumpGravity * (float)(Sim.AirTotal * Sim.AirTotal) / 8f;
            height = 4f * top * t * (1f - t);
        }
        return new Vector3((float)Sim.X * slopeHalfWidth, height, (float)Sim.Distance);
    }
}
