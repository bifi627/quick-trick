using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

/// <summary>
/// Owns the run. Each frame it turns touches into steering and tricks, advances the rules in fixed steps
/// and places the rider between the last two steps. It never decides a game outcome.
/// </summary>
public sealed class GameRunner : MonoBehaviour
{
    [SerializeField] private Transform rider;
    [Tooltip("The rider's visible body. Turned to show the running trick.")]
    [SerializeField] private Transform body;

    [Header("Feel")]
    [Tooltip("Metres from the middle of the slope to its edge. The rules count sideways position in these.")]
    [SerializeField] private float slopeHalfWidth = 4f;
    [Tooltip("Slope half-widths the rider moves per screen half-width of finger travel.")]
    [SerializeField] private float steerRatio = 1.3f;
    [Tooltip("Share of the screen height, from the bottom, where a touch steers.")]
    [SerializeField, Range(0f, 1f)] private float steerZone = 0.25f;
    [Tooltip("Only for the look of a jump: height = jumpGravity * airtime squared / 8.")]
    [SerializeField] private float jumpGravity = 10f;
    [Tooltip("The board points along the jump. This many seconds before the landing it starts to level out.")]
    [SerializeField, Range(0.01f, 1f)] private float levelSeconds = 0.2f;
    [Tooltip("Share of the screen width a finger must travel, above the steering zone, to count as a trick swipe.")]
    [SerializeField, Range(0.01f, 0.5f)] private float swipeMin = 0.06f;
    [Tooltip("Seconds after game over before a new run can start, so a late tap does not skip the end.")]
    [SerializeField] private float restartDelay = 0.8f;
    [Tooltip("Degrees the rider leans during a grab, at the middle of the trick.")]
    [SerializeField] private float grabLean = 40f;
    [Tooltip("Degrees the rider turns toward the camera during a grab, at the middle of the trick, so the hand on the board shows.")]
    [SerializeField] private float grabTurn = 60f;

    private const float MaxJumpPitch = 35f; // degrees; only a rider who is slow after a crash would point up more
    private const float RailRise = 25f; // how fast the board climbs onto a rail; higher is quicker
    private const float DropGravity = 30f; // m/s², for a rider who slides off the side of a ramp
    // When a swipe prompt holds a jump. The first comes early; later ones as late as the trick still fits, so the player has time to do it unasked.
    private const double FirstSwipePrompt = 0.75; // share of the jump that is left
    private const double SwipePromptSpare = 0.02; // seconds that are left beside the trick
    private const float MaxFrameSeconds = 0.1f; // a longer frame slows the game down instead of running a burst of steps

    public Simulation Sim { get; private set; }
    /// <summary>
    /// Degrees the board's nose must be up at least, or it would cut into the ramp, the rail or the snow below it. As drawn.
    /// On a ramp that is its slope; in the air it is negative, the more the higher the board is.
    /// </summary>
    public float BoardPitch { get; private set; }
    /// <summary>Degrees the path of the jump goes up (or down, negative). Goes to 0 just before the landing, and is 0 on the ground.</summary>
    public float JumpPitch { get; private set; }
    /// <summary>How many seconds the picture is behind the rules, which move in steps. Less than one step.</summary>
    public float Behind { get; private set; }
    /// <summary>The numbers of this run. To read only: the rules work on their own copy.</summary>
    public GameConfig Config { get; private set; }
    public float SlopeHalfWidth => slopeHalfWidth;
    /// <summary>Share of the screen height, from the bottom, where a touch steers.</summary>
    public float SteerZone => steerZone;
    /// <summary>Whether a finger is steering, or makes the drag that a prompt asks for.</summary>
    public bool Steering => steerTouch != -1;
    /// <summary>Whether a place on the screen is on the pause button. Touches that start there are not the run's.</summary>
    public Func<Vector2, bool> OnPauseButton { get; set; }
    /// <summary>
    /// True while time stands still and touches do not reach the run or its replay. Set by a menu that opens or closes.
    /// A prompt holds the run apart from that, so a menu that closes over one does not start the run.
    /// </summary>
    public bool Paused
    {
        get => InMenu || Prompt != null;
        set
        {
            if (value && !paused) LiftFingers();
            paused = value;
        }
    }
    /// <summary>True while a menu holds the run, whether or not a prompt does too.</summary>
    public bool InMenu => paused || Waiting || Asking;
    /// <summary>The prompt that waits for its input, or null.</summary>
    public Prompt Prompt { get; private set; }
    /// <summary>The challenge of a quest that this run plays, or null.</summary>
    public Challenge Challenge { get; private set; }
    /// <summary>The day's challenge that this run plays, or null.</summary>
    public Daily Daily { get; private set; }
    private string dailyStart; // the date on which that run began
    /// <summary>It is a missed one: its day was over when the run started.</summary>
    public bool DailyIsLate => Daily != null && Daily.day != dailyStart;
    /// <summary>How many marks of the daily challenge this run has reached so far. They only count at the finish line.</summary>
    public int MarksReached { get; private set; }
    /// <summary>What the clock of a run on time shows, or null. It stays at 0 while the last combo is open.</summary>
    public int? SecondsLeft => double.IsInfinity(Rules.Seconds) ? null : Math.Max(0, (int)Math.Ceiling(Rules.Seconds - Sim.Time));
    /// <summary>True in the frame in which it reached one more.</summary>
    public bool NewMark { get; private set; }
    /// <summary>Neither a quest run nor a daily one.</summary>
    public bool IsEndless => Challenge == null && Daily == null;
    /// <summary>What this run allows and when it ends.</summary>
    public RunRules Rules { get; private set; }
    /// <summary>The quest that this run finished, for the first time, or null.</summary>
    public Quest FinishedQuest { get; private set; }
    /// <summary>True while no run was started: on the menu pages. The scene shows a run that stands still and never counts.</summary>
    public bool Waiting { get; private set; }
    /// <summary>The player's choice: runs take no ticket and are not ranked. It holds until they choose again or the app closes.</summary>
    public bool Practice { get; set; }
    /// <summary>True if the next run can be a ranked one, whatever the player chose. Whether it is one is only known once the server has given out its ticket.</summary>
    public bool CanRank => StartMetres <= 0f && !Leaderboard.Current.Outdated;
    /// <summary>True if the next run will ask for a ticket.</summary>
    public bool NextIsRanked => CanRank && !Practice;
    /// <summary>The player gets the coins of this run, once the server has it: it was started with a ticket.</summary>
    public bool EarnsCoins => recorder.Replay.Setup.TicketId != "";
    /// <summary>What to tell the player before a run, as the key of a text: that it can be ranked, or why not.</summary>
    public string NextRunNotice => StartMetres > 0f ? "next-test" : Leaderboard.Current.Outdated ? "next-outdated" : Practice ? "practice-unranked" : "next-ranked";
    /// <summary>What to tell the player when an endless run has started, as the key of a text: whether it is ranked, and if not, why. Null for any other run.</summary>
    public string StartNotice { get; private set; }
    /// <summary>True while a ranked run is about to start and waits for its ticket. What was there before stands still meanwhile.</summary>
    public bool Asking => asking != null;
    /// <summary>For how many seconds it has waited.</summary>
    public float AskingSeconds => Asking ? Time.unscaledTime - askedAt : 0f;
    /// <summary>For trying things out: the next run starts at the speed a normal run has after this many metres. Such a run is not saved.</summary>
    public float StartMetres { get; set; }
    /// <summary>False for a run that started faster than normal, a quest run and a daily one: it is not saved, not on the leaderboard and never the best.</summary>
    public bool Counts { get; private set; }
    /// <summary>The running count of this run. Complete and saved once the run is over.</summary>
    public RunRecord Record { get; private set; }
    /// <summary>The personal best when this run started.</summary>
    public int BestBefore { get; private set; }
    /// <summary>True once the run is over and <see cref="Restart"/> would start a new one.</summary>
    public bool CanRestart => Sim.State == RiderState.Over && overSeconds >= restartDelay;

    /// <summary>How often to try again what the server has not got yet. Only a test changes it.</summary>
    public float SyncSeconds { get; set; } = 30f;
    /// <summary>The longest wait for a ticket: a server that sleeps needs 7 to 9 seconds (measured on 2 January 2027). Then the run starts unranked. Only a test changes it.</summary>
    public float TicketSeconds { get; set; } = 10f;

    private Task<RunSetup> asking; // for a ticket
    private CancellationTokenSource stopAsking;
    private float askedAt;
    private bool paused;
    private int promptsShown; // of this run's challenge; where the multiplier is taught, a bit per multiplier
    private int jumpTricks; // done in this jump, or a prompt has asked for them; a bit per trick
    private int runTricks;  // the same for this run
    private RunRecorder recorder; // the way into the rules for all of the player's inputs
    private bool replayable;
    private double accumulator;
    private double pendingDrag;
    private Vector3 previous, current;
    private float previousPitch, currentPitch;
    private float takeoff; // height the current jump started from: the ramp's lip or the end of the rail
    private float dropSpeed;
    private TrackObject ramp; // the one under the rider in the last step
    private bool lifted;      // a ramp has held the rider above the arc of the jump
    private Quaternion previousPose, currentPose;
    private float overSeconds;
    private bool saved;
    private float lastSync = float.NegativeInfinity;
    private readonly HashSet<int> swiped = new HashSet<int>(); // touches that already queued their trick
    private readonly HashSet<int> down = new HashSet<int>();   // touches whose finger down is in this run's replay
    private readonly HashSet<int> moved = new HashSet<int>();  // touches whose swipe start is in the replay
    private int steerTouch = -1;
    private float steerLastX;
    private bool simulatedTouch;

    private void Awake()
    {
        // Android renders at 30 fps unless told otherwise (checked: Application.targetFrameRate, Unity 6000.6 docs).
        // A browser sets the pace itself: a number would hold the game at 60 fps there (manual, "Web performance considerations", and measured).
        if (Application.platform != RuntimePlatform.WebGLPlayer) Application.targetFrameRate = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);

        ShowWaiting();
    }

    // Called after Awake at the start of the app, and when it comes back from the background. So a player who closes Play's update
    // dialog gets it again. A run is not interrupted: the next start or return checks.
    private void OnApplicationPause(bool away)
    {
        if (away || !(Waiting || Sim.State == RiderState.Over)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var update = new AndroidJavaClass("dev.bifigames.quicktrick.PlayUpdate"); // Assets/Plugins/Android
        update.CallStatic("require", activity);
#endif
    }

    // In a browser too, which sends no OnApplicationPause.
    private void OnApplicationFocus(bool here)
    {
        if (here) Account.Current.WarmUp();
    }

    /// <summary>Back to standing still for the menu pages. A run that was not over is dropped.</summary>
    public void ShowWaiting()
    {
        Begin(new RunSetup { Seed = RandomSeed() }, null); // no ticket: that is for a run that is played
        Waiting = true;
    }

    private void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        // No touchscreen (editor, Windows build): the mouse acts as a finger. In a browser always, because a laptop can have both.
        simulatedTouch = Touchscreen.current == null || Application.platform == RuntimePlatform.WebGLPlayer;
        if (simulatedTouch) TouchSimulation.Enable();
    }

    private void OnDisable()
    {
        if (simulatedTouch) TouchSimulation.Disable();
        EnhancedTouchSupport.Disable();
    }

    /// <summary>Plays again after the end: the same challenge, today's daily one, the missed one again, or an endless run on a new track.</summary>
    public void Restart()
    {
        if (!CanRestart) return;
        if (Challenge != null) StartChallenge(Challenge.Id);
        else if (Daily != null) StartDaily(DailyIsLate ? Daily.day : null);
        else StartRun();
    }

    /// <summary>Starts a quest run. Does nothing if the challenge is locked.</summary>
    public void StartChallenge(string id)
    {
        if (QuestSave.Load().State(id) == ProgressState.Locked) return;
        Counts = false;
        Waiting = false;
        Begin(new RunSetup { Mode = RunSetup.Quest, ChallengeId = id }, null);
    }

    /// <summary>Starts a run of the daily challenge. Does nothing if there is none that this version can play.</summary>
    /// <param name="day">The date of an earlier one of this week. Null, or a day that is not of this week (any more), is today.</param>
    public void StartDaily(string day = null)
    {
        if (Leaderboard.Current.Daily is not { } week || week.FindOrToday(day) is not { Challenge: { } challenge } daily) return;
        Counts = false;
        Waiting = false;
        Begin(challenge.CreateSetup(), null, rules: challenge.CreateRules());
        Daily = daily;
        dailyStart = week.day; // the server's day: this phone's clock can be wrong
    }

    /// <summary>
    /// Starts an endless run on a new track, or on the given one, which is how a test gets a track it knows. A run that can be ranked first asks for a ticket and
    /// starts with the answer, which is known at once without a connection: see <see cref="Asking"/>.
    /// </summary>
    public void StartRun(ITrackSource track = null)
    {
        if (Asking) return;
        if (!NextIsRanked || track != null)
        {
            StartEndless(null, track);
            return;
        }
        stopAsking = new CancellationTokenSource();
        askedAt = Time.unscaledTime;
        asking = Leaderboard.Current.AskForTicket(stopAsking.Token);
        StartWhenAnswered();
    }

    /// <summary>Does not wait for the ticket any longer: the run starts now and is not ranked.</summary>
    public void StartUnranked()
    {
        if (Asking) StartEndless(null);
    }

    /// <summary>Drops the run that was about to start. A ticket that still comes is thrown away.</summary>
    public void StopAsking()
    {
        stopAsking?.Cancel();
        stopAsking = null;
        asking = null;
    }

    private void StartWhenAnswered()
    {
        if (asking.IsCompleted || AskingSeconds >= TicketSeconds) StartEndless(asking.IsCompletedSuccessfully ? asking.Result : null);
    }

    /// <param name="ticket">What the server gave out for this run. Null for a random track, which is not ranked.</param>
    private void StartEndless(RunSetup ticket, ITrackSource track = null)
    {
        Counts = StartMetres <= 0f;
        Waiting = false;
        Begin(ticket ?? new RunSetup { Seed = RandomSeed(), StartMetres = Math.Max(0f, StartMetres) }, track);
        StartNotice = ticket != null ? "now-ranked" : NextRunNotice == "next-ranked" ? "next-offline" : NextRunNotice;
    }

    /// <summary>
    /// For the art test: a run with its own numbers and rules that leaves no trace. It is not saved or ranked and takes no ticket.
    /// The rider is ridden in for <paramref name="steps"/> steps at <paramref name="x"/> (-1 to 1) without being drawn, so they
    /// come into the picture on a ramp or in the middle of a jump if that is where they are by then.
    /// </summary>
    public void StartTrial(ITrackSource track, GameConfig config, RunRules rules, double x, int steps)
    {
        Counts = false;
        Waiting = false;
        Begin(new RunSetup(), track, config, rules);
        for (int i = 0; i < steps; i++) Advance(i == 0 ? x : 0);
        Sim.Events.Clear();
        previous = current;
        previousPose = currentPose;
        previousPitch = currentPitch;
        Draw(0f);
    }

    private static uint RandomSeed() => (uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue);

    private void Begin(RunSetup setup, ITrackSource track, GameConfig config = null, RunRules rules = null)
    {
        Challenge = setup.Mode == RunSetup.Quest ? Quests.Find(setup.ChallengeId) : null;
        Daily = null;
        StartNotice = null;
        StopAsking();
        MarksReached = 0;
        NewMark = false;
        Prompt = null;
        promptsShown = 0;
        jumpTricks = runTricks = 0;
        FinishedQuest = null;
        Config = config ?? setup.CreateConfig();
        if (config == null) Debug.Log(Challenge != null ? $"Challenge {Challenge.Id}" : $"Track seed {setup.Seed}, {(setup.TicketId == "" ? "no ticket" : "ticket " + setup.TicketId)}"); // rebuilds the same track when something looks wrong
        Record = new RunRecord { Seed = setup.Seed, Tricks = setup.Tricks, Version = Application.version };
        BestBefore = RunLog.Best;
        saved = false;
        Rules = rules ?? setup.CreateRules();
        Sim = new Simulation(Config, track ?? setup.CreateTrack(Config), Rules);
        recorder = new RunRecorder(Sim, setup);
        down.Clear();
        moved.Clear();
        replayable = track == null; // the setup does not hold a given track
        accumulator = 0;
        pendingDrag = 0;
        current = Vector3.zero;
        dropSpeed = 0f;
        ramp = null;
        lifted = false;
        previous = current = Snapshot();
        BoardPitch = previousPitch = currentPitch;
        rider.position = current; // at once: a tap on retry comes after Update, and the views draw this frame
        previousPose = currentPose = Quaternion.identity;
        overSeconds = 0;
    }

    private void Update()
    {
        if (Asking) StartWhenAnswered();
        // Events of the last frame stay readable until now, so the HUD can show them in LateUpdate.
        Sim.Events.Clear();
        ReadTouches();
        if (Sim.State == RiderState.Over) overSeconds += Time.deltaTime;

        if (!Paused) accumulator += Mathf.Min(Time.deltaTime, MaxFrameSeconds); // the time scale follows a frame later
        int steps = (int)(accumulator / Simulation.FixedStepSeconds);
        if (steps > 0)
        {
            double dragPerStep = pendingDrag / steps;
            pendingDrag = 0;
            for (int i = 0; i < steps; i++)
            {
                Advance(dragPerStep);
                if (ShowPrompt()) break;
            }
            accumulator = Prompt != null ? 0 : accumulator - steps * Simulation.FixedStepSeconds; // a prompt drops the rest of the frame
        }
        int marks = Daily?.Reached(Sim.GoalCounts[0]) ?? 0;
        NewMark = marks > MarksReached;
        MarksReached = marks;
        Record.Add(Sim.Events); // all from this frame: the list was cleared above
        if (Sim.State == RiderState.Over && !saved)
        {
            saved = true;
            Record.Finish(Sim);
            Record.Date = DateTime.UtcNow.ToString("s") + "Z";
            if (Counts) RunLog.Add(Record, replayable ? recorder.Replay : null);
            if (Counts && replayable) Leaderboard.Current.Add(recorder.Replay, Practice);
            if (Daily != null) Leaderboard.Current.AddDaily(recorder.Replay, Daily, Sim.Completed ? Sim.GoalCounts[0] : 0, dailyStart);
            if (Challenge != null && Sim.Completed) FinishedQuest = QuestSave.Complete(Challenge.Id);
        }
        if (Time.unscaledTime >= lastSync + SyncSeconds)
        {
            lastSync = Time.unscaledTime;
            Leaderboard.Current.Sync();
            QuestSave.Sync();
            if (Account.Current.Player == null) _ = Account.Current.Connect();
        }

        Draw((float)(accumulator / Simulation.FixedStepSeconds));
    }

    private void Advance(double drag)
    {
        previous = current;
        previousPose = currentPose;
        previousPitch = currentPitch;
        recorder.Step(drag);
        current = Snapshot();
        currentPose = Pose();
    }

    /// <param name="alpha">0 to 1: from the step before the last one to the last one.</param>
    private void Draw(float alpha)
    {
        rider.position = Vector3.Lerp(previous, current, alpha);
        body.localRotation = Quaternion.Slerp(previousPose, currentPose, alpha);
        BoardPitch = Mathf.Lerp(previousPitch, currentPitch, alpha);
        Behind = (1f - alpha) * (float)Simulation.FixedStepSeconds;
    }

    /// <summary>Freezes the run if the rider has reached the place of the challenge's next prompt.</summary>
    private bool ShowPrompt()
    {
        if (Sim.State != RiderState.Air) jumpTricks = 0;
        // A swipe's prompt stays the next one until its goal is met, and the last one for good: it comes in every jump without its trick.
        // Where a combo or the multiplier is taught, the state of the run decides instead: see NextPrompt.
        while (promptsShown < (Challenge?.Prompts.Count ?? 0) - 1 && !Challenge.TeachesCombo && !Challenge.TeachesMultiplier && NextPrompt.Trick is Trick asked && Challenge.IsMet(asked, Sim.GoalCounts)) promptsShown++;
        if (Sim.State == RiderState.Over || NextPrompt is not Prompt next || Sim.Distance < next.At) return false;
        if (next.Trick is Trick trick)
        {
            if (Sim.State != RiderState.Air || (!Challenge.TeachesCombo && Has(jumpTricks, trick))) return false;
            double free = Sim.AirTotal - Sim.AirElapsed - Sim.QueuedSeconds; // air that no trick has taken yet
            double duration = Config.Def(trick).Duration;
            if (Challenge.TeachesCombo) // the prompts after this one come in the same jump
                for (int i = Sim.ComboTricks + 1; i < Challenge.Prompts.Count; i++) duration += Config.Def(Challenge.Prompts[i].Trick.Value).Duration;
            double from = Math.Max(duration + SwipePromptSpare, (Challenge.TeachesMultiplier ? (promptsShown & 1 << Sim.Multiplier) != 0 : Has(runTricks, trick)) ? 0 : Sim.AirTotal * FirstSwipePrompt);
            if (next.ToBail) from = Sim.AirTotal * FirstSwipePrompt;
            if (free > from || (free < duration && !next.ToBail)) return false; // not yet, or it does not fit in this jump
            NoteTrick(trick);
            if (Challenge.TeachesMultiplier && !next.ToBail) promptsShown |= 1 << Sim.Multiplier; // the first one at each multiplier comes early
        }
        else promptsShown++;
        Hold(next);
        return true;
    }

    private static bool Has(int tricks, Trick trick) => (tricks & 1 << (int)trick) != 0;

    /// <summary>From here on no prompt has to ask for this trick in this jump, and none comes early in this run.</summary>
    private void NoteTrick(Trick trick)
    {
        jumpTricks |= 1 << (int)trick;
        runTricks |= 1 << (int)trick;
    }

    private void Hold(Prompt prompt)
    {
        LiftFingers();
        steerTouch = -1; // a finger that is down already has to make the input anew
        Prompt = prompt;
    }

    /// <summary>The first prompt of this challenge that is not over, or null. Where a combo is taught, the one for the jump's next trick;
    /// where the multiplier is taught, the one for the multiplier, in a jump without a trick.</summary>
    private Prompt NextPrompt
    {
        get
        {
            int next = Challenge?.TeachesCombo == true ? Sim.ComboTricks : promptsShown;
            if (Challenge?.TeachesMultiplier == true)
            {
                if (Sim.State != RiderState.Air) return null;
                Prompt last = Challenge.Prompts[Challenge.Prompts.Count - 1];
                if (last.ToBail && Sim.Multiplier > 1 && !Has(jumpTricks, last.Trick.Value)
                    && Sim.AirTotal < Config.Def(last.Trick.Value).Duration * Config.SloppyAt) return last;
                next = Sim.ComboTricks == 0 ? Sim.Multiplier - 1 : int.MaxValue;
                if (next < Challenge.Prompts.Count && Challenge.Prompts[next].ToBail) return null; // x4: there is nothing left to explain
            }
            return next < (Challenge?.Prompts.Count ?? 0) ? Challenge.Prompts[next] : null;
        }
    }

    /// <summary>
    /// Whether the player has made the prompt's input. A steering finger is followed from where it was first seen, and that is
    /// kept: once the prompt is gone, the whole drag reaches the rules. A swipe is not spent here either, so it does its trick.
    /// </summary>
    private bool PromptAnswered()
    {
        if (Prompt.Trick is Trick asked)
        {
            foreach (Touch touch in Touch.activeTouches)
            {
                if (touch.began) swiped.Remove(touch.touchId);
                if (touch.startScreenPosition.y <= Screen.height * steerZone || swiped.Contains(touch.touchId)) continue;
                if (OnPauseButton?.Invoke(touch.startScreenPosition) == true) continue;
                if (SwipeToTrick(touch.screenPosition - touch.startScreenPosition, Screen.width * swipeMin) != asked) continue;
                foreach (Touch other in Touch.activeTouches)
                    if (other.touchId != touch.touchId) swiped.Add(other.touchId); // one that went the wrong way and stays down must not do its trick too
                return true;
            }
            return false;
        }
        foreach (Touch touch in Touch.activeTouches)
        {
            if (touch.startScreenPosition.y > Screen.height * steerZone) { swiped.Add(touch.touchId); continue; }
            if (touch.touchId != steerTouch) { steerTouch = touch.touchId; steerLastX = touch.screenPosition.x; }
            return Mathf.Abs(touch.screenPosition.x - steerLastX) >= Screen.width * swipeMin;
        }
        steerTouch = -1;
        return false;
    }

    /// <summary>
    /// Adds this frame's steering to <see cref="pendingDrag"/> and queues swiped tricks.
    /// A touch that starts in the steering zone steers; one that starts above it can swipe one trick.
    /// </summary>
    private void ReadTouches()
    {
        if (Prompt != null && !InMenu && PromptAnswered()) Prompt = null;
        if (Paused)
        {
            if (!InMenu) return; // PromptAnswered has seen the fingers
            // A finger that stays down must not steer or swipe by what it moved meanwhile.
            steerTouch = -1;
            foreach (Touch touch in Touch.activeTouches) swiped.Add(touch.touchId);
            return;
        }
        NoteFingers();
        bool steering = false;
        foreach (Touch touch in Touch.activeTouches)
        {
            if (touch.began) swiped.Remove(touch.touchId);
            if (OnPauseButton?.Invoke(touch.startScreenPosition) == true) continue;
            if (touch.startScreenPosition.y > Screen.height * steerZone)
            {
                // One trick per touch, as soon as the finger has travelled far enough and the rules accept it.
                // A swipe made on the ground or on a rail stays pending and fires at takeoff; in the air a refused one (full queue) is spent.
                // Both as in the prototype.
                if (swiped.Contains(touch.touchId)) continue;
                Trick? trick = SwipeToTrick(touch.screenPosition - touch.startScreenPosition, Screen.width * swipeMin);
                if (trick == null) continue;
                if (trick is Trick.SpinLeft or Trick.SpinRight && Challenge?.Teaches(Gesture.Steer) == true && Sim.State != RiderState.Over)
                {
                    swiped.Add(touch.touchId); // asks once, also when it stays down
                    Hold(Prompt.Steer); // steers in the wrong place
                    return;
                }
                bool done = recorder.QueueTrick(trick.Value);
                if (done) NoteTrick(trick.Value);
                if (done || Sim.State == RiderState.Air) swiped.Add(touch.touchId);
                continue;
            }
            if (steering) continue;
            steering = true;
            float x = touch.screenPosition.x;
            // Own bookkeeping instead of touch.delta: several touch events can arrive within one frame.
            if (touch.touchId != steerTouch) { steerTouch = touch.touchId; steerLastX = x; }
            pendingDrag += (x - steerLastX) / (Screen.width * 0.5f) * steerRatio;
            steerLastX = x;
        }
        if (!steering) steerTouch = -1;
    }

    /// <summary>Keeps in the replay when fingers went down and up, and when one above the steering zone began to move. The rules do not see it.</summary>
    private void NoteFingers()
    {
        foreach (Touch touch in Touch.activeTouches)
        {
            if (OnPauseButton?.Invoke(touch.startScreenPosition) == true) continue;
            int finger = touch.finger.index;
            bool steers = touch.startScreenPosition.y <= Screen.height * steerZone;
            if (down.Add(touch.touchId)) recorder.Note(InputKind.FingerDown, finger, steers); // not touch.began: a finger may be held from before the run
            if (!steers && touch.screenPosition != touch.startScreenPosition && moved.Add(touch.touchId))
                recorder.Note(InputKind.SwipeStart, finger, steers);
            if (!touch.ended) continue;
            recorder.Note(InputKind.FingerUp, finger, steers);
            down.Remove(touch.touchId);
            moved.Remove(touch.touchId);
        }
    }

    /// <summary>For the replay a pause lifts all fingers. One that is still down afterwards goes down anew.</summary>
    private void LiftFingers()
    {
        foreach (Touch touch in Touch.activeTouches)
            if (down.Contains(touch.touchId)) recorder.Note(InputKind.FingerUp, touch.finger.index, touch.startScreenPosition.y <= Screen.height * steerZone);
        down.Clear();
        moved.Clear();
    }

    /// <summary>Up is Grab, left and right spin that way, down is Flip. Null while the finger has moved less than <paramref name="min"/>.</summary>
    public static Trick? SwipeToTrick(Vector2 travel, float min)
    {
        if (travel.magnitude < min) return null;
        if (Mathf.Abs(travel.x) > Mathf.Abs(travel.y)) return travel.x < 0 ? Trick.SpinLeft : Trick.SpinRight;
        return travel.y > 0 ? Trick.Grab : Trick.Flip;
    }

    /// <summary>
    /// The body's turn for the running trick: a lean and a part turn and back for Grab, a full turn for Spin and Flip.
    /// Both start slowly, are fastest in the middle and slow down again for the landing, the Spin more than the Flip.
    /// </summary>
    private Quaternion Pose()
    {
        if (Sim.CurrentTrick is not Trick trick) return Quaternion.identity;
        float p = (float)Sim.TrickProgress;
        float Turn(float ease) => 360f * Mathf.Lerp(p, Mathf.SmoothStep(0f, 1f, p), ease);
        switch (trick)
        {
            case Trick.Grab: return Quaternion.Euler(0f, Mathf.Sin(p * Mathf.PI) * grabTurn, Mathf.Sin(p * Mathf.PI) * grabLean);
            case Trick.SpinLeft: return Quaternion.Euler(0f, -Turn(0.8f), 0f);
            case Trick.SpinRight: return Quaternion.Euler(0f, Turn(0.8f), 0f);
            default: return Quaternion.Euler(-Turn(0.4f), 0f, 0f);
        }
    }

    /// <summary>
    /// The ramp's height under one end of the board, which is <paramref name="along"/> metres ahead of the rider.
    /// Goes on straight past the lip: the board sticks out over it and does not bend down.
    /// </summary>
    private float RampUnderBoard(TrackObject ramp, float along) => ramp == null ? 0f
        : Mathf.Max(0f, (float)(Config.RampTop(ramp, ramp.Z) * (1 + (Sim.Distance + along - ramp.Z) / Config.RampLength)));

    /// <summary>The height one step later of a rider who falls until this surface holds them.</summary>
    private float Drop(float surface)
    {
        const float dt = (float)Simulation.FixedStepSeconds;
        dropSpeed = current.y > surface ? dropSpeed + DropGravity * dt : 0f;
        return Mathf.Max(surface, current.y - dropSpeed * dt);
    }

    // ponytail: world position as float from the run start. Precise to a few mm at 30 km; shift the origin if runs get longer.
    private Vector3 Snapshot()
    {
        float height = 0f;
        JumpPitch = 0f;
        TrackObject railBelow = null;
        // The board is stiff and lies on what is under its nose and its tail. On the ground a ramp counts once the rules have
        // the rider on it, or while only the nose has reached it: they may also stand beside a ramp's side that they cannot climb.
        TrackObject touched = Sim.RampUnder(TrackView.BoardNose);
        if (Sim.State != RiderState.Air && (touched == null || touched.Z - Config.RampLength <= Sim.Distance)) touched = Sim.Ramp;
        float surface = (RampUnderBoard(touched, TrackView.BoardNose) + RampUnderBoard(touched, -TrackView.BoardNose)) / 2f;
        if (Sim.State == RiderState.Air && Sim.AirTotal > 0)
        {
            if (Sim.AirElapsed == 0) // just launched
            {
                lifted = false;
                if (ramp != null) takeoff = RampUnderBoard(ramp, 0f); // a little past the lip already, and as much higher
            }
            float t = (float)(Sim.AirElapsed / Sim.AirTotal);
            float top = jumpGravity * (float)(Sim.AirTotal * Sim.AirTotal) / 8f;
            height = 4f * top * t * (1f - t) + takeoff * (1f - t);
            float climb = (4f * top * (1f - 2f * t) - takeoff) / (float)Sim.AirTotal; // metres per second
            JumpPitch = Mathf.Clamp(Mathf.Atan2(climb, Mathf.Max((float)Sim.Speed, 1f)) * Mathf.Rad2Deg, -MaxJumpPitch, MaxJumpPitch)
                * Mathf.Clamp01((float)(Sim.AirTotal - Sim.AirElapsed) / levelSeconds);
            // A jump onto a rail or a ramp ends on it, not in the snow under it.
            railBelow = Sim.RailUnder();
            if (railBelow != null) height = Mathf.Max(height, TrackView.RailTop(railBelow, Sim.Distance));
            // A low pass over a ramp is held up by it, and falls from its lip back to the arc.
            ramp = Sim.RampUnder();
            float held = lifted ? Drop(surface) : surface;
            lifted = held > height;
            height = Mathf.Max(height, held);
        }
        else
        {
            ramp = Sim.Ramp;
            lifted = false;
            // Getting on takes a few hundredths of a second instead of a jump up within one step.
            if (Sim.Rail is TrackObject rail)
                height = Mathf.Lerp(current.y, TrackView.RailTop(rail, Sim.Distance), RailRise * (float)Simulation.FixedStepSeconds);
            else
                height = Drop(surface);
            takeoff = height;
        }
        // What it can touch: with its nose, or further back once the nose is past the lip.
        float touch = touched == null ? TrackView.BoardNose : Mathf.Clamp((float)(touched.Z - Sim.Distance), 0.01f, TrackView.BoardNose);
        float under = RampUnderBoard(touched, touch);
        if (railBelow != null) under = Mathf.Max(under, TrackView.RailTop(railBelow, Sim.Distance + touch));
        currentPitch = Mathf.Atan2(under - height, touch) * Mathf.Rad2Deg;
        return new Vector3((float)Sim.X * slopeHalfWidth, height, (float)Sim.Distance);
    }
}
