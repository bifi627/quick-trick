using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Plays the real scene and checks the light of tricks and coins: the trail, the pulse to the score, the band over the rider and the board at the highest multiplier.</summary>
public sealed class TrickViewTests
{
    private readonly GameConfig config = new GameConfig();
    private GameRunner runner;
    private Mesh light;
    private Label score;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator A_trick_leaves_a_trail_that_grows_and_its_landing_sends_light_to_the_score()
    {
        yield return Play(Ramp(20), Ramp(80));
        yield return Until(RiderState.Air);
        Assert.That(light.vertexCount, Is.Zero, "no trail without a trick");
        yield return Trail();
        float wide = WidthOfTrail();
        int pieces = light.vertexCount;
        Assert.That(light.bounds.size.magnitude, Is.GreaterThan(0.5f));
        Assert.That(SameColour(light.colors[0], TrickView.Steps[0]));
        while (runner.Sim.CurrentTrick != null) yield return new WaitForEndOfFrame();
        yield return Frames(20);
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Air));
        Assert.That(light.vertexCount, Is.Zero, "the trail is gone, and nothing flies before the landing pays");

        yield return Until(RiderState.Ground);
        Assert.That(runner.Sim.Multiplier, Is.EqualTo(2));
        string before = score.text;
        int paid = runner.Sim.Events.Single(e => e.Type == Game.Core.EventType.Land).Score;
        VisualElement sign = score.panel.visualTree.Q("combo");
        Assert.That((sign.ClassListContains("show"), sign.ClassListContains("good")), Is.EqualTo((true, true)));
        for (int i = 0; light.vertexCount == 0; i++)
        {
            Assert.That(i, Is.LessThan(70));
            Assert.That(int.Parse(score.text) - int.Parse(before), Is.LessThan(paid / 2), "the points are still beside the rider");
            yield return new WaitForEndOfFrame();
        }
        Assert.That(sign.ClassListContains("show"), Is.False, "the light takes the place of the sign");
        Assert.That(SameColour(light.colors[0], TrickView.Steps[0]), "the light has the colour of the multiplier that was paid");
        Assert.That(score.ClassListContains("bump"), Is.False);
        int frames = 0;
        float side = 0f;
        while (light.vertexCount > 0)
        {
            Assert.That(++frames, Is.LessThan(60));
            Vector3 at = Camera.main.WorldToViewportPoint(light.vertices.Last());
            if (at.y > 0.5f && at.y < 0.7f) side = Mathf.Max(side, Mathf.Abs(at.x - 0.5f));
            yield return new WaitForEndOfFrame();
        }
        Assert.That(side, Is.GreaterThan(0.12f), "beside the track ahead");
        Assert.That(score.ClassListContains("bump"), "the light has arrived");
        Assert.That(int.Parse(score.text), Is.LessThan((long)runner.Sim.Score), "and is counted now");
        yield return Frames(25);
        Assert.That(score.text, Is.EqualTo(((long)runner.Sim.Score).ToString()));

        yield return Until(RiderState.Air);
        yield return Trail();
        Assert.That(WidthOfTrail(), Is.GreaterThan(wide + 0.02f), "wider at a higher multiplier");
        Assert.That(light.vertexCount, Is.GreaterThan(pieces), "and longer");
        Assert.That(SameColour(light.colors[0], TrickView.Steps[1]));

        runner.StartTrial(new FixedTrack(), config, null, 0, 0);
        yield return new WaitForEndOfFrame();
        Assert.That(light.vertexCount, Is.Zero, "nothing is left in a new run");
    }

    [UnityTest]
    public IEnumerator At_the_highest_multiplier_the_board_blazes_with_stars_until_the_multiplier_is_lost()
    {
        config.MultMax = 2; // one trick is enough
        yield return Play(Ramp(20), new TrackObject(ObjectType.Rock, 0, 110, 0.3));
        yield return Until(RiderState.Air);
        yield return Trail();
        Assert.That(Lit("Board"), Is.False);
        yield return Until(RiderState.Ground);
        yield return Frames(60);
        Assert.That((runner.Sim.State, runner.Sim.Multiplier), Is.EqualTo((RiderState.Ground, 2)));
        Assert.That(Lit("Board"));
        Assert.That(light.vertexCount, Is.GreaterThan(18 + 9 * 10), "the halo and more than ten stars, long after the landing");
        while (runner.Sim.Multiplier > 1) yield return new WaitForEndOfFrame(); // the rock
        Assert.That(Lit("Board"), Is.False);
        for (float gone = 0f; gone < 0.6f; gone += Time.deltaTime) yield return new WaitForEndOfFrame();
        Assert.That(light.vertexCount, Is.Zero);
    }

    [UnityTest]
    public IEnumerator A_coin_lights_the_rider_for_a_moment()
    {
        yield return Play(new TrackObject(ObjectType.Coin, 0, 15, config.CoinHalf));
        Assert.That(Lit("jacket"), Is.False);
        while (!runner.Sim.Events.Any(e => e.Type == Game.Core.EventType.Coin)) yield return new WaitForEndOfFrame();
        Assert.That(Lit("jacket"));
        Assert.That(Lit("Board"), Is.False, "only the rider");
        yield return Frames(15);
        Assert.That(Lit("jacket"), Is.False);
    }

    private TrackObject Ramp(double z) => new TrackObject(ObjectType.Ramp, 0, z, 0.3, 1.4);

    private IEnumerator Play(params TrackObject[] track)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        light = GameObject.Find("/Trail").GetComponent<MeshFilter>().sharedMesh;
        score = Object.FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement.Q<Label>("score");
        runner.StartTrial(new FixedTrack(track), config, null, 0, 0);
        yield return new WaitForEndOfFrame();
    }

    private IEnumerator Until(RiderState state)
    {
        while (runner.Sim.State != state) yield return new WaitForEndOfFrame();
    }

    private IEnumerator Trail()
    {
        runner.Sim.QueueTrick(Trick.SpinRight);
        yield return Frames(25);
        Assert.That(runner.Sim.CurrentTrick, Is.Not.Null);
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++) yield return new WaitForEndOfFrame();
    }

    /// <summary>At the board, where the last two corners are.</summary>
    private float WidthOfTrail() => Vector3.Distance(light.vertices[^1], light.vertices[^2]);

    private static bool Lit(string part) => Object.FindAnyObjectByType<RiderView>().GetComponentsInChildren<Renderer>().First(r => r.name.StartsWith(part)).sharedMaterials.Length == 2;

    private static bool SameColour(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
}
