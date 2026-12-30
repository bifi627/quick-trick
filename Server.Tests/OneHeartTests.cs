using System.Collections.Concurrent;
using AwesomeAssertions;
using Game.Core;

namespace Server.Tests;

/// <summary>The tracks of a One Heart (docs/server.md, "Daily challenge"). Needs no Docker.</summary>
public class OneHeartTests
{
    [Test]
    public void On_most_tracks_the_bot_reaches_the_third_mark_and_the_others_are_refused()
    {
        const int Seeds = 100;
        var made = new ConcurrentBag<(uint Seed, DailyChallenge? Challenge, Simulation End)>();
        Parallel.For(1, Seeds + 1, i =>
        {
            uint seed = (uint)i;
            var ride = Replay.Decode(OneHeart.Ride(seed).Encode());
            made.Add((seed, OneHeart.Make(ride), ride.Play(DailyChallenge.RulesOf(DailyChallenge.OneHeart, 3000)).End));
        });

        foreach (var (seed, challenge, end) in made)
        {
            if (challenge is null) { end.Hearts.Should().Be(0, $"seed {seed} is refused for a reason"); continue; }
            end.Hearts.Should().Be(1, $"seed {seed}");
            end.Distance.Should().BeGreaterThanOrEqualTo(3000, $"seed {seed}");
            challenge.Marks.Should().Equal(500, 1500, 3000);
        }
        int refused = made.Count(m => m.Challenge is null);
        TestContext.Out.WriteLine($"{Seeds} tracks, {refused} refused. 3,000 m take {made.Where(m => m.Challenge is not null).Average(m => m.End.Time):0} s");
        refused.Should().BeLessThan(Seeds / 5, "the next seed is usually a good one");
    }
}
