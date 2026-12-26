using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One time of day: the sky, the colour of the fog and of the light from all sides. The sun is a light on the same object.
/// Takes effect when the object is switched on, in the editor too.
/// </summary>
[ExecuteAlways]
public sealed class Mood : MonoBehaviour
{
    [SerializeField] private Material sky;
    [SerializeField] private Color fog = Color.white;
    [Tooltip("Takes the light from all sides from the sky, as the game does today. Otherwise it is the three colours below.")]
    [SerializeField] private bool lightFromSky;
    [SerializeField] private Color above = Color.grey, beside = Color.grey, below = Color.grey;

    private void OnEnable()
    {
        RenderSettings.skybox = sky;
        RenderSettings.fogColor = fog;
        RenderSettings.sun = GetComponent<Light>();
        RenderSettings.ambientMode = lightFromSky ? AmbientMode.Skybox : AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = above;
        RenderSettings.ambientEquatorColor = beside;
        RenderSettings.ambientGroundColor = below;
        if (lightFromSky) DynamicGI.UpdateEnvironment();
    }
}
