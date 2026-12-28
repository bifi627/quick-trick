using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real scene through a jump that ends in a bail and checks camera, snow, landing tone and slow motion. Then the powder of a landing and the pieces of a crash.</summary>
public sealed class FeelTests
{
    [TearDown]
    public void Restore()
    {
        Time.captureDeltaTime = 0f;
        SoundView.Filters = true;
    }

    [UnityTest]
    public IEnumerator A_jump_widens_the_view_the_tone_warns_and_a_bail_slows_time_for_a_moment()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        yield return new WaitForEndOfFrame();
        var runner = Object.FindAnyObjectByType<GameRunner>();
        Object.FindAnyObjectByType<FeelView>().menuSeconds = 0f; // the way out from the menu pages widens the view too
        runner.StartRun(); // instead of PLAY
        yield return new WaitForEndOfFrame();
        var sound = Object.FindAnyObjectByType<SoundView>();
        var snow = GameObject.Find("Snow").GetComponent<ParticleSystem>(); // by name: the streaks are particles too
        float view = Camera.main.fieldOfView;

        while (runner.Sim.State != RiderState.Air) yield return new WaitForEndOfFrame();
        Assert.That(snow.particleCount, Is.GreaterThan(0), "the board sprays snow");
        runner.Sim.QueueTrick(Trick.Flip);
        runner.Sim.QueueTrick(Trick.Flip); // two flips never fit the first ramp
        Transform powder = GameObject.Find("Powder").transform;
        powder.position = Vector3.up * 2f; // as if the last landing had been on a ramp
        float widest = 0f;
        while (runner.Sim.State == RiderState.Air)
        {
            double left = runner.Sim.AirTotal - runner.Sim.AirElapsed;
            if (left > 0.55) Assert.That(sound.CueVolume, Is.Zero, "no tone early in the jump");
            else if (left < 0.45) Assert.That(sound.CueVolume, Is.GreaterThan(0f), "the tone warns of the landing");
            widest = Mathf.Max(widest, Camera.main.fieldOfView);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return new WaitForEndOfFrame();
        }
        Assert.That(widest, Is.GreaterThan(view + 3f), "the view widens in the air");
        Assert.That(sound.CueVolume, Is.Zero, "the tone ends at touchdown");
        Assert.That(Time.timeScale, Is.Zero, "a bail freezes the picture");
        Assert.That(powder.GetComponent<ParticleSystem>().particleCount, Is.GreaterThan(0));
        Assert.That(powder.position.y, Is.LessThan(0.1f), "the powder rises where the rider fell");
        Assert.That(GameObject.Find("Splinters").GetComponent<ParticleSystem>().particleCount, Is.Zero, "nothing was hit that could break");
        while (Time.timeScale == 0f) yield return new WaitForEndOfFrame();
        Assert.That(Time.timeScale, Is.LessThan(0.5f), "then slows time");

        float slowed = 0f;
        while (Time.timeScale < 1f && slowed < 5f)
        {
            yield return new WaitForEndOfFrame();
            slowed += Time.unscaledDeltaTime;
        }
        Assert.That(Time.timeScale, Is.EqualTo(1f), "and lets it go again");
    }

    [UnityTest]
    public IEnumerator Wind_and_hiss_sound_during_a_run_and_not_in_the_menu([Values(true, false)] bool filters) // false: as in a browser
    {
        SoundView.Filters = filters;
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        var wind = GameObject.Find("Wind").GetComponent<AudioSource>();
        var hiss = GameObject.Find("Hiss").GetComponent<AudioSource>();
        for (int i = 0; i < 10; i++) yield return new WaitForEndOfFrame();
        Assert.That((runner.Waiting, wind.volume, hiss.volume), Is.EqualTo((true, 0f, 0f)));

        runner.StartTrial(new FixedTrack(), new GameConfig { BaseSpeed = 44 }, null, 0, 0); // fast, or the board does not hiss
        for (int i = 0; i < 60; i++) yield return new WaitForEndOfFrame();
        Assert.That(wind.volume, Is.GreaterThan(0f));
        Assert.That(hiss.volume, Is.GreaterThan(0f));
        Assert.That(wind.GetComponent<AudioLowPassFilter>() != null, Is.EqualTo(filters));
        Assert.That(wind.pitch, filters ? Is.EqualTo(1f) : Is.GreaterThan(1.5f), "without a filter the pitch rises with the speed");

        runner.Paused = true; // as ABORT RUN does: time stands still, and the feeling of speed with it
        yield return new WaitForEndOfFrame();
        runner.ShowWaiting();
        yield return new WaitForSecondsRealtime(1f);
        Assert.That((wind.volume, hiss.volume), Is.EqualTo((0f, 0f)));
    }

    [UnityTest]
    public IEnumerator A_crash_breaks_off_pieces_that_come_to_rest_on_the_snow_and_vanish([Values(ObjectType.Tree, ObjectType.Rock, ObjectType.Barrier)] ObjectType what)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        var splinters = GameObject.Find("Splinters").GetComponent<ParticleSystem>();
        runner.StartTrial(new FixedTrack(new TrackObject(what, 0, 20, 0.2)), new GameConfig(), null, 0, 0);
        Transform powder = GameObject.Find("Powder").transform;
        powder.position = Vector3.up * 2f; // as if the last landing had been on a ramp
        while (!runner.Sim.Events.Any(e => e.Type == Game.Core.EventType.Crash))
        {
            Assert.That(splinters.particleCount, Is.Zero);
            yield return new WaitForEndOfFrame();
        }
        Assert.That(splinters.particleCount, Is.GreaterThan(15));
        Assert.That(powder.position.y, Is.LessThan(0.1f), "the powder rises where the rider crashed");
        yield return Seconds(1f);
        var pieces = new ParticleSystem.Particle[splinters.particleCount];
        splinters.GetParticles(pieces);
        Assert.That(pieces, Is.Not.Empty);
        Assert.That(pieces.Average(p => p.position.y), Is.InRange(0f, 0.3f), "most of them lie on the snow");
        Assert.That(pieces.Min(p => p.position.y), Is.GreaterThan(-0.05f), "and none falls through");
        yield return Seconds(1f);
        Assert.That(splinters.particleCount, Is.Zero);
    }

    /// <summary>Of the game, which freezes and slows after a hit.</summary>
    private static IEnumerator Seconds(float left)
    {
        for (; left > 0f; left -= Time.deltaTime) yield return new WaitForEndOfFrame();
    }

    [UnityTest]
    public IEnumerator Every_landing_throws_powder_behind_the_rider_and_more_of_it_after_more_air()
    {
        yield return Land(0.9, late: false);
        int small = puffs.Length;
        yield return Land(1.9, late: false);
        Assert.That(puffs.Length, Is.GreaterThan(1.5f * small));
        yield return Land(1.4, late: true);
        yield return Land(0.9, late: false, trick: false);

        yield return Land(0.9, late: false);
        yield return Land(0.9, late: false, nextRamp: landedAt + 6);
        while (runner.Sim.State != RiderState.Air || rider.position.y < 0.8f) yield return new WaitForEndOfFrame();
        Assert.That(powder.particleCount, Is.GreaterThan(0));
        Assert.That(powder.transform.position.y, Is.LessThan(0.1f), "the powder stays on the snow when the next jump starts at once");
    }

    private GameRunner runner;
    private ParticleSystem powder;
    private Transform rider;
    private Vector3[] puffs; // measured from the rider
    private double landedAt;

    /// <summary>One jump with a spin, clean or just too late, or without a trick, and the powder a moment after the landing.</summary>
    private IEnumerator Land(double air, bool late, double nextRamp = 1000, bool trick = true)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        var config = new GameConfig();
        runner = Object.FindAnyObjectByType<GameRunner>();
        rider = Object.FindAnyObjectByType<RiderView>().transform;
        powder = GameObject.Find("Powder").GetComponent<ParticleSystem>();
        runner.StartTrial(new FixedTrack(new TrackObject(ObjectType.Ramp, 0, 20, 0.3, air), new TrackObject(ObjectType.Ramp, 0, nextRamp, 0.3, 1.4)), config, null, 0, 0);
        while (runner.Sim.State != RiderState.Air) yield return new WaitForEndOfFrame();
        double wait = late ? runner.Sim.AirTotal - config.Def(Trick.SpinRight).Duration * 0.85 : 0;
        while (runner.Sim.AirElapsed < wait) yield return new WaitForEndOfFrame();
        if (trick) runner.Sim.QueueTrick(Trick.SpinRight);
        while (runner.Sim.State == RiderState.Air)
        {
            Assert.That(powder.particleCount, Is.Zero, "nothing before the landing");
            yield return new WaitForEndOfFrame();
        }
        Assert.That(runner.Sim.Events.Any(e => e.Type == (late ? Game.Core.EventType.Sloppy : Game.Core.EventType.Land)));
        landedAt = runner.Sim.Distance;
        for (int i = 0; i < 8; i++) yield return new WaitForEndOfFrame();
        var all = new ParticleSystem.Particle[powder.particleCount];
        powder.GetParticles(all);
        puffs = all.Select(p => p.position).ToArray();
        Assert.That(puffs, Is.Not.Empty);
        Assert.That(puffs.Average(p => p.z), Is.LessThan(0f), "behind the rider, not over the track ahead");
    }
}
