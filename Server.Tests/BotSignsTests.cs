using AwesomeAssertions;
using Game.Core;

namespace Server.Tests;

/// <summary>The signs that a program played a run (docs/server.md, "Looking for runs a bot has played"). Needs no Docker.</summary>
public class BotSignsTests
{
    [Test]
    public void Runs_of_the_daily_bot_are_flagged([Values(DailyChallenge.CoinHunt, DailyChallenge.TrickJam, DailyChallenge.OneHeart)] string kind, [Range(1, 10)] int seed)
    {
        var signs = BotSigns.Of(Ride(kind, (uint)seed));
        signs.Should().Contain(s => s.StartsWith("steers without a finger"));
        if (kind == DailyChallenge.TrickJam) signs.Should().Contain(s => s.EndsWith("tricks without a swipe"));
    }

    [Test]
    public void A_bot_that_invents_simple_finger_events_is_flagged_by_how_it_plays([Range(1, 10)] int seed)
    {
        var signs = BotSigns.Of(WithFingers(Ride(DailyChallenge.TrickJam, (uint)seed)));
        signs.Should().HaveCount(2);
        signs[0].Should().StartWith("steers at one speed for");
        signs[1].Should().EndWith("reactions equally fast");
    }

    [Test]
    public void The_same_replay_always_gives_the_same_report()
    {
        var replay = Ride(DailyChallenge.TrickJam, 1);
        var signs = BotSigns.Of(replay);
        signs.Should().NotBeEmpty();
        BotSigns.Of(replay).Should().Equal(signs);
        BotSigns.Of(Replay.Decode(replay.Encode())).Should().Equal(signs);
    }

    [Test]
    public void What_the_app_can_record_is_no_sign()
    {
        // A swipe that waits on the snow asks in every frame; the finger goes up in the frame of the take-off, which the app notes before the trick.
        var replay = UpToTakeOff(out int air);
        replay.Inputs.Add(new(0, InputKind.FingerDown, 0, true));
        replay.Inputs.Add(new(5, InputKind.FingerUp, 0, true));
        for (int step = 5; step < 5 + BotSigns.FrameSteps; step++) replay.Steering[step] = step; // the rest of a slow frame
        replay.Inputs.Add(new(air - 4, InputKind.FingerDown, 1));
        replay.Inputs.Add(new(air - 4, InputKind.SwipeStart, 1));
        replay.Inputs.Add(new(air - 2, InputKind.Grab));
        replay.Inputs.Add(new(air, InputKind.FingerUp, 1));
        replay.Inputs.Add(new(air, InputKind.Grab));
        BotSigns.Of(replay).Should().BeEmpty();

        replay.Steering[5 + BotSigns.FrameSteps] = 1;
        BotSigns.Of(replay).Should().Equal($"steers without a finger in 1 of {BotSigns.FrameSteps + 1} steps");
    }

    [Test]
    public void One_swipe_makes_one_trick()
    {
        var replay = UpToTakeOff(out int air);
        replay.Inputs.Add(new(air, InputKind.FingerDown, 0));
        replay.Inputs.Add(new(air, InputKind.SwipeStart, 0));
        replay.Inputs.Add(new(air, InputKind.Grab));
        replay.Inputs.Add(new(air + 1, InputKind.Flip));
        BotSigns.Of(replay).Should().Equal("1 of 2 tricks without a swipe");
    }

    [Test]
    public void A_finger_that_rests_in_the_trick_zone_does_not_use_up_the_swipe_of_another([Values(0, 1)] int resting)
    {
        // Both have moved. The replay does not say which one made the first trick; the one that went up cannot have made the second.
        var replay = UpToTakeOff(out int air);
        int other = 1 - resting;
        for (int finger = 0; finger < 2; finger++) replay.Inputs.AddRange([new(air - 9, InputKind.FingerDown, finger), new(air - 9, InputKind.SwipeStart, finger)]);
        replay.Inputs.AddRange([new(air, InputKind.Grab), new(air + 1, InputKind.FingerUp, other), new(air + 5, InputKind.Flip)]);
        BotSigns.Of(replay).Should().BeEmpty();

        replay.Inputs.Add(new(air + 6, InputKind.Grab));
        BotSigns.Of(replay).Should().Equal("1 of 3 tricks without a swipe");
    }

    [Test]
    public void Steering_that_no_phone_sends_does_not_stop_the_report()
    {
        var replay = new Replay(new RunSetup { Seed = 1 });
        replay.Steering.AddRange([int.MinValue, int.MaxValue, int.MinValue]);
        BotSigns.Of(replay).Should().Equal("steers without a finger in 3 of 3 steps");
    }

    [Test]
    public void Even_steering_is_a_sign_only_if_it_is_long_and_fast()
    {
        Steered(BotSigns.EvenSteps - 1, 100).Should().BeEmpty();
        Steered(BotSigns.EvenSteps, 100).Should().Equal("steers at one speed for 0.25 s");
        Steered(BotSigns.EvenSteps, -100).Should().Equal("steers at one speed for 0.25 s");
        Steered(1000, 59).Should().BeEmpty("a slow finger can move by the same few pixels in every frame");

        static List<string> Steered(int steps, int units)
        {
            var replay = new Replay(new RunSetup { Seed = 1 });
            replay.Inputs.Add(new(0, InputKind.FingerDown, 0, true));
            for (int i = 0; i < steps; i++) replay.Steering.Add(units);
            return BotSigns.Of(replay);
        }
    }

    [Test]
    public void A_replay_of_other_rules_is_not_judged() =>
        FluentActions.Invoking(() => BotSigns.Of(new Replay(new RunSetup { RulesVersion = GameConfig.RulesVersion - 1 }))).Should().Throw<NotSupportedException>();

    private static Replay Ride(string kind, uint seed) => DailyBot.Ride(kind, seed, kind == DailyChallenge.OneHeart ? 1000 : int.MaxValue);

    /// <summary>The same run with one finger that always steers and another that swipes for each trick.</summary>
    private static Replay WithFingers(Replay bot)
    {
        var replay = new Replay(bot.Setup);
        replay.Steering.AddRange(bot.Steering);
        replay.Inputs.Add(new(0, InputKind.FingerDown, 0, true));
        foreach (var trick in bot.Inputs)
            replay.Inputs.AddRange([new(trick.Step, InputKind.FingerDown, 1), new(trick.Step, InputKind.SwipeStart, 1), trick, new(trick.Step, InputKind.FingerUp, 1)]);
        return replay;
    }

    /// <summary>A run straight down the slope until a little after the first ramp it meets.</summary>
    private static Replay UpToTakeOff(out int air)
    {
        for (uint seed = 1; ; seed++)
        {
            var replay = new Replay(new RunSetup { Seed = seed });
            var config = replay.Setup.CreateConfig();
            var sim = new Simulation(config, replay.Setup.CreateTrack(config));
            while (sim.State == RiderState.Ground && sim.Distance < 300) { sim.Step(0); replay.Steering.Add(0); }
            air = replay.Steering.Count;
            if (sim.State != RiderState.Air || air < 30) continue;
            replay.Steering.AddRange(new int[10]);
            return replay;
        }
    }
}
