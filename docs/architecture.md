# Architecture and decisions

Decisions taken before the repository existed, with the reasons. Add to this file when new decisions are made. Items marked **verify** rest on information that changes often: check current documentation before acting on them.

## Decisions

| Decision | Reason |
| --- | --- |
| **Unity, C#** | Dennis already knows C# and .NET. Unity has the most mature free-to-play tooling (ads, purchases, analytics) and the largest pool of examples. Godot was the alternative: lighter and friendlier to text-based tooling, weaker on ads and purchases. |
| **3D, stylized low-poly** | In the direction of Subway Surfers: not realistic, not too cartoonish. Low-poly keeps asset work within reach of one person and of AI model generators. |
| **Rules in a plain C# library (`Game.Core`)** | Testable with `dotnet test` without Unity, fast in CI, and it lets the simulated player groups run as tests. |
| **Arcade (kinematic) movement** | The rules decide where the rider is. A physics engine would make jumps non-deterministic, which breaks fair leaderboards, daily runs and ghosts. Physics may be used for cosmetic effects. **Confirmed on 22 December 2026** after Dennis rode both on his phone, on the same tracks: what felt better with Unity's physics was the board's sideways weight, which the rules now have. To be reconsidered only if a feature needs one of these to affect the game: objects pushing each other, freely curved terrain such as half-pipes, or a landing decided by the contact of a turning body. None is planned. |
| **Deterministic rules with a seeded generator** | Same seed and same inputs give the same run. Needed for tests, simulated playtests, and later for daily runs and replay validation. |
| **Android first** | No Mac. iOS later through a cloud build service (Unity Build Automation was the candidate; **verify** current pricing and free tier). |
| **Free game** | Monetization through ads and optional purchases, later. Nothing about it is built in milestone 1, but do not design anything that blocks it. |
| **Portrait orientation** | All playtests were in portrait. The control layout question (one thumb, two fingers, split zones) is treated as an interface option that can offer several layouts. |
| **Leaderboard on our own server: ASP.NET and Postgres on Railway** | Decided on 23 December 2026 over Unity Gaming Services and Google Play Games Services. The server compiles the same `Game.Core` and can therefore replay a run from its seed and inputs instead of trusting a score; Dennis knows the stack and already hosts on Railway; it can also receive the run records. In this repository, so one pull request can change rules and server together. EF Core for migrations, deployed by Railway from `main`, one environment for now, paths under `/v1`. Setup, deploy and cost: `docs/server.md`. |
| **Players sign in anonymously through Firebase's web requests, without the Firebase Unity SDK** | Decided on 23 December 2026. No sign-in screen, and the account can be linked to Google or Play Games later without changing the player. Two documented requests and Unity's own HTTP client are enough; the SDK is reconsidered when crash reports, push messages or App Check are wanted. |

## Open decisions

For Dennis to make, with advice, when they come up:

- **Unity version.** Use the current LTS release. **Verify** which that is.
- **Render pipeline.** URP is the expected choice for mobile. **Verify** it is still the default recommendation.
- **Time-based or degree-based landing rules.** See the physics variant in `docs/design/rules-spec.md`.
- **Theme and title.** "Quick Trick" is the working title, written `quicktrick` in identifiers. Snow is the placeholder theme. Options are in the design document, part 4.
- **Where AI tooling plugs into the editor.** Unity announced official command-line and MCP tooling during 2026. **Verify** what is available for the chosen Unity version and whether it is worth setting up now.

## Repository layout

```
/Game.Core/              plain C# library: the rules. No Unity references.
/Game.Core.Tests/        unit tests, golden-case tests, simulated player groups
/Server/                 the leaderboard server: ASP.NET, Postgres, Dockerfile
/Server.Tests/           the server against a real Postgres in a container
/Unity/                  the Unity project (open this folder in Unity Hub)
   Assets/_Game/         everything we author: Scripts, Scenes, Prefabs, Art, Audio, Data
   Assets/<vendor>/      third-party assets, untouched, one folder each
   Packages/             manifest.json and packages-lock.json
   ProjectSettings/
/docs/                   design, architecture, research, learning log
/tools/                  small commands, one C# file each: dotnet run tools/<name>.cs
/reference/              web prototype, playtest script, golden cases (read-only)
/.github/workflows/      CI
CLAUDE.md
```

The underscore in `_Game` sorts our own content to the top of Unity's project window, above imported assets.

### How Unity and `dotnet test` share the rules

The goal is one set of source files compiled twice: by the .NET SDK for tests, and by Unity for the game. The intended setup:

- `Game.Core/` holds the `.cs` files, a `Game.Core.csproj` targeting `netstandard2.1`, plus a `package.json` and an assembly definition (`.asmdef`) so that Unity can load the same folder as a local package.
- `Unity/Packages/manifest.json` references it with a relative path: `"com.quicktrick.core": "file:../../Game.Core"`.
- `Game.Core.Tests/` is an ordinary xUnit or NUnit project referencing `Game.Core.csproj`.

Constraints that follow: stay within the C# language version and base library that the chosen Unity version supports (**verify**; set `LangVersion` in the `.csproj` to match so that the .NET build fails on anything Unity would reject), keep `bin/` and `obj/` out of Unity's sight (the `.gitignore` covers git; Unity ignores folders ending in `~` or starting with `.`, so the build output paths may need redirecting), and add no NuGet dependencies to `Game.Core`.

If this setup fights back, the fallback is simple: keep the source under `Unity/Assets/_Game/Scripts/Core/` with its own assembly definition that has no engine references, and let the test project include those files by path.

### Layers inside the Unity project

- `Game.Core` (rules): state, step function, events, configuration, world generation.
- **Presentation** (`Assets/_Game/Scripts`): reads state and events each frame, moves and animates objects, plays sound, draws UI, turns touches into input for the rules. It never decides a game outcome.
- **Services**: saving, leaderboard, analytics. Behind interfaces, so they can be faked in tests and swapped later.

Step the rules at a fixed rate (the prototype's golden cases use 1/120 s) and interpolate visuals between steps, so the outcome does not depend on the device's frame rate.

How the grey-box run does it (step 2):

- `GameRunner` owns the `Simulation`. Each frame it adds the frame's duration (at most 0.1 s) to an accumulator, runs as many 1/120 s steps as fit, and places the rider between the last two steps. The finger's sideways travel of a frame is split evenly over that frame's steps.
- World mapping: one unit is one metre. The rules' sideways position (-1 to 1) times `slopeHalfWidth` is world x; distance is world z. `double` becomes `float` here and nowhere earlier.
- The jump arc is cosmetic: a parabola over `AirElapsed / AirTotal` (it starts at the height of the ramp's lip or the rail's end, and never goes below a rail or ramp under the rider). The rules know airtime and the shape of a ramp, not the height of a jump: nothing in the air depends on it.
- Steering: a touch that starts in the bottom quarter of the screen steers. A touch that starts above swipes one trick once it has travelled 6% of the screen width: up Grab, left or right Spin, down Flip. A swipe made on the ground waits while the finger is down and fires at takeoff; in the air a swipe the full queue refuses is spent, as in the prototype.
- HUD (hearts, score, multiplier, time and distance of the run): UI Toolkit (`Assets/_Game/UI`), chosen over uGUI because the layout is text that diffs and reviews. `Hud` reads the run in `LateUpdate`; `GameRunner` clears the rules' events at the start of the next `Update`, so every script sees one frame's events. The marks at both screen edges show where steering ends; `Hud` places them from `GameRunner.SteerZone`. All HUD elements ignore pointers; touches go to `GameRunner`. The exceptions are the menu pages (`MenuPages`, next item), the end screen (`EndScreen`), whose retry button starts the next run, the leaderboard list (`BoardScreen`), the settings (`SettingsPanel`), the pause button with its overlay (`PauseScreen`), and the test menu (`SpeedMenu`), which also starts a run when the start speed was changed. On the menu pages `GameRunner.Waiting` is true: the scene shows a run that stands still, takes no ticket and never counts, because every view reads a run. A test that loads the scene calls `StartRun()` instead of tapping PLAY; one that measures the camera also sets `FeelView.menuSeconds` to 0, and one that reads the rider's direction sets `RiderView.faceSeconds` to 0, or the way out from the menu pages is in their numbers.
- `MenuPages` shows the landing page (a card per game mode, only Endless for now) and the mode's page: PLAY and the Ranked/Practice toggle. `Home()` leaves a run for the mode's page. The icons top right (`corner` in `Hud.uxml`) are one element shared by both pages and the end screen. The toggle sets `GameRunner.Practice`, which starts on Ranked with the app and holds for every later run, RETRY included. While `GameRunner.CanRank` is false the toggle is locked and shows Practice with the reason, but the choice is kept, so it goes back to Ranked by itself. A practice run takes no ticket and is uploaded like one started offline, so the server stores it as unranked.
- `PauseScreen` holds a run: the pause button, the back gesture and the app going to the background (`OnApplicationPause`) open it. RESUME, or back again, counts down three seconds of real time; back or the background during that opens it again. ABORT RUN asks for a second tap and then calls `MenuPages.Home()`: the run is neither saved nor uploaded and its ticket is gone. While the test menu holds the run, the overlay stays away, and it covers the TEST button, so the two never set `GameRunner.Paused` against each other.
- A pause changes nothing in a run, because a replay counts steps and none are taken. While `GameRunner.Paused` is true no touch reaches the rules or the replay. For the replay a pause lifts all fingers, and one that is still down afterwards goes down anew: it steers from where it is then, and a swipe begun before the end of the pause is spent. A touch that starts on the pause button is not the run's at all.
- Android's back gesture arrives as the Escape key of the Input System. `MenuPages.Back` is the one place that answers it: it closes what is on top, goes one page back, or pauses the run. A new overlay needs a line there. The mode's page also has a back button to the landing page. `SettingsPanel.Open()` covers whatever is on the screen and needs not know what that is.
- The rider is a stand-in made of basic shapes, to be replaced by a real model once the theme is decided. `GameRunner` turns `Body` through the running trick; `RiderView` moves the limbs under `Body/Figure` toward one fixed pose per trick or landing, by code and without Unity's animation system. `RiderView` also tilts the whole rider: nose up on a ramp or rail, turned and leaning in a curve. A landing that cuts a trick short carries its turn on into the wobble or the fall.
- On the menu pages the camera is close to the rider, who faces it on the landing page and the track on the mode's page (decided on 24 December 2026). `FeelView` slides its one Cinemachine camera between two framings, the run's and the menu's, whenever `GameRunner.Waiting` changes; chosen over a second Cinemachine camera with a blend, because `FeelView` sets offset and view angle every frame anyway, and a blend would need the brain on real time, which changes the damping in slow motion. The move runs on real time, and the run starts at once on PLAY, during the move, not when the camera has arrived (Dennis, 24 December 2026), so pausing works in it. RETRY never waits, so the camera does not move. `RiderView.FacesCamera`, set by `MenuPages`, turns the rider. The rules know nothing of either.
- `FeelView` and `SoundView` (both on `Game`) react to the rules' events and never change them. `FeelView` rolls, widens and shakes the camera, emits snow from one particle system, and slows `Time.timeScale` for a moment after a bail or crash; tests that wait through a hit must count `Time.deltaTime`, not frames. `SoundView` computes all sounds at start from the prototype's recipes, so there are no audio files yet. `Vibration` calls Android's vibrator directly, because `Handheld.Vibrate` has one fixed length.
- `SpeedFeel` (on `Game`) turns speed into one number, `Rush`: 0 at the start, 1 at the speed of 3,000 m, with a short kick on the rules' `Faster` event every 500 m. It grows early in a run, because speed itself rises slowly. The other views scale their effect with it: camera (wider, closer, a slight tremble), snow plume, wind and hiss, the rider's crouch. `SpeedFeel` itself draws the poles beside the slope and the streaks. Each effect has a strength in the Inspector.
- `SpeedMenu` is a test tool: the TEST button opens a list of those strengths and a start speed. Seven quick taps on the version in the settings show or hide the button, and the phone remembers it. Until then it is hidden in copies installed from a store (`Application.installMode`) and shown everywhere else. A run that starts fast is not saved. `GameRunner.Paused` holds time while it is open, and closing it goes on without a countdown.
- `GroundView` (on `Ground`) draws the slope, the board's track, and marks from landings and falls. All of its colours and sizes, and the colour of the spray, come from one `TerrainLook` file (`Assets/_Game/Data/Snow.asset`); mud or street is another file of that type, no new code. The patterns are computed at start, so there are no texture files. Track and marks are flat quads in one mesh just above the flat ground, the oldest reused, instead of URP decals (which need a renderer feature) or a `TrailRenderer` (whose width is a curve over the whole trail, so one turn would widen all of it). `GroundView` holds one look for the whole run; stretches with different ground need more than that.
- `Account` is who this install is: it signs in with Firebase, gets a new ID token when the old one is within five minutes of its end or the server refuses it, and sends requests to our server (`Account.Current.Send`). Without a connection every call answers "no" and nothing waits for it. The refresh token and whether the name was asked are in `account.json` in Android's no-backup folder, which is not copied to Google's backup or a new phone, so a reinstall is a new player.
- `NamePrompt` (on `HUD`) signs in when the scene starts and asks once for a name. Every way to start a ranked run goes through `NamePrompt.Before(ranked, start)`: it starts the run at once, or after the prompt if the server knows the player and they were not asked yet. So the prompt first comes when PLAY is tapped, or at a later RETRY if the server had not answered yet, never over a run, and never offline. A practice run does not ask. Closing the app at the prompt, or going back from it, counts as not asked. CHANGE NAME in the settings opens the same prompt with `Ask`. Closing the test menu goes through it too when the start speed was set back to normal; a fast start is never ranked and starts at once.
- `Leaderboard` gets tickets and uploads runs; the server's side is in `docs/server.md`. A run takes the ticket at hand and the next one is fetched while it is played, so a retry starts at once; the ticket is also kept in a file, so the first run after a start of the app can be ranked. Without a ticket a run has a random track and is unranked. Every finished run that is saved also becomes a file in `uploads`, named after its run id, and is deleted when the server has stored it (200) or refused it for good (400, 413, 422). `GameRunner` calls `Sync` at the start of a run (not of a practice run), at its end and every 30 seconds, which is the retry. All of this lies in the no-backup folder beside the account, because tickets belong to the player. `NextRunNotice` says before a run whether it will be ranked ("Ranked", "Offline: not ranked", "Update needed: not ranked"); the mode's page shows it under the locked toggle and the end screen under RETRY, both through `GameRunner.NextRunNotice`, which adds practice and test runs. After a run the board is fetched once the upload is answered, and `LastRunNotice` is the end screen's text: the player's place with their best and the gap to the next, "New best" if the server says that this run is the one that counts, or why the run was not ranked. Both are read every frame, so an answer that comes late appears by itself. The list always fetches the board anew. The editor and the test build (`QT_TEST`) use the board `test`.
- `RunRecord` in `Game.Core` counts a run from the rules' events. `RunLog` appends each finished run as one JSON line to `runs.jsonl` in the app's data folder and takes the personal best from it. The share button sends the last ten runs as text, seeds included. Each saved run also leaves a replay (next section).
- Contact is decided by the rules, not by Unity's colliders: getting onto a ramp, its side, glancing and head-on hits (`Simulation.Crash`). The rules treat rider and obstacle as points along the track, so `TrackView` draws an obstacle a little further on, where its front meets the board's nose.
- `TrackView` shows the rules' objects with pooled copies of six inactive template objects in the scene. Copies of scene objects, not `GameObject.CreatePrimitive` at run time, because a build can strip components that no scene uses. A pooled copy is hidden through its renderer, not `SetActive`, and a passed object stays visible until it is behind the camera (the rules drop it 4 m behind the rider, which the camera still sees).
- Frame rate: `Application.targetFrameRate` is set to the display's refresh rate at start. Without it Unity renders at 30 fps on Android (checked in the Unity 6000.6 scripting reference; no 6000.7 page was at hand).
- The camera is a Cinemachine camera (`CinemachineFollow`, world-space offset). Only sideways damping is set: Cinemachine applies damping along the camera's own axes, so vertical damping on a tilted camera also makes it lag along the track, which showed as a lurch at every jump and crash. Framing and feel numbers are Inspector fields on the `Game`, `Follow Camera` and `Rider` objects; the stand-in rider's poses, wobble and fall are constants in `RiderView`.

### Replays

A replay is a run's setup and inputs. Because the rules are deterministic, that is enough to play the run again exactly. The leaderboard server computes scores this way instead of trusting the app (`docs/server.md`, "Runs").

- **Recording.** `GameRunner` passes every input through `RunRecorder`, never to `Simulation` directly. The recorder rounds the steering of each step to 1/8192 of a slope half-width *before* the rules see it, so the live run and the replay calculate with the same numbers; what is cut off counts toward the next step. Each `QueueTrick` call is kept with the number of steps taken before it, refused ones too (a swipe held on the ground asks once per frame). Finger down, finger up and swipe start (the first movement of a finger above the steering zone) are kept the same way, each with a finger number (0 to 15, the same from down to up, then reused) and whether the touch began in the steering zone or in the trick zone above it. They do not affect the rules and are for later bot checks.
- **Setup** (`RunSetup`): mode (`endless` or `quest`), seed, `RulesVersion`, start metres, unlocked tricks, a ticket id that is empty in a run without a ticket, and a challenge id that is empty in an endless run. In a quest run the challenge decides track, numbers and rules (`CreateTrack`, `CreateConfig`, `CreateRules`), so seed, start metres and unlocked tricks are not used. The start metres cover a fast start from the test menu, so such a run could be replayed; it is still not saved, like its record.
- **Playing.** `Replay.Decode(bytes).Play()` returns the end state and the `RunRecord` (without date and app version). `Decode` throws `InvalidDataException` on anything it cannot read in full (only the gzip checksum at the very end may be missing) and unpacks at most 4 MB; `Play` throws `NotSupportedException` for another `RulesVersion` or any mode but `endless`: quest runs are not replayed yet, and changing a challenge does not raise `RulesVersion`. `Simulation.StateHash()` turns the whole end state into one number to compare.
- **End hash.** When the run ends, the recorder puts the device's own `StateHash()` into the replay (`Replay.EndHash`, 0 for a run that is not over). It is in the replay file rather than in `runs.jsonl`, so that one file holds everything a comparison on another machine needs. It is only the device's claim: `Play` does not check it, whoever compares does.
- **File.** One byte format version (1), then a gzip stream, 3 to 5 KB per minute of play. Unpacked, little-endian: mode, seed (uint32), rules version (int32), start metres (double), tricks, ticket id, challenge id; the number of steps and one steering value per step (zigzag); the number of inputs and for each the steps since the one before and one byte (bits 0 to 2 `InputKind`, bit 3 steering zone, bits 4 to 7 finger number; bits 3 to 7 are 0 for tricks); the end hash (uint64). Texts are UTF-8 with their length in front. Counts, steering and step gaps are variable-length numbers (7 bits per byte, lowest first). Compare unpacked contents, not files: gzip may pack the same data differently on another platform.
- **On the phone.** `replays/<date>-<seed>.replay` beside `runs.jsonl`; date (without colons) and seed are those of the run's line there. A run on a track given by a test is not saved as a replay.

**`GameConfig.RulesVersion`** is a whole number, separate from the app version. Raise it whenever the same inputs could give a different result: any balance number, any change to the track or the rules. `dotnet test` enforces it: `Game.Core.Tests/Replays` holds five recorded runs (`bot-2` is longer than three minutes, `bot-1014` ends beside a wave of coins) and `expected.txt` with every number of `GameConfig` and each run's end state. If one of them changes without a new version, `The_same_rules_version_gives_the_same_results` fails. After raising the version, record them again with `dotnet test --filter "Name=Record_the_committed_replays_again"` and commit the files; it refuses to run for a version that already has replays.

**Comparing machines.** Unity does not promise the same floating-point results on every processor, so that the phone (ARM64, IL2CPP) and .NET on x64, which the server runs, agree has to be shown, not assumed:

- *What keeps it so.* `Game.Core` uses `+ - * /`, `Math.Sqrt`, `Abs`, `Min`, `Max`, `Sign`, `Floor` and `Round`, which all have one exact answer. Functions such as `Math.Sin` or `Math.Pow` do not: each platform has its own maths library. The one sine the rules need, for coins laid out in a wave, is therefore `RowTrack.Sine`, made of additions and multiplications. What remains is a compiler that fuses a multiplication and an addition into one rounding, which ARM64 can do; only a run on the phone shows whether it does.
- *Self-check on the phone.* Started with `-selfcheck`, the test build (section "Build, test and distribution") plays the committed replays and compares each end hash with the one .NET on x64 stored in the file. The code is compiled only with `QT_TEST`, a scripting define of the build profile Android Test, so the release build does not contain it. From the repository root, once the app has been started normally one time:

  ```
  adb push Game.Core.Tests/Replays/. /sdcard/Android/data/dev.bifigames.quicktrick.test/files/selfcheck/
  adb logcat -c
  adb shell am start -S -n dev.bifigames.quicktrick.test/com.unity3d.player.UnityPlayerGameActivity -e unity -selfcheck
  sleep 10
  adb logcat -d -s Unity
  ```

  The phone must be unlocked with its screen on, or the app does not start its scene. Expected: one line per replay with `SAME`, then `SELFCHECK PASSED`. Replays of an older rules version still in that folder count as failed; delete the folder on the phone after raising the version. Git Bash needs `MSYS_NO_PATHCONV=1` in front of `adb`.
- *Runs played on the phone.* `adb pull /sdcard/Android/data/dev.bifigames.quicktrick.test/files/replays`, then `dotnet run tools/check-replay.cs -- <files or folder>`. It plays each file with .NET and compares with the hash the phone stored in it; the exit code is 0 only if all are the same. A replay needs the code of its own `RulesVersion`; one of another version counts as not played.

**Result, 23 December 2026: identical** on Dennis's phone (OnePlus CPH2747, ARM64, Android 17, IL2CPP, Unity 6000.7.1f1) and .NET 10.0.14 on x64. Checked:

- The self-check: all five committed replays of rules version 2 give the x64 end hash. A control copy of `bot-1014` with one steering value changed by one unit was reported as different, and phone and x64 agreed on its new hash too.
- One run played on the phone with rules version 1 (47 s), before the own sine: same end hash.
- One run played on the phone with rules version 2 (230 s, 27,688 steps, 10,983 m, 252,847 points): same end hash, f45dcf6e6af7a718.
- Not checked: other phones, and states before the end of a run. The hash covers the end state only, so a difference on the way that leaves no trace in it would go unnoticed.

## Version control

- `.gitignore` and `.gitattributes` are provided at the repository root. Unity's generated folders (`Library`, `Temp`, `Obj`, `Logs`, `UserSettings`, builds) are ignored.
- **`.meta` files are always committed**, together with the file they belong to. Moving or renaming assets is done inside the Unity editor so the `.meta` follows.
- In Unity: Project Settings, Editor: Version Control Mode "Visible Meta Files", Asset Serialization "Force Text". Recent versions default to both; check once.
- Binary assets go through Git LFS (patterns are in `.gitattributes`). Run `git lfs install` once per machine **before the first commit that contains binary assets**. GitHub's free LFS quota is limited; **verify** the current limits and keep an eye on usage.
- Never commit: the Android keystore, its passwords, the Unity licence file, service account keys. They go into GitHub secrets.
- Work on short branches with pull requests even when alone: it gives CI a place to run and a history that explains itself.

## Build, test and distribution

**On the developer machine**

- Rules and server: `dotnet test`. Seconds, no Unity. The server tests need Docker and are skipped without it (`docs/server.md`); only the rules: `dotnet test Game.Core.Tests`.
- Scene: Play Mode tests in `Unity/Assets/_Game/Tests` load the real scene and check it frame by frame. With the editor open: `unity command test run --mode playmode --async-tests true --project-path Unity`, then `unity command test status --detail failures --project-path Unity`; or in the editor, Window, General, Test Runner, tab PlayMode, Run All. Run them before a pull request that touches the scene or the scripts under `Assets/_Game`. They do not run in CI yet. `SmoothnessTests` checks that the picture moves evenly (drawn speed equals the rules' speed, the camera keeps its distance, no pooled object is switched off); it sets a fixed frame time, so the result does not depend on the machine. It does not measure frame time: that needs the phone. No test reaches the network: `NoNetwork` in `AccountTests` gives the whole assembly an account that is offline and an upload queue in a temporary folder. Play mode by hand and the test build do sign in, on the live server: one player per machine or install (decided on 23 December 2026); their runs go to the board `test`.
- The game scripts are their own assembly, `QuickTrick.Game` (`Assets/_Game/Scripts/QuickTrick.Game.asmdef`), because a test assembly can only reference code that has an assembly definition. A script that uses another package needs that package's assembly added to `references` there.
- Game: Unity play mode for most work. For the phone: enable developer mode and USB debugging on the device, connect by USB, then build the profile below and install it. No store involved.
- Test build beside the Play version: the build profile **Android Test** (`Assets/Settings/Build Profiles`) has its own application id, `dev.bifigames.quicktrick.test`, and the name "QT Test". Android treats it as another app: it installs beside the game from Play and keeps its own settings and runs, the runs in `/sdcard/Android/data/dev.bifigames.quicktrick.test/files`. In the editor: File, Build Profiles, Android Test, "Switch Profile", then "Build And Run". From the command line, with the editor open and already on Android: `unity command build run --profile-name "Android Test" --output-path Builds/quicktrick-test.apk --confirm --project-path Unity`, wait until `unity command build status --project-path Unity` says `completed` and `result: Succeeded`, then `adb install -r Unity/Builds/quicktrick-test.apk`. Both leave the profile active on that machine; before building anything else, such as the emulator build below, select Android under Platforms and switch to it. The release workflow does not use the profile.
- That profile holds a copy of all player settings. A change in Project Settings, Player has to be made in the profile too; CI fails while anything but the name and the id differs.
- Quick look outside the editor: a Windows build runs the same scene, and the mouse acts as a finger wherever there is no touchscreen. `unity command build run --target StandaloneWindows64 --output-path Builds/win/QuickTrick.exe --confirm --project-path Unity`, then start it in a portrait window: `QuickTrick.exe -screen-fullscreen 0 -screen-width 450 -screen-height 1000`. The build leaves the editor on the Windows platform; switch back to Android afterwards. Editor Play mode has pauses of its own (the editor's windows share the frame), so judge smoothness in a build.
- Without the phone: the `boardrunner` emulator (Pixel 9, Android 16) runs the same ARM64 build through its ARM translation. Steps: start it with `emulator -avd boardrunner`; in Unity, File, Build Profiles, select Android and press "Switch Platform" once per checkout (the active platform is stored in `Library/`, not in the repository), then Build to `Unity/Builds/quicktrick.apk`; then `adb install -r Unity/Builds/quicktrick.apk` and `adb shell monkey -p dev.bifigames.quicktrick -c android.intent.category.LAUNCHER 1` to start it. This is not the test build, so its runs are uploaded to the real board; with a connection, build the profile Android Test instead. Neither tool is on the PATH: `emulator.exe` is in `%LOCALAPPDATA%\Android\Sdk\emulator`, `adb.exe` in `%LOCALAPPDATA%\Android\Sdk\platform-tools`. Tried on 2026-12-20 with Unity 6000.7.1f1: a first build takes about five minutes. The emulator proves that a build starts and plays; it says nothing reliable about frame rate or touch feel.

**Getting builds to friends**

Google Play's internal testing track: testers join once through a link and then get updates like for any other app. Chosen on 2026-12-22 over Firebase App Distribution, which costs nothing and needs no store setup, but makes testers install every build by hand. Setup, versions and secrets: `docs/release.md`.

**CI**

1. `ci.yml` checks the test profile's player settings, runs `dotnet test` and builds the server's container on every push to `main` and every pull request. No licence, no secrets.
2. `release.yml` runs on `main` when the game changed: quick checks (secrets, access to Play, the tests of `Game.Core`), a signed Android build with GameCI (`game-ci/unity-builder`), upload to Play. Unity's own Play Mode tests do not run in CI yet.
3. The server is not deployed by a workflow: Railway watches `main` itself (`docs/server.md`).

**Android signing**

Debug builds are signed automatically with a debug key. Builds for testers and for the store are signed with our upload key; Google holds the key that signs what players install (`docs/release.md`). Back the upload key up outside the repository. The Android application id is `dev.bifigames.quicktrick`, after the domain `bifigames.dev`, which Dennis owns. The publisher name is "BiFi Games". The id must not change after the first distributed build: a different id is a different app, with no update path for existing installs.

## Assets

- Milestone 1 uses simple placeholder shapes and free or generated assets. Art direction comes after the first five minutes play well.
- For AI-generated 3D models, the workable route found so far: fix a style with a few concept images first, then use image-to-3D tools for props (rocks, trees, ramps, rails), and clean up in Blender. Characters with animation are the hard part; a rigged base character with retargeted animations is the more reliable path. **Verify** tool options and licence terms at the time.
- Record the source and licence of every third-party or generated asset in `docs/assets.md`.
