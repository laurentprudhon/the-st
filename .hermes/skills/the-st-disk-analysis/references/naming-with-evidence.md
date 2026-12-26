# Naming with evidence

A name is a hypothesis about the body, verified before it sticks. A wrong sticky name is worse than
`FUN_` because it propagates into every caller.

## The evidence rule (design §5.6)

- **A name is proposed only with the body fact that supports it**: the trap and its selector, the
  hardware register, the string it prints, the caller that calls it, the operand's shape. The
  evidence is a sentence naming the address(es) the fact sits at.
- The **session lint** rejects a name with no evidence, a kind outside the closed set, an address
  that is not hexadecimal, or an address already named differently. `session --lint` exits 1 while
  anything is flagged — fix the proposal or drop it.
- **Anchors, strongest first**: the disk's own source or symbol files (extract every file first — an
  assembler source beside the binary names its entry, data labels and message with the exact
  addresses), imported DRI symbols, OS traps (with their selectors: GEMDOS `trap #1`, AES/VDI
  `trap #2`, BIOS `#13`, XBIOS `#14`), hardware register accesses (`$FFxxxx` — video, PSG, FDC/DMA,
  MFP, IKBD ACIA, STE sound/blitter), strings, interrupt-vector installs (`$70` VBL vector, `$118`
  IKBD vector, `$454`/`$456` VBL queue), then the call graph from the leaves outward.
- **Verify against the body**: an assumed input reader was a screen flip (it wrote the video base);
  an assumed message display was a BCD score adder. Read the statements, not the name you just
  wrote.
- Web search is for what the software was (title, publisher, TOS call conventions, chip registers),
  never for a substitute for the body fact.

## The session store — `the-st/analysis/1`

`analysis-cli session <image> --store <dir>` reads `<store>/analyses/<id>.json` where `<id>` is the
first 16 hex digits of the image file's sha256 (the spool's handle). The document:

```json
{
  "schema": "the-st/analysis/1",
  "image": { "id": "05a43357dff2f9ab", "sha256": "…", "format": "st" },
  "names": [
    { "address": "0001C07C", "name": "rick_text", "kind": "data",
      "evidence": "pea 0x0001C07C at 0x1C038 before trap #1 Cconws; bytes 'RICK DANGEROUS'" }
  ],
  "comments": [ { "address": "0001C030", "text": "GEMDOS Mshrink(0, a5, 20000)" } ],
  "labels":   [ { "address": "0001C060", "text": "after Pexec" } ],
  "findings": [ { "title": "…", "detail": "…" } ],
  "notes":    [ "…" ],
  "phases":   [ "…" ]
}
```

- `kind` is one of `function`, `label`, `data`, `variable`, `struct`, `constant`, `trap`, and (v2, #553)
  `parameter`, `field`, `array`, `table`, `enum`.
- A v2 row may carry `location` (`d0`, `a6 + 8`, `field`), `scope` (the function for a parameter, local
  or local label; the struct for a field) and `offset` (a field's hex byte offset); an empty field is
  omitted on write, so older documents re-serialise unchanged. The lint's place key is
  `(address, location, scope)`; a second name at one place is flagged against the first.
- `--lint` answers `names`, `accepted`, `clean`, `flagged` (`address`, `name`, `reason`), exit 1 while
  flagged; `session --store <dir> --lint` without an image lints every document in the store.
- `--merge <file>` unions another document of the same image: same address and name dedupes, same
  address with a different name is a conflict (the existing name is kept), everything else unions;
  then saves.
- **The store keeps why; the project's C keeps what.** A name that survived verification is written
  into the project's `decl/declarations.c` and `src/statements.c` (rename the declaration and every
  use), then `./verify` proves the bytes did not move.

## The rename pass — the deterministic CLI verbs (#553)

`analysis-cli rename <project> <old> <new> [--scope <function|struct>] [--store <dir> --evidence <text>]`
rewrites the declaration and every use in `decl/declarations.c` and `src/statements.c` for functions,
labels (local and global), data blobs, variables (register aliases and stack slots), parameters, struct
fields, structs, enums and tables. It is scope-aware (function-local parameters/locals and labels,
struct fields inside their struct, globals unique), word-bounded, keeps comments and end-of-line
listings, and refuses unknown or ambiguous names, reserved words and taken new names by name. It proves
`compile --verify` `equal: true` before writing; a failure is a wrong name or a wrong type, never a
wrong byte.

`analysis-cli retype <project> --address <addr> --name <name> --type <u8|u16|u32|s8|s16|s32> [--count N]
[--until <typed literal>]` (or `--struct <Name>`) declares the region, splits the covering view around
it, rewrites the casts and exact-offset member accesses (`*(u16*)0x…`/`*(u16*)d_…` <-> `player_x`,
`player.x`), keeps coverage exact, refuses spelled/fixup bytes, extents outside the covering declaration
and existing names by name, and proves `equal: true` before writing. Both verbs record the row in the
store when `--store` is given (`session --store <dir> --lint` clean).

The manual pass, one proposed name at a time:

1. Give the agent one function: its statements (with addresses), its callers and callees, the
   strings and traps it touches, the names already settled.
2. Propose `address → name + kind + evidence` (plus `location`/`scope`/`offset` for a v2 local,
   parameter or field). Reject a proposal whose evidence line names no body fact.
3. Write the proposal into the store and run `session <image> --store <dir> --lint` (or the verb's
   own `--store --evidence`, which lints the merged row before saving).
4. Apply the surviving names with `rename`/`retype`, then `./verify` after every edit — or edit
   `decl/declarations.c` + `src/statements.c` for a one-off and run `./verify` the same way.
