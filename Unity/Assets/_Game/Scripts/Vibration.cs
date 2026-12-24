using UnityEngine;

/// <summary>Short buzzes on Android. Unity's own Handheld.Vibrate has one fixed length, too long for a landing.</summary>
public static class Vibration
{
    /// <summary>The player's switch in the settings.</summary>
    public static bool On { get; set; } = true;

#if UNITY_ANDROID && !UNITY_EDITOR
    private static readonly AndroidJavaObject vibrator = Find();

    private static AndroidJavaObject Find()
    {
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        return activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
    }
#endif

    public static void Play(int milliseconds)
    {
        if (!On) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        // The fallback also makes Unity add the VIBRATE permission: it does so for code that uses Handheld.Vibrate.
        if (vibrator == null) { Handheld.Vibrate(); return; }
        using var effects = new AndroidJavaClass("android.os.VibrationEffect"); // Android 8 and up, our minimum
        using var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", (long)milliseconds, -1); // -1: default strength
        vibrator.Call("vibrate", effect);
#endif
    }
}
