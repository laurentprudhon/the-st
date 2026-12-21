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

- `kind` is one of `function`, `label`, `data`, `variable`, `struct`, `constant`, `trap`.
- `--lint` answers `names`, `accepted`, `clean`, `flagged` (`address`, `name`, `reason`).
- `--merge <file>` unions another document of the same image: same address and name dedupes, same
  address with a different name is a conflict (the existing name is kept), everything else unions;
  then saves.
- **The store keeps why; the project's C keeps what.** A name that survived verification is written
  into the project's `decl/declarations.c` and `src/statements.c` (rename the declaration and every
  use), then `./verify` proves the bytes did not move.

## The rename pass, one function at a time

1. Give the agent one function: its statements (with addresses), its callers and callees, the
   strings and traps it touches, the names already settled.
2. Propose `address → name + kind + evidence`. Reject a proposal whose evidence line names no body
   fact, before writing anything.
3. Write the proposal into the store and run `session <image> --store <dir> --lint`.
4. Apply the surviving names in the project (declaration and uses), run `./verify`.
5. A `verify` failure after a rename is a wrong name or a wrong type, never a wrong byte — revert
   the rename and re-read the body.
