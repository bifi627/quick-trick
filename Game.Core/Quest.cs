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
        /// <summary>Clean landings of a combo with at least <see cref="Goal.AtLeast"/> tricks in it.</summary>
        Combo,
        /// <summary>Clean landings of a combo with a trick in it, banked at a multiplier of at least <see cref="Goal.AtLeast"/>.</summary>
        Multiplier,
        /// <summary>Points banked by combos. Coins and metres are not banked.</summary>
        Points,
        /// <summary>Metres from the start. No event tells them, so <see cref="Simulation"/> counts them itself.</summary>
        Metres,
    }

    /// <summary>What to tell the player: the key of a text and the numbers in it. The app has the text in each language (Texts.json).</summary>
    public sealed class Message
    {
        public readonly string Key;
        public readonly int[] Numbers;

        public Message(string key, params int[] numbers)
        {
            Key = key;
            Numbers = numbers;
        }
    }

    /// <summary>One countable condition over what happens in runs. Knows only events, and whoever uses it keeps the count.</summary>
    public sealed class Goal
    {
        public readonly GoalKind Kind;
        /// <summary>How many it takes.</summary>
        public readonly int Count;
        /// <summary>CleanLanding: which one. A spin counts only in this direction.</summary>
        public readonly Trick Trick;
        /// <summary>Combo: tricks. Multiplier: the multiplier.</summary>
        public readonly int AtLeast;

        public Goal(GoalKind kind, int count, Trick trick = default, int atLeast = 0)
        {
            Kind = kind;
            Count = count;
            Trick = trick;
            AtLeast = atLeast;
        }

        /// <summary>What the player reads, such as "1 / 3 clean Grabs": the count, <see cref="Count"/> and <see cref="AtLeast"/>. Null for a plain count, which the app shows with an icon for its <see cref="Kind"/>.</summary>
        /// <param name="count">How many there are so far.</param>
        public Message? Sentence(int count) => Kind switch
        {
            GoalKind.Coins or GoalKind.Ramps or GoalKind.Points or GoalKind.Metres => null,
            GoalKind.Combo => new Message("goal-combo", count, Count, AtLeast),
            GoalKind.Multiplier => new Message("goal-multiplier", count, Count, AtLeast),
            _ => new Message(Trick switch { Trick.SpinLeft => "goal-clean-spin-left", Trick.SpinRight => "goal-clean-spin-right", Trick.Flip => "goal-clean-flip", _ => "goal-clean-grab" }, count, Count),
        };

        /// <summary>How much this event adds toward <see cref="Count"/>: 0 or 1, or the points it banked.</summary>
        public int Adds(GameEvent e)
        {
            if (Kind == GoalKind.Points) return e.Type == EventType.Land ? e.Score : 0;
            return Counts(e) ? 1 : 0;
        }

        private bool Counts(GameEvent e)
        {
            switch (Kind)
            {
                case GoalKind.Metres: return false;
                case GoalKind.Coins: return e.Type == EventType.Coin;
                case GoalKind.Ramps: return e.Type == EventType.Launch;
                case GoalKind.CleanLanding: return e.Type == EventType.Land && (e.Tricks & 1 << (int)Trick) != 0;
                case GoalKind.Combo: return e.Type == EventType.Land && e.Count >= AtLeast;
                case GoalKind.Multiplier: return e.Type == EventType.Land && e.Count > 0 && e.Multiplier >= AtLeast;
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
        /// <summary>The run ends here and the goals are judged. Without this and <see cref="Seconds"/> it ends as soon as all goals are met, if it has any.</summary>
        public readonly double FinishAt;
        /// <summary>The run ends after this many seconds and the goals are judged. A combo that is open then may still land and counts.</summary>
        public readonly double Seconds;
        /// <summary>The run ends as soon as its first goal gets this far, even before the finish line or the end of the time.</summary>
        public readonly int Enough;
        /// <summary>False: a bail or crash happens as always, but the heart stays.</summary>
        public readonly bool HeartLoss;
        /// <summary>True: the goals are judged after a game over too, because that is how the run is meant to end.</summary>
        public readonly bool GameOverCounts;
        /// <summary>False: the rider goes through everything they would crash into. For the art test scene, which also changes it during a run.</summary>
        public bool Crashes = true;
        public readonly IReadOnlyList<Goal> Goals;
        private readonly Trick[]? tricks;

        /// <param name="tricks">The tricks the run allows; null for all.</param>
        public RunRules(double finishAt = double.PositiveInfinity, bool heartLoss = true, Trick[]? tricks = null, Goal[]? goals = null,
            double seconds = double.PositiveInfinity, int enough = int.MaxValue, bool gameOverCounts = false)
        {
            FinishAt = finishAt;
            Seconds = seconds;
            Enough = enough;
            HeartLoss = heartLoss;
            GameOverCounts = gameOverCounts;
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
        // Swiping above the steering zone, in the air. Each does its trick: see Prompt.Trick.
        SwipeUp,
        SwipeLeft,
        SwipeRight,
        SwipeDown,
    }

    /// <summary>A hint at the moment an input is needed. The app freezes the run until the player does it; the rules do not know it.</summary>
    public sealed class Prompt
    {
        /// <summary>Metres from the start. A swipe: from there on it comes in every jump without its trick, if the trick fits. Other rules for <see cref="Challenge.TeachesCombo"/> and <see cref="Challenge.TeachesMultiplier"/>.</summary>
        public readonly double At;
        /// <summary>The key of the line to show.</summary>
        public readonly string Text;
        public readonly Gesture Gesture;
        /// <summary>
        /// It asks for a trick that cannot land, to show what a bail does: in a jump far too short for the trick, while there is a
        /// multiplier to lose. Only in a challenge that teaches the multiplier, as its last prompt.
        /// </summary>
        public readonly bool ToBail;

        /// <summary>Where to steer. Also shown whenever the player tries it in the wrong place, in a challenge that asks for steering.</summary>
        public static readonly Prompt Steer = new Prompt(at: 10, "prompt-steer", Gesture.Steer);

        public Prompt(double at, string text, Gesture gesture, bool toBail = false)
        {
            At = at;
            Text = text;
            Gesture = gesture;
            ToBail = toBail;
        }

        /// <summary>The trick that a swipe does, or null for steering.</summary>
        public Trick? Trick => Gesture switch
        {
            Gesture.SwipeUp => Core.Trick.Grab,
            Gesture.SwipeLeft => Core.Trick.SpinLeft,
            Gesture.SwipeRight => Core.Trick.SpinRight,
            Gesture.SwipeDown => Core.Trick.Flip,
            _ => null,
        };
    }

    /// <summary>A single run on a track that is the same for every player, with its own rules and goals.</summary>
    public sealed class Challenge
    {
        public readonly string Id; // in RunSetup.ChallengeId. Its name is the text "challenge-" and this.
        public readonly RunRules Rules;
        /// <summary>In the order they come. The next one follows once a steer prompt was shown, or once the goal for a swipe's trick is met. Not so with <see cref="TeachesCombo"/> and <see cref="TeachesMultiplier"/>.</summary>
        public readonly IReadOnlyList<Prompt> Prompts;
        private readonly GameConfig config;
        private readonly TrackObject[]? map; // null: a generated track
        private readonly uint seed;

        /// <summary>On a map. The rules need a finish line.</summary>
        public Challenge(string id, GameConfig config, RunRules rules, TrackObject[] map, params Prompt[] prompts)
            : this(id, config, rules, prompts)
        {
            if (double.IsInfinity(rules.FinishAt)) throw new ArgumentException("A map needs a finish line.");
            this.map = map;
        }

        /// <summary>On a generated track.</summary>
        public Challenge(string id, GameConfig config, RunRules rules, uint seed, params Prompt[] prompts)
            : this(id, config, rules, prompts)
        {
            this.seed = seed;
        }

        private Challenge(string id, GameConfig config, RunRules rules, Prompt[] prompts)
        {
            if (rules.Goals.Count == 0) throw new ArgumentException("A challenge needs a goal, or it can never be completed.");
            Id = id;
            this.config = config;
            Rules = rules;
            Prompts = prompts;
            foreach (Goal goal in rules.Goals) TeachesCombo |= goal.Kind == GoalKind.Combo;
            foreach (Goal goal in rules.Goals) TeachesMultiplier |= goal.Kind == GoalKind.Multiplier;
        }

        /// <summary>Whether the goal for this trick is met. False if there is none.</summary>
        /// <param name="counts">How often each goal has happened, as in <see cref="Simulation.GoalCounts"/>.</param>
        public bool IsMet(Trick trick, IReadOnlyList<int> counts)
        {
            for (int i = 0; i < Rules.Goals.Count; i++)
                if (Rules.Goals[i].Kind == GoalKind.CleanLanding && Rules.Goals[i].Trick == trick) return counts[i] >= Rules.Goals[i].Count;
            return false;
        }

        /// <summary>
        /// True if the goals ask for several tricks in one jump. Then the swipe prompts are the tricks of one jump, in order: the first one
        /// is for a jump without a trick, the second for a jump with one, whichever that was.
        /// </summary>
        public readonly bool TeachesCombo;

        /// <summary>
        /// True if a goal asks for a multiplier. Then the prompts belong to the multiplier: the first one is for a jump at x1, the second
        /// for one at x2 and so on. Any trick of the player's own in that jump makes it unnecessary.
        /// </summary>
        public readonly bool TeachesMultiplier;

        /// <summary>Whether one of its prompts asks for this gesture.</summary>
        public bool Teaches(Gesture gesture)
        {
            foreach (Prompt prompt in Prompts)
                if (prompt.Gesture == gesture) return true;
            return false;
        }

        public GameConfig CreateConfig() => config.Clone();

        public ITrackSource CreateTrack() => map != null ? new FixedTrack(map) : new RowTrack(new SeededRandom(seed), config);
    }

    /// <summary>A part of the app that a tutorial can gate.</summary>
    public enum Feature { Endless }

    /// <summary>An ordered series of challenges. One that gates a feature is a tutorial, and only a tutorial can be skipped.</summary>
    public sealed class Quest
    {
        public readonly string Id; // Its name, with the count, is the text "quest-" and this.
        public readonly IReadOnlyList<Challenge> Challenges;

        /// <summary>The feature that stays closed until this quest is finished, or null for an ordinary quest.</summary>
        public readonly Feature? Gates;

        public Quest(string id, Challenge[] challenges, Feature? gates = null)
        {
            Id = id;
            Challenges = challenges;
            Gates = gates;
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
        /// <summary>All that a new player has to learn before the first endless run.</summary>
        public static readonly Quest Tutorial = new Quest("tutorial", new[] { Steer(), Obstacles(), Ramp(), Grab(), Spin(), Flip() }, gates: Feature.Endless);

        /// <summary>How tricks become points, up to a run as in endless.</summary>
        public static readonly Quest Combos = new Quest("combos", new[] { Combo(), Multiplier(), RealRun() });

        public static readonly IReadOnlyList<Quest> All = new[] { Tutorial, Combos };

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
            return new Challenge("steer", config, rules, map.ToArray(),
                Prompt.Steer); // half a second in, long before the first coin
        }

        /// <summary>Six rows of rocks and trees, a line of coins through one gap of each: 22 seconds, half of the coins are enough.</summary>
        private static Challenge Obstacles()
        {
            GameConfig config = FlatSpeed(20);
            var map = new List<TrackObject>();
            void Row(double z, double gap, double[] rocks, double[] trees)
            {
                CoinLine(map, config, z - 5, gap, gap);
                foreach (double x in rocks) map.Add(new TrackObject(ObjectType.Rock, x, z, config.RockHalf));
                foreach (double x in trees) map.Add(new TrackObject(ObjectType.Tree, x, z, config.TreeHalf));
            }
            Row(80, gap: 0.35, rocks: new[] { 0.0 }, trees: new double[0]);
            Row(140, gap: -0.4, rocks: new[] { 0.0, 0.4 }, trees: new double[0]);
            Row(200, gap: 0.3, rocks: new double[0], trees: new[] { -0.5, -0.05, 0.65 });
            Row(260, gap: -0.35, rocks: new[] { 0.0, -0.7 }, trees: new[] { 0.5 });
            Row(320, gap: 0.6, rocks: new[] { 0.25, -0.35 }, trees: new[] { 0.95 });
            Row(380, gap: -0.3, rocks: new[] { 0.05, 0.7 }, trees: new[] { -0.65, 0.35 });
            var rules = new RunRules(finishAt: 440, heartLoss: false, tricks: Array.Empty<Trick>(), goals: new[] { new Goal(GoalKind.Coins, 15) });
            return new Challenge("obstacles", config, rules, map.ToArray(),
                new Prompt(at: 25, "prompt-obstacles", Gesture.Steer)); // the first rock is in plain sight, nearly three seconds away
        }

        /// <summary>Five ramps, none on the line of a rider who does not steer, with coins leading onto each: 21 seconds, three ramps are enough.</summary>
        private static Challenge Ramp()
        {
            GameConfig config = FlatSpeed(20);
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 80, x: 0.4);
            RampWithCoins(map, config, z: 150, x: -0.4);
            RampWithCoins(map, config, z: 220, x: 0.5);
            RampWithCoins(map, config, z: 290, x: -0.5);
            RampWithCoins(map, config, z: 360, x: 0.35);
            var rules = new RunRules(finishAt: 420, heartLoss: false, tricks: Array.Empty<Trick>(), goals: new[] { new Goal(GoalKind.Ramps, 3) });
            return new Challenge("ramp", config, rules, map.ToArray(),
                new Prompt(at: 25, "prompt-ramp", Gesture.Steer));
        }

        /// <summary>Six ramps, the first straight ahead so that the prompt comes early: 24 seconds, half of them have to end in a clean Grab.</summary>
        private static Challenge Grab()
        {
            GameConfig config = FlatSpeed(20);
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 70, x: 0);
            RampWithCoins(map, config, z: 140, x: -0.3);
            RampWithCoins(map, config, z: 210, x: 0.3);
            RampWithCoins(map, config, z: 280, x: 0);
            RampWithCoins(map, config, z: 350, x: -0.4);
            RampWithCoins(map, config, z: 420, x: 0.4);
            var rules = new RunRules(finishAt: 480, heartLoss: false, tricks: new[] { Trick.Grab },
                goals: new[] { new Goal(GoalKind.CleanLanding, 3, Trick.Grab) });
            return new Challenge("grab", config, rules, map.ToArray(),
                new Prompt(at: 0, "prompt-grab", Gesture.SwipeUp));
        }

        /// <summary>Seven ramps, the first straight ahead: 28 seconds, two clean Spins to each side. Two fit in one jump.</summary>
        private static Challenge Spin()
        {
            GameConfig config = FlatSpeed(20);
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 70, x: 0);
            RampWithCoins(map, config, z: 140, x: 0.3);
            RampWithCoins(map, config, z: 210, x: -0.3);
            RampWithCoins(map, config, z: 280, x: 0);
            RampWithCoins(map, config, z: 350, x: 0.4);
            RampWithCoins(map, config, z: 420, x: -0.4);
            RampWithCoins(map, config, z: 490, x: 0);
            var rules = new RunRules(finishAt: 550, heartLoss: false, tricks: new[] { Trick.SpinLeft, Trick.SpinRight },
                goals: new[] { new Goal(GoalKind.CleanLanding, 2, Trick.SpinLeft), new Goal(GoalKind.CleanLanding, 2, Trick.SpinRight) });
            return new Challenge("spin", config, rules, map.ToArray(),
                new Prompt(at: 0, "prompt-spin-left", Gesture.SwipeLeft),
                new Prompt(at: 0, "prompt-spin-right", Gesture.SwipeRight));
        }

        /// <summary>
        /// Five large ramps and three small ones, the first a large one straight ahead and the last two side by side: 29 seconds, three clean Flips.
        /// A Flip fits on every large ramp, also at its edge, and on none of the small ones: they are the lowest there are.
        /// No rocks beside the large ramps, unlike in endless: this is about the air.
        /// </summary>
        private static Challenge Flip()
        {
            GameConfig config = FlatSpeed(20);
            RampDef large = config.LargeRamp, small = new RampDef(config.SmallRamp.Air * (1 - config.RampAirSpread), config.SmallRamp.Half);
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 70, x: 0, large);
            RampWithCoins(map, config, z: 145, x: 0.3, small);
            RampWithCoins(map, config, z: 210, x: -0.3, large);
            RampWithCoins(map, config, z: 285, x: 0, small);
            RampWithCoins(map, config, z: 350, x: 0.35, large);
            RampWithCoins(map, config, z: 430, x: -0.35, large);
            RampWithCoins(map, config, z: 510, x: 0.3, large);
            map.Add(new TrackObject(ObjectType.Ramp, -0.3, 510, small.Half, small.Air));
            var rules = new RunRules(finishAt: 575, heartLoss: false, tricks: new[] { Trick.Flip },
                goals: new[] { new Goal(GoalKind.CleanLanding, 3, Trick.Flip) });
            return new Challenge("flip", config, rules, map.ToArray(),
                new Prompt(at: 0, "prompt-flip", Gesture.SwipeDown));
        }

        /// <summary>
        /// Five large ramps and two medium ones, the first a large one straight ahead: 29 seconds, three landings with two tricks or more.
        /// A Spin and a Grab fit on every large ramp, also at its edge, and on a medium one unless it is hit at the edge.
        /// </summary>
        private static Challenge Combo()
        {
            GameConfig config = FlatSpeed(20);
            RampDef large = config.LargeRamp;
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 70, x: 0, large);
            RampWithCoins(map, config, z: 145, x: 0.3);
            RampWithCoins(map, config, z: 210, x: -0.3, large);
            RampWithCoins(map, config, z: 285, x: 0);
            RampWithCoins(map, config, z: 350, x: 0.35, large);
            RampWithCoins(map, config, z: 430, x: -0.35, large);
            RampWithCoins(map, config, z: 510, x: 0.2, large);
            var rules = new RunRules(finishAt: 575, heartLoss: false, goals: new[] { new Goal(GoalKind.Combo, 3, atLeast: 2) });
            return new Challenge("combo", config, rules, map.ToArray(),
                new Prompt(at: 0, "prompt-combo-spin", Gesture.SwipeLeft),
                new Prompt(at: 0, "prompt-combo-grab", Gesture.SwipeUp)); // the shortest trick: it fits after most others
        }

        /// <summary>
        /// Two medium ramps up to x3, then a low one across the whole slope where the player is asked to bail, then seven medium ones:
        /// 36 seconds. After the bail two landings lead back to x3 and two more meet the goal, which leaves room for one more bail.
        /// A Grab in every jump is enough for the points, but not without the multiplier.
        /// </summary>
        private static Challenge Multiplier()
        {
            GameConfig config = FlatSpeed(20);
            var low = new RampDef(0.6, half: 1); // nobody gets past it, and a Flip gets two thirds of its time at best: always a bail, never just sloppy
            var map = new List<TrackObject>();
            RampWithCoins(map, config, z: 70, x: 0);
            RampWithCoins(map, config, z: 135, x: 0.2);
            RampWithCoins(map, config, z: 200, x: 0, low);
            RampWithCoins(map, config, z: 265, x: -0.3);
            RampWithCoins(map, config, z: 330, x: 0);
            RampWithCoins(map, config, z: 395, x: 0.3);
            RampWithCoins(map, config, z: 460, x: 0);
            RampWithCoins(map, config, z: 525, x: -0.35);
            RampWithCoins(map, config, z: 590, x: 0.1);
            RampWithCoins(map, config, z: 655, x: -0.2);
            var rules = new RunRules(finishAt: 715, heartLoss: false,
                goals: new[] { new Goal(GoalKind.Multiplier, 2, atLeast: 3), new Goal(GoalKind.Points, 1500) });
            return new Challenge("multiplier", config, rules, map.ToArray(),
                new Prompt(at: 0, "prompt-to-x2", Gesture.SwipeUp),
                new Prompt(at: 0, "prompt-to-x3", Gesture.SwipeUp),
                new Prompt(at: 0, "prompt-at-x3", Gesture.SwipeUp),
                new Prompt(at: 0, "prompt-bail", Gesture.SwipeDown, toBail: true));
        }

        /// <summary>A run as in endless, with its numbers, hearts and rails, on a track that is always the same. It ends when the points are banked. This seed has its first rail late, at 535 m: no quest teaches rails yet.</summary>
        private static Challenge RealRun() => new Challenge("real-run", new GameConfig(),
            new RunRules(goals: new[] { new Goal(GoalKind.Points, 10000) }), seed: 1);

        private static GameConfig FlatSpeed(double speed) => new GameConfig
        {
            BaseSpeed = speed,
            MaxSpeed = speed,
            SpeedGain = 0,
            LateGain = 0,
            LevelInterval = double.PositiveInfinity, // no "faster" when nothing gets faster
        };

        /// <summary>A medium ramp. A jump off it is at most 28 m long at 20 m/s.</summary>
        private static void RampWithCoins(List<TrackObject> map, GameConfig config, double z, double x) =>
            RampWithCoins(map, config, z, x, config.MediumRamp);

        /// <summary>At 20 m/s a jump is at most 20 m long per second of the ramp's air.</summary>
        private static void RampWithCoins(List<TrackObject> map, GameConfig config, double z, double x, RampDef ramp)
        {
            CoinLine(map, config, z - 20, x, x); // ends well before the ramp's front
            map.Add(new TrackObject(ObjectType.Ramp, x, z, ramp.Half, ramp.Air));
        }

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
