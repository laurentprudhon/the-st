# #606 — after: the document a project's names land in

**Verdict: met.** `rename --store` and `retype --store` now land their row in the document that
*owns* the project's bytes: the image's own document, or the document of the image the bytes were
**derived from**. A document lists those derived images (`derived` rows `{id, sha256, bytes}`,
recorded by `session <image> --store <dir> --derive <file>...`). The live Rick Dangerous store
document `05a43357dff2f9ab.json` carries the four derived images of the spool (body, `RICK.PRG`,
`RICK.DAT`, the unpacked PRG) and still lints clean with 540 names.

**Landed as `0f62e6e4`** (PR #610): the merge of `a65fac19` into `5f5cab1c`. Host `7aecd6e9d21c`,
2026-12-27. Base `the-st` `5f5cab1c`; branch `606-store-document`; worktree
`/opt/data/the-st-wt/606-store-document`. `src/TheST.Machine` untouched; the machine gates were
not run (tooling only — the affected `check-*` rows, `check-layers.sh` and the four builds were).
Docs-only proof: `git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` =
`364fbf57…` at the code commit `5b60df67` and at the docs commit `5216a9d1`.

## The rule

**A document lists the images derived from its image; a project's naming lands in the one
document that owns its bytes — by `image`, or by a `derived` row.**

- `SessionDocument` gains `Derived` (`ImmutableArray<SessionDerived>`, `{Id, Sha256, Bytes}`),
  additive to `the-st/analysis/1`: written as `"derived":[…]` right after `image`; documents
  without the key parse unchanged (empty).
- `SessionStore.Lint` requires each derived row's 16-hex id, 64-hex sha256 and a byte count, and
  flags an image listed twice.
- `SessionStore.Claimants(storeDirectory, id, sha256)` walks `<store>/analyses/*.json` and answers
  the document ids that own the bytes — `image.id`/`image.sha256` or a `derived` row's.
- `RenameCli.RecordName` resolves: one claimant → that document; none → a document keyed by the
  project's bytes (the old behaviour); two → refused by name
  (`the store claims the project's bytes in more than one document (<ids>)`).
- `session <image> --store <dir> --derive <file>...` appends the derived row(s) — idempotent, a
  second run answers `"added":0`, the image's own bytes refused by name, the lint run before the
  save; `session --merge` unions `derived` rows; the usage line and option errors name `--derive`.
- The design: `design/analysis-toolchain.md` §4.3 (the `derived` paragraph) and the `session` row
  of the §7.1 CLI table.

## Commits by slice

1. `analysis: a session document lists its derived images; rename --store resolves by content
   (#606)` — `SessionStore.cs`, `Kit.cs` (the `--derive` action), `RenameCli.cs` (the resolution).
2. `check-reversec: --derive, the derived claim and the ambiguity (#606)` — section 12d of
   `CheckReverseC.cs`: four rows.
3. the docs commit: the design paragraph and this record.

## The witnesses

| witness | before | after |
|---|---|---|
| `check-reversec` | 138 ok | **142 ok** (section 12d: 4 rows) |
| `check-lowering-table` / `check-citations` | 17 / 15 | 17 / 15 |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `scripts/check-layers.sh` | PASS | PASS |
| builds (Debug, Release, harness Debug, harness Release) | — | 0 errors each |
| four RD projects `./verify` (body `ca16534`) | equal | equal (the project is untouched) |
| live store `05a43357dff2f9ab.json` | 540 names, sha256 `0de5cb98…` | 540 names, 4 `derived` rows, sha256 `ba5ecad9…`, lint clean |

The four rows of section 12d, all red when mutated (`bytes == length + 1` → 1 FAIL):

- `CLI session --derive records the derived image's id, sha256 and byte count in the image's
  document; a second run adds nothing` — the blank-disk fixture + the fixture PRG: `added:1`, the
  row's id/sha256/bytes equal the PRG's, the document at `<store>/analyses/<diskId>.json`, a second
  run `added:0`.
- `CLI rename --store lands the row in the document that claims the project's bytes as a derived
  image, not in a document keyed by the project's bytes` — the row is in the disk's document and no
  `<projectId>.json` exists.
- `CLI rename refuses a project whose bytes two documents claim, naming both documents` — a second
  document (`cafebabe12345678`) listing the same derived id: exit 1, `ok:false`, both ids named.
- `the lint flags a derived row without its 16-hex id and 64-hex sha256, and the same derived image
  twice`.

Checked on the live store with a scratch copy: `session --store <copy> --lint` → 540 names, clean;
and a rename on a copy of the body project against a copy of the store was answered by the spool
document (`the store already names 0003DB05 'pad_3DB05'`) instead of creating a second document.

## What the session found beside the ticket — the #557 slip and its revert

Re-verifying the four projects against **this** worktree's CLI (the merged tip `ff55b721`) found
the body red at 0x00036DD6: `expected 8029 0038, actual 8029 0037`. #557's third code commit
(`db1c857`) had spelled `*(u8*)(a1 + 0x38)` as `channels[1].ended`, and `channels[1]` folds by
`sizeof(PsgChannel)` = 33 while the channel records sit at a **0x22 placement stride** — one byte
low. Reverted in `the-st-software` `ca16534` (the two reads are casts again; body verify equal), and
the #557 record and #558's brief corrected in `the-st` `5f5cab1c` (casts 163 / 10 literal; the new
trap 8 in the record). The lesson is a trap, not a fix here: **a placed struct array's element
folds by `sizeof(struct)`; a struct smaller than its placement stride cannot be indexed by
element** (`pad_21` back as a field, or the casts).

## Traps that turned out real

1. **`sizeof` is not the placement stride** (above).
2. **The harness's `RunCli` splits on spaces**: an `--evidence` text for a CLI fixture must be one
   token (`derived-image-row`, `second-claim`).
3. **A blank 737 280-byte `.st` fixture opens in `Volume.Open`** and is enough for the `session
   --derive` row (as the session section already did), so no committed image is needed.
4. **`Claimants` walks every `*.json` in `analyses/`** — a document that does not parse (the stale
   `.show.json` the lint practice warns about) is skipped there, but the whole-store lint still
   refuses it: lint a copy.
