using System;
using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Plays the run's sounds. They are computed at start from the prototype's recipes, so there are no audio files yet.
/// Three loops follow the run: wind with speed, a scrape on rails, and a quiet tone that rises over the last half second before a landing.
/// </summary>
public sealed class SoundView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private SpeedFeel feel;
    [SerializeField, Range(0f, 1f)] private float volume = 0.6f;
    [Tooltip("Seconds before a landing in which the warning tone rises.")]
    [SerializeField] private float cueSeconds = 0.5f;

    private const int Rate = 44100;
    private const float CueLoopHertz = 441f; // a whole number of samples per wave, so the loop has no click
    private const float HissHertz = 3500f;
    private const float WindHertz = 1000f; // where the wind is filtered beforehand, see Filters

    /// <summary>
    /// False in a browser, where Unity has no filters. There the noise is filtered beforehand. Played faster it moves up as a whole,
    /// and the filter's edge with it, so the pitch does what the filter does elsewhere.
    /// </summary>
    public static bool Filters { get; set; } = Application.platform != RuntimePlatform.WebGLPlayer;

    private AudioSource effects, coins, wind, hiss, cue, scrape;
    private AudioLowPassFilter windFilter;
    private float windVolume, windCutoff = 600f;
    private AudioClip launch, perfect, grab, spin, flip, sloppy, hit, coin, line, faster, clank, tick;
    private readonly AudioClip[] land = new AudioClip[6]; // by number of tricks
    private readonly AudioClip[] medals = new AudioClip[3]; // a fanfare, longer with each mark
    private int coinStep;
    private int? secondsLeft;
    private float lastCoin = -1f;

    /// <summary>Loudness of the landing tone right now, 0 when silent.</summary>
    public float CueVolume => cue.volume;

    private void Awake()
    {
        launch = Clip("launch", 0.28f, s => Noise(s, 0.28f, 500, 2600, 0.35f, true));
        perfect = Clip("perfect", 0.25f, s => { Tone(s, 0f, 0.12f, 880, 880, 0.25f); Tone(s, 0.07f, 0.18f, 1320, 1320, 0.25f); });
        grab = TrickClip("grab", 784, 784);
        spin = TrickClip("spin", 587, 587);
        flip = TrickClip("flip", 392, 784);
        float[] steps = { 523, 659, 784, 1047, 1319 };
        for (int n = 0; n < land.Length; n++)
        {
            int count = n;
            land[n] = Clip("land" + n, 0.45f, s =>
            {
                Thud(s);
                for (int i = 0; i < count; i++) Tone(s, 0.06f + i * 0.06f, 0.14f, steps[i], steps[i], 0.2f);
            });
        }
        float[] fanfare = { 784, 1047, 1319, 1568, 2093 };
        for (int n = 0; n < medals.Length; n++)
        {
            int count = n + 3;
            medals[n] = Clip("medal" + n, 0.9f, s => { for (int i = 0; i < count; i++) Tone(s, i * 0.1f, i == count - 1 ? 0.45f : 0.16f, fanfare[i], fanfare[i], 0.25f); });
        }
        sloppy = Clip("sloppy", 0.3f, s => { Thud(s); Tone(s, 0f, 0.3f, 660, 330, 0.15f); });
        hit = Clip("hit", 0.45f, s => { Noise(s, 0.45f, 1400, 120, 0.6f, false); Tone(s, 0f, 0.35f, 220, 55, 0.25f); });
        coin = Clip("coin", 0.08f, s => Tone(s, 0f, 0.08f, 1050, 1050, 0.16f));
        line = Clip("line", 0.29f, s => { Tone(s, 0f, 0.1f, 1319, 1319, 0.2f); Tone(s, 0.09f, 0.2f, 1760, 1760, 0.2f); });
        faster = Clip("faster", 0.25f, s => Tone(s, 0f, 0.25f, 330, 660, 0.15f));

        tick = Clip("tick", 0.06f, s => Tone(s, 0f, 0.06f, 1568, 1568, 0.2f));
        clank = Clip("clank", 0.16f, s => { Noise(s, 0.12f, 3000, 2200, 0.3f, true); Tone(s, 0f, 0.16f, 1240, 1180, 0.12f); });

        effects = gameObject.AddComponent<AudioSource>();
        coins = gameObject.AddComponent<AudioSource>(); // apart, because its pitch changes
        effects.volume = coins.volume = volume;

        cue = Loop(gameObject, Clip("cue", 1f, s => { for (int i = 0; i < s.Length; i++) s[i] = Triangle(CueLoopHertz * i / Rate); }));
        scrape = Loop(gameObject, Clip("scrape", 1f, Scrape));
        var random = new System.Random(1);
        var noise = new float[2 * Rate];
        for (int i = 0; i < noise.Length; i++) noise[i] = (float)random.NextDouble() * 2f - 1f;
        var windObject = new GameObject("Wind"); // apart, because a filter acts on every source of its object
        windObject.transform.SetParent(transform, false);
        wind = Loop(windObject, Clip("wind", 2f, s => { if (Filters) noise.CopyTo(s, 0); else Filter(noise, s, WindHertz, false, 1.848f, 0.765f); }));
        if (Filters) windFilter = windObject.AddComponent<AudioLowPassFilter>();
        var hissObject = new GameObject("Hiss"); // the board on the ground: the wind's noise, high part only
        hissObject.transform.SetParent(transform, false);
        hiss = Loop(hissObject, Filters ? wind.clip : Clip("hiss", 2f, s => Filter(noise, s, HissHertz, true, 1f)));
        if (Filters) hissObject.AddComponent<AudioHighPassFilter>().cutoffFrequency = HissHertz;
    }

    // LateUpdate: after GameRunner.Update has stepped the rules this frame.
    private void LateUpdate()
    {
        if (runner.Waiting) // the rider in the menu is a run too. At once: after ABORT RUN the sound of the ride would come out of the pause's silence
        {
            cue.volume = scrape.volume = wind.volume = hiss.volume = windVolume = 0f;
            return;
        }
        Simulation sim = runner.Sim;
        foreach (GameEvent e in sim.Events) React(e);
        if (runner.SecondsLeft < secondsLeft && runner.SecondsLeft <= Hud.LastSeconds) effects.PlayOneShot(tick);
        secondsLeft = runner.SecondsLeft;
        if (runner.NewMark) effects.PlayOneShot(medals[runner.MarksReached - 1]);

        bool air = sim.State == RiderState.Air;
        float left = (float)(sim.AirTotal - sim.AirElapsed);
        float near = air && left < cueSeconds ? 1f - left / cueSeconds : 0f;
        cue.volume = near > 0f ? (0.02f + near * 0.04f) * volume : 0f;
        cue.pitch = (320f + near * 620f) / CueLoopHertz;

        scrape.volume = Mathf.Lerp(scrape.volume, sim.State == RiderState.Grind ? 0.35f * volume : 0f, 1f - Mathf.Exp(-30f * Time.unscaledDeltaTime));

        float speed = Mathf.Clamp01((float)sim.Speed / 44f), rush = feel.Rush * feel.strength.sound;
        float target = sim.State == RiderState.Over ? 0f : (0.03f + speed * 0.1f + rush * 0.24f) * volume;
        float follow = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
        windVolume = Mathf.Lerp(windVolume, target, follow);
        windCutoff = Mathf.Lerp(windCutoff, (air ? 1100f : 350f + speed * 500f) + rush * 1800f, follow);
        if (windFilter != null) windFilter.cutoffFrequency = windCutoff;
        else wind.pitch = windCutoff / WindHertz;
        wind.volume = windVolume * (windFilter != null ? 1f : Mathf.Sqrt(wind.pitch)); // a filter that lets more through is louder, a pitch is not
        hiss.volume = Mathf.Lerp(hiss.volume, sim.State == RiderState.Ground && sim.Stumble <= 0 ? rush * 0.1f * volume : 0f, follow);
    }

    private void React(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch:
                effects.PlayOneShot(launch);
                if (e.Quality == HitQuality.Perfect) effects.PlayOneShot(perfect);
                break;
            case EventType.Grind: effects.PlayOneShot(clank); break;
            case EventType.Pop: effects.PlayOneShot(launch); break;
            case EventType.Trick: effects.PlayOneShot(e.Trick == Trick.Grab ? grab : e.Trick == Trick.Flip ? flip : spin); break;
            case EventType.Land: // a combo of rails alone sounds like one trick
                effects.PlayOneShot(land[Mathf.Clamp(e.Count, e.Score > 0 ? 1 : 0, land.Length - 1)]);
                break;
            case EventType.Sloppy: effects.PlayOneShot(sloppy); break;
            case EventType.Bail:
            case EventType.Crash: effects.PlayOneShot(hit); break;
            case EventType.Finish when runner.Daily != null && runner.Sim.Completed && runner.MarksReached > 0 && !runner.NewMark: effects.PlayOneShot(medals[runner.MarksReached - 1]); break;
            case EventType.Line: effects.PlayOneShot(line); break;
            case EventType.Faster: effects.PlayOneShot(faster); break;
            case EventType.Coin: // each coin in quick succession sounds a little higher
                coinStep = Time.time - lastCoin < 0.7f ? Mathf.Min(coinStep + 1, 10) : 0;
                lastCoin = Time.time;
                coins.pitch = Mathf.Pow(1.06f, coinStep);
                coins.PlayOneShot(coin);
                break;
        }
    }

    private static AudioSource Loop(GameObject owner, AudioClip clip)
    {
        var source = owner.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.volume = 0f;
        source.Play();
        return source;
    }

    private static AudioClip TrickClip(string name, float from, float to) =>
        Clip(name, 0.16f, s => { Noise(s, 0.16f, 1800, 700, 0.22f, true); Tone(s, 0f, 0.12f, from, to, 0.18f); });

    private static void Thud(float[] s)
    {
        Tone(s, 0f, 0.2f, 150, 48, 0.5f);
        Noise(s, 0.14f, 900, 900, 0.35f, false);
    }

    /// <summary>Hiss around 3200 Hz, the board on metal.</summary>
    private static void Scrape(float[] s)
    {
        var random = new System.Random(2);
        float low = 0f, mid = 0f, f = 2f * Mathf.Sin(Mathf.PI * 3200f / Rate);
        for (int i = 0; i < s.Length; i++)
        {
            low += f * mid;
            mid += f * ((float)random.NextDouble() * 2f - 1f - low - mid);
            s[i] = mid * 0.5f;
        }
    }

    private static AudioClip Clip(string name, float seconds, Action<float[]> fill)
    {
        var samples = new float[(int)(seconds * Rate)];
        fill(samples);
        for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Clamp(samples[i], -1f, 1f);
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static float Triangle(float phase) => 1f - 4f * Mathf.Abs(Mathf.Repeat(phase, 1f) - 0.5f);

    /// <summary>Adds a triangle tone that glides from one pitch to the other and fades out.</summary>
    private static void Tone(float[] into, float start, float seconds, float from, float to, float loud)
    {
        int first = (int)(start * Rate), count = Mathf.Min((int)(seconds * Rate), into.Length - first);
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (seconds * Rate);
            phase += from * Mathf.Pow(to / from, t) / Rate;
            float attack = Mathf.Min(1f, i / (0.012f * Rate));
            into[first + i] += Triangle(phase) * loud * attack * Fade(t);
        }
    }

    /// <summary>Adds noise through a gliding filter: a whoosh around the pitch (band), or a rumble below it.</summary>
    private static void Noise(float[] into, float seconds, float from, float to, float loud, bool band)
    {
        var random = new System.Random(1);
        int count = Mathf.Min((int)(seconds * Rate), into.Length);
        float low = 0f, mid = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (seconds * Rate);
            float f = 2f * Mathf.Sin(Mathf.PI * from * Mathf.Pow(to / from, t) / Rate);
            low += f * mid;
            mid += f * ((float)random.NextDouble() * 2f - 1f - low - mid);
            into[i] += (band ? mid : low) * loud * Fade(t);
        }
    }

    /// <summary>
    /// What Unity's low or high pass filter does to a noise, for a loop: it runs through twice, so that the seam does not click.
    /// One filter per damping, in a row: Unity's low pass is as steep as two, its high pass as one. Measured by comparing recordings of both.
    /// </summary>
    private static void Filter(float[] noise, float[] into, float hertz, bool high, params float[] dampings)
    {
        float f = 2f * Mathf.Sin(Mathf.PI * hertz / Rate);
        foreach (float damping in dampings)
        {
            var from = (float[])noise.Clone();
            float low = 0f, mid = 0f;
            for (int i = 0; i < 2 * from.Length; i++)
            {
                low += f * mid;
                float top = from[i % from.Length] - low - damping * mid;
                mid += f * top;
                into[i % from.Length] = high ? 0.8f * top : low;
            }
            noise = into;
        }
    }

    private static float Fade(float t) => Mathf.Pow(0.001f, t); // 1 to 0.001, by equal steps in decibels
}
