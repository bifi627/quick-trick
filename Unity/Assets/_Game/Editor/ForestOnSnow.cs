using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Puts the trees and the heaps at their feet back on the snow. Run it when art/snow.py has changed the hills.</summary>
public static class ForestOnSnow
{
    private const string Prefab = "Assets/_Game/Prefabs/Beside.prefab", Playground = "Assets/_Game/Playground/Playground.unity";

    [MenuItem("Quick Trick/Put the Forest on the Snow")]
    public static void Run()
    {
        GameObject beside = PrefabUtility.LoadPrefabContents(Prefab);
        MeshCollider[] snow = beside.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh.name == "snow_field").Select(m =>
        {
            var one = m.gameObject.AddComponent<MeshCollider>(); // only to measure
            one.sharedMesh = m.sharedMesh;
            return one;
        }).ToArray();
        Lift(beside.transform.Find("Forest/forest").Cast<Transform>(), snow);

        // The thinner forest of the art test stands on the same hills.
        var scene = EditorSceneManager.OpenScene(Playground, OpenSceneMode.Additive);
        Lift(scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).First(t => t.name == "some trees").Cast<Transform>(), snow);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorSceneManager.CloseScene(scene, true);

        foreach (MeshCollider one in snow) Object.DestroyImmediate(one);
        PrefabUtility.SaveAsPrefabAsset(beside, Prefab);
        PrefabUtility.UnloadPrefabContents(beside);
    }

    private static void Lift(IEnumerable<Transform> standing, MeshCollider[] snow)
    {
        foreach (Transform one in standing)
        {
            Vector3 p = one.position;
            var down = new Ray(new Vector3(p.x, 50f, p.z), Vector3.down);
            float ground = snow.Max(s => s.Raycast(down, out RaycastHit hit, 100f) ? hit.point.y : float.MinValue);
            if (ground == float.MinValue) Debug.LogError($"No snow under {one.name} at {p}");
            else one.position = new Vector3(p.x, one.name.StartsWith("snow_heap") ? ground : ground - 0.06f, p.z); // a trunk goes a little into it
        }
    }
}
