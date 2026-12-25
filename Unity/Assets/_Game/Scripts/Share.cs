using UnityEngine;

/// <summary>Hands a text to the system: Android's share sheet on the phone, the clipboard in the editor.</summary>
public static class Share
{
    public static void Text(string text)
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
#else
        GUIUtility.systemCopyBuffer = text;
#endif
    }
}
