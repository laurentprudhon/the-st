# Closing a map — the sweep's last door

The closing sweep is a ticket like any other: land it in the same session, then close the map.
The procedure below was paid for once; each rule stands on its own.

## The order

1. **Read the closing brief's doors in order** and land each open ticket (its own branch and PR
   pair — `the-st` and `the-st-software` when both move; some tickets edit only the guide repo).
   Never start the sweep's docs before its blockers are merged: the sweep's numbers are taken at the
   merged tip.
2. **The sweep's own asks, one by one**: reconcile the skills (below), update the design docs
   (`design/game-revival.md`, `design/analysis-toolchain.md` §5/§7) to what landed, write the
   next-book checklist as a committed file, re-quote every count in the READMEs from the tree, close
   the map.
3. **Close the sweep ticket with the graded table**, then **close the map** with a comment that
   walks its `Tickets` table row by row and recites its "Not yet specified" bullets.

## The landing sha of a child ticket

- **It lives in that ticket's own last comment** — not in `git log --grep '#N'` on the merge commits.
  GitHub merge-commit bodies do not reliably carry the closing keyword, and a docs PR mentions
  several tickets' numbers, so the grep answers the wrong commit. Read the ticket's last comment
  (`gh api repos/<owner>/<repo>/issues/<n>/comments --jq '.[-1].body'`), take the sha and the repo it
  names.
- **Verify before quoting it:** `git -C <repo> cat-file -t <sha>` is a `commit` and
  `git -C <repo> merge-base --is-ancestor <sha> origin/main` exits 0. Quote the repo in the row — a
  guide ticket's landing is often a `the-st-software` commit while its tracker issue is on `the-st`,
  and the map's table has a repo column or should.
- **Rows come from the map's own table**, handle and title included, in the table's order; mark each
  row closed with its sha; say `N/N rows closed, 0 open children`.

## The "Not yet specified" bullets

Each bullet gets the reading, recomputed at the last commit:

- a **measured number** — the page's bytes and sha256, the build's counts (`guide build` JSON),
  the citation counts (`check-citations` JSON);
- a **chapter read** — `wc -l` and what the prose now says (a bullet asking whether a chapter's open
  questions shrank is answered by the chapter, not by the map's optimism);
- a **claim proved by writing the artefact** — e.g. "the next title reuses the builder" is proved by
  a committed checklist whose every command is grepped to exist (`analysis-cli` verb tables or the
  title's own tools), never by saying it does.

Never leave a bullet as "answered" without the reading beside it.

## The skills mirror at the close

- **The repo `.hermes/skills/` copy is the tracked authority; the profile copy is installed from
  it.** Fold a newer profile lesson into the repo copy as a whole tree (`rm -rf` + `cp -a` — a file
  overwrite leaves behind a file the source dropped), confirm `diff -rq` empty per skill, and say so
  in the record.
- **Re-diff at the very end.** A sibling session can write a profile lesson after your sync, so run
  the `diff -rq` loop again immediately before closing the map; fold anything new in as a follow-up
  commit/PR rather than leaving the mirror witness false.
- **The `the-st-software` project copies are a third copy:** `project/*/skills/the-st-disk-analysis/`
  inside each reversible-C project (written by `init`), refreshed from the same text.
- **New lessons learned during the sweep go into the skill that governs the task** (here
  `the-st-game-revival` → `references/guide-writing.md` for the builder work, `the-st-analysis-toolchain`
  → `references/guide-page.md` for the builder's contract), both copies edited the same session.

## A map the owner retires (no sweep)

The owner can end a map on his word rather than through a closing sweep — the destination is met,
or he wants the map's remains settled. Same closing shape, four more doors:

1. **Close the open children first, each with its own word.** A child that was never taken is
   closed `--reason "not planned"` with a one-paragraph comment: what the item asked, how the work
   was actually done (or that it was not), and the reopen condition in the tree's own terms
   ("reopen with a schematic in hand"). A child that was done is closed `completed` with its sha,
   as in a sweep. Read the state back: `gh issue view <n> --json number,state,stateReason,closedAt`.
2. **A deferral is detached by its own body line, not by an API call.** A deferral recorded as
   "not on the frontier" is often *not* a sub-issue (`gh api repos/<o>/<r>/issues/<n> --jq .parent`
   is null; it is only a sentence in its body and a mention in the map's text). Check both, then
   rewrite the deferral's first sentence ("a deferral of its own, detached from map #N on <day>")
   and the map's own sentence naming it; leave the deferral open, comment on it, never close it.
3. **Close the map last**, `--reason completed`, with a comment that says what the destination was
   and that every child is accounted for (which were closed with the map, which deferral stands
   alone) — then read the state back.
4. **A map whose children all landed needs no children pass**: the comment names the children and
   the close follows. Never touch a sibling map the owner is holding elsewhere.

## A ticket the owner re-aims

The owner can hand a ticket an orientation — a ruling on an open question ("insert and eject any

time, whatever the status"), an oracle to follow where the record is silent ("follow <the
reference> until proven wrong"), or a new main goal ("refresh the measures from zero, and add a
workload that plays a game"). The ticket's body then describes the old frame and there is no brief
for it. Two places carry the turn, both needed:

- the **brief**: "Next ticket" quotes the owner's words verbatim and says what they settle (which
  sub-question is answered, which levers are now history), then §1 re-frames the tree's state under
  the new goal and §2 derives the asks from it;
- the **ticket body**: append an "Owner's ruling/orientation, <day>" paragraph with his words quoted
  verbatim and the `**Brief:** docs/handoffs/<file>` line, so tracker and file agree —
  `gh api --method PATCH repos/<o>/<r>/issues/<n> -F body=@<file>`, then read the body back.

A ruling keeps the evidence already in the record: where a guest or a measurement has spoken
against the adopted oracle, the brief names that shape as the exception, never overrules it.

## Closing the map issue

`gh issue comment <map> -R <owner>/<repo> --body-file <file>` then
`gh issue close <map> -R <owner>/<repo> --reason completed`, and read the state back
(`gh api repos/<owner>/<repo>/issues/<map> --jq '{state,state_reason}'`). A `Closes #<map>` in a PR
body closes it at the merge — write the closing comment after the merge if the ticket closed early
(a closed issue still takes comments).
