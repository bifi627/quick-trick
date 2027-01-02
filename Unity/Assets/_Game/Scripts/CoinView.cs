using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

/// <summary>
/// Lets a collected coin fly to the coin in the HUD, which then bumps and counts it. On its way it stays at the right edge of the picture, so it never covers the track ahead.
/// Only for the eye: the rules have paid it already.
/// </summary>
public sealed class CoinView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private Hud hud;
    [SerializeField] private float seconds = 0.5f;
    [Tooltip("Size of the coin when it arrives, and just after it was collected.")]
    [SerializeField] private float small = 0.3f, large = 1.35f;

    [Header("Diamonds that burst from a collected coin")]
    [SerializeField] private ParticleSystem diamonds;
    [SerializeField] private Color gold = new Color(1f, 0.82f, 0.1f);

    private sealed class Flight
    {
        public Transform Coin;
        public Action Landed;
        public Vector3 From; // shares of the picture from the left and from below, and metres from the camera
        public float Gone;   // seconds
    }

    private readonly List<Flight> flights = new List<Flight>();
    private Simulation shownRun;

    /// <param name="landed">Called once, when it has arrived or when a new run begins. From then on the coin is the caller's again.</param>
    public void Fly(Renderer coin, Action landed)
    {
        Camera cam = Camera.main;
        flights.Add(new Flight { Coin = coin.transform, Landed = landed, From = cam.WorldToViewportPoint(coin.transform.position) });
        Burst(coin.transform.position);
        coin.shadowCastingMode = ShadowCastingMode.Off; // so close to the camera it would cast a large one on the track
        coin.transform.SetParent(cam.transform, true); // it moves in the picture, not in the world, however fast the ride is
    }

    private void Burst(Vector3 at)
    {
        for (int i = 0; i < 8; i++)
        {
            float turn = (i + Random.value * 0.5f) * Mathf.PI / 4f;
            diamonds.Emit(new ParticleSystem.EmitParams
            {
                position = at,
                velocity = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn) + 0.35f, 0f) * Random.Range(2.5f, 4f) + Vector3.forward * (float)runner.Sim.Speed,
                startColor = gold,
                startSize = Random.Range(0.24f, 0.4f),
                startLifetime = Random.Range(0.3f, 0.45f),
            }, 1);
        }
    }

    private void LateUpdate()
    {
        bool sameRun = runner.Sim == shownRun;
        shownRun = runner.Sim;
        if (!sameRun) diamonds.Clear(); // time may stand still from here on, and they would hang in the air
        for (int i = flights.Count - 1; i >= 0; i--)
        {
            Flight one = flights[i];
            one.Gone += Time.deltaTime;
            float t = one.Gone / seconds;
            if (sameRun && t < 1f) { Place(one, t); continue; }
            flights.RemoveAt(i);
            one.Coin.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            one.Landed();
            if (sameRun) hud.ArriveCoin();
        }
    }

    private void Place(Flight one, float t)
    {
        Camera cam = Camera.main;
        float on = t * t; // slow at first, so the pop is seen
        const float Depth = 5f;
        Vector2 end = hud.CoinAt;
        var bend = new Vector3(1f, 0.55f, Depth);
        Vector3 at = Vector3.Lerp(Vector3.Lerp(one.From, bend, on), Vector3.Lerp(bend, new Vector3(end.x, end.y, Depth), on), on);
        float half = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * at.z; // metres from the middle of the picture to its upper edge
        one.Coin.localPosition = new Vector3((at.x * 2f - 1f) * half * cam.aspect, (at.y * 2f - 1f) * half, at.z);
        one.Coin.localRotation = Quaternion.Euler(0f, t * 540f, 0f);
        one.Coin.localScale = Vector3.one * (t < 0.2f ? Mathf.Lerp(1f, large, t / 0.2f) : Mathf.Lerp(large, small, (t - 0.2f) / 0.8f));
    }
}
