using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Game.Core;
using UnityEngine;

/// <summary>
/// Gets tickets for ranked runs, uploads finished runs and fetches the board and the daily challenge. A run never waits for it: it takes the ticket that is
/// at hand, or none and is unranked, and finished runs wait as files until the server has them. Call it from the main thread. docs/server.md has the server's side.
/// </summary>
public sealed class Leaderboard
{
#if QT_TEST
    private const bool TestBuild = true;
#else
    private const bool TestBuild = false;
#endif
    // The server takes a ticket for 24 hours, counted until the upload. The rest is for the run and a short time without connection.
    private static readonly TimeSpan TicketLife = TimeSpan.FromHours(23);

    private static Leaderboard current;

    /// <summary>Tests put in one with their own folder.</summary>
    public static Leaderboard Current
    {
        get => current ??= new Leaderboard(Account.PrivateFolder(), BoardFor(Application.isEditor, TestBuild));
        set => current = value;
    }

    private readonly string board, ticketFile, dailyFile, uploads;
    private readonly Func<DateTime> now;
    private Ticket ticket; // for the next run, null while there is none
    private DailyWeek daily; // as last fetched, also of a day that is over
    private DateTime told; // when the server last answered with it, on this phone's clock
    private bool dailyOld = true; // the server may know more: in each session once, and after each daily run it got
    private Task fetching, uploading;
    private string lastRun;            // the id of the run that ended last in this session
    private bool lastRanked, lastPractice, added; // added: a run came in while the others were being uploaded
    private RunState lastState;
    private int boardWanted, boardHad; // counted up when the board may have changed, and which count the one we have is of

    private enum RunState { Waiting, Stored, Refused }

    /// <summary>The board as last fetched, null before that.</summary>
    public Board Board { get; private set; }

    /// <summary>The server has newer rules than this app, so its runs cannot be ranked.</summary>
    public bool Outdated { get; private set; }

    /// <param name="folder">Where the ticket and the waiting runs are kept. They belong to the account, so they lie beside it.</param>
    public Leaderboard(string folder, string board, Func<DateTime> now = null)
    {
        this.board = board;
        this.now = now ?? (() => DateTime.UtcNow);
        ticketFile = Path.Combine(folder, "ticket.json");
        dailyFile = Path.Combine(folder, "daily.json");
        uploads = Path.Combine(folder, "uploads");
        Try(() => { if (File.Exists(ticketFile)) ticket = Account.Parse<Ticket>(File.ReadAllText(ticketFile)); });
        Try(() => { if (File.Exists(dailyFile)) daily = DailyWeek.Parse(File.ReadAllText(dailyFile)); });
        if (daily?.rulesVersion < GameConfig.RulesVersion) daily = null; // loaded before the app was updated
    }

    /// <summary>
    /// Today's challenge and this week's, also without a connection once it was loaded. Null while it is not known.
    /// A phone with a wrong clock has another day than the server, whose word counts: <see cref="Sync"/> then asks each time.
    /// </summary>
    public DailyWeek Daily => daily != null && (daily.day == Today || (now() - told).Duration() < TimeSpan.FromMinutes(1)) ? daily : null;

    /// <summary>What to tell the player about the daily challenge, as the key of a text. Null if there is nothing to explain.</summary>
    public string DailyNotice =>
        Daily is not { } today ? (uploading is { IsCompleted: false } ? "next-connecting" : "daily-offline")
        : today.Challenge == null ? "daily-outdated"
        : today.Days.Any(day => day.Waits(0) || day.Waits(1) || day.Waits(2)) ? (uploading is { IsCompleted: false } ? "last-sending" : "daily-waiting")
        : null;

    private string Today => now().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>True if <see cref="NextRun"/> would be a ranked one.</summary>
    public bool HasTicket => Usable(ticket);

    /// <summary>What to tell the player before a run, as the key of a text: whether <see cref="NextRun"/> would be a ranked one.</summary>
    public string NextRunNotice =>
        HasTicket ? "next-ranked"
        : Outdated ? "next-outdated"
        : fetching is { IsCompleted: false } ? "next-connecting"
        : "next-offline";

    /// <summary>
    /// What to tell the player about the last run, as the key of a text: that it is on its way, or why it is not ranked. Null if there is nothing to explain.
    /// Changes by itself when the server answers, so ask every frame.
    /// </summary>
    public string LastRunNotice
    {
        get
        {
            if (Unanswered) return uploading is { IsCompleted: false } ? "last-sending" : "last-not-sent";
            bool ranked = lastRanked && lastState != RunState.Refused;
            if (ranked) return BoardIsFresh ? null : "last-stored";
            return lastPractice ? "practice-unranked" : Outdated ? "last-outdated" : lastRanked ? "last-refused" : "last-offline";
        }
    }

    /// <summary>Whether the player has the coins of the last run: false while the server has not said so. Null if that run earns nothing. Ask every frame.</summary>
    public bool? LastRunPaid => !lastRanked || lastState == RunState.Refused ? null : lastState == RunState.Stored;

    /// <summary>The server has no ranked run of this player. False while that is not known.</summary>
    public bool WithoutRankedRun => !Unanswered && BoardIsFresh && Board.Mine == null;

    /// <summary>
    /// The player's place with their best run, whether the last run is that one, and the next place with the points missing to it, 0 for both
    /// at the top. Null while it is not known. Ask every frame, like <see cref="LastRunNotice"/>.
    /// </summary>
    public (int Place, bool IsNew, int Next, int Behind)? LastRunPlace
    {
        get
        {
            if (Unanswered || !BoardIsFresh || Board.Mine is not Row mine) return null;
            Row next = Array.Find(Board.rows, r => r.place == mine.place - 1);
            return (mine.place, Board.me.run == lastRun, next?.place ?? 0, next == null ? 0 : next.score - mine.score);
        }
    }

    /// <summary>The last run can be ranked and the server has not said yet whether it is.</summary>
    private bool Unanswered => lastRanked && lastState == RunState.Waiting;

    private bool BoardIsFresh => Board != null && boardHad == boardWanted;

    /// <summary>Test runs have a board of their own.</summary>
    public static string BoardFor(bool editor, bool testBuild) => editor || testBuild ? "test" : "endless";

    /// <summary>The start of a run that can be ranked: with the server's seed if a ticket is at hand, with a random one if not.</summary>
    public RunSetup NextRun()
    {
        var setup = new RunSetup { Seed = (uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue) };
        if (Usable(ticket))
        {
            setup.Seed = ticket.seed;
            setup.Mode = ticket.mode;
            setup.TicketId = ticket.ticketId;
            setup.ChallengeId = ticket.challengeId ?? "";
        }
        ticket = null; // good for one run, also if the app is closed during it
        Try(() => File.Delete(ticketFile));
        Sync();
        return setup;
    }

    /// <summary>Keeps a finished run until the server has it.</summary>
    /// <param name="practice">The player chose not to be ranked. Only for the words on the end screen: the run is unranked because it has no ticket.</param>
    public void Add(Replay replay, bool practice = false)
    {
        lastRun = Guid.NewGuid().ToString();
        lastRanked = replay.Setup.TicketId != "";
        lastPractice = practice;
        lastState = RunState.Waiting;
        boardWanted++;
        Keep(lastRun, new Upload(), replay);
    }

    /// <summary>The same for a daily run. Its medals wait until the server has checked it.</summary>
    /// <param name="run">The challenge it played, whose day can be over by now.</param>
    /// <param name="reached">Its result, such as coins. 0 if it did not get to the finish line.</param>
    /// <param name="playedOn">The day it was started on, if that is a later one.</param>
    public void AddDaily(Replay replay, Daily run, int reached, string playedOn = null)
    {
        run.ridden = Math.Max(run.ridden, reached);
        if (daily?.Find(run.day) is { } known)
        {
            known.ridden = Math.Max(known.ridden, reached); // another object if it was fetched again during the run
            SaveDaily();
        }
        Keep(Guid.NewGuid().ToString(), new DailyUpload { day = run.day, playedOn = playedOn ?? run.day }, replay);
    }

    private void Keep(string id, Upload upload, Replay replay)
    {
        upload.board = board;
        upload.version = Application.version;
        upload.platform = Application.platform.ToString();
        upload.replay = Convert.ToBase64String(replay.Encode());
        added = true;
        Try(() =>
        {
            Directory.CreateDirectory(uploads);
            // The file name is the run's id: sent twice, it is still one run. Moved into place, so that a file cut off halfway is never sent.
            string file = Path.Combine(uploads, id + ".json");
            File.WriteAllText(file + ".new", JsonUtility.ToJson(upload));
            File.Move(file + ".new", file);
        });
        Sync();
    }

    /// <summary>Fetches a ticket if there is none, sends the waiting runs and then fetches the board and the daily challenge if they may have changed. Cheap when there is nothing to do; what fails is left for the next call.</summary>
    public Task Sync()
    {
        // Side by side: a quick retry must not wait for its ticket behind slow uploads.
        if (fetching is not { IsCompleted: false }) fetching = FetchTicket();
        if (uploading is not { IsCompleted: false }) uploading = UploadAll();
        return Task.WhenAll(fetching, uploading);
    }

    /// <summary>A run still waits for the server.</summary>
    public bool Unsent
    {
        get
        {
            bool unsent = false;
            Try(() => unsent = Directory.Exists(uploads) && Directory.GetFiles(uploads, "*.json").Length > 0);
            return unsent;
        }
    }

    /// <summary>Another player takes over this device: the ticket, the medals and the runs that still wait belong to the one before, and the server would refuse the runs.</summary>
    public void Forget()
    {
        ticket = null;
        daily = null;
        Board = null;
        lastRanked = lastPractice = false;
        boardWanted++;
        fetching = uploading = null; // Account does not let the answers to an earlier player through
        Try(() => File.Delete(ticketFile));
        Try(() => File.Delete(dailyFile));
        Try(() => { if (Directory.Exists(uploads)) Directory.Delete(uploads, true); });
    }

    /// <summary>Fetches the board. False without an answer.</summary>
    public async Task<bool> FetchBoard()
    {
        int wanted = boardWanted;
        var (status, body) = await Account.Current.Send("GET", "/v1/boards/" + board);
        if (status != 200 || Account.Parse<Board>(body) is not { rows: not null } fresh) return false;
        if (wanted < boardHad) return true; // a later one was faster
        boardHad = wanted;
        Board = fresh;
        return true;
    }

    private async Task UploadAll()
    {
        do
        {
            added = false;
            await UploadRuns();
            if (!added && boardHad != boardWanted) await FetchBoard();
            // After the uploads, or the answer would not know the runs that have just been sent.
            if (!added && (dailyOld || daily?.day != Today)) await FetchDaily();
        } while (added);
    }

    private async Task FetchDaily()
    {
        var (status, body) = await Account.Current.Send("GET", "/v1/daily");
        if (status != 200 || DailyWeek.Parse(body) is not { } fresh) return;
        // With no run left to send, the server has decided on all of them. Else what was reached here still waits.
        bool unsent = Unsent;
        foreach (Daily day in fresh.Days) day.ridden = unsent ? daily?.Find(day.day)?.ridden ?? 0 : 0;
        daily = fresh;
        told = now();
        dailyOld = fresh.Days.Any(day => day.ridden > 0); // then the server has more to say
        SaveDaily();
    }

    private void SaveDaily() => Try(() => File.WriteAllText(dailyFile, JsonUtility.ToJson(daily)));

    private async Task UploadRuns()
    {
        var waiting = new List<string>();
        Try(() => { if (Directory.Exists(uploads)) waiting.AddRange(Directory.GetFiles(uploads, "*.json")); });
        foreach (string file in waiting)
        {
            string json = null;
            Try(() => json = File.ReadAllText(file));
            if (json == null) continue;
            string id = Path.GetFileNameWithoutExtension(file);
            var (status, body) = await Account.Current.Send("PUT", "/v1/runs/" + id, json);
            if (status is 0 or 429) return; // the others would fare no better
            // Only answers our server gives for good. Anything else can come from between, such as Railway's 404 while nothing runs there.
            bool stored = status == 200 && body.Contains("\"score\""), refused = status is 400 or 413 or 422;
            if (stored) Debug.Log($"Run {id} uploaded: {body}");
            else Debug.LogWarning($"Run {id} {(refused ? "refused" : "not uploaded yet")}: {status} {body}");
            if (!stored && !refused) continue;
            Try(() => File.Delete(file));
            if (stored) Account.Current.TakeBalance(body);
            if (json.Contains("\"day\":")) dailyOld = true;
            else boardWanted++;
            if (id == lastRun) lastState = stored ? RunState.Stored : RunState.Refused;
        }
    }

    private async Task FetchTicket()
    {
        if (Usable(ticket) || Outdated) return;
        var (status, body) = await Account.Current.Send("POST", "/v1/tickets", JsonUtility.ToJson(new TicketRequest { board = board }));
        if (status != 200 || Account.Parse<Ticket>(body) is not { ticketId: { Length: > 0 } } fresh) return;
        Outdated = fresh.rulesVersion > GameConfig.RulesVersion;
        fresh.fetched = now().Ticks;
        if (!Usable(fresh)) return;
        ticket = fresh;
        Try(() => File.WriteAllText(ticketFile, JsonUtility.ToJson(ticket)));
    }

    private bool Usable(Ticket t)
    {
        if (t == null || t.rulesVersion != GameConfig.RulesVersion || t.board != board || t.mode != RunSetup.Endless) return false;
        long age = now().Ticks - t.fetched;
        return age >= 0 && age < TicketLife.Ticks;
    }

    /// <summary>A full disk must not stop the game.</summary>
    private static void Try(Action file)
    {
        try { file(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.LogWarning("Leaderboard file: " + e.Message); }
    }

    // The field names are those of the JSON: JsonUtility cannot map them.
    [Serializable] private sealed class TicketRequest { public string board; }
    [Serializable] private class Upload { public string board, version, platform, replay; }
    [Serializable] private sealed class DailyUpload : Upload { public string day, playedOn; } // the server refuses an empty day, so the others have none
    [Serializable] private sealed class Ticket
    {
        public string ticketId, board, mode, challengeId;
        public uint seed;
        public int rulesVersion;
        public long fetched; // ours: when, on this phone's clock
    }

    [Serializable] public sealed class Me { public int place; public string run; }
    [Serializable] public sealed class Row { public int place, tag, score; public string name; }
}

/// <summary>The top of the board and the players around me, by place. Between the two there can be a gap.</summary>
[Serializable]
public sealed class Board
{
    public Leaderboard.Me me; // place 0 without a ranked run: JsonUtility makes an empty one of null
    public Leaderboard.Row[] rows;

    /// <summary>The player's own line, null without a ranked run.</summary>
    public Leaderboard.Row Mine => Array.Find(rows, r => r.place == me?.place);
}
