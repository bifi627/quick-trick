#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// The skins in art/skins.json, the one list that the art test, its pictures (SkinShots) and the preview in Blender share. Only in the editor.
/// Each has a body (Models/Riders/body_...), its pieces, and the board that belongs to it; without one the rider keeps the game's.
/// </summary>
public static class Skins
{
    [Serializable]
    public sealed class Skin
    {
        public string name, body, pieces, board;
        public string[] Pieces => pieces.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    [Serializable]
    public sealed class List
    {
        public Skin[] artTest, onlyPictures;
    }

    private const string Scene = "Assets/_Game/Playground/Playground.unity", Models = "Assets/_Game/Models/";
    private const float Size = 0.55f; // of the riders in the game

    public static List Read() => JsonUtility.FromJson<List>(File.ReadAllText(Path.Combine(Application.dataPath, "../../art/skins.json")));

    /// <summary>A figure that wears the skin, hidden. Its outfit is put on when it is first shown.</summary>
    public static GameObject Figure(Skin skin, Transform parent)
    {
        var figure = new GameObject(skin.name);
        figure.SetActive(false);
        figure.transform.SetParent(parent, false);
        figure.transform.localScale = Vector3.one * Size;
        PrefabUtility.InstantiatePrefab(Model("Riders/body_" + skin.body), figure.transform);
        var outfit = new SerializedObject(figure.AddComponent<Outfit>());
        SerializedProperty pieces = outfit.FindProperty("pieces");
        pieces.arraySize = skin.Pieces.Length;
        for (int i = 0; i < pieces.arraySize; i++) pieces.GetArrayElementAtIndex(i).objectReferenceValue = Model("Riders/" + skin.Pieces[i]);
        outfit.FindProperty("board").objectReferenceValue = string.IsNullOrEmpty(skin.board) ? null : Model(skin.board);
        outfit.ApplyModifiedPropertiesWithoutUndo();
        figure.AddComponent<SkeletonRider>();
        return figure;
    }

    /// <summary>Makes the riders of the art test those of the list. A figure that is right already is left alone, so the scene file changes only where the list did.</summary>
    [MenuItem("Quick Trick/Put the Skins into the Art Test")]
    public static void PutIntoArtTest()
    {
        Skin[] skins = Read().artTest;
        foreach (string name in skins.SelectMany(skin => skin.Pieces.Prepend("body_" + skin.body))) Model("Riders/" + name); // complains about a missing one before anything is changed
        foreach (Skin skin in skins.Where(skin => !string.IsNullOrEmpty(skin.board))) Model(skin.board);
        Scene scene = SceneManager.GetSceneByPath(Scene);
        bool open = scene.isLoaded;
        if (open && scene.isDirty) throw new InvalidOperationException("Playground.unity has changes that are not saved. Save or drop them first: this saves the scene.");
        if (!open) scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Additive);
        try
        {
            Transform looks = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Variants>(true)).Single(v => v.name == "Rider look").transform;
            foreach (Transform old in looks.Cast<Transform>().Where(old => !skins.Any(skin => Wears(old, skin))).ToArray()) Object.DestroyImmediate(old.gameObject);
            for (int i = 0; i < skins.Length; i++)
            {
                Transform figure = looks.Find(skins[i].name);
                if (!figure) figure = Figure(skins[i], looks).transform;
                figure.SetSiblingIndex(i);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!open) EditorSceneManager.CloseScene(scene, true);
        }
    }

    /// <summary>Whether the figure is this skin, as the list has it now.</summary>
    public static bool Wears(Transform figure, Skin skin)
    {
        var outfit = new SerializedObject(figure.GetComponent<Outfit>());
        SerializedProperty pieces = outfit.FindProperty("pieces");
        Object board = outfit.FindProperty("board").objectReferenceValue;
        return figure.name == skin.name && figure.Cast<Transform>().Any(child => child.name.StartsWith("body_" + skin.body))
            && Enumerable.Range(0, pieces.arraySize).Select(i => pieces.GetArrayElementAtIndex(i).objectReferenceValue).Where(piece => piece).Select(piece => piece.name).SequenceEqual(skin.Pieces)
            && (board ? board.name : "") == (skin.board ?? "");
    }

    private static GameObject Model(string name)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
        return model ? model : throw new FileNotFoundException($"No model {name} in {Models}. Run art/build.sh riders first, or correct art/skins.json.");
    }
}
#endif
