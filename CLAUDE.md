# Quick Trick

A free, casual mobile game: a downhill board runner where airtime is a budget. The rider steers freely (no lanes), picks ramps, and spends the air on tricks. Landing mid-trick costs a heart. "Quick Trick" is the working title; the theme is open.

A web prototype has validated the core loop with real players. This repository is where the real game gets built, in Unity, starting from an empty project. Nothing has been built here yet.

## Read these first

| File | What it gives you |
| --- | --- |
| `docs/milestone-1.md` | What to build now, in order. Start here. |
| `docs/architecture.md` | Decisions already made, repository layout, build and test setup. |
| `docs/design/rules-spec.md` | The game rules as implemented in the prototype, with every number. |
| `docs/playtest-feedback.md` | What real players said. The reason milestone 1 looks the way it does. |
| `docs/design/game-design.md` | The full design document. Part 4 is a brainstorm, not a plan. |
| `docs/learning-guide.md` | How to work with Dennis so he learns the field while the game gets built. |
| `reference/` | The prototype's source, the simulated playtest and golden test cases. Read-only reference. |

## Who you are working with

Dennis builds this alone. He is a fullstack web developer, fluent in React, .NET and C#, DevOps and SQL. He tried Unity briefly some years ago and should be treated as new to it and to game development in general. He works on Windows or Linux, has no Mac, and tests on an Android phone. He speaks German; the repository, code and docs are in English.

So: C# itself, git, CI, testing, dependency injection, async and architecture need no explanation. Unity's editor, its asset and scene model, the game loop, rendering, 3D maths, animation, mobile performance and store processes all do.

## This is also a learning project

Dennis wants to come out of this understanding game development, not only owning a game. Treat teaching as part of the job. The full guidance is in `docs/learning-guide.md`; the short version:

- When you are about to work with a concept that is new for a web developer, say so in a sentence or two and **ask whether he wants a fuller explanation** before going on. Ask; do not lecture unprompted and do not skip the offer.
- Explain by mapping onto what he knows: React, ASP.NET, the browser, npm, CI. Say where the comparison stops holding.
- When there is a real choice, show the options and what each costs, and let him choose. He wants to understand why, not only what.
- When a step has to be done by hand in the Unity editor, give exact click paths and say what he should see afterwards.
- Add each new term to `docs/learning-log.md` (create it on first use): the term, one line of meaning, and the web equivalent.

## Working rules

- **The rules live in `Game.Core`, a plain C# library with no Unity references.** Unity code renders the state and feeds input. Keep that boundary; it is what makes the game testable and the simulated playtests possible.
- **Rules are deterministic.** Randomness comes from an injected, seeded generator. No `UnityEngine.Random`, no wall-clock time, no frame-rate dependence inside `Game.Core`.
- **Arcade movement, not a physics engine.** The rider is moved by the rules. Unity's physics may be used for cosmetic effects only.
- **Android first.** iOS comes later through a cloud build service, since there is no Mac.
- **Tune by data, not by taste.** Numbers live in configuration, not scattered through code. When a balance number changes, run the simulated player groups and compare with the baseline.
- **Verify version-specific facts.** Unity, its packages, GameCI and the store rules change often. Check the current documentation before relying on memory for versions, licence steps, package names or API details, and say what you checked.
- **Do not port the prototype feature for feature.** It is a reference for rules and feel. `docs/milestone-1.md` says what comes over now and what waits.
- Numbers in the rules spec are placeholders that produced a fun prototype. They are a starting point, not a balance.

## Things you cannot do from the command line

Unity scenes, prefabs and project settings are edited in the Unity editor. You can write C# scripts, tests, workflow files and docs directly. For anything that needs the editor, either use Unity's command-line and MCP tooling if it is set up in this project (check, do not assume), or give Dennis exact steps. Never hand-edit `.meta` files or delete them, and be careful hand-editing scene and prefab files: they are text, but references between them are IDs that break silently.
