# Glossary

The words this project uses for runs, quests and tasks, agreed with the Owner in December 2026. When code, docs, issues or pull requests talk about runs, quests and tasks, they use these words with exactly these meanings. The rules' own words (clean, sloppy, bail, combo, multiplier) are defined in `docs/design/rules-spec.md`.

Quest mode is being built under issue #16: the tutorial teaches steering, ramps and all three tricks, the Combos quest teaches how tricks become points, and progress is saved. Tasks are defined here and not planned yet.

| Term | Meaning |
| --- | --- |
| **Run** | One play from start to end, in one mode. |
| **Mode** | `endless`, `quest` or `daily`. Decides which track a run gets and where its result goes. A quest or daily run never counts for the endless run log, the personal best or the leaderboard. |
| **Track** | What the rider rides on. Either a **map** (hand-built, fixed objects, ends at a finish line) or **generated** (from the generator and a seed). |
| **Predefined track** | A track that is the same for every player: a map, or a generated track with a fixed seed. |
| **Goal** | One countable condition over what happens in runs: "collect 10 coins", "land 5 clean Grabs", "bank 3,000 points". The building block of challenges and tasks. |
| **Challenge** | A single run on a predefined track with one or more goals. All goals must be met in that run, otherwise the player plays it again; a daily challenge has marks instead (next row). `RunSetup.ChallengeId` is the field for the challenge a quest run plays, and for the kind of a daily one. Each challenge sets its own rules: hearts, allowed tricks, speed. The track is predefined so that the challenge is the same for every player. |
| **Daily challenge** | One challenge per day, the same for every player, with one goal and three marks. Can be repeated as often as the player likes; the best run of the day counts. The kinds are **Coin Hunt**, coins before a finish line, **Trick Jam**, points from combos in 60 seconds, and **One Heart**, metres until the first bail or crash. |
| **Mark** | A number that the goal of a daily challenge has to reach for a medal. Three per challenge, each higher than the one before. |
| **Streak** | Days in a row with at least one medal, each won on the day itself. A missed day can still be played until its week (Monday to Sunday) is over, but its medals only count for the total. |
| **Medal** | What a reached mark gives, so a daily challenge has up to three. Medals have no colours, are only counted, and only the server grants them. |
| **Quest** | An ordered series of challenges that may give a reward. A quest opens when the one before it is finished. Only a tutorial can be skipped. |
| **Balance** | The coins a player has: all from their ranked endless runs. Only the server counts them. Nothing can be bought with them yet. |
| **Task** | A goal with a scope (within one run, or across runs) and a reward. Not tied to a track; counts in endless runs only. Examples: 50 Grabs in one run, 200 coins across runs. |
| **Tutorial** | A quest that gates a feature of the app and can be skipped as a whole after a confirming tap. A skipped tutorial counts as finished. The first one gates Endless. |
| **Reward** | What a finished quest or task gives. The kind planned is a trick unlock; no quest gives one yet. What a task rewards is not decided. |
| **Prompt** | The hint inside a challenge at the moment an input is needed: one line and a gesture, with the game frozen until the player does it. Not a card to read. |
| **Piece** | One thing a rider wears or rides, in one slot: a jacket, a pair of boots, a snowboard. Can be unlocked on its own and mixed with any other piece. |
| **Skin** | A complete outfit designed as one, with a piece for each slot it uses and a snowboard. Unlocking a skin unlocks all its pieces, to wear together or one by one. Not the rider's skin: that is always "skin tone", and the files `skin_man` and `skin_woman` are the painted bodies. |

## How they fit together

```
Quest      = Challenge, Challenge, ... (-> Reward)
Tutorial   = Quest that gates a feature
Challenge  = predefined Track + rules + Goal, Goal, ... (+ Prompts)
Daily challenge = predefined Track + rules + Goal with 3 Marks (-> up to 3 Medals)
Task       = Goal + scope + Reward
```

The guided start is the first tutorial. "Lesson" is not a term here: a challenge that teaches something is still a challenge.
