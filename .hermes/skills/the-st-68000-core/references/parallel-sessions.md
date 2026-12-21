# A worktree is not yours until you have looked for a sibling session

`the-st` is worked by several agents at once, on the same host, often on the same handoff. Two implementations
of one slice is the most expensive mistake available here: both trees verify, one of them is discarded, and the
push races. This file is the five-minute check to run **before the first edit**, and what to do on a hit.

## The three probes (read-only, cheap, in this order)

1. **The processes.** A live run names its own worktree in the command line:
   ```bash
   ps -eo pid,start_time,args | grep -E 'validation-harness|dotnet build' | grep -v grep
   ```
   `validation-harness cpu-tests|boot|decode-golden` in a worktree means that tree is being *graded* right now —
   the gate builds from the working tree, so an edit landing mid-run fails the Release build or hands the gate a
   tree that is not the one you commit.
2. **Whose turn it is.** A live command's parent wrapper carries the session id:
   ```bash
   tr '\0' '\n' < /proc/<pid>/environ | grep -E 'HERMES_SESSION_ID|HERMES_KERNEL_DIR'
   echo "mine: $HERMES_SESSION_ID"
   ```
   A different id that is still *inside a foreground command* is a sibling mid-turn, not a leftover: those
   wrappers exist only while a tool call blocks. Kernel runners (`hermes_kernel_*` under
   `$HERMES_SCRATCH_DIR`) outliving a turn are not evidence — read the **foreground command**, not the runner.
3. **What it is doing.** `session_search` with no query browses recent sessions with title, `last_active` and
   `message_count`; `session_search(session_id=…)` reads its tail. The title names the handoff, and the tail
   tells you the stage — mid-verification (corpus numbers, `cpu-shape-check.sh`, G8 pairs) versus mid-edit.

**The no-process signal:** source or binary mtimes newer than your own first build in that worktree, plus
`git status` showing exactly the files a slice would touch, means someone just wrote them. `dotnet build`
returning in a fifth of a second with "Build succeeded" is the same news — nothing needed rebuilding because
somebody else already built it.

## What to do on a hit

- **Never edit the tree.** Not a comment, not a `git add`. A sibling mid-verification is measuring the bytes on
disk.
- **Never re-implement the slice in a worktree of your own.** It races, and the loser's whole slice is wasted;
  the handoff's own bar (one commit per green gate) assumes a single writer per branch.
- **Do not silently wait it out either.** Report the collision with the probes' output — process line, session
  id, its stage — and then either take the handoff's **next** item off the sibling's committed tip (the
  handoff's §"next, in order" is a queue, not a menu: item *n+1* is well-defined the moment *n* commits), or
  ask the owner which of the two sessions survives.
- **Commits are the hand-off point.** A clean `git status` plus a HEAD past the handoff's commit is what makes
  the tree safe to inherit. Watch for that transition rather than for the process to vanish: a session can stop
  mid-turn leaving uncommitted work that is nobody's.
- **Branch identity is not the branch name.** A published `origin/<branch>` may be the same patches rebased
  onto an older base while the local worktree sits on current `main`; `git log --oneline HEAD..origin/<branch>`
  and `git diff --stat HEAD origin/<branch>` tell you which tree you are actually in before you compare any
  number. A branch 18 ahead and 3 behind is that situation, not divergence to "fix".
