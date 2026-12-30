using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// What happened in one run, counted from the rules' events. Shown on the end screen, kept in the run log and sent
    /// back by playtesters. Public fields, because Unity's JSON serializer only sees those; renaming one breaks old logs.
    /// </summary>
    [Serializable]
    public sealed class RunRecord
    {
        public string Date = "";    // UTC, ISO 8601; set by whoever saves the record
        public string Version = ""; // of the app
        public uint Seed;           // of the track
        public string Controls = "split";
        public string Tricks = "grab,spin,flip"; // unlocked in this run

        public int Score;
        public int TrickPoints;     // banked combos: tricks and rails
        public int CoinPoints;      // coins and line bonuses
        public int Metres;
        public int Seconds;
        public int Jumps;
        public int PerfectHits;
        public int Clean;           // clean landings with at least one trick
        public int Sloppy;
        public int Bails;
        public int Crashes;
        public int TricksLanded;
        public int LongestCombo;
        public int BestJump;        // points of one combo
        public int Rails;           // ridden
        public int Coins;
        public int FullLines;
        public string EndedBy = ""; // "Bail", or the obstacle hit; empty at a finish line
        public double ShortBy;      // after a bail: seconds of air that were missing

        /// <summary>Counts the events of one or more steps. Each event must be passed exactly once.</summary>
        public void Add(IReadOnlyList<GameEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                GameEvent e = events[i];
                switch (e.Type)
                {
                    case EventType.Launch:
                        Jumps++;
                        if (e.Quality == HitQuality.Perfect) PerfectHits++;
                        break;
                    case EventType.Grind: Rails++; break;
                    case EventType.Land:
                        if (e.Count > 0) Clean++;
                        TrickPoints += e.Score;
                        TricksLanded += e.Count;
                        LongestCombo = Math.Max(LongestCombo, e.Count);
                        BestJump = Math.Max(BestJump, e.Score);
                        break;
                    case EventType.Sloppy: Sloppy++; break;
                    case EventType.Bail:
                        Bails++;
                        EndedBy = "Bail";
                        ShortBy = e.Short;
                        break;
                    case EventType.Crash:
                        Crashes++;
                        EndedBy = e.What.ToString();
                        ShortBy = 0;
                        break;
                    case EventType.Coin: Coins++; break;
                    case EventType.Line: FullLines++; break;
                    case EventType.Finish: // what happened on the way did not end the run
                        EndedBy = "";
                        ShortBy = 0;
                        break;
                }
            }
        }

        /// <summary>Takes the totals from a run that is over.</summary>
        public void Finish(Simulation run)
        {
            Score = (int)run.Score;
            Metres = (int)run.Distance;
            Seconds = (int)run.Time;
            // The rules give a point per metre; what is neither that nor from tricks came from coins.
            CoinPoints = (int)Math.Round(run.Score - run.Distance) - TrickPoints;
        }
    }
}
