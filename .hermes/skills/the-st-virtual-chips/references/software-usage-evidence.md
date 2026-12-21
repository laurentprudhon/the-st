# Did software actually use this hardware feature?

The question behind every ruling that leaves a peripheral, a register block or a mode unmodelled, and behind
every sentence a book chapter prints about what the machine does. It has a procedure, and the procedure is not
"ask whether anyone used it": that claim is falsifiable by one homebrew, while the claim that survives is
about what the corpus can observe.

## Write capability and usage as two facts

1. **Capability** — what the part and the board *allow*, per model. A register that exists only on a later
   revision is a different fact from one present on every machine, and the model must not answer an address
   the earlier machine does not have (not even with a stub: a stub still passes a digest, and the ruling is
   about the address's existence, not about its value).
2. **Usage** — what software in the corpus actually reads or programs. The sentence to write is "no compiled
   title in the corpus reads this address", with the sources below, never "nobody used it".

A third fact is worth one clause in the record: **what the software used instead**. A genre that moved to the
mouse or the keyboard is the strongest behavioural evidence there is — it explains the near-zero usage rather
than merely reporting it.

## Source classes, strongest first

| source | what it proves | how to read it |
|---|---|---|
| the era's hardware register listing or internals book | capability, per model | a register annotated with the later model only (`… (STe)`) settles "does this machine have it at all" |
| the port's or feature's own FAQ | usage, and the *absence* of usage | its sections are literally "programs which will use X"; an answer like "none, as far as I know" is a finding — and a dated one, so say whose list it is |
| a curated software list with a per-feature tag | how rare usage is, as a count | a list that tags hundreds of titles with other enhancements and one with yours *is* the measurement; a single homebrew among commercial titles is the answer |
| a game database's control field per title | what titles of the genre used | entries of the genre reading "Controls: Mouse" date the migration away from the device |
| a forum retrospective, a designer's recollection | an assessment, never a measurement | quote it as such, and never let it stand alone as the reason |

## Procedure

1. **Capability per model.** Find the register in a listing that annotates availability, and note which
   revisions have it. This decides whether the ruling is "not modelled" (the machine has it) or "not present"
   (the machine does not — a different code path, and a check of its own).
2. **Find the feature's own "which programs" section** before searching titles one by one: FAQs of this shape
   exist precisely because a capability was under-used, and they answer the question in one line.
3. **Count the tag** in any curated list that marks titles by enhancement. Report the count beside the count
   for the neighbouring features — "one of four hundred" is the datum, "rare" is not.
4. **Check the genre** for what it used instead, and put that in the record: it converts a rarity into a
   mechanism.
5. **Write the ruling** with a tier per source and a reopener: which document or which title would overturn it.
   A ruling that names its reopener is one line to revise; one that rests on "nobody" is a re-argument every
   time a demo surfaces.

## Where the ruling lands

- **Out of scope, not a gap**, when the machine has the capability and no software can observe it: the map's
  out-of-scope section carries the evidence, the owning subsystem for the register's address window (another
  virtual chip frequently owns it, and the address then leaves this chip as a counted *not built* path), and
  the limitation register's row stays `open` only if the law is genuinely unmeasured.
- **A book row is not a code gap.** A chapter may print what the machine does while the model deliberately does
  not implement it; that row's disposition is *declared, not modelled*, and any gap ticket that listed it
  re-homes it by a comment to the owning subsystem rather than closing it as fixed.
- **A stub's row says so.** "The ADC is stubbed" reads as *not yet done*; if the record's real position is *no
  software can observe it*, amend the limitation row with a dated block, so the next session does not reopen
  the question as unfinished work.
