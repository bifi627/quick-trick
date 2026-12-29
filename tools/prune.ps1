# Removes worktrees and local branches whose work is already on main.
#
#   powershell -File tools/prune.ps1           # prune
#   powershell -File tools/prune.ps1 -DryRun   # only list what would go
#
# A branch goes only if it has no commits beyond origin/main, or if the head of its merged
# pull request is the branch's tip and the merge commit is on main (squash merges, so
# `git branch --merged` cannot tell; a stacked one may have been merged elsewhere). Its
# worktree must have no uncommitted changes and not be in use; one without any commits must be
# older than a day, so that a thread that just began keeps it.
# Everything else is skipped with the reason. Never touches main, the main checkout, the
# checkout it runs in, or branches on GitHub.
param([switch]$DryRun)
$ErrorActionPreference = 'Continue'  # PS 5.1: 'Stop' turns git/gh stderr into exceptions; exit codes are checked instead

$main = ((git worktree list --porcelain | Select-Object -First 1) -replace '^worktree ', '')
$here = (git rev-parse --show-toplevel)
Set-Location $main
git fetch --prune -q
if ($LASTEXITCODE -ne 0) { throw 'git fetch failed' }
# Drops registrations whose folder is gone, else `git branch -D` refuses those branches.
if (-not $DryRun) { git worktree prune }

# branch -> worktree path; a registered folder that no longer exists counts as no worktree
$paths = @{}
$wt = $null
foreach ($line in git worktree list --porcelain) {
    if ($line -like 'worktree *') { $wt = $line.Substring(9) }
    elseif ($line -like 'branch refs/heads/*' -and (Test-Path $wt)) { $paths[$line.Substring(18)] = $wt }
    elseif ($line -eq 'detached') { Write-Host "skip  $wt (on no branch)" -ForegroundColor Yellow }
}

function Skip($why) { Write-Host "skip  $b ($why)" -ForegroundColor Yellow }

$pruned = 0
foreach ($b in git for-each-ref --format='%(refname:short)' refs/heads/) {
    if ($b -eq 'main') { continue }
    $path = $paths[$b]
    if ($path -eq $main -or $path -eq $here) { Skip 'checked out here'; continue }

    $tip = git rev-parse "refs/heads/$b"
    if ((git rev-list --count "origin/main..refs/heads/$b") -eq '0') {
        if ($path -and (Get-Item "$path/.git" -Force).CreationTime -gt (Get-Date).AddDays(-1)) {
            Skip "no commits yet, worktree is from today: $path"; continue
        }
        $why = 'no commits beyond main'
    } else {
        $prs = gh pr list --head $b --state merged --json number,headRefOid,mergeCommit
        if ($LASTEXITCODE -ne 0) { Skip 'gh pr list failed'; continue }
        $prs = $prs | ConvertFrom-Json  # PS 5.1 emits the array as one item
        $pr = $prs | Where-Object { $_.headRefOid -eq $tip } | Select-Object -First 1
        if (-not $pr) { Skip $(if ($prs) { 'has commits its merged pull request does not' } else { 'unmerged' }); continue }
        git merge-base --is-ancestor $pr.mergeCommit.oid origin/main 2>$null
        if ($LASTEXITCODE -ne 0) { Skip "#$($pr.number) was merged, but not into main"; continue }
        $why = "merged #$($pr.number)"
    }

    if ($path) {
        $changes = git -C $path status --porcelain
        if ($LASTEXITCODE -ne 0) { Skip "git status failed: $path"; continue }
        if ($changes) { Skip "uncommitted changes: $path"; continue }
        # Windows does not rename a folder that a program works in (an editor, a thread's
        # shell). git would find out only after it has deleted half of the files.
        try { [IO.Directory]::Move($path, "$path.prune"); [IO.Directory]::Move("$path.prune", $path) }
        catch { Skip "in use, by an open editor or thread: $path"; continue }
    }

    if ($DryRun) { Write-Host "would prune  $b ($why)$(if ($path) { " + $path" })"; continue }

    if ($path) {
        # longpaths: Unity's Library has paths over 260 characters.
        $out = git -c core.longpaths=true worktree remove $path 2>&1
        if ($LASTEXITCODE -ne 0) { Skip "removal failed, look at what is left in ${path}: $out"; continue }
    }
    git branch -D $b *> $null
    if ($LASTEXITCODE -ne 0) { Skip 'branch -D failed'; continue }
    Write-Host "pruned  $b ($why)$(if ($path) { " + $path" })" -ForegroundColor Green
    $pruned++
}
if (-not $DryRun) { Write-Host "$pruned pruned." }
