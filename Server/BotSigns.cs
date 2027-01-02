using Game.Core;

namespace Server;

/// <summary>
/// Looks for signs that a program made a run's inputs, not a person. Only for the report of tools/bot-signs.cs: nothing is refused or taken off the board because of it.
/// The limits come from the real runs of docs/server.md, "Looking for runs a bot has played", which also says which signs did not work.
/// </summary>
public static class BotSigns
{
    /// <summary>The app spreads what a finger moved over the steps of one frame, 0.1 s at most (MaxFrameSeconds in GameRunner). So steering can go on that long after the finger went up.</summary>
    public const int FrameSteps = 12;
    /// <summary>Steering at one speed for this many steps, 0.25 s. People: 19 at most.</summary>
    public const int EvenSteps = 30;
    private const int SlowSteering = 60; // units per step, 0.9 half-widths per second. Slower is even for a person too: it is one pixel per step on a screen 360 pixels wide
    /// <summary>A run needs this many reactions before their timing says something.</summary>
    public const int FewestReactions = 10;
    private const double SameReactions = 0.6; // share of them that took equally many steps. People: 0.27 at most

    /// <summary>What was found, for the Owner to read. Empty for most runs.</summary>
    /// <exception cref="NotSupportedException">The run was made with other rules.</exception>
    public static List<string> Of(Replay replay)
    {
        if (replay.Setup.RulesVersion != GameConfig.RulesVersion) throw new NotSupportedException($"The replay has rules version {replay.Setup.RulesVersion}, this is {GameConfig.RulesVersion}.");
        var config = replay.Setup.CreateConfig();
        var sim = new Simulation(config, replay.Setup.CreateTrack(config), replay.Setup.CreateRules());
        var steering = new HashSet<int>(); // the fingers in the steering zone
        var ends = SwipeEnds(replay.Inputs);
        var swipes = new Dictionary<int, int>(); // the swipes that have not made their trick, by finger, and the step they end
        var reactions = new List<int>(); // steps from a take-off without a swipe under way to the next swipe
        int? tookOff = null;
        int next = 0, lastFinger = -FrameSteps - 1, steered = 0, noFinger = 0, tricks = 0, noSwipe = 0, even = 0, longest = 0;
        long before = 0;
        for (int step = 0; step < replay.Steering.Count; step++)
        {
            for (; next < replay.Inputs.Count && replay.Inputs[next] is var input && input.Step == step; next++)
            {
                switch (input.Kind)
                {
                    case InputKind.FingerDown when input.Steers: steering.Add(input.Finger); break;
                    case InputKind.FingerUp when input.Steers: if (steering.Remove(input.Finger)) lastFinger = step - 1; break;
                    case InputKind.FingerDown or InputKind.FingerUp: break;
                    case InputKind.SwipeStart:
                        swipes[input.Finger] = ends[next];
                        if (tookOff is { } since) reactions.Add(step - since);
                        tookOff = null;
                        break;
                    default:
                        // A swipe made on the snow asks again in every frame until the take-off. Only the one that the rules take is a trick.
                        if (!sim.QueueTrick((Trick)input.Kind)) break;
                        tricks++;
                        // Which finger made it is not in the replay. Taking the swipe that ends first leaves the most for later tricks, so only what no finger can have made counts.
                        // One that ends in this step can have: the app notes that a finger went up before the trick it made in the same frame.
                        var able = swipes.Where(s => s.Value >= step).ToList();
                        if (able.Count == 0) noSwipe++;
                        else swipes.Remove(able.MinBy(s => s.Value).Key);
                        break;
                }
            }

            long units = replay.Steering[step]; // the file can hold int.MinValue, which has no Math.Abs
            if (steering.Count > 0) lastFinger = step;
            if (units != 0)
            {
                steered++;
                if (step - lastFinger > FrameSteps) noFinger++;
            }
            even = Math.Abs(units) < SlowSteering ? 0 : even > 0 && Math.Abs(units - before) <= 1 ? even + 1 : 1;
            longest = Math.Max(longest, even);
            before = units;

            sim.Step(units * Replay.SteerUnit);
            foreach (var e in sim.Events)
            {
                if (e.Type == EventType.Launch) tookOff = swipes.Values.Any(end => end > step) ? null : step + 1;
                else if (e.Type is EventType.Land or EventType.Bail) tookOff = null;
            }
            sim.Events.Clear();
        }

        var signs = new List<string>();
        if (noFinger > 0) signs.Add($"steers without a finger in {noFinger} of {steered} steps");
        if (noSwipe > 0) signs.Add($"{noSwipe} of {tricks} tricks without a swipe");
        if (longest >= EvenSteps) signs.Add(FormattableString.Invariant($"steers at one speed for {longest * Simulation.FixedStepSeconds:0.00} s"));
        int same = reactions.Count == 0 ? 0 : reactions.GroupBy(r => r).Max(g => g.Count());
        if (reactions.Count >= FewestReactions && same >= SameReactions * reactions.Count) signs.Add($"{same} of {reactions.Count} reactions equally fast");
        return signs;
    }

    /// <summary>For each swipe start, by its place in the list: the step in which its finger goes up. Never, if it stays down to the end.</summary>
    private static int[] SwipeEnds(List<ReplayInput> inputs)
    {
        var ends = new int[inputs.Count];
        var up = Enumerable.Repeat(int.MaxValue, 16).ToArray(); // by finger
        for (int i = inputs.Count - 1; i >= 0; i--)
        {
            if (inputs[i].Steers) continue;
            if (inputs[i].Kind is InputKind.FingerUp or InputKind.FingerDown) up[inputs[i].Finger] = inputs[i].Step; // down: the finger is another one from here on
            else if (inputs[i].Kind == InputKind.SwipeStart) ends[i] = up[inputs[i].Finger];
        }
        return ends;
    }
}
