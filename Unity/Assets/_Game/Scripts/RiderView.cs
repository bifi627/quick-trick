using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Poses the rider figure: one clear shape per trick, and a reaction to each landing and hit.
/// A trick's pose follows the trick's progress and not the clock, so it fits whatever duration the rules give the trick.
/// <see cref="GameRunner"/> places the rider and turns the body through the trick; this turns a few joints, which the skeleton follows
/// (<see cref="SkeletonRider"/>), and carries the turn on when a landing cuts a trick short. It also tilts the whole rider with the ground and into turns.
/// </summary>
public sealed class RiderView : MonoBehaviour
{
    [SerializeField] private GameRunner runner;
    [SerializeField] private SpeedFeel speed;

    [Header("Figure (all under Body)")]
    [SerializeField] private Transform figure;
    [SerializeField] private Transform hips, torso, armFront, armBack;

    [Header("Timing")]
    [Tooltip("How fast the limbs follow a new pose outside a trick. Higher is snappier.")]
    [SerializeField] private float poseSpeed = 18f;
    [SerializeField] private float cheerSeconds = 0.5f;
    [SerializeField] private float wobbleSeconds = 0.7f;
    [SerializeField] private float fallSeconds = 0.7f;
    [SerializeField] private float blinksPerSecond = 7f;

    [Header("Board")]
    [Tooltip("Degrees the rider leans into a turn per metre per second of sideways speed.")]
    [SerializeField] private float leanPerSpeed = 2.5f;
    [SerializeField] private float maxLean = 25f, maxTurn = 35f;

    [Header("Menu pages")]
    [Tooltip("Seconds the rider takes to turn from the camera to the track, and back. 0 is at once.")]
    public float faceSeconds = 0.7f;
    [Tooltip("Degrees the rider turns for it. The figure stands sideways on the board, so a quarter turn shows their face.")]
    [SerializeField] private float faceDegrees = 90f;

    // Figure measures in metres.
    public const float StandHeight = 0.76f;                      // hips above the feet
    private const float CrouchHeight = 0.36f;
    public const float FeetY = -0.83f;                            // feet below the figure's centre
    private const float LieDown = 0.62f;                          // how far the centre drops when lying

    /// <summary>Crouch and Hold 0 to 1; the rest in degrees. An arm hangs at 0, points sideways at 90 and up at 180.</summary>
    private struct Pose
    {
        public float Crouch, Lean, ArmFront, ArmBack, Reach;
        public float Elbow;      // how much more than usual the elbows are bent
        public float Twist;      // the upper body to the right of the board, or to the left below 0
        public float Side;       // the upper body toward the nose, or toward the tail below 0
        public float Hold;       // 1: the back hand is on the board, wherever the arm would be
        public Vector3 Board;    // how the board is turned under the rider. The feet stay on it
        public Vector3 BoardAt;  // and how far it is moved, in metres

        public Pose(float crouch, float lean, float armFront, float armBack, float reach = 0f)
        {
            Crouch = crouch;
            Lean = lean;
            ArmFront = armFront;
            ArmBack = armBack;
            Reach = reach; // both arms forward, toward the knees
            Elbow = Twist = Side = Hold = 0f;
            Board = BoardAt = Vector3.zero;
        }

        public static Pose Lerp(Pose a, Pose b, float t) => new Pose(Mathf.Lerp(a.Crouch, b.Crouch, t), Mathf.Lerp(a.Lean, b.Lean, t),
            Mathf.Lerp(a.ArmFront, b.ArmFront, t), Mathf.Lerp(a.ArmBack, b.ArmBack, t), Mathf.Lerp(a.Reach, b.Reach, t))
        {
            Elbow = Mathf.Lerp(a.Elbow, b.Elbow, t),
            Twist = Mathf.Lerp(a.Twist, b.Twist, t),
            Side = Mathf.Lerp(a.Side, b.Side, t),
            Hold = Mathf.Lerp(a.Hold, b.Hold, t),
            Board = Vector3.Lerp(a.Board, b.Board, t),
            BoardAt = Vector3.Lerp(a.BoardAt, b.BoardAt, t),
        };
    }

    private static readonly Pose Ride = new Pose(0.3f, 18f, 35f, 45f);
    private static readonly Pose Tuck = new Pose(0.85f, 50f, 20f, 25f, 25f); // against the wind, at full speed
    private static readonly Pose Float = new Pose(0.4f, 12f, 65f, 75f);
    // A tail grab: the nose shoots up, the back hand holds the edge behind the back foot, the other arm is up.
    private static readonly Pose Grab = new Pose(1f, 45f, 160f, 20f) { Side = -55f, Hold = 1f, Board = new Vector3(-48f, 0f, 0f), BoardAt = new Vector3(0f, 0.38f, 0.34f) };
    // A tight spin, here to the right: wound up against it, then upright with the arms at the chest and the shoulders ahead of the board, then open for the landing.
    private static readonly Pose WindUp = new Pose(0.55f, 20f, 70f, 70f, 10f) { Twist = -35f };
    private static readonly Pose Spin = new Pose(0.1f, 5f, 20f, 20f, 25f) { Twist = 45f, Elbow = 90f };
    private static readonly Pose Open = new Pose(0.35f, 10f, 95f, 95f);
    // A stretched flip: down to push off, then the whole body long with the arms out, then as after a spin.
    private static readonly Pose PushOff = new Pose(0.7f, 30f, 25f, 25f);
    private static readonly Pose Flip = new Pose(0f, -28f, 115f, 115f);
    private static readonly Pose Grind = new Pose(0.6f, 15f, 95f, 95f);      // low, arms out for balance
    private static readonly Pose Absorb = new Pose(0.9f, 35f, 70f, 70f);
    private static readonly Pose Cheer = new Pose(0.1f, 0f, 160f, 160f);
    private static readonly Pose Fall = new Pose(0.2f, -10f, 130f, 150f);

    // Shares of a trick: until its pose is reached, and from where the rider leaves it again, so that two in a row are two.
    private const float GrabReached = 0.35f, GrabLetsGo = 0.75f;
    private const float WoundUp = 0.15f, SpinFrom = 0.12f, SpinReached = 0.35f, SpinOpens = 0.7f;
    private const float PushedOff = 0.12f, FlipReached = 0.35f, FlipEnds = 0.75f;

    private enum Reaction { None, Cheer, Wobble, Fall }

    /// <summary>True on the landing page: the rider stands with their face to the camera instead of the track.</summary>
    public bool FacesCamera { get; set; } = true;

    /// <summary>The hips, with the torso and the arms below them: empty objects that this turns, for the skeleton to follow.</summary>
    public Transform Joints => hips;

    /// <summary>The board, turned and moved under the rider.</summary>
    public Transform Board { get; private set; }

    /// <summary>How much the back hand is on the board, 0 to 1.</summary>
    public float Hold => pose.Hold;

    /// <summary>How many degrees more than usual the elbows are bent.</summary>
    public float Elbow => pose.Elbow;

    /// <summary>How far the rider has turned: 0 is the track, 1 the camera.</summary>
    public float Facing => Mathf.SmoothStep(0f, 1f, facing);

    private Simulation shownRun;
    private bool hidden;            // blinking after a crash
    private Transform rider, body;
    private Pose pose, before;      // before: when the trick began
    private float shownProgress;    // of the running trick, 1 without one
    private Vector3 boardRest;
    private float lift;             // in the air a crouch pulls the board up instead of the hips down
    private Reaction reaction;
    private float reactionTime;
    private bool wasHit;
    private Vector3 tilt;           // of the whole rider, in degrees: nose down, turn right, lean left
    private float facing = 1f;      // 0: the track, 1: the camera
    private Vector3 lastPosition;
    private Quaternion shownTurn;   // body and figure together, as last drawn
    private Quaternion cutTurn;     // the turn a landing cut short

    private void Awake()
    {
        body = figure.parent;
        rider = body.parent;
        Board = figure.Find("Board");
        boardRest = Board.localPosition;
    }

    // LateUpdate: after GameRunner.Update has stepped the rules and turned the body.
    private void LateUpdate()
    {
        Simulation sim = runner.Sim;
        if (sim != shownRun)
        {
            shownRun = sim;
            reaction = Reaction.None;
            // Only the art test starts anywhere but on the ground, and there time may stand still, so nothing would ease into the pose.
            pose = sim.State == RiderState.Ground ? Ride : Target(sim);
            lift = sim.State == RiderState.Air ? 1f : 0f;
            shownProgress = 1f;
            wasHit = false;
            shownTurn = Quaternion.identity;
            tilt = new Vector3(-runner.JumpPitch, 0f, 0f);
            lastPosition = rider.position;
        }
        reactionTime += Time.deltaTime;
        foreach (GameEvent e in sim.Events) React(e);

        float follow = 1f - Mathf.Exp(-poseSpeed * Time.deltaTime);
        if (sim.CurrentTrick is Trick trick)
        {
            float progress = Mathf.Max(0f, (float)(sim.TrickProgress - runner.Behind / runner.Config.Def(trick).Duration)); // as drawn, like the body's turn
            if (progress < shownProgress) before = pose;
            shownProgress = progress;
            pose = During(trick, progress);
        }
        else
        {
            shownProgress = 1f;
            pose = Pose.Lerp(pose, Target(sim), follow);
        }
        lift = Mathf.Lerp(lift, sim.State == RiderState.Air ? 1f : 0f, follow);
        PlaceJoints();
        Turn();
        Tilt(sim);
        // On real time, because the game's own time stands still on the menu pages.
        facing = Mathf.MoveTowards(facing, FacesCamera ? 1f : 0f, faceSeconds > 0f ? Time.unscaledDeltaTime / faceSeconds : 1f);
        // The slope goes last, so the board follows it whichever way it points.
        rider.rotation = Quaternion.Euler(tilt.x, 0f, 0f) * Quaternion.Euler(0f, tilt.y, tilt.z) * Quaternion.Euler(0f, faceDegrees * Facing, 0f);

        if (sim.Invulnerable <= 0) wasHit = false;
        bool hide = wasHit && reaction != Reaction.Fall && sim.State == RiderState.Ground
            && Mathf.Repeat(reactionTime * blinksPerSecond, 1f) > 0.5f;
        if (hide == hidden) return;
        hidden = hide;
        foreach (Renderer part in figure.GetComponentsInChildren<Renderer>(true)) part.enabled = !hidden;
    }

    private void React(GameEvent e)
    {
        switch (e.Type)
        {
            case EventType.Launch:
            case EventType.Grind:
            case EventType.Pop: reaction = Reaction.None; return;
            case EventType.Land when e.Score > 0: reaction = Reaction.Cheer; break;
            case EventType.Sloppy: reaction = Reaction.Wobble; break;
            case EventType.Bail:
            case EventType.Crash: reaction = Reaction.Fall; wasHit = true; break;
            default: return;
        }
        reactionTime = 0f;
        cutTurn = shownTurn;
    }

    private Pose During(Trick trick, float progress)
    {
        Pose Toward(Pose a, Pose b, float from, float to) => Pose.Lerp(a, b, Mathf.SmoothStep(0f, 1f, (progress - from) / (to - from)));
        switch (trick)
        {
            case Trick.Grab: return Toward(Toward(before, Grab, 0f, GrabReached), Float, GrabLetsGo, 1f);
            case Trick.Flip: return Toward(Toward(Toward(before, PushOff, 0f, PushedOff), Flip, PushedOff, FlipReached), Open, FlipEnds, 1f);
        }
        Pose windUp = WindUp, spin = Spin;
        if (trick == Trick.SpinLeft)
        {
            windUp.Twist = -windUp.Twist;
            spin.Twist = -spin.Twist;
        }
        return Toward(Toward(Toward(before, windUp, 0f, WoundUp), spin, SpinFrom, SpinReached), Open, SpinOpens, 1f);
    }

    private Pose Target(Simulation sim)
    {
        if (sim.State == RiderState.Air) return Float;
        if (sim.State == RiderState.Grind) return Grind;
        return reaction switch
        {
            Reaction.Cheer when reactionTime < 0.12f => Absorb,
            Reaction.Cheer when reactionTime < cheerSeconds => Cheer,
            // the arms row in turn to catch the balance
            Reaction.Wobble when reactionTime < wobbleSeconds => new Pose(0.6f, 25f,
                100f + 50f * Mathf.Sin(reactionTime * 25f), 100f - 50f * Mathf.Sin(reactionTime * 25f)),
            Reaction.Fall => Fall,
            _ => Pose.Lerp(Ride, Tuck, speed.Rush * speed.strength.pose),
        };
    }

    private void PlaceJoints()
    {
        float height = Mathf.Lerp(StandHeight, CrouchHeight, pose.Crouch);
        hips.localPosition = new Vector3(0f, FeetY + height, 0f);
        torso.localRotation = Quaternion.Euler(0f, pose.Twist, 0f) * Quaternion.Euler(0f, 0f, pose.Side) * Quaternion.Euler(pose.Lean, 0f, 0f);
        armFront.localRotation = Quaternion.Euler(-pose.Reach, 0f, -pose.ArmFront);
        armBack.localRotation = Quaternion.Euler(-pose.Reach, 0f, pose.ArmBack);
        figure.localPosition = new Vector3(0f, (StandHeight - height) * lift, 0f);
        Board.localRotation = Quaternion.Euler(pose.Board);
        Board.localPosition = boardRest + pose.BoardAt;
    }

    /// <summary>Lays the board on the ramp or rail under it, points it along a jump, and turns it the way the rider is drawn moving.</summary>
    private void Tilt(Simulation sim)
    {
        float dt = Time.deltaTime;
        // While time stands still only the slope counts: the art test puts a held rider on a ramp.
        Vector3 speed = dt > 0f ? (rider.position - lastPosition) / dt : Vector3.zero;
        lastPosition = rider.position;

        bool falling = reaction == Reaction.Fall;
        float forward = Mathf.Max(speed.z, 5f); // a rider who hardly moves would spin on the spot
        Vector3 target = Vector3.zero;
        if (sim.Rail is TrackObject rail)
            target.x = -Mathf.Atan2(TrackView.RailTop(rail, rail.Z + rail.Length) - TrackView.RailTop(rail, rail.Z), (float)rail.Length) * Mathf.Rad2Deg;
        else target.x = -runner.JumpPitch;
        if (sim.State == RiderState.Ground && !falling)
        {
            target.y = Mathf.Clamp(Mathf.Atan2(speed.x, forward) * Mathf.Rad2Deg, -maxTurn, maxTurn);
            target.z = Mathf.Clamp(-speed.x * leanPerSpeed, -maxLean, maxLean);
        }
        // The nose follows a ramp exactly, or the board would cut into it. The same goes for the snow at a landing.
        tilt.x = Mathf.Min(-runner.BoardPitch, Mathf.Lerp(tilt.x, target.x, 1f - Mathf.Exp(-(sim.Rail != null ? 40f : 30f) * dt)));
        float turn = 1f - Mathf.Exp(-12f * dt); // slow enough to swallow the finger's jitter
        tilt.y = Mathf.Lerp(tilt.y, target.y, turn);
        tilt.z = Mathf.Lerp(tilt.z, target.z, turn);
    }

    /// <summary>Turns the whole figure for a fall or a wobble, starting from wherever the cut trick left it.</summary>
    private void Turn()
    {
        float length = reaction == Reaction.Fall ? fallSeconds : wobbleSeconds;
        bool over = shownRun.State == RiderState.Over;
        if (reaction == Reaction.Fall || reaction == Reaction.Wobble)
        {
            float t = Mathf.Clamp01(reactionTime / length);
            Quaternion turn;
            if (reaction == Reaction.Fall)
            {
                // onto the back, where the camera sees the rider and not only the board; stay down, get up; after the last heart it stays down
                float down = Mathf.SmoothStep(0f, 1f, t / 0.25f);
                float up = over ? 0f : Mathf.SmoothStep(0f, 1f, (t - 0.65f) / 0.35f);
                turn = Quaternion.Slerp(cutTurn, Quaternion.Euler(-80f, 0f, 0f), down);
                turn = Quaternion.Slerp(turn, Quaternion.identity, up);
                figure.localPosition += Vector3.down * (LieDown * (down - up));
            }
            else
            {
                turn = Quaternion.Slerp(cutTurn, Quaternion.identity, Mathf.SmoothStep(0f, 1f, t / 0.35f));
                turn = Quaternion.Euler(0f, 0f, 22f * Mathf.Sin(t * 4f * Mathf.PI) * (1f - t)) * turn;
            }
            // The body may still be between two poses, so take its part out.
            figure.localRotation = Quaternion.Inverse(body.localRotation) * turn;
            if (t >= 1f && !over) reaction = Reaction.None;
        }
        else figure.localRotation = Quaternion.identity;
        shownTurn = body.localRotation * figure.localRotation;
    }
}
