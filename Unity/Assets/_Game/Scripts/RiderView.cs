using Game.Core;
using UnityEngine;
using EventType = Game.Core.EventType;

/// <summary>
/// Poses the rider figure: one clear shape per trick, and a reaction to each landing and hit.
/// A trick's pose follows the trick's progress and not the clock, so it fits whatever duration the rules give the trick.
/// <see cref="GameRunner"/> places the rider and turns the body through the trick; this turns a few joints, which the skeleton follows
/// (<see cref="SkeletonRider"/>), and carries the turn on when a landing cuts a trick short. In a fall the rider comes off the board and jumps back on it. It also tilts the whole rider with the ground and into turns.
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
    [SerializeField] private float surfSeconds = 0.75f;
    [SerializeField] private float wobbleSeconds = 0.7f;
    [SerializeField] private float fallSeconds = 1f;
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
    private const float LieDown = 0.66f;                          // how far the centre drops when lying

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
        public float Together;   // metres each foot is off its binding toward the other one. This and Kick are for a rider off the board
        public float Kick;       // metres the front foot is to the side of the toes, and the back foot to the heels

        public Pose(float crouch, float lean, float armFront, float armBack, float reach = 0f)
        {
            Crouch = crouch;
            Lean = lean;
            ArmFront = armFront;
            ArmBack = armBack;
            Reach = reach; // both arms forward, toward the knees
            Elbow = Twist = Side = Hold = Together = Kick = 0f;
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
            Together = Mathf.Lerp(a.Together, b.Together, t),
            Kick = Mathf.Lerp(a.Kick, b.Kick, t),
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
    private static readonly Pose Absorb = new Pose(1f, 32f, 60f, 60f);
    private static readonly Pose Surf = new Pose(0.55f, 18f, 95f, 95f) { Twist = 30f }; // a clean landing: stays low, arms out
    // A fall: on the belly after a bail, on the back after a crash. Then the feet under the body, up, and down on the board with the knees pulled up.
    private static readonly Pose Belly = new Pose(0f, -14f, 165f, 165f) { Together = 0.06f, BoardAt = new Vector3(-0.12f, 0f, 0f) };
    private static readonly Pose Back = new Pose(0.35f, -12f, 120f, 140f) { BoardAt = new Vector3(0.3f, 0.1f, 0f) };
    private static readonly Pose Squat = new Pose(1f, 45f, 30f, 30f, -30f) { Together = 0.1f };
    private static readonly Pose JumpOff = new Pose(0f, 0f, 150f, 150f) { Together = 0.1f };
    private static readonly Pose JumpOn = new Pose(0.75f, 25f, 110f, 110f);

    // Shares of a trick: until its pose is reached, and from where the rider leaves it again, so that two in a row are two.
    private const float GrabReached = 0.35f, GrabLetsGo = 0.75f;
    private const float WoundUp = 0.15f, SpinFrom = 0.12f, SpinReached = 0.35f, SpinOpens = 0.7f;
    private const float PushedOff = 0.12f, FlipReached = 0.35f, FlipEnds = 0.75f;
    // Shares of a fall: down in the snow, back on the feet, in the air, turned sideways again, and on the board.
    private const float Down = 0.2f, GetsUp = 0.42f, OnFeet = 0.6f, JumpsUp = 0.64f, Turned = 0.84f, OnBoard = 0.88f;

    private enum Reaction { None, Surf, Wobble, Bail, Crash }

    /// <summary>True on the landing page: the rider stands with their face to the camera instead of the track.</summary>
    public bool FacesCamera { get; set; } = true;

    /// <summary>The hips, with the torso and the arms below them: empty objects that this turns, for the skeleton to follow.</summary>
    public Transform Joints => hips;

    /// <summary>The board, turned and moved under the rider. In a fall it goes its own way.</summary>
    public Transform Board { get; private set; }

    /// <summary>Where the feet stand: as if this were the board. It is where the board is, except in a fall.</summary>
    public Transform Feet { get; private set; }

    /// <summary>Metres the front foot is out of its binding: to the tail, up, and to the toes. The back foot is as far to the other side.</summary>
    public Vector3 Step => new Vector3(pose.Together, 0f, pose.Kick);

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
    private Vector3 shownBoardAt, cutBoardAt; // the same for the board, seen from the rider
    private Quaternion shownBoardTurn, cutBoardTurn;
    private float loose;            // how much the board is on its own way: 1 in a fall, 0 under the feet
    private float drop;             // metres the figure is down in the snow, or up in the jump back onto the board

    private void Awake()
    {
        body = figure.parent;
        rider = body.parent;
        Board = figure.Find("Board");
        boardRest = Board.localPosition;
        Feet = new GameObject("Feet").transform;
        Feet.SetParent(figure, false);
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
            loose = drop = 0f;
            figure.localRotation = Quaternion.identity;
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
        Turn(follow);
        Tilt(sim);
        // On real time, because the game's own time stands still on the menu pages.
        facing = Mathf.MoveTowards(facing, FacesCamera ? 1f : 0f, faceSeconds > 0f ? Time.unscaledDeltaTime / faceSeconds : 1f);
        // The slope goes last, so the board follows it whichever way it points.
        rider.rotation = Quaternion.Euler(tilt.x, 0f, 0f) * Quaternion.Euler(0f, tilt.y, tilt.z) * Quaternion.Euler(0f, faceDegrees * Facing, 0f);
        StayOutOfTheSnow(sim);
        PlaceBoard();
        shownBoardAt = rider.InverseTransformPoint(Board.position);
        shownBoardTurn = Quaternion.Inverse(rider.rotation) * Board.rotation;

        if (sim.Invulnerable <= 0) wasHit = false;
        bool hide = wasHit && !Falling && sim.State == RiderState.Ground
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
            case EventType.Land when e.Score > 0: reaction = Reaction.Surf; break;
            case EventType.Sloppy: reaction = Reaction.Wobble; break;
            case EventType.Bail: reaction = Reaction.Bail; wasHit = true; break;
            case EventType.Crash: reaction = Reaction.Crash; wasHit = true; break;
            default: return;
        }
        reactionTime = 0f;
        cutTurn = shownTurn;
        cutBoardAt = shownBoardAt;
        cutBoardTurn = shownBoardTurn;
    }

    private bool Falling => reaction == Reaction.Bail || reaction == Reaction.Crash;
    private bool StaysDown => shownRun.State == RiderState.Over && shownRun.Hearts <= 0; // not when a quest ends in a fall

    /// <summary>0 before the first of two moments and 1 after the second, with a soft start and end.</summary>
    private static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, (t - from) / (to - from));

    private Pose During(Trick trick, float progress)
    {
        Pose Toward(Pose a, Pose b, float from, float to) => Pose.Lerp(a, b, Ease(progress, from, to));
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
            Reaction.Surf when reactionTime < 0.15f => Absorb,
            Reaction.Surf when reactionTime < surfSeconds => Surf,
            // the arms row in turn to catch the balance
            Reaction.Wobble => new Pose(0.65f, 5f, 100f + 75f * Mathf.Sin(reactionTime * 22f), 100f + 75f * Mathf.Sin(reactionTime * 22f + 2f))
                { Side = 18f * Mathf.Sin(reactionTime * 14f) },
            Reaction.Bail or Reaction.Crash => InFall(reactionTime / fallSeconds),
            _ => Pose.Lerp(Ride, Tuck, speed.Rush * speed.strength.pose),
        };
    }

    private Pose InFall(float t)
    {
        if (t < 0.45f || StaysDown)
        {
            Pose lie = reaction == Reaction.Bail ? Belly : Back;
            lie.Kick = 0.12f * Mathf.Sin(reactionTime * 21f) * (1f - Ease(t, 0.3f, 0.6f));
            return lie;
        }
        return t < 0.62f ? Squat : t < 0.7f ? JumpOff : t < 0.9f ? JumpOn : Absorb;
    }

    private void PlaceJoints()
    {
        float height = Mathf.Lerp(StandHeight, CrouchHeight, pose.Crouch);
        hips.localPosition = new Vector3(0f, FeetY + height, 0f);
        torso.localRotation = Quaternion.Euler(0f, pose.Twist, 0f) * Quaternion.Euler(0f, 0f, pose.Side) * Quaternion.Euler(pose.Lean, 0f, 0f);
        armFront.localRotation = Quaternion.Euler(-pose.Reach, 0f, -pose.ArmFront);
        armBack.localRotation = Quaternion.Euler(-pose.Reach, 0f, pose.ArmBack);
        figure.localPosition = new Vector3(0f, (StandHeight - height) * lift, 0f);
        Feet.localRotation = Quaternion.Euler(pose.Board);
        Feet.localPosition = boardRest + pose.BoardAt;
    }

    /// <summary>Lays the board on the ramp or rail under it, points it along a jump, and turns it the way the rider is drawn moving.</summary>
    private void Tilt(Simulation sim)
    {
        float dt = Time.deltaTime;
        // While time stands still only the slope counts: the art test puts a held rider on a ramp.
        Vector3 speed = dt > 0f ? (rider.position - lastPosition) / dt : Vector3.zero;
        lastPosition = rider.position;

        float forward = Mathf.Max(speed.z, 5f); // a rider who hardly moves would spin on the spot
        Vector3 target = Vector3.zero;
        if (sim.Rail is TrackObject rail)
            target.x = -Mathf.Atan2(TrackView.RailTop(rail, rail.Z + rail.Length) - TrackView.RailTop(rail, rail.Z), (float)rail.Length) * Mathf.Rad2Deg;
        else target.x = -runner.JumpPitch;
        if (sim.State == RiderState.Ground && !Falling)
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
    private void Turn(float follow)
    {
        if (reaction == Reaction.Wobble || Falling)
        {
            float t = Mathf.Clamp01(reactionTime / (Falling ? fallSeconds : wobbleSeconds));
            Quaternion turn;
            if (Falling)
            {
                // Down with the chest to the front, up onto the feet, and sideways again in the jump. After the last heart the rider stays down.
                Quaternion ahead = Quaternion.Euler(0f, -90f, 0f);
                float down = Ease(t, 0f, Down), up = StaysDown ? 0f : Ease(t, GetsUp, OnFeet), around = StaysDown ? 0f : Ease(t, JumpsUp, Turned);
                turn = Quaternion.Slerp(cutTurn, Quaternion.Euler(reaction == Reaction.Bail ? 84f : -82f, 0f, 0f) * ahead, down);
                turn = Quaternion.Slerp(Quaternion.Slerp(turn, ahead, up), Quaternion.identity, around);
                float jump = StaysDown ? 0f : 0.6f * Mathf.Sin(Mathf.InverseLerp(JumpsUp, OnBoard, t) * Mathf.PI);
                drop = LieDown * (down - up) - jump;
            }
            else
            {
                // The nose comes up, and the board rocks from side to side.
                turn = Quaternion.Slerp(cutTurn, Quaternion.identity, Ease(t, 0f, 0.35f));
                turn = Quaternion.Euler(-26f * Mathf.Sin(Mathf.Clamp01(t / 0.65f) * Mathf.PI), 0f, 14f * Mathf.Sin(t * 5f * Mathf.PI) * (1f - t)) * turn;
            }
            // The body may still be between two poses, so take its part out.
            figure.localRotation = Quaternion.Inverse(body.localRotation) * turn;
            if (t >= 1f && !StaysDown) reaction = Reaction.None;
        }
        else
        {
            // Nothing is left here, unless a ramp came in the middle of a fall.
            figure.localRotation = Quaternion.Slerp(figure.localRotation, Quaternion.identity, follow);
            drop = Mathf.Lerp(drop, 0f, follow);
        }
        figure.localPosition += Vector3.down * drop;
        shownTurn = body.localRotation * figure.localRotation;
    }

    /// <summary>Lifts the figure when a turn would put an end of the board or the head into the snow.</summary>
    private void StayOutOfTheSnow(Simulation sim)
    {
        float lowest = 0f;
        void See(Transform part, float x, float y, float z)
        {
            Vector3 at = part.TransformPoint(x, y, z);
            // In the air the snow is at 0. Otherwise the rider is on the ground, a ramp or a rail, tilted like it.
            lowest = Mathf.Min(lowest, sim.State == RiderState.Air ? at.y : rider.InverseTransformPoint(at).y);
        }
        See(torso, 0f, 0.85f, 0f);
        if (!Falling)
            for (int end = -1; end <= 1; end += 2)
            {
                See(Feet, 0f, 0.07f, 0.72f * end); // the tips are bent up
                See(Feet, 0.15f, 0f, 0.5f * end);
                See(Feet, -0.15f, 0f, 0.5f * end);
            }
        figure.position -= rider.up * lowest;
    }

    /// <summary>
    /// The board under the feet. In a fall it flies up, turns once over the snow and comes back in time for the jump: from ahead after a bail,
    /// and from beside the rider after a crash, where something is in the way ahead. After the last heart it stays there.
    /// </summary>
    private void PlaceBoard()
    {
        if (Falling)
        {
            float t = reactionTime / fallSeconds, away = 1f - Mathf.Clamp01(t / 0.5f), back = StaysDown ? 0f : Ease(t, 0.45f, Turned);
            Vector3 at = Vector3.Lerp(cutBoardAt, reaction == Reaction.Bail ? new Vector3(0.45f, 0f, 1.7f) : new Vector3(0.8f, 0f, -0.2f), 1f - away * away);
            at.y = Mathf.Max(0f, cutBoardAt.y) * (1f - Ease(t, 0f, 0.3f)) + 0.45f * Mathf.Sin(Mathf.Clamp01(t / 0.34f) * Mathf.PI);
            Quaternion turn = Quaternion.Euler(0f, 360f * Ease(t, 0f, 0.75f), 0f) * Quaternion.Slerp(cutBoardTurn, Quaternion.identity, Ease(t, 0f, 0.3f));
            Board.SetPositionAndRotation(rider.TransformPoint(Vector3.Lerp(at, Vector3.zero, back)), rider.rotation * turn);
            loose = StaysDown ? 1f : 1f - Ease(t, Turned, 0.9f);
        }
        else loose = Mathf.MoveTowards(loose, 0f, Time.deltaTime / 0.12f); // a ramp came in the middle of a fall
        Board.SetLocalPositionAndRotation(Vector3.Lerp(Feet.localPosition, Board.localPosition, loose), Quaternion.Slerp(Feet.localRotation, Board.localRotation, loose));
    }
}
