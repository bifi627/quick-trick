using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Dresses a figure: every piece of clothing is a model of its own with the same skeleton (art/outfits.py), and here it is hung on the bones of this one.
/// A piece's name starts with its slot, "jacket_shell" for example. The part of the body with the slot's name is under it and not drawn, so nothing can poke through.
/// Sits on a parent of the body's model.
/// </summary>
[DefaultExecutionOrder(-10)] // before Replaces looks for what is drawn
public sealed class Outfit : MonoBehaviour
{
    [Tooltip("At most one model per slot, from Models/Riders. A slot without one shows the body.")]
    [SerializeField] private GameObject[] pieces;

    private void Awake()
    {
        Dictionary<string, Transform> own = GetComponentsInChildren<Transform>().ToDictionary(one => one.name);
        // A hat keeps its small box where the head was when the model was made. With the box of the whole body, no piece vanishes at the edge of the picture.
        SkinnedMeshRenderer[] body = GetComponentsInChildren<SkinnedMeshRenderer>();
        Bounds whole = body[0].localBounds;
        foreach (SkinnedMeshRenderer part in body) whole.Encapsulate(part.localBounds);
        foreach (SkinnedMeshRenderer part in body) part.localBounds = whole;
        foreach (GameObject piece in pieces.Where(piece => piece)) // an empty line in the list is an empty slot
        {
            SkinnedMeshRenderer worn = Instantiate(piece.GetComponentInChildren<SkinnedMeshRenderer>(), transform);
            worn.name = piece.name;
            worn.bones = worn.bones.Select(bone => own[bone.name]).ToArray();
            worn.rootBone = own[worn.rootBone.name];
            worn.localBounds = whole;
            if (own.TryGetValue(piece.name.Split('_')[0], out Transform under)) under.gameObject.SetActive(false);
        }
    }
}
