using System.Collections.Generic;
using Game.Core;
using UnityEngine;

/// <summary>
/// Shows the objects the rules currently hold: one copy of a template per object, reused when the object is gone. Also the finish line of a map.
/// Sizes come from the rules (half-widths, airtime); the templates only give mesh and colour.
/// </summary>
public sealed class TrackView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("One inactive object per type, in the order Ramp, Coin, Rock, Tree, Barrier, Rail.")]
    [SerializeField] private GameObject[] templates;

    [Tooltip("Metres behind the rider up to which a passed object stays visible. More than the camera's distance.")]
    [SerializeField] private float keepBehind = 12f;

    private const float RampThickness = 0.1f;
    // The rules know the rider and an obstacle as points along the track. Drawn this much further on, plus half its own
    // depth, an obstacle's front face meets the board's nose at the moment the rules call a crash.
    private const float BoardNose = 0.75f;
    private const float RailStart = 0.2f, RailRisePerAirSecond = 0.7f, RailThickness = 0.12f;

    /// <summary>Metres above the snow at which the board rides this rail. It climbs to its end: the higher the end, the more air, as with ramps.</summary>
    public static float RailTop(TrackObject rail, double z) =>
        Mathf.Lerp(RailStart, RailStart + RailRisePerAirSecond * (float)rail.Air, (float)((z - rail.Z) / rail.Length));

    private readonly Dictionary<TrackObject, Renderer> shown = new Dictionary<TrackObject, Renderer>();
    private readonly HashSet<TrackObject> alive = new HashSet<TrackObject>();
    private readonly List<TrackObject> gone = new List<TrackObject>();
    private Stack<Renderer>[] free;
    private Transform finish;
    private readonly List<Renderer> finishParts = new List<Renderer>();

    private const float FinishAhead = 170f; // metres before the finish line at which it appears, about where the drawn slope ends

    private void Awake()
    {
        free = new Stack<Renderer>[templates.Length];
        for (int i = 0; i < free.Length; i++) free[i] = new Stack<Renderer>();
        BuildFinish();
    }

    /// <summary>A chequered strip across the slope at z 0, and a gate of the same pattern over it.</summary>
    private void BuildFinish()
    {
        finish = new GameObject("Finish").transform;
        finish.SetParent(transform, false);
        var chequer = new Texture2D(2, 2) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        chequer.SetPixels(new[] { Color.white, Color.black, Color.black, Color.white });
        chequer.Apply();
        float width = 2f * runner.SlopeHalfWidth;
        const float square = 0.5f, height = 4.5f, post = 0.25f, banner = 1f;
        void Part(Vector3 position, Vector3 size, Vector2 face)
        {
            Renderer part = Create(ObjectType.Barrier); // a box
            part.transform.SetParent(finish, false);
            finishParts.Add(part);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.material.color = Color.white;
            part.material.mainTexture = chequer;
            part.material.mainTextureScale = face / (2f * square); // the texture is two squares wide
        }
        Part(new Vector3(0f, 0.02f, 0f), new Vector3(width, 0.02f, 2f), new Vector2(width, 2f));
        Part(new Vector3(0f, height, 0f), new Vector3(width + 2f * post, banner, 0.1f), new Vector2(width, banner));
        foreach (float side in new[] { -1f, 1f })
            Part(new Vector3(side * (width + post) / 2f, height / 2f, 0f), new Vector3(post, height, post), new Vector2(square, height));
    }

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        double finishAt = runner.Challenge?.Rules.FinishAt ?? double.PositiveInfinity; // infinite on a generated track too
        bool near = finishAt - runner.Sim.Distance < FinishAhead;
        foreach (Renderer part in finishParts) part.enabled = near; // not SetActive, as below
        if (near) finish.position = new Vector3(0f, 0f, (float)finishAt);

        alive.Clear();
        foreach (TrackObject o in runner.Sim.Objects)
        {
            alive.Add(o);
            if (!shown.ContainsKey(o)) shown[o] = Show(o);
        }

        gone.Clear();
        double riderZ = runner.Sim.Distance;
        foreach (TrackObject o in shown.Keys)
        {
            if (alive.Contains(o)) continue;
            // The rules drop an object a few metres behind the rider, where the camera still sees it.
            // Keep it until it is behind the camera. A collected coin goes at once.
            bool passed = o.Type != ObjectType.Coin && o.Z < riderZ && o.Z + o.Length > riderZ - keepBehind;
            if (!passed) gone.Add(o);
        }
        foreach (TrackObject o in gone)
        {
            // Hidden through the renderer, not SetActive: switching objects on and off stalls the editor for whole frames.
            shown[o].enabled = false;
            free[(int)o.Type].Push(shown[o]);
            shown.Remove(o);
        }
    }

    private Renderer Show(TrackObject o)
    {
        Stack<Renderer> pool = free[(int)o.Type];
        Renderer shape = pool.Count > 0 ? pool.Pop() : Create(o.Type);
        Transform t = shape.transform;
        float x = (float)o.X * runner.SlopeHalfWidth;
        float z = (float)o.Z;
        float width = 2f * (float)o.Half * runner.SlopeHalfWidth;
        t.rotation = Quaternion.identity;

        switch (o.Type)
        {
            case ObjectType.Ramp: // a plank from the ground up to the lip; the lip is where the rules launch the rider
                float height = (float)runner.Config.RampTop(o, o.Z), rampLength = (float)runner.Config.RampLength;
                t.localScale = new Vector3(width, RampThickness, Mathf.Sqrt(rampLength * rampLength + height * height));
                t.position = new Vector3(x, (height - RampThickness) / 2f, z - rampLength / 2f); // the rider rides on its top
                t.rotation = Quaternion.Euler(-Mathf.Atan2(height, rampLength) * Mathf.Rad2Deg, 0f, 0f);
                break;
            case ObjectType.Coin:
                t.localScale = Vector3.one * width;
                t.position = new Vector3(x, 0.8f, z);
                break;
            case ObjectType.Rock:
                t.localScale = new Vector3(width, width * 0.7f, width);
                t.position = new Vector3(x, width * 0.35f, z + BoardNose + width / 2f);
                break;
            case ObjectType.Tree: // Unity's cylinder is 2 m tall at scale 1
                t.localScale = new Vector3(width, 2f, width);
                t.position = new Vector3(x, 2f, z + BoardNose + width / 2f);
                break;
            case ObjectType.Barrier:
                t.localScale = new Vector3(width, 1f, 0.4f);
                t.position = new Vector3(x, 0.5f, z + BoardNose + 0.2f);
                break;
            case ObjectType.Rail: // a beam from just above the snow up to its end
                float length = (float)o.Length, from = RailTop(o, o.Z), to = RailTop(o, o.Z + o.Length);
                t.localScale = new Vector3(width, RailThickness, Mathf.Sqrt(length * length + (to - from) * (to - from)));
                t.position = new Vector3(x, (from + to - RailThickness) / 2f, z + length / 2f);
                t.rotation = Quaternion.Euler(-Mathf.Atan2(to - from, length) * Mathf.Rad2Deg, 0f, 0f);
                break;
        }
        shape.enabled = true;
        return shape;
    }

    private Renderer Create(ObjectType type)
    {
        GameObject go = Instantiate(templates[(int)type], transform);
        go.SetActive(true); // the templates are inactive
        return go.GetComponent<Renderer>();
    }
}
