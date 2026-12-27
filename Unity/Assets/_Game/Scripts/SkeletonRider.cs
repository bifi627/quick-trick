using System.Linq;
using UnityEngine;

/// <summary>
/// Puts a figure with a skeleton into the poses of <see cref="RiderView"/>, which turns four joints: hips, torso and two arms. The bones follow them.
/// The feet stand in the bindings, wherever the board is, and the knees bend to fit. In a fall they are off it. A hand that holds the board does the same with the elbow. So the figure may have any size and proportions.
/// Sits on a parent of the model, under the figure of the rider: turned like the joints, at the height of the board's underside.
/// </summary>
[DefaultExecutionOrder(10)] // after RiderView has turned the joints
public sealed class SkeletonRider : MonoBehaviour
{
    [Tooltip("Degrees the elbows are bent. A pose can add to it.")]
    [SerializeField] private float elbow = 25f;
    [Tooltip("Degrees the head turns from the side of the board to the way the rider goes. Not on the landing page.")]
    [SerializeField] private float headTurn = 60f;
    [Tooltip("How much deeper than the joints the figure crouches. The hand has to reach the board in a grab.")]
    [SerializeField] private float deeper = 1.35f;
    [Tooltip("Metres the hips move back on the way from standing to the board, to stay in balance.")]
    [SerializeField] private float sitBack = 0.168f;

    // art/props.py, snowboard: where the bindings are, and how high the foot stands in them.
    private const float Binding = 0.24f, BindingHeight = 0.075f;

    /// <summary>Where the back hand holds the board: the edge on the side of the toes, behind the back foot.</summary>
    public static readonly Vector3 HoldAt = new Vector3(0.16f, 0.04f, -0.34f);

    /// <summary>A bone, and how it is turned when the limb hangs down or the back is straight, seen from the figure.</summary>
    private readonly struct Bone
    {
        public readonly Transform At;
        private readonly Quaternion rest;

        public Bone(Transform at, Quaternion rest)
        {
            At = at;
            this.rest = rest;
        }

        public void Turn(Quaternion to) => At.rotation = to * rest;
    }

    private sealed class Leg
    {
        public Bone Thigh, Shin, Foot;
        public Vector3 Hip;   // from the hips bone to the top of the thigh
        public Vector3 Ankle; // where it stays, from the board's origin
        public float ThighLength, ShinLength;
    }

    private RiderView rider;
    private Transform joints, torso, armFront, armBack;
    private Transform[] bones;
    private Bone hips, neck, head, upperFront, lowerFront, upperBack, lowerBack;
    private Bone[] back;
    private float upperLength, lowerLength; // of the back arm, down to the palm
    private Leg front, rear;

    // Nothing has turned the bones yet, so they still are as the model was made: upright, arms to the sides.
    private void Awake()
    {
        rider = GetComponentInParent<RiderView>();
        joints = rider.Joints;
        torso = joints.Find("Torso");
        armFront = torso.Find("ArmFront");
        armBack = torso.Find("ArmBack");
        bones = GetComponentsInChildren<Transform>();
        hips = AsMade("Hips");
        back = new[] { AsMade("Spine"), AsMade("Chest"), AsMade("UpperChest") };
        neck = AsMade("Neck");
        head = AsMade("Head");
        upperFront = Hanging("LeftArm", "LeftForeArm"); // the left side is in front
        lowerFront = Hanging("LeftForeArm", "LeftHand");
        upperBack = Hanging("RightArm", "RightForeArm");
        lowerBack = Hanging("RightForeArm", "RightHand");
        upperLength = Vector3.Distance(upperBack.At.position, lowerBack.At.position);
        lowerLength = Vector3.Distance(lowerBack.At.position, Find("RightHandIndex1").position);
        front = MakeLeg("Left", -Binding);
        rear = MakeLeg("Right", Binding);
    }

    private Transform Find(string bone) => bones.First(one => one.name == bone);
    private Vector3 Seen(Vector3 world) => Quaternion.Inverse(transform.rotation) * world;
    private Bone AsMade(string bone) => new Bone(Find(bone), Quaternion.Inverse(transform.rotation) * Find(bone).rotation);

    private Bone Hanging(string bone, string next)
    {
        Transform at = Find(bone);
        Quaternion down = Quaternion.FromToRotation(Seen(Find(next).position - at.position), Vector3.down);
        return new Bone(at, down * Quaternion.Inverse(transform.rotation) * at.rotation);
    }

    private Leg MakeLeg(string side, float along)
    {
        Vector3 hip = Find(side + "UpLeg").position, knee = Find(side + "Leg").position, ankle = Find(side + "Foot").position;
        float toHeel = Seen(ankle - Find(side + "Toes_end").position).z / 2f; // the middle of the foot is the middle of the board
        return new Leg
        {
            Thigh = Hanging(side + "UpLeg", side + "Leg"),
            Shin = Hanging(side + "Leg", side + "Foot"),
            Foot = AsMade(side + "Foot"),
            Hip = Seen(hip - hips.At.position),
            Ankle = new Vector3(along, BindingHeight + Seen(ankle - transform.position).y, toHeel),
            ThighLength = Vector3.Distance(hip, knee),
            ShinLength = Vector3.Distance(knee, ankle),
        };
    }

    private void LateUpdate()
    {
        Quaternion turn = transform.rotation;
        Quaternion Leaning(float share) => turn * Quaternion.Slerp(Quaternion.identity, torso.localRotation, share);

        // As far down as the joints are, as a share of what the leg can do.
        float up = 1f - (1f - (joints.localPosition.y - RiderView.FeetY) / RiderView.StandHeight) * deeper;
        Vector3 wide = front.Ankle - front.Hip;
        float length = (front.ThighLength + front.ShinLength) * 0.98f; // never quite straight
        float reach = Mathf.Sqrt(length * length - wide.x * wide.x);
        hips.At.position = transform.position + turn * new Vector3(0f, front.Ankle.y + reach * up - front.Hip.y, -sitBack * (1f - up));

        // The back bends a bit in every joint, and the head stays up.
        hips.Turn(Leaning(0.25f));
        for (int i = 0; i < back.Length; i++) back[i].Turn(Leaning(0.5f + 0.25f * i));
        float look = -headTurn * (1f - rider.Facing); // on the landing page straight ahead, into the camera
        neck.Turn(Leaning(0.7f) * Quaternion.Euler(0f, look / 2f, 0f));
        head.Turn(Leaning(0.3f) * Quaternion.Euler(0f, look, 0f));

        Quaternion bent = Quaternion.Euler(-elbow - rider.Elbow, 0f, 0f);
        upperFront.Turn(armFront.rotation);
        lowerFront.Turn(armFront.rotation * bent);
        upperBack.Turn(armBack.rotation);
        lowerBack.Turn(armBack.rotation * bent);
        if (rider.Hold > 0f) HoldBoard(bent, rider.Hold);
        Place(front);
        Place(rear);
    }

    /// <summary>Two bones between two fixed ends: how many degrees the first one turns away from the straight way, so that the second one arrives.</summary>
    private static float Bend(float far, float first, float second)
    {
        far = Mathf.Min(far, first + second);
        return Mathf.Acos(Mathf.Clamp((far * far + first * first - second * second) / (2f * far * first), -1f, 1f)) * Mathf.Rad2Deg;
    }

    /// <summary>The back hand on the board, with the elbow to the side of the back. A share below 1 is on the way there from where the arm is.</summary>
    private void HoldBoard(Quaternion bent, float share)
    {
        Vector3 way = Seen(rider.Board.TransformPoint(HoldAt) - upperBack.At.position);
        Vector3 elbowAt = Quaternion.AngleAxis(Bend(way.magnitude, upperLength, lowerLength), Vector3.Cross(way, Vector3.back)) * way.normalized * upperLength;
        upperBack.Turn(Quaternion.Slerp(armBack.rotation, transform.rotation * Quaternion.FromToRotation(Vector3.down, elbowAt), share));
        lowerBack.Turn(Quaternion.Slerp(armBack.rotation * bent, transform.rotation * Quaternion.FromToRotation(Vector3.down, way - elbowAt), share));
    }

    /// <summary>The foot into its binding. The knee goes forward by what is left over.</summary>
    private void Place(Leg leg)
    {
        // The figure stands sideways on the board, a quarter turn from its nose.
        Quaternion foot = Quaternion.Inverse(transform.rotation) * rider.Feet.rotation * Quaternion.Euler(0f, 90f, 0f);
        Vector3 ankle = Seen(rider.Feet.position - transform.position) + foot * (leg.Ankle + (leg == front ? rider.Step : -rider.Step));
        Vector3 hip = Seen(leg.Thigh.At.position - transform.position), way = ankle - hip;
        float bend = Bend(way.magnitude, leg.ThighLength, leg.ShinLength);
        Quaternion along = Quaternion.FromToRotation(Vector3.down, way);
        Quaternion thigh = along * Quaternion.Euler(-bend, 0f, 0f);
        Vector3 knee = hip + thigh * Vector3.down * leg.ThighLength;
        leg.Thigh.Turn(transform.rotation * thigh);
        leg.Shin.Turn(transform.rotation * Quaternion.FromToRotation(Vector3.down, ankle - knee));
        leg.Foot.Turn(transform.rotation * foot);
    }
}
