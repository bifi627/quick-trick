#if UNITY_EDITOR // only the editor can load a scene that is not in the build's list
using System.Collections;
using Game.Core;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Rides through the art test scene and checks that its jumps are those of the rules.</summary>
public sealed class PlaygroundTests
{
    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator The_ride_jumps_off_the_ramp_starts_again_at_the_end_and_can_be_stopped()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Playground/Playground.unity", new LoadSceneParameters(LoadSceneMode.Single));
        Time.captureDeltaTime = 1f / 60f;
        yield return null;
        var playground = Object.FindAnyObjectByType<Playground>();
        Transform rider = GameObject.Find("Rider").transform;

        var config = new GameConfig();
        double lip = config.RampRise * config.MediumRamp.Air;
        Assert.That(Physics.Raycast(new Vector3(0f, 5f, 17.99f), Vector3.down, out RaycastHit hit, 10f), Is.True, "a ramp ends at 18 m");
        Assert.That(hit.point.y, Is.EqualTo(lip).Within(0.02), "height of the medium ramp's lip");

        playground.Speed = 40f;
        float highest = 0f, before = 0f, airFrames = 0f;
        for (int frame = 0; rider.position.z >= before; frame++)
        {
            Assert.That(frame, Is.LessThan(400), "200 m at 40 m/s take 5 s");
            before = rider.position.z;
            yield return null;
            if (before > 80f) continue;
            highest = Mathf.Max(highest, rider.position.y);
            if (rider.position.y > 0.01f && rider.position.z > 18f) airFrames++;
        }
        Assert.That(highest, Is.EqualTo(2.96f).Within(0.05f), "metres: the ramp's 0.98 and the arc of 1.4 seconds"); // 0.98 + 6.3 * 6.3 / 20
        Assert.That(airFrames / 60f, Is.EqualTo(config.MediumRamp.Air).Within(0.1), "seconds in the air");
        Assert.That(rider.position.z, Is.LessThan(1f), "back at the start");

        rider.position = new Vector3(0.4f, 0f, 85f); // the 20 m rail from 90 m on
        airFrames = 0f;
        while (rider.position.z < 160f)
        {
            yield return null;
            if (rider.position.y > 0.01f && rider.position.z > 110f) airFrames++;
        }
        Assert.That(airFrames / 60f, Is.EqualTo(config.RailAir(20)).Within(0.1), "seconds in the air after the rail");

        playground.Ride(false);
        Vector3 stopped = rider.position;
        yield return null;
        yield return null;
        Assert.That(rider.position, Is.EqualTo(stopped));
    }
}
#endif
