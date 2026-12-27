using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Plays the real scene over a ramp, a rail and its pop, and checks what the player sees on the way.</summary>
public sealed class RailTests
{
    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator The_rider_stands_on_the_rail_the_hud_counts_up_and_the_landing_banks_everything()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        Transform rider = GameObject.Find("Rider").transform;
        VisualElement ui = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
        Label word = ui.Q<Label>(className: "sign-word"), points = ui.Q<Label>(className: "sign-points");
        var rail = new TrackObject(ObjectType.Rail, 0, 30, 0.07, air: 0.8, length: 40);
        runner.StartRun(new FixedTrack(new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 1.4), rail,
            new TrackObject(ObjectType.Coin, 0, 60, 0.085, line: 1, lineSize: 1)));

        while (runner.Sim.State != RiderState.Air) yield return null;
        runner.Sim.QueueTrick(Trick.Grab);
        // The jump comes down about half way along the rail, where the beam is well above the snow.
        for (int onRail = 0; onRail < 20; onRail += runner.Sim.State == RiderState.Grind ? 1 : 0)
        {
            yield return null;
            if (rider.position.z > 30.5f)
                Assert.That(rider.position.y, Is.GreaterThan(TrackView.RailTop(rail, rider.position.z) - 0.05f), "never below the beam");
        }
        yield return new WaitForEndOfFrame();
        Assert.That(rider.position.y, Is.EqualTo(TrackView.RailTop(rail, rider.position.z)).Within(0.03f), "the board is on the rail");
        // Asked of the drawn beam itself, so the rider and the picture cannot drift apart.
        Bounds beam = TrackViewTests.Drawn("rail_beam");
        Assert.That(beam.min.z, Is.EqualTo(30f).Within(0.1f));
        Assert.That(beam.max.z, Is.EqualTo(70f).Within(0.1f));
        Assert.That(beam.max.y, Is.EqualTo(TrackView.RailTop(rail, 70)).Within(0.02f));
        Assert.That(word.text, Is.EqualTo("GRIND"));
        int first = int.Parse(points.text);
        Assert.That(first, Is.GreaterThan(100), "the grab counts too");
        for (int i = 0; i < 10; i++) yield return null;
        yield return new WaitForEndOfFrame();
        Assert.That(int.Parse(points.text), Is.GreaterThan(first), "it counts up");

        while (runner.Sim.Distance < 60) yield return null;
        yield return new WaitForEndOfFrame();
        Label bonus = ui.Q<Label>("line-bonus");
        Assert.That((bonus.ClassListContains("show"), bonus.text), Is.EqualTo((true, "+" + runner.Config.LineBonus)), "the line of coins");

        float last = 0f, step = 0f;
        while (runner.Sim.State == RiderState.Grind) { last = rider.position.y; yield return null; }
        step = Mathf.Abs(rider.position.y - last);
        Assert.That(step, Is.LessThan(0.15f), "the pop starts from the end of the rail, without a jump in height");
        while (runner.Sim.State == RiderState.Air) { last = rider.position.y; yield return null; }
        Assert.That(last, Is.LessThan(0.3f), "and comes down to the snow");
        yield return new WaitForEndOfFrame();
        Assert.That(word.text, Is.EqualTo("CLEAN"));
        Assert.That(int.Parse(points.text), Is.GreaterThan(300), "the grab and over 17 m of rail");
        Assert.That(runner.Record.Rails, Is.EqualTo(1));
    }
}
