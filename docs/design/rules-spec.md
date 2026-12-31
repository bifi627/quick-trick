# Rules spec

The game rules as implemented in the web prototype (`reference/prototype/index.html`, the `<script id="sim">` block). That block is the source of truth: where this document and the code disagree, the code is right and this document should be fixed.

All numbers are placeholders that produced a fun prototype. They are a starting point for `Game.Core`, not a finished balance. Known weaknesses are listed at the end.

The last column of each section says whether it belongs in milestone 1 (**M1**) or comes **later**. See `docs/milestone-1.md`.

## Model

- The slope is a strip. Sideways position `x` runs from -1 (left edge) to 1 (right edge). Distance ahead of the rider is `z`, in metres; the rider is at `z = 0` and objects move toward it.
  `Game.Core` keeps the same strip but stores each object's distance from the start of the run and moves the rider forward, which is what a 3D scene needs. The outcomes are the same.
- Rider half-width is 0.055. An object is touched when it crosses `z = 0` and `|object.x - rider.x| < object.half + 0.055`.
- The rules advance in steps: `step(dt, input)`. Input is a sideways drag amount for this step. Tricks are queued by a separate call.
- The rider is in one of four states: `ground`, `air`, `grind`, `over`.
- Each step appends events (launch, trick, land, sloppy, bail, crash, coin, line, heart, heartBonus, rush, rushEnd, faster, grind, over; `Game.Core` adds pop for the jump off a rail and finish for the end of a quest run). The presentation layer reads and clears them to drive animation, sound and UI. Keep this pattern in the port.
- Randomness comes from a generator passed in at creation.

## Speed and distance (M1)

- Cruise speed starts at 20 m/s and rises by 0.008 m/s per metre travelled until it reaches 44 m/s (at 3,000 m). After that it keeps rising by 0.005 m/s per metre with no ceiling, so every run ends eventually.
- Actual speed eases toward cruise speed: `speed += (target - speed) * min(1, dt * 1.5)`. It does not recover while stumbling.
- Score gains 1 point per metre travelled.
- Every 500 m a "faster" event fires, if the speed has risen since the one before (the prototype showed a small notice; our game plays a sound and a short speed effect instead).

## Steering (M1)

- The drag input moves a point, and the board chases it (prototype: the drag moves the rider directly). The board has weight: it speeds up and brakes sideways by at most 62.5 slope half-widths per second squared (250 m/s²) and eases into the last bit of the way, `speed = 30 * gap`. So it starts late, glides on for a moment when the finger stops, arrives exactly where the finger stopped without swinging past, and carries on outward for a moment when the finger turns back quickly. A sideways glide carries on through a takeoff; a crash or a rail ends it.
- The prototype scales finger travel by 1.3 (rider moves 1.3 slope-half-widths per screen-half-width of finger travel). While stumbling, steering works at 40%.
- In the air steering works at 70%. Players considered air steering essential.
- `x` is clamped to the slope.

## Ramps and airtime (M1)

| Size | Base airtime | Half-width |
| --- | --- | --- |
| Small | 0.9 s | 0.20 |
| Medium | 1.4 s | 0.19 |
| Large | 2.4 s | 0.15 |

- Each ramp gets its own airtime, 80% to 120% of its size's base, and is drawn taller the more air it gives. The player reads the ramp's height.
- Hit quality: `off = |ramp.x - rider.x| / (ramp.half + 0.055)`. Within the centre 25% the jump gets full air ("Perfect"). From there air falls linearly to 60% at the edge. Up to 0.65 is "Good", beyond is "Edge".
- Speed matters: `air = rampAir * (0.55 + 0.45 * min(1.1, speed / cruise)) * hit`. A rider who just crashed and is slow gets less air.
- **The ramp has a body** (the Owner, December 2026; the prototype only knows the lip). It is 3 m long and rises to 0.7 m per second of airtime at the lip. The rider gets on at its low front end, rides up and jumps at the lip. Airtime stays the number above, it does not follow from speed and angle: it is the budget the game is balanced around.
- **From the side** the board gets onto the ramp where it is at most 0.3 m high. Above that the side is a wall: a crash, and no jump. A protected rider passes through it, also without a jump. Sliding off the side of a ramp ends in the snow, without a jump and without harm. A rider who comes down on a ramp rides it to its lip. A jump with 0.25 s or less left at a ramp's lip has come down on it too: it lands there and the ramp launches the rider again. The tricks of that jump still get the air it had left. With more left, the rider flies over.
- Large ramps are guarded by a rock on each side (0.32 either way).
- **The ramp wins.** A rider who is on a ramp and touches a hazard in the step that reaches the lip is launched and does not crash. A rider who only then steers in from the snow is not on the ramp and crashes. The guard rocks overlap a large ramp's edge by a narrow strip (about 0.025), and this rule is what makes that strip an edge-quality jump. Pinned by a test in `Game.Core.Tests`.

## Tricks and the air budget (M1)

| Trick | Duration | Points | Prototype input |
| --- | --- | --- | --- |
| Grab | 0.30 s | 100 | swipe up |
| Spin | 0.55 s | 250 | swipe left or right |
| Flip | 0.90 s | 600 | swipe down |

- A trick input in the air adds the trick to a queue (up to 6 waiting). Tricks run one after another; each takes its full duration.
- A trick is a single action. There is no hold-and-release or rotation control.
- The air meter (remaining air against committed trick time) exists but is off by default. Players are meant to judge by the animation and the height of the jump. A quiet rising tone plays in the last 0.5 s before landing.

## Landing (M1)

Checked at touchdown, in this order:

1. **Grace.** If only the last queued trick is unfinished and it has 0.06 s or less to go, it counts as finished.
2. **Clean.** Every queued trick finished: the tricks join the combo and the combo banks (or stays open if the rider lands on a rail).
3. **Sloppy.** Only the last trick is unfinished and it is at least 70% done: no heart lost, but the combo's points are lost, the multiplier drops by 1 (minimum 1), speed drops to 85%.
4. **Bail.** Anything else: lose a heart (see Health).

After any landing the rider cannot crash for 0.35 s.

## Scoring a combo (M1)

A combo is everything collected between leaving the ground and touching snow again. With rails it can span several jumps.

- Each trick pays its points. A repeat of the same trick within one combo pays half of the one before (second 50%, third 25%, and so on).
- Chain bonus: +25% for each trick beyond the first that differs from the trick directly before it.
- `raw = sum(trick points with repeat decay) * (1 + 0.25 * (chainCount - 1)) + grind points`
- `banked = round(raw * multiplier)` (doubled during a rush, later).
- The run multiplier starts at 1 and rises by 1 after each banked combo with at least one trick, up to 5. A bail or crash resets it to 1.

Worked examples (medium ramp, multiplier 1), all confirmed in `reference/golden/jump-cases.json`: Flip + Grab = (600 + 100) × 1.25 = 875. Spin + Spin = 250 + 125 = 375, no chain bonus. Spin, Grab, Spin = (250 + 100 + 125) × 1.5 = 713. Four Grabs = 187.5, rounded to 188.

## Health and failure (M1)

- 3 hearts per run. A bail or a crash costs one. At zero the run ends.
- On a hit: multiplier back to 1, open combo lost, 0.6 s stumble (weak steering, no speed recovery), 1.5 s in which nothing can crash the rider: they pass through obstacles. A bail halves the speed; what a crash does to it is below.
- Crashes only happen on the ground. Nothing can hurt the rider in the air (a known weakness).
- **Soft start:** in a player's first ever run, the first 2 bails cost no heart. Milestone 1 replaces this with the guided start.
- Hearts are not regained through tricks. That was tried and was too easy to farm.

### What a crash does to the movement

Decided by the Owner in December 2026; the prototype halves the speed and passes through the obstacle. It depends on where the obstacle is hit. `off` is 0 for a head-on hit and 1 for a mere touch at the edge:

- `speed = speed * off² - 4 * (1 - off²)`: a rider keeps the speed that runs along the surface. Head-on they slide back about 1 m and start again from standing.
- They are pushed to the side they hit on, by up to 0.25 of the slope's half-width (most at `off` = 0.7).
- Rocks and trees are round: `off = |obstacle.x - rider.x| / (obstacle.half + 0.055)`. A barrier is flat, so everything but its two ends is head-on. The side of a ramp or rail always counts as 0.9 and stops the rider there.

## Collectables (M1: coins; later: heart pickups if needed)

- Coin: 40 points × multiplier. Coins come in lines of 4 to 10, spaced 2.4 m apart, straight, diagonal or in a wave. Collecting a whole line pays 200 × multiplier on top. A line is whole only if none of its coins got away. Once no coin of a line is left on the track its count is forgotten, so a track may use the same line id again later in the run (pinned by `A_line_id_used_again_later_in_the_run_counts_from_zero`).
- Heart pickup: appears only while a heart is missing, at most once per 180 m, with a 30% chance per obstacle row, placed just behind an obstacle. Restores a heart, or pays 500 if the rider is already full.

## Obstacles (M1: rocks, trees, barriers; later: movers)

| Obstacle | Half-width | From | Notes |
| --- | --- | --- | --- |
| Rock | 0.085 | start | 1 to 3 per row |
| Tree | 0.06 | start | 2 to 4 per row, slightly staggered |
| Barrier | 0.4 to 0.55 | 250 m | closes one side, or two with a 0.5-wide gap to thread |
| Mover (snowball) | 0.09 | 500 m | rolls across the slope at 0.45 to 0.85 per second, bounces at the edges |

## Rails

Decided by the Owner in December 2026. The rules differ from the prototype where marked.

- **Getting on:** riding over a rail's front end, or landing on it anywhere along its length. The rider locks to the rail and slides to its middle. A little beside the edge still counts (0.088 from the edge, against 0.055 for touching anything else). A stumbling rider does not get on and rides past unharmed.
- **The side is an obstacle** (prototype: the side catches the rider too). Steering into it on the snow is a crash that pushes the rider off it. Only the moment of touching counts, so one touch costs one heart, and a touch while invulnerable costs none.
- **On the rail** nothing can hurt the rider, steering does nothing and there is no way off before the end. Coins on the rail are collected. A trick cannot be queued; a swipe held on the rail fires at the pop.
- Grinding earns 12 points per metre into the open combo and **keeps the combo open**: tricks from the jump before and the jump after bank together, and repeats count across the rail. The landing on the rail is judged like any other: sloppy and bail do not get on.
- **The end pops the rider into a jump, longer for longer rails** (prototype: always 0.8 s): 0.6 s for a rail of 14 m, rising to 1.2 s from 40 m on, times the speed factor of ramps. A Flip fits from about 25 m. The rail climbs toward its end and ends higher the more air it gives, as ramps do.
- **The risk is the open combo.** A sloppy landing or a bail after the pop loses all of it, rail points included. Grinding itself cannot fail.
- A combo of rails alone pays its points times the multiplier but does not raise the multiplier (prototype: it does).
- A ramp's lip, for a rider on that ramp, and a rail's front end touched in the same step launch the rider; a rail and a hazard touched in the same step mount the rail.

## Quest runs

Decided by the Owner in December 2026; the prototype has nothing like it. The words (challenge, goal, map) are in `docs/glossary.md`. In code: `Game.Core/Quest.cs`; a quest run is a `RunSetup` with mode `quest` and the challenge's id.

- **Everything above holds** unless the challenge says otherwise. A challenge sets its own numbers (hearts, speed: a teaching map runs at a flat speed) and its own `RunRules`:
  - **Allowed tricks.** Any other trick is locked and refused. `Simulation.Allows` tells a locked trick from a refusal for another reason. This is a rule of the challenge; an endless run always has all tricks.
  - **Heart loss** on or off. When off, a bail or crash happens as always (stumble, lost combo, multiplier back to 1) and only the heart stays.
- **The end.** A map ends at its finish line, and the goals are judged there. A generated track ends in the step in which the last goal is met. Either way the run can end earlier by game over. All goals must be met in the one run; a game over never completes a challenge, not even in the step or after the step that met the goals.
- **Prompts** are part of the challenge's data (where, one line, a gesture) but not of the rules: the app takes no steps until the player has made the input, so a prompt changes nothing in the run. A steer prompt comes at its place on the track. A swipe prompt comes in every jump in which the player has not done its trick: a quarter into the first one, and in later ones as late as the trick still fits, which is its duration plus 0.02 s (for a Grab 0.32 s of air left; the Owner, 25 December 2026). Tricks that are already queued in the jump count: the air they still need is not free. Where the trick does not fit there is no prompt, so a small ramp never asks for a Flip. With several swipe prompts the next one takes over once the goal for the trick of the one before is met; the last one stays. In a challenge with a combo goal they are the tricks of one jump instead: the first comes in a jump without a trick, the second in a jump with exactly one, whichever that was, and the first comes only where there is air for both. In a challenge with a multiplier goal each prompt belongs to a multiplier (the first to x1, the second to x2, the third to x3) and comes in a jump without a trick at that multiplier, early the first time and late after that. So after a bail it starts again at the first one. One more prompt asks for a trick that cannot land, to show what a bail does: it comes in a jump too short for that trick, while the multiplier is above x1, a quarter into it and also after a trick of the player's own. A steer prompt comes back whenever the player tries to steer above the steering zone.
- **The finish line cuts off whatever is going on.** A combo still open there is not banked, so a map needs room after its last ramp.
- **Goals** count the run's events:
  - coins picked up;
  - ramps taken: every jump off a ramp;
  - clean landings with a given trick: landings that bank a combo with that trick in it. Two Grabs in one combo are one landing. Spin left and spin right are different tricks here;
  - combos with a least number of tricks: landings that bank a combo with that many or more. Two of the same trick are two;
  - clean landings at a least multiplier: landings that bank a combo with a trick in it at that multiplier or higher. The multiplier is the one the combo is paid with, not the one after it;
  - trick points: what combos bank, multiplier and rails included. Coins, lines and metres count for the score only, so this number is lower than the score on the screen.

| Challenge | Track | Rules | Goal | Prompts |
| --- | --- | --- | --- | --- |
| `steer` (quest `tutorial`) | Map, 460 m, 23 s: 8 lines of 5 coins, all beside the middle | 20 m/s flat, no heart loss, no tricks | 20 of the 40 coins | At 10 m: drag left and right |
| `obstacles` (`tutorial`) | Map, 440 m, 22 s: 6 rows of rocks and trees, 5 coins through one gap of each | as `steer` | 15 of the 30 coins | At 25 m: steer around rocks and trees |
| `ramp` (`tutorial`) | Map, 420 m, 21 s: 5 medium ramps beside the middle, coins leading onto each | as `steer` | 3 ramps | At 25 m: steer onto the ramp |
| `grab` (`tutorial`) | Map, 480 m, 24 s: 6 medium ramps, the first in the middle | as `steer`, but Grab is allowed | 3 clean landings with a Grab | Every jump without a Grab: swipe up |
| `spin` (`tutorial`) | Map, 550 m, 28 s: 7 medium ramps, the first in the middle | as `steer`, but both Spins are allowed | 2 clean landings with a left Spin and 2 with a right one; one jump can give both | Every jump without a left Spin: swipe left. Once that goal is met, the same to the right |
| `flip` (`tutorial`) | Map, 575 m, 29 s: 5 large ramps and 3 small ones, the first a large one in the middle, the last two side by side | as `steer`, but Flip is allowed | 3 clean landings with a Flip | Every jump without a Flip off a large ramp: swipe down |
| `combo` (`combos`) | Map, 575 m, 29 s: 5 large ramps and 2 medium ones, the first a large one in the middle | 20 m/s flat, no heart loss, all tricks | 3 combos with 2 tricks or more | Every jump without a trick: swipe left. Then, in the same jump, or in one with another single trick: swipe up |
| `multiplier` (`combos`) | Map, 715 m, 36 s: 9 medium ramps, and as the third jump a low one across the whole slope | as `combo` | 2 clean landings with a trick at x3 or higher, and 1,500 trick points | Every jump without a trick at x1, x2 and x3: swipe up, with what the landing does to the multiplier. On the low ramp, above x1: swipe down, "Do it anyway: back to x1" |
| `real-run` (`combos`) | Generated, seed 1. The first rail comes at 535 m | as endless: rising speed, 3 hearts, all tricks | 10,000 trick points | none |

The numbers are placeholders.

**Air in `flip`.** A Flip takes 0.90 s. The large ramps give 2.4 s in the middle and 1.44 s at the edge, so it fits on every hit. The small ones are the lowest the game has, 80% of the base: 0.72 s at best, so it never fits, not even with the grace. A Flip there ends in a bail or a sloppy landing without a cost, and that is how the player learns it. The large ramps have no rocks beside them, unlike in endless.

**Air in `combo`.** The Spin and the Grab of the prompts take 0.85 s together. That fits on every large ramp and in the middle of a medium one (1.4 s, 0.84 s at the very edge).

**Room in `multiplier`.** A Grab in each of the other nine jumps meets both goals after the bail that is asked for, also with one more bail later. Without the multiplier ten Grabs would be worth 1,000 points.

**Guidance in `multiplier`** (the Owner, 25 December 2026: it needed more). Besides the prompts, the word after a landing or a hit also shows what the multiplier became, such as "x2" in green or "x1" in red. Only in this challenge. The player also has to bail once: the third jump is off a ramp as wide as the slope with 0.6 s of air, and the game asks for a Flip there. It gets two thirds of its time at best, so it is always a bail and never sloppy. It costs no heart.

**10,000 in `real-run`** (the Owner, 25 December 2026; the plan said 3,000). A simulated thumb needs 19 to 30 s for it and has 2 of 3 hearts left; one that does a single Grab per jump needs about a minute. It would be done with 3,000 after 14 s. Bots steer more steadily than people.

### Quest progress

In code: `Game.Core/QuestProgress.cs`.

- A challenge is **locked**, **open** or **done**. In an open quest exactly one is open, the first that is not done, and those after it are locked and cannot be started. A done one can be played again and stays done.
- A quest is **open**, **done** when all of its challenges are, or **skipped**. Done and skipped both count as finished, and that opens the next quest; until then the next one is locked.
- A **tutorial** is a quest that gates a feature of the app (`Quest.Gates`): the feature opens when the tutorial is finished. Only a tutorial can be skipped, and only as a whole while it is open; an ordinary quest or a single challenge cannot. All challenges of a skipped tutorial are open, and once all are done, it is done.
- **The first tutorial gates endless** (the Owner, 25 December 2026). It is the first quest, `tutorial`, with the challenges `steer`, `obstacles`, `ramp`, `grab`, `spin` and `flip`. Until it is finished the player cannot get to endless (the test menu still starts a run). So nothing locks a trick in an endless run. No quest gives a reward yet.
- **The second quest** is `combos`, an ordinary one: it opens when the tutorial is finished, gates nothing and cannot be skipped.
- **A tutorial stays finished.** If a later version adds challenges to a tutorial that a player has finished, it counts like a skipped one: its feature stays open, the new challenges are open, the count is the real one (such as "4 / 6"), and it is done again once all are.
- Only the done challenges and the finished or skipped tutorials are saved. The rest follows from them.

## Daily runs

Decided by the Owner on 28 and 29 December 2026 (#114); the prototype has nothing like it. The words (daily challenge, mark, medal) are in `docs/glossary.md`. In code: `Game.Core/Daily.cs`; a daily run is a `RunSetup` with mode `daily`, the kind of challenge as challenge id and the seed of the day's track.

- **Everything before "Quest runs" holds**, as in an endless run: the same generated track for the same seed, the same numbers, three hearts, all tricks. A One Heart has its own track and numbers.
- **Coin Hunt** (`coin-hunt`): collect coins on the first 1,500 m, about a minute. Coins picked up in the air or on a rail count like any other.
- **Trick Jam** (`trick-jam`, decided on 30 December 2026): points from combos in 60 seconds, about as far as a Coin Hunt. What a landing banks counts, rails and multiplier included; coins, lines of coins and metres do not.
- **One Heart** (`one-heart`, decided on 30 December 2026): metres with a single heart, so the first bail or crash ends the run. The numbers are in `DailyChallenge.ConfigOf` and `TrackOf`:
  - **No ramps and no rails.** Nothing can hit a rider in the air, so with them the best way to get far was to jump without a trick. Their share of the rows goes to coins and obstacles: 64 % of the rows are obstacles instead of 36 %.
  - **It gets harder until 750 m and then stays the same.** The speed rises from 28 to 34 m/s, and the rows get closer: about 4 obstacles per second from there on. From then on it is about not making a mistake for long enough.
- **The end of a Trick Jam.** The run ends after 60 seconds, but a combo that is open then may still land and counts; a rail still belongs to it. It also ends at once with the landing that reaches the third mark, and at game over.
- **The end of a Coin Hunt.** The run ends at the finish line or at game over. Reaching the third mark does not end it: the player still has to bring it home. As in a quest run, a combo still open at the finish line is not banked.
- **The end of a One Heart.** The game over, or the third mark, which is its finish line.
- **Medals.** Each of the three marks reached is one medal, judged at the end of the run. A game over gives none, however many coins or points there were, also in the last landing after the 60 seconds. Only in a One Heart it counts, because the run is meant to end like that.
- **The marks** belong to the day's challenge. They change nothing in the run, except that the third one ends a Trick Jam and a One Heart. So they are not in the replay: whoever plays it again takes them from the day. And a day's marks can differ from another's without a new `RulesVersion`. The rules of a kind (length, what counts) are fixed for a `RulesVersion`.

## Rush (later)

- Banked combos fill a rush bar: `raw / 2500` per combo. The bar drains slowly when idle and halves on a hit.
- When full: 7 s of rush. Speed ×1.25, airtime ×1.15, banked combos ×2. Banking during a rush extends it, up to 9 s. A hit ends it.

## Signature combo (parked)

A player-defined chain fired with one tap for +50% on its tricks. Implemented in the prototype but switched off for playtests. Not planned for milestone 1.

## World generation in the prototype (ported to M1 for now)

The prototype spawns one "row" every 11 to 17 m (scaled by the square root of speed over base speed) and picks its content at random: 36% a ramp set, 20% a coin line, 8% a lone rail, 36% obstacles. The first four rows are fixed: a medium ramp, a coin line, a rock, a medium ramp with a landing rail.

`RowTrack` in `Game.Core` is a port of this and what the game uses for now, with chances, sizes and unlock distances in `GameConfig`. It leaves out movers (their share goes to trees) and heart pickups.

Rails start at 250 m, not in the opening: 8 rows in 100 are a lone rail of 14 to 30 m with four coins on it, and 35% of the single small and medium ramps get a landing rail, which starts at 55% of the jump and is 60% of the jump plus 8 m long. Because the rider can neither cross nor leave a rail, nothing is placed within 0.25 of its edge, from 8 m before it to its end; a ramp, obstacle or coin line that would be is left out.

Two more differences to the prototype: gaps follow the cruise speed at the row instead of the rider's current speed, and obstacles unlock by the row's own distance instead of the rider's, so a seed gives the same track however the run is played.

Players found the result repetitive. Later in milestone 1 hand-built chunks join or replace it. The percentages above are still a useful starting ratio for what a chunk set should contain overall.

## Physics test variant (undecided)

`reference/prototype-physics/index.html` is a copy with three changes: airtime grows with speed (`sqrt(speed / baseSpeed)`, capped at 2.2×); tricks have a rotation and landing is judged by degrees left (within 30° clean, turned 30° or less cancels the trick, within 120° sloppy, otherwise a bail); jump height follows airtime. The Owner found it not clearly different and not worse. Start `Game.Core` from the time-based rules above, which are the tested ones, and structure landing judgment so the degree-based version can be swapped in for comparison.

## Inherited behaviours

Things the rules do because the prototype's code happened to do them, found by reading the step function line by line. None of them was written down before. Each is pinned by a test of the same name in `Game.Core.Tests/InheritedRulesTests.cs` (the first one in `ScriptedRunTests.cs`), so changing one is a visible decision: change the test and this row together.

Status: **decided** means the Owner has confirmed it as a rule. **Undecided** means it is only what the code does today. **Weakness** means it is already listed under known weaknesses.

| Behaviour | Status | Note |
| --- | --- | --- |
| A ramp and a hazard touched in the same step launch the rider | Undecided | Only a rider who is on the ramp, see "Ramps and airtime". Forgiving at the edge of a guarded ramp. |
| A hazard crossed in the air does not hurt | Weakness | Known weakness 2. |
| A coin is collected in the air | Undecided | Coins can be placed along a jump's flight path as a reward. |
| A hazard passed while invulnerable is passed for good | Undecided | Objects are only checked at the moment they are crossed. A hit cannot be followed by a second hit from the same obstacle. |
| Two hazards touched in the same step cost one heart | Undecided | |
| A ramp still launches a stumbling rider, but with less air | Undecided | A glancing crash just before a ramp gives a short jump, which makes a queued trick risky. The player gets no warning. After a head-on crash the stumble is over before the rider moves on. |
| A trick cannot be queued on the ground | Undecided | A swipe made a moment before the ramp is dropped. Buffering such an input would be kinder; players may read the drop as a missed input. |
| The queue limit counts waiting tricks, not tricks per jump | Undecided | With a limit of 6, a long jump can hold more than 6 tricks in total. |
| A trick finished by the grace window scores but fires no trick event | Undecided | Likely a bug for step 5: the presentation layer is never told the last trick finished. |
| Tricks finished before a bail pay nothing | Undecided | All or nothing per jump. This is what makes overreaching expensive. |
| A sloppy landing lowers the multiplier by one and does not reset it | Undecided | Stated in "Landing"; pinned here because the difference to a bail matters. |
| A jump without tricks leaves the multiplier alone | Undecided | It neither raises nor resets it. |
| Coins and the line bonus pay the multiplier of the moment; metres pay none | Undecided | The line bonus uses the multiplier at the last coin, so banking a combo halfway through a line raises the bonus. |

Not pinned, because they are numeric detail and will move with tuning: the exact order of steering and collision inside a step, which of two ramps touched in the same step is taken (the first in track order), and that the step in which the rider launches spends no airtime.

## Known weaknesses

These are understood and deliberately not fixed in the prototype. Do not copy them into the engine build as if they were design.

1. **Heart pickups are spaced by distance, not time.** At high speed they arrive faster, so a perfect player may never die. The fix is to space them by time or make them rarer late.
2. **Air is safe.** Late in a run the air is the safest place to be. Air hazards are the planned answer.
3. **Crashes end runs, not bails.** In simulation almost all lost hearts are crashes. The risk the game is about (overreaching in the air) is not what kills players.
4. **A safe one-trick-per-jump player scores well.** Keeping the multiplier with one Flip per jump comes close to players who take risks. Risk takers and planners should clearly out-score this.
5. **Speed is the only difficulty lever.**
6. **Three tricks are few.** The gap between skill levels and the room for planning will grow with more tricks.

## Simulated player groups

`reference/playtest/playtest.js` runs eleven bot groups (first-timer, regular, expert, coin collector, distance cruiser, risk taker, optimizer, multiplier farmer, random swiper, hands-off, perfect bot) against the rules and prints score comparisons against `baseline.json`. The group definitions (skill limits, goals, trick policy, safety margin) are at the top of the script and described in the design document, part 3.

Carry the groups over to C# as tests against `Game.Core`. Their purpose is regression: when a number changes, see which kind of player gained or lost. They are bots with assumed human limits and do not predict real scores.
