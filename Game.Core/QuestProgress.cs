using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// How far the player is with a challenge or a quest. Locked: it cannot be played yet. Skipped: a tutorial that counts as finished without
    /// being done, because the player skipped it or because it got new challenges after they finished it; never a challenge.
    /// </summary>
    public enum ProgressState { Locked, Open, Skipped, Done }

    /// <summary>Which challenges the player has done and which tutorials they have finished or skipped. Only that is saved; what is open follows from it.</summary>
    public sealed class QuestProgress
    {
        private const string FinishedMark = "-"; // before the id of a finished or skipped tutorial in the saved text

        private readonly IReadOnlyList<Quest> quests;
        private readonly List<string> saved; // ids of done challenges, and of finished or skipped tutorials with the mark

        /// <param name="quests">In the order in which they open.</param>
        /// <param name="saved">What <see cref="ToString"/> gave, or empty for a new player. Unknown ids are kept.</param>
        public QuestProgress(IReadOnlyList<Quest> quests, string saved = "")
        {
            this.quests = quests;
            this.saved = new List<string>(saved.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>The first quest that is not finished, or the last one if all are.</summary>
        public Quest Current
        {
            get
            {
                foreach (Quest quest in quests)
                    if (!IsFinished(quest)) return quest;
                return quests[quests.Count - 1];
            }
        }

        /// <summary>The first challenge of the quest that is not done, or null.</summary>
        public Challenge? Next(Quest quest)
        {
            foreach (Challenge challenge in quest.Challenges)
                if (!IsDone(challenge)) return challenge;
            return null;
        }

        public ProgressState State(Quest quest) =>
            Next(quest) == null ? ProgressState.Done
            : saved.Contains(FinishedMark + quest.Id) ? ProgressState.Skipped
            : quest == Current ? ProgressState.Open
            : ProgressState.Locked;

        /// <summary>In an open quest one challenge is open, the next one; in a skipped quest all are. An unknown challenge is locked.</summary>
        public ProgressState State(string challengeId)
        {
            foreach (Quest quest in quests)
                foreach (Challenge challenge in quest.Challenges)
                {
                    if (challenge.Id != challengeId) continue;
                    if (IsDone(challenge)) return ProgressState.Done;
                    ProgressState of = State(quest);
                    return of == ProgressState.Skipped || (of == ProgressState.Open && Next(quest) == challenge) ? ProgressState.Open : ProgressState.Locked;
                }
            return ProgressState.Locked;
        }

        /// <summary>Whether the quest is done or skipped. Either opens the next one.</summary>
        public bool IsFinished(Quest quest) => Next(quest) == null || saved.Contains(FinishedMark + quest.Id);

        /// <summary>Whether every quest that gates the feature is finished.</summary>
        public bool IsOpen(Feature feature)
        {
            foreach (Quest quest in quests)
                if (quest.Gates == feature && !IsFinished(quest)) return false;
            return true;
        }

        /// <summary>Only an open tutorial can be skipped.</summary>
        public bool CanSkip(Quest quest) => quest.Gates != null && State(quest) == ProgressState.Open;

        /// <summary>How many challenges of the quest are done.</summary>
        public int CountDone(Quest quest)
        {
            int count = 0;
            foreach (Challenge challenge in quest.Challenges)
                if (IsDone(challenge)) count++;
            return count;
        }

        /// <summary>Notes that a challenge was completed. Returns its quest if that finished it. A locked challenge changes nothing.</summary>
        public Quest? Complete(string challengeId)
        {
            if (State(challengeId) != ProgressState.Open) return null;
            Quest quest = Current; // the one open challenge of an open quest is in it
            bool finished = IsFinished(quest);
            saved.Add(challengeId);
            if (finished || !IsFinished(quest)) return null;
            if (quest.Gates != null) saved.Add(FinishedMark + quest.Id); // so that a challenge added later does not close the feature again
            return quest;
        }

        /// <summary>Skips an open tutorial, which finishes it. Any other quest stays as it is.</summary>
        public void Skip(Quest quest)
        {
            if (CanSkip(quest)) saved.Add(FinishedMark + quest.Id);
        }

        /// <summary>To save: the ids with commas between, a finished or skipped tutorial's with a minus before it.</summary>
        public override string ToString() => string.Join(",", saved);

        private bool IsDone(Challenge challenge) => saved.Contains(challenge.Id);
    }
}
