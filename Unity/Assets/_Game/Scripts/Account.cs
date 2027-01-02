using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Game.Core;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Who this install is: a Firebase account, anonymous until the player links a Google account or an email address to it, and the player our server keeps for it.
/// It is created with the first quest progress, so that somebody who only looks at the game leaves nothing behind.
/// Nothing here may hold up the game: every call answers null, false or a message without a connection and is simply tried again by the next
/// one. Call it from the main thread.
/// </summary>
public sealed class Account
{
    // Not a secret: it only names the Firebase project, and it is restricted to the two sign-in services below.
    private const string ApiKey = "AIzaSyAbOzw74l2Or2QbwgufBV7f2mu7o3aZnWU";
    private const string Firebase = "https://identitytoolkit.googleapis.com/v1/accounts:";
    private const string SignUpUrl = Firebase + "signUp?key=" + ApiKey, PasswordUrl = Firebase + "signInWithPassword?key=" + ApiKey;
    private const string GoogleUrl = Firebase + "signInWithIdp?key=" + ApiKey;
    private const string MailUrl = Firebase + "sendOobCode?key=" + ApiKey, DeleteUrl = Firebase + "delete?key=" + ApiKey;
    private const string RefreshUrl = "https://securetoken.googleapis.com/v1/token?key=" + ApiKey;
    private const string ServerUrl = "https://api.quicktrick.bifigames.dev";

    private const string Json = "application/json";
    private const int TimeoutSeconds = 10;
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5); // a token about to expire is not worth sending
    private static readonly TimeSpan AwakeFor = TimeSpan.FromMinutes(3); // the server falls asleep 5 to 10 minutes after a request

    /// <summary>Sends one request. Status 0 means that no answer came.</summary>
    /// <param name="replaced">The token of the player who gives way to the one of <paramref name="token"/>, for the one request that needs it.</param>
    public delegate Task<(long Status, string Body)> Http(string method, string url, string contentType, string body, string token, string replaced);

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
    private Stored stored;
    private string idToken;
    private DateTime idTokenEnd;
    private DateTime lastAnswer; // when our server last answered a request of this session
    private Task warming;
    private Task<string> signingIn;
    private int session;           // counts up when another player takes the place of this one: what the old one asked for must not reach the new one
    private bool refused;          // Firebase does not accept the stored sign-in any more, such as after a new password on another device
    private SignInAnswer waiting;  // an existing save, signed in to but not taken yet
    private string waitingEmail;
    private int balances;          // how often the server has told us the balance: an answer that was asked for before the latest one came is out of date

    /// <summary>The player as the server last described them in this session, null before that.</summary>
    public Player Player { get; private set; }

    /// <summary>The player's coins as the server last told them, also without a connection. Null while it has not.</summary>
    public int? Balance => stored.balance < 0 ? null : stored.balance;

    /// <summary>Firebase's id of the account, null before the first sign-in.</summary>
    public string Uid => stored.uid.Length > 0 ? stored.uid : null;

    /// <summary>The last login was new to the game and belongs to this player now. To an email address, a mail to confirm it is on its way.</summary>
    public bool Linked { get; private set; }

    /// <summary>The linked address, the Google account's too, or empty.</summary>
    public string Email => stored.email;

    /// <summary>There is no login, or it has to be entered again.</summary>
    public bool NeedsLogin => stored.email.Length == 0 || refused;

    /// <summary>The login found another save. <see cref="TakeSave"/> changes to it.</summary>
    public bool SaveWaiting => waiting != null;

    /// <summary>True once the player was offered to choose a name and link a login, whatever they answered.</summary>
    public bool Offered => stored.offered;

    public Account(string file, Http http, Func<DateTime> now = null)
    {
        this.file = file;
        this.http = http;
        this.now = now ?? (() => DateTime.UtcNow); // not Unity's clock: that one can stand still while the phone sleeps
        stored = Load(file);
    }

    /// <summary>Signs in and fetches the player from the server, which creates them the first time. False without a connection, or if there is no account yet.</summary>
    public async Task<bool> Connect() => TakePlayer(balances, await Send("PUT", "/v1/player"));

    /// <summary>
    /// Call it when a run may start soon: after some minutes without a request it sends one, which wakes the server, and it renews a token about to expire. Otherwise
    /// the start of a ranked run would wait for both. Not for the start of the app, which asks for the player anyway.
    /// </summary>
    public void WarmUp()
    {
        if (lastAnswer == default || warming is { IsCompleted: false }) return;
        if (TokenIsFresh && (now() - lastAnswer).Duration() < AwakeFor) return;
        warming = Send("PUT", "/v1/player"); // the answer is not read: a new name may be on its way at the same time
    }

    /// <summary>Gives the player a name. Returns what to tell the player if that failed, or null if it was accepted.</summary>
    public async Task<Message> Rename(string name)
    {
        int asked = balances;
        var answer = await Send("PUT", "/v1/player/name", JsonUtility.ToJson(new NameRequest { name = name }));
        if (TakePlayer(asked, answer)) return null;
        if (answer.Status != 400) return new Message("no-connection");
        // The server answers with a code and its numbers. A code can be newer than this app.
        Problem problem = Parse<Problem>(answer.Body);
        string key = "problem-" + problem?.code;
        return Texts.Has(key) ? new Message(key, problem.numbers) : new Message("problem-other");
    }

    /// <summary>Do not offer it again.</summary>
    public void SetOffered()
    {
        stored.offered = true;
        Save();
    }

    /// <summary>
    /// Links the address to this player, or signs in if it already has an account. Null if the player is connected now, else what to tell them.
    /// "login-has-save" means that the address belongs to another player: nothing has changed yet, see <see cref="TakeSave"/>.
    /// </summary>
    public async Task<Message> LogIn(string email, string password)
    {
        email = email.Trim();
        if (email.Length == 0 || password.Length == 0) return new Message("login-incomplete");
        string request = JsonUtility.ToJson(new PasswordRequest { email = email, password = password });
        return await LogIn(
            token => http("POST", SignUpUrl, Json, token == null ? request : JsonUtility.ToJson(new LinkRequest { idToken = token, email = email, password = password }), null, null),
            () => http("POST", PasswordUrl, Json, request, null, null), email);
    }

    /// <summary>The same with a Google account, which <paramref name="google"/> proves: the ID token from <see cref="GoogleLogin"/>.</summary>
    public Task<Message> LogInWithGoogle(string google) => LogIn(token => AskGoogle(google, token), () => AskGoogle(google, null), null);

    private Task<(long Status, string Body)> AskGoogle(string google, string token)
    {
        string proof = "id_token=" + google + "&providerId=google.com";
        // Firebase refuses an empty idToken, so signing in needs a request without the field.
        return http("POST", GoogleUrl, Json,
            token == null ? JsonUtility.ToJson(new GoogleRequest { postBody = proof }) : JsonUtility.ToJson(new GoogleLinkRequest { postBody = proof, idToken = token }), null, null);
    }

    /// <param name="link">Adds the login to the player whose token it gets. With null it creates an account; Google's also signs in to an existing one.</param>
    /// <param name="email">Null for Google, which names the address in its answer and has confirmed it.</param>
    private async Task<Message> LogIn(Func<string, Task<(long Status, string Body)>> link, Func<Task<(long Status, string Body)>> signIn, string email)
    {
        DropSave();
        Linked = false;
        if (signingIn != null) await signingIn; // it may be creating an account right now
        if (stored.refreshToken.Length == 0)
        {
            Task<Message> login = FirstLogIn(link, signIn, email);
            signingIn = TokenAfter(login); // for whoever needs a token meanwhile, or a second account would be created
            Message answer = await login;
            await signingIn;
            if (answer == null) await Arrive();
            return answer;
        }

        string token = await IdToken();
        if (token == null && !refused) return new Message("no-connection");
        if (token != null)
        {
            // Linking keeps the uid, so our server sees the same player. It ends the old refresh token, which Take replaces at once.
            var linked = await link(token);
            if (linked.Status == 200)
            {
                var account = Parse<SignInAnswer>(linked.Body);
                if (Take(account?.idToken, account?.refreshToken, account?.expiresIn, account?.localId, email ?? account?.email) == null) return new Message("login-other");
                Joined(email);
                return null;
            }
            if (!Taken(linked)) return Explain(linked);
        }

        var known = await signIn();
        if (known.Status != 200) return Explain(known);
        var save = Parse<SignInAnswer>(known.Body);
        if (string.IsNullOrEmpty(save?.localId)) return new Message("login-other");
        if (save.isNewUser) // Google creates an account where there is none. It has no save, so it must not replace this one.
        {
            _ = DeleteAccount(save.idToken);
            return new Message("login-google-new");
        }
        if (save.localId == Uid) // this player: the password was changed, or the answer to an earlier linking got lost
        {
            if (Take(save.idToken, save.refreshToken, save.expiresIn, save.localId, email ?? save.email) == null) return new Message("login-other");
            await Arrive();
            return null;
        }
        waiting = save;
        waitingEmail = email ?? save.email;
        return new Message("login-has-save");
    }

    /// <summary>A login before there is a player on this device: nothing to link and nothing to give up. Its quests, if any, are added to the save.</summary>
    private async Task<Message> FirstLogIn(Func<string, Task<(long Status, string Body)>> link, Func<Task<(long Status, string Body)>> signIn, string email)
    {
        var answer = await link(null);
        bool known = Taken(answer);
        if (known) answer = await signIn();
        if (answer.Status != 200) return Explain(answer);
        var account = Parse<SignInAnswer>(answer.Body);
        if (Take(account?.idToken, account?.refreshToken, account?.expiresIn, account?.localId, email ?? account?.email) == null) return new Message("login-other");
        if (email == null ? account.isNewUser : !known) Joined(email);
        return null;
    }

    private async Task<string> TokenAfter(Task<Message> login)
    {
        await login;
        return idToken;
    }

    /// <summary>The login belongs to this player from now on.</summary>
    private void Joined(string email)
    {
        Linked = true;
        if (email != null) _ = http("POST", MailUrl, Json, JsonUtility.ToJson(new ConfirmMail { idToken = idToken }), null, null);
    }

    /// <summary>After a login: fetches the name, the board, the daily challenge and the quests.</summary>
    private Task Arrive()
    {
        _ = Leaderboard.Current.Sync(); // not awaited: it may have runs to upload
        return Task.WhenAll(Player == null ? Connect() : Task.CompletedTask, QuestSave.Sync());
    }

    /// <summary>Forgets a save that <see cref="LogIn"/> has found.</summary>
    public void DropSave() => waiting = null;

    /// <summary>
    /// Changes to the save that <see cref="LogIn"/> has found. This device's name, runs and quests are given up: its player stays on the
    /// server, but nobody can sign in as them again. Null if it worked, else what to tell the player.
    /// </summary>
    public async Task<Message> TakeSave()
    {
        await Leaderboard.Current.Sync(); // the last runs, as long as we are still the one who rode them
        idToken = null; // the server needs to see from the token that this player has no login, and an old one could be out of date
        string old = await IdToken();
        if (waiting == null || (old == null && !refused)) return new Message("no-connection");
        SignInAnswer save = waiting;
        (long Status, string Body) answer = default;
        if (old != null)
        {
            answer = await http("PUT", ServerUrl + "/v1/player/replaced", Json, null, save.idToken, old);
            // 400: this player has a login after all, and can be signed in to with that.
            if (answer.Status is not (200 or 400))
            {
                if (answer.Status == 401) DropSave(); // it has waited for too long
                return new Message("no-connection");
            }
        }
        StartOver(new Stored { offered = true });
        if (Take(save.idToken, save.refreshToken, save.expiresIn, save.localId, waitingEmail) == null) return new Message("login-other");
        if (answer.Status == 200) _ = DeleteAccount(old); // of no use to anybody now
        TakePlayer(balances, answer);
        await Arrive();
        return null;
    }

    /// <summary>Leaves the save on the server. The device is as after the installation, without a player. Null if it worked, else what to tell the player.</summary>
    public async Task<Message> SignOut()
    {
        if (!await Connect() && !refused) return new Message("no-connection");
        await Task.WhenAll(Leaderboard.Current.Sync(), QuestSave.Sync());
        await QuestSave.Sync(); // the first call may have joined one that was on its way with older progress
        // What the server does not have yet would be lost. If the sign-in has ended, there is no way to send it.
        if (!refused && (Leaderboard.Current.Unsent || QuestSave.Unsent)) return new Message("no-connection");
        LeaveNothing();
        return null;
    }

    /// <summary>
    /// Deletes the player with everything the server has of them, the Firebase account, and what this device has saved. Only for a player without a
    /// login; the others have to log in again. Null if it worked, else what to tell the player, who can simply try again.
    /// </summary>
    public async Task<Message> Delete()
    {
        var answer = await Send("DELETE", "/v1/player");
        return await FinishDeletion(answer.Status, idToken);
    }

    /// <summary>The same with a login. Firebase deletes such an account only right after it signed in (tried on 29 December 2026: refused after six minutes).</summary>
    public Task<Message> Delete(string email, string password)
    {
        email = email.Trim();
        if (email.Length == 0 || password.Length == 0) return Task.FromResult(new Message("login-incomplete"));
        return Delete(http("POST", PasswordUrl, Json, JsonUtility.ToJson(new PasswordRequest { email = email, password = password }), null, null));
    }

    public Task<Message> DeleteWithGoogle(string google) => Delete(AskGoogle(google, null));

    private async Task<Message> Delete(Task<(long Status, string Body)> signIn)
    {
        var answer = await signIn;
        if (answer.Status != 200) return Explain(answer);
        var login = Parse<SignInAnswer>(answer.Body);
        if (login == null || login.localId != Uid)
        {
            if (login is { isNewUser: true }) _ = DeleteAccount(login.idToken);
            return new Message("login-delete-other");
        }
        // Not through Send: that would use this device's own, older sign-in.
        return await FinishDeletion((await http("DELETE", ServerUrl + "/v1/player", Json, null, login.idToken, null)).Status, login.idToken);
    }

    /// <summary>The Firebase account goes last: without it nobody could ask our server again.</summary>
    private async Task<Message> FinishDeletion(long ours, string token)
    {
        if (ours != 204 || (await DeleteAccount(token)).Status != 200) return new Message("no-connection");
        LeaveNothing();
        return null;
    }

    /// <summary>The device is as after the installation.</summary>
    private void LeaveNothing()
    {
        StartOver(new Stored());
        RunLog.Clear(); // the next player may be somebody else
        GoogleLogin.Forget();
    }

    /// <summary>Has Firebase send a mail with a link to choose a new password. Returns what to tell the player.</summary>
    public async Task<Message> ResetPassword(string email)
    {
        email = email.Trim();
        if (email.Length == 0) return new Message("login-no-address");
        var answer = await http("POST", MailUrl, Json, JsonUtility.ToJson(new ResetMail { email = email }), null, null);
        // Firebase does not say whether the address has an account, so neither do we.
        return answer.Status == 200 || ErrorCode(answer) == "EMAIL_NOT_FOUND" ? new Message("login-reset-sent") : Explain(answer);
    }

    private void StartOver(Stored next)
    {
        session++;
        stored = next;
        idToken = null;
        signingIn = null;
        waiting = null;
        refused = false;
        Player = null;
        Save();
        QuestSave.Forget();
        Leaderboard.Current.Forget();
    }

    private Task<(long Status, string Body)> DeleteAccount(string token) => http("POST", DeleteUrl, Json, JsonUtility.ToJson(new TokenRequest { idToken = token }), null, null);

    /// <summary>The login has an account already. Google's has the second code if somebody linked its address with a password.</summary>
    private static bool Taken((long Status, string Body) answer) => ErrorCode(answer) is "FEDERATED_USER_ID_ALREADY_LINKED" or "EMAIL_EXISTS";

    /// <summary>What went wrong at Firebase, for the player.</summary>
    private static Message Explain((long Status, string Body) answer) => answer.Status == 0 ? new Message("no-connection") : ErrorCode(answer) switch
    {
        "INVALID_EMAIL" => new Message("login-bad-address"),
        "WEAK_PASSWORD" => new Message("login-weak", 6),
        "INVALID_LOGIN_CREDENTIALS" => new Message("login-wrong"), // only asked for an address that has an account
        "TOO_MANY_ATTEMPTS_TRY_LATER" => new Message("login-too-often"),
        _ => new Message("login-other"),
    };

    /// <summary>Firebase's code of an error, without the sentence that can follow it. Null if there is none.</summary>
    private static string ErrorCode((long Status, string Body) answer) =>
        answer.Status == 400 ? Parse<ErrorAnswer>(answer.Body)?.error?.message?.Split(' ')[0] : null;

    /// <summary>A request to our server in the player's name. Status 0 if the player could not be signed in or no answer came.</summary>
    public async Task<(long Status, string Body)> Send(string method, string path, string json = null)
    {
        string token = await IdToken();
        if (token == null) return (0, null);
        int asked = session;
        var answer = await http(method, ServerUrl + path, Json, json, token, null);
        if (asked != session) return (0, null);
        if (answer.Status != 0) lastAnswer = now();
        if (answer.Status != 401) return answer;

        // The phone's clock may be wrong, so that the token looked fresh here. Once more with a new one.
        if (idToken == token) idToken = null;
        token = await IdToken();
        if (token == null || asked != session) return (0, null);
        answer = await http(method, ServerUrl + path, Json, json, token, null);
        return asked == session ? answer : (0, null);
    }

    /// <summary>Firebase's proof of who we are, good for an hour. Callers at the same time share one sign-in, or a first start would make two players.</summary>
    private Task<string> IdToken()
    {
        if (signingIn is { IsCompleted: false }) return signingIn;
        return TokenIsFresh ? Task.FromResult(idToken) : signingIn = SignIn();
    }

    private bool TokenIsFresh => idToken != null && now() < idTokenEnd - Margin;

    private async Task<string> SignIn()
    {
        int asked = session;
        string old = stored.refreshToken;
        if (old.Length > 0)
        {
            var answer = await http("POST", RefreshUrl, "application/x-www-form-urlencoded",
                "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(old), null, null);
            if (asked != session) return null;
            if (stored.refreshToken != old) return idToken; // linked meanwhile: this answer belongs to a sign-in that has ended
            if (answer.Status == 200)
            {
                var fresh = Parse<RefreshAnswer>(answer.Body);
                return Take(fresh?.id_token, fresh?.refresh_token, fresh?.expires_in, fresh?.user_id, stored.email);
            }
            refused |= answer.Status == 400; // no answer the next time does not bring the sign-in back
            // Only a deleted account starts over. After any other refusal the player may still exist and must not be lost.
            if (answer.Status != 400 || Parse<ErrorAnswer>(answer.Body)?.error?.message != "USER_NOT_FOUND")
            {
                Debug.LogWarning($"Sign-in failed: {answer.Status} {answer.Body}");
                return null;
            }
            session = ++asked; // somebody else from here on
            stored = new Stored();
            refused = false;
            Player = null;
        }

        if (!QuestSave.Any) return null; // nothing to keep yet
        var created = await http("POST", SignUpUrl, Json, "{\"returnSecureToken\":true}", null, null);
        if (asked != session) return null;
        if (created.Status != 200)
        {
            Debug.LogWarning($"Sign-up failed: {created.Status} {created.Body}");
            return null;
        }
        var account = Parse<SignInAnswer>(created.Body);
        return Take(account?.idToken, account?.refreshToken, account?.expiresIn, account?.localId, "");
    }

    private string Take(string id, string refresh, string seconds, string uid, string email)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(refresh) || !int.TryParse(seconds, out int lifetime)) return null;
        idToken = id;
        idTokenEnd = now().AddSeconds(lifetime);
        refused = false;
        uid ??= "";
        email ??= "";
        if (stored.refreshToken != refresh || stored.uid != uid || stored.email != email)
        {
            stored.refreshToken = refresh;
            stored.uid = uid;
            stored.email = email;
            Save();
        }
        return id;
    }

    /// <param name="asked">What <see cref="balances"/> was when this was asked for.</param>
    private bool TakePlayer(int asked, (long Status, string Body) answer)
    {
        if (answer.Status != 200 || Parse<Player>(answer.Body) is not { tag: > 0 } player) return false;
        Player = player;
        if (asked == balances) TakeBalance(answer.Body);
        return true;
    }

    /// <summary>Keeps the balance in an answer of our server: one about the player, or one to an uploaded run.</summary>
    public void TakeBalance(string answer)
    {
        if (Parse<BalanceAnswer>(answer) is not { balance: >= 0 } told) return;
        balances++;
        if (stored.balance == told.balance) return;
        stored.balance = told.balance;
        Save();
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

    private static async Task<(long, string)> SendWebRequest(string method, string url, string contentType, string body, string token, string replaced)
    {
        using var request = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = TimeoutSeconds };
        if (body != null) request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = contentType };
        if (token != null) request.SetRequestHeader("Authorization", "Bearer " + token);
        if (replaced != null) request.SetRequestHeader("Replaced-Player", replaced);
        if (url.StartsWith(Firebase)) request.SetRequestHeader("X-Firebase-Locale", Texts.Language); // of the mails
        await request.SendWebRequest();
        return (request.responseCode, request.downloadHandler.text);
    }

    // The field names are those of the JSON: JsonUtility cannot map them.
    [Serializable] private sealed class Stored { public string refreshToken = "", uid = "", email = ""; public bool offered; public int balance = -1; }
    [Serializable] private sealed class BalanceAnswer { public int balance = -1; } // stays -1 if the answer has none
    [Serializable] private sealed class SignInAnswer { public string idToken, refreshToken, expiresIn, localId, email; public bool isNewUser; }
    [Serializable] private sealed class RefreshAnswer { public string id_token, refresh_token, expires_in, user_id; }
    [Serializable] private sealed class LinkRequest { public string idToken, email, password; public bool returnSecureToken = true; }
    [Serializable] private sealed class PasswordRequest { public string email, password; public bool returnSecureToken = true; }
    [Serializable] private class GoogleRequest { public string postBody, requestUri = "http://localhost"; public bool returnSecureToken = true; } // the address is demanded, but not used
    [Serializable] private sealed class GoogleLinkRequest : GoogleRequest { public string idToken; }
    [Serializable] private sealed class ConfirmMail { public string requestType = "VERIFY_EMAIL", idToken; }
    [Serializable] private sealed class ResetMail { public string requestType = "PASSWORD_RESET", email; }
    [Serializable] private sealed class TokenRequest { public string idToken; }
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
