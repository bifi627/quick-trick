using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>Replays (docs/architecture.md, "Replays"), and the committed ones that guard <see cref="GameConfig.RulesVersion"/>.</summary>
public class ReplayTests
{
    /// <summary>
    /// A simulated thumb: steers around obstacles toward ramps, rails and coins, swipes tricks that mostly fit.
    /// Good enough to get a kilometre or two down the slope; it says nothing about balance.
    /// </summary>
    internal static (Simulation sim, RunRecord record, Replay replay) PlayBot(RunSetup setup, RunRules? rules = null)
    {
        GameConfig config = setup.CreateConfig();
        var sim = new Simulation(config, setup.CreateTrack(config), rules ?? setup.CreateRules());
        var recorder = new RunRecorder(sim, setup);
        var record = new RunRecord { Seed = setup.Seed, Tricks = setup.Tricks };
        var random = new SeededRandom(setup.Seed + 1);
        double target = 0;
        recorder.Note(InputKind.FingerDown, 0, true); // the steering thumb stays down
        for (int step = 0; sim.State != RiderState.Over && step < 120 * 600; step++)
        {
            if (step % 12 == 0) target = Enumerable.Range(-9, 19).Select(i => i / 10.0).MinBy(x => Cost(sim, x));
            recorder.Step((target - sim.X) * 0.06);
            if (sim.Events.Any(e => e.Type is EventType.Launch or EventType.Pop))
            {
                recorder.Note(InputKind.FingerDown, 1, false);
                recorder.Note(InputKind.SwipeStart, 1, false);
                double left = sim.AirTotal * (0.85 + 0.25 * random.NextDouble()); // sometimes too greedy
                while (true)
                {
                    var trick = (Trick)(int)(random.NextDouble() * 4);
                    if ((left -= config.Def(trick).Duration) < 0) break;
                    recorder.QueueTrick(trick);
                }
                recorder.Note(InputKind.FingerUp, 1, false);
            }
            record.Add(sim.Events);
            sim.Events.Clear();
        }
        record.Finish(sim);
        return (sim, record, recorder.Replay);
    }

    internal static double Cost(Simulation sim, double x)
    {
        double cost = Math.Abs(x - sim.X) * 0.5;
        foreach (TrackObject o in sim.Objects)
        {
            double ahead = o.Z - sim.Distance;
            if (ahead < 0 || ahead > sim.Speed * 1.2) continue;
            bool hit = Math.Abs(o.X - x) < o.Half + 0.1;
            if (o.Type is ObjectType.Rock or ObjectType.Tree or ObjectType.Barrier) cost += hit ? 100 / (ahead + 5) : 0;
            else if (Math.Abs(o.X - x) < 0.06) cost -= o.Type == ObjectType.Coin ? 0.2 : 2;
        }
        return cost;
    }

    [Test]
    public void A_recorded_run_replays_to_the_same_end_and_record([Values(0, 2000)] double startMetres)
    {
        var setup = new RunSetup { Seed = 5, StartMetres = startMetres, TicketId = "ticket ü", ChallengeId = "c" };
        var (sim, record, replay) = PlayBot(setup);
        byte[] file = replay.Encode();
        Replay read = Replay.Decode(file);
        var (end, again) = read.Play();

        sim.State.Should().Be(RiderState.Over);
        end.StateHash().Should().Be(sim.StateHash());
        read.EndHash.Should().Be(sim.StateHash());
        end.Score.Should().Be(sim.Score);
        end.Distance.Should().Be(sim.Distance);
        again.Should().BeEquivalentTo(record, o => o.IncludingFields());
        read.Setup.Should().BeEquivalentTo(setup, o => o.IncludingFields());
        read.Inputs.Should().Equal(replay.Inputs);
        TestContext.Out.WriteLine($"{record.Metres} m, {record.Seconds} s, {file.Length} bytes");
    }

    [Test]
    public void The_hash_sees_the_smallest_difference_in_the_inputs()
    {
        Replay replay = PlayBot(new RunSetup { Seed = 5 }).replay;
        replay.Steering.RemoveRange(1000, replay.Steering.Count - 1000); // still riding: a crash at the end can hide where the rider was
        replay.Inputs.RemoveAll(i => i.Step > 1000);
        ulong before = replay.Play().End.StateHash();
        replay.Steering[^1]++;
        replay.Play().End.StateHash().Should().NotBe(before);
    }

    [Test]
    public void Steering_slower_than_a_unit_per_step_adds_up()
    {
        var sim = new Simulation(new GameConfig(), new FixedTrack());
        var recorder = new RunRecorder(sim, new RunSetup());
        for (int i = 0; i < 1000; i++) recorder.Step(-0.3 * Replay.SteerUnit);
        recorder.Replay.Steering.Sum().Should().Be(-300);
    }

    [Test]
    public void Steering_of_any_size_survives_the_file()
    {
        var replay = new Replay(new RunSetup());
        replay.Steering.AddRange([0, -1, 1, 63, -64, 64, 8192, -70000, int.MaxValue, int.MinValue]);
        Replay.Decode(replay.Encode()).Steering.Should().Equal(replay.Steering);
    }

    [Test]
    public void Finger_number_and_zone_survive_the_file()
    {
        var recorder = new RunRecorder(new Simulation(new GameConfig(), new FixedTrack()), new RunSetup());
        recorder.Note(InputKind.FingerDown, 0, true);
        recorder.Step(0);
        recorder.Note(InputKind.FingerDown, 15, false);
        recorder.Note(InputKind.SwipeStart, 15, false);
        recorder.QueueTrick(Trick.Flip);
        recorder.Note(InputKind.FingerUp, 40, false); // more than the file has room for
        recorder.Note(InputKind.FingerUp, 0, true);

        Replay read = Replay.Decode(recorder.Replay.Encode());
        read.Inputs.Should().Equal(
            new ReplayInput(0, InputKind.FingerDown, 0, true), new ReplayInput(1, InputKind.FingerDown, 15), new ReplayInput(1, InputKind.SwipeStart, 15),
            new ReplayInput(1, InputKind.Flip), new ReplayInput(1, InputKind.FingerUp, 15), new ReplayInput(1, InputKind.FingerUp, 0, true));
        read.EndHash.Should().Be(0, "the run is not over");
    }

    [Test]
    public void A_damaged_file_is_refused_and_never_anything_worse()
    {
        byte[] file = PlayBot(new RunSetup { Seed = 5 }).replay.Encode();
        Refuse([]);
        Refuse([2, .. file[1..]]);
        for (int length = 1; length < file.Length - 8; length += 97) Refuse(file[..length]);
        Refuse(new Replay(new RunSetup { StartMetres = double.PositiveInfinity }).Encode());
        Refuse(new Replay(new RunSetup { StartMetres = double.NaN }).Encode());
        var late = new Replay(new RunSetup());
        late.Inputs.Add(new ReplayInput(1, InputKind.Grab)); // after the last step
        Refuse(late.Encode());
        var marked = new Replay(new RunSetup());
        marked.Inputs.Add(new ReplayInput(0, InputKind.Grab, finger: 1)); // tricks carry no finger
        Refuse(marked.Encode());

        var packed = new MemoryStream();
        packed.WriteByte(1);
        using (var zip = new GZipStream(packed, CompressionLevel.Fastest)) zip.Write(new byte[5 << 20]);
        Refuse(packed.ToArray());

        static void Refuse(byte[] bytes) => ((Action)(() => Replay.Decode(bytes))).Should().Throw<InvalidDataException>();
    }

    [Test]
    public void A_replay_of_other_rules_or_modes_is_not_played()
    {
        ((Action)(() => new Replay(new RunSetup { RulesVersion = GameConfig.RulesVersion + 1 }).Play())).Should().Throw<NotSupportedException>();
        ((Action)(() => new Replay(new RunSetup { Mode = "weekly" }).Play())).Should().Throw<NotSupportedException>();
        ((Action)(() => new Replay(new RunSetup { Mode = RunSetup.Quest, ChallengeId = "steer" }).Play())).Should().Throw<NotSupportedException>();
        ((Action)(() => new Replay(new RunSetup { Mode = RunSetup.Daily, ChallengeId = "other" }).Play())).Should().Throw<NotSupportedException>();
    }

    // The guard: committed replays, and what they led to under the rules version they were recorded with.

    private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Replays");
    private static string ExpectedFile => Path.Combine(Folder(), "expected.txt");

    private static string[] Numbers() =>
        JsonSerializer.Serialize(new GameConfig(), new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }).ReplaceLineEndings("\n").Split('\n');

    private static string Outcome(string name, Replay replay)
    {
        var (end, _) = replay.Play();
        return string.Create(CultureInfo.InvariantCulture, $"{name} score {end.Score:R} metres {end.Distance:R} state {end.StateHash():x16}");
    }

    /// <summary>
    /// The replays show a changed rule or track; the list of numbers catches those that decide nothing in these few runs.
    /// </summary>
    [Test]
    public void The_same_rules_version_gives_the_same_results()
    {
        string[] expected = File.ReadAllLines(ExpectedFile);
        expected[0].Should().Be($"rules {GameConfig.RulesVersion}",
            "the committed replays belong to one rules version. After raising it, record them again: " +
            "dotnet test --filter \"Name=Record_the_committed_replays_again\"");
        var actual = new List<string> { expected[0] };
        actual.AddRange(Numbers());
        foreach (string file in Directory.GetFiles(Folder(), "*.replay").Order(StringComparer.Ordinal))
            actual.Add(Outcome(Path.GetFileName(file), Replay.Decode(File.ReadAllBytes(file))));
        IEnumerable<string> changed = actual.Zip(expected).Where(pair => pair.First != pair.Second).Select(pair => $"now {pair.First.Trim()}, was {pair.Second.Trim()}");
        Assert.That(changed, Is.Empty, "a result that changes needs a higher GameConfig.RulesVersion");
        Assert.That(actual, Has.Count.EqualTo(expected.Length));
        Assert.That(actual[^1], Does.StartWith("bot-"), "there are replays at all");
    }

    [Test, Explicit("Run by hand after raising GameConfig.RulesVersion.")]
    public void Record_the_committed_replays_again()
    {
        string rules = $"rules {GameConfig.RulesVersion}";
        if (File.Exists(ExpectedFile) && File.ReadLines(ExpectedFile).First() == rules)
            Assert.Fail("These rules already have replays. Raise GameConfig.RulesVersion first.");
        Directory.CreateDirectory(Folder());
        foreach (string old in Directory.GetFiles(Folder(), "*.replay")) File.Delete(old);
        var expected = new List<string> { rules };
        expected.AddRange(Numbers());
        uint wave = 1000;
        while (!EndsBesideWave(PlayBot(new RunSetup { Seed = wave }).sim)) wave++;
        foreach (var (seed, start) in new (uint, double)[] { (1, 0), (wave, 0), (2, 0), (3, 0), (4, 2000) }) // in the order of the file names
        {
            var (_, record, replay) = PlayBot(new RunSetup { Seed = seed, StartMetres = start });
            string name = $"bot-{seed}.replay";
            File.WriteAllBytes(Path.Combine(Folder(), name), replay.Encode());
            expected.Add(Outcome(name, replay));
            TestContext.Out.WriteLine($"{name}: {JsonSerializer.Serialize(record, new JsonSerializerOptions { IncludeFields = true })}");
        }
        File.WriteAllLines(ExpectedFile, expected);
    }

    // What the comparison between phone and server needs from the committed replays (docs/architecture.md, "Replays").

    /// <summary>A coin of a wave line is within reach of the end, so the end hash includes what <see cref="RowTrack.Sine"/> gave.</summary>
    private static bool EndsBesideWave(Simulation sim) => sim.Objects.Where(o => o.Type == ObjectType.Coin).GroupBy(o => o.Line).Any(line =>
    {
        TrackObject[] coins = line.OrderBy(o => o.Z).ToArray();
        return coins.Any(o => Math.Abs(o.Z - sim.Distance) < 4)
            && Enumerable.Range(1, Math.Max(0, coins.Length - 2)).Any(i => Math.Abs(Slope(coins[i - 1], coins[i]) - Slope(coins[i], coins[i + 1])) > 0.002); // not straight, also with a coin missing

        static double Slope(TrackObject a, TrackObject b) => (b.X - a.X) / (b.Z - a.Z);
    });

    [Test]
    public void The_committed_replays_carry_their_end_hash_and_cover_a_long_run_and_a_wave()
    {
        var ends = new List<Simulation>();
        foreach (string file in Directory.GetFiles(Folder(), "*.replay"))
        {
            Replay replay = Replay.Decode(File.ReadAllBytes(file));
            ends.Add(replay.Play().End);
            ends[^1].State.Should().Be(RiderState.Over);
            replay.EndHash.Should().Be(ends[^1].StateHash(), Path.GetFileName(file));
        }
        ends.Should().Contain(sim => sim.Time > 180);
        ends.Should().Contain(sim => EndsBesideWave(sim));
    }

    [Test]
    public void The_own_sine_is_a_sine()
    {
        for (int i = 0; i <= 1000; i++) RowTrack.Sine(i / 1000.0).Should().BeApproximately(Math.Sin(i / 1000.0 * Math.PI * 2), 1e-9);
    }
}
