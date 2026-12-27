# #616 — a function's second label cannot carry a store row

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` `24036935` (`the-st`) and the-st-software `b9c0509`, store document
> `05a43357dff2f9ab.json` (`/opt/data/the-st-analysis/store/analyses/`). Ticket **#616** is open,
> filed from the N3 naming pass (`#559`), part of `#549`; its body carries the filing-day
> measurement. #612 is done.

## Next ticket

**#616 — the store cannot hold two label rows of one function.** The store's place key is
`address|location|scope`: a local label's row anchors at the function's address with no location, so
the second label of a function collides with the first. Measured on the tree today:

- rickdat's `unpack_refill_word` row sits at `00015956|rick_dat_unpack` (the function's address)
  while the label itself is at 0x00015A0A; `unpack_read_bits` (0x00015A16) is named in the C but
  has no row;
- the CLI writes the C before recording the row: `analysis-cli rename <copy of rickdat>
  unpack_read_bits unpack_read_bits_probe --scope rick_dat_unpack --store <copy> --evidence probe`
  refuses `{"ok":false,"error":"store: the store already names 00015956 'unpack_refill_word'","where":"rename"}`
  exit 1, with the project already rewritten (`unpack_read_bits_probe` at statements.c lines 132,
  153, 159, 169, 184) and no row added;
- the lint flags a document carrying both rows at `00015956`/`""`/`rick_dat_unpack`: `clean: false`,
  `address already named 'unpack_refill_word'`.

Two candidate readings (pick one, state the rule, pin it):

1. **Give a local-label row its own address.** `RenamePass.cs`'s LocalLabel case sets
   `AnchorAddress = function!.Address`; set it to the label's own address (0x00015A0A / 0x00015A16)
   so the place key is `00015A0A||rick_dat_unpack` etc. (the GlobalLabel case already anchors at
   `globalLabel!.Address`). Then correct the existing `unpack_refill_word` row's anchor/evidence
   and the `#559` record's sentence ("cannot carry a row").
2. **Let the store hold one label row per (address, scope, name).** Keep the function anchor and
   widen the place key / the lint rule / `RecordName`'s same-place test for `kind == "label"` rows.

Also decide the CLI order: `RenameCli.RenameVerb` calls `WriteProject` (line 65) before `RecordName`
(line 75), so a refused store leaves the project rewritten and the store untouched. Fix it here
(record the row before writing — the row is built from `outcome.Project.Manifest` and the new name,
both available before the write) or file it; the witness should say which.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-616; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 616-second-label-row /opt/data/the-st-wt/616-second-label-row origin/main
cd /opt/data/the-st-wt/616-second-label-row
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1
dotnet build TheST.sln -c Debug -v q -nologo | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI="$PWD/tools/analysis-cli/bin/Debug/net11.0/analysis-cli"
for c in check-reversec check-lowering-table check-citations; do
    printf '%-22s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done                                                       # 159 / 17 / 15 ok
# the premise, on scratch copies (the store copy is the rickdat document):
mkdir -p "$TMPDIR/store/analyses"
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json "$TMPDIR/store/analyses/"
rm -rf "$TMPDIR/rickdat" && cp -a /opt/data/the-st-software/revivals/rick-dangerous/project/rickdat "$TMPDIR/rickdat"
"$CLI" rename "$TMPDIR/rickdat" unpack_read_bits unpack_read_bits_probe --scope rick_dat_unpack --store "$TMPDIR/store" --evidence probe
# {"ok":false,"error":"store: the store already names 00015956 'unpack_refill_word'","where":"rename"}   exit 1
grep -c unpack_read_bits_probe "$TMPDIR/rickdat/src/statements.c"    # 5 (the C was already rewritten)
```

The scratch copies are never committed; the live store and the `the-st-software` clone are only read.

## 1. what the tree hands you (re-taken on `24036935` / `b9c0509`)

| bullet | the tree today |
|---|---|
| the row builder | `RenamePass.cs` LocalLabel case: `AnchorAddress = function!.Address; storeScope = function.Name; storeLocation = ""; storeKind = "label"`; GlobalLabel uses `globalLabel!.Address` (its own address) |
| the store refusal | `RenameCli.cs` `RecordName`: `samePlace` = Address + Location + Scope equality → `the store already names <addr> '<existing>'`; the verb calls `WriteProject` before `RecordName` |
| the lint | `SessionStore.cs` `PlaceKey` = `Address\|LocationKey\|Scope` (`LocationKey` trims/lowercases/removes spaces); lint flags a second name at one place: `location '<loc>' already named '<prev>'` when a location is set, else `address already named '<prev>'` |
| the store | `05a43357dff2f9ab.json` holds 678 names, 2 `label` rows: `rick_message` @ `0001C078` (a global label at its own address) and `unpack_refill_word` @ `00015956` scope `rick_dat_unpack` (a local label anchored at the function's address, no location); its evidence text itself names `unpack_read_bits` and the place-key limit |
| the C and the labels | rickdat `src/statements.c`: `unpack_refill_word:` (label at 0x00015A0A) and `unpack_read_bits:` (0x00015A16) inside `rick_dat_unpack` (@ 0x00015956); `bsr_w(...)` references at lines 119, 126, 132, 140, 153, 159, 169; `./verify` `equal: true` |
| the witness home | the ticket asks for "a `check-reversec` or store-lint row that records two labels of one function and lints clean"; `CheckReverseC.cs` section 12b already builds `renameRows`/`renameLint` and a `clashLint` store clash row from `RenamePass.Rename` outcomes |
| the rest of the bar | `check-reversec` 159, `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; census/continuations/layers PASS; EmuTOS artifact `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`, unmoved; `src/TheST.Machine` untouched (tooling-only, `scripts/validate.sh` not run end to end) |

## 2. the asks

1. Choose the reading (own address vs one row per (address, scope, name) for label rows) and state
   the rule.
2. Extend the witness: a `check-reversec` / store-lint row where one function carries two label
   rows and the lint is clean (and, through the CLI, the second `--store` rename records its row
   and prints `"store":"saved"`). Prove the row can go red (revert the change, watch it fail,
   restore).
3. If the existing `unpack_refill_word` row's anchor convention changes (reading 1), correct the
   store row (and the `#559` record's sentence) or note the migration explicitly; the ticket is
   tooling-only — the four project C files should not move (`./verify` `equal: true` on body,
   unpacked, rickdat, rickprg).
4. Decide the CLI order defect (project written before the store refuses) — fix it in this ticket
   or file it; say which.
5. Bar: the checks below green; Debug and Release 0 errors; `src/TheST.Machine` untouched; EmuTOS
   artifact unmoved.

## 3. the bar (on `24036935`)

| witness | expected |
|---|---|
| `check-reversec` / `check-lowering-table` / `check-citations` | 159 / 17 / 15 `ok` (+ the new rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`; unmoved |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS |
| the `the-st-software` projects (`b9c0509`) | `./verify` `equal: true` on body, unpacked, rickdat, rickprg |

## 4. traps

1. **A local label is anchored at the function's address, not the label's** — `RenamePass.cs`'s
   LocalLabel case sets `AnchorAddress = function!.Address`; the GlobalLabel case already uses the
   label's own address.
2. **There are two place tests to change, not one** — `RecordName`'s own `samePlace` comparison and
   `SessionStore.Lint`'s `PlaceKey` rule; changing one leaves the other refusing (the CLI throws
   before the lint, the lint flags a hand-built document).
3. **A store refusal leaves the project rewritten** — the repro shows `unpack_read_bits_probe` in
   statements.c with no row in the document; that is the current CLI order, not your change.
4. **Never write the live store from a probe** — copy `05a43357dff2f9ab.json` into
   `"$TMPDIR/store/analyses/"` and pass `--store "$TMPDIR/store"`; the store directory is shared
   with the sibling sessions' naming passes.
5. **`--evidence` is one token in the harness** (`RunCli` splits its argument string on spaces).

## 5. reading list

- Ticket **#616** (its body carries the #559 measurement); `docs/handoffs/the-st-559-after-naming-pass-n3.md`
  finding 5 (the original measurement).
- `src/TheST.Emulator/Analysis/ReverseC/RenamePass.cs` (TargetKind.LocalLabel; the outcome switch
  and `RenameOutcome`), `src/TheST.Emulator/Analysis/RenameCli.cs` (`RenameVerb`, `RecordName`),
  `src/TheST.Emulator/Analysis/Session/SessionStore.cs` (`PlaceKey`, the lint, `Merge`).
- `tools/validation-harness/CheckReverseC.cs` section 12b (the rename/retype store rows:
  `renameRows`, `renameLint`, `clashLint`).
- `the-st-software/revivals/rick-dangerous/project/rickdat/src/statements.c` lines 99–185 (the two
  labels) and the store document `05a43357dff2f9ab.json`.
- `the-st-analysis-toolchain`: `references/naming-passes.md` (the CLI facts and store hygiene).
