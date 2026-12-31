# Milestone 1: the first five minutes

## Goal

A build on the Owner's Android phone that a friend can pick up with no explanation, understand within a minute, and want to play again. It answers one question: **does the core loop survive the move to 3D, and does a guided start fix what the web playtest got wrong?**

This is not a port of the prototype. It is the first five minutes of the real game.

## In scope

1. **Guided start.** The tutorial quest: steering, then obstacles, then ramps, then the tricks one by one, each taught by doing it, with no text cards to read.
2. **Core loop.** Steer, ramp, air budget, tricks, clean / sloppy / bail landings, hearts, multiplier, coins, rocks, trees and barriers.
3. **Progression.** Endless opens when the tutorial is finished or skipped, with all tricks. (Changed by the Owner on 25 December 2026; the first plan was to unlock tricks over the first runs.)
4. **One zone from hand-built chunks.** A set of authored track pieces stitched together in varied order, with difficulty rising through denser and harder chunks, not through speed alone.
5. **A leaderboard.** Simple: a name, a score, a list.
6. **Run records.** Each finished run stores length, score, bails, crashes, control layout and unlocked tricks, in a form that can be exported or sent, so the next playtest produces numbers.

## Out of scope for now

Rails, rush, moving obstacles, heart pickups, signature combos, air hazards, zones, enemies and bosses, the roguelite and idle layers, multiplayer, ads, purchases, accounts, iOS, final art. Most are described in the design document and several are already specified in `docs/design/rules-spec.md`. They come back once the first five minutes work.

**For now (the Owner, December 2026): rails are in already**, ahead of the rest of this list (issue #22). **Translations are in too** (25 December 2026, issue #68): English, German and Russian. The Play Store listing is still English only.

## Order of work

Each step ends with something that runs. Follow `docs/learning-guide.md` throughout: several of these steps are the Owner's first contact with the topic.

### 0. Repository and project skeleton

- Initialise git, check `.gitignore` and `.gitattributes`, run `git lfs install`.
- Decide the Unity version (current LTS) and create the Unity project in `/Unity` with the 3D URP template. The Owner does this in Unity Hub.
- Check the editor settings for version control (visible meta files, text serialization).
- Create `Game.Core` and `Game.Core.Tests` with one trivial passing test, and wire `Game.Core` into Unity as a local package. Prove it: a script in Unity calls into `Game.Core` and logs the result.
- Add the stage 1 CI workflow (`dotnet test`).
- First commit, first green pipeline.

*Done when:* a fresh clone opens in Unity without errors, `dotnet test` passes locally and in CI.

### 1. Port the rules

- Port the M1 parts of the rules spec to `Game.Core`: state, step function, events, configuration object, seeded generator.
- Port the golden cases from `reference/golden/jump-cases.json` as tests. They were generated from the prototype's own code with a fixed step of 1/120 s and must pass exactly for outcome, hearts and multiplier, and for banked score.
- Keep world generation behind an interface from the start; the first implementation can be a fixed test track.

*Done when:* all golden cases pass and a console test can play a scripted run to game over.

### 2. Grey-box run on the phone

- One scene: a slope, a capsule for the rider, boxes and wedges for obstacles and ramps, a follow camera.
- Presentation reads rules state and events; touch input steers and queues tricks. Fixed-step rules, interpolated visuals.
- Frame the rider in the upper part of the lower half of the screen and keep the steering zone in the bottom quarter, so the thumb does not cover the rider.
- Build and Run on the phone over USB.

*Done when:* the Owner can play an endless run of steer, jump, trick and land on his phone, in grey boxes, at a steady frame rate. **Stop here and judge the feel before building anything else.** If steering or jumping feels wrong in 3D, that gets fixed first.

### 3. Chunks

**For now (the Owner, December 2026): the prototype's random row generator (`RowTrack`), so the first playable version comes sooner.** The chunks below come after that. The plan is then a mix: hand-made segments, procedural patterns and chance-based rows. It replaces the generator behind `ITrackSource`.

- Define a chunk: a short authored stretch of track with ramps, coins and obstacles at set positions, a length and a difficulty rating.
- Decide where chunks are authored (as data in `Game.Core`, or as Unity assets converted to data). The rules must stay runnable without Unity, so the rules consume plain data either way.
- A generator that picks chunks by difficulty over distance, without repeating the last few, with mirrored variants.
- Build a first set of roughly fifteen to twenty chunks.

*Done when:* two runs in a row feel visibly different, and the generator runs in tests.

### 4. Guided start

**Changed (the Owner, December 2026): the guided start is the first quest of a quest mode beside endless, and endless opens when it is finished.** The player learns in a series of challenges on predefined tracks, not in a stretch at the start of the first endless run, and no trick is locked in an endless run. The words are in `docs/glossary.md`, the plan in issue #16. Of the original list below, "Persist progress locally" and the *Done when* still hold; the other three points are replaced.

- First run: a short scripted stretch. Steer around one rock. Go over one ramp with no trick available. Then the first trick is handed over and the next ramp asks for it, with the input shown on screen at that moment.
- Further tricks unlock after simple goals in the following runs, each introduced on its own ramp.
- Failing in the guided stretch costs nothing.
- Persist progress locally.

*Done when:* someone who has never seen the game gets through the guided start without help. Test this on a real person as early as possible.

### 5. Make tricks readable

- A simple rider model with a visibly different animation and sound for each trick, plus clear feedback for clean, sloppy and bail.
- Carry over the feel elements that worked in the prototype: camera lean and shake, landing tone in the last half second, slow motion on a bail, particles.

*Done when:* a spectator can name which trick was done.

### 6. Leaderboard and run records

- Choose the backend (decided: our own server, `docs/server.md`).
- End screen: score, gap to personal best, what ended the run, position on the board.
- Store the run record; add a way to share or upload it.

### 7. Simulated player groups

- Port the group definitions from `reference/playtest/playtest.js` to tests against `Game.Core` and store a first baseline.
- They will need adapting to chunks. Keep the groups and their meaning stable; that continuity is what makes them useful.

### 8. Distribution

- Package name, keystore, Google Play internal testing, first build sent to friends (`docs/release.md`).
- CI builds and uploads every merge to `main` that changes the game.

*Milestone done when:* friends have the build, and their run records and comments are back.

## What to watch for in the next playtest

- Does anyone need the controls explained?
- Can they say what the tricks are and how they differ?
- Does the finger still hide the rider?
- Do they describe two runs as feeling the same?
- Do they start another run without being asked?
