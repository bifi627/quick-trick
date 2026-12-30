using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// The challenge of one day: one goal with three marks, and a medal for each mark reached. The rules are in docs/design/rules-spec.md, "Daily runs".
    /// The marks change nothing in the run itself, so a replay needs only <see cref="Id"/> and <see cref="Seed"/>.
    /// </summary>
    public sealed class DailyChallenge
    {
        /// <summary>As many coins as possible before a finish line.</summary>
        public const string CoinHunt = "coin-hunt";

        public readonly string Id; // in RunSetup.ChallengeId: which kind it is
        public readonly uint Seed; // of the track
        /// <summary>What each medal takes, lowest first.</summary>
        public readonly IReadOnlyList<int> Marks;

        public DailyChallenge(string id, uint seed, params int[] marks)
        {
            RulesOf(id); // refuses an unknown one
            if (marks.Length != 3 || marks[0] <= 0 || marks[1] <= marks[0] || marks[2] <= marks[1])
                throw new ArgumentException("A daily challenge needs three marks above 0, each higher than the one before.");
            Id = id;
            Seed = seed;
            Marks = (int[])marks.Clone();
        }

        public RunSetup CreateSetup() => new RunSetup { Mode = RunSetup.Daily, Seed = Seed, ChallengeId = Id };

        /// <summary>
        /// The rules of a kind of daily challenge. Its one goal only counts: 1 is the least that is worth anything, the marks are the challenge's.
        /// A change here needs a higher <see cref="GameConfig.RulesVersion"/>.
        /// </summary>
        /// <exception cref="NotSupportedException">This version does not have it.</exception>
        public static RunRules RulesOf(string id) => id switch
        {
            CoinHunt => new RunRules(finishAt: 1500, goals: new[] { new Goal(GoalKind.Coins, 1) }),
            _ => throw new NotSupportedException($"Unknown daily challenge '{id}'."),
        };

        /// <summary>The medals this run has won, 0 to 3. None before the finish line, and none after a game over.</summary>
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
