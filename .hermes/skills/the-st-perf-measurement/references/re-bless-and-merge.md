## Re-blessing and merging when the base moved

When a branch that carries its own blesses (folds, wake chains) is rebased onto a `main` that re-blessed the
same goldens, the merged tree's numbers were measured by neither side. Re-bless fresh on the merged tree in
one commit; do not hand-merge the goldens and do not trust the intermediate bless commits.

**Procedure**

1. `git fetch origin && git rebase origin/main`. Expected conflicts: `tests/golden/boot-*-wakes.txt`,
   `tests/golden/*-scripted.*`, `scripts/cpu-shape-check.sh`, occasionally `scripts/validate.sh` and a couple
   of `tools/validation-harness/*.cs` files. Additive source conflicts (`validate.sh`, `Program.cs`,
   `IoPollChecks.cs`) keep both sides; golden conflicts resolve with the base's copy:
   `git checkout origin/main -- tests/golden/...`, then `GIT_EDITOR=true git rebase --continue`.
2. Let the branch's intermediate bless commit apply as docs-only. Its message will still quote the old
   tree's wake/fold numbers while its tree now holds the base's goldens — once the re-bless commit is in,
   reword it or fold its docs change into the re-bless commit (an interactive rebase `reword`, or `drop` +
   `--fixup`) so no commit on `main` describes a bless it no longer contains. Do this before pushing.
3. **Inspect the auto-merged constants block.** Both sides appending to `scripts/cpu-shape-check.sh`'s
   blessing record can produce two `EXPECT_DIGEST=` / `EXPECT_STREAM=` / `EXPECT_DESKTOP=` (and mono)
   assignment blocks with no conflict marker; the shell silently takes the last. `grep -n 'EXPECT_'` the
   merged file and confirm one block. Keep every comment/record block in the chain; when writing the new
   values, collapse to a single assignment block and record the old bar in the comment chain.
4. Rebuild the Debug harness first — the binary in `tools/validation-harness/bin/Debug/net11.0/` predates
   the merged sources:
   `dotnet build tools/validation-harness/validation-harness.csproj` (FAIL on any ` error `).
5. Re-measure folds on the merged tree, colour and mono: `boot --frames 1400` (no monitor) and
   `boot --frames 1400 --monitor mono`, Debug, writing `run.state` into `$TMPDIR`. Then run **both a second
   time** into fresh dirs and confirm byte-identical digests/streams/desktop counts before blessing; a fold
   that fails to reproduce is a real interaction bug, not a blessing question. Record `instructions`,
   `bus_cycles`, `groups`, `pops_per_frame`, `batches` beside each pair. The desktop frame can move by one
   across the merge — `EXPECT_DESKTOP` follows it.
6. Re-bless the wake chains on the same tree: `check-scu-trace --re-bless` and `check-mfp-trace --re-bless`
   (each rewrites its scripted golden and the 100-frame boot chain); then re-run both **without** `--re-bless`
   and confirm `PASS`. Copy the summary lines (old → new wake counts/lines, ladder frames, sha prefixes)
   into the commit message and the script comment.
7. Commit explicit paths (script + goldens); then sanity `boot --frames 300`, build Release
   (`dotnet build TheST.sln -c Release`, validate.sh does not build it), run `scripts/validate.sh` in the
   background, then `scripts/cpu-shape-check.sh $(git rev-parse origin/main)`.

**Environment reminders specific to the rebase**: export `DOTNET_ROOT=/opt/data/.dotnet`, put it on `PATH`,
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`, and `TMPDIR` pointing at a
scratch dir outside the repo; verify `ps -eo exe --no-headers | grep -E '/(validation-harness|cpu-dissection)$'`
is 0 and sample `uptime` before the gates. Nothing may rebuild while validate.sh is in flight — do not run
`git rebase -i` or any build on the tree until it exits.
