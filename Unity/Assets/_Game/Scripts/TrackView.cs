using System.Collections.Generic;
using Game.Core;
using UnityEngine;

/// <summary>
/// Shows the objects the rules currently hold: one copy of a template per object, reused when the object is gone.
/// Sizes come from the rules (half-widths, airtime); the templates only give mesh and colour.
/// </summary>
public sealed class TrackView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [Tooltip("One inactive object per type, in the order Ramp, Coin, Rock, Tree, Barrier.")]
    [SerializeField] private GameObject[] templates;

    [Header("Ramp look")]
    [SerializeField] private float rampLength = 3f;
    [SerializeField] private float rampHeightPerAirSecond = 0.7f;

    private readonly Dictionary<TrackObject, GameObject> shown = new Dictionary<TrackObject, GameObject>();
    private readonly HashSet<TrackObject> alive = new HashSet<TrackObject>();
    private readonly List<TrackObject> gone = new List<TrackObject>();
    private Stack<GameObject>[] free;

    private void Awake()
    {
        free = new Stack<GameObject>[templates.Length];
        for (int i = 0; i < free.Length; i++) free[i] = new Stack<GameObject>();
    }

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        alive.Clear();
        foreach (TrackObject o in runner.Sim.Objects)
        {
            alive.Add(o);
            if (!shown.ContainsKey(o)) shown[o] = Show(o);
        }

        gone.Clear();
        foreach (TrackObject o in shown.Keys)
            if (!alive.Contains(o)) gone.Add(o);
        foreach (TrackObject o in gone)
        {
            shown[o].SetActive(false);
            free[(int)o.Type].Push(shown[o]);
            shown.Remove(o);
        }
    }

    private GameObject Show(TrackObject o)
    {
        Stack<GameObject> pool = free[(int)o.Type];
        GameObject go = pool.Count > 0 ? pool.Pop() : Instantiate(templates[(int)o.Type], transform);
        Transform t = go.transform;
        float x = (float)o.X * runner.SlopeHalfWidth;
        float z = (float)o.Z;
        float width = 2f * (float)o.Half * runner.SlopeHalfWidth;
        t.rotation = Quaternion.identity;

        switch (o.Type)
        {
            case ObjectType.Ramp: // a plank from the ground up to the lip; the lip is where the rules launch the rider
                float height = rampHeightPerAirSecond * (float)o.Air;
                t.localScale = new Vector3(width, 0.1f, Mathf.Sqrt(rampLength * rampLength + height * height));
                t.position = new Vector3(x, height / 2f, z - rampLength / 2f);
                t.rotation = Quaternion.Euler(-Mathf.Atan2(height, rampLength) * Mathf.Rad2Deg, 0f, 0f);
                break;
            case ObjectType.Coin:
                t.localScale = Vector3.one * width;
                t.position = new Vector3(x, 0.8f, z);
                break;
            case ObjectType.Rock:
                t.localScale = new Vector3(width, width * 0.7f, width);
                t.position = new Vector3(x, width * 0.35f, z);
                break;
            case ObjectType.Tree: // Unity's cylinder is 2 m tall at scale 1
                t.localScale = new Vector3(width, 2f, width);
                t.position = new Vector3(x, 2f, z);
                break;
            case ObjectType.Barrier:
                t.localScale = new Vector3(width, 1f, 0.4f);
                t.position = new Vector3(x, 0.5f, z);
                break;
        }
        go.SetActive(true);
        return go;
    }
}
