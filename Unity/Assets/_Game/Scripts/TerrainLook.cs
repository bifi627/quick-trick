using UnityEngine;

/// <summary>
/// How one kind of ground looks and what the rider leaves on it. Another terrain is another file of this type
/// (Project window: Create, Quick Trick, Terrain Look) given to <see cref="GroundView"/>. Looks only: the rules never read it.
/// </summary>
[CreateAssetMenu(menuName = "Quick Trick/Terrain Look")]
public sealed class TerrainLook : ScriptableObject
{
    [Header("Ground")]
    public Color ground = new Color(0.93f, 0.95f, 0.98f);
    public Color lines = new Color(0.76f, 0.83f, 0.92f);
    [Tooltip("Metres between two lines across the slope. They show the speed. Less than twice the way of one frame (0.75 m at top speed and 60 fps) and they seem to run backwards.")]
    [Min(0.1f)] public float lineSpacing = 2f;
    [Tooltip("Strength of the fine grooves along the slope.")]
    [Range(0f, 1f)] public float grooves = 0.35f;

    [Header("Track and marks (alpha is the strength; 0 leaves nothing)")]
    public Color pressed = new Color(0.55f, 0.67f, 0.82f, 0.8f);
    public Color rim = new Color(1f, 1f, 1f, 0.8f);
    [Tooltip("Width of the track in metres: riding straight, in the hardest turn, and sliding after a fall.")]
    public float trackWidth = 0.5f, turnWidth = 0.9f, fallWidth = 1.1f;
    [Tooltip("Width and length in metres of the mark after one second of air. A longer jump leaves a bigger one.")]
    public Vector2 landingMark = new Vector2(1f, 2f);
    public Vector2 fallMark = new Vector2(1.8f, 2.8f);

    [Header("Particles")]
    public Color spray = new Color(0.55f, 0.72f, 0.86f);
}
