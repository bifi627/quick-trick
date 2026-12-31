---
name: prune
description: >-
  Use when the Owner asks to clean up after merges: removes worktrees and local
  branches whose work is already on main (`tools/prune.ps1`). "/prune",
  "/prune dry", "clean up worktrees", "Worktrees aufräumen".
disable-model-invocation: true
---

Only the Owner starts it (`/prune [dry]`). `$ARGUMENTS`: `dry` = `-DryRun` (lists, removes
nothing); none = prune.

Run it from this checkout, in the foreground (it skips the checkout it runs in). A worktree
with a Unity `Library` is about 8 GB, so give it a timeout of ten minutes:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File tools/prune.ps1 [-DryRun]
```

Report in a few lines what was pruned, and what was skipped with its reason. What the script
skips is the Owner's call: remove none of it yourself, force nothing, and close no editor of
another thread. For "in use", name the way out: `tools/unity.sh close` in that worktree, or
settling its thread, then `/prune` again.
