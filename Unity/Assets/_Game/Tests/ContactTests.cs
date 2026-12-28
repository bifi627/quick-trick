using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Plays the real scene and checks that the board is drawn on what it touches, and tilts with it.</summary>
public sealed class ContactTests
{
    private GameRunner runner;
    private Transform rider;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator The_board_rides_up_the_ramp_and_the_jump_starts_at_its_lip()
    {
        var ramp = new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 2);
        yield return Play(ramp);
        while (runner.Sim.Distance < 19) yield return null;
        yield return new WaitForEndOfFrame();

        float top = (float)runner.Config.RampTop(ramp, rider.position.z);
        Assert.That(top, Is.GreaterThan(0.8f));
        Assert.That(rider.position.y, Is.EqualTo(top).Within(0.05f), "the board is on the ramp");
        Assert.That(-rider.forward.y, Is.LessThan(-0.25f), "nose up");
        // Asked of the drawn ramp itself, so the rider and the picture cannot drift apart.
        Bounds drawn = TrackViewTests.Drawn("ramp_");
        Assert.That(drawn.max.y, Is.EqualTo(1.4f).Within(0.1f));
        Assert.That(drawn.min.z, Is.EqualTo(17f).Within(0.1f));

        while (runner.Sim.State != RiderState.Air) yield return null;
        Assert.That(rider.position.y, Is.GreaterThan(1.2f), "the jump starts at the lip, not in the snow");
        float last = 0f;
        while (runner.Sim.State == RiderState.Air) { last = rider.position.y; yield return null; }
        Assert.That(last, Is.LessThan(0.4f), "and comes down to the snow");
        Assert.That(rider.up.y, Is.GreaterThan(0.99f), "level again");
    }

    [UnityTest]
    public IEnumerator The_board_never_cuts_into_a_ramp()
    {
        // Straight up each size, up the middle one in a curve, and down onto one out of a jump.
        foreach (var (air, steer, fromJump) in new[] { (0.9, 0.0, false), (1.4, 0.0, false), (2.4, 0.0, false), (1.4, 0.03, false), (2.4, 0.0, true) })
        {
            var ramp = new TrackObject(ObjectType.Ramp, steer > 0 ? 0.15 : 0, fromJump ? 46 : 20, 0.19, air: air);
            yield return Play(fromJump ? new[] { new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 1.4), ramp } : new[] { ramp });
            float slope = (float)(runner.Config.RampTop(ramp, ramp.Z) / runner.Config.RampLength), deepest = 1f, steepest = 0f, turned = 0f;
            while (rider.position.z < ramp.Z + 1)
            {
                if (steer > 0 && rider.position.z > 14 && rider.position.z < 19) runner.Sim.Step(steer); // not at the lip: the runner has to see the launch
                yield return new WaitForEndOfFrame(); // the rider is tilted after a plain yield
                steepest = Mathf.Max(steepest, rider.forward.y);
                if (rider.position.z > 14) turned = Mathf.Max(turned, rider.forward.x);
                foreach (float end in new[] { -0.75f, 0f, 0.75f })
                {
                    Vector3 point = rider.position + rider.forward * end;
                    if (point.z > ramp.Z) continue; // past the lip there is nothing to cut into
                    deepest = Mathf.Min(deepest, point.y - Mathf.Max(0f, slope * (point.z - (float)ramp.Z + (float)runner.Config.RampLength)));
                }
            }
            string which = $"air {air}, steer {steer}, from a jump: {fromJump}";
            Assert.That(deepest, Is.GreaterThan(-0.02f), which);
            Assert.That(steepest, Is.EqualTo(Mathf.Sin(Mathf.Atan(slope))).Within(0.03f), which + ": lies flat on it");
            Assert.That(turned, steer > 0 ? Is.GreaterThan(0.1f) : Is.LessThan(0.01f), which + ": turned");
            Assert.That(runner.Record.Jumps, Is.EqualTo(fromJump ? 2 : 1), which + ": launched");
        }
    }

    [UnityTest]
    public IEnumerator The_board_points_along_the_jump_and_is_level_when_it_lands()
    {
        foreach (double air in new[] { 0.9, 1.4, 2.4 })
        {
            yield return Play(new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: air));
            while (runner.Sim.State != RiderState.Air) yield return null;
            Vector3 last = rider.position;
            float left = 1f;
            while (true)
            {
                yield return new WaitForEndOfFrame();
                if (runner.Sim.State != RiderState.Air) break;
                Vector3 way = (rider.position - last).normalized;
                last = rider.position;
                left = (float)(runner.Sim.AirTotal - runner.Sim.AirElapsed);
                string when = $"air {air}, {left:0.00} s left";
                // It follows with a small delay, and levels out at the end.
                if (runner.Sim.AirElapsed > 0.15 && left > 0.25f) Assert.That(rider.forward.y, Is.EqualTo(way.y).Within(0.08f), when);
                Assert.That((rider.position + rider.forward * 0.75f).y, Is.GreaterThan(-0.02f), when + ": the nose stays out of the snow");
                if (left is > 0.25f and < 0.3f) Assert.That(rider.forward.y, Is.LessThan(-0.08f), when + ": nose down");
            }
            for (int i = 0; i < 4; i++) yield return new WaitForEndOfFrame(); // the last centimetres
            Assert.That(rider.forward.y, Is.Zero.Within(0.02f), $"air {air}: level on the snow");
        }
    }

    [UnityTest]
    public IEnumerator A_lip_that_a_jump_clears_does_not_lift_the_nose()
    {
        var first = new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 1.4);
        yield return Play(first);
        while (rider.position.z < 40) yield return null;
        // The same jump again, over a lip 5 cm below it.
        double lip = rider.position.z, air = (rider.position.y - 0.05) / runner.Config.RampRise;
        yield return Play(first, new TrackObject(ObjectType.Ramp, 0, lip, 0.19, air: air));
        float steepest = 0f;
        while (rider.position.z < lip + 0.5)
        {
            yield return null;
            if (rider.position.z > lip - 3) steepest = Mathf.Max(steepest, runner.BoardPitch);
        }
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Air));
        Assert.That(steepest, Is.LessThan(1f));
    }

    [UnityTest]
    public IEnumerator A_low_pass_over_a_ramp_never_snaps_down_at_its_lip()
    {
        // The jump lasts to about 48 m. The second lip is higher than its arc, once with 0.4 s left (flies on) and once with 0.1 s (caught).
        foreach (var (lip, launches) in new[] { (40, 1), (46, 2) })
        {
            var ramp = new TrackObject(ObjectType.Ramp, 0, lip, 0.19, air: 4);
            yield return Play(new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 1.4), ramp);
            while (runner.Sim.Distance < 21) yield return null;
            runner.Sim.QueueTrick(Trick.Grab);
            float last = rider.position.y;
            while (runner.Sim.Distance < 52)
            {
                yield return null;
                Assert.That(last - rider.position.y, Is.LessThan(0.25f), $"at {rider.position.z} m");
                last = rider.position.y;
            }
            Assert.That(runner.Record.Jumps, Is.EqualTo(launches));
            Assert.That(Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q<Label>(className: "sign-word").text, Is.EqualTo("CLEAN"), "not hidden by the second launch");
        }
    }

    [UnityTest]
    public IEnumerator Sliding_off_the_side_of_a_ramp_drops_the_board_to_the_snow()
    {
        yield return Play(new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 2));
        while (runner.Sim.Distance < 17.3) yield return null;
        runner.Sim.Step(0.9); // the board has weight, so getting off takes about 2 m
        float before = 0f;
        while (runner.Sim.Ramp != null) { before = rider.position.y; yield return null; }
        yield return null;
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Ground), "slid off before the lip");
        Assert.That(before, Is.GreaterThan(0.5f));
        Assert.That(rider.position.y, Is.GreaterThan(before - 0.25f), "falls, does not snap down");
        for (int i = 0; i < 6; i++) yield return null;
        Assert.That(rider.position.y, Is.LessThan(before).And.GreaterThan(0.3f), "still falling");
        for (int i = 0; i < 30; i++) yield return null;
        Assert.That(rider.position.y, Is.EqualTo(0f).Within(0.001f), "back on the snow");
    }

    [UnityTest]
    public IEnumerator The_board_turns_and_leans_into_a_curve()
    {
        yield return Play();
        for (int i = 0; i < 20; i++) { runner.Sim.Step(0.02); yield return null; } // about 5 m/s to the right
        yield return new WaitForEndOfFrame();
        Assert.That(rider.forward.x, Is.GreaterThan(0.1f), "points to the right");
        Assert.That(rider.up.x, Is.GreaterThan(0.1f), "leans to the right");
        for (int i = 0; i < 40; i++) yield return null;
        Assert.That(rider.up.y, Is.GreaterThan(0.999f), "level again when it rides straight");
    }

    [UnityTest]
    public IEnumerator A_head_on_hit_stops_the_board_at_the_rock_and_throws_it_back()
    {
        yield return Play(new TrackObject(ObjectType.Rock, 0, 20, 0.085));
        while (runner.Sim.Hearts == 3) yield return null;
        yield return new WaitForEndOfFrame();
        float front = TrackViewTests.Drawn("rock_").min.z, nose = rider.position.z + 0.75f;
        Assert.That(nose, Is.EqualTo(front).Within(0.35f), "the nose touches the rock, give or take one step");
        for (float s = 0; s < 0.5f; s += Time.deltaTime) yield return null; // not frames: a hit slows time
        Assert.That(rider.position.z + 0.75f, Is.LessThan(front - 0.5f), "thrown back from it");
    }

    private IEnumerator Play(params TrackObject[] track)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<RiderView>().faceSeconds = 0f; // the turn from the menu pages would count as a turn of the board
        Time.captureDeltaTime = 1f / 60f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        rider = GameObject.Find("Rider").transform;
        runner.StartRun(new FixedTrack(track));
    }
}
