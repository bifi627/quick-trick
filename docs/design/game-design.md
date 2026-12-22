# Quick Trick: one-page concept

Dec 18, 2026 · @Dennis

This document has four parts: the core gameplay loop, a comparison with existing games, the status of the prototype, and a brainstorm of future ideas. Parts 1 to 3 describe what exists and has been tried. Part 4 is a collection of directions, not a plan.

## 1. Core gameplay loop

The rules in this part are the tested core of the game. Their numbers are placeholders: the scoring maths and the balance of risk and reward still need a full design pass, as listed under Known weaknesses in part 3.

### Pitch

A casual downhill board runner where every jump is a bet: airtime is a budget, each trick spends some of it, and you bail if you are still mid-trick when you land. The player steers freely to choose which ramp to hit, then decides in the air whether one more trick is worth the risk.

Working title is open, and so is the theme (snow, street, sand or something invented). The prototype uses a snow slope as a placeholder.

### Core loop

One loop repeats every few seconds, and each step feeds the next.

1. **Steer.** The rider moves freely across the slope, with no fixed lanes, dodging obstacles.
2. **Pick a ramp.** Ramps come in three sizes. Bigger ramps give more air but sit on harder lines, and more speed means more air.
3. **Spend the air.** Each swipe adds a trick to the chain. Every trick has a fixed duration and a score.
4. **Land.** Land with the chain finished and the jump score is banked. Land mid-trick and you bail, losing the jump score.
5. **Carry the result.** A clean jump raises the run multiplier. A bail or crash costs health, speed and the multiplier.

### Controls and tricks

Steering and tricks use separate screen zones: drag in the lower part to steer, swipe in the upper part to trick. There is no board physics and no on-screen stick.

| Input in the air | Trick | Duration (s) | Score |
| --- | --- | --- | --- |
| Swipe up | Grab | 0.30 | 100 |
| Swipe left or right | Spin | 0.55 | 250 |
| Swipe down | Flip | 0.90 | 600 |
| Tap | Signature combo | Sum of its tricks | Sum plus 50% |

Longer tricks pay more per second, so the greedy choice is always the risky one. Each extra trick in the same jump adds 25% to the jump score.

| Ramp | Airtime at cruising speed (s) | What fits |
| --- | --- | --- |
| Small | 0.9 | A grab and a spin |
| Medium | 1.4 | A flip plus a grab, or two spins |
| Large | 2.4 | Two flips, or a four-trick chain |

These are the prototype’s starting values and are meant to be tuned. Airtime is for a hit on the ramp’s centre strip; an edge hit gives 60%.

### Custom combos

Players build one signature combo from the tricks they own, up to four in a row, and fire it with a single tap in the air.

- Completing it pays the sum of its tricks plus 50%.
- It is all or nothing: once started, the whole sequence must finish before landing.
- A long signature only fits on large ramps, so building it is already a risk choice made before the run.

This is also the progression hook. New tricks, more combo slots and visual styles can be unlocked without changing the controls.

The signature combo is built in the prototype but switched off for the first playtest.

### Health and failure

A failed combo is a penalty, not the end of the run. The run ends when health reaches zero.

- **Three hearts per run.** A bail costs one, and so does hitting an obstacle.
- **Immediate sting.** The run multiplier resets. A bail halves the speed; an obstacle stops the rider when hit head-on and costs little speed when grazed. The stumble lasts under a second and speed rebuilds quickly.
- **Earn it back.** A heart pickup on the slope restores one heart. Healing through tricks was tried and removed, because it was too easy to farm.

At full health the player gambles freely. On the last heart every ramp is a real decision between playing safe and going big for score.

## 2. Comparison with existing games

### What exists already

No well-known casual runner combines free steering with an airtime gamble. This comes from a quick scan of store listings and roundups on 18 December 2026, so small titles may be missing.

| Game | Format | Controls | Difference from this concept |
| --- | --- | --- | --- |
| Subway Surfers | 3D runner, three lanes | One-finger swipes | Pure dodging, no trick risk |
| [City Skippers](https://apps.apple.com/us/app/id6477964063) | 3D skateboard runner | Swipes | Small title in the same format |
| [Skatepark Run](https://apps.apple.com/us/app/id6657793837) | Endless skateboard runner | One touch | Tricks without an airtime budget |
| [Alto’s Adventure](https://apps.apple.com/app/id950812012) | 2D side-scrolling snowboard runner | One tap, hold to backflip | Has the risk idea in miniature, with one trick and no steering |
| [Touchgrind Skate 2](https://apps.apple.com/app/id720068876) and [True Skate](https://apps.apple.com/app/549105915) | Skate simulation | Two fingers on the board | Physical board control, not casual |

### Closest competitors

Every part of the design exists in some game, but no game found combines them. The nearest attempts are old, small or cancelled. This is from web searches on 18 December 2026 and may miss small or regional titles.

| Game | Year | Type | Shares with this concept | Difference or lesson |
| --- | --- | --- | --- | --- |
| [Tony Hawk’s Shred Session](https://en.wikipedia.org/wiki/Tony_Hawk%27s_Shred_Session) | 2014 | Mobile lane runner | Swipe to line up with ramps and rails, swipe for tricks, a gauge that tricks refill | Cancelled after soft launch; fixed lanes; reason for cancellation not confirmed |
| [TransWorld Endless Skater](https://toucharcade.com/2014/07/15/transworld-endless-skater-review/) | 2014 | Mobile lane runner | Full trick and combo system in a runner | Reviewed as great on a gamepad and too complex on touch |
| [Epic Skater 2](https://apps.apple.com/us/app/epic-skater-2/id1160596089) | 2016 | Mobile side-scroller | 44 upgradeable tricks, endless mode with goals | Side view, no steering; trick upgrades come from loot boxes |
| [Skyline Skaters](https://www.148apps.com/reviews/skyline-skaters-review) | 2014 | Mobile side-scroller | Skate runner with rails and strong between-run progression | Reviewed as fun but generic; tricks are not a risk |
| [Snowboarding The Fourth Phase](https://www.redbull.com/int-en/snowboarding-the-fourth-phase-all-you-need-to-know) | 2016 | Mobile downhill | Swipe and tap tricks, missions, gear | Level-based, not an endless run |
| [Skatepark Run](https://apps.apple.com/us/app/id6657793837), [City Skippers](https://apps.apple.com/us/app/id6477964063) | Current | Mobile 3D runners | Tricks and grinds for bonus points | Small titles; one-touch tricks with no visible risk system |
| [Helskate](https://store.steampowered.com/app/1295630/Helskate) | 2025 | PC roguelite | Trick combos plus per-run builds and carried-over progress | Mixed reviews; critics felt combat and skating competed |
| [Snowlike](https://store.steampowered.com/app/2519710/Snowlike/) | 2026 | PC roguelike | Snowboarding with upgrades on the way down | Survival shooter at heart; very small audience |
| [Idle Skatepark 3D](https://apps.apple.com/us/app/id1593017501), [Braille Skateboarding Origins](https://rawg.io/games/braille-skateboarding-origins) | Current | Mobile idle | Skate theme with idle income | Tycoon clickers with no skill-based riding |

Not found in any of them:

- Airtime as a budget, where an unfinished trick means a bail.
- Free steering with airtime set by how the ramp is hit.
- Per-run perks or idle-style growth on top of a trick runner.

Lessons for this project:

- **Touch controls decide it.** Both 2014 trick runners struggled here. The split screen and the small set of four trick types are the defence, and should be protected as features are added.
- **A second system must feed the first.** Helskate shows what happens when two systems compete for attention. Perks and upgrades should change the airtime gamble, not sit beside it.
- **One open question.** No source states why Shred Session was cancelled. Its swipe-to-trick mapping and its handling of failed tricks are documented only in surviving footage, which is still worth watching before the real build starts.

### Tony Hawk’s Shred Session in detail

Shred Session is the closest game found. It shares this concept’s vocabulary but not its defining rules, so it is a precedent for the fantasy and not a test of the airtime gamble. The findings come from a research pass on 18 December 2026 over 2014 press coverage; the full report was delivered separately.

| Element | Shred Session | This concept |
| --- | --- | --- |
| View | Behind the rider, portrait, one thumb | Behind the rider, portrait |
| Sideways movement | Lanes, three in some levels | Free steering |
| Trick input | One-finger swipes; exact mapping undocumented | Swipes in a separate zone |
| Air | A ramp launch slows time so tricks fit | Air is a fixed budget that tricks spend |
| Failed tricks | Bails were mild; paid continues after a wipeout | A bail is the core risk |
| Ground tricks | Basic flip tricks on flat ground, manuals as links | None yet |
| Rails | Grinds build combos | Rails keep a combo open |
| Modes | Endless Survival plus about 100 short objectives | One endless run |

It soft-launched in New Zealand in May 2014, was pulled around October and was declared postponed indefinitely on 7 November 2014. Weak soft-launch numbers are the most plausible reason, but that is one journalist’s inference. Sources: [TouchArcade hands-on](https://toucharcade.com/2014/04/30/hands-on-preview-tony-hawks-shred-session/), [TouchArcade soft launch](https://toucharcade.com/2014/05/22/tony-hawks-shred-session-soft-launch), [Pocket Gamer hands-on](https://www.pocketgamer.com/articles/060642/r/), [Game Informer on the postponement](https://gameinformer.com/b/news/archive/2014/11/07/activision-confirms-new-tony-hawk-console-and-mobile-games-coming.aspx).

Across about a dozen comparable games, none shows airtime as an explicit budget, and none pairs free steering behind the rider with swipe tricks that can fail.

### Lessons with the most leverage

These are inferences from reviews and developer interviews, in order of expected impact.

1. **Tricks must buy something the run needs.** In Alto’s Adventure a landed flip gives speed, and speed clears chasms. A meter that only multiplies score invites players to ignore it. The rush bar points this way but tricks are still optional.
2. **Grade failure instead of making it binary.** Every studio that started strict moved toward leniency; OlliOlli’s makers turned instant crashes into sloppy landings after a playtest. A middle tier here: land a hair late, keep the heart, lose the multiplier.
3. **Add depth through terrain, not inputs.** Alto’s Odyssey added wall rides and balloons without a new gesture. Zones as rooms follow the same rule.
4. **Gesture recognition is a fairness problem.** The recurring complaint about trick games on touch is a swipe misread at the moment that matters. With a bail rule, a misread swipe costs a heart, so recognition needs generous tolerances.
5. **Losing what was earned feels bad.** Team Alto cut a coin-stealing enemy for that reason ([Pocket Gamer interview](https://www.pocketgamer.com/altos-odyssey/interview-a-closer-look-at-team-altos-stunning-sequel-altos-odyssey)). A bail should stop the rush bar, not empty it, and the thief enemy idea needs care.
6. **Fewer inputs, better reception.** One-input games drew no control complaints; TransWorld Endless Skater’s zones plus tilt drew the harshest ([TouchArcade review](https://toucharcade.com/2014/07/15/transworld-endless-skater-review/)).

**Position on controls.** Layouts are adjustable and the prototype offers three, which is right for exploring. Air steering is treated as essential, so the one-finger layout that could not steer in the air has been removed. Controls are more than interface in a trick game, though: they decide which mechanics can exist. Air steering works only because steering and tricks sit on separate fingers. One main scheme should be chosen before zones and enemies are designed around it. Lesson 6 argues for one thumb, while play so far has settled on two fingers; the friends playtest should compare them.

## 3. Prototype status

### Purpose and open questions

The prototype tests one thing: does choosing “one more trick?” feel tense and fair. Its feature set is listed below. It has placeholder art and no progression.

The end-of-run screen reports jumps, clean landings, bails and best chain, so playtests can be compared.

Questions the prototype should answer:

- [ ] Does the air meter make the risk readable, or does it remove the gamble? The prototype has a switch to hide it.
- [ ] Are three hearts and a heal at three tricks the right balance, or do runs end too fast or never end?
- [ ] Does free steering toward a chosen ramp feel better than fixed lanes at speed?
- [ ] Is the signature combo used, or do players only swipe single tricks?
- [ ] Does the halved speed after a bail cause a death spiral, since less speed means less air?
- [ ] One-handed portrait play: do swipes in the air ever get confused with steering?

### What is in the build

As of 18 December 2026 the prototype is a playable browser build with the full core loop and four extra systems. The direction feels right in hand play on a phone; balance is untuned.

| Area | In the build |
| --- | --- |
| Steering | Free drag in the lower 40% of the screen, 1.3 to 1 finger-to-rider ratio, 70% strength in the air |
| Tricks | Swipes in the upper 60%, tap for the signature combo; side-by-side and button layouts kept as options |
| Ramps | Three sizes, each ramp with its own airtime within its size band and drawn taller the more air it gives; a hit on the centre strip gives 100%, the edge 60% |
| Air meter | Off by default and kept as a training aid; a quiet rising tone marks the last half second of a jump |
| Health | Three hearts; heart pickups, which appear only when one is missing, are the only way to heal |
| Coins | Lines of coins scored with the run multiplier, bonus for a full line, some placed opposite a ramp |
| Speed | Rises from 44 to about 97 km/h over roughly 3,000 m, then keeps climbing with no ceiling |
| Obstacles | Rocks, tree clusters, fences with gaps (from 250 m), rolling snowballs (from 500 m) |
| Rails | Grinding keeps the combo open and ends in a small jump; some sit where a ramp jump lands |
| Rush | Landed tricks fill a bar; when full: 25% faster, 15% more air, double trick points for 7 seconds |
| Run report | Points split by tricks, coins and distance, plus jumps, bails, perfect hits, rails, rushes |
| Feel | Synthesised sound, camera lean and shake, snow spray and carved track, speed streaks, slow motion on a bail |
| Tutorial | Eight picture cards on first open: five on the core loop, three on the control layouts |
| Signature combo | Built, but switched off for the first playtest |

Findings from play so far:

- Swiping for tricks feels natural, but one zone for both steering and tricks caused mix-ups. Splitting the screen fixed it.
- Steering in the air was wanted as soon as the split existed, and makes rail links and mid-air coin grabs possible.
- A 1 to 1 steering ratio felt slow; 1.3 to 1 is the current setting.

Play has also settled into two fingers, one thumb steering and another finger doing tricks. Tricks are chosen by reacting to the air that is left, not planned before the jump.

Not yet known:

- Whether the difficulty curve holds. In automated runs a cautious player survives over five minutes, helped by safe rail time and frequent heals.
- How the build feels to someone who has not seen it before. No outside playtests yet.
- Whether repeated flips dominate scoring. No rule discourages repeating a trick.

### Known weaknesses

The scoring maths and the risk and reward rules are first drafts and must be reworked before the real build. The prototype’s systems can be abused. That is understood and accepted at this stage, because the prototype tests feel and direction, not balance.

- **Free healing.** Closed on 19 December: trick healing is switched off and heart pickups are the only way to heal.
- **Flip dominance.** Reduced on 19 December: each repeat of a trick in one combo pays half the one before, and back-to-back repeats do not grow the chain bonus.
- **Safe play keeps the multiplier.** One grab per jump holds it at its maximum.
- **Rails are safe ground.** Grinding earns points with no way to fail.
- **The meter may remove the gamble.** With fixed trick lengths and the exact air shown, a jump can be calculated instead of risked.
- **Margins ignore input time.** Some chains fit a ramp with only 0.05 seconds to spare.
- **Long survival.** In automated runs a cautious player lasts over five minutes.

None of the current numbers should be carried into the real build unchanged.

### Player groups for simulated playtests

Eleven player groups are defined as bots that play the prototype’s real rules. Their purpose is regression testing: after a balance change, the same groups are run again and each group’s score is compared with the stored baseline. They are bots with assumed human limits, so the numbers compare builds and groups and do not predict real scores.

Each group combines a skill level, a goal and a trick habit. Skill sets reaction time, steering accuracy and how far off the sense of remaining air is: novice (0.35 s, 25% off), regular (0.22 s, 12% off), expert (0.16 s, 5% off).

| Group | Who it is | Skill | Median score | Run length (s) | Bails per run | Crashes per run |
| --- | --- | --- | --- | --- | --- | --- |
| First-timer | New player who plays carefully | Novice | 57,949 | 64 | 0.6 | 3.2 |
| Regular | Reference player: mixes jumps, tricks and coins | Regular | 218,687 | 129 | 0.5 | 4.5 |
| Expert | Same goals as Regular, fast and accurate | Expert | 627,887 | 223 | 0.2 | 7.6 |
| Coin collector | Avoids risky tricks, chases coins | Regular | 55,499 | 113 | 0 | 4.2 |
| Distance cruiser | Avoids ramps, never tricks | Regular | 24,208 | 144 | 0 | 4.6 |
| Risk taker | Fills every jump to the limit | Regular | 116,196 | 70 | 2.1 | 1.9 |
| Optimizer | Plans the best-scoring chain for each jump | Regular | 131,938 | 85 | 1.6 | 2.6 |
| Multiplier farmer | One safe trick per jump to keep the multiplier | Regular | 155,671 | 142 | 0 | 5.1 |
| Random swiper | Mashes tricks with no judgment | Novice | 285 | 7 | 3.0 | 0 |
| Hands-off | No input at all: the floor | None | 1,468 | 22 | 0 | 3.1 |
| Perfect bot | Instant, exact play: the ceiling | Perfect | 3,767,434 | 588 | 0 | 10.2 |

Baseline of 19 December 2026, 200 runs per group (40 for the perfect bot), with repeat decay on, trick healing off, varied ramp air and uncapped speed.

What the baseline shows:

- **Engaging with tricks pays, playing safe does not.** Distance-only scores about a ninth of Regular, coins-only a quarter.
- **Balanced beats reckless.** The risk taker earns about the same per minute as Regular but dies in half the time.
- **Skill is rewarded steeply.** Expert scores about three times Regular and eleven times the first-timer.
- **Mashing is fatal.** The random swiper loses all three hearts in 7 seconds. A new player who swipes freely needs protection in the first jumps.
- **One safe trick per jump is still strong.** The multiplier farmer reaches 71% of Regular with no bails.
- **Obstacles end runs, not the airtime gamble.** Regular loses 4.5 hearts to crashes and 0.5 to bails. Either the bots dodge poorly, or a modest safety margin makes the gamble too safe.
- **A perfect player does not die.** Half the perfect bot’s runs hit the time limit, because heart pickups are spaced by distance and appear every second or so at extreme speed.

The script and its stored baseline were delivered as files: `playtest.js` and `baseline.json`.

### Physics test variant

A separate copy of the prototype, “Board runner physics test”, was built on 19 December 2026 to try a more physical model while tricks stay one swipe each. The playtest build was left unchanged.

- **Jumps are arcs.** A ramp turns forward speed into upward speed and gravity ends the jump, so airtime grows with speed: a medium ramp gives about 1.4 seconds at the start and about 2.1 at 97 km/h.
- **Landings are judged by rotation.** Within 30° of upright is clean, up to 120° short is a sloppy landing, further off is a bail. A trick barely begun is cancelled without penalty, and tricks queued but not started do not count.

Result from hand play: no big difference in feel, apart from longer air late in a run, and it did not feel worse. At starting speed the two rule sets pass and fail nearly the same landings, and the weight of a landing comes from presentation, which a flat-drawn rider cannot show. The rotation rule is kept as the basis for the engine build, where the angle of the board is visible to the player.

Result from the simulated groups (40 runs each, 7-minute cap): the risk taker rises from 163,000 to 420,000 and leads the trick styles, the multiplier farmer stays at about 160,000, and the random swiper survives 24 seconds instead of 14. Half the expert’s runs never ended, because more speed gives more air and the air is safe from obstacles. The late game needs a counterweight; see Air hazards in part 4.

## 4. Future ideas building on the core loop

Everything in this part is a brainstorm of directions that build on the core loop, not a plan. Some of the ideas pull against each other, for example idle-style power growth against a skill gamble, or a relaxed mood against a chaser. Choosing among them comes after outside playtests of the prototype.

### What every idea has to serve: four layers of motivation

A player keeps playing for different reasons at different time scales. Each idea in this part should be judged by which layer it strengthens. The outer layers amplify the inner one and cannot replace it.

| Layer | The question | What answers it |
| --- | --- | --- |
| Seconds | Does each action feel good? | Sound, effects, and tension that rises as the air runs out and releases on a clean landing |
| After a fail | Why tap “next run”? | The fail was clearly the player’s own, it was visibly close, restart takes one tap, a small next goal exists, something was gained anyway |
| Tomorrow | Why open the game again? | Unfinished business such as a half-done mission or a nearly affordable upgrade, and something new such as a daily run or a friend’s score |
| Weeks | What lasts? | Visible mastery, collection, self-expression, other people |

- **Close calls pull hardest.** “Bailed with 0.08 seconds left” or “400 short of your best” motivates more than a bare score.
- **Rewards wear off; getting better does not.** Long-term play rests on mastery, novelty and social comparison.
- **Satisfying is not the same as compulsive.** Feedback that makes play feel good builds affection. Pressure mechanics such as punishing streaks build resentment.
- **First test.** The “after a fail” layer is the cheapest to try in the prototype: an end screen showing how close the fail was and the gap to the best run, a one-tap restart, one small goal for the next run, and a count of runs per session as the key playtest number.

### Ideas for later

The backlog below comes from mechanics in well-known runners and trick games. Each one reuses the existing inputs. The first three are cheap enough to try in the prototype; the rest belong in the real build.

| Idea | Seen in | What it adds | Try in |
| --- | --- | --- | --- |
| Repeats lose value, variety pays | [OlliOlli World](https://www.gamesradar.com/olliolli-world-tips) | Stops one trick from being the answer to every jump | Prototype |
| Bonus for landing close to the limit | New | Makes the safe filler trick worse than the risky one | Prototype |
| Shield pickup that absorbs one hit | [Subway Surfers](https://subwaysurf.fandom.com/wiki/Power-Ups) hoverboard | A second kind of safety net beside hearts | Prototype |
| Coin magnet and air-boost pickups | [Subway Surfers](https://subwaysurf.fandom.com/wiki/Power-Ups) | Short bursts that change how a stretch is played | Real build |
| Ramp affinity (spin ramps, flip ramps) | New | The best chain depends on the ramp ahead | Real build |
| Gaps and drops | New | Jumps where clearing distance matters more than tricks | Real build |
| Chaser, such as an avalanche | [Alto’s Odyssey](https://www.imore.com/altos-odyssey-tips-and-tricks-help-you-escape-lemurs-ride-walls-over-chasms-and-more) lemurs | Makes speed lost in a bail matter | Own test |
| Temporary vehicles | [Jetpack Joyride](https://wikipedia.com/wiki/Jetpack_Joyride) | A stretch with different controls and a free hit | Real build |
| Zones with their own terrain | Alto’s Odyssey biomes | Keeps long runs from feeling flat | Real build |
| Special tricks unlocked by a full rush bar | [SSX Tricky](https://giantbomb.com/wiki/Concepts/Uber_Trick_System) | A reason to hold a rush for one big jump | Real build |
| Missions and goals | Subway Surfers, Alto’s Odyssey | Purpose beyond the high score; teaches mechanics one at a time | Real build |

The chaser is listed separately because it changes the mood of the game from relaxed to pressured, which deserves a test of its own.

### Growing numbers between runs

Idle games keep players by letting every number grow without limit. The same pull can sit on top of the runner if coins persist after a run and buy upgrades that make the next run’s numbers bigger.

| Mechanic | How it works here | Number that grows |
| --- | --- | --- |
| Persistent coins | Coins collected in a run are kept and spent between runs | Bank balance |
| Stacking upgrades | Many levels each, with rising prices: coin value, trick value, multiplier cap, rush length, magnet range | Points and coins per run |
| Sponsors | Coins trickle in while the game is closed, at a rate set by best distance and capped at a few hours | Offline income |
| Milestone doublers | Reaching 10, 25, 50 levels of an upgrade doubles its effect | Sudden jumps in power |
| Seasons (prestige) | Reset coins and upgrades in exchange for medals; each medal permanently raises all earnings | Lifetime multiplier |
| Big-number display | Scores shown as 12.4K, 3.1M, 8.7B | Sense of scale |

The season reset is what makes the growth last. Without it the upgrade list runs out; with it, each reset starts faster than the one before.

Two limits protect the core loop:

- **Upgrades raise rewards, not safety.** If bought airtime lets every chain fit, the gamble is gone. Upgrades should change what a landed combo is worth, not whether it lands.
- **Skill stays visible.** Inflated scores make runs impossible to compare, so leaderboards and personal bests should use distance, longest chain or a fixed-loadout mode.

### Roguelite layer

Roguelites make every run different by letting the player assemble a build during the run, lose it at the end, and keep a small permanent gain. Here the build would bend the trick rules, so each run favours a different way of scoring.

**Inside a run (lost when it ends)**

- **Perk gates.** Every 1,000 m the slope passes through a gate offering three perks, pick one. Examples: spins cost 20% less air, rails pay double, edge hits give full air, heal at two tricks instead of three, coins feed the rush bar.
- **Synergies.** Perks stack toward a style: a spin build, a rail build, a coin build. The signature combo chosen before the run decides which perks are worth taking.
- **Forks.** The slope splits into a safe line and a risky line with better rewards, giving a second kind of choice besides which ramp to hit.
- **Curses.** Optional handicaps taken at a gate, such as a hidden air meter or one fewer heart, in return for a bigger payout.

**Between runs (kept)**

- **Unlocks.** New tricks, extra signature slots, new perk types added to the pool, boards with one trait each.
- **A second currency.** Earned from achievements inside runs, such as longest chain or zones reached, and spent on unlocks. This keeps unlocks tied to skill while coins stay tied to time played.
- **Difficulty tiers.** After a strong run a harder tier opens, with faster speed and denser obstacles, and pays more.

**How the two systems fit together**

| Loop | Length | Resets | Driven by |
| --- | --- | --- | --- |
| Jump | Seconds | Every landing | Skill and nerve |
| Run build | Minutes | End of run | Perk choices |
| Upgrades | Days | Each season | Coins and time |
| Seasons and unlocks | Weeks | Never | Medals and achievements |

The risk is too many systems for a casual game. A sensible order is perk gates first, since they deepen the run itself, then persistent coins with a short upgrade list, and seasons only once players reach the end of that list.

- [ ] Do perks that change trick rules make runs feel different, or only stronger?
- [ ] How much permanent power can be added before the airtime gamble stops mattering?
- [ ] Does offline income fit a skill game, or does it reward not playing?

### Multiplayer

Most of the social pull of a score-chasing runner can come from multiplayer that is not live, which suits a solo developer. Live play needs servers, matchmaking and enough players online at once.

| Idea | How it works | Cost for one developer |
| --- | --- | --- |
| Daily run | Same slope, same perk choices and a fixed loadout for everyone that day, with a leaderboard | Low |
| Friend leaderboards | Scores compared among friends through the phone platform’s game services | Low |
| Ghosts | Ride against a recording of a friend’s run or your own best, shown as a faint rider | Low to medium |
| Trick battles | Turn by turn: one player lands a combo on a given ramp, the other must match or beat it | Medium |
| Crews | Small groups with a shared weekly goal, such as total distance | Medium |
| Live races | Two to four riders on the same slope at once, without collisions | High |
| Direct interaction | Bumping or sabotage between riders in real time | Very high, and easiest to cheat in |

Two design rules keep these options open:

- **Reproducible runs.** The same seed and the same inputs must always produce the same run. Daily runs, ghosts and cheat checks all depend on it.
- **A fair mode.** Competition uses fixed stats; bought upgrades count only in the progression mode.

A possible order alongside the other layers: perk gates, then the daily run with leaderboards, then the upgrade economy, and trick battles once the game has players.

### Theme options

The mechanics need four things from a theme: constant forward motion, something that launches the rider, airtime where tricks make sense, and something to slide along. The prototype’s snow slope is a placeholder.

| Theme | Kind | What launches you | What you slide on | Note |
| --- | --- | --- | --- | --- |
| Snowboard or freestyle ski | Sport | Kickers | Rails, logs | Natural fit; downhill explains the rising speed; cheapest to draw well |
| Skateboard or longboard downhill | Sport | Ramps, stairs | Rails, ledges | Native tricks and grinds; a city needs many assets |
| Wakeboard cable park | Sport | Kickers | Slider rails | Real parks are laid out this way; water is hard to render |
| Mountain bike or BMX downhill | Sport | Dirt jumps | Few options | Jumps fit, grinding is a stretch |
| Kitesurfing | Sport | Waves, kite lift | Few options | Long airtime is believable |
| Sandboarding | Sport | Dune crests | Ruins, pipes | Snow rules with a warmer palette |
| Surfing | Sport | Wave lips | None | Weakest sport fit unless heavily stylized |
| Penguin or otter on a slope | Playful | Snow bumps | Ice ridges, logs | Cute characters carry casual games; cheap on snow |
| Tray, office chair or shopping cart | Playful | Kerbs, planks | Handrails | Comedy helps a small game get noticed |
| Mine cart or sled | Playful | Broken track | The track itself | Rails are built in |
| Low-gravity dune boarding on a moon | Sci-fi | Crater rims | Pipelines, wreckage | Low gravity justifies long airtime, the core of the game |
| Hoverboard on a neon highway | Sci-fi | Billboards, traffic ramps | Mag-rails | Strong look; close to Subway Surfers |
| Data surfer inside a network | Sci-fi | Signal spikes | Light rails | Abstract neon lines are cheap to draw |
| Solar surfing through planetary rings | Sci-fi | Flares, asteroids | Ring bands | Striking, but “downhill” must be explained another way |
| Viking or knight surfing on a shield | Fantasy | Rocks, catapult ramps | Fences, fallen spears | Funny and instantly readable |
| Magic carpet over a desert bazaar | Fantasy | Awnings, updrafts | Rooftops, washing lines | Flight makes airtime natural; obstacles need care |
| Apprentice witch on a broom-board | Fantasy | Enchanted roots, spells | Vines, bridges | Spells can double as power-ups |
| Lava surfing as a fire imp | Fantasy | Eruptions | Obsidian ridges | Bold palette; a lava chaser comes for free |
| Skeleton on a coffin lid | Fantasy | Gravestones | Iron fences | Spooky comedy with seasonal appeal |

Ways to choose:

- **Does gravity explain it?** Downhill themes justify rising speed and jumps without any story.
- **Art cost for one person.** Snow and abstract neon are cheapest. Water and detailed cities are the most expensive.
- **Crowding.** Snowboard and skate are familiar but full of competitors. A character twist on a cheap setting stands out for little extra work.
- **Reads at phone size.** The rider’s outline and the trick rotations must be clear at a glance.
- **Fits the other systems.** Sci-fi and fantasy make perks, power-ups and a rush state easy to explain as gadgets or spells.

The theme can also be the zone: the rider stays the same and the world changes every stretch, for example snow, then sand, then lava, then a low-gravity moon. Each world is mostly a palette and an obstacle set, and this matches the zone and roguelite ideas above.

### Zones as rooms

A run can be built from short zones, each with its own mix of ramps, rails and hazards, and the player chooses which zone comes next. Choosing the zone is choosing the kind of riding, the way a roguelite room choice is choosing the kind of fight.

| Zone type | Layout | Favours | Pays |
| --- | --- | --- | --- |
| Kicker field | Many small ramps close together | Short tricks, fast chains | Quick rush fills, steady multiplier |
| Big air | A few huge ramps with long gaps | Flips and long chains | Large single-jump scores |
| Rail yard | Dense rails | Combos carried across several jumps | Big open-combo payouts |
| Gauntlet | Tight obstacles and harsher traps | Precise steering | Best payout, or a guaranteed heart at the end |
| Coin run | Few hazards, many coin lines | Collecting | Coins for the upgrade economy |
| Speed chute | Narrow and fast, little to trick on | Pure steering | Distance and speed bonuses |
| Rest stop | No riding challenge | Recovery | A heal or a perk bought with coins |

**How the choice works.** The slope forks into two or three gates, each marked with the zone type and its reward. The player chooses by steering through one. No menu, no pause, and no new input.

**Why it fits the rest of the design**

- **Route and build reinforce each other.** A run with cheaper spins wants kicker fields; a run with a rail perk wants rail yards. Two choices pointing the same way is what makes a run feel like a build.
- **Risk has a price at route level.** Harder zones pay more, so the push-your-luck decision exists between zones as well as in the air.
- **No trick wins everywhere.** Flips are best only where the ramps are big, which works against a single dominant strategy.

**Rules of thumb**

- Zones last about 30 to 45 seconds, so one bad pick does not sink a run.
- A world’s look and its layout type are separate. A lava world can be a kicker field one time and a gauntlet the next, which adds variety without more art.
- A gate icon has to be understood in about two seconds at speed.

Zone types are mostly different mixes of what the prototype already spawns, plus the fork gates, so a first version with three types is cheap to test.

### Enemies, skillshots and bosses

Enemies fit if they are answered by riding: steering, jumping, tricking, grinding or a rush. There is no attack button and no weapon. Helskate is the cautionary case, where critics felt combat pulled attention away from skating.

**Enemy kinds**

| Kind | How the player deals with it | What it adds |
| --- | --- | --- |
| Stompable | Land on it from a jump; it is defeated and bounces the rider back into the air | A risky combo extender, so players want more of them |
| Rush fodder | Smash through it during a rush | Gives the rush state a job beyond double score |
| Smart hazard | Dodge or jump it; it drifts toward the rider, charges after a wind-up, or fires shots | Obstacles with behaviour |
| Thief | Catch it after it grabs a coin line | A chase without danger |
| Rival rider | Outscore it over a zone while it takes ramps and coins | Competition; links to ghosts and trick battles |
| Chaser | Keep speed up; it closes in after a bail | Makes lost speed matter |

**Skillshots**

Borrowed from Bulletstorm: stylish feats have a name, a pop-up and a price, and creativity pays more than efficiency.

- **The trick is the attack.** A grab on contact snatches and carries the enemy, a spin knocks it sideways into a hazard or another enemy, a flip stomps it and bounces the rider.
- **Named feats.** Bowling (spin one enemy into another), Trampoline (three stomps without touching snow), Delivery (carry an enemy across a rail), Buzzer beater (finish a trick with almost no air left), Needle (pass between two rocks during a rush). The last two need no enemies.
- **First time pays most.** Repeats pay less, which rewards variety without a penalty rule.
- **The list is the mission system.** Players want to complete it, and it teaches mechanics one at a time.
- **Skill points as the second currency.** Earned by skill, not time played, and spent on roguelite unlocks.

**Bosses fought with tricks**

Banked combo score is damage. A bail deals nothing and costs a heart, so the fight is a choice between safe chip damage and a risky big hit.

- **Staging.** The boss flees down the slope ahead of the rider and attacks backward, so everything arrives from the front like ordinary obstacles.
- **Attacks with an answer.** Ground strikes are marked a moment before impact, and waves of projectiles leave a gap or a ramp. Attacks only hit the ground, so the air is safe; danger zones can be marked where the rider will land. This keeps the density of a bullet pattern without unavoidable hits.
- **Armour.** Only combos above a set size get through.
- **Weak points.** The boss shows which trick type it is weak to, and this changes during the fight.
- **Phases.** At two thirds and one third health the arena changes: small ramps, then rails, then a few huge ramps. The boss’s own attacks leave these behind.
- **Finisher.** At low health one giant ramp appears; a landed combo off it ends the fight.
- **Rush.** Double damage, so saving a rush for the boss is a tactic.

A boss closes a set of zones and opens the next world, and pays a perk choice, a heart or skill points. A fight should last 60 to 90 seconds.

**Costs and limits**

- Bullet-hell patterns as a core mechanic are ruled out: dodging competes with tricking, and air steering is weak by design.
- Enemies with several reactions and bosses with their own patterns are the most art and animation work per minute of play in this document.
- Contact rules must be forgiving, or players stop attempting skillshots.
- Boss health has to scale with any upgrade-driven score growth.
- Enemies suit the sci-fi and fantasy themes better than a realistic sport.

### Air hazards

Late in a run the air is a safe space: long jumps keep the rider above every obstacle. Hazards in the air, such as birds, would keep the player alert there and work against that.

- **Fair by rule.** A hazard is visible before the rider leaves the ramp, and steering alone avoids it. Air steering is weak and the rider is often mid-trick, so nothing may appear mid-flight.
- **Height does the balancing.** Birds fly at a set altitude. Small jumps pass underneath and only big jumps reach them, so the danger grows with speed and air by itself.
- **A hit costs the combo, not a heart.** Being knocked out of the trick keeps the air tense without making it lethal. This is a starting assumption.
- **Related options.** Obstacles in the landing zone, gusts that push the rider sideways, and coins or rings placed next to the hazards so the air becomes a small steering puzzle.
- **Fits every theme.** Birds on snow, drones in sci-fi, bats or sparks in fantasy.
- **Links to enemies.** A bird stomped from above is a combo extender; one hit from the side is a hazard.
