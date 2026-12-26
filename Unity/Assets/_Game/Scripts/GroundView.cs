using System;
using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Draws the ground and what the rider leaves on it: the board's track, and marks from landings and falls. Also keeps the scenery beside the track around the rider.
/// What it looks like comes from a <see cref="TerrainLook"/>. Cosmetic only: the rules never see any of it.
/// </summary>
public sealed class GroundView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private Transform rider;
    [SerializeField] private TerrainLook look;
    [Tooltip("Shows the track and the marks. Stays at the world's origin.")]
    [SerializeField] private MeshFilter marks;
    [SerializeField] private float length = 200f, behind = 20f;
    [Tooltip("What stands beside the track: Beside.prefab twice, one after the other. Empty in the art test scene, which has its own.")]
    [SerializeField] private Transform beside;

    private const float Stretch = 200f;     // metres of one Beside.prefab
    private const int Quads = 160;          // the oldest is reused; they last far longer than the camera sees them
    private const float Piece = 0.3f;       // metres of track per quad
    private const float Above = 0.01f;      // metres over the ground, so the two do not flicker
    private const float FallSeconds = 0.17f; // from the hit until the rider's back is on the ground (RiderView)

    public TerrainLook Look => look;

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
        float width = runner.SlopeHalfWidth * 2f;
        Material material = GetComponent<Renderer>().material;
        material.mainTexture = GroundTexture();
        material.mainTextureScale = new Vector2(width, length) / look.lineSpacing;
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
        marks.GetComponent<Renderer>().material.mainTexture = MarkTexture();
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

        // The ground jumps ahead by whole lines, so the pattern looks fixed to the world.
        float z = Mathf.Floor(rider.position.z / look.lineSpacing) * look.lineSpacing;
        transform.position = new Vector3(0f, 0f, z + length / 2f - behind);
        // The scenery jumps by a whole stretch, once the camera has left the first of the two.
        Vector3 at = Vector3.forward * (Mathf.Floor((rider.position.z - behind) / Stretch) * Stretch);
        if (beside && beside.position != at) beside.position = at;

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

    /// <summary>One line across the slope and eight grooves along it.</summary>
    private Texture2D GroundTexture()
    {
        const int size = 128;
        var texture = new Texture2D(size, size) { filterMode = FilterMode.Trilinear, anisoLevel = 8 };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float groove = look.grooves * (0.5f - 0.5f * Mathf.Cos(x * 8f / size * 2f * Mathf.PI));
                float line = Mathf.Clamp01(1.5f - Mathf.Abs(y - size / 2f) / 6f);
                texture.SetPixel(x, y, Color.Lerp(look.ground, look.lines, Mathf.Max(groove, line)));
            }
        texture.Apply();
        return texture;
    }

    /// <summary>Left half: the track seen from above. Right half: a dent. Both are pressed in the middle, with a rim around it.</summary>
    private Texture2D MarkTexture()
    {
        const int size = 64;
        var texture = new Texture2D(size * 2, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f) / (size / 2f) - Vector2.one;
                float angle = Mathf.Atan2(p.y, p.x);
                float uneven = 1.12f + 0.07f * Mathf.Sin(3f * angle) + 0.05f * Mathf.Sin(7f * angle + 1f);
                texture.SetPixel(x, y, Pressed(Mathf.Abs(p.x)));
                texture.SetPixel(size + x, y, Pressed(p.magnitude * uneven));
            }
        texture.Apply();
        return texture;
    }

    /// <summary>The colour at this distance from the middle of a track or dent; 1 is its outer edge.</summary>
    private Color Pressed(float distance)
    {
        Color color = Color.Lerp(look.pressed, look.rim, Mathf.InverseLerp(0.6f, 0.75f, distance));
        color.a *= Mathf.InverseLerp(0.97f, 0.8f, distance);
        return color;
    }
}
