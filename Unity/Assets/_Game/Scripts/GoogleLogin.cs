using System;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Google's own dialog to choose an account. <see cref="Account.LogInWithGoogle"/> does the login with what comes back.</summary>
public static class GoogleLogin
{
    // Of the web client that Firebase created. Not a secret.
    private const string ClientId = "308173676053-qkmulldou2o0aarim4ggkj5lanjn0tfh.apps.googleusercontent.com";

    private static string Read(string idToken, bool closedByPlayer) => idToken != "" ? idToken : closedByPlayer ? "" : null;

#if UNITY_ANDROID && !UNITY_EDITOR
    public static Func<Task<string>> Ask { get; set; } = () =>
    {
        var answer = new Answer();
        Call("ask", ClientId, answer);
        return answer.Token;
    };

    public static void Forget() => Call("forget");

    private static void Call(string method, params object[] more)
    {
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var login = new AndroidJavaClass("dev.bifigames.quicktrick.GoogleLogin"); // Assets/Plugins/Android
        var arguments = new object[more.Length + 1];
        arguments[0] = activity;
        more.CopyTo(arguments, 1);
        login.CallStatic(method, arguments);
    }

    private sealed class Answer : AndroidJavaProxy
    {
        private readonly TaskCompletionSource<string> token = new();

        public Task<string> Token => token.Task;

        public Answer() : base("dev.bifigames.quicktrick.GoogleLogin$Answer") { }

        // Java calls this by its name, on a thread of its own. Whoever awaits the task goes on in Unity's.
        [UnityEngine.Scripting.Preserve]
        public void done(string idToken, bool closedByPlayer) => token.TrySetResult(Read(idToken, closedByPlayer));
    }
#elif UNITY_WEBGL && !UNITY_EDITOR
    private static TaskCompletionSource<string> token;

    public static Func<Task<string>> Ask { get; set; } = () =>
    {
        token = new TaskCompletionSource<string>();
        AskGoogle(ClientId, Texts.Language, Answered);
        return token.Task;
    };

    public static void Forget() { } // Google asks for the account each time

    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void AskGoogle(string clientId, string language, Action<string, int> done); // Assets/Plugins/WebGL/GoogleLogin.jslib

    [AOT.MonoPInvokeCallback(typeof(Action<string, int>))]
    private static void Answered(string idToken, int closedByPlayer) => token.TrySetResult(Read(idToken, closedByPlayer != 0));
#else
    /// <summary>
    /// Opens the dialog. The answer is Google's ID token, an empty text if the player closed the dialog, or null if it failed.
    /// Null where there is no such dialog. Tests put in their own.
    /// </summary>
    public static Func<Task<string>> Ask { get; set; }

    /// <summary>After signing out: the next login offers all accounts again.</summary>
    public static void Forget() { }
#endif
}
