using UnityEngine;

/// <summary>While this is on, it is drawn instead of a part of the rider, and blinks when that part would. With <see cref="Variants"/> the test scene can switch between the two.</summary>
[DefaultExecutionOrder(10)] // after RiderView, which does the blinking
public sealed class Replaces : MonoBehaviour
{
    [SerializeField] private Transform part;

    private Renderer[] theirs, ours;

    private void Awake()
    {
        theirs = part.GetComponentsInChildren<Renderer>();
        ours = GetComponentsInChildren<Renderer>();
    }

    private void OnEnable() => Hide(true);
    private void OnDisable() => Hide(false);

    private void LateUpdate()
    {
        foreach (Renderer one in ours) one.enabled = theirs[0].enabled;
    }

    private void Hide(bool hidden)
    {
        foreach (Renderer one in theirs) one.forceRenderingOff = hidden;
    }
}
