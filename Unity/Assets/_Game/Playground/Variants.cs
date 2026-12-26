using System.Linq;
using UnityEngine;

/// <summary>
/// Other versions of a part of the game, to compare in the art test. The part is the object in the game with the same name as this one, or all of
/// them; its only child is what the game has. The children here, hidden, are the versions, so another one is another child: no code.
/// Without children the part can still be switched off.
/// </summary>
public sealed class Variants : MonoBehaviour
{
    private Transform[] parts;

    /// <summary>What the button can show: the game's own first, and at the end nothing at all.</summary>
    public string[] Names => parts[0].Cast<Transform>().Select(version => version.name).Append("off").ToArray();

    /// <summary>Puts the versions into the game, beside its own.</summary>
    public void Join()
    {
        parts = FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(one => one.name == name && one.gameObject.scene != gameObject.scene).ToArray();
        foreach (Transform part in parts)
            foreach (Transform version in transform) Instantiate(version, part, false).name = version.name;
    }

    public void Show(int index)
    {
        // The old one goes first: each mood sets the scene's light when it comes on.
        foreach (Transform part in parts)
            for (int i = 0; i < part.childCount; i++)
                if (i != index) part.GetChild(i).gameObject.SetActive(false);
        foreach (Transform part in parts)
            if (index < part.childCount) part.GetChild(index).gameObject.SetActive(true);
    }
}
