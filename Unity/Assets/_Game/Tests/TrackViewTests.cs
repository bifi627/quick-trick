using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Checks that the models stand where the rules have the objects, as large as the rules count them.</summary>
public sealed class TrackViewTests
{
    private readonly GameConfig config = new GameConfig();
    private GameRunner runner;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    /// <summary>The box around everything on the track that is visible now and made from models with this beginning of the name.</summary>
    public static Bounds Drawn(string model)
    {
        Renderer[] parts = Visible(model);
        Assert.That(parts, Is.Not.Empty, model);
        Bounds all = parts[0].bounds;
        foreach (Renderer part in parts) all.Encapsulate(part.bounds);
        return all;
    }

    private static Renderer[] Visible(string model) =>
        Object.FindAnyObjectByType<TrackView>().GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.name.StartsWith(model)).ToArray();

    [UnityTest]
    public IEnumerator A_ramp_gets_the_model_of_its_airtime_and_the_height_and_width_of_the_rules()
    {
        double low = 1 - config.RampAirSpread, high = 1 + config.RampAirSpread;
        foreach (var (model, def) in new[] { ("ramp_small", config.SmallRamp), ("ramp_medium", config.MediumRamp), ("ramp_large", config.LargeRamp) })
            foreach (double air in new[] { def.Air * low + 0.001, def.Air, def.Air * high - 0.001 })
            {
                var ramp = new TrackObject(ObjectType.Ramp, 0, 30, def.Half, air);
                yield return Play(ramp);
                Assert.That(Visible("ramp_").Select(r => r.name), Is.EqualTo(new[] { model + "(Clone)" }), $"{air} s of air");
                Bounds drawn = Drawn(model);
                Assert.That(drawn.max.y, Is.EqualTo((float)runner.Config.RampTop(ramp, 30)).Within(0.01f));
                Assert.That(drawn.max.z, Is.EqualTo(30f).Within(0.05f), "the lip, and the snow at its sides");
            }
        yield return Play(new TrackObject(ObjectType.Ramp, 0, 30, half: 1, air: 0.6)); // the one across the whole slope, in the quest Combos
        Assert.That(Drawn("ramp_small").size.x, Is.EqualTo(2f * runner.SlopeHalfWidth).Within(0.8f), "a little more: the snow at its sides");
    }

    [UnityTest]
    public IEnumerator A_missed_coin_stays_when_a_crash_throws_the_rider_back_to_it()
    {
        // The rules drop the coin 4 m behind the rider, just before the crash; the way back brings it within those 4 m again.
        yield return Play(new TrackObject(ObjectType.Coin, 0.6, 20, config.CoinHalf), new TrackObject(ObjectType.Rock, 0, 20 + config.DespawnBehind + 0.3, 0.2));
        Time.captureDeltaTime = 1f / 60f;
        bool dropped = false, back = false;
        while (runner.Sim.Distance < 28)
        {
            dropped |= runner.Sim.Objects.All(o => o.Type != ObjectType.Coin);
            back |= dropped && runner.Sim.Distance < 20 + config.DespawnBehind;
            if (dropped) Assert.That(Visible("coin"), Has.Length.EqualTo(1), "it stays on the track");
            Assert.That(Camera.main.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.name.StartsWith("coin")), Is.Empty, "nobody collected it");
            yield return new WaitForEndOfFrame();
        }
        Assert.That(back, "the crash threw the rider back to the dropped coin");
    }

    [UnityTest]
    public IEnumerator A_collected_coin_flies_to_the_coin_of_the_hud_and_a_missed_one_stays_on_the_track()
    {
        yield return Play(new TrackObject(ObjectType.Coin, 0, 20, config.CoinHalf), new TrackObject(ObjectType.Coin, 0.6, 20, config.CoinHalf));
        Time.captureDeltaTime = 1f / 60f;
        VisualElement end = Object.FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement.Q("coin");
        Camera cam = Camera.main;
        Renderer[] Flying() => cam.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.name.StartsWith("coin")).ToArray();
        Quaternion before = Visible("coin")[0].transform.rotation;
        while (!runner.Sim.Events.Any(e => e.Type == Game.Core.EventType.Coin)) { Assert.That(Flying(), Is.Empty); yield return null; }
        yield return new WaitForEndOfFrame();
        Assert.That(Quaternion.Angle(before, Visible("coin").Single().transform.rotation), Is.GreaterThan(5f), "the other one turns on the track");
        ParticleSystem diamonds = GameObject.Find("/Diamonds").GetComponent<ParticleSystem>();
        Assert.That(diamonds.particleCount, Is.EqualTo(8), "diamonds burst from the collected one");
        Vector2 last = Vector2.zero;
        int frames = 0;
        bool bumped = false;
        Label count = end.Q<Label>("coin-count");
        for (; Flying().Length > 0; frames++)
        {
            Assert.That(count.text, Is.EqualTo("0"), "it is not there yet");
            last = cam.WorldToViewportPoint(Flying().Single().transform.position);
            Assert.That(last.x, Is.InRange(0f, 1f));
            if (last.y > 0.6f && last.y < 0.8f) Assert.That(Mathf.Abs(last.x - 0.5f), Is.GreaterThan(0.12f), "beside the track ahead");
            yield return new WaitForEndOfFrame();
            bumped |= end.ClassListContains("bump");
        }
        Assert.That(frames, Is.InRange(20, 40), "about half a second");
        Rect box = end.worldBound, all = end.panel.visualTree.worldBound;
        Assert.That(1f - last.y, Is.InRange(box.yMin / all.height - 0.03f, box.yMax / all.height + 0.03f), "at its height");
        Assert.That(last.x, Is.EqualTo(box.center.x / all.width).Within(0.08f));
        Assert.That(bumped);
        Assert.That((count.text, count.resolvedStyle.display), Is.EqualTo(("1", DisplayStyle.Flex)));
        Assert.That(diamonds.particleCount, Is.Zero, "and are gone by then");
        Assert.That(runner.Sim.Distance, Is.GreaterThan(20 + config.DespawnBehind), "the rules have dropped the other one");
        Assert.That(Visible("coin").Single().transform.position.x, Is.EqualTo(0.6f * runner.SlopeHalfWidth).Within(0.01f), "but it stays where it is");
        while (runner.Sim.Distance < 33) yield return null;
        yield return new WaitForEndOfFrame();
        Assert.That(Visible("coin").Concat(Flying()), Is.Empty, "until it is behind the camera");
    }

    [UnityTest]
    public IEnumerator A_rock_shows_through_a_coin_before_it_but_a_tree_does_not()
    {
        const int Width = 540, Height = 1200;
        var picture = new RenderTexture(Width, Height, 24);
        var pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        // The colour where the coin is, below its middle: there the camera looks past it at the foot of whatever stands behind.
        Color Shot()
        {
            Camera cam = Camera.main;
            RenderTexture before = cam.targetTexture;
            cam.targetTexture = picture;
            cam.Render();
            Vector3 at = cam.WorldToViewportPoint(new Vector3(0f, 0.65f, 25f));
            cam.targetTexture = before;
            RenderTexture.active = picture;
            pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = null;
            return pixels.GetPixel((int)(at.x * Width), (int)(at.y * Height));
        }
        foreach (var (type, half, through) in new[] { (ObjectType.Rock, config.RockHalf, true), (ObjectType.Tree, config.TreeHalf, false) })
        {
            yield return Play(new TrackObject(ObjectType.Coin, 0, 25, config.CoinHalf), new TrackObject(type, 0, 25, half));
            foreach (Renderer coin in Visible("coin")) coin.transform.rotation = Quaternion.identity; // its face to the camera
            Color with = Shot();
            foreach (Renderer part in Visible(type == ObjectType.Rock ? "rock_" : "tree_")) part.enabled = false;
            Color without = Shot();
            Assert.That(without.r - without.b, Is.GreaterThan(0.3f), $"{type}: the coin is there, and gold");
            if (through) Assert.That(with.r - with.b, Is.LessThan(0.15f), $"{type}: much more rock than gold");
            else Assert.That(with.r - with.b, Is.EqualTo(without.r - without.b).Within(0.1f), $"{type}: nothing but the coin");
        }
        Object.Destroy(picture);
        Object.Destroy(pixels);
    }

    [UnityTest]
    public IEnumerator Obstacles_and_coins_are_as_wide_as_the_rules_count_them()
    {
        foreach (float x in new[] { -0.6f, 0.45f })
            foreach (float half in new[] { 0.1f, 0.4f, 0.55f })
            {
                yield return Play(new TrackObject(ObjectType.Barrier, x, 30, half));
                Bounds barrier = Drawn("barrier");
                Assert.That(barrier.center.x, Is.EqualTo(x * runner.SlopeHalfWidth).Within(0.01f));
                Assert.That(barrier.size.x, Is.EqualTo(2f * half * runner.SlopeHalfWidth).Within(0.01f));
                Assert.That(barrier.min.z, Is.EqualTo(30f + TrackView.BoardNose).Within(0.01f), "its front is where the board's nose is when the rules call a crash");
            }

        for (int variant = 0; variant < 3; variant++)
        {
            yield return Play(new TrackObject(ObjectType.Rock, 0.5, 30, config.RockHalf), new TrackObject(ObjectType.Coin, 0, 25, config.CoinHalf));
            Assert.That(Drawn("rock_").size.x, Is.EqualTo(2f * (float)config.RockHalf * runner.SlopeHalfWidth).Within(0.01f));
            Assert.That(Visible("snow_heap").Length, Is.EqualTo(1), "snow at the foot of the rock, and none at the coin");
            Assert.That(Drawn("snow_heap").max.y, Is.LessThan(0.2f), "too low to be taken for a part of it");
            Assert.That(Visible("coin").Single().localBounds.size.x, Is.EqualTo(2f * (float)config.CoinHalf * runner.SlopeHalfWidth).Within(0.01f), "of the model, because it turns");
        }

        // Of a tree only the trunk counts, so it is the trunk that has the width.
        for (int variant = 0; variant < 3; variant++)
        {
            yield return Play(new TrackObject(ObjectType.Tree, 0, 30, config.TreeHalf));
            Mesh tree = Visible("tree_").Single().GetComponent<MeshFilter>().sharedMesh;
            float trunk = tree.vertices.Where(v => v.y < 0.1f).Max(v => new Vector2(v.x, v.z).magnitude);
            Assert.That(trunk, Is.EqualTo((float)config.TreeHalf * runner.SlopeHalfWidth).Within(0.01f));
        }
    }

    [UnityTest]
    public IEnumerator The_finish_gate_appears_ahead_and_the_slope_fits_between_its_posts()
    {
        yield return Play();
        Assert.That(Visible("Finish"), Is.Empty, "a run without a finish");
        runner.StartChallenge("grab");
        float finish = (float)runner.Challenge.Rules.FinishAt;
        while (runner.Sim.Distance < finish - 100) runner.Sim.Step(0);
        yield return new WaitForEndOfFrame();
        Assert.That(Drawn("Finish").center.z, Is.EqualTo(finish).Within(0.01f));
        // From the snow up to the banner nothing stands on the slope.
        Vector3[] gate = Visible("Finish").Single().GetComponent<MeshFilter>().sharedMesh.vertices;
        Assert.That(gate.Where(v => v.y > 0.1f && v.y < 3.5f).Min(v => Mathf.Abs(v.x)), Is.GreaterThanOrEqualTo(runner.SlopeHalfWidth - 0.001f));
    }

    private IEnumerator Play(params TrackObject[] track)
    {
        if (!runner)
        {
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            runner = Object.FindAnyObjectByType<GameRunner>();
        }
        runner.StartRun(new FixedTrack(track));
        yield return new WaitForEndOfFrame();
    }
}
