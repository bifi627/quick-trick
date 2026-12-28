using UnityEngine;

/// <summary>Hands a text to the system: the share sheet on Android and in browsers that have one, otherwise the clipboard.</summary>
public static class Share
{
    /// <summary>False if the text went to the clipboard, which nobody sees.</summary>
    public static bool Text(string text)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.SEND");
        intent.Call<AndroidJavaObject>("setType", "text/plain").Dispose();
        intent.Call<AndroidJavaObject>("putExtra", "android.intent.extra.TEXT", text).Dispose();
        using var intents = new AndroidJavaClass("android.content.Intent");
        using var chooser = intents.CallStatic<AndroidJavaObject>("createChooser", intent, Texts.Get("share-title"));
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        activity.Call("startActivity", chooser);
        return true;
#elif UNITY_WEBGL && !UNITY_EDITOR
        return ShareText(text) != 0;
#else
        GUIUtility.systemCopyBuffer = text;
        return false;
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern int ShareText(string text); // Assets/Plugins/WebGL/Share.jslib
#endif
}
