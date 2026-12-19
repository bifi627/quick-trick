using Game.Core;
using UnityEngine;

// Proof that Unity compiles and can call Game.Core. Logs once when Play starts.
// Delete when the first real presentation code reads rules state.
public static class CoreProbe
{
    [RuntimeInitializeOnLoadMethod]
    private static void Log()
    {
        Debug.Log($"Game.Core loaded: fixed step {Simulation.FixedStepSeconds:F6} s");
    }
}
