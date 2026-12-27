using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real scene through a jump that ends in a bail and checks camera, snow, landing tone and slow motion. Then the powder of a clean and a sloppy landing.</summary>
public sealed class FeelTests
{
    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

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
        Assert.That(Time.timeScale, Is.LessThan(0.5f), "a bail slows time");

        float slowed = 0f;
        while (Time.timeScale < 1f && slowed < 5f)
        {
            yield return new WaitForEndOfFrame();
            slowed += Time.unscaledDeltaTime;
        }
        Assert.That(Time.timeScale, Is.EqualTo(1f), "and lets it go again");
    }

    [UnityTest]
    public IEnumerator Powder_flies_in_a_ring_from_a_clean_landing_and_in_a_cloud_from_a_sloppy_one_and_further_after_more_air()
    {
        var clean = new Vector3[2][];
        for (int i = 0; i < 2; i++)
        {
            yield return Land(i == 0 ? 0.9 : 1.9, late: false);
            clean[i] = puffs;
            Assert.That(puffs.Min(p => new Vector2(p.x, p.z).magnitude), Is.GreaterThan(0.6f), "a ring: the rider in its middle stays visible");
            Assert.That(puffs.Average(p => p.x), Is.Zero.Within(0.1f), "and even");
        }
        Assert.That(clean[1].Max(p => p.x), Is.GreaterThan(1.3f * clean[0].Max(p => p.x)), "more air, larger ring");

        yield return Land(1.4, late: true);
        Assert.That(puffs.Min(p => new Vector2(p.x, p.z).magnitude), Is.LessThan(0.6f), "a cloud, not a ring");
        Assert.That(puffs.Average(p => p.z), Is.LessThan(-0.3f), "behind the rider, not over the track ahead");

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

    /// <summary>One jump with a spin, clean or just too late, and the powder a moment after the landing.</summary>
    private IEnumerator Land(double air, bool late, double nextRamp = 1000)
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
        runner.Sim.QueueTrick(Trick.SpinRight);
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
    }
}
