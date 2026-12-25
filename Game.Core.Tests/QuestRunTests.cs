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
        var challenge = new Challenge("generated", Config, new RunRules(heartLoss: false, goals: Coins(12)), seed: 5);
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
        var challenge = new Challenge("generated", Config, new RunRules(goals: Coins(10000)), seed: 5);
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

    [TestCase(new[] { Trick.Grab }, 0)]
    [TestCase(new[] { Trick.Grab, Trick.Grab }, 1)] // two of the same are two tricks
    [TestCase(new[] { Trick.SpinLeft, Trick.Grab, Trick.Grab }, 1)] // one landing, however many
    [TestCase(new[] { Trick.Flip, Trick.Flip }, 0)] // a bail after a finished Flip
    public void A_combo_goal_counts_clean_landings_with_enough_tricks(Trick[] tricks, int count)
    {
        var sim = new Simulation(Config, new FixedTrack(Ramp(30)), new RunRules(finishAt: 150, goals: [new Goal(GoalKind.Combo, 1, atLeast: 2)]));
        Play(sim, null, tricks);
        sim.GoalCounts.Should().Equal(count);
    }

    [Test]
    public void A_multiplier_goal_counts_clean_tricks_from_that_multiplier_on_and_a_points_goal_adds_what_they_bank()
    {
        TrackObject[] objects = [Ramp(30), Ramp(100), Ramp(170), Ramp(240), Coin(300)];
        Goal[] goals = [new(GoalKind.Multiplier, 2, atLeast: 2), new(GoalKind.Points, 1000)];
        var sim = new Simulation(Config, new FixedTrack(objects), new RunRules(finishAt: 350, goals: goals));
        int jump = 0;
        while (sim.State != RiderState.Over)
        {
            sim.Step(0);
            if (sim.State == RiderState.Air && sim.AirElapsed == 0 && ++jump != 3) sim.QueueTrick(Trick.Grab); // the third one lands without a trick
        }

        sim.GoalCounts.Should().Equal(2, 100 + 200 + 300);
        sim.Score.Should().BeGreaterThan(900, "metres and the coin are in the score and not in the goal");
        goals.Select((goal, i) => Said(goal, sim.GoalCounts[i])).Should().Equal("goal-multiplier 2 2 2", "");
        Said(new Goal(GoalKind.Combo, 3, atLeast: 2), 1).Should().Be("goal-combo 1 3 2");
    }

    /// <summary>What the app is told to say: the key and the numbers. The sentences are in Texts.json and tested in Unity.</summary>
    private static string Said(Goal goal, int count) => goal.Sentence(count) is { } message ? $"{message.Key} {string.Join(" ", message.Numbers)}" : "";

    [Test]
    public void The_progress_toward_every_goal_can_be_read_during_the_run()
    {
        Goal[] goals = [.. Coins(3), new Goal(GoalKind.Ramps, 1), new Goal(GoalKind.CleanLanding, 5, Trick.Grab)];
        var sim = new Simulation(Config, new FixedTrack(Coin(20), Coin(30), Ramp(100)), new RunRules(finishAt: 200, goals: goals));
        while (sim.Distance < 50) sim.Step(0);

        sim.GoalCounts.Should().Equal(2, 0, 0);
        goals.Select((goal, i) => Said(goal, sim.GoalCounts[i])).Should().Equal(["", "", "goal-clean-grab 0 5"], "a plain count has no words: its kind and numbers are enough");
        goals.Select(goal => (goal.Kind, goal.Count)).Should().Equal((GoalKind.Coins, 3), (GoalKind.Ramps, 1), (GoalKind.CleanLanding, 5));
    }

    [Test]
    public void The_next_challenge_is_the_one_after_it_in_the_same_quest()
    {
        Challenge Make(string id) => new(id, Config, new RunRules(goals: Coins(1)), seed: 1);
        Challenge a = Make("a"), b = Make("b");
        var quest = new Quest("q", [a, b]);

        quest.After("a").Should().BeSameAs(b);
        quest.After("b").Should().BeNull();
        quest.After("other").Should().BeNull();
        Quests.After("steer")!.Id.Should().Be("obstacles");
        Quests.After("flip").Should().BeNull("it is the last one of its quest");
        Quests.After("combo")!.Id.Should().Be("multiplier");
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

    private static IEnumerable<string> Maps => Quests.All.SelectMany(q => q.Challenges).Where(c => !double.IsInfinity(c.Rules.FinishAt)).Select(c => c.Id);

    [TestCaseSource(nameof(Maps))]
    public void A_bot_completes_every_map_without_a_hit_and_a_hands_off_run_completes_none(string id)
    {
        Simulation sim = Start(id);
        List<GameEvent> events = Play(sim, NextThingBot(sim, id));

        IReadOnlyList<Goal> goals = Quests.Find(id).Rules.Goals;
        TestContext.Out.WriteLine($"{string.Join(", ", goals.Select((goal, i) => $"{sim.GoalCounts[i]} / {goal.Count} {goal.Kind}"))}, {sim.Distance:0} m, {sim.Time:0.0} s");
        sim.Completed.Should().BeTrue();
        goals.Select((goal, i) => sim.GoalCounts[i] - goal.Count).Should().OnlyContain(more => more > 0, "a player may miss some");
        events.Should().NotContain(e => e.Type == EventType.Crash || e.Type == EventType.Bail);
        events[^2].Type.Should().NotBe(EventType.Launch, "the last jump ends before the finish line");
        sim.Time.Should().BeInRange(20, 40);

        Simulation handsOff = Start(id);
        Play(handsOff);
        TestContext.Out.WriteLine($"hands off: {handsOff.GoalCounts[0]} / {goals[0].Count} {goals[0].Kind}");
        handsOff.Completed.Should().BeFalse();
        handsOff.Hearts.Should().Be(3);
    }

    /// <summary>Steers to whatever comes next of coins and ramps. Off a ramp it does the trick that the goals have the least of, if that fits.</summary>
    private static Func<double> NextThingBot(Simulation sim, string id) => () =>
    {
        if (sim.State == RiderState.Air && sim.AirElapsed == 0)
        {
            var (goal, _) = Quests.Find(id).Rules.Goals.Select((goal, i) => (goal, count: sim.GoalCounts[i])).MinBy(g => g.count);
            if (goal.Kind == GoalKind.CleanLanding && Config.Def(goal.Trick).Duration <= sim.AirTotal) sim.QueueTrick(goal.Trick);
            if (goal.Kind is GoalKind.Combo or GoalKind.Multiplier or GoalKind.Points)
            {
                sim.QueueTrick(Trick.Grab);
                if (Config.Grab.Duration + Config.Spin.Duration <= sim.AirTotal) sim.QueueTrick(Trick.SpinLeft);
            }
        }
        return ((sim.Objects.FirstOrDefault(o => o.Type is ObjectType.Coin or ObjectType.Ramp && o.Z > sim.Distance)?.X ?? sim.X) - sim.X) * 0.06;
    };

    /// <summary>The bot of the replay tests, twenty times with other tricks: a steady thumb that sometimes is too greedy in the air.</summary>
    [Test]
    public void A_bot_completes_the_real_run_and_a_hands_off_run_ends_it_by_game_over()
    {
        var setup = new RunSetup { Mode = RunSetup.Quest, ChallengeId = "real-run" };
        Goal goal = Quests.Find("real-run").Rules.Goals[0];
        var ends = new List<Simulation>();
        for (uint thumb = 1; thumb <= 20; thumb++)
        {
            setup.Seed = thumb; // the track does not use it, the bot does
            ends.Add(ReplayTests.PlayBot(setup).sim);
            TestContext.Out.WriteLine($"{(ends[^1].Completed ? "done" : "game over")}, {ends[^1].Hearts} hearts left, {ends[^1].GoalCounts[0]} / {goal.Count} {goal.Kind}, {ends[^1].Distance:0} m, {ends[^1].Time:0.0} s");
        }
        ends.Count(e => e.Completed).Should().BeGreaterThan(15);
        ends.Where(e => e.Completed).Should().OnlyContain(e => e.Hearts > 0 && e.GoalCounts[0] >= goal.Count);

        Simulation handsOff = Start("real-run");
        handsOff.Hearts.Should().Be(3);
        List<GameEvent> events = Play(handsOff);
        (handsOff.Hearts, handsOff.Completed, events[^1].Type).Should().Be((0, false, EventType.Over));
    }

    [TestCase(false, 5)]
    [TestCase(true, 2)] // a second bail, just when x3 is back
    public void The_multiplier_challenge_is_met_with_one_grab_per_jump_after_the_bail_it_asks_for_and_one_more_but_not_at_x1(bool secondBail, int atX3)
    {
        Simulation sim = Start("multiplier");
        int jump = 0;
        List<GameEvent> events = Play(sim, () =>
        {
            if (sim.State == RiderState.Air && sim.AirElapsed == 0)
            {
                jump++;
                if (jump == 3) sim.Multiplier.Should().Be(3);
                for (int i = secondBail && jump == 6 ? 6 : 1; i > 0; i--) sim.QueueTrick(jump == 3 ? Trick.Flip : Trick.Grab);
            }
            return ((sim.Objects.FirstOrDefault(o => o.Type is ObjectType.Coin or ObjectType.Ramp && o.Z > sim.Distance)?.X ?? sim.X) - sim.X) * 0.06;
        });

        TestContext.Out.WriteLine(string.Join(", ", sim.GoalCounts));
        events.Count(e => e.Type == EventType.Bail).Should().Be(secondBail ? 2 : 1);
        (sim.Completed, sim.GoalCounts[0]).Should().Be((true, atX3));
        (jump * Config.Grab.Points).Should().BeLessThan(Quests.Find("multiplier").Rules.Goals[1].Count);
    }

    [Test]
    public void Nobody_gets_past_the_low_ramp_of_the_multiplier_challenge_and_a_flip_there_is_always_a_bail()
    {
        foreach (double drag in new[] { 0, 0.3, 1, 2.5, 4 }) // slope half-widths per second, begun shortly before the ramp
        for (double x = -1; x <= 1; x += 0.05)
        {
            Simulation sim = Start("multiplier");
            while (sim.Distance < 170) sim.Step(0); // past the ramp before it
            while (sim.Distance < 199 || sim.State == RiderState.Ground && sim.Distance < 201) sim.Step(sim.Distance < 190 ? (x - sim.X) * 0.06 : -Math.Sign(x) * drag / 120);
            sim.State.Should().Be(RiderState.Air, $"from {x:0.00} with a drag of {drag}");
            sim.QueueTrick(Trick.Flip);
            sim.Events.Clear();
            while (sim.State == RiderState.Air) sim.Step(0);
            sim.Events.Should().Contain(e => e.Type == EventType.Bail);
        }
    }

    [Test]
    public void In_the_combo_challenge_both_tricks_of_the_prompts_fit_on_a_large_ramp_even_at_its_edge()
    {
        Challenge combo = Quests.Find("combo");
        combo.TeachesCombo.Should().BeTrue();
        Quests.Find("spin").TeachesCombo.Should().BeFalse();
        double needed = combo.Prompts.Sum(p => Config.Def(p.Trick!.Value).Duration);
        var ramps = new List<TrackObject>();
        combo.CreateTrack().Extend(1000, ramps);
        ramps.RemoveAll(o => o.Type != ObjectType.Ramp);
        ramps[0].Half.Should().Be(Config.LargeRamp.Half);
        ramps.Where(r => r.Half == Config.LargeRamp.Half).Should().HaveCount(5).And.OnlyContain(r => r.Air * Config.EdgeAir > needed + 0.25);
        ramps.Should().OnlyContain(r => r.Air > needed + 0.25);
    }

    [Test]
    public void A_challenge_allows_only_the_tricks_it_teaches()
    {
        Trick[] all = [Trick.Grab, Trick.SpinLeft, Trick.SpinRight, Trick.Flip];
        Quests.Tutorial.Challenges.SelectMany(c => all.Where(c.Rules.Allows).Select(t => (c.Id, t))).Should().Equal(
            ("grab", Trick.Grab), ("spin", Trick.SpinLeft), ("spin", Trick.SpinRight), ("flip", Trick.Flip));
        foreach (Challenge c in Quests.Tutorial.Challenges)
            c.Prompts.Where(p => p.Trick != null).Select(p => p.Trick).Should().Equal(all.Where(c.Rules.Allows).Select(t => (Trick?)t), "each has its prompt");
        foreach (Challenge c in Quests.Combos.Challenges) all.Should().OnlyContain(t => c.Rules.Allows(t));
    }

    [Test]
    public void In_the_flip_challenge_a_flip_fits_on_a_large_ramp_even_at_its_edge_and_never_on_a_small_one()
    {
        var ramps = new List<TrackObject>();
        Quests.Find("flip").CreateTrack().Extend(1000, ramps);
        ramps.RemoveAll(o => o.Type != ObjectType.Ramp);
        double reaction = 0.25; // at the edge there is time to see the jump first
        ramps.Where(r => r.Half == Config.LargeRamp.Half).Should().HaveCount(5).And.OnlyContain(r => r.Air * Config.EdgeAir > Config.Flip.Duration + reaction);
        ramps.Where(r => r.Half == Config.SmallRamp.Half).Should().HaveCount(3).And.OnlyContain(r => r.Air < Config.Flip.Duration - Config.Grace);
    }

    [Test]
    public void A_flip_on_every_ramp_of_the_flip_challenge_fails_on_the_small_ones_and_costs_no_heart()
    {
        Simulation sim = Start("flip");
        List<GameEvent> events = Play(sim, () =>
            ((sim.Objects.FirstOrDefault(o => o.Type is ObjectType.Coin or ObjectType.Ramp && o.Z > sim.Distance)?.X ?? sim.X) - sim.X) * 0.06, Trick.Flip);

        events.Count(e => e.Type is EventType.Sloppy or EventType.Bail).Should().Be(2, "the third small one stands beside a large one");
        sim.GoalCounts.Should().Equal(5);
        sim.Hearts.Should().Be(3);
    }

    [Test]
    public void A_goal_for_a_trick_is_met_on_its_own_whatever_the_other_goals_are()
    {
        Challenge spin = Quests.Find("spin");
        spin.IsMet(Trick.SpinLeft, [2, 1]).Should().BeTrue();
        spin.IsMet(Trick.SpinRight, [2, 1]).Should().BeFalse();
        spin.IsMet(Trick.Flip, [2, 2]).Should().BeFalse("it has no goal");
        spin.Rules.Goals.Select(g => Said(g, 1)).Should().Equal("goal-clean-spin-left 1 2", "goal-clean-spin-right 1 2");
    }

    [Test]
    public void The_air_that_the_tricks_of_a_jump_still_need_can_be_read()
    {
        var sim = new Simulation(Config, new FixedTrack(Ramp(30)));
        while (sim.State != RiderState.Air) sim.Step(0);
        sim.QueuedSeconds.Should().Be(0);
        sim.QueueTrick(Trick.SpinLeft);
        sim.QueueTrick(Trick.Grab);
        sim.QueuedSeconds.Should().BeApproximately(0.85, 1e-9);
        for (int i = 0; i < 12; i++) sim.Step(0);
        sim.QueuedSeconds.Should().BeApproximately(0.75, 1e-9);
        for (int i = 0; i < 96; i++) sim.Step(0);
        sim.QueuedSeconds.Should().Be(0);
    }

    [Test]
    public void A_setup_with_an_unknown_challenge_is_refused()
    {
        ((Action)(() => Start("nope"))).Should().Throw<ArgumentException>();
    }

    [Test]
    public void Challenge_ids_are_unique() => Quests.All.SelectMany(q => q.Challenges).Select(c => c.Id).Should().OnlyHaveUniqueItems();
}
