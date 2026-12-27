# naming passes on a v2 project (rename / retype at scale)

A naming pass replaces the anonymous `d_XXXXXX` / `sub_XXXX` / `fn_XXXX` / `run_XXXX`
names of one area of a placed v2 project with evidence-backed names and lands a store row per
name. The round trip `compile --verify` is the oracle for every edit; the store lint is the
second witness. This file is the procedure and the traps, measured on the Rick Dangerous body
(N1: boot, screens, input, sound; N2: levels, exits, collision, scroll; N3: the cast — entities, dispatch, objects, patrols, items, box tests).

## Order of work

1. **Cut the project's own worktree** (`the-st-software` for `revivals/`, a separate one from the
   compiler's) on the same branch name as the-st's; `./verify` on all projects before the first
   edit (baseline), then after every slice.
2. **Write the name table first**: `(old name, new name, evidence sentence)` for every function
   and every `d_` piece, from the body (read sites, callers, guide chapters), never from a
   brief's paraphrase. The evidence sentence is what lands in the store row; append the sites the
   scan found (`0xADDR (function)`).
3. **Run the CLI renames/retypes in one driver script**, with a saved JSON log (op, rc, output)
   so a failed op can be told from a no-op without re-running. Every op runs `compile --verify`
   before writing, so a refusal is safe to ignore only when you know why.
4. **Hand edits after the CLI** (struct defs, field accesses, literal `lea` -> name, locals)
   in slices, `./verify` after each. Before applying a class of edit, **probe the candidate
   spellings in scratch**: copy the project directory, replace one statement per run, run
   `compile --verify` on the copy and restore — two dozen candidates cost seconds, and a form
   the compiler refuses or mis-encodes is told apart from an accepted one before anything
   touches the worktree (a refusal and an `equal: false` both name the line and the expected /
   actual words).
5. **Store rows the CLI cannot record** by a script: edit the colliding rows in place, add rows
   for declarations born by text edit (structs, gap bytes, split pieces), drop rows superseded
   inside the same pass, lint a scratch copy.
6. Close with a drift check: every placed declaration has a row, every row names something the
   C carries, no `d_` left in the pass's function set, remaining `d_` listed with its owner.
7. **Re-run `./verify` on every project on the merged tip with the merged CLI**, after the merge —
   not only before the push. An edit can read equal in the pass's own worktree and be red on the
   tip (`expected … actual …` naming one word at one instruction); when the shipped project is
   red for a reason inside the pass, revert that edit in `the-st-software`, correct the record's
   counts (casts, literal offsets, lines), push the revert, and add the mechanism to the record's
   traps. Re-take the numbers the record quotes after the revert.

## CLI facts that decide the scripts

- `rename <project> <old> <new> [--scope <function|struct>] [--store <dir> --evidence <text>]`
  rewrites the declaration, every use, the `uses(...)` lists and `lea(name)` forms; refuses a
  name already taken, an ambiguous name and an unknown scope.
- `retype <project> --address <addr> --name <name> (--type <T> | --struct <S>) [--count N]
  [--until <lit>] [--store --evidence]` splits a covering view: the piece before `addr` keeps
  the covering's name (length = `addr - oldStart`), the piece at `addr` takes `--name`, the rest
  is a `d_` suffix. `--count 1` yields a scalar. Later pieces are reached by retyping again at
  the new suffix's address.
- **`--store` resolves the owning document by content**: the document whose `image` is the
  project's bytes, or the one whose `derived` rows carry them (`session <image> --store <dir>
  --derive <file>...` records an image derived from the session's image: `{id, sha256, bytes}`
  rows kept in the image's document); one claimant required, two refused by name (`more than one
  document`), none falling back to a document keyed by the project's own bytes. A revival
  project's manifest holds an unpacked body or program, not the disk: before the pass, for every
  project image run `session <spool.st> --store <dir> --derive <body or prg file>...` so the rows
  land in the spool's document. A run that creates `store/analyses/<projectId>.json` means the
  derived claim is missing — add it (and merge the stray rows by hand only as a last resort).
- **A rename/retype cannot record a row at a place that already holds a name** (the lint flags
  two names per `(address, location, scope)`): the CLI refuses such a `--store` op. Run the op
  without `--store` and correct the existing row in place (new name, kind, evidence naming the
  old one).
- **Split before you rename a suffix**: a rename of the suffix name (`d_000372A0` after the
  split at 0x3727C) fails by name while the split has not happened; the retype creates it, the
  rename then lands its row.
- **A retype on a covering name the code references outside a cast** (`lea(d_0003FA0E, a0)`) fails
  to compile after the split, because only `*(T*)name` casts and `uses(...)` lists are rewritten:
  rename the covering first (`game_over_game`), then retype — the prefix keeps the name and the
  `lea` stays valid.
- The driver's failure cases to expect (each a no-op): a rename of a suffix not created yet, a
  retype of an address the covering no longer spans.

## v2 spelling limits a naming pass meets

- **A named local / parameter is not an address.** `*(u32*)src`, `*(u32*)(page0++)`,
  `*(u8*)(voice + 0x0F)`-style address terms over a variable, and `dbranch(counter, ...)` all fail
  "not an address expression: expected a register, a sum with a base register or pc, a constant,
  a symbol or abs_l(...)". The casts and the branch counter stay on the register (`a0`, `a1++`,
  `d0w`); the local names the role and is used where the statement is a plain assignment
  (`strip_words = 0x04FFw;`).
- **`pc + symbol + constant` works** (`*(u8*)(pc + voice_0 + 6)`), `symbol + constant` works
  (`*(u16*)(score_digits + 2)`, `*(u8*)(screen_base + 1)`), `symbol.field` inside `lea` works
  (`lea(highscore_table[7], a2)`, `lea(highscore_table[0].score_high, a0)`), `lea(palettes[16], a0)`
  works, and a sugar's constant slot accepts a symbol (`vector_install_l(0x0134, sound_timer_isr)`).
- **A flag name is not a parameter name**: `x`, `z`, `v`, `c`, `n` are the condition flags — `u16 x @ d6`
  parses as the flag and fails "'x' is a flag, not an operand"; name a coordinate `point_x`.
- **A byte read of a word parameter stays raw**: `d5 = d6b;` lowers to `move.b d6,d5`, while
  `d5 = point_x` (a `u16` parameter at `d6`) lowers to `move.w d6,d5` — keep the register alias for
  the byte-width copy.
- **`lea` takes a raw address register, not a bound pointer**: `lea(screen_row + 0x500, screen_row)`
  fails "lea needs an address register (a0..a6 or sp)"; a plain pointer assignment copy does work
  (`a3 = screen_row;` = `movea.l a1,a3`), and `lea(tilemap_buffer[256], a0)` names a placed array's
  element where a literal `lea(0x0003BE6A, a0)` stood.
- **A data symbol in `cmpa` encodes differently, and only the round trip says so**:
  `sr = a1 >= entity_array[9].type;` compiles but lowers to `B2F9 0003 C59A` where the image has
  `B3FC 0003 C59A` (`cmpa.l #$0003C59A,a1`); `entity_array[9]` alone and `(u32)entity_array[9]` are
  refused ("element type 'struct Entity' is 76 bytes — not a byte, word or long"). Keep the literal
  bound. A data symbol is likewise refused as a pointer store's value (`map_tiles_ptr =
  tiles_level_al;` → "'tiles_level_al' is not a register, a constant or a non-constant expression";
  `(u32)tiles_level_a` → "array 'tiles_level_a' needs an index"): the address constant stays a
  literal (§5.5.12(e)).
- **A stale binding after a register is reloaded lies silently**: after
  `a2 = definition->anim_list;` a cast `*(u32*)definition->type_word` still resolves through
  `definition @ a2` at its offset-0 field and encodes `(a2)`; spell the raw register (`*(u32*)a2`).
- **The drift check keys on the place, not the name**: a local `column` in `render_map_buffer` hid
  `draw_tilemap`'s unrowed `column @ d1` — compare `(address, location, scope)` and check each
  binding against its function body, never a bare name set.
- **An `[until]` on an explicit-count table compiles too**: `struct LevelScriptEntry steps[until
  0x0000w]` folds the 0x0000 sentinel into the table's extent (measured equal in scratch, #558); the
  pass kept the named sentinel (`level_script_N_end`, one row each) per the convention above.
- **`move_w(src, dst)` is the intrinsic order and the only way to move memory to memory**: a typed
  assignment `voice->period = *(u16*)(a0 + d0w)` fails "a move into memory needs a register
  source"; keep `move_w(*(u16*)(a0 + d0w), voice->period)`.
- **A register's `moveq` form cannot become a typed local assignment**: `d0 = 0x0F;` (moveq, 2
  bytes) as `word_count = 0x0F;` lowers to `move.w` (3 words) and the next statement overlaps;
  leave the raw assignment and name the register by declaration only.
- Field accesses work as statements: `voice->x = d7;`, `d0 = voice->period;`,
  `d0 += voice->period_offset;`, `(voice->duration)--;`, `voice->period_offset += d0;`,
  `neg_w(voice->period_step);`, `voice->vibrato_delay = sr.t;`, `btst(0, voice->flags);`,
  `clr_b(voice->volume);`, `d0 &= voice->mute_mask;`, `sr = d0b != voice->mute_mask;`.
- **An element field is right only when `sizeof(struct)` equals the placement stride**: element
  0 (`channels[0].ended`) is always the pointer's own offset, but `channels[1]` folds by
  `sizeof(struct)` — on a 33-byte struct at a 0x22 (34-byte) stride it lands one byte low and
  `./verify` names the word at the instruction's address. Either declare the gap byte as a field
  so the struct is stride long, or keep the cast (`*(u8*)(a1 + 0x38)`).
- Byte views of a word field stay casts: `move_b(patch->step_hi, *(u8*)(voice + 0x0F))` — the low
  byte of a big-endian word is `+1`, its high byte `+0`.
- **A script-written replacement function loses its `// 0xADDR mnemonic` listing comments and
  `./verify` still says equal.** The statement-count witness is the comment count (`'  // 0x' in
  line`); restore the comments from the base commit's function block in order (the rewritten
  functions have the same statement sequence) before committing.
- **Field renames go through the CLI too**: `rename <project> <field> <new> --scope Entity` rewrites
  the struct definition, every `x->field` read in every function (and the `uses(...)` lists are
  unaffected), keeps the listing comments, and reports `kind field, scope, offset, address 0` —
  so run it without `--store` and correct the existing `field` row in place (name and evidence;
  the row's `address` is the first instance + offset).
- **A struct that is only a record shape compiles unplaced**: declare it with the other shared
  types (no instance), keep the block as a `u8 view[N]` and add its `field` rows at the view's
  first address + offset.  A packed run whose records are separated by a 2-byte terminator word
  (`motion_scripts`: 6-byte `MotionScriptEntry` entries, `0xFFFF` word after each script) cannot
  be one struct array — the stride breaks after the first script; say so in the declaration.
- **A `lea` destination must be a symbol the C declares**: a name that lives only in the store
  (`spawn_pool_a` @ 0x3C41E, the row for `entity_array[4]`) is refused as "unknown label or
  symbol"; spell the C view's element (`lea(entity_array[4], a1)`).  An element of an
  `[until …]` view works: `lea(anim_list_38826[1], a1)` is the second frame (0x3882A).
- **`test()` has no width for a named parameter**: with `u16 active @ d0`, `sr = test(active)`
  fails "test's operand has no width" — keep `sr = test(d0w)`.  A named parameter may be mixed
  with the raw register name where the register is reused as scratch later in the body
  (measured equal); a byte compare of a `u8` parameter works (`cmp_b(2, phase)`).
- **An `--store` rename that fails has already rewritten the C**: the CLI writes the project
  after `compile --verify` and then the store refuses — check the file before re-running.  The
  refusal to expect on a second label of one function is the **place key**: `(address, location,
  scope)` is function-address + empty location + function scope for a label row, so only one
  label per function can carry a row; put the second label's evidence in the first one's row and
  record the limit.
- **`retype`/`rename` do not rewrite literal addresses** (`lea(0x0003FAAE, a0)`): those are a
  separate, small sweep over the pass's function set, mapping each literal to the declared object
  it starts (or `obj + k`) and leaving only the offsets that are not object starts, each named in
  the record.

## The typed struct a naming pass creates

- Add the `struct` definition, place instances (`struct PsgVoice voice_0 @ 0x00037028;`) and the
  scalar/gap pieces in `declarations.c` by text edit, prove `./verify` equal, then rewrite the
  pass's statements over it. A gap byte between stride-aligned structs is a placed `u8 pad_X`
  declaration (and a store row), not a field of the struct: a struct field at the end of the
  stride makes the next instance's address a field offset. The price is that element indexing
  beyond `[0]` folds by `sizeof` and is then off by the gap — keep those reads as casts.
- Store rows for a new struct: one `field` row per field at `first instance + offset`, `scope` =
  struct name, `offset` hex, evidence generated from the struct comment (`Struct.field
  (+0xNN, type) — +0xNN comment`); the instance rows themselves are kind `data` (like the other
  placed structs), a table of scalars is `data`/`table`, a `u8[N]` view of code is `label` or
  `array` (pick one and keep it).
- A view renamed to a multi-byte array (`u8 score_digits[6]`) replaces the width pieces it
  covers: drop the row created for a piece inside the same pass and widen the surviving row's
  evidence rather than leaving an orphan.

## Reading the names out of the body

- Sound engine: the repo ports the driver in C# with the author's own names (`TrackerLayout` and
the method names in `Analysis/Assets/SoundTracker.cs`): `VolAttack/VolDecay/VolSustain/VolRelease`
and the address map there are the fastest evidence for the driver's routines and tables. Where the
brief names a region by a guess ("envelope table pointers"), the body fact wins: a cell stored
and then `jmp`-ed is a routine, and the record says the brief's reading was superseded.
- A `d_` word right after a `[until]`-terminated table is that table's sentinel (read as the loop
  end) — leave it to the pass that owns the table and name it as `<table>_end`.
- A name a previous pass gave the model is a claim to check against the code that writes or tests
  the field — an enumerator order, a bit's meaning, a two-condition branch's sense. Read the
  statements (and the guide's prose) before using the name as evidence; where they disagree, fix
  the name and its comment in place in the pass that owns the area, swap the statements that use
  it so the words do not move, and `./verify` is the proof the correction was of the model.
- A block of bytes no literal reaches can still be live: scan the image for longs that point into
  it (a struct field such as `ObjectTypeDef.handler_arg`), which tells you the owner; do not call
  it a residue. Conversely a zero block reached by nothing, and a dead code fragment reached by
  no call/branch/table entry, are named as such with that sentence as the evidence.
- A `dbf dN` whose register was just loaded with a character loops on the character code, not on
  the counter set a line above — when a loop looks like it overruns, read the encoded branch
  (`dbf` = `0x51C8 | reg`); if it is in the original bytes, the game's own defect is faithfully
  round-tripped: record it, do not fix it in the C.

## Sweeping the guide after the pass

- The revival guide's mentions are graded by `analysis-cli check-citations <guide-dir> --project
  <p>… --store <analysis.json>`: a backticked lowercase identifier with an underscore must exist
  in a project's C text or a store row, and a `0x` token of five or more hex digits must resolve.
  Renaming functions in the C (or correcting a store row's name) leaves the guide's prose naming
  the old `fn_…`/`sub_…` or the dropped region row — those are unresolved citations; sweep the
  chapters in the same pass, and replace a stale fenced excerpt with `analysis-cli excerpt
  <project> <function>` (the block is copied verbatim from the statements).
- The guide's single-file HTML edition has no builder in the tree: editing the markdown leaves it
  stale; say so where the guide is described (`revivals/rick-dangerous/README.md`) rather than
  claiming it matches.

## Store hygiene for the record

- Quote before/after: name count, sha256 of the analysis document, kind histogram, lint verdict,
  and the three C counts (declaration lines / placed / structs+enums; statement lines / statement
  count / functions; register-offset casts total and literal-offset).
- The lint's kind vocabulary is `function, label, data, variable, struct, constant, trap,
  parameter, field, array, table, enum`; a row without `evidence` or with `-` is refused; a
  `field` row needs `scope` and a hex `offset`.
- Re-run the lint on a scratch copy holding only the analysis documents: a stray `.show.json` in
  the live dir breaks `session --store <dir> --lint`.
- The lint's `location` pattern takes `d0..d7` (optional `b/w/l`), `a0..a6`, `sp`, stack slots and
  `field`; it has no form for a flag, so an `out bool blocked @ c` parameter compiles in the head
  but cannot carry a row location — put its evidence in the function row's or the record's prose,
  or the parameter row with an empty location.
