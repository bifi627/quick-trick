using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Dresses a figure: every piece of clothing is a model of its own with the same skeleton (art/outfits.py), and here it is hung on the bones of this one.
/// A piece's name starts with its slot, "jacket_shell" for example. The parts of the body with the slot's name are under it and not drawn, so nothing can poke through.
/// A second word can say more: "jacket_short_..." and "trousers_short_..." leave the arms and the legs bare, and "hat_hood_..." is a raised hood, which has the hair inside.
/// Sits on a parent of the body's model.
/// </summary>
[DefaultExecutionOrder(10)] // after RiderView has found the board
public sealed class Outfit : MonoBehaviour
{
    [Tooltip("At most one model per slot, from Models/Riders. A slot without one shows the body.")]
    [SerializeField] private GameObject[] pieces = { };
    [Tooltip("The board that belongs to the outfit, from Models. Empty: the rider keeps the one of the prefab.")]
    [SerializeField] private GameObject board;

    private Renderer shownBoard;
    private Mesh otherMesh; // of the board that is not shown: the outfit's own, or the prefab's while the outfit is on
    private Material otherLook;

    private void Awake()
    {
        Dictionary<string, Transform> own = GetComponentsInChildren<Transform>().ToDictionary(one => one.name);
        // A hat keeps its small box where the head was when the model was made. With the box of the whole body, no piece vanishes at the edge of the picture.
        SkinnedMeshRenderer[] body = GetComponentsInChildren<SkinnedMeshRenderer>();
        Bounds whole = body[0].localBounds;
        foreach (SkinnedMeshRenderer part in body) whole.Encapsulate(part.localBounds);
        foreach (SkinnedMeshRenderer part in body) part.localBounds = whole;
        GameObject[] chosen = pieces.Where(piece => piece).ToArray(); // an empty line in the list is an empty slot
        bool hood = chosen.Any(piece => piece.name.StartsWith("hat_hood_"));
        foreach (GameObject piece in chosen)
        {
            string slot = piece.name.Split('_')[0];
            if (hood && slot == "hair") continue;
            SkinnedMeshRenderer worn = Instantiate(piece.GetComponentInChildren<SkinnedMeshRenderer>(), transform);
            worn.name = piece.name;
            worn.bones = worn.bones.Select(bone => own[bone.name]).ToArray();
            worn.rootBone = own[worn.rootBone.name];
            worn.localBounds = whole;
            bool isShort = piece.name.StartsWith(slot + "_short_");
            foreach (SkinnedMeshRenderer part in body) // "jacket", and "jacket_arms" for what a short one leaves bare
                if (part.name == slot || (part.name.StartsWith(slot + "_") && !isShort)) part.gameObject.SetActive(false);
        }
        if (!board) return;
        otherMesh = board.GetComponentInChildren<MeshFilter>().sharedMesh;
        otherLook = board.GetComponentInChildren<Renderer>().sharedMaterial;
    }

    private void OnEnable() => SwapBoard();

    private void OnDisable()
    {
        if (shownBoard) SwapBoard(); // gone when the whole scene goes
    }

    private void SwapBoard()
    {
        if (!board) return;
        if (!shownBoard) shownBoard = GetComponentInParent<RiderView>().Board.GetComponentInChildren<Renderer>();
        MeshFilter filter = shownBoard.GetComponent<MeshFilter>();
        (filter.sharedMesh, otherMesh) = (otherMesh, filter.sharedMesh);
        Material[] looks = shownBoard.sharedMaterials; // a trick may have put its light over the first one
        (looks[0], otherLook) = (otherLook, looks[0]);
        shownBoard.sharedMaterials = looks;
    }
}
