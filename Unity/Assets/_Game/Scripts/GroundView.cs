using System;
using Game.Core;
using Unity.Cinemachine;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Draws the ground and what the rider leaves on it: the board's track, and marks from landings and falls. Also keeps the scenery around the rider,
/// and knows how far one can see.
/// Its sizes come from a <see cref="TerrainLook"/>, how it takes the light from the materials of the ground and the marks (Snow.shader, SnowMark.shader).
/// Cosmetic only: the rules never see any of it.
/// </summary>
public sealed class GroundView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private Transform rider;
    [SerializeField] private TerrainLook look;
    [Tooltip("Shows the track and the marks. Stays at the world's origin.")]
    [SerializeField] private MeshFilter marks;
    [SerializeField] private float length = 340f, behind = 20f;
    [Tooltip("What stands beside the track: Beside.prefab three times, one after the other.")]
    [SerializeField] private Transform beside;
    [Tooltip("Mountains and clouds. They go along with the rider.")]
    [SerializeField] private Transform far;
    [Tooltip("Metres from the camera at which the fog has hidden everything.")]
    [SerializeField, Range(100f, 300f)] private float sight = 210f;
    [SerializeField] private CinemachineCamera cam;

    private const float Stretch = 200f;     // metres of one Beside.prefab
    private const float Clear = 1f / 6f;    // share of the sight that has no fog
    private const int Quads = 160;          // the oldest is reused; they last far longer than the camera sees them
    private const float Piece = 0.3f;       // metres of track per quad
    private const float Above = 0.01f;      // metres over the ground, so the two do not flicker
    private const float FallSeconds = 0.2f; // from the hit until the rider lies on the ground (RiderView)

    public TerrainLook Look => look;

    /// <summary>Metres from the camera at which the fog has hidden everything. Behind that only Far.shader and the sky are drawn, so nothing is seen to appear.</summary>
    public float Sight
    {
        get => sight;
        set
        {
            sight = value;
            RenderSettings.fogStartDistance = sight * Clear;
            RenderSettings.fogEndDistance = sight;
            cam.Lens.FarClipPlane = Camera.main.farClipPlane = sight + 5f;
        }
    }

    private readonly Vector3[] corners = new Vector3[Quads * 4];
    private readonly Vector2[] uvs = new Vector2[Quads * 4];
    private Mesh mesh;
    private int lastQuad, trackQuad;
    private bool tracking;
    private Vector3 from, fromLeft, fromRight; // where the open piece of track starts
    private Vector2 markSize;                   // of the mark that is due; zero when none is
    private float markIn;                       // seconds until then
    private Simulation shownRun;

    private void Awake()
    {
        Sight = sight;
        float width = runner.SlopeHalfWidth * 2f;
        transform.localScale = new Vector3(width / 10f, 1f, length / 10f); // Unity's plane is 10 m across

        var up = new Vector3[corners.Length];
        Array.Fill(up, Vector3.up);
        var triangles = new int[Quads * 6];
        for (int q = 0, t = 0, v = 0; q < Quads; q++, v += 4)
            foreach (int corner in new[] { 0, 2, 1, 1, 2, 3 }) triangles[t++] = v + corner;
        mesh = new Mesh();
        mesh.MarkDynamic();
        mesh.vertices = corners;
        mesh.normals = up;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        marks.sharedMesh = mesh;
    }

    // LateUpdate: after GameRunner.Update has stepped the rules and placed the rider.
    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun)
        {
            shownRun = sim;
            Array.Clear(corners, 0, corners.Length);
            tracking = false;
            markSize = Vector2.zero;
        }

        // The ground moves along; its waves stay where they are, because the shader takes them from the place in the world.
        transform.position = new Vector3(0f, 0f, rider.position.z + length / 2f - behind);
        far.position = Vector3.forward * rider.position.z;
        // The scenery jumps by a whole stretch, once the camera has left the first one.
        Vector3 at = Vector3.forward * (Mathf.Floor((rider.position.z - behind) / Stretch) * Stretch);
        if (beside.position != at) beside.position = at;

        // In front of a ramp the nose is already up on it while the tail still draws.
        float tail = rider.position.y - TrackView.BoardNose * Mathf.Sin(Mathf.Max(0f, runner.BoardPitch) * Mathf.Deg2Rad);
        bool touches = sim.State != RiderState.Air && sim.Ramp == null && sim.Rail == null && tail < 0.02f;
        foreach (GameEvent e in sim.Events)
        {
            if (e.Type == EventType.Bail || e.Type == EventType.Crash)
                (markSize, markIn) = (look.fallMark, FallSeconds);
            else if (e.Type == EventType.Land || e.Type == EventType.Sloppy)
                (markSize, markIn) = (look.landingMark * Mathf.Clamp((float)sim.AirTotal, 0.5f, 1.5f), 0f);
            else if (e.Type == EventType.Launch)
                markSize = Vector2.zero; // came down on a ramp and never touched the ground
        }
        // The rider is drawn up to one step late, so after a landing the board can still be above the ground for a frame.
        markIn -= Time.deltaTime;
        if (markSize != Vector2.zero && markIn <= 0f && touches)
        {
            Mark(markSize);
            markSize = Vector2.zero;
        }

        if (touches) Track(sim.Stumble > 0);
        else tracking = false;

        mesh.vertices = corners;
        mesh.uv = uvs;
        mesh.bounds = new Bounds(rider.position, Vector3.one * length);
    }

    /// <summary>Stretches the open piece of track to the rider, and starts the next one when it is long enough.</summary>
    private void Track(bool fallen)
    {
        Vector3 at = rider.position;
        if (!tracking)
        {
            tracking = true;
            from = fromLeft = fromRight = at; // starts as a point
            trackQuad = NextQuad();
        }
        Vector3 way = at - from;
        if (way.z < 0.01f) return; // thrown back by a crash: that ground already has its track
        float turn = Mathf.Clamp01(2f * Mathf.Abs(way.x) / way.z);
        float width = fallen ? look.fallWidth : Mathf.Lerp(look.trackWidth, look.turnWidth, turn);
        Vector3 side = new Vector3(way.z, 0f, -way.x).normalized * (width / 2f);
        SetQuad(trackQuad, fromLeft, fromRight, at - side, at + side, 0f);
        if (way.z < Piece) return;
        from = at;
        fromLeft = at - side;
        fromRight = at + side;
        trackQuad = NextQuad();
    }

    private void Mark(Vector2 size)
    {
        Vector3 x = Vector3.right * (size.x / 2f), z = Vector3.forward * (size.y / 2f), at = rider.position;
        SetQuad(NextQuad(), at - x - z, at + x - z, at - x + z, at + x + z, 0.5f);
    }

    private int NextQuad() => lastQuad = (lastQuad + 1) % Quads;

    /// <param name="u">Left edge of the picture in the texture: 0 for the track, 0.5 for a mark.</param>
    private void SetQuad(int quad, Vector3 backLeft, Vector3 backRight, Vector3 frontLeft, Vector3 frontRight, float u)
    {
        int v = quad * 4;
        corners[v] = backLeft;
        corners[v + 1] = backRight;
        corners[v + 2] = frontLeft;
        corners[v + 3] = frontRight;
        for (int i = 0; i < 4; i++)
        {
            corners[v + i].y = Above;
            corners[v + i].x = Mathf.Clamp(corners[v + i].x, -runner.SlopeHalfWidth, runner.SlopeHalfWidth); // the ground ends there
            uvs[v + i] = new Vector2(u + i % 2 * 0.5f, i / 2);
        }
    }
}
