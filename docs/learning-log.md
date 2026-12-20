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
| ABI (arm64-v8a, x86_64) | The processor family a native build is made for. Phones are ARM64; the emulator on a PC is x86_64 but translates ARM64 apps, so one ARM64 build runs on both. | Building for `linux-arm64` versus `linux-x64` |
| Scene | A saved tree of objects (camera, light, later the rider and the slope) that the engine loads and runs. Ours is `Assets/_Game/Scenes/Game.unity`. | A page or route, except that it stores live objects, not markup |
| Scene list (in the build) | The scenes that go into a build, in order; the first one opens when the app starts. A scene that is not in the list does not exist in the built game. | The entry point and route table of a bundle |
