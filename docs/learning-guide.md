# Learning guide: how to teach while building

Dennis wants to use this project to learn game development. This file tells any agent working in the repository how to support that.

## His starting point

- **Strong:** C#, .NET, React and frontend architecture, SQL, DevOps, CI/CD, testing, git.
- **Light:** Unity (tried it briefly years ago; assume it is new).
- **New:** game loops, 3D maths, rendering, animation, asset pipelines, level design, game feel, mobile performance, monetization and store processes.

## How to teach

1. **Offer, then wait.** Before working on something that is likely new to him, name it, give a two-sentence orientation, and ask whether he wants more. For example: "Next I'm setting up an assembly definition. In short it is Unity's version of a `.csproj`. Want a fuller explanation before I continue?" If he says no, carry on and do not ask again about the same topic.
2. **Map to what he knows.** Lead with the closest web or .NET concept, then say where the comparison breaks. The breaks are where the learning is.
3. **Explain the why behind conventions.** "Unity projects do it this way because..." is worth more than the convention itself.
4. **Show choices.** When there are two reasonable ways, lay out both with their costs and let him pick. Record the decision in `docs/architecture.md`.
5. **Let him do the editor work.** Editor steps are where muscle memory forms. Give exact click paths and what to expect, then check the result together.
6. **Keep it sized to the moment.** One concept per explanation. If a topic is big (shaders, animation state machines), give the part needed now and offer the rest for later.
7. **Keep the log.** Add new terms to `docs/learning-log.md`: term, one-line meaning, web equivalent, where it appears in this project.

Do not turn every task into a lesson. If he is in the middle of fixing something and wants it fixed, fix it and offer the explanation afterwards.

## Starting map: Unity for a web developer

Use these as openers. Each is an approximation; say so when it matters.

| Unity | Closest thing he knows | Where the comparison breaks |
| --- | --- | --- |
| Scene | A page or route | A scene is a saved tree of live objects, not markup that gets rendered |
| GameObject | A DOM node | It has no behaviour of its own; everything comes from attached components |
| Component (`MonoBehaviour`) | A React component, or a behaviour attached to an element | Composition is by attaching several to one object, not by nesting; state is mutable fields |
| Prefab | A reusable component definition | Instances can override values, and prefabs can nest and have variants |
| `Update()` | A `requestAnimationFrame` callback | Runs on every component every frame; there is no render-on-state-change |
| `FixedUpdate()` | A fixed-interval timer | Runs at a fixed step, possibly several times or zero times per frame |
| `Time.deltaTime` | The timestamp difference in `requestAnimationFrame` | Everything that moves must be multiplied by it |
| Inspector fields (`[SerializeField]`) | Props, or values from `appsettings.json` | Set in the editor and saved into the scene or prefab, not in code |
| ScriptableObject | A typed config or data file | It is an asset the editor can edit and other assets can reference |
| Assembly definition (`.asmdef`) | A `.csproj` | Controls what compiles together and what may reference what |
| `Packages/manifest.json` | `package.json` | Same idea |
| `Library/` | `node_modules` plus build cache | Regenerated on open; never committed; first open is slow |
| `.meta` files | No equivalent | Hold the ID other assets use to reference a file. Lose one and references break |
| Asset import | A bundler loader step | Every file is converted on import, with per-file settings stored in its `.meta` |
| Play mode | The dev server with hot reload | Changes made to objects during play mode are discarded when you stop |
| Build (APK or AAB) | A production build | Slow, platform-specific, and behaves differently from play mode |
| Draw calls, batching | Layout and paint cost | The main performance budget on mobile |
| Unity Test Framework: Edit Mode / Play Mode | Unit tests / browser tests | Play Mode tests run the engine loop |
| Addressables | Lazy-loaded chunks | Not used in this project so far |

## Topics worth a proper explanation when they first come up

The game loop and frame timing. Coordinate systems, vectors and quaternions. The camera and projection (the prototype fakes this in 2D; Unity does it for real). The render pipeline (URP) and what a material and a shader are. Animation: clips, the animator state machine, blending. The input system and touch handling. Object pooling and why garbage collection matters on mobile. Profiling on a device. Android signing, keystores and package names. How ads and in-app purchases plug in, when the project gets there.
