using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;
using Random = UnityEngine.Random;

/// <summary>
/// What tricks and coins do with light: a trail from both ends of the board while a trick runs, a pulse of light that carries the points of a landing to the score,
/// a short band of light over the rider for a coin. The trail grows with each step of the multiplier; at the highest the board blazes and stars twinkle around it.
/// Cosmetic only: the rules never see any of it.
/// </summary>
[DefaultExecutionOrder(200)] // after RiderView and SkeletonRider have posed the rider
public sealed class TrickView : MonoBehaviour
{
    /// <summary>The colour of each step of the multiplier, from x1: it heats up from blue to red, and gold is for the highest only.</summary>
    public static readonly Color[] Steps =
    {
        new Color(0.25f, 0.65f, 1f), new Color(0.45f, 0.35f, 1f), new Color(0.85f, 0.2f, 0.85f), new Color(1f, 0.25f, 0.2f), new Color(1f, 0.82f, 0.1f),
    };

    [SerializeField] private GameRunner runner;
    [SerializeField] private RiderView rider;
    [SerializeField] private Hud hud;
    [Tooltip("Shows the trail and the pulse. Stays at the world's origin.")]
    [SerializeField] private MeshFilter trail;
    [SerializeField] private Material shine, blaze;
    [SerializeField] private Color gold = new Color(1f, 0.82f, 0.1f), orange = new Color(1f, 0.42f, 0f);
    [Tooltip("Seconds of the band of light for a coin, and of the pulse on its way to the score.")]
    [SerializeField] private float coinSeconds = 0.2f, pulseSeconds = 0.4f;
    [Tooltip("Stars in a second at the highest multiplier in the air, and how much stronger stars and halo are on the ground, where snow hides part of the board.")]
    [SerializeField] private float starRate = 55f, onGround = 1.6f;

    private const float Depth = 5f;         // metres from the camera to the pulse
    private const float Along = 0.75f;      // share of the rider's speed that the trail keeps, or it would be behind the camera at once
    private const float BoardEnd = 0.72f;   // metres from the board's middle

    private struct Point { public Vector3 Nose, Tail; public float Age; public Color Colour; public bool First; }
    private struct Star { public Vector3 At, Speed; public float Age, Life, Size; public Color Colour; }
    private struct Pulse { public Vector3 From; public float Age; public Color Colour; public float Size; public int Points; }

    private readonly List<Point> points = new List<Point>();
    private readonly List<Pulse> pulses = new List<Pulse>();
    private readonly List<Star> stars = new List<Star>();
    private readonly List<Vector3> corners = new List<Vector3>();
    private readonly List<Vector2> across = new List<Vector2>(); // -1 to 1 where the edges are soft, 0 where they are not
    private readonly List<Color> colours = new List<Color>();
    private readonly List<int> triangles = new List<int>();
    private Mesh mesh;
    private Simulation shownRun;
    private bool drawing;
    private Renderer board;
    private Renderer[] parts; // of the rider
    private Material coinLight, boardLight;
    private float coinLeft, starsDue;
    private bool coinLit, boardLit;

    private void Awake()
    {
        mesh = new Mesh();
        mesh.MarkDynamic();
        trail.sharedMesh = mesh;
        coinLight = Instantiate(shine);
        coinLight.SetColor("_Color", new Color(gold.r, gold.g, gold.b, 0.5f));
        boardLight = Instantiate(blaze);
    }

    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun)
        {
            shownRun = sim;
            points.Clear();
            pulses.Clear();
            stars.Clear();
            coinLeft = 0f;
        }
        int step = Mathf.Min(sim.Multiplier, Steps.Length);
        Color colour = Steps[step - 1];
        bool peak = step >= runner.Config.MultMax;

        foreach (GameEvent e in sim.Events)
            if (e.Type == EventType.Coin && coinLeft <= 0f) coinLeft = coinSeconds; // in a line of coins each band reaches the head

        corners.Clear();
        across.Clear();
        colours.Clear();
        triangles.Clear();
        DrawTrail(sim, step, colour);
        for (int i = pulses.Count - 1; i >= 0; i--) DrawPulse(i);
        float strength = sim.State == RiderState.Air ? 1f : onGround;
        Sparkle(peak ? starRate * strength : 0f, strength);
        if (peak) DrawHalo(colour, strength);
        mesh.Clear();
        mesh.SetVertices(corners);
        mesh.SetUVs(0, across);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);

        LightCoin();
        LightBoard(peak, colour);
    }

    private void DrawTrail(Simulation sim, int step, Color colour)
    {
        float dt = Time.deltaTime, grown = Mathf.Min(step, 4), life = 0.2f + 0.05f * grown, wide = 0.05f + 0.025f * grown; // wider would hide the board that blazes at x5
        Vector3 drift = Vector3.forward * ((float)sim.Speed * Along * dt);
        for (int i = 0; i < points.Count; i++)
        {
            Point p = points[i];
            p.Age += dt;
            p.Nose += drift;
            p.Tail += drift;
            points[i] = p;
        }
        while (points.Count > 0 && points[0].Age > life) points.RemoveAt(0); // the oldest are first
        bool trick = sim.CurrentTrick != null;
        if (trick && dt > 0f)
            points.Add(new Point
            {
                Nose = rider.Board.TransformPoint(0f, 0.05f, BoardEnd),
                Tail = rider.Board.TransformPoint(0f, 0.05f, -BoardEnd),
                Colour = colour,
                First = !drawing,
            });
        if (dt > 0f) drawing = trick;

        Vector3 eye = Camera.main.transform.position;
        Ribbon(p => p.Nose);
        Ribbon(p => p.Tail);

        void Ribbon(Func<Point, Vector3> end)
        {
            for (int i = 0; i < points.Count; i++)
            {
                int from = points[i].First || i == 0 ? i : i - 1, to = i + 1 < points.Count && !points[i + 1].First ? i + 1 : i;
                float left = 1f - points[i].Age / life; // 1 at the board, 0 at the end
                Color c = points[i].Colour;
                c.a = Mathf.Min(1f, 2f * left);
                Vector3 at = end(points[i]);
                Across(at, end(points[to]) - end(points[from]), eye, wide * left, c, 0f, from != i);
            }
        }
    }

    private void OnEnable() => hud.Paid += Send;
    private void OnDisable() => hud.Paid -= Send;

    private void Send(GameEvent landing) => pulses.Add(new Pulse
    {
        From = At(hud.ComboAt),
        Colour = Steps[Mathf.Min(landing.Multiplier, Steps.Length) - 1], // the one that was paid: the landing has raised it already
        Size = Mathf.Min(1f + 0.2f * landing.Count, 1.8f),
        Points = landing.Score,
    });

    private static Vector3 At(Vector2 place) => new Vector3(place.x, place.y, Depth);

    /// <summary>Stars with four points that twinkle around the board and stay behind it.</summary>
    private void Sparkle(float rate, float spread)
    {
        float dt = Time.deltaTime;
        starsDue += rate * dt;
        for (; starsDue >= 1f; starsDue--)
            stars.Add(new Star
            {
                At = rider.Board.TransformPoint(Random.Range(-0.45f, 0.45f) * spread, Random.Range(0f, 0.6f), Random.Range(-1f, 0.9f)),
                Speed = new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(0.2f, 1.4f), (float)runner.Sim.Speed * Random.Range(0.86f, 1f)),
                Life = Random.Range(0.25f, 0.5f),
                Size = Random.Range(0.08f, 0.26f),
                Colour = Random.value < 0.5f ? gold : orange,
            });
        Transform eye = Camera.main.transform;
        for (int i = stars.Count - 1; i >= 0; i--)
        {
            Star star = stars[i];
            star.Age += dt;
            star.At += star.Speed * dt;
            stars[i] = star;
            if (star.Age >= star.Life) { stars.RemoveAt(i); continue; }
            float size = star.Size * Mathf.Sin(star.Age / star.Life * Mathf.PI);
            int v = corners.Count;
            Add(Vector3.zero, Color.white);
            for (int k = 0; k < 8; k++)
            {
                float turn = k * Mathf.PI / 4f, away = k % 2 == 0 ? size : size * 0.24f;
                Add((eye.right * Mathf.Sin(turn) + eye.up * Mathf.Cos(turn) * 1.3f) * away, star.Colour);
                triangles.Add(v); triangles.Add(v + 1 + k); triangles.Add(v + 1 + (k + 1) % 8);
            }
            void Add(Vector3 from, Color c)
            {
                corners.Add(star.At + from);
                across.Add(Vector2.zero);
                colours.Add(c);
            }
        }
    }

    /// <summary>Soft light around the board.</summary>
    private void DrawHalo(Color colour, float strength)
    {
        Vector3 tail = rider.Board.TransformPoint(0f, 0f, -1.25f), nose = rider.Board.TransformPoint(0f, 0f, 1.25f), eye = Camera.main.transform.position;
        float beat = 1f + 0.15f * Mathf.Sin(Time.time * 9f);
        for (int k = 0; k <= 8; k++)
        {
            float share = k / 8f;
            Color c = colour;
            c.a = 0.75f * Mathf.Sin(share * Mathf.PI);
            Vector3 way = nose - tail;
            if (Vector3.Cross(way, tail - eye).magnitude < 0.3f) way = Vector3.up; // seen from its end
            Across(Vector3.Lerp(tail, nose, share), way, eye, 0.6f * strength * beat, c, 1f, k > 0);
        }
    }

    /// <summary>A soft drop of light with a tail. Its way is in the picture and not in the world, however fast the ride is, and at the right edge of it, as that of the coins.</summary>
    private void DrawPulse(int i)
    {
        Pulse one = pulses[i];
        one.Age += Time.deltaTime;
        pulses[i] = one;
        float t = one.Age / pulseSeconds;
        if (t >= 1f)
        {
            pulses.RemoveAt(i);
            hud.Arrive(one.Points);
            return;
        }
        Camera cam = Camera.main;
        const int Pieces = 14;
        const float Tail = 0.4f; // share of the way
        Vector3 score = At(hud.ScoreAt), bend = new Vector3(1f, 0.7f, Depth);
        Vector3 Way(float at)
        {
            at = Mathf.Clamp01(at);
            return cam.ViewportToWorldPoint(Vector3.Lerp(Vector3.Lerp(one.From, bend, at), Vector3.Lerp(bend, score, at), at));
        }
        for (int k = 0; k <= Pieces; k++)
        {
            float share = k / (float)Pieces, at = t - Tail * (1f - share); // from the end of the tail to the front
            float round = share < 0.85f ? share / 0.85f : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((share - 0.85f) / 0.15f, 2f)));
            Color c = Color.Lerp(one.Colour, Color.white, 0.35f * share);
            c.a = 0.75f * share * Mathf.Min(1f, t * 6f);
            Across(Way(at), Way(at + 0.02f) - Way(at - 0.02f), cam.transform.position, 0.2f * one.Size * round, c, 1f, k > 0);
        }
    }

    /// <summary>Two corners to the sides of a line as the camera sees it, joined to the two before them.</summary>
    private void Across(Vector3 at, Vector3 way, Vector3 eye, float half, Color colour, float soft, bool join)
    {
        Vector3 side = Vector3.Cross(way, at - eye).normalized * half;
        int v = corners.Count;
        corners.Add(at - side);
        corners.Add(at + side);
        across.Add(new Vector2(-soft, 0f));
        across.Add(new Vector2(soft, 0f));
        colours.Add(colour);
        colours.Add(colour);
        if (!join) return;
        triangles.Add(v - 2); triangles.Add(v); triangles.Add(v - 1);
        triangles.Add(v - 1); triangles.Add(v); triangles.Add(v + 1);
    }

    /// <summary>A band of light from the board up over the head.</summary>
    private void LightCoin()
    {
        coinLeft -= Time.deltaTime;
        bool lit = coinLeft > 0f;
        if (lit) coinLight.SetFloat("_Height", rider.transform.position.y + Mathf.Lerp(2.2f, -0.2f, coinLeft / coinSeconds));
        if (lit == coinLit) return;
        coinLit = lit;
        if (lit) parts = rider.Joints.parent.GetComponentsInChildren<Renderer>();
        foreach (Renderer part in parts) if (part != Board) Cover(part, lit ? coinLight : null);
    }

    private void LightBoard(bool lit, Color colour)
    {
        if (lit) boardLight.SetColor("_Color", colour);
        if (lit == boardLit) return;
        boardLit = lit;
        Cover(Board, lit ? boardLight : null);
    }

    private Renderer Board => board ? board : board = rider.Board.GetComponentInChildren<Renderer>();

    /// <summary>Draws a part once more with this material over its own.</summary>
    private static void Cover(Renderer part, Material with) =>
        part.sharedMaterials = with ? new[] { part.sharedMaterials[0], with } : new[] { part.sharedMaterials[0] };
}
