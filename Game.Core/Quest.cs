using System;
using System.Collections.Generic;

namespace Game.Core
{
    // The words are defined in docs/glossary.md, the rules in docs/design/rules-spec.md, "Quest runs".

    public enum GoalKind
    {
        /// <summary>Coins picked up.</summary>
        Coins,
        /// <summary>Jumps off a ramp.</summary>
        Ramps,
        /// <summary>Clean landings of a combo with <see cref="Goal.Trick"/> in it, however often.</summary>
        CleanLanding,
    }

    /// <summary>One countable condition over what happens in runs. Knows only events, and whoever uses it keeps the count.</summary>
    public sealed class Goal
    {
        public readonly GoalKind Kind;
        /// <summary>How many it takes.</summary>
        public readonly int Count;
        /// <summary>CleanLanding: which one. A spin counts only in this direction.</summary>
        public readonly Trick Trick;

        public Goal(GoalKind kind, int count, Trick trick = default)
        {
            Kind = kind;
            Count = count;
            Trick = trick;
        }

        /// <summary>What the player reads, such as "12 / 20 coins".</summary>
        /// <param name="count">How many there are so far.</param>
        public string Progress(int count) => $"{count} / {Count} " + (Kind switch
        {
            GoalKind.Coins => "coins",
            GoalKind.Ramps => "ramps",
            _ => $"clean {(Trick == Trick.SpinLeft ? "left Spin" : Trick == Trick.SpinRight ? "right Spin" : Trick.ToString())}s",
        });

        /// <summary>Whether this event is one more toward <see cref="Count"/>.</summary>
        public bool Counts(GameEvent e)
        {
            switch (Kind)
            {
                case GoalKind.Coins: return e.Type == EventType.Coin;
                case GoalKind.Ramps: return e.Type == EventType.Launch;
                case GoalKind.CleanLanding: return e.Type == EventType.Land && (e.Tricks & 1 << (int)Trick) != 0;
                default: throw new InvalidOperationException($"Unknown goal kind {Kind}.");
            }
        }
    }

    /// <summary>
    /// What one run allows and when it ends, apart from the numbers in <see cref="GameConfig"/>. The defaults are a normal endless run.
    /// Not part of <see cref="GameConfig"/>, whose fields are pinned to <see cref="GameConfig.RulesVersion"/>.
    /// </summary>
    public sealed class RunRules
    {
        /// <summary>The run ends here and the goals are judged. Infinite: the run ends as soon as all goals are met, if it has any.</summary>
        public readonly double FinishAt;
        /// <summary>False: a bail or crash happens as always, but the heart stays.</summary>
        public readonly bool HeartLoss;
        public readonly IReadOnlyList<Goal> Goals;
        private readonly Trick[]? tricks;

        /// <param name="tricks">The tricks the run allows; null for all.</param>
        public RunRules(double finishAt = double.PositiveInfinity, bool heartLoss = true, Trick[]? tricks = null, Goal[]? goals = null)
        {
            FinishAt = finishAt;
            HeartLoss = heartLoss;
            this.tricks = tricks;
            Goals = goals ?? Array.Empty<Goal>();
        }

        public bool Allows(Trick trick) => tricks == null || Array.IndexOf(tricks, trick) >= 0;
    }

    /// <summary>What a prompt shows, and the input that ends it.</summary>
    public enum Gesture
    {
        /// <summary>Dragging left and right in the steering zone.</summary>
        Steer,
    }

    /// <summary>A hint at the moment an input is needed. The app freezes the run until the player does it; the rules do not know it.</summary>
    public sealed class Prompt
    {
        /// <summary>Metres from the start.</summary>
        public readonly double At;
        public readonly string Line;
        public readonly Gesture Gesture;

        public Prompt(double at, string line, Gesture gesture)
        {
            At = at;
            Line = line;
            Gesture = gesture;
        }
    }

    /// <summary>A single run on a track that is the same for every player, with its own rules and goals.</summary>
    public sealed class Challenge
    {
        public readonly string Id; // in RunSetup.ChallengeId
        public readonly string Name;
        public readonly RunRules Rules;
        /// <summary>In the order they come on the track.</summary>
        public readonly IReadOnlyList<Prompt> Prompts;
        private readonly GameConfig config;
        private readonly TrackObject[]? map; // null: a generated track
        private readonly uint seed;

        /// <summary>On a map. The rules need a finish line.</summary>
        public Challenge(string id, string name, GameConfig config, RunRules rules, TrackObject[] map, params Prompt[] prompts)
            : this(id, name, config, rules, prompts)
        {
            if (double.IsInfinity(rules.FinishAt)) throw new ArgumentException("A map needs a finish line.");
            this.map = map;
        }

        /// <summary>On a generated track.</summary>
        public Challenge(string id, string name, GameConfig config, RunRules rules, uint seed, params Prompt[] prompts)
            : this(id, name, config, rules, prompts)
        {
            this.seed = seed;
        }

        private Challenge(string id, string name, GameConfig config, RunRules rules, Prompt[] prompts)
        {
            if (rules.Goals.Count == 0) throw new ArgumentException("A challenge needs a goal, or it can never be completed.");
            Id = id;
            Name = name;
            this.config = config;
            Rules = rules;
            Prompts = prompts;
        }

        public GameConfig CreateConfig() => config.Clone();

        public ITrackSource CreateTrack() => map != null ? new FixedTrack(map) : new RowTrack(new SeededRandom(seed), config);
    }

    /// <summary>An ordered series of challenges with a reward at the end.</summary>
    public sealed class Quest
    {
        public readonly string Id;
        public readonly string Name;
        public readonly IReadOnlyList<Challenge> Challenges;
        /// <summary>The tricks it unlocks.</summary>
        public readonly IReadOnlyList<Trick> Reward;

        public Quest(string id, string name, Challenge[] challenges, Trick[] reward)
        {
            Id = id;
            Name = name;
            Challenges = challenges;
            Reward = reward;
        }

        /// <summary>The challenge after the one with this id. Null after the last one, and if it is not in this quest.</summary>
        public Challenge? After(string challengeId)
        {
            for (int i = 0; i < Challenges.Count - 1; i++)
                if (Challenges[i].Id == challengeId) return Challenges[i + 1];
            return null;
        }
    }

    /// <summary>The quests of the game, in order. All numbers are placeholders.</summary>
    public static class Quests
    {
        public static readonly IReadOnlyList<Quest> All = new[]
        {
            new Quest("first-steps", "First steps", new[] { Steer() }, reward: new[] { Trick.Grab }),
        };

        /// <exception cref="ArgumentException">There is no such challenge.</exception>
        public static Challenge Find(string challengeId)
        {
            foreach (Quest quest in All)
                foreach (Challenge challenge in quest.Challenges)
                    if (challenge.Id == challengeId) return challenge;
            throw new ArgumentException($"Unknown challenge '{challengeId}'.");
        }

        /// <summary>The next challenge of the same quest, or null after its last one.</summary>
        public static Challenge? After(string challengeId)
        {
            foreach (Quest quest in All)
                if (quest.After(challengeId) is Challenge next) return next;
            return null;
        }

        /// <summary>Nothing but coins, all beside the line of a rider who does not steer: 23 seconds, half of the coins are enough.</summary>
        private static Challenge Steer()
        {
            GameConfig config = FlatSpeed(20);
            var map = new List<TrackObject>();
            CoinLine(map, config, z: 60, from: 0.3, to: 0.3);
            CoinLine(map, config, z: 110, from: -0.3, to: -0.3);
            CoinLine(map, config, z: 160, from: 0.5, to: 0.5);
            CoinLine(map, config, z: 210, from: -0.5, to: -0.5);
            CoinLine(map, config, z: 260, from: -0.6, to: -0.2);
            CoinLine(map, config, z: 310, from: 0.2, to: 0.6);
            CoinLine(map, config, z: 360, from: -0.7, to: -0.7);
            CoinLine(map, config, z: 410, from: 0.7, to: 0.7);
            var rules = new RunRules(finishAt: 460, heartLoss: false, tricks: Array.Empty<Trick>(), goals: new[] { new Goal(GoalKind.Coins, 20) });
            return new Challenge("steer", "Steer", config, rules, map.ToArray(),
                new Prompt(at: 10, "Drag left and right down here", Gesture.Steer)); // half a second in, long before the first coin
        }

        private static GameConfig FlatSpeed(double speed) => new GameConfig
        {
            BaseSpeed = speed,
            MaxSpeed = speed,
            SpeedGain = 0,
            LateGain = 0,
            LevelInterval = double.PositiveInfinity, // no "faster" when nothing gets faster
        };

        private static void CoinLine(List<TrackObject> map, GameConfig config, double z, double from, double to)
        {
            const int count = 5;
            const double spacing = 2.4;
            for (int i = 0; i < count; i++)
                map.Add(new TrackObject(ObjectType.Coin, from + (to - from) * i / (count - 1), z + i * spacing, config.CoinHalf,
                    line: (int)z, lineSize: count)); // where it starts is an id no other line has
        }
    }
}
