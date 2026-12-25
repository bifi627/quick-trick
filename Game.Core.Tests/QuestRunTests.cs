using AwesomeAssertions;
using Game.Core;

namespace Game.Core.Tests;

/// <summary>Quest runs (docs/design/rules-spec.md, "Quest runs").</summary>
public class QuestRunTests
{
    private static readonly GameConfig Config = new();

    private static TrackObject Coin(double z, double x = 0) => new(ObjectType.Coin, x, z, 0.085);
    private static TrackObject Rock(double z) => new(ObjectType.Rock, 0, z, 0.085);
    private static TrackObject Ramp(double z) => new(ObjectType.Ramp, 0, z, 0.19, air: 1.4);
    private static Goal[] Coins(int count) => [new(GoalKind.Coins, count)];

    /// <summary>Plays until the run ends, at most five minutes. Returns everything that happened.</summary>
    private static List<GameEvent> Play(Simulation sim, Func<double>? drag = null, params Trick[] onLaunch)
    {
        var events = new List<GameEvent>();
        for (int i = 0; i < 120 * 300 && sim.State != RiderState.Over; i++)
        {
            sim.Step(drag?.Invoke() ?? 0);
            if (sim.Events.Any(e => e.Type == EventType.Launch)) foreach (Trick trick in onLaunch) sim.QueueTrick(trick);
            events.AddRange(sim.Events);
            sim.Events.Clear();
        }
        return events;
    }

    private static Simulation Start(string challengeId)
    {
        var setup = new RunSetup { Mode = RunSetup.Quest, ChallengeId = challengeId };
        GameConfig config = setup.CreateConfig();
        return new Simulation(config, setup.CreateTrack(config), setup.CreateRules());
    }

    /// <summary>Steers toward the next coin.</summary>
    private static Func<double> CoinBot(Simulation sim) => () =>
        ((sim.Objects.FirstOrDefault(o => o.Type == ObjectType.Coin && o.Z > sim.Distance)?.X ?? sim.X) - sim.X) * 0.06;

    [TestCase(2, true)]
    [TestCase(3, false)]
    public void A_map_ends_at_its_finish_line_and_the_goals_are_judged_there(int coins, bool completed)
    {
        var sim = new Simulation(Config, new FixedTrack(Coin(20), Coin(30), Coin(120)), new RunRules(finishAt: 100, goals: Coins(coins)));
        List<GameEvent> events = Play(sim);

        sim.Distance.Should().BeInRange(100, 101);
        sim.State.Should().Be(RiderState.Over);
        sim.Completed.Should().Be(completed);
        events[^1].Type.Should().Be(EventType.Finish);
        events.Should().NotContain(e => e.Type == EventType.Over);
    }

    [Test]
    public void Every_goal_must_be_met()
    {
        var sim = new Simulation(Config, new FixedTrack(Coin(20)), new RunRules(finishAt: 100, goals: [.. Coins(1), new Goal(GoalKind.Ramps, 1)]));
        Play(sim);
        sim.Completed.Should().BeFalse();
    }

    [Test]
    public void A_game_over_does_not_complete_a_challenge_whose_goals_are_met()
    {
        var sim = new Simulation(new GameConfig { Hearts = 1 }, new FixedTrack(Coin(20), Rock(50)), new RunRules(finishAt: 100, goals: Coins(1)));
        List<GameEvent> events = Play(sim);

        sim.Distance.Should().BeLessThan(51);
        sim.Completed.Should().BeFalse();
        events[^1].Type.Should().Be(EventType.Over);
        events.Should().NotContain(e => e.Type == EventType.Finish);
    }

    [Test]
    public void A_generated_track_is_the_same_every_time_and_ends_when_the_goals_are_met()
    {
        var challenge = new Challenge("generated", "Generated", Config, new RunRules(heartLoss: false, goals: Coins(12)), seed: 5);
        (Simulation sim, List<GameEvent> events) Run()
        {
            var sim = new Simulation(challenge.CreateConfig(), challenge.CreateTrack(), challenge.Rules);
            return (sim, Play(sim, CoinBot(sim)));
        }
        var (sim, events) = Run();

        sim.Completed.Should().BeTrue();
        events.Count(e => e.Type == EventType.Coin).Should().Be(12);
        events[^2].Type.Should().Be(EventType.Coin, "the run ends in the step that meets the last goal");
        events[^1].Type.Should().Be(EventType.Finish);
        Run().sim.StateHash().Should().Be(sim.StateHash());
    }

    [Test]
    public void A_generated_track_ends_at_game_over_without_completing()
    {
        var challenge = new Challenge("generated", "Generated", Config, new RunRules(goals: Coins(10000)), seed: 5);
        var sim = new Simulation(challenge.CreateConfig(), challenge.CreateTrack(), challenge.Rules);
        List<GameEvent> events = Play(sim);

        sim.Hearts.Should().Be(0);
        sim.Completed.Should().BeFalse();
        events[^1].Type.Should().Be(EventType.Over);
    }

    [Test]
    public void Without_heart_loss_a_crash_and_a_bail_still_happen_but_cost_no_heart()
    {
        TrackObject[] objects = [Rock(40), Rock(100), Rock(160), Rock(220), Ramp(300)];
        var sim = new Simulation(Config, new FixedTrack(objects), new RunRules(finishAt: 500, heartLoss: false, goals: Coins(1)));
        double mostStumble = 0;
        List<GameEvent> events = Play(sim, () => { mostStumble = Math.Max(mostStumble, sim.Stumble); return 0; }, Trick.Flip, Trick.Flip, Trick.Flip);

        events.Count(e => e.Type == EventType.Crash).Should().Be(4);
        events.Count(e => e.Type == EventType.Bail).Should().Be(1);
        mostStumble.Should().Be(Config.Stumble);
        sim.Hearts.Should().Be(3);
        events[^1].Type.Should().Be(EventType.Finish);
    }

    [Test]
    public void A_locked_trick_is_refused_and_an_allowed_one_is_not()
    {
        var sim = new Simulation(Config, new FixedTrack(Ramp(30)), new RunRules(tricks: [Trick.Grab]));
        while (sim.State != RiderState.Air) sim.Step(0);

        sim.QueueTrick(Trick.Flip).Should().BeFalse();
        sim.Allows(Trick.Flip).Should().BeFalse("the app can tell a locked trick from a full queue");
        sim.CurrentTrick.Should().BeNull();
        sim.QueueTrick(Trick.Grab).Should().BeTrue();
        sim.CurrentTrick.Should().Be(Trick.Grab);
    }

    [TestCase(new[] { Trick.Grab }, true)]
    [TestCase(new[] { Trick.Flip, Trick.Grab }, true)]
    [TestCase(new[] { Trick.Flip }, false)] // clean, but another trick
    [TestCase(new[] { Trick.Flip, Trick.Grab, Trick.Flip }, false)] // a bail after a finished Grab
    [TestCase(new Trick[0], false)]
    public void A_clean_landing_goal_needs_its_trick_in_a_clean_landing(Trick[] tricks, bool completed)
    {
        var sim = new Simulation(Config, new FixedTrack(Ramp(30)), new RunRules(finishAt: 150, goals: [new Goal(GoalKind.CleanLanding, 1, Trick.Grab)]));
        Play(sim, null, tricks);
        sim.Completed.Should().Be(completed);
    }

    [TestCase(2, true)]
    [TestCase(3, false)]
    public void A_ramp_goal_counts_ramps_taken(int ramps, bool completed)
    {
        var sim = new Simulation(Config, new FixedTrack(Ramp(30), Ramp(100)), new RunRules(finishAt: 200, goals: [new Goal(GoalKind.Ramps, ramps)]));
        Play(sim);
        sim.Completed.Should().Be(completed);
    }

    [Test]
    public void The_progress_toward_every_goal_can_be_read_during_the_run()
    {
        Goal[] goals = [.. Coins(3), new Goal(GoalKind.Ramps, 1), new Goal(GoalKind.CleanLanding, 5, Trick.Grab)];
        var sim = new Simulation(Config, new FixedTrack(Coin(20), Coin(30), Ramp(100)), new RunRules(finishAt: 200, goals: goals));
        while (sim.Distance < 50) sim.Step(0);

        sim.GoalCounts.Should().Equal(2, 0, 0);
        goals.Select((goal, i) => goal.Progress(sim.GoalCounts[i])).Should().Equal("2 / 3 coins", "0 / 1 ramps", "0 / 5 clean Grabs");
    }

    [Test]
    public void The_next_challenge_is_the_one_after_it_in_the_same_quest()
    {
        Challenge Make(string id) => new(id, id, Config, new RunRules(goals: Coins(1)), seed: 1);
        Challenge a = Make("a"), b = Make("b");
        var quest = new Quest("q", "Q", [a, b]);

        quest.After("a").Should().BeSameAs(b);
        quest.After("b").Should().BeNull();
        quest.After("other").Should().BeNull();
        Quests.After("steer")!.Id.Should().Be("obstacles");
        Quests.After("grab").Should().BeNull("it is the last one of its quest");
    }

    // The real challenges.

    [Test]
    public void Steer_is_completed_by_a_bot_that_steers_to_the_coins()
    {
        Simulation sim = Start("steer");
        List<GameEvent> events = Play(sim, CoinBot(sim));

        TestContext.Out.WriteLine($"{events.Count(e => e.Type == EventType.Coin)} coins, {sim.Distance:0} m, {sim.Time:0.0} s");
        sim.Completed.Should().BeTrue();
        sim.Time.Should().BeInRange(20, 30);
    }

    [Test]
    public void Steer_is_not_completed_hands_off()
    {
        Simulation sim = Start("steer");
        List<GameEvent> events = Play(sim);

        events.Should().Equal([new GameEvent(EventType.Finish)], "the rider meets nothing and the speed stays flat");
        sim.Speed.Should().Be(20);
        sim.Allows(Trick.Grab).Should().BeFalse();
        sim.Completed.Should().BeFalse();
    }

    private static IEnumerable<string> ChallengeIds => Quests.All.SelectMany(q => q.Challenges).Select(c => c.Id);

    [TestCaseSource(nameof(ChallengeIds))]
    public void A_bot_completes_every_challenge_without_a_hit_and_a_hands_off_run_completes_none(string id)
    {
        Simulation sim = Start(id);
        // To whatever comes next of coins and ramps, with a Grab off every ramp where that is allowed.
        List<GameEvent> events = Play(sim, () =>
            ((sim.Objects.FirstOrDefault(o => o.Type is ObjectType.Coin or ObjectType.Ramp && o.Z > sim.Distance)?.X ?? sim.X) - sim.X) * 0.06, Trick.Grab);

        Goal goal = Quests.Find(id).Rules.Goals[0];
        TestContext.Out.WriteLine($"{goal.Progress(sim.GoalCounts[0])}, {sim.Distance:0} m, {sim.Time:0.0} s");
        sim.Completed.Should().BeTrue();
        sim.GoalCounts[0].Should().BeGreaterThan(goal.Count, "a player may miss some");
        events.Should().NotContain(e => e.Type == EventType.Crash || e.Type == EventType.Bail);
        events[^2].Type.Should().NotBe(EventType.Launch, "the last jump ends before the finish line");
        sim.Time.Should().BeInRange(20, 30);

        Simulation handsOff = Start(id);
        Play(handsOff);
        TestContext.Out.WriteLine("hands off: " + goal.Progress(handsOff.GoalCounts[0]));
        handsOff.Completed.Should().BeFalse();
        handsOff.Hearts.Should().Be(3);
    }

    [Test]
    public void Only_the_grab_challenge_allows_a_trick_and_it_is_grab()
    {
        Trick[] all = [Trick.Grab, Trick.SpinLeft, Trick.SpinRight, Trick.Flip];
        Quests.Tutorial.Challenges.SelectMany(c => all.Where(c.Rules.Allows).Select(t => (c.Id, t))).Should().Equal(("grab", Trick.Grab));
    }

    [Test]
    public void A_setup_with_an_unknown_challenge_is_refused()
    {
        ((Action)(() => Start("nope"))).Should().Throw<ArgumentException>();
    }

    [Test]
    public void Challenge_ids_are_unique() => Quests.All.SelectMany(q => q.Challenges).Select(c => c.Id).Should().OnlyHaveUniqueItems();
}
