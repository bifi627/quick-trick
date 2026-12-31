---
name: release-notes
description: >-
  Use when the Owner wants to publish the Android draft in Play Console and needs
  its release notes ("write the release notes since 0.1.52", "Versionshinweise",
  "what's new"). Collects what changed between the published version and the
  draft and writes a text for testers to paste. Text only: changes no files,
  uploads and publishes nothing.
---

`$ARGUMENTS`: the version testers have now, e.g. `0.1.52`. You cannot see it from here:
the key to Play exists only as a GitHub secret. If neither the arguments nor a screenshot
in the chat give it, ask the Owner for it (Play Console, Internal testing, Releases: the
newest release that is not a draft). Never guess it.

## 1. Find the two commits

The third number of a version is the run number of `release.yml`. The draft in Play is the
newest run on `main` whose job `upload` succeeded. The result of the whole run does not
matter: it also covers the web version, and a merge that changes only `Web/` uploads no app.

```bash
published=52 # the third number of the version

git fetch -q origin
runs() { gh run list --workflow release.yml --branch main --limit 200 --json number,databaseId,headSha,status --jq "$@"; }
echo "published: $(runs ".[] | select(.number == $published) | .headSha")"
runs '.[] | "\(.number) \(.databaseId) \(.headSha) \(.status)"' | while read -r n id sha status; do
  jobs=$(gh run view "$id" --json jobs --jq '.jobs[] | "\(.name)=\(.conclusion)"' < /dev/null)
  upload=$(sed -n 's/^upload=//p' <<< "$jobs")
  echo "run $n $sha $status, upload: ${upload:-not yet}, failed: $(grep -E '=(failure|cancelled|timed_out)$' <<< "$jobs" | xargs)"
  [ "$upload" = success ] && break # this one is the draft
done
```

- No commit for the published version: say so and stop.
- The draft is the published version: there is nothing to publish; say so and stop.
- A run above the draft is not `completed` and its upload is "not yet": it may replace the
  draft and its text. Tell the Owner to wait for it, and offer to write the notes then.
- A run is `completed`, its upload is "not yet" and nothing failed: GitHub did not answer for
  it. Run the script again; an older run is not the draft.
- A run above the draft where `test`, `check`, `build` or `upload` failed: its changes are
  not in the draft. Say so. Upload `skipped` and none of these failed: the merge changed
  only `Web/`, nothing to say.

## 2. Read what changed

`git log --format='%h %s%n%b' <published>..<draft>`. Where a title does not say what a
player notices, read the pull request (`gh pr view N`) or the diff.

Leave out what an Android player does not notice: the web version, the server, CI, docs,
tests, refactoring, and anything that was added and reverted in between. Several commits
of one feature are one line. Do not promise a feature of which only a part is in the draft.

## 3. Write

- For players, not developers: what they can do or see now. No issue numbers, no steps,
  no internal names. Use the words the game itself uses (`Unity/Assets/_Game/Texts/Texts.json`).
- Most interesting first, one line each starting with `• `, at most six lines.
- At most 500 characters without the tags, Play's limit. Count them, do not estimate.
- English only, because the store listing is.

## 4. Answer

1. The versions it covers, and the text in a code block, ready to paste:

   ```
   <en-US>
   • ...
   </en-US>
   ```

2. What you left out, in one line, so the Owner can object.
3. Where it goes: Play Console, Internal testing, Releases, Edit on the draft; replace the
   text, Next, publish. Do it right before publishing: the next merge that changes the game
   uploads a new draft, with the commit title as its text again.
