using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Game.Core
{
    /// <summary>Everything that decides a run apart from the player's inputs.</summary>
    public sealed class RunSetup
    {
        public const string Endless = "endless";
        public const string Quest = "quest"; // a run of the challenge in ChallengeId, which decides track, numbers and rules
        public const string Daily = "daily"; // a run of a DailyChallenge: ChallengeId decides the rules, Seed the track

        public string Mode = Endless;
        public uint Seed; // of the track; not used in a quest run, whose challenge brings its own track
        public int RulesVersion = GameConfig.RulesVersion;
        /// <summary>The run starts at the speed a normal run has after this many metres. 0 is a normal run; more is a test run.</summary>
        public double StartMetres;
        public string Tricks = "grab,spin,flip"; // unlocked, written as in RunRecord
        public string TicketId = "";    // empty until the server hands them out
        public string ChallengeId = ""; // the challenge a quest run plays, see Quests, or the kind of a daily one

        /// <summary>The numbers this run is played with.</summary>
        public GameConfig CreateConfig()
        {
            if (Mode == Quest) return Quests.Find(ChallengeId).CreateConfig();
            var config = Mode == Daily ? DailyChallenge.ConfigOf(ChallengeId) : new GameConfig();
            if (StartMetres > 0)
            {
                double start = config.CruiseAt(StartMetres), wider = Math.Sqrt(start / config.BaseSpeed);
                config.RowGapMin *= wider; // the gaps between rows as they are at that speed
                config.RowGapMax *= wider;
                config.BaseSpeed = start;
            }
            return config;
        }

        public ITrackSource CreateTrack(GameConfig config) => Mode switch
        {
            Quest => Quests.Find(ChallengeId).CreateTrack(),
            Daily => DailyChallenge.TrackOf(ChallengeId, Seed, config),
            _ => new RowTrack(new SeededRandom(Seed), config),
        };

        /// <summary>What the run allows and when it ends.</summary>
        public RunRules CreateRules() => Mode switch
        {
            Quest => Quests.Find(ChallengeId).Rules,
            Daily => DailyChallenge.RulesOf(ChallengeId),
            _ => new RunRules(),
        };
    }

    /// <summary>
    /// What a finger or a swipe did. The numbers are part of the file format. The first four are the values of
    /// <see cref="Trick"/>, each a call of <see cref="Simulation.QueueTrick"/>. The rest do not touch the rules:
    /// they are kept to tell a thumb from a bot later.
    /// </summary>
    public enum InputKind { Grab, SpinLeft, SpinRight, Flip, FingerDown, FingerUp, SwipeStart }

    public readonly struct ReplayInput
    {
        /// <summary>How many steps the run had taken when this happened.</summary>
        public readonly int Step;
        public readonly InputKind Kind;
        /// <summary>Finger events: which finger, 0 to 15. The same from down to up, then free for the next touch. 0 for tricks.</summary>
        public readonly int Finger;
        /// <summary>Finger events: the touch began in the steering zone, not in the trick zone above it. False for tricks.</summary>
        public readonly bool Steers;

        public ReplayInput(int step, InputKind kind, int finger = 0, bool steers = false)
        {
            Step = step;
            Kind = kind;
            Finger = finger;
            Steers = steers;
        }
    }

    /// <summary>
    /// A run as its setup and inputs, which is enough to play it again exactly. The format is in docs/architecture.md, "Replays".
    /// </summary>
    public sealed class Replay
    {
        /// <summary>Steering is counted in this fraction of a slope half-width, about half a millimetre.</summary>
        public const double SteerUnit = 1.0 / 8192;

        private const byte FormatVersion = 1;
        private const int MaxBytes = 4 << 20; // unpacked: hours of play. A small file can unpack to gigabytes.
        private const double MaxStartMetres = 100000; // far beyond the test menu; an endless one would never finish its first step

        public readonly RunSetup Setup;
        /// <summary>The steering of each step, in <see cref="SteerUnit"/>.</summary>
        public readonly List<int> Steering = new List<int>();
        /// <summary>In the order they happened.</summary>
        public readonly List<ReplayInput> Inputs = new List<ReplayInput>();

        /// <summary>
        /// <see cref="Simulation.StateHash"/> at the end of the run, as the recording device computed it. 0 while the run is not over.
        /// Only a claim: whoever checks a replay compares it with the hash of their own <see cref="Play"/>.
        /// </summary>
        public ulong EndHash;

        public Replay(RunSetup setup)
        {
            Setup = setup;
        }

        /// <summary>Plays the run again and returns its end state and record (without date and app version, which a replay does not know).</summary>
        /// <param name="rules">Those of the day's challenge, see <see cref="DailyChallenge.CreateRules"/>. Null: what the setup says, which is all but a daily run's third mark.</param>
        /// <exception cref="NotSupportedException">The run was made with other rules or a mode or daily challenge this version does not have.</exception>
        public (Simulation End, RunRecord Record) Play(RunRules? rules = null)
        {
            if (Setup.RulesVersion != GameConfig.RulesVersion)
                throw new NotSupportedException($"The replay has rules version {Setup.RulesVersion}, this is {GameConfig.RulesVersion}.");
            if (Setup.Mode != RunSetup.Endless && Setup.Mode != RunSetup.Daily) throw new NotSupportedException($"Unknown mode '{Setup.Mode}'.");

            GameConfig config = Setup.CreateConfig();
            var sim = new Simulation(config, Setup.CreateTrack(config), rules ?? Setup.CreateRules());
            var record = new RunRecord { Seed = Setup.Seed, Tricks = Setup.Tricks };
            int next = 0;
            for (int step = 0; step <= Steering.Count; step++)
            {
                for (; next < Inputs.Count && Inputs[next].Step == step; next++)
                    if (Inputs[next].Kind <= InputKind.Flip) sim.QueueTrick((Trick)Inputs[next].Kind);
                if (step == Steering.Count) break;
                sim.Step(Steering[step] * SteerUnit);
                record.Add(sim.Events);
                sim.Events.Clear();
            }
            record.Finish(sim);
            return (sim, record);
        }

        public byte[] Encode()
        {
            var file = new MemoryStream();
            file.WriteByte(FormatVersion);
            using (var zip = new GZipStream(file, CompressionLevel.Optimal))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(Setup.Mode);
                writer.Write(Setup.Seed);
                writer.Write(Setup.RulesVersion);
                writer.Write(Setup.StartMetres);
                writer.Write(Setup.Tricks);
                writer.Write(Setup.TicketId);
                writer.Write(Setup.ChallengeId);
                WriteNumber(writer, (uint)Steering.Count);
                foreach (int units in Steering) WriteNumber(writer, (uint)((units << 1) ^ (units >> 31))); // zigzag: small numbers of either sign stay short
                WriteNumber(writer, (uint)Inputs.Count);
                int step = 0;
                foreach (ReplayInput input in Inputs)
                {
                    WriteNumber(writer, (uint)(input.Step - step));
                    writer.Write((byte)((int)input.Kind | (input.Steers ? 8 : 0) | input.Finger << 4));
                    step = input.Step;
                }
                writer.Write(EndHash);
            }
            return file.ToArray();
        }

        /// <exception cref="InvalidDataException">Not a replay, or a damaged one.</exception>
        public static Replay Decode(byte[] file)
        {
            if (file.Length == 0 || file[0] != FormatVersion) throw new InvalidDataException("Not a replay, or of an unknown format version.");
            try
            {
                var data = new MemoryStream();
                using (var zip = new GZipStream(new MemoryStream(file, 1, file.Length - 1), CompressionMode.Decompress))
                {
                    var buffer = new byte[8192];
                    for (int read; (read = zip.Read(buffer, 0, buffer.Length)) > 0;)
                    {
                        data.Write(buffer, 0, read);
                        if (data.Length > MaxBytes) throw new InvalidDataException("The replay is too long.");
                    }
                }
                data.Position = 0;
                var reader = new BinaryReader(data);
                var replay = new Replay(new RunSetup
                {
                    Mode = reader.ReadString(),
                    Seed = reader.ReadUInt32(),
                    RulesVersion = reader.ReadInt32(),
                    StartMetres = reader.ReadDouble(),
                    Tricks = reader.ReadString(),
                    TicketId = reader.ReadString(),
                    ChallengeId = reader.ReadString(),
                });
                if (!(replay.Setup.StartMetres >= 0 && replay.Setup.StartMetres <= MaxStartMetres)) throw new InvalidDataException("Bad start.");
                for (uint left = ReadNumber(reader); left > 0; left--)
                {
                    uint zigzag = ReadNumber(reader);
                    replay.Steering.Add((int)(zigzag >> 1) ^ -(int)(zigzag & 1));
                }
                long step = 0;
                for (uint left = ReadNumber(reader); left > 0; left--)
                {
                    step += ReadNumber(reader);
                    byte what = reader.ReadByte();
                    var kind = (InputKind)(what & 7);
                    if (step > replay.Steering.Count || kind > InputKind.SwipeStart || (kind <= InputKind.Flip && what > 7)) throw new InvalidDataException("Bad input.");
                    replay.Inputs.Add(new ReplayInput((int)step, kind, what >> 4, (what & 8) != 0));
                }
                replay.EndHash = reader.ReadUInt64();
                if (data.Position != data.Length) throw new InvalidDataException("Data after the end.");
                return replay;
            }
            catch (Exception e) when (e is IOException or FormatException or ArgumentException)
            {
                throw new InvalidDataException("The replay is damaged.", e);
            }
        }

        // Seven bits per byte, lowest first; the high bit says that more follow.
        private static void WriteNumber(BinaryWriter writer, uint value)
        {
            for (; value >= 0x80; value >>= 7) writer.Write((byte)(value | 0x80));
            writer.Write((byte)value);
        }

        private static uint ReadNumber(BinaryReader reader)
        {
            uint value = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte part = reader.ReadByte();
                value |= (uint)(part & 0x7F) << shift;
                if (part < 0x80) return value;
            }
            throw new InvalidDataException("Bad number.");
        }
    }

    /// <summary>Passes a live run's inputs to the rules and keeps them. A run is only replayable if all of its inputs come through here.</summary>
    public sealed class RunRecorder
    {
        private readonly Simulation sim;
        private double rest; // steering not passed on yet, less than one unit

        public Replay Replay { get; }

        public RunRecorder(Simulation sim, RunSetup setup)
        {
            this.sim = sim;
            Replay = new Replay(setup);
        }

        /// <summary>
        /// <see cref="Simulation.Step"/> with the steering rounded to <see cref="Replay.SteerUnit"/> first, so the live run and
        /// its replay see the same numbers. What is cut off counts toward the next step, so a slow finger is not lost.
        /// </summary>
        public void Step(double drag)
        {
            if (sim.State == RiderState.Over) return;
            rest += drag;
            int units = (int)Math.Round(rest / Replay.SteerUnit);
            rest -= units * Replay.SteerUnit;
            Replay.Steering.Add(units);
            sim.Step(units * Replay.SteerUnit);
            if (sim.State == RiderState.Over) Replay.EndHash = sim.StateHash();
        }

        public bool QueueTrick(Trick trick)
        {
            Note((InputKind)trick, 0, false);
            return sim.QueueTrick(trick);
        }

        /// <summary>Keeps what a finger did. Nothing after the end of the run is kept.</summary>
        /// <param name="finger">See <see cref="ReplayInput.Finger"/>. The file has room for 16.</param>
        public void Note(InputKind kind, int finger, bool steers)
        {
            if (sim.State != RiderState.Over) Replay.Inputs.Add(new ReplayInput(Replay.Steering.Count, kind, Math.Min(finger, 15), steers));
        }
    }
}
