# Quick Trick

A free, casual mobile game: a downhill board runner where airtime is a budget and every jump is a bet. "Quick Trick" is the working title; the theme is open.

This repository starts as a handover from the concept and prototype phase. The game itself has not been built yet.

## Start here

1. Put these files into an empty repository. Note that `.gitignore` and `.gitattributes` are hidden files on most systems; make sure they came along.
2. Install Git LFS and run `git lfs install` before committing any images, models or audio.
3. Open the folder in Claude Code. `CLAUDE.md` is read automatically and points to everything else.
4. A good first message: "Read docs/milestone-1.md and let's start with step 0."

## What is in here

| Path | Content |
| --- | --- |
| `CLAUDE.md` | Project brief and working rules for AI agents, including how to teach along the way |
| `docs/milestone-1.md` | The first milestone, as ordered steps |
| `docs/architecture.md` | Decisions, repository layout, build, test and distribution setup |
| `docs/design/rules-spec.md` | The game rules with all numbers, taken from the prototype |
| `docs/design/game-design.md` | The full design document (concept, competitors, prototype status, future ideas) |
| `docs/design/characters.md` | What was decided about riders, outfits and items |
| `docs/playtest-feedback.md` | Feedback from the first playtest with friends |
| `docs/learning-guide.md` | How agents should explain game development to a web developer |
| `docs/research/` | Research on Tony Hawk's Shred Session, the closest existing game |
| `reference/prototype/index.html` | The web prototype that friends played. Open in a browser to play |
| `reference/prototype-physics/index.html` | A variant with speed-based airtime and landing judged by rotation |
| `reference/playtest/` | Simulated playtest with eleven player groups, and its baselines. `node reference/playtest/playtest.js reference/prototype/index.html` |
| `reference/golden/` | Expected results for sixteen scripted jumps, generated from the prototype's rules, for checking the C# port |

Everything under `reference/` is a record of the prototype phase. It is there to read and to test against, not to develop further.

## Online

- Playable prototype: https://claude.ai/artifact/DYWrkotN9xCizkCtujeaoi
- Design document (the living version): https://claude.ai/artifact/4ApdpgbySrKKKtHYmdypCc
