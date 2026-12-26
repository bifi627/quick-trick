using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>Plays the real scene over a ramp into a rock and reads the drawn track and marks from their mesh.</summary>
public sealed class GroundTests
{
    [TearDown]
    public void RestoreTime() => Time.captureDeltaTime = 0f;

    [UnityTest]
    public IEnumerator The_track_breaks_off_in_a_jump_and_landing_and_crash_leave_marks()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 60f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        Transform rider = GameObject.Find("Rider").transform;
        runner.StartRun(new FixedTrack(new TrackObject(ObjectType.Ramp, 0, 20, 0.19, air: 1), new TrackObject(ObjectType.Rock, 0, 60, 0.12)));

        while (runner.Sim.State != RiderState.Air) yield return null;
        while (runner.Sim.State == RiderState.Air) yield return null;
        float landing = rider.position.z;
        while (runner.Sim.Hearts == 3) yield return null;
        for (float s = 0; s < 0.3f; s += Time.deltaTime) yield return null; // not frames: a hit slows time
        yield return new WaitForEndOfFrame();

        Mesh mesh = GameObject.Find("Marks").GetComponent<MeshFilter>().sharedMesh;
        Rect[] track = Pieces(mesh, mark: false), marks = Pieces(mesh, mark: true);
        for (float z = 1f; z < 58f; z++)
        {
            bool ramp = z > 16f && z < 20f, air = z >= 20f && z < landing;
            if (Mathf.Abs(z - 17f) < 1f || Mathf.Abs(z - landing) < 1f) continue; // the edges, give or take a frame
            Assert.That(track.Any(p => p.yMin <= z && z <= p.yMax), Is.EqualTo(!ramp && !air), $"track at {z} m, landed at {landing} m");
        }
        Assert.That(track.Where(p => p.yMin < 18f).Max(p => p.yMax), Is.EqualTo(17f).Within(0.5f), "the track runs up to the ramp, give or take a frame and a step");
        Assert.That(marks.Length, Is.EqualTo(2));
        Assert.That(marks.Min(m => m.center.y), Is.EqualTo(landing).Within(0.7f), "a mark where the board came down");
        Assert.That(marks.Max(m => m.center.y), Is.EqualTo(rider.position.z).Within(0.7f), "a mark under the fallen rider");

        yield return null; // now it is after Update and before LateUpdate, as when the retry button is tapped
        runner.StartRun(new FixedTrack());
        while (runner.Sim.Distance < 10) yield return null;
        yield return new WaitForEndOfFrame();
        Assert.That(Pieces(mesh, mark: true), Is.Empty, "a new run starts on fresh ground");
        track = Pieces(mesh, mark: false);
        Assert.That(track.Any(p => p.yMin <= 5f && 5f <= p.yMax), "and draws its own track");
        Assert.That(track.Max(p => p.yMax), Is.LessThan(12f), "with nothing left of the old one");
    }

    /// <summary>The drawn quads as seen from above, x across and y along the slope.</summary>
    private static Rect[] Pieces(Mesh mesh, bool mark)
    {
        Vector3[] v = mesh.vertices;
        Vector2[] uv = mesh.uv;
        return Enumerable.Range(0, v.Length / 4).Select(q => q * 4)
            .Where(i => v[i + 3] != Vector3.zero && uv[i].x >= 0.5f == mark)
            .Select(i => Rect.MinMaxRect(v[i].x, v[i].z, v[i + 3].x, v[i + 3].z)).ToArray();
    }
}
