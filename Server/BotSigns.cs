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
    private const int SlowSteering = 20; // units per step, 0.3 half-widths per second: a slow finger is even because of the rounding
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
        var swipes = new Dictionary<int, int?>(); // the swipes that have not made their trick, by finger, and the step their finger went up
        var reactions = new List<int>(); // steps from a take-off without a swipe under way to the next swipe
        int? tookOff = null;
        int next = 0, lastFinger = -FrameSteps, steered = 0, noFinger = 0, tricks = 0, noSwipe = 0, even = 0, longest = 0, before = 0;
        for (int step = 0; step < replay.Steering.Count; step++)
        {
            for (; next < replay.Inputs.Count && replay.Inputs[next] is var input && input.Step == step; next++)
            {
                switch (input.Kind)
                {
                    case InputKind.FingerDown when input.Steers: steering.Add(input.Finger); break;
                    case InputKind.FingerUp when input.Steers: if (steering.Remove(input.Finger)) lastFinger = step - 1; break;
                    case InputKind.FingerDown: swipes.Remove(input.Finger); break;
                    case InputKind.FingerUp: if (swipes.ContainsKey(input.Finger)) swipes[input.Finger] = step; break;
                    case InputKind.SwipeStart:
                        swipes[input.Finger] = null;
                        if (tookOff is { } since) reactions.Add(step - since);
                        tookOff = null;
                        break;
                    default:
                        // A swipe made on the snow asks again in every frame until the take-off. Only the one that the rules take is a trick.
                        if (!sim.QueueTrick((Trick)input.Kind)) break;
                        tricks++;
                        // The app notes that a finger went up before the trick it made in the same frame.
                        int[] able = [.. swipes.Where(s => s.Value is null || s.Value == step).Select(s => s.Key)];
                        if (able.Length == 0) noSwipe++;
                        else swipes.Remove(able[0]);
                        break;
                }
            }

            int units = replay.Steering[step];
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
                if (e.Type == EventType.Launch) tookOff = swipes.Values.Any(up => up is null) ? null : step + 1;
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
}
