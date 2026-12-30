using System.Collections.Concurrent;
using AwesomeAssertions;
using Game.Core;

namespace Server.Tests;

/// <summary>The planner of the daily challenge (docs/server.md, "Daily challenge"). Needs no Docker.</summary>
public class CoinHuntTests
{
    [TestCase(105, new[] { 50, 80, 100 })] // 110 is more than it got
    [TestCase(97, new[] { 40, 70, 90 })]
    [TestCase(100, new[] { 50, 80, 100 })] // 45 and 75 are halfway: up
    [TestCase(39, new[] { 20, 30, 30 })]  // 39 would be 40, which nobody reached
    [TestCase(20, new[] { 10, 20, 20 })]
    [TestCase(9, new[] { 0, 0, 0 })]
    public void Marks_are_round_shares_of_what_the_bot_collected(int coins, int[] marks)
    {
        bool good = marks.Distinct().Count() == 3;
        CoinHunt.Marks(coins).Should().BeEquivalentTo(good ? marks : null, o => o.WithStrictOrdering());
    }

    [Test]
    public void Marks_are_round_and_different_and_never_above_what_the_bot_collected()
    {
        for (int coins = 0; coins <= 300; coins++)
        {
            if (CoinHunt.Marks(coins) is not { } marks) { coins.Should().BeLessThan(CoinHunt.FewestCoins); continue; }
            marks.Should().OnlyContain(mark => mark > 0 && mark % 10 == 0 && mark <= coins).And.BeInAscendingOrder().And.OnlyHaveUniqueItems();
        }
    }

    [Test]
    public void On_many_tracks_the_bot_reaches_the_third_mark_with_all_hearts_left()
    {
        const int Seeds = 300;
        var made = new ConcurrentBag<(uint Seed, DailyChallenge? Challenge, int Coins, int Hearts, int OnTrack)>();
        Parallel.For(1, Seeds + 1, i =>
        {
            uint seed = (uint)i;
            var ride = Replay.Decode(CoinHunt.Ride(seed).Encode());
            var (end, _) = ride.Play();
            made.Add((seed, CoinHunt.Make(ride), end.GoalCounts[0], end.Hearts, CoinsOnTrack(seed)));
        });

        foreach (var (seed, challenge, coins, hearts, _) in made)
        {
            if (challenge is null) { (coins < CoinHunt.FewestCoins || hearts < 3).Should().BeTrue($"seed {seed} is refused for a reason"); continue; }
            hearts.Should().Be(3, $"seed {seed}");
            coins.Should().BeGreaterThanOrEqualTo(challenge.Marks[2], $"seed {seed}");
            challenge.Seed.Should().Be(seed);
        }
        int refused = made.Count(m => m.Challenge is null), hurt = made.Count(m => m.Hearts < 3);
        TestContext.Out.WriteLine($"{Seeds} tracks, {refused} refused, a heart lost on {hurt}");
        TestContext.Out.WriteLine($"coins of the bot: {Spread(made.Select(m => m.Coins))}");
        TestContext.Out.WriteLine($"percent of all on the track: {Spread(made.Select(m => 100 * m.Coins / m.OnTrack))}");
        foreach (var marks in made.Where(m => m.Challenge is not null).GroupBy(m => string.Join(" / ", m.Challenge!.Marks)).OrderByDescending(g => g.Count()))
            TestContext.Out.WriteLine($"{marks.Count(),4} x {marks.Key}");
        refused.Should().BeLessThan(Seeds / 2, "the next seed is usually a good one");
    }

    [Test]
    public void The_bot_takes_ramps_and_rails()
    {
        const uint FirstDay = 283407000; // the challenge of 30 December 2026; the first player to try it got 93 coins, and a bot that stayed on the snow 81
        var (end, record) = CoinHunt.Ride(FirstDay).Play();
        record.Rails.Should().BePositive();
        record.Jumps.Should().BePositive();
        end.GoalCounts[0].Should().BeGreaterThan(100);
        CoinHunt.Make(FirstDay)!.Marks.Should().Equal(50, 80, 110);
    }

    [Test]
    public void The_same_seed_makes_the_same_challenge()
    {
        CoinHunt.Ride(7).EndHash.Should().Be(CoinHunt.Ride(7).EndHash);
        CoinHunt.Make(7).Should().BeEquivalentTo(CoinHunt.Make(7), o => o.IncludingFields());
    }

    private static int CoinsOnTrack(uint seed)
    {
        var objects = new List<TrackObject>();
        new RowTrack(new SeededRandom(seed), new GameConfig()).Extend(1500, objects);
        return objects.Count(o => o.Type == ObjectType.Coin && o.Z <= 1500);
    }

    private static string Spread(IEnumerable<int> values)
    {
        var v = values.Order().ToList();
        return $"lowest {v[0]}, p10 {v[v.Count / 10]}, median {v[v.Count / 2]}, p90 {v[v.Count * 9 / 10]}, highest {v[^1]}";
    }
}
