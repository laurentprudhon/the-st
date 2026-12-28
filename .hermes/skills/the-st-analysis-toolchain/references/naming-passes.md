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
- **A local label's store row anchors at the label's own address, with the function as its scope**
  (#616): `rename` reports the address the compiler binds the label to (the next statement's
  address), so a function's two labels are two places (`(address, "", function)`) and each carries
  its own row. An `--store` op records the row **before** writing the C — a refused store or a
  missing `--evidence` leaves the project untouched (fixed in #616; older trees wrote the C first).
- **`retype`/`rename` do not rewrite literal addresses** (`lea(0x0003FAAE, a0)`): those are a
  separate, small sweep over the pass's function set, mapping each literal to the declared object
  it starts (or `obj + k`) and leaving only the offsets that are not object starts, each named in
  the record.
- **`lea(symbol + N, aN)` spells a base a previous pass misnamed**: `lea(bonus_timer_step_bcd, a0)`
  walked a0 (pre-decremented) into `bonus_timer_value`, because the symbol sat two bytes past the
  value; `lea(bonus_timer_value + 2, a0)` and `lea(bonus_timer_step_bcd + 2, a1)` both round-trip.
  An element index past the array's end is refused (`index 2 is outside the array (0..1)`):
  write `symbol + N`, not `symbol[N]`.
- **An address-register binding may be a routine pointer**: `u32 callback @ a2;` compiles (a
  `u16 @ a2` is refused "an address register holds an address; declare a pointer or u32"), which
  names an implicit argument a caller loads with `lea` and the callee runs with `jsr(a2)`.
- **A typed `+=`/`-=` picks addq/subq for a small constant**: `next_x -= 2` on a `u16` local lowers
  shorter than the original `subi.w #$0002,d2` and the next statement overlaps ("no statement or
  data declaration covers address …"); spell `subi_w(2, next_x)` / `addi_w(5, coord)` — the
  intrinsic takes a named local and reproduces the words — and `coord += 0x0D` (addi class) is
  accepted. `x = 0` is the moveq case: keep `d4 = 0;` raw.
- **A cast of a named symbol works where a literal stood**: `*(u16*)game_over_flag` (the word test
  over a u8 global and its pad), `test(player_moving[0])`, `bset(0, player_moving[0])`,
  `clr_b(player_moving[0])` all round-trip; add the symbol to the head's `uses(...)` list (it
  must name an existing symbol) and drop a symbol from `uses(...)` when the literal that named it
  was rewritten away.
- **A field plus a constant is an address term since #620** (`*(u8*)(entity_array[1].y + 1)`,
  `p->b + 1`, `abs.l` for a placed struct array): the older refusal "unsupported term in an address
  expression" is gone, and the displacement is a byte offset whatever the literal's width suffix.
  What stays literal is the #612 limit: a data symbol refused in a pointer store's value or a
  `cmpa` bound keeps the literal, listed in the record as residue.
- **A named local may be mixed with the raw register**: with `u8 joy_byte @ d0`, `u8 count @ d1`,
  `u16 next_x @ d2`, `u16 next_y @ d3` — `joy_byte = ikbd_byte_after_ff;`, `count = bullets_left;`,
  `btst(2, joy_byte)`, `d1 = joy_byte;`, `d4 = joy_byte;`, `d6 = next_x;`, `d7 = next_y;`,
  `subi_w(2, next_x)`, `entity_array[1].x = next_x;`, `sr = next_x == d6w;`, `addi_w(1, frame_index)`,
  `bclr(0, frame_index)`, `frame_index += frame_index`, and `*(u32*)(a0 + frame_index)` in a
  `move_l` all round-trip; leave the 16.16 swap dance (`ext_l(d3l)`, `d3l <<= 8`, `d3 += d1l`,
  `swap(d3l)`) and the comparisons raw where a named register is ambiguous.  Two locals on one
  location may be declared in sequence (`point_x @ d0` then `point_y @ d0` as in `check_level_exit`),
  but the store's place key allows one row for them.

## Re-applying the current emitter's features (the last pass)

When the emitter gains a notation feature after a project was hand-named (register aliases #595, a
frameless `@ sp + k` argument #604, field-address spellings #620), do not re-decompile the live
project — that discards the names and the typed declarations. Use a fresh decompile as the oracle
and splice only the new feature in:

1. **Decompile the manifest original to scratch with the current CLI**: `image` for a ROM,
   `header`+`text`+`data`+`relocations` for a PRG (see the main skill: the relocation stream is
   mandatory). Copy the live project dir to scratch as the edit target; never edit in place first.
2. **Parse both `statements.c` files into functions by their `@ 0xADDR {` head and statements by
   the `// 0xADDR` comment.** For each fresh function with `u8|u16|u32 reg_dN @ dN;` declarations:
   - collect the live function's bound registers as `@ (d[0-7])[wbl]?[,);]` over the body **and**
     the head parameters — hand-named locals are often `u16 name @ d0w;` and a regex without the
     width suffix misses them;
   - skip a register the live function already binds (a different width or a hand name wins);
   - for the rest, require that on every statement address where the fresh code mentions `reg_dN`,
     the live code mentions the raw register the same number of times — count only the code part
     (`line[:line.find('  // ')]`), because the trailing listing comment repeats the register.
3. **Insert the declaration at the first live statement that uses the register** (before any
   `L_…:` label lines above it), and rewrite every raw mention in those statements to the alias.
   Apply **all replacements first, then insert the declarations in descending line order**: insert
   then replace at the same index overwrites the new declaration and the compiler answers
   `'reg_d1' is not an assignment target` or `'reg_d7' is not a register, a constant or a
   non-constant expression`.
4. **Verify the scratch copy, then copy `statements.c` into the worktree and verify again.** The
   four projects' fresh decompiles differ from their live text only in the alias lines (statement
   count, functions, head/uses counts identical); a normalised structural diff that leaves only the
   intended hand-typed spellings proves no other feature was missed.
5. **Semantic improvements use the same probe loop**: a `u32 arg_04 @ sp + 4; a5 = arg_04;` the
   emitter writes can carry a real name (`base_page`, from the base-page reads at +8/+16) — land a
   store row (`kind parameter`, `location "sp + 4"`, scope the function) with the evidence. The
   automatic `reg_dN` aliases may stay row-less (the emitter's convention, as in EmuTOS), but a
   later residue pass that renames one for its role
   (`booking_id`, `red_threshold`, `phase`, `item_kind`, …) lands one `variable` row per alias
   (`location` the register, `scope` the function, the evidence naming the sites); a split data
   piece lands its own row too (`data`/`array`). **The row's name must equal the declaration's
   spelling in C** — neither `--lint` nor `check-citations` compares the two, so a rename in the
   project without its row (or a row whose name another row already uses, e.g. `screen_base` for
   the body's word) is silent residue: grep the store for the new spelling first, and change the
   declaration, the statements and the row's `name` in one pass. A field address works in a sugar
   argument too: `pea(rick_params.text)` / `.file` / `.com` compile equal.
6. **Store row edits stay pretty-printed**: load the analysis document, insert/patch the row, dump
   `json.dumps(d, indent=2, ensure_ascii=False) + "\n"` (round-trips the live file byte-identically),
   then lint a scratch copy of `store/analyses/` with `session --store <dir> --lint`.
7. **Re-take the guide's fenced excerpts and rebuild the page**: `check-citations` reports each
   stale fence as `the excerpt of '… @ 0x…' has N lines against the function's M` (or `differs from
   the statements at its line K`); replace the ```` ```c ```` block with the `fenced` field of
   `analysis-cli excerpt <project> <fn> --book`, update a partial fragment's changed line by hand,
   fix prose that names the old raw register, then `guide build` + `guide check` and re-quote the
   README figures. Match the fence by a regex on the function name (```` ```c\n…\bname\(…````),
   never by the exact head line: adding a symbol to `uses(...)` changes the head and a literal
   match silently finds nothing or replaces the wrong block.
8. **Check whether the other shipped project already carries everything before editing it**: run
   `scripts/build-emutos-reversec.sh` with the current CLI and compare both sha256 to the committed
   files; byte-identical means every current feature is already in the artifact — say so, do not
   churn it.
9. **Splitting a covering view into named pieces is a declaration text edit plus a statement
   sweep**: replace the `u8 d_X[N] @ addr;` line with contiguous named pieces whose extents sum to
   N (scalars `u32 saved_ssp @ …;`, a `u16` word, `u8 banner[32]`, the residual `u8
   packed_stream[99092]`), then rewrite every literal address in the statements to the symbol
   (`lea(pc + stream_end, a2)`, `*(u32*)(pc + text_base)`, `lea(pc + packer_banner + 3, a1)` for a
   byte inside a piece). The compiler does not validate a function's `uses(...)` list, so add the
   new names by hand or the head lies about the body. A name that is already a parameter or local
   of the function is refused (`'mixer' is already a parameter`) — pick the name after grepping
   the function's identifiers. Probe the split in scratch, verify equal, then edit the worktree.
10. **A sibling landing on the same guide mid-pass is normal**: rebase on `origin/main`, resolve a
   README conflict by keeping the sibling's new figures and re-applying your count changes, re-run
   `check-citations`, then run `guide build` + `guide check` LAST and quote the rebuilt page's
   size and sha — the numbers drift whenever someone else's chapter lands.

## Counting an EmuTOS project (heads, slots and placed pieces)

- **Count heads, not `sub_`-prefixed names.** An unnamed head's continuations are named
  `<sub_owner>_cont` / `<owner>_cont_2`, so they start with `sub_` too: in the EmuTOS project 189
  heads carry a `sub_`-prefixed name while the unnamed heads are 165 (the other 24 are named
  continuations of an unnamed owner). Parse the head lines and drop `_cont`, or quote the check's own
  row (`check-machine-vocabulary` prints `sub 165, run 2`); a bare `grep -c 'sub_' project.json` reads
  189 and makes a brief's count wrong.
- **The artifact is regenerated by later passes — a closing brief's bytes/sha and census are
  filing-day figures.** Take the sizes, shas, census counts and the check's `ok` counts on
  `git show origin/main:roms/emutos-1.4/etos256uk-reversec/project.json` (or the worktree copy) before
  quoting them in a new brief, and write the header's sha as the tip the readings were taken on.
  A docs-only delta above the sha the checks ran on leaves the readings valid; say so in the header
  rather than re-taking a 42 s check for nothing.
- **The placed-data census has two dictionaries**: `scripts/census-emutos-unknown.py` counts the
  pieces (`named N / d_ views M`) and `CheckMachineVocabulary.cs` builds its own `dataSizes` from the
  declaration text. A newly named struct or data piece must be added to **both** dictionaries or
  both silently skip it (the pieces total drops by one and the check still reads green).
- **A pass that matches against `project.json` (sub_ heads, slots, views) copies the base artifact to
  scratch before its first regeneration** — once `derive-emutos-source.py` has rebuilt the project,
  re-running the matcher against the worktree collapses the candidates; read the matcher's input from
  the scratch copy (or `git show`) and keep the generator idempotent (run it twice, diff empty).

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
- **A table's numbers are its bytes and the compare rule, not the prose that quotes them**: a high
  score entry compares the first two digit glyphs as a word (`score_high`, +0x02) and the last
  four as a long (`score_low`, +0x04); the shipped bytes `00 00 08 00 00 00` therefore read
  `008000` = 8 000, not the 800 000 an earlier reading of the guide printed. Decode the glyphs
  against the digit tiles (tiles 0..9 of `font_8x8` are the digits, 0x5E the blank) and check the
  compare rule from the writer (the unpack of score_add_bcd's digits) before repeating a figure;
  fix the guide chapters and the field rows in the same pass.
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
- **A retired store row is a guide citation**: dropping `player_type_word` @ 0x3C33A turned the two
  backticked mentions in chapters 5 and 9 into unresolved citations; reword them to the C view
  (`entity_array[1].type`) instead of keeping a row the C does not carry, and re-run the check.
- The guide has a builder in the tree: after any markdown edit rebuild the page with
  `analysis-cli guide build <guide-dir>` and run `analysis-cli guide check <page.html>`, then
  update the README figures the build moves (page bytes and sha256, markdown line total, the
  `check-citations` counts) in the same commit.

## Store hygiene for the record

- Quote before/after: name count, sha256 of the analysis document, kind histogram, lint verdict,
  and the three C counts (declaration lines / placed / structs+enums; statement lines / statement
  count / functions; register-offset casts total and literal-offset).
- The lint's kind vocabulary is `function, label, data, variable, struct, constant, trap,
  parameter, field, array, table, enum`; a row without `evidence` or with `-` is refused; a
  `field` row needs `scope` and a hex `offset`.
- Re-run the lint on a scratch copy holding only the analysis documents: a stray `.show.json` in
  the live dir breaks `session --store <dir> --lint`.
- **The live store document is hand-edited pretty JSON; the CLI writes compact JSON.** Edit a row
  in place by loading the JSON, changing the row and dumping `json.dumps(d, indent=2,
  ensure_ascii=False) + "\n"` — prove the round-trip is byte-identical on the untouched file first;
  any CLI `--store` write re-serialises the file compact, so quote the sha256 before and after the
  edit and never compare file bytes across writers.
- The lint's `location` pattern takes `d0..d7` (optional `b/w/l`), `a0..a6`, `sp`, stack slots and
  `field`; it has no form for a flag, so an `out bool blocked @ sr.c` parameter compiles in the head
  but cannot carry a row location — put its evidence in the function row's or the record's prose,
  or the parameter row with an empty location.
