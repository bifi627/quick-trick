using System.Collections.Concurrent;
using AwesomeAssertions;
using Game.Core;

namespace Server.Tests;

/// <summary>The marks of a Trick Jam (docs/server.md, "Daily challenge"). Needs no Docker.</summary>
public class TrickJamTests
{
    [TestCase(132_000, new[] { 13_000, 40_000, 79_000 })]
    [TestCase(104_900, new[] { 10_000, 31_000, 63_000 })]
    public void Marks_are_round_shares_of_the_bots_points(int points, int[] marks) => TrickJam.Marks(points).Should().Equal(marks);

    [Test]
    public void On_many_tracks_the_bot_passes_the_third_mark_with_all_hearts_left()
    {
        const int Seeds = 200;
        var made = new ConcurrentBag<(uint Seed, DailyChallenge? Challenge, int Points, int Hearts)>();
        Parallel.For(1, Seeds + 1, i =>
        {
            uint seed = (uint)i;
            var ride = Replay.Decode(TrickJam.Ride(seed).Encode());
            var (end, _) = ride.Play();
            made.Add((seed, TrickJam.Make(ride), end.GoalCounts[0], end.Hearts));
        });

        foreach (var (seed, challenge, points, hearts) in made)
        {
            if (challenge is null) { hearts.Should().BeLessThan(3, $"seed {seed} is refused for a reason"); continue; }
            hearts.Should().Be(3, $"seed {seed}");
            points.Should().BeGreaterThan(challenge.Marks[2], $"seed {seed}");
            challenge.Marks.Should().Equal(TrickJam.Marks(points)).And.OnlyContain(mark => mark >= 5000 && mark % 1000 == 0);
        }
        int refused = made.Count(m => m.Challenge is null);
        var all = made.Select(m => m.Points).Order().ToList();
        TestContext.Out.WriteLine($"{Seeds} tracks, {refused} refused. Points of the bot: lowest {all[0]}, p10 {all[Seeds / 10]}, median {all[Seeds / 2]}, p90 {all[Seeds * 9 / 10]}, highest {all[^1]}");
        refused.Should().BeLessThan(Seeds / 5, "the next seed is usually a good one");
    }

    [Test]
    public void The_same_seed_makes_the_same_challenge() =>
        TrickJam.Make(7).Should().BeEquivalentTo(TrickJam.Make(7), o => o.IncludingFields()).And.NotBeNull();
}
