using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// The challenge of one day: one goal with three marks, and a medal for each mark reached. The rules are in docs/design/rules-spec.md, "Daily runs".
    /// A replay holds only <see cref="Id"/> and <see cref="Seed"/>. Whoever plays it again needs <see cref="CreateRules"/>, because the third mark can end the run.
    /// </summary>
    public sealed class DailyChallenge
    {
        /// <summary>As many coins as possible before a finish line.</summary>
        public const string CoinHunt = "coin-hunt";
        /// <summary>As many points from combos as possible in a minute.</summary>
        public const string TrickJam = "trick-jam";
        /// <summary>As far as possible with a single heart.</summary>
        public const string OneHeart = "one-heart";

        public readonly string Id; // in RunSetup.ChallengeId: which kind it is
        public readonly uint Seed; // of the track
        /// <summary>What each medal takes, lowest first.</summary>
        public readonly IReadOnlyList<int> Marks;

        public DailyChallenge(string id, uint seed, params int[] marks)
        {
            if (marks.Length != 3 || marks[0] <= 0 || marks[1] <= marks[0] || marks[2] <= marks[1])
                throw new ArgumentException("A daily challenge needs three marks above 0, each higher than the one before.");
            RulesOf(id, marks[2]); // refuses an unknown one
            Id = id;
            Seed = seed;
            Marks = (int[])marks.Clone();
        }

        public RunSetup CreateSetup() => new RunSetup { Mode = RunSetup.Daily, Seed = Seed, ChallengeId = Id };

        /// <summary>The rules of its runs.</summary>
        public RunRules CreateRules() => RulesOf(Id, Marks[2]);

        /// <summary>
        /// The rules of a kind of daily challenge. Its one goal only counts: 1 is the least that is worth anything, the marks are the challenge's.
        /// A change here needs a higher <see cref="GameConfig.RulesVersion"/>.
        /// </summary>
        /// <param name="third">The third mark, which ends a run on time and is the finish line of one on distance. Without it such a run goes on.</param>
        /// <exception cref="NotSupportedException">This version does not have it.</exception>
        public static RunRules RulesOf(string id, int third = int.MaxValue) => id switch
        {
            CoinHunt => new RunRules(finishAt: 1500, goals: new[] { new Goal(GoalKind.Coins, 1) }),
            TrickJam => new RunRules(seconds: 60, enough: third, goals: new[] { new Goal(GoalKind.Points, 1) }),
            OneHeart => new RunRules(finishAt: third, gameOverCounts: true, goals: new[] { new Goal(GoalKind.Metres, 1) }),
            _ => throw new NotSupportedException($"Unknown daily challenge '{id}'."),
        };

        /// <summary>The numbers of a kind: those of an endless run, but a One Heart has its own.</summary>
        public static GameConfig ConfigOf(string id)
        {
            var config = new GameConfig();
            if (id != OneHeart) return config;
            config.Hearts = 1;
            config.BaseSpeed = 28;
            config.MaxSpeed = 34; // at 750 m, and no faster after that
            config.LateGain = 0;
            config.RowGapMin = 13;
            config.RowGapMax = 20;
            config.RampRows = config.RailRows = 0; // nothing to get away from the obstacles with
            return config;
        }

        /// <summary>The track of a kind: that of an endless run, but the one of a One Heart gets more crowded up to where its speed stops rising.</summary>
        public static ITrackSource TrackOf(string id, uint seed, GameConfig config) =>
            id == OneHeart ? new RowTrack(new SeededRandom(seed), config, crowding: 0.0007, crowdedAt: 750) : new RowTrack(new SeededRandom(seed), config);

        /// <summary>The medals this run has won, 0 to 3. None before its end, and after a game over only in a <see cref="OneHeart"/>.</summary>
        public int Medals(Simulation run)
        {
            int medals = 0;
            if (run.Completed)
                foreach (int mark in Marks)
                    if (run.GoalCounts[0] >= mark) medals++;
            return medals;
        }
    }
}
