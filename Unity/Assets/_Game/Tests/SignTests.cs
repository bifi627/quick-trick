using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using EventType = Game.Core.EventType;

/// <summary>Plays the real scene and checks the signs of the HUD that stand for words: the one beside the rider, the badge of a perfect take-off and the heart that breaks.</summary>
public sealed class SignTests
{
    private GameRunner runner;
    private VisualElement ui, combo;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator A_bail_strikes_the_points_through_and_the_sign_breaks_and_falls()
    {
        yield return Play(Ramp(20));
        yield return Until(RiderState.Air);
        for (int i = 0; i < 5; i++) runner.Sim.QueueTrick(Trick.Flip);
        yield return Until(RiderState.Ground);
        Assert.That(runner.Sim.Events.Any(e => e.Type == EventType.Bail));
        Assert.That((Shown("show"), Shown("bad"), Word), Is.EqualTo((true, true, "BAIL")));
        Assert.That(ui.Q(className: "strike").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        int points = int.Parse(Points);
        Assert.That(points, Is.GreaterThan(100), "what is lost");
        long score = long.Parse(ui.Q<Label>("score").text);
        Assert.That(ui.Q("hearts").Children().Count(h => h.childCount > 0), Is.EqualTo(1), "one heart breaks");

        VisualElement piece = ui.Q(className: "piece"), sign = ui.Q(className: "sign");
        for (float s = 0f; piece.resolvedStyle.display == DisplayStyle.None || sign.resolvedStyle.visibility == Visibility.Visible; s += Time.deltaTime) // not frames: a bail slows time
        {
            Assert.That(s, Is.LessThan(1f));
            yield return new WaitForEndOfFrame();
        }
        float top = piece.worldBound.y;
        for (float s = 0f; s < 0.5f; s += Time.deltaTime) yield return new WaitForEndOfFrame();
        Assert.That(piece.worldBound.y, Is.GreaterThan(top + 50f), "it falls");
        for (float s = 0f; s < 0.5f; s += Time.deltaTime) yield return new WaitForEndOfFrame();
        Assert.That(Shown("show"), Is.False);
        Assert.That(long.Parse(ui.Q<Label>("score").text) - score, Is.LessThan(points), "nothing is paid");
    }

    [UnityTest]
    public IEnumerator A_landing_whose_sign_is_still_up_pays_at_once_when_the_next_trick_needs_the_sign()
    {
        yield return Play(Ramp(20), Ramp(52));
        yield return Until(RiderState.Air);
        runner.Sim.QueueTrick(Trick.Grab);
        yield return Until(RiderState.Ground);
        Assert.That((Word, Points), Is.EqualTo(("CLEAN", "+100")));
        int paid = 0;
        Object.FindAnyObjectByType<Hud>().Paid += e => paid += e.Score;
        yield return Until(RiderState.Air);
        Assert.That((paid, Word), Is.EqualTo((0, "CLEAN")), "a jump without a trick leaves it");
        runner.Sim.QueueTrick(Trick.SpinLeft);
        yield return new WaitForEndOfFrame();
        yield return new WaitForEndOfFrame();
        Assert.That((paid, Word, Shown("good")), Is.EqualTo((100, "SPIN", false)));
    }

    [UnityTest]
    public IEnumerator A_bail_of_a_trick_from_the_last_moment_does_not_strike_the_landing_before([Values(0.4, 1.4)] double air)
    {
        bool waits = air < 1; // the landing before has not paid yet
        yield return Play(Ramp(20), new TrackObject(ObjectType.Ramp, 0, 52, 0.19, air: air));
        yield return Until(RiderState.Air);
        runner.Sim.QueueTrick(Trick.Grab);
        yield return Until(RiderState.Ground);
        int paid = 0;
        Object.FindAnyObjectByType<Hud>().Paid += e => paid += e.Score;
        yield return Until(RiderState.Air);
        while (runner.Sim.AirTotal - runner.Sim.AirElapsed > 1.0 / 60) yield return new WaitForEndOfFrame();
        Assert.That(paid, Is.EqualTo(waits ? 0 : 100));
        runner.Sim.QueueTrick(Trick.Flip);
        yield return new WaitForEndOfFrame();
        Assert.That(runner.Sim.State, Is.EqualTo(RiderState.Ground), "the sign had no frame to show the flip");
        Assert.That((Word, Points, paid), Is.EqualTo(("BAIL", "0", 100)));
    }

    [UnityTest]
    public IEnumerator A_perfect_take_off_shows_its_badge_which_makes_room_for_the_sign([Values(true, false)] bool perfect)
    {
        yield return Play(new TrackObject(ObjectType.Ramp, perfect ? 0 : 0.17, 20, 0.19, air: 1.4));
        VisualElement boost = ui.Q("boost");
        yield return Until(RiderState.Air);
        Assert.That(runner.Sim.Events.Single(e => e.Type == EventType.Launch).Quality == HitQuality.Perfect, Is.EqualTo(perfect));
        Assert.That((boost.ClassListContains("show"), boost.ClassListContains("corner")), Is.EqualTo((perfect, false)));
        runner.Sim.QueueTrick(Trick.Grab);
        yield return new WaitForEndOfFrame();
        yield return new WaitForEndOfFrame();
        Assert.That((boost.ClassListContains("show"), boost.ClassListContains("corner")), Is.EqualTo((perfect, true)));
        yield return Until(RiderState.Ground);
        Assert.That(boost.ClassListContains("show"), Is.False);
    }

    private static TrackObject Ramp(double z) => new TrackObject(ObjectType.Ramp, 0, z, 0.19, air: 1.4);

    private string Word => ui.Q<Label>(className: "sign-word").text;
    private string Points => ui.Q<Label>(className: "sign-points").text;
    private bool Shown(string style) => combo.ClassListContains(style);

    private IEnumerator Play(params TrackObject[] track)
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        runner = Object.FindAnyObjectByType<GameRunner>();
        ui = Object.FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement;
        combo = ui.Q("combo");
        runner.StartRun(new FixedTrack(track));
        yield return new WaitForEndOfFrame();
    }

    private IEnumerator Until(RiderState state)
    {
        while (runner.Sim.State != state) yield return new WaitForEndOfFrame();
    }
}
