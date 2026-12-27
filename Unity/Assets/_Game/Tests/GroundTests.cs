using System.Collections;
using System.Linq;
using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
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

    [UnityTest]
    public IEnumerator Snow_banks_and_trees_go_on_beside_the_track_and_never_stand_on_it()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 20f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        Transform rider = GameObject.Find("Rider").transform;
        Renderer[] all = GameObject.Find("Beside").GetComponentsInChildren<Renderer>(), banks = all.Where(r => r.name.StartsWith("snow_bank")).ToArray();
        Renderer[] standing = all.Where(r => r.name != "Field").ToArray();
        float sight = Object.FindAnyObjectByType<GroundView>().Sight;
        Transform far = GameObject.Find("Far").transform;
        runner.StartMetres = 3000f; // fast
        runner.StartRun(new FixedTrack());
        while (rider.position.z < 450f) // past the point where the scenery jumps ahead, twice
        {
            yield return new WaitForEndOfFrame();
            Assert.That(far.position.z, Is.EqualTo(rider.position.z).Within(0.01f), "the mountains never come closer");
            foreach (float side in new[] { -1f, 1f })
                for (float ahead = -8f; ahead <= sight; ahead += 7f) // from the camera to the end of the fog
                    Assert.That(banks.Any(b => b.bounds.center.x * side > 0f && b.bounds.min.z <= rider.position.z + ahead && rider.position.z + ahead <= b.bounds.max.z + 0.01f),
                        $"a bank at {side} {ahead} m from the rider at {rider.position.z} m");
        }
        float edge = runner.SlopeHalfWidth - 0.01f;
        foreach (Renderer one in standing) Assert.That(one.bounds.min.x > edge || one.bounds.max.x < -edge, $"{one.name} at {one.transform.position}");
    }

    [UnityTest]
    public IEnumerator Nothing_on_the_track_appears_before_the_fog_has_let_it_through()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Time.captureDeltaTime = 1f / 30f;
        var runner = Object.FindAnyObjectByType<GameRunner>();
        Camera cam = Camera.main;
        Transform track = Object.FindAnyObjectByType<TrackView>().transform;
        runner.StartMetres = 3000f; // as fast as it gets, so the most metres a frame
        runner.StartRun(new RowTrack(new SeededRandom(5), runner.Config));
        yield return new WaitForEndOfFrame();
        var known = new System.Collections.Generic.Dictionary<Renderer, float>();
        int appeared = 0;
        for (int i = 0; i < 200; i++)
        {
            foreach (Renderer one in track.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.name != "Finish"))
            {
                float at = one.transform.position.z;
                if (i > 0 && (!known.TryGetValue(one, out float before) || at > before + 1f)) // a copy is used again further on
                {
                    appeared++;
                    Assert.That(at - cam.transform.position.z, Is.GreaterThan(RenderSettings.fogEndDistance), one.name);
                }
                known[one] = at;
            }
            yield return new WaitForEndOfFrame();
        }
        Assert.That(appeared, Is.GreaterThan(20));
        Assert.That(cam.farClipPlane, Is.GreaterThan(RenderSettings.fogEndDistance), "and the camera draws that far");
        var quality = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        Assert.That(Mathf.Min(quality.shadowDistance, cam.farClipPlane) * (1f - quality.cascadeBorder), Is.GreaterThan(RenderSettings.fogEndDistance - 1f), "shadows are full until there");
    }

    [UnityTest]
    public IEnumerator The_forest_stands_on_the_hills()
    {
        yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        Transform stretch = GameObject.Find("Beside").transform.GetChild(0);
        foreach (MeshFilter field in stretch.GetComponentsInChildren<MeshFilter>().Where(m => m.name == "Field")) field.gameObject.AddComponent<MeshCollider>();
        Physics.SyncTransforms();
        Transform[] trees = stretch.Find("Forest/forest").Cast<Transform>().ToArray();
        Assert.That(trees.Length, Is.GreaterThan(200));
        foreach (Transform tree in trees)
        {
            Vector3 p = tree.position;
            Assert.That(Physics.Raycast(new Vector3(p.x, 50f, p.z), Vector3.down, out RaycastHit snow, 100f), $"snow under {tree.name} at {p}");
            Assert.That(p.y, Is.EqualTo(snow.point.y).Within(0.1f), $"{tree.name} at {p}. If the hills were changed: menu Quick Trick, Put the Forest on the Snow");
            if (tree.name.StartsWith("snow_heap")) Assert.That(Vector3.Angle(tree.up, snow.normal), Is.LessThan(1f), $"{tree.name} at {p} lies on the slope");
        }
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
