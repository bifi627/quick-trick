# Getting builds to testers and players

Every merge to `main` that changes the game builds a signed app bundle (AAB) and uploads it to Google Play's **internal testing** track (`.github/workflows/release.yml`). Testers get it as a normal Play Store update. The track takes up to 100 testers.

After the job `test` (the tests of `Game.Core`), Android has three jobs: `check` (secrets, keystore password, access to Play), `build` (8 to 12 minutes; about 20 the first time, when there is no cache yet) and `upload`. If only `upload` failed, "Re-run failed jobs" repeats it without a new build.

Unity never gets the upload keystore. It builds a bundle signed with its debug key, and a step of the workflow replaces that signature with the upload key's (`jarsigner`), then fails unless the bundle's only signer has the keystore's fingerprint. The reason is the cache: Unity writes the password of a keystore it signs with into `Library/Bee`, and in a public repository any pull request can read the caches of `main`. `Library/Bee` holds the compiled scripts and the IL2CPP output, so with it in the cache a release compiles only what changed. Measured on 2026-12-25: Unity's own part of the build fell from 10 to 14 minutes to 2 to 3. What remains is mostly pulling Unity's Docker image (9 GB, 3 to 6 minutes), which a cache cannot shorten: unpacking it is the slow part.

Checked against the documentation of Google Play, GameCI and `r0adkll/upload-google-play` on 2026-12-22; signing a bundle with `jarsigner` against Android's "Build your app from the command line" and debug signing against the Unity 6000.7 manual on 2026-12-25.

## Web version

Every merge to `main` that changes the game or `Web/` also puts the web version online at `https://play.quicktrick.bifigames.dev`. The same workflow does it, beside the Android release: if one side fails, the other still goes out. So the web version can have newer rules than the app that is published in Play.

- **`web`** builds with GameCI (9 minutes; 19 the first time, without a cache) and tries the result in the container Railway will run (`Web/Dockerfile`: nginx and the files). **`deploy`** uploads the folder `Web` with the Railway CLI (`railway up`) and waits until the address shows the new version. "Re-run failed jobs" repeats only what failed.
- Railway does not build the game, because it has no Unity. The service is not connected to the repository.
- The version is the Android build's with `-web` behind it: `0.1.12` and `0.1.12-web` are the same commit. After a merge that changes only `Web/` there is no Android build with that number.
- **Go back to an older version:** Railway, `quick-trick-web`, Deployments, the menu of the older one, Rollback. The next merge puts the newest online again.
- **Update the CLI:** version and checksum are both in `release.yml`; GitHub shows the checksum beside the file in the release.
- Cost: 0.05 USD per GB of traffic (Railway, 2026-12-28). A first visit loads 16 MB, and so does the first one after each deploy, because every file gets a new date; in between the browser uses its copy.

Setup, once (the service is in the same Railway project as the server):

1. Empty Service, name `quick-trick-web`, no repository.
2. Variables: `PORT` = `8080`.
3. Settings: Region EU West; Healthcheck path `/`, so that a version that does not start never replaces the old one; Serverless off.
4. Networking, Custom Domain: `play.quicktrick.bifigames.dev`, port 8080, and the same with `account.quicktrick.bifigames.dev` for the page to delete an account (`Web/account`); nginx tells them apart by the name. Delete a generated `up.railway.app` address: the server lets only these two in, and browsers would keep a second set of saved data there.
5. Project Settings, Tokens: a token for `production`, stored as the secret `RAILWAY_TOKEN`. It can deploy every service of the project, the server too.

## Versions

`bundleVersion` in the project settings gives the first two numbers, the workflow's run number the third: `0.1.0` and run 12 become version `0.1.12`, version code `1012`. Play refuses a version code it has already seen. The settings and the shared results show the version, so a tester can name the build. Local builds say `0.1.0`. The upload names the release in Play Console after the version too, so the Release column and the bundle agree.

To give one tester the test menu: seven quick taps on the version in the settings, then the back button.

Raise the second number for a bigger update; never lower it. Change it in the Android Test build profile as well (File, Build Profiles, Android Test, Player Settings), or CI fails: the profile holds a copy of the player settings.

## Publishing forces an update

The app asks Play for an update when it starts and when it comes back from the background, but not during a run (#72). If there is one, Play's own full-screen dialog opens, and closing it opens it again. So **every release you publish interrupts every tester**: publish when the build is worth it. A draft reaches nobody.

- Play may offer a new release only hours after it was published. Until then the old app runs, and the server has to keep working with it ("Versioned paths" in `docs/server.md`).
- Offline, without the Play Store, or when Play cannot install the update now, the game starts as usual. What Play answered, or why the check failed, is in the phone's log under `PlayUpdate` (state 0: unknown, 1: no update and the version code means nothing, 2: there is one, 3: one was started; `allowed: false`: Play does not permit its dialog now).
- It works only from a build that contains it (the first one after #72) to a later one, and only in a copy installed from Play: not in the test build or one installed by USB.
- The code is `Unity/Assets/Plugins/Android/PlayUpdate.java`, called by `GameRunner`. Google's library is added in `mainTemplate.gradle` beside it, which is a copy of Unity's template with that dependency and those of the Google login (`GoogleLogin.java`). After a Unity update, compare it with the new version's own file (`Editor/Data/PlaybackEngines/AndroidPlayer/Tools/GradleTemplates`).
- The library sends device metadata, the app's version and its installed modules to Google. That belongs in the Data safety form in Play Console, once the app needs one ([Google's list](https://developer.android.com/guide/playcore/in-app-updates)).

## Release notes

CI fills in the title of the last commit. For a release that collects several merges, ask an agent for the notes with the version testers have now: `/release-notes 0.1.52`. It reads the commits between that version and the draft and gives you the text. Paste it in Play Console (Internal testing, Releases, Edit on the draft) right before publishing: the next merge that changes the game uploads a new draft with its own title. This needs drafts: once `PLAY_RELEASE_STATUS` is `completed` (see "Draft or completed"), every merge goes out at once with that title.

## Secrets

Repository settings, Secrets and variables, Actions; or `gh secret set NAME`, which asks for the value.

| Secret | Value |
| --- | --- |
| `UNITY_EMAIL`, `UNITY_PASSWORD` | The Unity account. Letters and digits only in the password. A free account needs no licence file: GameCI signs in and gives the seat back after the build. |
| `ANDROID_KEYSTORE_BASE64` | The upload keystore, base64. The key's alias is `upload`. |
| `ANDROID_KEYSTORE_PASS` | Its password, the same for the store and the key. |
| `RAILWAY_TOKEN` | A project token of Railway, for the web version. |
| `PLAY_SERVICE_ACCOUNT_JSON` | The service account's key file, whole. Without it the workflow builds but does not upload. |

Play signs what testers install with a key Google keeps; ours only proves that an upload comes from us. If it is lost, request an upload key reset on the Play app signing page of Play Console; the app is not lost.

### Creating the upload keystore

In PowerShell; `keytool` asks for a new password. Back up the file and the password outside the repository.

```powershell
mkdir "$HOME\keys" -Force
& "C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe" -genkeypair -keystore "$HOME\keys\quicktrick-upload.jks" -alias upload -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=BiFi Games"
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$HOME\keys\quicktrick-upload.jks")) | gh secret set ANDROID_KEYSTORE_BASE64
gh secret set ANDROID_KEYSTORE_PASS
```

## Once: first release

1. Set the first four secrets, before the workflow first reaches `main`: every run without them fails. Later runs by hand: GitHub, Actions, Release, "Run workflow".
2. Download the artifact `quicktrick-0.1.N` from the finished run and unzip it.
3. Play Console: Test and release, Testing, Internal testing, "Create new release". Upload `quicktrick.aab`, then Next, Save and publish.
4. On the Testers tab, tick the email list and copy the join link for the testers. The first time, it can take a few hours to work.
5. Phones that have a build installed by USB: tap the share button on the end screen to keep the runs, then uninstall it. Android refuses an update signed with another key, in both directions.

## Once: uploads from CI

1. In [Google Cloud](https://console.cloud.google.com), create a project and enable the "Google Play Android Developer API".
2. IAM and admin, Service accounts: create one without any roles. Under Keys, add a JSON key; the file downloads.
3. Play Console, Users and permissions: "Invite new users" with the service account's email address. Under App permissions, add this app only, with "Release apps to testing tracks".
4. In PowerShell: `Get-Content key.json -Raw | gh secret set PLAY_SERVICE_ACCOUNT_JSON`. Check it with `gh secret list`, then delete the file.

If the `check` job shows "The caller does not have permission", the key itself is fine: Google accepted the sign-in. The account's access from step 3 is missing, or is new and not active yet: on the first evening it took an hour or two, and it can take a day.

## Draft or completed

Until Google has reviewed the app once, Play accepts only **draft** releases from CI: the build arrives, and someone presses the button in Play Console to send it out. To get rid of that step, finish the setup tasks on the app's dashboard and get one release reviewed, then:

`gh variable set PLAY_RELEASE_STATUS --body completed`

## Without CI

If the build in CI fails (the Unity licence is the usual reason), build the AAB in the editor: Project Settings, Player, Publishing Settings, pick the keystore and enter its password; Build Profiles, Android, "Build App Bundle". Raise the "Bundle Version Code" above the last one in Play Console. Afterwards start new runs of the workflow instead of re-running an old one: a re-run keeps its number, which may now be taken. Do not commit those settings.
