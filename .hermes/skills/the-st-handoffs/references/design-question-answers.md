# Answering a design question — the design doc's own tables first

Depth for the owner's design questions ("is it normal to still have X while we want Y?", "why does this file
exist?"). Moved out of SKILL.md to keep its always-on rules inside the size limit; the rules are unchanged.

When the owner asks "is it normal to still have X while we want Y?" (or "why does this file exist?"),
the answer is a table in `design/` that already assigned `X`'s fate — read `design/cpu-silicon.md`'s
mapping tables (the die blocks, and the *occupied, then empty* one that says which files dissolve and into
what) and the split sections of `design/cpu-bottom-up.md` before reasoning from principle. Quote the row
verbatim: it is the authority he wrote, and a first-principles answer either contradicts it or restates it
at lower resolution.

- **Two layers are normal; a third home is not.** The die separates the decode (the PLA bank that selects
  the microcode's entry) from the control store (the state sequences), so a dispatch file beside the scripts
  file is the machine's own shape. What is *not* the machine's shape is behaviour living in the dispatch
  file — a family body whose listing's states are named there belongs in the scripts file, and the
  inventory's 0-red cannot show it because it counts states per listing, not members per file.
- **A residue the design names but no ticket carries is a ticket, filed the same turn.** When the table
  says "dissolved by <ticket>" and that ticket is closed with the file still there, the gap is neither the
  design's opinion nor a comment pass's prose: file it with the evidence (the table row, the file's line
  and member counts, what each member is and where the map puts it), the bar and the traps — and say in
  the brief that the comment pass leaves those members to it, because prose written for a member about to
  move is written twice.
- **A residue ticket is a decision, and its first act is a search.** Before filing one, look for whether the
  question has been answered since the tree's sources were last read — a hardware capture somebody vendored,
  a reference emulator's later rewrite, a mailing-list thread, a changelog line — and file only what survives
  that read, each source quoted with its date and link so the next session does not search again. Then write
  it in four parts: **what is settled and by whom** (with the row or capture that settles it, so the ticket
  cannot be reopened by accident), **the questions that are not, ordered by how cheaply they can be closed**
  (each with the answer that would settle it and the instrument it would be settled with), **the protocol a
  future witness is read through** — the measurement a demo, a game or a board would have to supply, and the
  one-line change that would compare the two models once it exists — and **what must not move**, so the
  ticket reads as harmless until someone takes it. A residue ticket whose exit is unstated is a note; one
  that re-asks a question a vendored capture already answers costs the next session a day and makes the
  owner's "is this still open?" unanswerable. When the search *does* find the counter-argument, put it in the
  ticket as a live alternative rather than a settled fact — a practitioner's account that contradicts the
  model is the strongest reason the ticket exists.
- **A table's own row is the smallest true answer.** The owner reads the quote and moves on; a paragraph
  explaining why the file *should* exist reassures nobody, and one explaining why it *should not* invites
  him to re-litigate a mapping he already wrote.
