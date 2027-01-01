using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Shows the objects the rules currently hold, and those that come next up to the end of the fog, as copies of the models from art/props.py, reused when the object is gone. Also the finish gate of a map.
/// The models have the sizes of GameConfig; what the rules vary (a ramp's air, a barrier's width, a rail's length) is stretched or put together here.
/// </summary>
public sealed class TrackView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private CoinView coins;
    [Tooltip("Small, medium, large: as GameConfig has them.")]
    [SerializeField] private Renderer[] ramps;
    [Tooltip("Variants, shown in turn.")]
    [SerializeField] private Renderer[] rocks, trees;
    [SerializeField] private Renderer coin, barrier, railBeam, railNose, railPost, finishGate;
    [Tooltip("Snow at the foot of a rock, a tree or a rail's post. One metre in radius and height, scaled here.")]
    [SerializeField] private Renderer heap;

    [Tooltip("Second materials, which let a rock show through the coins before it: CoinMark notes where a coin is, SeenThrough draws the rock there. How much of it is seen is set in SeenThrough.")]
    [SerializeField] private Material coinMark, seenThrough;

    [Tooltip("Degrees a coin turns in a second, and how much further each is turned than one a metre before it.")]
    [SerializeField] private float coinSpin = 120f, coinTwist = 12f;

    [Tooltip("Metres behind the rider up to which a passed object stays visible. More than the camera's distance.")]
    [SerializeField] private float keepBehind = 12f;

    // The rules know the rider and an obstacle as points along the track. Drawn this much further on, plus half its own
    // depth, an obstacle's front face meets the board's nose at the moment the rules call a crash.
    public const float BoardNose = 0.75f;
    private const float RailStart = 0.2f, RailRisePerAirSecond = 0.7f, RailThickness = 0.12f;
    private const float RailPostFirst = 0.4f, RailPostGap = 2.4f; // metres

    /// <summary>Metres above the snow at which the board rides this rail. It climbs to its end: the higher the end, the more air, as with ramps.</summary>
    public static float RailTop(TrackObject rail, double z) =>
        Mathf.Lerp(RailStart, RailStart + RailRisePerAirSecond * (float)rail.Air, (float)((z - rail.Z) / rail.Length));

    // A rail or a barrier is several pieces. Each comes with the pool it goes back to.
    private readonly Dictionary<TrackObject, List<(Stack<Renderer> Pool, Renderer Piece)>> shown = new Dictionary<TrackObject, List<(Stack<Renderer>, Renderer)>>();
    private readonly Dictionary<Renderer, Stack<Renderer>> pools = new Dictionary<Renderer, Stack<Renderer>>(); // per model
    private readonly HashSet<TrackObject> alive = new HashSet<TrackObject>();
    private readonly List<TrackObject> inSight = new List<TrackObject>();
    private readonly List<TrackObject> gone = new List<TrackObject>();
    private Renderer finish;
    private Simulation shownRun;
    private int placed; // rocks and trees so far, so neighbours look different

    private void Awake()
    {
        finish = Instantiate(finishGate, transform);
        finish.name = "Finish";
    }

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        double finishAt = runner.Rules.FinishAt; // infinite without a finish line
        finish.enabled = !double.IsInfinity(finishAt); // not SetActive, as below
        if (finish.enabled) finish.transform.position = new Vector3(0f, 0f, (float)finishAt);

        alive.Clear();
        inSight.Clear();
        inSight.AddRange(runner.Sim.Objects);
        runner.Sim.Peek(RenderSettings.fogEndDistance, inSight); // counted from the rider, so a little further than the camera sees
        foreach (TrackObject o in inSight)
        {
            alive.Add(o);
            if (!shown.ContainsKey(o)) shown[o] = Show(o);
        }

        bool sameRun = runner.Sim == shownRun;
        shownRun = runner.Sim;
        if (sameRun)
            foreach (GameEvent e in runner.Sim.Events)
                if (e.Type == EventType.Coin && shown.Remove(e.Taken, out var pieces)) Fly(pieces[0]);

        gone.Clear();
        double riderZ = runner.Sim.Distance;
        foreach (TrackObject o in shown.Keys)
        {
            if (alive.Contains(o)) continue;
            // The rules drop an object a few metres behind the rider, where the camera still sees it.
            // Keep it until it is behind the camera.
            bool passed = sameRun && o.Z < riderZ && o.Z + o.Length > riderZ - keepBehind;
            if (!passed) gone.Add(o);
        }
        foreach (TrackObject o in gone)
        {
            // Hidden through the renderer, not SetActive: switching objects on and off stalls the editor for whole frames.
            foreach (var (pool, piece) in shown[o])
            {
                piece.enabled = false;
                pool.Push(piece);
            }
            shown.Remove(o);
        }
        foreach (var (o, pieces) in shown)
            if (o.Type == ObjectType.Coin) pieces[0].Piece.transform.rotation = Quaternion.Euler(0f, Time.time * coinSpin + (float)o.Z * coinTwist, 0f);
    }

    private void Fly((Stack<Renderer> Pool, Renderer Piece) coin) => coins.Fly(coin.Piece, () =>
    {
        coin.Piece.enabled = false;
        coin.Piece.transform.SetParent(transform, false);
        coin.Pool.Push(coin.Piece);
    });

    private List<(Stack<Renderer>, Renderer)> Show(TrackObject o)
    {
        var pieces = new List<(Stack<Renderer>, Renderer)>();
        Transform Put(Renderer model, Vector3 position, Material over = null)
        {
            if (!pools.TryGetValue(model, out Stack<Renderer> pool)) pools[model] = pool = new Stack<Renderer>();
            bool used = pool.Count > 0;
            Renderer piece = used ? pool.Pop() : Instantiate(model, transform);
            if (!used && over) piece.sharedMaterials = new[] { piece.sharedMaterial, over };
            piece.enabled = true;
            piece.transform.SetPositionAndRotation(position, Quaternion.identity);
            piece.transform.localScale = Vector3.one;
            pieces.Add((pool, piece));
            return piece.transform;
        }
        void Heap(Vector3 position, float radius, float height) // low and flat: the rules know nothing of it
        {
            Transform snow = Put(heap, position);
            snow.localScale = new Vector3(radius, height, radius);
            snow.Rotate(0f, placed * 137f, 0f);
        }

        GameConfig config = runner.Config;
        float x = (float)o.X * runner.SlopeHalfWidth, z = (float)o.Z, width = 2f * (float)o.Half * runner.SlopeHalfWidth;
        switch (o.Type)
        {
            case ObjectType.Ramp: // the origin is under the lip, where the rules launch the rider
                // The size tells the player how much air to expect: the largest whose airtime can come out this low.
                double lowest = 1 - config.RampAirSpread;
                int size = o.Air >= config.LargeRamp.Air * lowest ? 2 : o.Air >= config.MediumRamp.Air * lowest ? 1 : 0;
                RampDef ramp = size == 2 ? config.LargeRamp : size == 1 ? config.MediumRamp : config.SmallRamp;
                Put(ramps[size], new Vector3(x, 0f, z)).localScale = new Vector3((float)(o.Half / ramp.Half), (float)(o.Air / ramp.Air), 1f);
                break;
            case ObjectType.Coin:
                Put(coin, new Vector3(x, 0.8f, z), coinMark);
                break;
            case ObjectType.Rock:
                Transform rock = Put(rocks[placed++ % rocks.Length], new Vector3(x, 0f, z + BoardNose), seenThrough); // a coin is as wide as a rock and would hide it
                rock.position += Vector3.back * rock.GetComponent<Renderer>().localBounds.min.z;
                Heap(rock.position, 0.6f, 0.14f);
                break;
            case ObjectType.Tree: // the rules count only the trunk as a hit; the branches start above it
                Transform tree = Put(trees[placed++ % trees.Length], new Vector3(x, 0f, z + BoardNose + width / 2f));
                tree.Rotate(0f, placed * 137f, 0f);
                Heap(tree.position, 0.65f, 0.2f);
                break;
            case ObjectType.Barrier: // the model is one metre of it; every other one is mirrored, so the slanted boards meet
                int count = Mathf.Max(1, Mathf.RoundToInt(width));
                float each = width / count;
                for (int i = 0; i < count; i++)
                    Put(barrier, new Vector3(x - width / 2f + (i + 0.5f) * each, 0f, z + BoardNose + 0.2f)).localScale = new Vector3(i % 2 == 0 ? each : -each, 1f, 1f);
                break;
            case ObjectType.Rail: // from just above the snow up to its end; the beam is one metre long and the posts one metre high
                float length = (float)o.Length, from = RailTop(o, o.Z), rise = RailTop(o, o.Z + o.Length) - from;
                Put(railNose, new Vector3(x, 0f, z));
                Transform beam = Put(railBeam, new Vector3(x, from - RailThickness, z));
                beam.localScale = new Vector3(1f, 1f, Mathf.Sqrt(length * length + rise * rise));
                beam.rotation = Quaternion.Euler(-Mathf.Atan2(rise, length) * Mathf.Rad2Deg, 0f, 0f);
                for (float at = RailPostFirst; at < length; at += RailPostGap) // a little into the snow and into the beam
                {
                    Put(railPost, new Vector3(x, -0.03f, z + at)).localScale = new Vector3(1f, RailTop(o, z + at) - RailThickness + 0.05f, 1f);
                    Heap(new Vector3(x, 0f, z + at), 0.5f, 0.08f);
                }
                break;
        }
        return pieces;
    }
}
