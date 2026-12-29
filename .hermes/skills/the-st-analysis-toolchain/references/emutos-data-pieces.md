# The ROM's data pieces: the source-named objects and the residue census

The EmuTOS reversible C declares every non-code byte of the 256 KB ROM image in a placed
declaration (`project.json`'s `declarations`): `EmutosRomData`'s typed objects where EmuTOS 1.4's
own source names the object, a `d_XXXXXXXX` view everywhere else. `scripts/census-emutos-unknown.py`
is the one instrument that counts the result and pins it (exit 1 on drift).

## Placing a source-named object (`EmutosRomData`)

- Add an `EmutosRomDataObject(Address, Length, Name, TypeText, Type, ArrayLength, Comment)` to
  `EmutosRomData.Objects`. The declaration renderer prints `<TypeText> <Name>[<ArrayLength>] @ 0x…;`
  for typed rows (`u16 fnt_st_6x6_dat_table[576] @ 0x00E14A1A;`), `struct FontHead _fnt_st_6x6 @ …;`
  when `ArrayLength` is 0, and appends `// <Comment>` — put the source `file:line` and the proof
  in that comment.
- **An object splits an existing view**: `BuildProjectV2`'s partition loop places a declared object
  at its address and calls `EmutosRomData.NextAfter` to cut the enclosing `d_` view around it. No
  other edit is needed for a piece inside a bigger `d_` view; the remainder keeps `d_<its address>`
  names. Extents must conserve exactly (the compiler refuses overlapping placements), so the parts
  plus the object must sum to the old view.
- **A struct type is a `StructText` addition plus a `Structs` entry** (`(Name, Size)` feeds
  `env.StructSizes`/`env.Structs`); `CommandStructText` is appended for the ROM in `Decompiler.V2`
  beside `StructText`. A placed struct array (`struct Command cmdtable[22]`) parses and verifies
  equal like any other struct array.
- **Name by the object, never by address order, when the source name repeats** (three files define
  `dat_table`: `fnt_st_6x6_dat_table` / `_8x8_` / `_8x16_`).
- **A `T`-spelled record stays out when the ticket forbids a seed change.** The address joining
  `Objects` also joins `IsDataSymbol`, so a `.sym` `T` row there stops seeding code:
  `DecompileRom` skips it, and the CFG census moves (functions, statements, instructions, unknown
  bytes). A ticket whose condition is "no CFG seed change" leaves such records alone, names the
  pointer words around them if those are separate pieces (e.g. `natfeat_cookie_nfID`/`nfCall`),
  measures the record (`.sym` row + the bogus 2-statement function + the source struct) and files
  it as its own ticket.
- **When naming a `T`-spelled record is in scope, the seed change's footprint is the ticket's
  content.** One `Objects` entry of the struct's full length (its address joins `IsDataSymbol`;
  `DecompileRom` skips it; the object name equals the `.sym` name, so symbols resolved
  stay put). Measured footprint of a 12-byte record the linker spelled `T` whose first word had
  decoded as a two-instruction function: instructions −2 (tier 1 −2, tier 2/3 unmoved), statements
  −2, functions −1, code −4 / data +4, `unknownBytes` +4; `cfg` on the ROM unmoved (the `cfg`
  verb seeds every `T` row); the legacy `--notation old` census is retired (#669).
  The piece partition replaces the old sub-pieces with one struct: pieces fall by the number of
  pieces replaced minus one, the extent rises by the code bytes the struct absorbs, named bytes
  move by `struct − replaced` (486 / 54 named / 10 759 B → 485 / 53 / 10 763 B). Statements that
  read inside the typed object spell the **raw absolute address** (`*(u32*)0x00E0A55A`) — the
  emitter has no field access into a typed ROM object — and their `uses(...)` clauses drop the
  name; a `pea(<name>)` of the record still names the declaration. Pin it in the census script by
  asserting the declaration line `struct <T> <name> @ 0x<addr>;`, re-reading the header's struct
  (`bios/*.h`) and the image's magic/pointer words.
- **A `T` row on data with no source name is `DataOnlyAddresses`, not an `Objects` entry** (#714):
  a string literal, a name table, a resource word or the image's zero tail has no name to give the
  declaration, so its address stops seeding code through `DataOnlyAddresses` (`IsDataSymbol` covers
  both lists) and its bytes stay `d_` views — except where a `D` row sits at the same address, whose
  name the partition then gives the view (`u8 __data[5064]` for the tail after `__etext`, whose
  `D __data`/`D __edata` rows a T-`__etext` row shares). The witness pairs the two sides: the image
  bytes equal the source fact (`cprintf(" ")` in `bios/initinfo.c`, the `NFID("…")` literals of
  `bios/natfeats.c`, `__etext = .;` in `emutos.ld`) **and** no function head sits at the address in
  `statements`. The five of #714: measurements moved instructions 54 519 → 53 248, statements
  54 169 → 52 898, functions 1 282 → 1 277, code 177 914 → 172 838, data 84 230 → 89 306, unknown
  82 966 → 88 035, pieces 485 (53/10 763 → 55/15 839 named, 432 → 430 views), `sub_` heads 59 → 56.
  A name-based or terminator-trial filter is not the fix: 7 of the 16 object markers whose run does
  not reach a terminator are real code (`processor.o` `_detect_cpu`, `ide.o` `sub_00E069D0`, …), and
  the NatFeat seed's first word is a real `trap #6`.

## Re-verify each name from the source tree (a view compiles green whatever its name)

A view copies the manifest's bytes, so `compile --verify` says nothing about a name. Every named
piece needs a second reading, in the census script:

- **Constant arrays**: parse the source initializer and compare bytes (`dat_table[]` in
  `bios/fnt_st_*.c:14`; a `u16` array's words = big-endian pairs; an unsized `[]` counts from its
  initializer). A view longer than the source array (1 154 vs 1 152) leaves the trailing bytes a
  `d_` view — the next object's first word.
- **Pointer tables of global handlers**: resolve each source symbol name to its `.sym` address
  (`_` + name) and compare the longs in source order (`bios/chardev.c:30-43`'s four `*_init[8]`
  tables).
- **Pointer tables of local labels**: `.sym` has no rows for static labels, so prove entry
  count + object range + **the order rule**: sort the labels by their definition line in the
  source and the pointers by address; the two orders must agree (`vdi/vdi_blit.S`'s `solo_tab`,
  `frag_tab`, `log_op`). Count distinct targets too (label reuse is expected).
- **String-pointer arrays** (`const char * const help_x[] = {…, NULL}`): the words are addresses,
  so compare the NUL-terminated string **content** each pointer names, and the NULL terminator.
- **Scalar header/cookie words**: compare to the `.sym` address of the symbol they name
  (`reseth` = `_main`, `os_magic` = `_ui_mupb`) or to the source magic + stub bytes.
- **Never grep `project.json`** — it is one 4 MB JSON line; parse it, and use `grep -o` only on a
  bounded literal when you must (e.g. checking a statement head exists).

## Read piece extents correctly

The extent reader must know every struct size it will meet: `u8/u16/u32/s8/s16/s32` = 1/2/4 and
`FontHead` 90, `KeyTbl` 30, `Command` 20, `NatFeatCookie` 12 (add a new struct's size the same
commit as the struct). **The size table lives in two places and both silently skip a struct they
do not know**: the census script's `STRUCT_SIZES` and `tools/validation-harness/CheckMachineVocabulary.cs`'s
`dataSizes` dictionary (its own copy, read off the declarations). Measured when a struct was added
to the script only: the census read 484 pieces / 84 218 B instead of 485 /84 230 B (the
"extent == image − codeBytes" row fails) and the harness row read `pieces 484, named 52 /
10 751 B`. Add the entry to both in the same commit; a missing size drops the declaration's bytes
silently (485 pieces / 83 786 B instead of 486 /84 226 B for a missing `Command`). `d_` views render as `u8 d_…[N]` but a few are scalars (`u16 d_… @ 0x…;`) — the reader
must take the type size for a count-less declaration too.

## The census script's sections and predicates (`scripts/census-emutos-unknown.py`)

Standalone, stdlib only, `--cfg <json>` or runs the Debug `analysis-cli cfg` itself, `--no-pin`
prints without comparing, every number in a `PINNED` dict:

1. `cfg` coverage and `unknownRanges` by reason (three reasons: not a 68000 instruction / decodes
   but not reached from the entry or a seed / not an aligned instruction).
2. the decompiler's census.
3. piece census: count, extent, overlap count, and `extent == image − codeBytes` (with 0 overlaps
   that is "0 gaps").
4. **content classes of the `d_` views** with the predicate in the docstring: `zero` = every byte
   0; `printable` = every byte 0x20–0x7E or 0x00/0x09/0x0A/0x0D and at least one printable;
   `pointer table` = extent multiple of 4 and every aligned longword inside `0x00E00000..0x00E40000`;
   `other` = the rest. Write the predicate before quoting a class — the guide's old tally was
   unreproducible from obvious predicates.
5. the named pieces re-read from the source (above).
6. object attribution: nearest preceding `<file>.o` row of the `.sym` (255 markers: 157 T, 95 B,
   3 D; the `B` markers sit below the image and never match an image address).
7. printable runs of the unknown ranges matched against `roms/emutos-1.4/src`: a run is a maximal
   byte string of ≥ 6 bytes in 0x20–0x7E; it matches when the **whole** run occurs verbatim in a
   `.c/.h/.S/.rsc` file (sorted path first match). Compare the whole run — a 24-byte prefix reads
   one fewer unmatched and shifts the per-file counts.
8. labels: `L_[0-9A-F]{8}` definitions vs distinct names (the extra names occur only inside
   `uses(...)` clauses) and how many sit at a `.sym` address (0 → they stay generated).

## Traps that cost time

- **Pooled empty strings**: several `help_x[] = {"", …}` arrays point at one shared `""` literal;
  locating each literal's first occurrence and comparing addresses gets those arrays wrong. Match
  by the string content at each pointer.
- **Long tables are 2-mod-4 aligned** (`0x00E3DC1A`, `0x00E3DE5A` on m68k): scan candidate starts
  every 2 bytes, never assume 4-alignment.
- **`cmdtable` is 21 commands + the end marker = 22 rows** × 20 bytes (`struct Command`: `u32
  name, u32 synonym, u16 minargs, u16 maxargs, u32 func, u32 help`); its last row is all zeros
  except `maxargs 255`. It ends where the first help string starts.
- **String literals carry no source name.** The printable class stays `d_` views; the fact is the
  literal (a file and line), never a name. Record the class line and the run-match numbers instead.
- **A brief's attribution of a piece can be wrong**: attribute a pointer table by its object
  marker, not by the brief's prose — a brief can name the wrong source object for the pieces it
  counted (a class of 7 pointer-table views attributed to one file's string arrays that actually
  belonged to four other objects; that file's arrays sat inside a bigger mixed code+rodata view).
- **When the artifact moves, grep the whole guide and design for the old counts and sizes — a brief
  names only the sections it knows.** Figures carry numbers too: a schema SVG quotes the artifact
  bytes/gzip sizes and the statement/function counts, and a chapter's opening line repeats the
  census. Measured: after an artifact move one earlier pass had left schema 22 printing the sizes
  from two passes back and chapter 1 its statement count, both failing no check (the citation row
  grades names and addresses, not figures). One `grep -rn` over the artifact directory (`*.md` and
  `guide/schemas/*.svg`, excluding the one-line `project.json`) and `design/analysis-toolchain.md`
  for the old census numbers, byte totals and sha prefixes finds every one; quote the grep's hits
  in the record.