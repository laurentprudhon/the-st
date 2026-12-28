# The range brief — several tickets from one sitting — and the owner's ask

When one sitting files several tickets (a look produces four, a round of reports six), the next sitting gets
**one** brief for the range, not one file per ticket.

## The range brief, section by section

- **A table first**: ticket, what it is, and **"owner's word needed first?"** — the tickets that need no
  decision go in one sitting, the ones waiting on his taste wait for his answer, and the feature that carries a
  design question is its own sitting. One line states the order. "Named, not in it" still lists the tickets the
  range does *not* absorb (the look's own ticket, a sibling's open bar), so the range brief never reads as
  covering them.
- **§0 is still one block**: worktree off `main`, the corpus symlinks, the microcode fetch, the ROM copy, the
  env inside the same command string, and the checks' own verdict lines copied verbatim — for a page ticket that
  is `check-frame-rect`, `check-frame-rgba`, `check-seam`, `check-drive-sound` (plus `check-view` before a
  projection changes) and the fold pair from `boot --frames 1400`. A **second block** serves the shell
  (`-c Release`, `--port 8080 --store …`, the token it prints) for anything witnessed in a browser.
- **What the tree hands you** carries the file:line pointers a session would otherwise spend an hour finding
  (the CSS rule, the JS function, the projection's write site) and the one thing that is already green.
- **A design question the ticket defers is written out in full** — the state it touches, the two answers, what
  would decide it. "Decide the cadence" sends the session back to the owner with nothing to pick from; the
  brief should be answerable by him in one word per ticket.
- **Traps** includes the ones the sitting itself paid for (a stale census, a same-instant rule, a shared
  browser session, a content-addressed store, a per-start flag) — a trap learned this sitting is the cheapest
  thing the next sitting can be handed.

## A round of reports from the owner is measured before it is briefed

When he opens the page in his own browser and reports what he saw (a hang, a selector that will not open, a
list with two of the same disk, a boot that does nothing):

1. **Reproduce each one** in the harness or in the page before writing anything — the page's own digest
   (`window.theStCanvas()`), `status.frames` / `status.instructions` / `status.cpu`, the projections, the
   spool's ids on disk.
2. Write a **reproduced / not reproduced / partial** table with the readings. A report that did *not* reproduce
   is worth more in the brief than one that did: it saves the next session the same dead end — and say what a
   synthetic probe cannot stand in for (a CDP click is not the owner's click: no trusted gesture, no Pointer
   Lock).
3. Then the **suspects in the order to test them**, each with the observation that confirms or kills it —
   cheapest first.
4. The brief's step 1 for the next session is **file the reports as tickets** (one per report, each carrying
   its measured row and its witness) before fixing; the reports are not tickets until someone writes them.

## The owner's ask — a section when a ticket closes only on his word

M1-shaped tickets (the look, the taste, the priority) close on the owner's answer, not on a session's. The brief
ends with a section addressed to him:

- **the copy-pasteable command** to serve him the build (a fresh start mints a new token — say so, and give the
  reliable host: `localhost`, proved from his side first), and the page's one door (`window.theStCanvas()`) for
  his console;
- **the states to look at, in order** (off, paused, mono, a disk in the drive) — one per finding;
- **the numbered questions his one word answers**, each a pickable choice naming the ticket it decides (shrink
  the picture or wrap the page under it; abbreviate the count or let that cell scroll), plus "worth the next
  sitting or shelf it" for the small ones;
- **what "closed" means**: a word on the ticket plus the answers — the findings are already ticketed, so nothing
  else is owed; and when a sibling bar is the same look (a burst leaving the digest equal to a reload's), say
  the look closes that too.

A brief that says "his look closes it" without the questions turns his next reply into another round; and once
the record exists, say plainly that the look is what is owed, not the implementation.

## "What is still open?" and "is #N still relevant?" — read from the tree, not from the tracker's state

- **An open issue is a claim, not owed work.** Before listing it as takeable or briefing it, search the
tree for the landing: `git log --all --oneline --grep '#<n>'`, the commit that adds the file or type the
ticket names (`git log --diff-filter=A -- <path>`), then `git merge-base --is-ancestor <sha> origin/main`.
A ticket stays open when the commit lacked a closing keyword or when it waited only on the owner's own
look. Close it with a comment naming the landing sha — not just the merge message.
- **An answered ticket closes as answered.** When the body's question was settled by measurement (two files
in the store with their sizes, a drive decode, the guest's boot order), post that table as the closing
comment and close; "not a bug" is the same close.
- **"Still relevant?" is graded on `origin/main`.** Read the code path the ticket names in the current
  tree and say what is fixed and what stands (partial: this guard is in, that click path lacks it, this
  design question is unanswered). A yes/no off the title is wrong both ways: a fixed ticket kept open for
  the owner's look is not work, and a partly-fixed one hides a one-line residual.
- **A map issue is its children, not its state.** List the open sub-issues with
  `gh api repos/<owner>/<repo>/issues/<n>/sub_issues?per_page=100 --jq '.[] | "\(.number) \(.state) \(.title)"'`
  and add the open issues whose body says "Part of #<n>". The map row itself stays open forever and says
  nothing.
- **After a close, sweep the docs for sentences that call the ticket open.** Design registers, intros and
  guides carry "still open", "unresolved", "owed", "left to build" as dated claims; correct them in the
  same pass — a doc that still calls a closed ticket open contradicts the tracker.

## Questions before building — when the owner says "ask if you are not sure"

A brief whose ticket leaves the ambition or the design open (a language, a compiler contract, a data format)
can arrive with the owner's own instruction to ask before building. Then the questions **are** the turn's
deliverable, and the standing rule to "take the smallest reversible slice in the same session" does not
apply:

- **Ask in the chat, as a numbered list.** Each question: the decision in one sentence, the two (or three)
  named readings as pickable options, your recommendation first with its reason, and the file, ticket line or
  count the reading rests on. Say in one line what changes in the build under each reading — a question
  whose answer changes nothing is noise and should be settled by the session itself.
- **Stop after asking.** No worktree cut, no code, no baseline run, no gate. When he replies "don't continue
  before I answer", the only acceptable next message is the questions restated for him to answer; reading it
  as a cue to do preparation anyway is the one thing he asked you not to do.
- **He answers in prose, not through a form.** A multiple-choice widget times out while he is thinking; a
  timeout is an unanswered question, never a default, and never permission to proceed with your
  recommendation. Restate the list in the message body so he can answer `1: a, 2: b` in his own words.
- **A question is worth asking only if the answer is his to give.** Things the ticket, the design doc or the
tree already settle (a file format pinned by the decoder, an `--out` rule in the skill, a PRG header
  offset) are defaults the session takes and states, not questions. Keep the list to the points where two
  readings are both defensible and the build differs — typically four or fewer.
- **A brief that makes its own first ask a ruling gate — "the mechanism is a ruling first (measure, then ask)" with named routes — is this case, even though it asks for measurement first.** Measure both routes into scratch to concrete counts (they decide whether the batch is one mechanism or an order of magnitude of work), dry-run the mechanical slices so his answer changes one decision, and put the options with your recommendation in the message body when the clarify form times out; the live artefacts stay untouched until he answers. Name what the measurement already proves (a route that round-trips today, the count of names that survive it) so his reply is one line.
- **Record the answers when they land, on the ticket as well as in the brief.** Post the ruling as a comment
  on the ticket — the options as they were put to him, his choice, and the mechanism each route costs — then
  carry the chosen readings into the brief's steps or the record's "questions settled" section; a
  recommendation he declined is worth one line so the next session does not re-open it. The ticket's comment
  is what the next session reading the tracker sees; a brief is rewritten in place, a comment is not.
- **A ruling owed by a ticket that is not yet briefed goes on that ticket too.** When the ticket already exists
  (the residue of a landed pass, a follow-on filed the same turn), post the question with its named options,
  the price of each and what must not move as a comment on it, beside the chat ask: a form that times out
  leaves the question in the transcript only, and the session that next opens that ticket reads the tracker,
  not this chat. Such a ticket is waiting on his word, not a sitting — say so when asked what is next instead
  of listing it with the takeable work.
- **A ruling question carries its evidence, or it comes back as "explain the question".** For each option give
  the concrete case from the tree — the statement as it stands, the source signature, the refusal the tool
  printed (a declaration refused as outside the image, a register token the parser reads) — the mechanism that
  blocks the status quo, and the price in slots / files / fixtures that the reading moves. A question asked
  with bare labels returns "explain the questions", and the answer he wants is that block, not more option
  text: the decision is his, the working model behind it is the session's to hand him.
- **File the follow-on tickets before writing their briefs.** A ticket that splits into residue files each
  follow-on first (`gh api --method POST …/issues --input`, the measured census and the options in the body),
  then writes the successor's brief (or rewrites its own as the program for the remainder) and claims it; a
  residue whose options live only in a brief is a question nobody can pick.
