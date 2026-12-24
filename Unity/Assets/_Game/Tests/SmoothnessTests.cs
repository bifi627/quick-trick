using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Plays the real scene and checks that the picture moves evenly. These are the faults a player sees as stutter
/// although the frame rate is fine. Frame time itself is not measured here: it depends on the machine.
/// </summary>
public sealed class SmoothnessTests
{
    // Not a multiple of the rules' 1/120 s, so frames run one step or two and interpolation is in play.
    private const float FrameSeconds = 1f / 90f;
    // Hands off, this covers the first ramp, the jump, the landing and the ramp leaving the picture. The track is random after
    // its fixed opening. The opening's rock lies under the jump or inside the safe moment after landing, and the run ends before the first random row matters.
    private const float RunSeconds = 4f;

    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator A_hands_off_run_moves_evenly_through_the_first_jump()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Object.FindAnyObjectByType<SpeedFeel>().strength.view = 0f; // the camera comes closer with speed on purpose; this is about unwanted movement
        Object.FindAnyObjectByType<FeelView>().menuSeconds = 0f; // likewise the way out from the menu pages
        Time.captureDeltaTime = FrameSeconds; // every frame counts as the same time, however long it really took
        var runner = Object.FindAnyObjectByType<GameRunner>();
        runner.StartRun(); // instead of PLAY
        yield return null;
        yield return null;

        var view = Object.FindAnyObjectByType<TrackView>().transform;
        Transform rider = GameObject.Find("Rider").transform;
        Transform cam = Camera.main.transform;
        // A test resumes after Update and before LateUpdate: the rider has moved this frame, the camera has not yet.
        // So the camera is compared with where the rider was one frame earlier.
        Vector3 riderBefore = rider.position;
        yield return null;
        Vector3 offset = cam.position - riderBefore;
        riderBefore = rider.position;
        bool jumped = false;

        for (int frame = 0; frame < RunSeconds / FrameSeconds; frame++)
        {
            yield return null;
            jumped |= runner.Sim.State == RiderState.Air;

            // 1. The rider is drawn at the speed the rules say, on every frame.
            float drawnSpeed = (rider.position.z - riderBefore.z) / FrameSeconds;
            Assert.That(drawnSpeed, Is.EqualTo((float)runner.Sim.Speed).Within(0.2f),
                $"frame {frame}: drawn speed differs from the rules' speed");

            // 2. The camera does not drift toward or away from the rider (it may lag sideways only).
            Vector3 now = cam.position - riderBefore;
            riderBefore = rider.position;
            Assert.That(now.z, Is.EqualTo(offset.z).Within(0.01f), $"frame {frame}: camera distance along the track changed");
            Assert.That(now.y, Is.EqualTo(offset.y).Within(0.01f), $"frame {frame}: camera height over the rider changed");

            // 3. Pooled objects are hidden through their renderer. Switching objects off stalls frames.
            foreach (Transform shape in view)
                Assert.That(shape.gameObject.activeSelf, $"frame {frame}: {shape.name} was switched off");
        }

        Assert.That(jumped, "the run never left the ground, so the jump was not covered");
        Assert.That(runner.Sim.Hearts, Is.EqualTo(new GameConfig().Hearts), "the run was meant to end before the first hit");
    }
}
