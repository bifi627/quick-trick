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
