using System.Collections;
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
    private Transform body, figure, helmet, board;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator Each_trick_has_its_own_silhouette()
    {
        yield return PlayTo(Trick.Grab, 0.7);
        float grabHeight = Height(), grabHands = HandHeight("ArmBack") - HandHeight("ArmFront");
        yield return PlayTo(Trick.SpinLeft, 0.5);
        float spinHeight = Height(), spinHands = HandHeight("ArmBack") - HandHeight("ArmFront"), spinUp = figure.up.y;
        yield return PlayTo(Trick.Flip, 0.5);
        float flipHeight = Height(), flipUp = figure.up.y;

        Assert.That(grabHands, Is.GreaterThan(0.5f), "grab: one hand low, the other high");
        Assert.That(Mathf.Abs(spinHands), Is.LessThan(0.3f), "spin: arms level");
        Assert.That(spinUp, Is.GreaterThan(0.9f), "spin: upright");
        Assert.That(flipUp, Is.LessThan(-0.5f), "flip: upside down half way through");
        Assert.That(spinHeight, Is.GreaterThan(grabHeight + 0.3f).And.GreaterThan(flipHeight + 0.3f), "spin stands tall, the others are tucked");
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
    }

    /// <summary>A new run over the first ramp, up to the given share of the trick, after the frame is drawn.</summary>
    private IEnumerator PlayTo(Trick trick, double progress)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<RiderView>().faceSeconds = 0f; // the turn from the menu pages is not part of a trick
        Time.captureDeltaTime = FrameSeconds;
        runner = Object.FindAnyObjectByType<GameRunner>();
        runner.StartRun(); // instead of PLAY
        body = GameObject.Find("Rider").transform.Find("Body");
        figure = body.Find("Figure");
        board = figure.Find("Board");
        helmet = figure.Find("Hips/Torso/Head/Helmet");
        while (runner.Sim.State != RiderState.Air) yield return null;
        runner.Sim.QueueTrick(trick);
        while (runner.Sim.TrickProgress < progress) yield return new WaitForEndOfFrame();
    }

    private float Height() => Vector3.Distance(helmet.position, board.position);

    private float HandHeight(string arm) => figure.InverseTransformPoint(figure.Find("Hips/Torso/" + arm + "/Glove").position).y;
}
