using System.Text.Json;
using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>
/// Replays reference/golden/jump-cases.json, which reference/golden/generate.js recorded from the prototype.
/// The loop in <see cref="Run"/> mirrors the loop in that script.
/// </summary>
public class GoldenJumpTests
{
    private static readonly Dictionary<string, Trick> Ids = new()
    {
        ["grab"] = Trick.Grab, ["spinL"] = Trick.SpinLeft, ["spinR"] = Trick.SpinRight, ["flip"] = Trick.Flip,
    };

    public static IEnumerable<TestCaseData> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "jump-cases.json")));
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray().ToList())
        {
            var tricks = c.GetProperty("tricks").EnumerateArray().Select(t => t.GetString()!).ToArray();
            double delay = c.GetProperty("delay").GetDouble();
            yield return new TestCaseData(tricks, delay, c.GetProperty("air").GetDouble(), c.GetProperty("outcome").GetString(),
                    c.GetProperty("banked").GetInt32(), c.GetProperty("hearts").GetInt32(), c.GetProperty("multAfter").GetInt32(),
                    c.GetProperty("tricksCompleted").GetInt32())
                .SetName($"Jump({string.Join("+", tricks)}, delay {delay})");
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void Jump_matches_the_prototype(string[] tricks, double delay, double air, string outcome, int banked, int hearts, int multAfter, int tricksCompleted)
    {
        // The prototype's first row: a medium ramp in the middle of the slope with exactly its base airtime.
        var sim = new Simulation(new GameConfig(), new FixedTrack(new TrackObject(ObjectType.Ramp, x: 0, z: 30, half: 0.19, air: 1.4)));
        var events = new List<GameEvent>();
        bool queued = false;
        double airTime = 0;

        for (int i = 0; i < 120 * 20; i++)
        {
            sim.Step(0);
            if (sim.State == RiderState.Air && !queued && (airTime += Simulation.FixedStepSeconds) >= delay)
            {
                foreach (var t in tricks) sim.QueueTrick(Ids[t]);
                queued = true;
            }
            events.AddRange(sim.Events);
            sim.Events.Clear();
            if (queued && sim.State != RiderState.Air) break;
        }

        var last = events[^1];
        Math.Round(events.Single(e => e.Type == EventType.Launch).Air, 4).Should().Be(air);
        last.Type.ToString().ToLowerInvariant().Should().Be(outcome);
        last.Score.Should().Be(banked);
        sim.Hearts.Should().Be(hearts);
        sim.Multiplier.Should().Be(multAfter);
        events.Count(e => e.Type == EventType.Trick).Should().Be(tricksCompleted);
    }
}
