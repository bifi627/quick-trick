# Playtest feedback, December 2026

First playtest with friends, using the public web prototype (`reference/prototype/index.html`). Feedback was collected informally by the Owner. Friends are kind, so the praise is weak evidence and the complaints are the reliable part.

## What they said

| Feedback | Reading | Consequence for the engine build |
| --- | --- | --- |
| Most problems were with the controls. Nobody read the tutorial cards. | A tutorial that has to be read does not work. | Teach by doing: an interactive start that introduces one thing at a time. |
| Some were overwhelmed at the beginning. | Three tricks, ramps, coins, rails and a rush bar at once is too much. | Start with steering only. Unlock tricks one by one. This is also the first progression system. |
| Some did not notice there are different tricks, or what the difference is. | In the prototype a spin and a flip are a flat shape turning. | Distinct 3D animations and sounds per trick; introduce each trick on its own. |
| Late game is too fast and renders badly. | Speed is the only difficulty lever, and the browser canvas cannot keep up. | Difficulty from terrain density and variety, not speed alone. Rendering is solved by the engine. |
| Airtime is a safe space late in the run. | Nothing threatens the player in the air. | Air hazards (design doc, part 4). Not in milestone 1, but leave room for them. |
| The finger hides the character. | The steering zone overlaps where the rider is drawn. | Frame the rider higher on screen; keep steering in the bottom quarter. Test on a phone early. |
| The map feels repetitive. | Objects are scattered at random with no authored shapes. | Hand-built chunks stitched together; zones later. |
| It is fun. Several asked for leaderboards without being prompted. | The core loop works, and people want to compare. | Include a simple leaderboard in the first engine build. |

The Owner's own notes from earlier play:

- He plays with two fingers: right thumb at the bottom for steering, left index finger for tricks.
- With the air meter on he stared at the meter. With it off he judged by the animation, which felt better. The meter is off by default and treated as a training aid.
- He finds it hard to plan a combo ahead; he does a trick, notices air left, and adds another. That may be the right way to play.
- The physics test variant (`reference/prototype-physics/`) did not feel clearly different, and did not feel worse. Only the longer late-game airtime was noticeable.

## Not available yet

The prototype's end screen has a "copy my results" button, but no result texts from this playtest have been gathered, so there are no real numbers yet on run length, bails or chosen control layout. If friends still have them, add them here. The engine build should record these from the start (see `docs/milestone-1.md`).
