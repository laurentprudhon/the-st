# #551 — the reverse C v2 declaration and function syntax: types, structs, arrays, placement, parameters, locals

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 block was run end to end; the readings it printed are quoted below. Ticket
> **#551** (map #549), open, unassigned. **One sitting, one artefact: a validated syntax design** —
> no compiler, parser or decompiler edit lands here (those are #552 and #553).
>
> The owner's rulings of 2026-12-26 that shape the design (quoted in #551 and the map Notes):
> *"we should handle differently parameters received or returned outside of the function, and we
> should also track variables stored on the stack, not only in memory and in registers: there should
> be a declaration syntax in the function declaration for input and output parameters, and we can
> simply declare variables local to the function one line before they are used"*; *"you need to
> introduce syntax for structs and arrays, maybe with a different syntax for arrays terminated by a
> specific value or arrays with an explicit length"*; declarations split into named pieces (not
> overlaid inside one blob); comments on their own line above the statement; the old notation stays
> accepted.

## Next ticket

**#551** — the declaration and function syntax. It runs in parallel with #550 (the instruction
equivalence table); both block #552 (compiler v2). The other frontier doors are #561, #563, #565,
#569. This ticket writes the syntax, with a worked example per construct, and puts it to the owner;
the compiler is the next ticket, not this one.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-551; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 551-reversec-v2-syntax \
    /opt/data/the-st-wt/551-reversec-v2-syntax origin/main
cd /opt/data/the-st-wt/551-reversec-v2-syntax
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-reversec | grep -cE '^ *ok '                                   # 102 ok, 0 FAIL
$H check-emutos-reversible | grep -c '   ok '                            # 18 ok, 0 FAIL (38.7 s)
$CLI compile --verify /opt/data/the-st-software/revivals/rick-dangerous/project/body | head -c 160
#   {"ok":true,"verb":"compile","verify":true,"equal":true,"segments":[{"segment":"image","equal":true,
#    "originalBytes":226120,...
```

Expected on `445e52e8` (2026-12-26): all three green. The two projects this design must serve are the
Rick Dangerous body (the command above) and the shipped EmuTOS project (`roms/emutos-1.4/etos256uk-reversec/verify`).

## 1. What the tree hands you (taken on `445e52e8`)

| fact | value |
|---|---|
| the grammar today | `src/TheST.Emulator/Analysis/ReverseC/Parser.cs` (hand-written, no package): fixed-width types `u8/u16/u32/s8/s16/s32/bool`, pointers `T*`, packed `struct Name { … }`, `const`/`#define`, the machine objects (`MachineObjects.Header()` in `Model.cs`: `u32 d0l; … u16 d0w; … u8 d0b; … u32 a0 … sp; u16 sr, ccr; u8 n, z, v, c, x;`), placed data `u8 name[len] @ 0xADDR = { … };`, `extern`, functions `void name(void) @ 0xADDR { … }`, labels `L_XXXXXXXX:` |
| the model | `Model.cs`: `RDataDecl(Name, Type, ArrayLength, Address?, Init?, Extern, Line)`, `RStruct(RField(Name, Type, ArrayLength))`, `RConst`, `RFunction(Name, Address, Body, Line)` — **no parameters, no locals, no stack placement, no register aliases** |
| the placement rule | `@ address` binds a top-level declaration; the compiler checks "every byte of TEXT and DATA must be covered once" (`Compiler.cs`, two-pass layout: `CompileCore` binds declarations, function entries and labels to their addresses) |
| the Rick Dangerous body | 132 functions, 5 391 statement lines, 2 393 `*(T*)` derefs, 4 774 `0x00……` tokens, **0 structs**, 28 placed declarations — one huge blob `d_0000CC0A[170960] @ 0x0000CC0A` covering the data region to `0x36AF4`, plus `font_8x8`, `tiles_level_a/b`, `level_maps`, `macro_tile_table`, `entity_sprite_frames`, sound tables, `level_sub_screens`, `entity_anim_lists`, `tile_collision_masks`, `entity_array`, … (names in the store) |
| the names already known | store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`: 181 names — 94 function, 53 data, 29 variable, 3 trap, 1 struct (`rick_params` at `0x0001C066`), 1 label; `session --lint` clean |
| the EmuTOS project | `roms/emutos-1.4/etos256uk-reversec/project.json` (4 382 721 B: manifest + declarations + statements as strings), 1 287 functions, 54 178 statements, 54 528 instructions — tier 1 **25 690**, tier 2 **28 353**, tier 3 **485**; 84 198 data bytes; 1 019 of 1 199 symbols resolved. GPL-2 (`LICENSE.txt`). This is the **first** project to migrate (#554), before the game (#555) |
| how functions take arguments | by the 68000 ABI and the code's own call sites: `sound_play` reads its id in `d0b` and its flag in `d1l` (`0x000368BA`), `check_level_exit` takes nothing and reads globals, returns through `d0`/`a0` and flags in many places — the design must let a signature say which register/stack slot is an input and which an output, without changing the bytes |
| comments today | each statement carries `// 0x0003DC5E  bsr.w $0003E3D0` at the end of its line; the guide excerpts strip those and add `/* … */` after the code |
| the guide's excerpt tool | `analysis-cli excerpt <project> <function>` prints the function as ` ```c ` text (today end-of-line address comments, `void name(void) @ 0x…`) |

## 2. The asks, in order

### A1 — the syntax section

A design section (a new `design/reverse-c-notation.md`, or a dated section of
`design/analysis-toolchain.md` §5 — one home, say which) with a worked example of each construct
and its lowering to today's notation (so #552 can implement it and #554 can migrate EmuTOS to it):

1. **variables** — `T name @ 0xADDR;` in memory; `T name @ d4w;` (or `s16`/`u16`) in a register;
   `T name @ <stack slot>` on the stack (`sp` offsets, frame-relative where a function links its
   frame); an initial value where the original wrote one, and none where it did not.
2. **scope of a register alias** — declared for the function or block it lives in, since a register
   is reused for different meanings in different functions and inside one function; state the rule
   when a register changes meaning mid-function (two block-scoped declarations, or a new block).
3. **function declarations with parameters** — inputs (registers, stack, memory) and outputs
   (register, memory) declared in the signature, plus what the function uses beyond the signature;
   a convention for a function whose parameters are only discovered late (`TBD` placeholder or
   explicit list); the syntax must not change a single lowered word.
4. **function-local variables declared one line before use** — how the declaration sits in the
   statement stream without becoming a statement (layout line numbering, `excerpt` rendering, the
   round-trip report's line numbers).
5. **structs** — `struct Name { … }` (packed, offsets in declaration order, already accepted) used
   through typed pointers (`player->x` for `*(u16*)(a0 + 4)`), and the rule for a struct that
   covers a range of the big blob (a named piece plus the residue).
6. **arrays, two forms** — an explicit-length array (`name[count]`, the existing form) and a
   sentinel-terminated array (a visible terminator value: `0xFF`, `0xFFFFFFFF`, `0xFFFF` as the
   data uses it) — plus how the compiler knows the byte extents (explicit count in bytes vs count ×
   element size; the sentinel scanned in the declaration's initialiser).
7. **splitting a blob** — the rule for named pieces of `d_0000CC0A[170960]` (and EmuTOS's data):
   each declaration covers a byte extent, the union covers the image once, a residue declaration
   keeps the leftover; the layout check tells an overlap or a gap by address and length.
8. **comments** — the convention: `// 0x0003DC5E  bsr.w $0003E3D0` on the line **above** the
   statement; no explanatory comment that only repeats the named statement; function head keeps
   its address; how `excerpt` renders a block for the book (declarations visible, comments above,
   no end-of-line noise).
9. **type inference at call sites** — the rule that the declared types of both sides choose the
   instruction (`d1w = *(u16*)0x3C340` becomes `d1w = score;`), when a cast is still required (a
   register alias at a size it does not declare, an address), and the error a mismatch produces.
10. **compatibility** — the old notation stays accepted (expand, then contract later); EmuTOS's
    shipped project keeps compiling until #554 converts it; `check-reversec` 102 / `check-emutos-reversible` 18
    stay green.

### A2 — worked examples from the two real projects

Every construct gets a **real** example quoted from, or written against, the tree's own code: an
EmuTOS function with its parameters and locals; a player handler excerpt (`player_update_handler`
or `player_die`); a struct over an entity record; the sentinel-terminated exit table and the
sentinel-terminated animation list (`0xFFFFFFFF`); the explicit-length tables (`level_sub_screens`
47 × 14). Show each beside today's statement form and state the lowered instruction of each.

### A3 — post for the owner's validation and stop

Post the memo as a comment on #551 (or PATCH the same comment on revision), numbered questions last,
one line each: the register-scope rule, the stack-slot syntax, the parameter form, the array forms,
the blob-split/residue rule, the comment convention — each with recommendation and cost. No parser
edit until he validates; #552 is blocked by this ticket and #550.

## 3. The bar to reproduce

- `check-reversec` **102** ok, 0 FAIL; `check-emutos-reversible` **18** ok, 0 FAIL; the RD body
  `compile --verify` `equal: true` (226 120 image bytes) — all taken on `445e52e8` before any edit,
  and re-taken on the branch before the PR.
- A design-only landing moves no source: prove the docs-only change by the tree's content-address
  hash `git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` equal before and after
  (the tree-ish is required, before `--`), or re-take the three readings on the branch.
- Nothing in `src/TheST.Machine` moves: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.

## 4. Traps

1. **The old notation stays accepted.** Every new form is additive; `Parser.cs` already accepts
   `void f(void) @ addr { … }` and `u8 name[len] @ addr = { … };`. A design that redefines an
   existing form breaks `check-reversec` and the shipped EmuTOS project on the spot.
2. **The byte coverage check is the constraint on splitting blobs.** `Compiler.cs` requires every
   byte of TEXT and DATA to be covered once; read `CompileCore` before proposing the residue rule —
   the proposed form must satisfy that check without a special case per project.
3. **`d_0000CC0A[170960]` is the whole data region** (`0x0000CC0A` to `0x00036AF4`): the named
   tables (`font_8x8`, `tiles_level_a/b`, `level_maps`, `macro_tile_table`, `entity_sprite_frames`,
   `sound_channel_table`, `entity_anim_lists`, `level_sub_screens`, `tile_collision_masks`,
   `spawn_records`, `level_defs`, …) sit inside it, plus arrays without a name yet — the split
   design is what makes #556 possible. Be explicit about how the named declarations and the
   residue are emitted over 17 452 declaration lines.
4. **The blob's own `d_…` format is not a struct**: packed, alignment 1, offsets in declaration
   order (already the model). Fields are `u8`/`u16`/`u32` typed by the accesses, not by C padding.
5. **Comments above a line change the layout line count** the compiler reports per statement
   (`StatementLayout.Line`, `fileOffset` in the verify report) — check what `Parser` treats as a
   comment line and whether `excerpt` and `check-citations` tolerate it; `GuideCitations.Excerpt`
   currently returns `Fenced` with the address comments as they are.
6. **The two projects disagree on scale and idiom**: RD is a 226 KB flat image with 132 functions;
   EmuTOS is a 256 KB image with 1 287 functions, 1 019 symbol names and tier-3 sugars — design on
   both, and remember EmuTOS is converted first (#554, the owner's ruling: *"convert emuTOS first,
   then the game decompilation second"*).
7. **`RAM sysvars` in the EmuTOS symbol file are not image addresses** (`roms/emutos-1.4/etos256uk.sym`:
   1 695 rows, 1 199 in the image; the rest below `0x00E00000`) — a variable declaration for one
   must not fake an image placement.
8. **Do not edit the shared clone**; work in the `551-…` worktree, stage explicit paths, commit
   messages through `-F`.

## 5. Reading list

- Ticket **#551**; the map **#549** Notes (owner rulings 2026-12-26); #550 (its sibling gate).
- `design/analysis-toolchain.md` §5 (line 487).
- `.hermes/skills/the-st-disk-analysis/references/reversible-c.md` and `naming-with-evidence.md`.
- `src/TheST.Emulator/Analysis/ReverseC/Parser.cs`, `Model.cs`, `Compiler.cs` (byte coverage), `Lowerer.cs`.
- `roms/emutos-1.4/etos256uk-reversec/README.md` (the census and the symbol resolution) and `project.json`.
- `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (the 181 names) and the RD body project.
