using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real scene through a jump that ends in a bail and checks camera, snow, landing tone and slow motion.</summary>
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
}
