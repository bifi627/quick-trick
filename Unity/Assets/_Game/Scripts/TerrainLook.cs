using UnityEngine;

/// <summary>
/// What the rider leaves on one kind of ground. Another terrain is another file of this type (Project window: Create, Quick Trick,
/// Terrain Look) given to <see cref="GroundView"/>, and another material on the ground and on the marks. Looks only: the rules never read it.
/// </summary>
[CreateAssetMenu(menuName = "Quick Trick/Terrain Look")]
public sealed class TerrainLook : ScriptableObject
{
    [Header("Track and marks")]
    [Tooltip("Width of the track in metres: riding straight, in the hardest turn, and sliding after a fall.")]
    public float trackWidth = 0.5f, turnWidth = 0.9f, fallWidth = 1.1f;
    [Tooltip("Width and length in metres of the mark after one second of air. A longer jump leaves a bigger one.")]
    public Vector2 landingMark = new Vector2(1f, 2f);
    public Vector2 fallMark = new Vector2(1.8f, 2.8f);

    [Header("Particles")]
    public Color spray = new Color(0.55f, 0.72f, 0.86f);
}
