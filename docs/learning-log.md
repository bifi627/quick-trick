# Learning log

Terms met while building the game: what they mean, and the nearest thing from web development.

| Term | Meaning | Web equivalent |
| --- | --- | --- |
| LTS release | A Unity version that gets fixes for years but no new features. We use 6000.7 (Unity 6.7). | Node LTS |
| Editor module | An optional part of a Unity install that adds a build target, such as Android Build Support. | A .NET workload |
| `Packages/manifest.json` | The list of packages the Unity project depends on. `packages-lock.json` pins the resolved versions. | `package.json` and its lock file |
| Local package | A package referenced by folder path instead of from a registry. `Game.Core` is one. | `"dep": "file:../dep"` in npm |
| `Library/` folder | Unity's cache of imported assets and downloaded packages. Rebuilt on open, never committed. | `node_modules` plus a build cache |
| `.meta` file | A sidecar Unity writes next to every file and folder, holding its ID and import settings. Other assets refer to the ID, not the path, so it is always committed and never edited by hand. | No real equivalent |
| Assembly definition (`.asmdef`) | Marks a folder as its own compiled assembly with its own references. | A `.csproj` |
| Play mode | Running the game inside the editor. | `npm run dev` |
| Build profile | A saved set of build settings for one target platform. | A build configuration |
| AVD (Android Virtual Device) | An emulated phone, defined by a device profile and a system image. | A browser device preset, but a full virtual machine |
| Fixed timestep | The rules always advance by the same slice of time (1/120 s), however long a frame took. Rendering runs at its own rate and catches up by running zero, one or several rule steps per frame. | A reducer that only ever receives identical `tick` actions, decoupled from `requestAnimationFrame` |
| Determinism | Same seed and same inputs give exactly the same run, on every device. It needs the fixed timestep and a seeded random generator. | A pure function |
| Golden test | A test that compares against results recorded from a trusted earlier version, here the web prototype. | Snapshot test |
| Characterization test | A test that pins what inherited code does today, before anyone has decided it is right. It turns an accident into a visible decision. | The same term in legacy-code refactoring |
| Build target | The platform the editor is currently set up to build for. Switching it (here from Windows to Android) re-imports every asset for that platform, so it takes minutes the first time. | The `--target` of a cross-platform build, but stateful: one target is active at a time |
| APK | The installable Android package a build produces. `Unity/Builds/` holds it and is not committed. | The `dist/` folder zipped into one installable file |
| adb (Android Debug Bridge) | Android's command-line link to a phone or emulator: install an APK, start an app, read its log (`adb logcat`). | Remote debugging a phone browser from desktop dev tools |
| IL2CPP | Unity's build step that turns the compiled C# into C++ and then into native code. Required for 64-bit Android. Slower to build than the editor's Play mode, faster to run. | Ahead-of-time compilation, like .NET Native AOT |
| Bee | Unity's incremental build system. `Library/Bee` remembers which scripts and which IL2CPP C++ files are already compiled, so a build redoes only what changed. | `obj/` with MSBuild's incremental state, or `node_modules/.cache` |
| Debug signing | Every Android app must be signed. Without a keystore of ours, Unity signs with a throwaway debug key: fine for a phone on USB, declined by Play. | A self-signed certificate on localhost |
| ABI (arm64-v8a, x86_64) | The processor family a native build is made for. Phones are ARM64; the emulator on a PC is x86_64 but translates ARM64 apps, so one ARM64 build runs on both. | Building for `linux-arm64` versus `linux-x64` |
| Scene | A saved tree of objects (camera, light, later the rider and the slope) that the engine loads and runs. Ours is `Assets/_Game/Scenes/Game.unity`. | A page or route, except that it stores live objects, not markup |
| Scene list (in the build) | The scenes that go into a build, in order; the first one opens when the app starts. A scene that is not in the list does not exist in the built game. | The entry point and route table of a bundle |
| Accumulator | The count of real time that has passed but is not yet simulated. Each frame adds its duration; the rules take whole steps out of it. It is how a variable frame rate drives fixed steps (`GameRunner.Update`). | Elapsed-time bookkeeping in a `requestAnimationFrame` loop that runs a fixed-rate `tick` |
| Interpolation | Drawing an object between its last two rule states, by how far the frame sits between two steps. Without it movement judders whenever frames and steps do not line up. | A CSS transition: the state jumps, the picture glides |
| GameObject | One thing in a scene: a name, a position and a list of components. On its own it does nothing. | A DOM element |
| Component | A piece of behaviour or data attached to a GameObject: `Transform` (position), `MeshRenderer` (draws it), our `GameRunner`. | Not a React component: closer to a behaviour mixed into an element |
| MonoBehaviour | The base class of a script component. The engine calls its methods by name: `Awake` once, `Update` every frame, `LateUpdate` after every `Update`. | Lifecycle methods of a class component, called by the framework |
| Hierarchy and Inspector | Two editor windows. The Hierarchy is the scene's object tree; the Inspector shows the components of the selected object and lets you change their fields. | The Elements panel and the Styles panel of browser dev tools |
| Serialized field (`[SerializeField]`) | A field whose value is stored in the scene and shown in the Inspector, so it is tuned without touching code. Values changed during Play are thrown away when Play stops. | A prop whose value lives in a config file the editor writes |
| Primitive | A built-in mesh: cube, sphere, capsule, cylinder, plane. Grey-box material. | A plain `<div>` with a background colour |
| Material | The asset that says how a surface looks: shader, colour, texture. Ours are in `Assets/_Game/Materials`. | A CSS class |
| Object pool | Reusing hidden objects for new things of the same kind, since creating and destroying them every moment costs time and causes garbage-collection pauses (`TrackView`). | List virtualisation that recycles row elements |
| Cinemachine camera | A component that describes a shot (follow this, from this offset, this smoothly). The real camera carries a `CinemachineBrain` and takes its position from the active shot. | Declarative: you describe the framing, a library moves the viewport |
| Touch phase | The state of one finger this frame: began, moved, stationary, ended. We read all fingers once per frame (polling), no event handlers. | `pointerdown`, `pointermove`, `pointerup`, but asked for instead of delivered |
| Target frame rate | How often the app tries to draw. Android apps made with Unity draw 30 times a second unless told otherwise; we ask for the display's refresh rate. | The browser decides this for `requestAnimationFrame`; here we do |
| Play Mode test | A test that starts the game inside the editor, loads a scene and runs real frames, checking live objects as it goes (`[UnityTest]`, written as a coroutine that yields once per frame). | A Playwright end-to-end test, except that it asserts on object state, not on a rendered page |
| Coroutine | A method that runs a bit each frame and pauses at every `yield`. Unity resumes it on the next frame. | A generator function driven by `requestAnimationFrame` |
| Capture frame time (`Time.captureDeltaTime`) | Tells the engine to count every frame as the same fixed duration, whatever it really took. Makes a frame-by-frame test give the same result on any machine. | Fake timers in a test (`jest.useFakeTimers`) |
| UI Toolkit | Unity's newer UI system: elements are plain C# objects laid out with flexbox, not GameObjects. The HUD uses it. | The DOM |
| UXML | The file that holds a UI's structure (`Assets/_Game/UI/Hud.uxml`). | HTML |
| USS | Style sheets for UI Toolkit: selectors, flexbox, transitions. A subset of CSS: no grid, no media queries. | CSS |
| UIDocument | The component that loads one UXML file into a panel and gives C# its root element to query with `Q<Label>("name")`. | `ReactDOM.createRoot` plus `querySelector` |
| Panel Settings | The asset that says how a UI scales across screens. Ours scales from 1080 x 2400 by width. | Viewport meta tag and root font size |
| Theme style sheet (TSS) | The base style sheet a panel applies first; ours just imports Unity's default runtime theme. | A CSS reset or base stylesheet |
| Picking mode | Whether an element can be hit by a pointer. HUD elements use `Ignore`, so touches go to the game. | `pointer-events: none` |
| Procedural generation | Content built by code from rules and chance instead of by hand. `RowTrack` builds our track this way. | Generated test data (Bogus, Faker) |
| Seed | The start number of a random generator. The same seed gives the same track, so a run can be replayed or shared. | A fixed Faker seed |
| Rig | The tree of joints that moves a figure: turning the hip takes knee and foot along. Ours is plain nested GameObjects; an imported character brings bones. | Nested elements with CSS transforms: a parent's transform moves its children |
| Procedural animation | Poses computed in code each frame instead of played from recorded clips. `RiderView` does this. | Driving `transform` from `requestAnimationFrame` instead of `@keyframes` |
| Particle system | One component that simulates and draws many small, short-lived pieces such as snow. Ours emits only when code asks. | A canvas confetti library |
| Time scale | A global factor on game time: 0.3 makes everything that uses `Time.deltaTime` run at 30%. `unscaledDeltaTime` ignores it. | `playbackRate` of a video |
| AudioSource / AudioListener | A source plays sound, the one listener (on the camera) hears it. | Web Audio source node and `destination` |
| Field of view | How wide the camera sees, in degrees. Widening it makes things smaller and faster. | No real equivalent |
| `persistentDataPath` | The folder where an app may keep files between starts and updates. Uninstalling deletes it on Android. | IndexedDB, but plain files |
| PlayerPrefs | Unity's small key-value store for settings; the sound switch uses it. | `localStorage` |
| Intent, share sheet | An Android message that asks the system for an action, such as sending a text. The share sheet lets the player pick the app that handles it. | `navigator.share()` |
| Kinematic movement | Our code computes where a body is, from formulas. The same input always gives the same result. Our rider moves this way. | Positioning elements yourself with `transform` |
| Dynamic movement (rigid body) | A physics engine (PhysX in Unity) applies forces and collisions and decides where a body ends up. | Handing elements to the browser's layout, except that every frame builds on the last one, so small differences grow |
| Glancing and head-on hit | A hit splits the speed into a part along the surface, which is kept, and a part into it, which is lost or bounces back. The angle of the surface decides the split. | None |
| Pitch, yaw, roll | The three ways to turn: nose up or down, left or right, tipping sideways. | `rotateX`, `rotateY`, `rotateZ` in CSS 3D transforms |
| Input smoothing with inertia | The input moves a target, and the body chases it with limited speed-up and braking. It makes a body feel heavy without a physics engine; too much of it makes the controls feel late. | A spring animation (`react-spring`, Framer Motion) that follows the pointer |
| ScriptableObject | A C# class whose instances are files in the project, edited in the Inspector and assigned to components by reference. Our terrain settings are one. | A typed `appsettings.json` section injected through `IOptions<T>` |
| Mesh, vertex, UV | A mesh is a list of corner points (vertices) joined to triangles. A UV says which spot of a texture belongs to a corner. | An SVG path plus `background-position` |
| Ring buffer of quads | A fixed number of rectangles where the oldest is overwritten by the newest. The board's track never grows in memory. | A capped log, or a virtualised list that reuses its rows |
| Optical flow | How fast things move across the picture. Near things at the edge of the view move most, so poles beside the slope make the same speed feel faster. | Parallax scrolling |
| Dolly zoom | Moving the camera closer while widening its view. The subject keeps its size and the surroundings stretch away. | None |
| AAB (Android App Bundle) | The upload format for Play. Google builds a smaller APK from it for each phone, so it cannot be installed directly. | An npm package that the bundler turns into one build per browser |
| Application id | The name Android knows an app by, such as `dev.bifigames.quicktrick`. Another id is another app with its own storage. | An origin: staging and production do not share `localStorage` |
| Testing track | A channel in Play Console with its own testers and its own current version; ours is "internal". | A staging environment, or an npm dist-tag such as `next` |
| Upload key and app signing key | We sign the upload; Google checks it and signs the installed app with a key it keeps. | A deploy token compared with the TLS certificate the host manages |
| Version code | A whole number that must rise with every upload; Android uses it to tell newer from older. The version name is only for people. | A build number beside a semver version |
| Adaptive icon | An icon in two layers, background and foreground, that the phone cuts to its own shape. | A maskable icon in a web app manifest |
| Replay | A run stored as its start conditions and inputs, not as positions or video. Playing it needs the same rules version. | Event sourcing: rebuild the state from the events |
| Quantisation | Rounding an input to a fixed unit before anything uses it, so every machine starts from the same number and it stores small. | Keeping money in whole cents |
| State hash | One number computed from the whole game state. Two machines compare it to know whether they agree. | An ETag |
| Fused multiply-add | One processor instruction for a * b + c that rounds once instead of twice, so the last bit can differ from a machine that rounds twice. | A price rounded once at the end or after every line item |
| Scripting define | A name set in a build profile; code inside `#if NAME` is compiled only into builds with that profile. | `#if DEBUG` in .NET, or a bundler flag that drops code from the production bundle |
| No-backup folder | A private folder of an Android app that is left out of Google's backup and of the move to a new phone. PlayerPrefs is copied by both. Our sign-in token is there. | A cookie that is not synced between browsers, while synced settings are |
| ScrollView | A UI Toolkit element whose content can be larger than itself. Where to scroll is known only after the layout pass, so our list scrolls to the player's line one step later. | `overflow: auto`, and `scrollIntoView()` in `useLayoutEffect` |
| UnityWebRequest | Unity's own HTTP client. A request without an answer has status 0 instead of throwing. | `XMLHttpRequest`, status 0 included |
| Render texture | An image the camera or the UI draws into instead of the screen. A test uses one to lay the end screen out at 1080 x 1920, whatever size the editor window has. | A headless browser with a fixed viewport |
| `OnApplicationPause` | A method Unity calls when Android sends the app to the background and when it comes back. In between no frame runs. `OnApplicationFocus` is another one: the phone's keyboard already triggers it. | `visibilitychange`, as opposed to `blur` |
| Unscaled time | The real clock (`Time.unscaledTime`), which goes on while `Time.timeScale` is 0. The countdown after a pause runs on it, because the game's own time stands still. | `performance.now()` beside a paused animation timeline |
| Virtual camera (Cinemachine camera) | A description of a shot: where from, which way, how wide. The one real camera copies the shot that is live. `Follow Camera` is ours. | A CSS class that describes a state; the element is the real camera |
| Priority | Which virtual camera is live when there are several: the highest number wins. We have only one. | `z-index`, or specificity in CSS |
| Blend between cameras | The real camera moves from one live virtual camera to the next, while both go on following their targets. We slide one camera between two framings instead (`FeelView`). | A CSS `transition` between two classes, except that both ends keep moving |
| Freezing a run | `Update()` still runs every frame; the game only stops handing time to the rules. So input can be read and the UI can move while the run stands still. Several things can hold the run, and it goes on only when none does. | A `requestAnimationFrame` loop that keeps drawing while the app's own clock is stopped; several open modals that each lock scrolling |
| Overlay and picking mode | An overlay is an absolutely positioned element of the UI Toolkit tree. `picking-mode="Ignore"` lets a tap through to the element below. The game itself reads touches from the Input System, so no overlay hides them from it. | `position: absolute` and `pointer-events: none`; the last part is like a listener on `window` in the capture phase |
| App data and Android's backup | An update of the app keeps its data. Clearing the storage deletes it. After a reinstall or on a new phone Google's backup may bring PlayerPrefs back, so a reinstall is no sure way to start fresh. Our quest progress is there. | `localStorage`, if the browser synced it between machines |
| Teaching map | A track that shows one new thing alone and safely, then asks for it again a few times without help. Ours are the challenges of the tutorial in `Quest.cs`. | Progressive disclosure, except that the player learns by repeating and not by reading |
| Safe failure | A place where the wrong choice shows what it does and costs nothing, such as a Flip off a small ramp in the Flip challenge. It teaches a limit without a text. | A dry run, or a sandbox account: the error is real, the damage is not |
| Fixed seed | A generated track with a seed we picked: random in its look, the same for every player and every try. Choosing it is level design by selection: let bots play many seeds and keep one that suits, here one with its first rail late. | A seeded faker in tests, or a snapshot of generated data |
| Time to goal | How long a player needs to meet a goal. It is measured with bots before a person plays, because points here grow with the multiplier, so three times the points is not three times the time. | A load test that gives a duration instead of a guess |
| Tint | A colour that Unity multiplies an image with (`-unity-background-image-tint-color` in USS). A white icon takes any colour, so one coin file is gold in the goals and red among the missed ones. | `fill: currentColor` in an inline SVG, or a CSS mask over a `background-color` |
| Mipmaps | Smaller copies of an image, made at import. The graphics chip picks the one closest to the size on the screen, so a 128-pixel icon shown at 56 has smooth edges. They cost a third more memory. | `srcset`, except that the choice is made per pixel while drawing |
| Leaf measuring | In UI Toolkit a text element is as large as its text only while it has no children; with one, only the children count. That is why the check mark on a quest button is a background image. | No equivalent: in HTML text and elements share one flow |
| Locale | A language, with a region if it matters (`de`, `de-AT`), and the rules that come with it: plurals, decimal comma, date order. Ours are in `Localization.asset`. | The `locale` of `Intl.NumberFormat`, a `CultureInfo` in .NET |
| String table | One list per language of key and text, with the same keys in each. The app asks for a key and gets the text of the chosen language. We write them as one file, `Texts.json`. | The JSON files of `react-i18next`, or `.resx` files. The difference: Unity keeps them as assets that are loaded with the game |
| Smart String | A text with placeholders that can also choose words by a value: `{1:plural:combo\|combos}`. The plural rules come from the language, so Russian gives three forms. | ICU MessageFormat: `{n, plural, one {combo} other {combos}}`. Same idea and the same rule data (CLDR), another syntax |
| Fallback font | Where a letter is taken from when the font in use does not have it. Without one the player sees an empty box. | The rest of the list in `font-family`, except that a browser always has the system's fonts at the end of it |
| Binding | A property of a UI element that Unity keeps equal to a value elsewhere. The fixed texts in `Hud.uxml` are bound to their key, so they follow the language without a script. | A controlled value in React, but declared in the markup and updated each frame instead of on a render |
| Gradle template | Gradle is Android's build tool; Unity writes its build files anew for each build. A template in `Assets/Plugins/Android` replaces one of them, which is how a library from Google gets into the app. It has to be compared with Unity's own after a Unity update. | A `package.json` that a framework generates, and that you "eject" to add a dependency |
| Android Java plugin | A `.java` file under `Assets` that Unity compiles into the Android app. C# calls it by its class name at run time, so a typo shows only on the phone. | Calling a native module from JavaScript, or P/Invoke in .NET |
| In-app update, immediate | The app asks Google Play whether a newer version exists, and Play covers the app with its own update screen. Only in copies installed from Play. | A service worker that finds a new version and forces a reload |
| Scene list | The scenes a build contains; the first one starts. Unity ships a scene, a model or a material only if something in this list needs it. A build profile can have a list of its own. | The entry points of a bundler, with tree shaking for everything they do not import |
| Define constraint | A condition on a whole assembly: without the scripting define it is not compiled at all. Our test scene's code has one. | A `Condition` on a `ProjectReference` in a `.csproj` |
| Mesh, material, texture | The shape, the description of how its surface looks, and an image that the material uses. | The DOM element, its CSS class and the `background-image` |
| Palette texture | One tiny image with a cell per colour, shared by all models. Each face points at a cell, so one material is enough, and changing a cell recolours everything. | CSS custom properties for the colours of a theme |
| Shader | A small program that runs on the graphics chip: once per corner to place it, then once per pixel to colour it. Ours for the sky is `Sky.shader`. | A CSS `linear-gradient`, except that you write the function that computes each pixel yourself |
| Skybox | What the camera shows where nothing is drawn. | The `background` of `body` |
| Fog | Colours fade into one colour with distance. It gives depth and hides where the track ends. | A gradient overlay that hides the cut at the end of a scroll area |
| MSAA | Anti-aliasing: at the edge of a shape the chip takes several samples per pixel, so slanted edges have no stairs. | Font smoothing, for shapes |
