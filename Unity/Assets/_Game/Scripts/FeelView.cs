using Game.Core;
using Unity.Cinemachine;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Makes the run felt: camera lean, zoom and shake, slow motion after a hit, snow particles, vibration.
/// Amounts are the prototype's, translated to 3D. Also moves the camera close to the rider on the menu pages and back out for a run.
/// Cosmetic only: the rules never see any of it.
/// </summary>
public sealed class FeelView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private Transform rider;
    [SerializeField] private CinemachineCamera cam;
    [SerializeField] private CinemachineFollow follow;
    [SerializeField] private ParticleSystem snow, rings;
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
    [SerializeField] private float slowSeconds = 0.25f;
    [SerializeField, Range(0.05f, 1f)] private float slowScale = 0.3f;

    [Header("Particles")]
    [SerializeField] private Color hitColor = new Color(0.23f, 0.29f, 0.35f);
    [SerializeField] private Color coinColor = new Color(1f, 0.82f, 0.1f);
    [SerializeField] private Color sparkColor = new Color(1f, 0.6f, 0.1f);
    [Tooltip("Particles per second while grinding a rail.")]
    [SerializeField] private float sparks = 90f;
    [Tooltip("Particles per second while riding straight, and on top of it in the hardest turn.")]
    [SerializeField] private float spray = 25f, carveSpray = 120f;

    private Simulation shownRun;
    private Vector3 offset;
    private Quaternion angle;
    private float close = 1f; // 0: the run's view, 1: close to the rider on the menu pages
    private float fov, lean, zoom, shake, slowLeft, sprayDue;
    private double lastX;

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
            if (runner.Waiting)
            {
                // Time stands still from here on, so nothing would ease back to the middle.
                lean = zoom = 0f;
                cam.CancelDamping();
                rings.Clear();
                snow.Clear(); // or the last run's flakes would hang in the air
            }
        }
        foreach (GameEvent e in sim.Events) React(e);

        // Slow motion and shake run on real time, or slow motion would stretch itself.
        float real = Time.unscaledDeltaTime;
        slowLeft -= real;
        shake = Mathf.Max(0f, shake - real * 3f);
        Time.timeScale = runner.Paused ? 0f : slowLeft > 0f ? slowScale : 1f;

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
            Emit(new Vector3(-lean * 3f + Random.Range(-0.6f, 0.6f), Random.Range(0.8f, 2f) + plume, 0f), ground.Look.spray, 1f + plume);
    }

    private void React(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch: Burst(8, 1.5f, ground.Look.spray); break;
            case EventType.Grind: Burst(10, 2f, sparkColor); shake = 0.25f; Vibration.Play(20); break;
            case EventType.Pop: Burst(8, 1.5f, sparkColor); break;
            case EventType.Land: Burst(e.Score > 0 ? 24 : 12, 3f, ground.Look.spray); Vibration.Play(12); break;
            case EventType.Sloppy: Burst(16, 2.5f, ground.Look.spray); shake = 0.35f; Vibration.Play(25); break;
            case EventType.Coin: Burst(6, 2f, coinColor); Ring(0.8f, coinColor, 1.7f, 0.3f); break;
            case EventType.Bail:
            case EventType.Crash: Burst(30, 4f, hitColor); shake = 1f; slowLeft = slowSeconds; Vibration.Play(70); break;
        }
    }

    private void Burst(int count, float speed, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 around = Random.insideUnitCircle * speed;
            Emit(new Vector3(around.x, Random.Range(0.3f, 1f) * speed, around.y), color);
        }
    }

    /// <summary>A ring around the rider that grows to this many metres. It goes along with them.</summary>
    private void Ring(float height, Color color, float metres, float seconds) => rings.Emit(new ParticleSystem.EmitParams
    {
        position = rider.position + Vector3.up * height,
        velocity = Vector3.forward * (float)runner.Sim.Speed,
        startColor = color,
        startSize = metres,
        startLifetime = seconds,
    }, 1);

    /// <summary>One flake at the board. It keeps most of the rider's speed, or it would be out of the picture at once.</summary>
    private void Emit(Vector3 velocity, Color color, float longer = 1f)
    {
        velocity.z += (float)runner.Sim.Speed * 0.8f;
        snow.Emit(new ParticleSystem.EmitParams
        {
            position = rider.position + new Vector3(Random.Range(-0.2f, 0.2f), 0.05f, Random.Range(-0.6f, 0.2f)),
            velocity = velocity,
            startColor = color,
            startSize = Random.Range(0.06f, 0.16f),
            startLifetime = Random.Range(0.3f, 0.6f) * longer,
        }, 1);
    }
}
