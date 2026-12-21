# Deriving a per-image table from C source and proving it against the shipped bytes

The recipe behind a "one table per image" deliverable: a layout table, a charset, a register default — anything the
record keeps as arrays in a C tree and the machine keeps as bytes in a ROM. Three artefacts ship (the study, the
JSON snapshot, the deriving script); this file is how the second and third are built so that every row has a
witness.

## 1. Read the selector before the arrays

The array with the obvious name is one branch of a selector. Read the decoder that indexes it — the `switch`/`if`
chain that chooses the table, and **the state that choice depends on**, including its initial value. A selector that
starts in one state and flips on a chord means the obvious arrays are the *other* layer; a study that prints only
the visible arrays prints the wrong machine. Say in the plan which layer each rule reaches.

## 2. Parse the arrays with a tokenizer, not `split(',')`

C initialisers hold characters that are also syntax, and a naive split fails silently (a wrong count, not an error):

- `','` and `'\''` are single elements containing the separator, and a char literal can hold a backslash escape. Strip
  comments with a scanner that respects char/string literals, or a quoted separator inside a comment eats the next
  element. `' '` is a space, so any whitespace-normalising step must run *after* the literal case, or it reads as an
  empty token.
- **Resolve macros from the file's own `#define`, with the build's switch value.** `DEAD(0)`-style markers, a
  language-specific letter written as a macro (`#if TP_82 … # define SZET 0xe1  #else … 0x9e`) and a post-1.x rename
  all change the bytes; a parser that only accepts hex literals returns a short list, and every equality test after
  it lies.
- **Take the right `#if` arm.** An `#ifdef MACHINE_AMIGA … #else … #endif` block holds two different tables, and the
  Amiga arm carries the other values — take the non-Amiga arm for this machine.
- **A multi-country block does not match a single-country pattern** (`#if (OS_COUNTRY == SE) | (FI) | (NO)`), and a
  "table" can be an array of pointers to lists (a dead-key list) rather than 128 bytes. Handle both shapes, or say the
  row is unread.
- **Assert the declared length.** `uint8_t const x[128]` must parse to exactly 128 values; print every array's length
  before using it. A 127-value parse compares unequal to everything, and a genuine 128-value one compares equal to a
  table it does not belong to — both are silent, and both cost a session to find.

## 3. Witness each table in the shipped artefact

The source says what the build *should* contain; the image says what it does. Locate the parsed bytes in the built
image and record the offset:

- The three tables are usually contiguous at a fixed slot, a constant distance apart (`$80` for 128-byte arrays), so
  locating the first gives the others as a check rather than as a second search. The slot's absolute address shifts
  by a few bytes between images whose preceding data has a different alignment — record the offset per image rather
  than a constant.
- **Check that the image carries only its own table**, and expect legitimate duplicates: several languages share one
  table byte for byte, and an image may carry another language's table (a Catalan image with the Spanish table, a
  Finnish one with the Swedish). Match the table's *equivalence class*, then use the image's header word as the second
  half of the witness — the image declares the country whose table it carries.
- **Do not claim a pointer proof you have not resolved.** A longword in the image that equals a table's address is not
  evidence that the image's code points at the table: check what covers that address in the image's own
  address→source map (`<image>.src`: nearest preceding symbol, then its `file:line`). An immediate that matches is
  routinely resource data.
- A table that cannot be found in its image is a finding, not a parser detail: say which image, and which layer of
  evidence failed.
- **Without a source tree the table identifies itself.** Look for the run of 128-byte blocks at a 128-byte stride
  whose invariant positions hold (first element zero, Escape at 1, Backspace at 14, Tab at 15, Space at 57, Delete at
  83), whose Caps column is the unshifted one with the letters upper-cased, and whose Shift column differs from it.
  Exactly one place in an image should answer: two means the marks are too weak, none means the image is not the
  family you think. That is what lets a dump be read without the tree it was built from.

## 4. Reduce by content, and say what is shared

Group the tables by their bytes before writing rows: several source blocks are one table under several names, and
some are shared **across families** (the same ASCII layout table in both OS trees). Print "N source tables, M
distinct contents, and these classes are shared" — a reader who sees thirty near-identical tables cannot tell which
differences matter, and the shared classes are exactly the fact that decides where a rule can be written once.

Keep the two counts apart: **distinct tables** and **distinct rows**. A row is a whole layout (its tables plus any
extra layer and auxiliary lists), so two images that share a base table can still be two rows when one carries an
Alt layer the other lacks — say which count a sentence means, or the arithmetic will not add up.

## 5. Ship it so the counts cannot drift

- The JSON row carries: the image, its table id, the identity bytes read from the image, the states the decoder uses,
  the extra layer in its own shape (a pair list vs a full table — say which), the auxiliary lists, and the witness
  (offset, or `file:line`).
- The deriving script has `--write` and `--check`, the gate runs `--check`, and a fixture is the real snapshot with one
  cell broken and must fail on that cell's line — the same proof an appendix renderer gets. Wire the row into the
  research gate's `--all` run, with its fixture beside the book gate's six, because a check nobody invokes is a check
  nobody has tested.
- **Every count printed in the study is produced by the script** (rows, distinct tables, positions differing from the
  reference). Grep the script for numerals before trusting a printed number: a literal sits on both sides of its own
  comparison and stays green while the tree moves.
- **A study whose blocks are generated needs both modes, and its prose has to survive them**: the blocks sit between
  `<!-- <topic>:<block>:begin -->` markers, `--write` replaces only what is between them, `--check` compares the whole
  file against a fresh render, and the renderer emits one bullet per line with its citation at the end (a generated
  line is a prose sentence to the verifier — see the gate section of SKILL.md).
- A transcription from a tree that cannot be vendored is still data: commit the bytes, name the pinned commit and the
  `file:line` per table, and label a row read from an assumed-equal artefact (`inferred`) apart from one read out of a
  shipped byte stream. **Once the dumps have been fetched and hash-checked, no row is `inferred` any more** — say so in
  the study, and say which check a future session can repeat without them (`--check` alone) and which needs the images
  (`--check --dir`).

## 6. When the shipped dump disagrees with the tree

A rebuild that is byte-identical to one dump is not the same as identical to every dump of that country. Compare each
accepted image's tables against the tree's block for its country and record the result per image: in one Swedish pair
the retail dump's shifted column held nothing where the rebuild held the keypad digits, six positions apart.

Carry both — each image is accepted, and each prints what it prints — and name the positions in the study's
open-questions section rather than choosing a winner. That is also the reason a table is keyed per **image**, never
per language: collapsing two images into one row is exactly how the divergence disappears.

## 7. The join: a table keyed on the image's codes needs a charset per image

The arrays store the image's own 8-bit codes, so a host that only has Unicode needs a code→character table before it
can look anything up — and that table is per image too. The build names the charset in its own control file (a base
set, Latin-2 for some countries, a Turkish page for one), and a language's name does not tell you which; read it from
the control file.

Verify the assignment by decoding the letters the tables actually carry: the accented characters should come out as
that language's own, and a table with no code above `$7F` in any state is a finding (that image can never type its
national letters, whatever its name says). Take the base set from the oracle that exists in the vendored trees rather
than from memory, and cite the standard mapping files for the ISO sets rather than restating them.
