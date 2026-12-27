using System;
using Game.Core;
using UnityEngine;
using UnityEngine.Rendering;
using EventType = Game.Core.EventType;
using Random = UnityEngine.Random;

/// <summary>
/// Says how fast the run should feel (<see cref="Rush"/>) and how strong each effect is; the other views read both.
/// Draws the two things that only exist to show speed: poles beside the slope and streaks in the air.
/// Cosmetic only: the rules never see any of it.
/// </summary>
public sealed class SpeedFeel : MonoBehaviour
{
    /// <summary>Strength of each effect: 0 is off, 1 is normal, 2 is double.</summary>
    [Serializable]
    public sealed class Strengths
    {
        [Range(0f, 2f)] public float poles = 1f, view = 1f, streaks = 1f, plume = 1f, sound = 1f, pose = 1f, kick = 1f;
    }

    public Strengths strength = new Strengths();

    [SerializeField] private GameRunner runner;
    [SerializeField] private Transform rider;
    [SerializeField] private GroundView ground;

    [Header("Rush")]
    [Tooltip("Metres per second at which Rush is 0 and 1.")]
    [SerializeField] private float slow = 20f, fast = 44f;
    [Tooltip("Below 1 the effects grow early in the run and slower later. Speed itself rises evenly.")]
    [SerializeField, Range(0.2f, 2f)] private float curve = 0.6f;
    [Tooltip("The kick every 500 m: how much Rush it adds, and for how many seconds.")]
    [SerializeField] private float kick = 0.4f, kickSeconds = 0.7f;

    [Header("Poles")]
    [Tooltip("The model.")]
    [SerializeField] private Renderer pole;
    [Tooltip("Metres between two poles at strength 1.")]
    [SerializeField] private float poleSpacing = 8f;
    [Tooltip("Metres from the edge of the slope, and above it: they stand in the snow bank.")]
    [SerializeField] private float poleOutside = 0.75f, poleUp = 0.3f;

    [Header("Streaks")]
    [SerializeField] private ParticleSystem streaks;
    [Tooltip("Streaks per second at Rush 1.")]
    [SerializeField] private float streakRate = 45f;

    private const int PolesPerSide = 80; // enough for twice as many as usual, as far as one can see
    private const float PolesBehind = 12f; // metres

    /// <summary>0 at the start speed, 1 at the speed of 3,000 m, a little more during a kick. Eased, so it never jumps.</summary>
    public float Rush { get; private set; }

    private Transform poles;
    private float laidOut = -1f, spacing = 1f; // the pole strength shown, and the metres that gave
    private float kickLeft, streakDue;

    private void Awake()
    {
        poles = new GameObject("Poles").transform;
        for (int i = 0; i < PolesPerSide * 2; i++)
            Instantiate(pole, poles).shadowCastingMode = ShadowCastingMode.Off; // a line thinner than a pixel from 30 m on: it came and went in dashes
    }

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        float dt = Time.deltaTime;
        foreach (GameEvent e in sim.Events)
            if (e.Type == EventType.Faster) kickLeft = kickSeconds;
        kickLeft -= dt;

        float target = Mathf.Pow(Mathf.InverseLerp(slow, fast, (float)sim.Speed), curve);
        if (kickLeft > 0f) target += kick * strength.kick;
        if (sim.State == RiderState.Over) target = 0f;
        Rush = Mathf.Lerp(Rush, target, 1f - Mathf.Exp(-6f * dt));

        PlacePoles();
        if (sim.State != RiderState.Over) Streak(dt, (float)sim.Speed);
    }

    /// <summary>Moves the row ahead by whole gaps, so the poles look fixed to the world.</summary>
    private void PlacePoles()
    {
        if (laidOut != strength.poles)
        {
            laidOut = strength.poles;
            spacing = poleSpacing / Mathf.Max(laidOut, 0.1f);
            for (int i = 0; i < poles.childCount; i++)
            {
                float x = (runner.SlopeHalfWidth + poleOutside) * (i % 2 == 0 ? -1f : 1f), z = i / 2 * spacing;
                Transform one = poles.GetChild(i);
                one.localPosition = new Vector3(x, poleUp, z);
                one.GetComponent<Renderer>().enabled = laidOut > 0f;
            }
        }
        poles.position = new Vector3(0f, 0f, Mathf.Floor((rider.position.z - PolesBehind) / spacing) * spacing);
    }

    /// <summary>Thin lines that start far ahead and pass the camera on both sides.</summary>
    private void Streak(float dt, float speed)
    {
        const float ahead = 35f, against = 12f; // metres before the camera, and metres per second toward it
        Vector3 cam = Camera.main.transform.position;
        streakDue += streakRate * Rush * strength.streaks * dt;
        for (; streakDue >= 1f; streakDue--)
            streaks.Emit(new ParticleSystem.EmitParams
            {
                position = new Vector3(cam.x + Random.Range(1.5f, 5f) * (Random.value < 0.5f ? -1f : 1f), cam.y + Random.Range(-5f, 2f), cam.z + ahead),
                velocity = Vector3.back * against,
                startColor = ground.Look.spray,
                startSize = 0.03f,
                startLifetime = ahead / Mathf.Max(speed + against, 1f),
            }, 1);
    }
}
