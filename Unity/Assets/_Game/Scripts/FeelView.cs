using Game.Core;
using Unity.Cinemachine;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Makes the run felt: camera lean, zoom and shake, a short freeze and slow motion after a hit, snow, powder and splinters, vibration.
/// Amounts are the prototype's, translated to 3D. Also moves the camera close to the rider on the menu pages and back out for a run.
/// Cosmetic only: the rules never see any of it.
/// </summary>
public sealed class FeelView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private Transform rider;
    [SerializeField] private CinemachineCamera cam;
    [SerializeField] private CinemachineFollow follow;
    [SerializeField] private ParticleSystem snow;
    [Tooltip("The soft puffs of a landing or a fall. They move along with the rider.")]
    [SerializeField] private ParticleSystem powder;
    [Tooltip("What breaks off an obstacle. The pieces fall and lie on the snow for a moment.")]
    [SerializeField] private ParticleSystem splinters;
    [SerializeField] private GroundView ground;
    [SerializeField] private SpeedFeel speed;

    [Header("Camera")]
    [Tooltip("Degrees the camera rolls into the hardest turn.")]
    [SerializeField] private float leanDegrees = 2.5f;
    [Tooltip("Degrees the field of view widens in the air.")]
    [SerializeField] private float airZoom = 5f;
    [Tooltip("Metres and degrees the camera jumps at full shake.")]
    [SerializeField] private float shakeMetres = 0.25f, shakeDegrees = 1.5f;
    [Tooltip("At full rush: degrees the view widens, share of its distance the camera comes closer, and share of the full shake it trembles.")]
    [SerializeField] private float rushZoom = 14f, rushCloser = 0.18f, rushTremble = 0.05f;

    [Header("Camera on the menu pages")]
    [Tooltip("Where the camera stands, in metres from the rider: right, up, and behind them as a negative number.")]
    [SerializeField] private Vector3 menuOffset = new Vector3(0f, 1.55f, -3.3f);
    [Tooltip("Degrees the camera looks down. More moves the rider up in the picture.")]
    [SerializeField] private float menuPitch = 15f;
    [Tooltip("Degrees of the field of view. Less brings the rider closer.")]
    [SerializeField] private float menuView = 64f;
    [Tooltip("Seconds the camera takes from the menu pages to the run's view, and back. 0 is at once.")]
    public float menuSeconds = 1f;

    [Header("Slow motion after a bail or crash")]
    [Tooltip("Seconds the picture stands still at the hit, and seconds of slow motion after it.")]
    [SerializeField] private float freezeSeconds = 0.07f, slowSeconds = 0.25f;
    [SerializeField, Range(0.05f, 1f)] private float slowScale = 0.3f;

    [Header("Particles")]
    [SerializeField] private Color sparkColor = new Color(1f, 0.6f, 0.1f);
    [Tooltip("Particles per second while grinding a rail.")]
    [SerializeField] private float sparks = 270f;
    [Tooltip("Particles per second while riding straight, and on top of it in the hardest turn.")]
    [SerializeField] private float spray = 75f, carveSpray = 360f;

    private Simulation shownRun;
    private Vector3 offset;
    private Quaternion angle;
    private float close = 1f; // 0: the run's view, 1: close to the rider on the menu pages
    private float fov, lean, zoom, shake, slowLeft, sprayDue;
    private double lastX, airtime; // of the jump that runs or has just ended

    private void Awake()
    {
        fov = cam.Lens.FieldOfView;
        offset = follow.FollowOffset;
        angle = cam.transform.localRotation;
    }

    private void OnDisable() => Time.timeScale = 1f; // global: must not outlive this scene

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun)
        {
            shownRun = sim;
            lastX = sim.X;
            shake = slowLeft = 0f;
            powder.Clear();
            splinters.Clear();
            if (runner.Waiting)
            {
                // Time stands still from here on, so nothing would ease back to the middle.
                lean = zoom = 0f;
                cam.CancelDamping();
                snow.Clear(); // or the last run's flakes would hang in the air
            }
        }
        bool raised = sim.Events.Exists(e => e.Type == EventType.Land || e.Type == EventType.Sloppy || e.Type == EventType.Bail || e.Type == EventType.Crash);
        powder.transform.position = new Vector3(rider.position.x, raised ? rider.position.y : powder.transform.position.y, rider.position.z); // it stays down when the next jump starts at once
        foreach (GameEvent e in sim.Events) React(e);
        if (runner.NewMark)
        {
            Burst(60, 3f, sparkColor);
            Vibration.Play(50);
        }
        if (sim.State == RiderState.Air) airtime = sim.AirElapsed; // after the events: a landing on a ramp starts the next jump at once

        // Slow motion and shake run on real time, or slow motion would stretch itself.
        float real = Time.unscaledDeltaTime;
        slowLeft -= real;
        shake = Mathf.Max(0f, shake - real * 3f);
        Time.timeScale = runner.Paused ? 0f : slowLeft > slowSeconds ? 0f : slowLeft > 0f ? slowScale : 1f;

        float dt = Time.deltaTime;
        float sideSpeed = dt > 0f ? (float)(sim.X - lastX) / dt : 0f; // slope half-widths per second
        lastX = sim.X;
        lean = Mathf.Lerp(lean, Mathf.Clamp(sideSpeed / 2f, -1f, 1f), 1f - Mathf.Exp(-10f * dt));
        zoom = Mathf.Lerp(zoom, sim.State == RiderState.Air ? airZoom : 0f, 1f - Mathf.Exp(-5f * dt));

        float rush = Mathf.Min(speed.Rush * speed.strength.view, 2.5f);
        float jolt = runner.Paused ? 0f : shake + Mathf.Max(0f, rush - 0.6f) * rushTremble;
        cam.Lens.Dutch = -lean * leanDegrees + Random.Range(-1f, 1f) * jolt * shakeDegrees;
        // On real time, because the game's own time stands still on the menu pages.
        close = Mathf.MoveTowards(close, runner.Waiting ? 1f : 0f, menuSeconds > 0f ? real / menuSeconds : 1f);
        float near = Mathf.SmoothStep(0f, 1f, close);
        cam.transform.localRotation = Quaternion.Slerp(angle, Quaternion.Euler(menuPitch, 0f, 0f), near);
        cam.Lens.FieldOfView = Mathf.Lerp(fov + zoom + rush * rushZoom, menuView, near);
        // Closer along the same line, so the rider keeps their place in the picture.
        follow.FollowOffset = Vector3.Lerp(offset * (1f - rush * rushCloser), menuOffset, near) + Vector3.up * (Random.Range(-1f, 1f) * jolt * shakeMetres);

        if (sim.State == RiderState.Grind)
        {
            sprayDue += sparks * dt;
            for (; sprayDue >= 1f; sprayDue--)
                Emit(new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(0.5f, 2.5f), -3f), sparkColor);
        }
        if (runner.Waiting || sim.State != RiderState.Ground || sim.Stumble > 0) return;
        float plume = speed.Rush * speed.strength.plume;
        sprayDue += (spray + carveSpray * Mathf.Abs(lean)) * (1f + 3f * plume) * dt;
        for (; sprayDue >= 1f; sprayDue--)
            Emit(new Vector3(-lean * 3f + Random.Range(-0.6f, 0.6f), Random.Range(0.8f, 2f) + plume, 0f), Snow, 1f + plume);
    }

    private void React(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch: Burst(24, 1.5f, Snow); break;
            case EventType.Grind: Burst(30, 2f, sparkColor); shake = 0.25f; Vibration.Play(20); break;
            case EventType.Pop: Burst(24, 1.5f, sparkColor); break;
            case EventType.Land: Powder(Impact); Vibration.Play(12); break;
            case EventType.Sloppy: Powder(Impact); shake = 0.35f; Vibration.Play(25); break;
            case EventType.Bail: Powder(1.4f); Hit(); break;
            case EventType.Crash:
                Powder(1.4f, 1.5f);
                Break(e.What);
                Hit();
                break;
        }
    }

    private void Hit()
    {
        shake = 1f;
        slowLeft = freezeSeconds + slowSeconds;
        Vibration.Play(70);
    }

    private Color Snow => Color.Lerp(ground.Look.spray, Color.white, 0.6f); // the crumbs have light and shade of their own

    private void Burst(int count, float speed, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 around = Random.insideUnitCircle * speed;
            Emit(new Vector3(around.x, Random.Range(0.3f, 1f) * speed, around.y), color);
        }
    }

    /// <summary>How hard a landing is: 1 after a good jump from a medium ramp, most after one from a large ramp.</summary>
    private float Impact => Mathf.Clamp((float)airtime / 1.4f, 0.5f, 1.8f);

    /// <summary>A messy cloud around and behind the board, or that many metres further ahead. A larger one is wider, not higher, or it would hide the rider.</summary>
    private void Powder(float size, float ahead = 0f)
    {
        for (int i = 0; i < 14 * size; i++)
            powder.Emit(new ParticleSystem.EmitParams
            {
                // Place and speed are measured from the rider.
                position = new Vector3(Random.Range(-0.7f, 0.7f), 0.15f, ahead + Random.Range(-1.2f, 0.3f)),
                velocity = new Vector3(Random.Range(-5f, 5f) * size, Random.Range(0.3f, 2f), Random.Range(-3.5f, 0.5f)),
                startColor = new Color(Random.value, 0f, 0f, 0.85f), // red: which shape, see Powder.shader
                startSize = Random.Range(0.7f, 1.5f) * (0.7f + 0.3f * size),
                startLifetime = Random.Range(0.4f, 0.8f),
            }, 1);
    }

    /// <summary>What a crash breaks off: pieces in the colours of the models (art/props.py).</summary>
    private void Break(ObjectType what)
    {
        Color bark = new Color32(116, 80, 58, 255), pine = new Color32(31, 122, 92, 255), wood = new Color32(168, 117, 74, 255), red = new Color32(234, 59, 82, 255);
        switch (what)
        {
            case ObjectType.Tree:
                Pieces(12, 0.6f, new Vector3(0.06f, 0.06f, 0.4f), bark);
                Pieces(12, 1.6f, new Vector3(0.18f, 0.05f, 0.26f), pine);
                for (int i = 0; i < 70; i++) // the snow on its branches comes down
                    Crumb(rider.position + new Vector3(Random.Range(-1f, 1f), Random.Range(1.6f, 3.4f), Random.Range(0.3f, 1.8f)), new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-1.2f, 0f)), Snow, 2.2f, 1.5f);
                break;
            case ObjectType.Rock: Pieces(22, 0.4f, Vector3.one * 0.15f, new Color32(86, 97, 122, 255), new Color32(59, 68, 90, 255)); break;
            case ObjectType.Rail: Burst(60, 4f, sparkColor); break;
            case ObjectType.Ramp: Pieces(24, 0.4f, new Vector3(0.09f, 0.05f, 0.42f), wood, bark); break; // its side
            default: Pieces(24, 0.6f, new Vector3(0.09f, 0.05f, 0.42f), red, new Color32(255, 241, 214, 255), wood); break; // a barrier
        }
    }

    private void Pieces(int count, float height, Vector3 size, params Color[] colours)
    {
        for (int i = 0; i < count; i++)
            splinters.Emit(new ParticleSystem.EmitParams
            {
                position = rider.position + new Vector3(0f, height, TrackView.BoardNose) + Random.insideUnitSphere * 0.35f,
                velocity = new Vector3(Random.Range(-4.5f, 4.5f), Random.Range(1.5f, 5.5f), Random.Range(-3f, 2.5f)),
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)),
                startSize3D = size * Random.Range(0.6f, 1.3f),
                startColor = colours[i % colours.Length],
                startLifetime = Random.Range(1.1f, 1.6f),
            }, 1);
    }

    /// <summary>One crumb at the board. It keeps most of the rider's speed, or it would be out of the picture at once.</summary>
    private void Emit(Vector3 velocity, Color color, float longer = 1f)
    {
        velocity.z += (float)runner.Sim.Speed * 0.8f;
        Crumb(rider.position + new Vector3(Random.Range(-0.2f, 0.2f), 0.05f, Random.Range(-0.6f, 0.2f)), velocity, color, longer);
    }

    private void Crumb(Vector3 at, Vector3 velocity, Color color, float longer, float larger = 1f) =>
        snow.Emit(new ParticleSystem.EmitParams
        {
            position = at,
            velocity = velocity,
            startColor = color,
            startSize = Mathf.Lerp(0.05f, 0.24f, Mathf.Pow(Random.value, 2.5f)) * larger, // a few large ones among many crumbs
            startLifetime = Random.Range(0.3f, 0.6f) * longer,
        }, 1);
}
