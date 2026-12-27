using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real scene and checks that each trick has its own silhouette and that a cut trick turns into a fall.</summary>
public sealed class RiderPoseTests
{
    private const float FrameSeconds = 1f / 60f;
    private GameRunner runner;
    private double queuedAt;
    private Transform body, figure, head, board, leftHand, rightHand, rightPalm;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator Each_trick_has_its_own_silhouette()
    {
        yield return PlayTo(Trick.Grab, 0.6);
        float grabHeight = Height(), grabHands = HandsApart();
        yield return PlayTo(Trick.SpinLeft, 0.5);
        float spinHeight = Height(), spinHands = HandsApart(), spinUp = figure.up.y;
        yield return PlayTo(Trick.Flip, 0.5);
        float flipHeight = Height(), flipUp = figure.up.y;

        Assert.That(grabHands, Is.LessThan(-0.5f), "grab: the hand in front high, the other low");
        Assert.That(Mathf.Abs(spinHands), Is.LessThan(0.3f), "spin: arms level");
        Assert.That(spinUp, Is.GreaterThan(0.9f), "spin: upright");
        Assert.That(flipUp, Is.LessThan(-0.5f), "flip: upside down half way through");
        Assert.That(Mathf.Min(spinHeight, flipHeight), Is.GreaterThan(grabHeight + 0.3f), "the grab is bent, the others are tall");
    }

    [UnityTest]
    public IEnumerator The_spin_winds_up_pulls_the_arms_in_and_opens_for_the_landing([Values(Trick.SpinLeft, Trick.SpinRight)] Trick trick)
    {
        yield return PlayTo(trick, 0.15);
        float way = trick == Trick.SpinRight ? 1f : -1f;
        Assert.That(Ahead() * way, Is.LessThan(-20f), "wound up against the spin");
        Assert.That(Turned() * way, Is.InRange(5f, 40f), "turns slowly at first"); // evenly it would be about 49
        while (runner.Sim.TrickProgress < 0.5) yield return new WaitForEndOfFrame();
        Assert.That(Ahead() * way, Is.GreaterThan(35f), "the shoulders lead");
        Assert.That(Vector3.Distance(leftHand.position, rightHand.position), Is.LessThan(0.5f), "arms at the chest");
        while (runner.Sim.TrickProgress < 0.93) yield return new WaitForEndOfFrame();
        Assert.That(Mathf.Abs(Ahead()), Is.LessThan(10f));
        Assert.That(Mathf.Abs(Turned()), Is.LessThan(20f), "nearly round before the end"); // evenly up to 25
        Assert.That(Vector3.Distance(leftHand.position, rightHand.position), Is.GreaterThan(0.9f), "arms open");
    }

    [UnityTest]
    public IEnumerator The_flip_pushes_off_and_turns_over_stretched_with_the_arms_out()
    {
        yield return PlayTo(Trick.Flip, 0.12);
        float pushed = Height();
        Assert.That(Over(), Is.InRange(5f, 36f), "turns slowly at first"); // evenly it would be about 40
        while (runner.Sim.TrickProgress < 0.5) yield return new WaitForEndOfFrame();
        Assert.That(Over(), Is.GreaterThan(170f), "upside down half way");
        float stretched = Height();
        Assert.That(stretched, Is.GreaterThan(pushed + 0.2f), "long");
        Assert.That(Vector3.Distance(leftHand.position, rightHand.position), Is.GreaterThan(0.9f), "arms out");
        while (runner.Sim.TrickProgress < 0.97) yield return new WaitForEndOfFrame();
        Assert.That(Over(), Is.LessThan(8f), "on the feet again before the landing"); // evenly it would be about 10
        Assert.That(Height(), Is.LessThan(stretched - 0.1f), "with bent knees");
    }

    [UnityTest]
    public IEnumerator The_shoulders_move_smoothly_when_the_frames_do_not_fall_on_the_steps_of_the_rules()
    {
        yield return PlayTo(Trick.SpinRight, 0.05);
        Time.captureDeltaTime = 1f / 90f; // the rules take 1, 1 and 2 steps in turn
        while (runner.Sim.TrickProgress < 0.18) yield return new WaitForEndOfFrame();
        float last = Ahead(), lastBy = 0f;
        while (runner.Sim.TrickProgress < 0.29)
        {
            yield return new WaitForEndOfFrame();
            float by = Ahead() - last;
            if (lastBy > 0f) Assert.That(by / lastBy, Is.InRange(0.65f, 1.5f), "from frame to frame");
            last += by;
            lastBy = by;
        }
        Assert.That(lastBy, Is.GreaterThan(1f), "they did move");
    }

    [UnityTest]
    public IEnumerator The_grab_holds_the_board_with_the_nose_up_however_long_it_takes([Values(0.15, 0.3, 0.6)] double seconds)
    {
        yield return PlayTo(Trick.Grab, 0.5, seconds);
        Assert.That(runner.Sim.Time - queuedAt, Is.EqualTo(seconds / 2).Within(FrameSeconds * 1.5f), "the grab really takes that long");
        Assert.That(Vector3.Distance(rightPalm.position, board.TransformPoint(SkeletonRider.HoldAt)), Is.LessThan(0.05f), "the hand is on the edge");
        Assert.That(NoseUp(), Is.GreaterThan(40f));
        while (runner.Sim.CurrentTrick != null) yield return new WaitForEndOfFrame();
        Assert.That(NoseUp(), Is.LessThan(20f), "nearly level when it is over");
    }

    [UnityTest]
    public IEnumerator A_bail_falls_from_where_the_trick_was_cut_and_gets_up_again()
    {
        yield return PlayTo(Trick.Flip, 0.5);
        runner.Sim.QueueTrick(Trick.Flip); // two flips never fit the first ramp
        Quaternion before = Quaternion.identity;
        while (runner.Sim.State == RiderState.Air)
        {
            before = figure.rotation;
            yield return new WaitForEndOfFrame();
        }
        Assert.That(runner.Sim.Hearts, Is.EqualTo(new GameConfig().Hearts - 1), "the second flip was cut short");
        Assert.That(Quaternion.Angle(before, figure.rotation), Is.LessThan(25f), "no snap at touchdown");

        for (float t = 0; t < 0.35f; t += Time.deltaTime) yield return new WaitForEndOfFrame();
        Assert.That(figure.up.y, Is.LessThan(0.3f), "lies on the slope");
        for (float t = 0; t < 0.5f; t += Time.deltaTime) yield return new WaitForEndOfFrame();
        Assert.That(figure.up.y, Is.GreaterThan(0.9f), "is up again");

        // While nothing can hurt the rider they blink: the man, all his clothes and the board together.
        Renderer[] drawn = figure.GetComponentsInChildren<Renderer>();
        Assert.That(drawn.Select(r => r.name), Is.EquivalentTo(new[] { "Board", "head", "jacket_shell", "trousers_cargo", "boots_dial", "gloves_orange", "hat_helmet", "goggles_wide" }));
        int seen = 0, gone = 0;
        while (runner.Sim.Invulnerable > 0)
        {
            yield return new WaitForEndOfFrame();
            Assert.That(drawn.Select(r => r.enabled).Distinct().Count(), Is.EqualTo(1), "all or nothing");
            if (drawn[0].enabled) seen++;
            else gone++;
        }
        Assert.That(seen, Is.GreaterThan(0));
        Assert.That(gone, Is.GreaterThan(0));
        yield return new WaitForEndOfFrame();
        Assert.That(drawn.All(r => r.enabled), "and is there again");
    }

    /// <summary>A new run over the first ramp, up to the given share of the trick, after the frame is drawn.</summary>
    private IEnumerator PlayTo(Trick trick, double progress, double seconds = 0)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<RiderView>().faceSeconds = 0f; // the turn from the menu pages is not part of a trick
        Time.captureDeltaTime = FrameSeconds;
        runner = Object.FindAnyObjectByType<GameRunner>();
        Random.InitState(1); // the same track every time: with a ramp right after the fall, the rider would be in the air instead of blinking
        if (seconds > 0)
        {
            var config = new GameConfig(); // before the run starts: it keeps a copy
            config.Def(trick).Duration = seconds;
            runner.StartTrial(new RunSetup { Seed = 1 }.CreateTrack(config), config, new RunRules(), 0, 0);
        }
        else runner.StartRun(); // instead of PLAY
        body = GameObject.Find("Rider").transform.Find("Body");
        figure = body.Find("Figure");
        board = figure.Find("Board");
        Transform[] bones = figure.Find("Rider look").GetComponentsInChildren<Transform>();
        head = bones.Single(b => b.name == "Head");
        leftHand = bones.Single(b => b.name == "LeftHand"); // in front
        rightHand = bones.Single(b => b.name == "RightHand");
        rightPalm = bones.Single(b => b.name == "RightHandIndex1");
        while (runner.Sim.State != RiderState.Air) yield return null;
        runner.Sim.QueueTrick(trick);
        queuedAt = runner.Sim.Time;
        while (runner.Sim.TrickProgress < progress) yield return new WaitForEndOfFrame();
    }

    private float Height() => Vector3.Distance(head.position, board.position);

    /// <summary>Degrees the shoulders are turned to the right of the board.</summary>
    private float Ahead() => Mathf.DeltaAngle(0f, figure.Find("Hips/Torso").localEulerAngles.y);

    /// <summary>Degrees the whole rider is turned to the right of the way they go.</summary>
    private float Turned() => Mathf.DeltaAngle(0f, body.localEulerAngles.y);

    /// <summary>Degrees the whole rider is turned away from standing upright on the way they go.</summary>
    private float Over() => Quaternion.Angle(Quaternion.identity, body.localRotation);

    /// <summary>Degrees the board points up under the rider.</summary>
    private float NoseUp() => -Mathf.DeltaAngle(0f, board.localEulerAngles.x);

    /// <summary>How much higher the hand at the back is than the one in front, from the rider's own point of view.</summary>
    private float HandsApart() => figure.InverseTransformPoint(rightHand.position).y - figure.InverseTransformPoint(leftHand.position).y;
}
