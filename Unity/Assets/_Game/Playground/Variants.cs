using System.Linq;
using UnityEngine;

/// <summary>
/// The children are versions of the same thing and at most one is shown. The test scene makes a button for each object that has this, so another
/// version is another child: no code. The first child is our pick; one called "Today" is what the game has now.
/// </summary>
public sealed class Variants : MonoBehaviour
{
    public const string TodayName = "Today";

    /// <summary>What the button can show. The last one hides everything.</summary>
    public string[] Names => transform.Cast<Transform>().Select(version => version.name).Append("off").ToArray();

    public int Today
    {
        get
        {
            Transform today = transform.Find(TodayName);
            return today ? today.GetSiblingIndex() : transform.childCount;
        }
    }

    public void Show(int index)
    {
        // The old one goes first: each mood sets the scene's light when it comes on.
        for (int i = 0; i < transform.childCount; i++)
            if (i != index) transform.GetChild(i).gameObject.SetActive(false);
        if (index < transform.childCount) transform.GetChild(index).gameObject.SetActive(true);
    }
}
