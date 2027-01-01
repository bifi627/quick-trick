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
| `docs/glossary.md` | What run, mode, track, goal, challenge, quest and task mean here. Use the words this way. |
| `docs/learning-guide.md` | How to work with the Owner so he learns the field while the game gets built. |
| `.claude/skills/design-outfit/SKILL.md` | How to design clothes, skins and boards for the riders. Use this skill for every such wish, however short. |
| `reference/` | The prototype's source, the simulated playtest and golden test cases. Read-only reference. |

## Who you are working with

The Owner builds this alone. He is a fullstack web developer, fluent in React, .NET and C#, DevOps and SQL. He tried Unity briefly some years ago and should be treated as new to it and to game development in general. He works on Windows or Linux, has no Mac, and tests on an Android phone. He speaks German; the repository, code and docs are in English.

So: C# itself, git, CI, testing, dependency injection, async and architecture need no explanation. Unity's editor, its asset and scene model, the game loop, rendering, 3D maths, animation, mobile performance and store processes all do.

## This is also a learning project

The Owner wants to come out of this understanding game development, not only owning a game. Treat teaching as part of the job. The full guidance is in `docs/learning-guide.md`; the short version:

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
- **Tests make no sound.** The Owner works on the same computer. Start every test browser with `--mute-audio`, headless ones and those of a review too, and the emulator with `-no-audio`. The Play Mode tests mute the editor themselves.
- **Write "the Owner", never the name,** in code, comments, docs, commit messages, issues and pull requests: the repository is public. An example player is called "Rider".
- **Do not port the prototype feature for feature.** It is a reference for rules and feel. `docs/milestone-1.md` says what comes over now and what waits.
- Numbers in the rules spec are placeholders that produced a fun prototype. They are a starting point, not a balance.

## Issues

Every pull request closes exactly one issue, tiny ones too. `.github/workflows/issue.yml` checks this and the labels.

- **No issue yet?** Create it before you start. For a small change two lines are enough: what, and "Done when" with its proof kind. The branch name carries the number (`feat/issue-163-labels`; the sub-issue's, not the parent's): the review finds the issue by it.
- **Large work** is a parent issue with one sub-issue per pull request: `gh api repos/{owner}/{repo}/issues/<parent>/sub_issues -F sub_issue_id=$(gh api repos/{owner}/{repo}/issues/<sub-issue> --jq .id)`. The pull request of the last one also gets a line `Closes #<parent>`, below its own.
- **Labels:** exactly one type and at least one area. They go on issues, not on pull requests.
  - `bug`, `feature` (players notice it) or `chore` (docs, tests, CI, tools, clean-up).
  - `area: rules` (`Game.Core`), `area: app` (Unity, and the web build), `area: look` (models, materials, outfits, effects), `area: server`, `area: tooling` (CI, releases, tests, skills, this file).
- **`breaking: rules`** on top, when the change raises `GameConfig.RulesVersion` (`docs/architecture.md`, "Replays", says when it must): a rule change is a breaking change. Published apps then play unranked until they are updated, stored replays no longer play, and daily challenges written in advance have to be made again (`docs/server.md`). The `## Summary` says which of these matter now. Put as few pull requests as possible under this label: rule changes that belong together raise the version once.

## From change to pull request

One issue is one branch and one pull request, sized so the Owner can review it. The Owner merges; agents never do.

- **Done means:** `dotnet test` ran and its output was read; when `Unity/` or `Game.Core/` changed, the Play Mode tests ran too, as the next point says; the changed behaviour was actually driven (test output, a simulated run, the editor or the phone) and the result is shown; docs the change made wrong are updated in the same diff. "It should work" is not evidence. Run `dotnet test` again after any later commit that touches more than docs; the pull request names the commit each suite last ran on.
- **Play Mode tests** run through `tools/unity.sh test`. Nobody repeats your run: CI does not run those tests, and neither does the review.
  - While you work and after review fixes: only the groups that cover the change, such as `tools/unity.sh test MenuTests TextTests`.
  - All of them (`tools/unity.sh test`) once per pull request: after the last review round, just before you open it. If some fail, fix that and run the failed groups again; run all again only if the fix changed game code, not just a test.
  - A change to nothing but images, icons or their import settings needs none of them: make a build and look at it.
  - `PlaygroundTests` are not part of a full run. Name them when you change the art test scene or what it shows: the riders, their outfits, the scenery, the light. Also when you change how a run starts, pauses or takes touches (`GameRunner`, `PauseScreen`): the art test uses them too.
  - "Another editor is running the Play Mode tests" means wait and try again, not work around it.
- **Proof kinds.** Every "Done when" is proven by a named kind: `unit`, `golden` (the cases in `reference/golden/`), `sim` (the simulated player groups), `run` (a command's output) or `manual: <what the Owner does, in the editor or on the phone>`. Say before starting which criteria are `manual`: each one is a run the Owner has to do.
- **Never satisfy a check by weakening it.** A diff that touches tests, the golden cases or CI says why in its commit message (the review reads it) and is called out in the pull request.
- **A new dependency needs a stated reason** in its commit message and the pull request, for NuGet and Unity packages alike. Changes to `Unity/Packages/manifest.json` and `packages-lock.json` are pointed out.
- **Inside the task, fix it. Outside it, say it.** No drive-by fixes: an unrelated improvement is proposed, not slipped into the diff. End every report and every pull request with what you noticed but did not touch. That includes this file, the docs and the skills: if one steered you wrong, propose the fix.
- **Review before the pull request.** When `dotnet test` and the test groups that cover the change are green and everything is committed, start a fresh-context subagent (Agent tool, foreground) with exactly this prompt and nothing else, so it is not steered: "Run the `review-pr` skill (`.claude/skills/review-pr/SKILL.md`) on the current branch in <worktree path>. Return the verdict and all findings verbatim." On a stacked branch, put ", against <base branch>" after the path, in the follow-up's prompt too. No self-review in its place. No reviewer runs a test suite again, `/code-review` and its subagents included; the skill says what they may run. Then, by verdict:
  - `needs changes`: fix every `[blocker]` and `[spec]` finding, run the tests that cover the fixes, commit, and start a follow-up review if one is due (below). If none is, open the pull request and work out the merge risk yourself from section 4 of the skill. A finding you think is wrong is not fixed and not dropped: it goes into the pull request with your reason, for the Owner to decide. Never weaken a test to satisfy a finding.
  - `needs decision`: no more rounds. Open the pull request and ask the Owner.
  - `ready`: open the pull request.
  - LOW findings are your call: fix the listed ones that sit in code this change already touches and take a line or two, ignore the rest.
- **Follow-up review:** covers only what changed since the last review. It is due when a commit after that review fixes a `[blocker]`, adds behaviour, loosens a check (a test, a golden case, a CI step), or changes the game's rules, accounts or saves. A simple fix is none of these and starts no new round, whether it answers a finding or a failed full run: run its test groups and give it a line under `## Review`. Start a new subagent with exactly this prompt: "Run the `review-pr` skill (`.claude/skills/review-pr/SKILL.md`) as a follow-up on the current branch in <worktree path>. Last reviewed commit: <hash>. Its report: <the last report, verbatim>. Return the verdict and all findings verbatim."
  - After a rebase or a merge of `main` into the branch, start a full review instead, if a follow-up is due. It counts as one.
  - At most two follow-ups; work the Owner asks for once the pull request is open counts anew. After the last one, fix what you can, and name in the pull request what is open and which commit no review has seen.
- **Pull request body:** first a line with only `Closes #N`, then `## Summary` (the smallest view that makes the change clear: a call tree, a file list, a few lines of pseudocode; no retelling), `## Evidence` (what "Done means" asks for, before and after where there is a before), `## Review` (verdict and merge risk, findings per round and what you did about each, anything open) and `## Noticed` (at most three items by impact, or `none`). Something noticed for the second time (search the earlier pull requests) becomes an issue, or a fix if the Owner agrees.
- **Needs the phone or the editor:** when the review's merge risk is `manual`, the pull request is opened as a draft with a `## Device test` checklist of at most three checks, only for what no test and no screenshot can show: what to open or run, where, and what the Owner should see. The Owner marks it ready after running it.
- **Questions to the Owner go through `AskUserQuestion`** (two to four options, your pick first), with the context in chat before it.
- **A correction made twice becomes a line in this file; a line that a test or CI step can enforce becomes that check** and shrinks here to one line naming it. Templates, example files and further skills wait until a second real case needs them.

## Several threads at once

- **One thread, one issue, one worktree, one editor.** Work in your own T3 worktree; the main checkout is the Owner's. Never use the editor of another checkout. At most two threads have an editor open at the same time, and only if they change different scenes and prefabs.
- **The editor:** `tools/unity.sh open` starts it so that it survives when the thread is stopped. So close it yourself when the pull request is open: `tools/unity.sh close`. A new worktree has no `Unity/Library`: first copy the one of the main checkout, while no editor is open there (`robocopy <main>\Unity\Library <worktree>\Unity\Library /E /MT:8 /XD Bee`), or the first start imports everything. The copy also brings the active build profile along.
- **The Play Mode tests** run in one editor at a time, because all editors share the saved settings and test files. A lock in `NoNetwork` refuses a second run.
- **The emulator:** call `device_open` before any `adb` command that changes it (install, uninstall, settings, clearing data). On `DEVICE_IN_USE`, wait. Close the session right after the check.
- **Commit, push and starting a build or a deploy** are separate commands: combined ones get blocked.

## Things you cannot do from the command line

Unity scenes, prefabs and project settings are edited in the Unity editor. You can write C# scripts, tests, workflow files and docs directly. For anything that needs the editor, either use Unity's command-line and MCP tooling if it is set up in this project (check, do not assume), or give the Owner exact steps. Never hand-edit `.meta` files or delete them, and be careful hand-editing scene and prefab files: they are text, but references between them are IDs that break silently.
