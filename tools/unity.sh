#!/usr/bin/env bash
# Unity from the shell, for the checkout this file is in (Git Bash on Windows).
#   tools/unity.sh open               starts the editor if it is not open, and waits for it
#   tools/unity.sh close              closes it; refuses if something in it is not saved
#   tools/unity.sh test               imports changes, then runs all Play Mode tests except those marked [Explicit]
#   tools/unity.sh test MenuTests TextTests   only the tests with one of these words in their name, one run per word
#   tools/unity.sh skins              makes the riders of the art test those in art/skins.json, and saves its scene
# Ends with an error if the scripts do not compile, a test fails, or a word matches no test.
export MSYS_NO_PATHCONV=1
cd "$(dirname "$0")/.." || exit 1
unity="$LOCALAPPDATA/Unity/bin/unity.exe"
project=$(cygpath -w "$PWD/Unity")
# An editor that hangs or was closed must not keep a thread waiting for ever.
waited() { sleep 1; [ $SECONDS -lt $1 ] || { echo "The editor did not answer in time."; exit 1; }; }
ask() { "$unity" command "$@" --project-path Unity 2>&1; }

open() {
  "$unity" status --project-path Unity >/dev/null 2>&1 || start
  ready
}

# Not --until-ready: that gives up at once while no editor is connected yet.
ready() {
  SECONDS=0
  until "$unity" status --project-path Unity 2>/dev/null | grep -q "$(printf '\tready\t')"; do waited 900; done # the first import takes minutes
}

start() {
  version=$(sed -n 's/^m_EditorVersion: //p' Unity/ProjectSettings/ProjectVersion.txt | tr -d '\r')
  # Through WMI, so that the editor is no child of the shell: stopping the thread that opened it does not close it.
  powershell -NoProfile -Command "\$r = Invoke-CimMethod Win32_Process Create -Arguments @{ CommandLine = '\"C:\Program Files\Unity\Hub\Editor\\$version\Editor\Unity.exe\" -projectPath \"$project\"' }; exit \$r.ReturnValue" || { echo "The editor did not start."; exit 1; }
}

# Tests of old code prove nothing, so this comes before every run.
import() {
  ask test status --detail summary | grep -q '^status: running' && { echo "This editor is running tests already."; return 1; }
  before=$(ask script recompile_status | grep '^id:')
  if ask asset refresh | grep -q '^compiling: true'; then
    SECONDS=0
    until state=$(ask script recompile_status); echo "$state" | grep -q '^status: completed' && [ "$(echo "$state" | grep '^id:')" != "$before" ]; do waited 300; done
    ready
  fi
  state=$(ask script recompile_status)
  echo "$state" | grep -q '^compilationFailed: false' && echo "$state" | grep -q '^failed: false' || { echo "$state" | grep '^errors:'; return 1; }
}

run() {
  started=$(ask test run --mode playmode --async-tests true ${1:+--filter "$1" --include-explicit true})
  id=$(echo "$started" | sed -n 's/.*"id":"\([0-9a-f]\{32\}\)".*/\1/p')
  [ -n "$id" ] || { echo "$started"; return 1; }
  SECONDS=0
  while waited 900; do
    result=$(ask test status --detail failures) # not --id: that fails after the reload that starts Play Mode
    echo "$result" | grep -q "^id: $id" && ! echo "$result" | grep -q '^status: running' && break
  done
  echo "$result" | grep -o -m1 'Another editor is running[^"]*' | head -1 | grep . && exit 1 # every test says so
  echo "== ${1:-all}"
  echo "$result" | cut -c1-2000
  echo "$result" | grep -q '"passed":[1-9].*"failed":0'
}

case "$1" in
  open) open ;;
  close) ask editor quit ;;
  skins)
    open && import || exit 1
    said=$(ask script eval --code 'Skins.PutIntoArtTest(); return "in the art test";')
    echo "$said" | cut -c1-600
    echo "$said" | grep -q '^in the art test' ;;
  test)
    shift
    open && import || exit 1
    failed=0
    [ $# -gt 0 ] || set -- ""
    for word; do run "$word" || failed=1; done
    exit $failed ;;
  *) sed -n '2,8p' "$0"; exit 1 ;;
esac
