using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Game.Core;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Who this install is: an anonymous Firebase account and the player our server keeps for it. Nothing here may hold up the game:
/// every call answers null or false without a connection and is simply tried again by the next one. Call it from the main thread.
/// </summary>
public sealed class Account
{
    // Not a secret: it only names the Firebase project, and it is restricted to the two sign-in services below.
    private const string ApiKey = "AIzaSyAbOzw74l2Or2QbwgufBV7f2mu7o3aZnWU";
    private const string SignUpUrl = "https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=" + ApiKey;
    private const string RefreshUrl = "https://securetoken.googleapis.com/v1/token?key=" + ApiKey;
    private const string ServerUrl = "https://api.quicktrick.bifigames.dev";

    private const string Json = "application/json";
    private const int TimeoutSeconds = 10;
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5); // a token about to expire is not worth sending

    /// <summary>Sends one request. Status 0 means that no answer came.</summary>
    public delegate Task<(long Status, string Body)> Http(string method, string url, string contentType, string body, string token);

    private static Account current;

    /// <summary>This install's account. Tests put in one with their own file and their own network.</summary>
    public static Account Current
    {
        get => current ??= new Account(Path.Combine(PrivateFolder(), "account.json"), SendWebRequest);
        set => current = value;
    }

    private readonly string file;
    private readonly Http http;
    private readonly Func<DateTime> now;
    private readonly Stored stored;
    private string idToken;
    private DateTime idTokenEnd;
    private Task<string> signingIn;

    /// <summary>The player as the server last described them in this session, null before that.</summary>
    public Player Player { get; private set; }

    /// <summary>True once the player has chosen a name or decided to keep the generated one.</summary>
    public bool NameAsked => stored.nameAsked;

    public Account(string file, Http http, Func<DateTime> now = null)
    {
        this.file = file;
        this.http = http;
        this.now = now ?? (() => DateTime.UtcNow); // not Unity's clock: that one can stand still while the phone sleeps
        stored = Load(file);
    }

    /// <summary>Signs in and fetches the player from the server, which creates them the first time. False without a connection.</summary>
    public async Task<bool> Connect() => TakePlayer(await Send("PUT", "/v1/player"));

    /// <summary>Gives the player a name. Returns what to tell the player if that failed, or null if it was accepted.</summary>
    public async Task<Message> Rename(string name)
    {
        var answer = await Send("PUT", "/v1/player/name", JsonUtility.ToJson(new NameRequest { name = name }));
        if (TakePlayer(answer)) return null;
        if (answer.Status != 400) return new Message("no-connection");
        // The server answers with a code and its numbers. A code can be newer than this app.
        Problem problem = Parse<Problem>(answer.Body);
        string key = "problem-" + problem?.code;
        return Texts.Has(key) ? new Message(key, problem.numbers) : new Message("problem-other");
    }

    /// <summary>Do not ask for the name again.</summary>
    public void SetNameAsked()
    {
        stored.nameAsked = true;
        Save();
    }

    /// <summary>A request to our server in the player's name. Status 0 if the player could not be signed in or no answer came.</summary>
    public async Task<(long Status, string Body)> Send(string method, string path, string json = null)
    {
        string token = await IdToken();
        if (token == null) return (0, null);
        var answer = await http(method, ServerUrl + path, Json, json, token);
        if (answer.Status != 401) return answer;

        // The phone's clock may be wrong, so that the token looked fresh here. Once more with a new one.
        if (idToken == token) idToken = null;
        token = await IdToken();
        return token == null ? (0, null) : await http(method, ServerUrl + path, Json, json, token);
    }

    /// <summary>Firebase's proof of who we are, good for an hour. Callers at the same time share one sign-in, or a first start would make two players.</summary>
    private Task<string> IdToken()
    {
        if (signingIn is { IsCompleted: false }) return signingIn;
        if (idToken != null && now() < idTokenEnd - Margin) return Task.FromResult(idToken);
        return signingIn = SignIn();
    }

    private async Task<string> SignIn()
    {
        if (stored.refreshToken.Length > 0)
        {
            var answer = await http("POST", RefreshUrl, "application/x-www-form-urlencoded",
                "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(stored.refreshToken), null);
            if (answer.Status == 200)
            {
                var fresh = Parse<RefreshAnswer>(answer.Body);
                return Take(fresh?.id_token, fresh?.refresh_token, fresh?.expires_in);
            }
            // Only a deleted account starts over. After any other refusal the player may still exist and must not be lost.
            if (answer.Status != 400 || Parse<ErrorAnswer>(answer.Body)?.error?.message != "USER_NOT_FOUND")
            {
                Debug.LogWarning($"Sign-in failed: {answer.Status} {answer.Body}");
                return null;
            }
            stored.nameAsked = false;
            Player = null;
        }

        var created = await http("POST", SignUpUrl, Json, "{\"returnSecureToken\":true}", null);
        if (created.Status != 200)
        {
            Debug.LogWarning($"Sign-up failed: {created.Status} {created.Body}");
            return null;
        }
        var account = Parse<SignUpAnswer>(created.Body);
        return Take(account?.idToken, account?.refreshToken, account?.expiresIn);
    }

    private string Take(string id, string refresh, string seconds)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(refresh) || !int.TryParse(seconds, out int lifetime)) return null;
        idToken = id;
        idTokenEnd = now().AddSeconds(lifetime);
        if (stored.refreshToken != refresh)
        {
            stored.refreshToken = refresh;
            Save();
        }
        return id;
    }

    private bool TakePlayer((long Status, string Body) answer)
    {
        if (answer.Status != 200 || Parse<Player>(answer.Body) is not { tag: > 0 } player) return false;
        Player = player;
        return true;
    }

    private static Stored Load(string file)
    {
        try { return (File.Exists(file) ? Parse<Stored>(File.ReadAllText(file)) : null) ?? new Stored(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Account not readable: " + e.Message);
            return new Stored();
        }
    }

    private void Save()
    {
        try
        {
            // Written beside it first: a file cut off halfway would lose the player for good.
            string next = file + ".new";
            File.WriteAllText(next, JsonUtility.ToJson(stored));
            if (File.Exists(file)) File.Replace(next, file, null);
            else File.Move(next, file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning("Account not saved: " + e.Message);
        }
    }

    /// <summary>Null for anything that is not JSON, such as a hotel's sign-in page.</summary>
    public static T Parse<T>(string json) where T : class
    {
        try { return JsonUtility.FromJson<T>(json); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Android copies an app's data to Google's backup and to a new phone. The refresh token must stay here, so it goes where Android does not do that.</summary>
    public static string PrivateFolder()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var folder = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
        return folder.Call<string>("getAbsolutePath");
#else
        return Application.persistentDataPath;
#endif
    }

    private static async Task<(long, string)> SendWebRequest(string method, string url, string contentType, string body, string token)
    {
        using var request = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = TimeoutSeconds };
        if (body != null) request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = contentType };
        if (token != null) request.SetRequestHeader("Authorization", "Bearer " + token);
        await request.SendWebRequest();
        return (request.responseCode, request.downloadHandler.text);
    }

    // The field names are those of the JSON: JsonUtility cannot map them.
    [Serializable] private sealed class Stored { public string refreshToken = ""; public bool nameAsked; }
    [Serializable] private sealed class SignUpAnswer { public string idToken, refreshToken, expiresIn; }
    [Serializable] private sealed class RefreshAnswer { public string id_token, refresh_token, expires_in; }
    [Serializable] private sealed class ErrorAnswer { public Error error; }
    [Serializable] private sealed class Error { public string message; }
    [Serializable] private sealed class NameRequest { public string name; }
    [Serializable] private sealed class Problem { public string code; public int[] numbers; }
}

/// <summary>A player as the server describes them. The tag tells players with the same name apart.</summary>
[Serializable]
public sealed class Player
{
    public string name;
    public int tag;

    public override string ToString() => $"{name} #{tag}";
}
