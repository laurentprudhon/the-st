# #334, #335, #415, #546 — the loose ends after the sittings

> **Brief written 2026-12-26 on `main` `c8d74a19` (host `7aecd6e9d21c`)**, one file for four open
> tickets: a close, a small script defect, a shell door that needs a ruling, and a ruling that closes
> a measured not-a-defect. Every number below was re-taken on `c8d74a19` in a throwaway worktree.

| ticket | the door | the state on `c8d74a19` |
|---|---|---|
| **#335** | a witness broken everywhere (the game image) | **the close**: the trace fix is on `main` (`e6869d4`), `check-trace` 1 ok; the image is in this host's store only, and the owner confirmed it fails in Hatari and Steem too |
| **#546** | the Hatari oracle's arming channel (the tool) | **open defect**: `hatari-shots.py` and `hatari-oracle.py` arm the whole ladder in one socket burst; from the 41st rung Hatari reads a split line (`hatari.log:293`); scripts only |
| **#334** | the shell's `--tos-dir` flag (the page's OS selector) | **open, a ruling asked**: no default directory, no remembered value; the ticket names three options |
| **#415** | the tube's aspect (the picture) | **measured not-a-defect, the ruling asked**: keep the tube's geometry or a host-side override |

## Next ticket

No pick — the owner named all four in one instruction. Take them **A1 → A4** (the close, the script
fix, the shell change, the ruling's landing): one commit per ticket where a commit is owed (#335 owes
none; #415 owes only the ruling's sentence). The two rulings below are asked in the **first** message
of the session — A3 and A4 wait on them — as one message with two numbered questions.

## The two rulings — ask before editing

**Q1 (#334 — the ticket's own three options).** Quote them back: (1) a default directory tried when
`--tos-dir` is absent; (2) the shell remembering the last `--tos-dir` (a small state file beside the
store); (3) a line in the page telling him the flag.
**Recommended: (2).** A built-in list of cache paths is a hidden heuristic and would put host-specific
paths into a public tree; a page line leaves him passing a flag he has already given once; and his
own words the ticket quotes are *"it should still be in the cache"*. Shape: a small file **in the
store directory beside `spool.json`** (`shell.json`, holding the absolute `--tos-dir` last given),
written by the shell when `--tos-dir` is given and read when it is absent; the directory it names is
still verified through the accept-list at every start-up (`TosImage.TryLoad` + `DefaultPolicy`), so a
stale or foreign path is refused with its reason and never trusted; a start with neither the flag nor
the file keeps the sentence `check-boot-image` asserts today (`CheckBootImage.cs:112`). If he picks
(1) or (3), implement that — the state file is not owed then.

**Q2 (#415 — the aspect).** Quote: *"if the medium-resolution picture still reads as wrong next to the
real hardware, do you want a host-side aspect override (stretch medium/low pixels to square) — which
design §6.6 does not ask for?"*
**Recommended: keep the tube's geometry — no override; close #415 as measured not-a-defect**, with
his ruling added as one sentence in `design/host-layer.md` §5 beside the residuals and quoted in the
close comment. The measurements are the hardware's (§1 below): `design/video.md` §5.1 says
square-pixel output would stretch the picture 2.2× in width, and `check-geometry` (48 ok) grades the
§6.6 table, equal borders and the integer zoom. If he rules for the override: **do not build it in
this batch** — file a new ticket naming what he approved (a page-side view option, off by default,
its own check row, `design/host-layer.md` §5 and H3 qualified in the same commit), close #415
pointing at the new number, and record his words.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1
export TMPDIR=/opt/data/cache/scratch-334; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 334-546-loose-ends \
    /opt/data/the-st-wt/334-546-loose-ends origin/main
cd /opt/data/the-st-wt/334-546-loose-ends
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo         # also builds src/TheST.Host/bin/Debug for check-serve
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
python3 scripts/hatari-oracle.py --self-check | tail -1   # self-check PASS (22 ok today)
$H check-probe | tail -1                                  # probe PASS (49 ok today; runs the self-check)
$H check-trace | tail -1                                  # trace PASS (1 ok)
$H check-boot-image | tail -1                             # boot-image PASS (21 ok, 2 skipped: no --tos-dir)
$H check-boot-image --tos-dir /opt/data/cache/tos162-owner | tail -1   # boot-image PASS (23 ok)
$H check-geometry | tail -1                               # geometry PASS (48 ok)
$H check-spool | tail -1                                  # spool PASS (58 ok)
$H check-seam | tail -1                                   # seam PASS (23 ok)
$H check-host-loop | tail -1                              # host-loop PASS (27 ok)
$H check-serve | tail -1                                  # serve PASS (12 ok)
```

**No `src/TheST.Machine` line moves in this batch** (`git diff --stat <base>..HEAD -- src/TheST.Machine`
empty), so the folds are not re-cut: `EXPECT_DIGEST` 82335cea, `EXPECT_STREAM` 8c4f675e,
`EXPECT_DESKTOP` 1121; `EXPECT_MONO_DIGEST` 12c25539, `EXPECT_MONO_STREAM` 7ab87ff8,
`EXPECT_MONO_DESKTOP` 1191 (`scripts/cpu-shape-check.sh:541-547`). Quote them from a Release
`boot --frames 1400` on the final tree — no bless is owed.

`scripts/validate.sh` is the gate on the final tree: run it **alone** and on a clean tree (another
session has been running harnesses on this host, which reds G8 without the branch — the `MSBUILD`
node-reuse trap and the sibling series are the-st-handoffs').

## 1. What the tree hands you — one table per ticket

### #335 — the trace fix is on `main`; only the image is left

| bullet | the tree today |
|---|---|
| the fix | `e6869d4` `fix(cpu): TPEND is sampled at the instruction's start; check-trace; …` — an ancestor of `origin/main` |
| the row | `scripts/validate.sh:182-186` runs `check-trace`: **1 ok** — `a traced instruction runs before the trace that follows it … traced instructions executed 2 (want 2), trace handler entries 3 (want 3)` |
| the image | `/opt/data/the-st/store/79c2d1d15e908ed2.stx`, 943 464 B — this host's store only, no copy in the tree |
| the owner's word | 2026-12-14: *"i chose a random 'rick dangerous' disk image and i can confirm it doesn't work in hatari or steem either"* |
| what a working image would mean | a CopyLock title that boots elsewhere; if one refuses our 256K ROM base that is a new ticket, not this one |

### #546 — the burst, in both scripts

| claim | the tree today |
|---|---|
| the burst in `hatari-shots.py` | `scripts/hatari-shots.py:75-88`: `send = lambda text: connection.sendall((text + "\n").encode())`, then `for hit in hits: … send(ho.breakpoint_command(break_pc, hit, cmds_path))` — every rung in one burst |
| the same burst in `hatari-oracle.py` | `scripts/hatari-oracle.py:359-369` — a second site the ticket does not name; both scripts arm through `ho.breakpoint_command` (`hatari-oracle.py:115-126`: `hatari-debug b pc = $… :N :trace :once :file <path>`, `:1` omitted) |
| Hatari's confirmation, per armed rung | the log gets `CPU condition breakpoint <n> with 1 condition(s) added:` and `-> Execute debugger commands from '<path>' file on hit.` once per accepted rung (`/opt/data/cache/scratch-544/hgrid3/hatari.log:280-292`) |
| the split | `hatari.log:293-294`: `> b pc = $c3062 :3350 :trace :once :file /op` then `ERROR: given file '/op' doesn't exist!`; the run armed **40** breakpoints (`grep -c 'CPU condition breakpoint'` = 40), got 40 of 80 shots, timed out |
| a split line is echoed too | `grep -c '^> b pc'` = 41 (the 40 good ones plus the partial) — the echo is **not** an ack |
| the self-check | `hatari-oracle.py:192-248`, 22 `ok` lines, run by `check-probe` (`CheckProbe.cs:597-650`; `check-probe` 49 ok) |
| timeouts | `hatari-shots.py --timeout` default 420 s; `hatari-oracle.py --timeout` default 300 s |

### #334 — the flag, the catalogue, the page

| bullet | the tree today |
|---|---|
| the flag | `TheST.Host/Program.cs` `Options.Parse` `case "--tos-dir"` (:954), passed to `BootImageCatalogue.Describe(options.Image, options.TosDirectory)` (:91) |
| the no-dir sentence | `src/TheST.Emulator/Seam/BootImages.cs:239` `Describe(imagePath, tosDirectory, policyPath = null)`; :299-303 → `BootImage.Unavailable(…, "no --tos-dir was given, so the owner's TOS 1.62 images are not on this start-up")` |
| the with-dir branch | :306-346 — lists `.rom`/`.img`/`.bin` in the directory (:311), verifies each through `TosImage.TryLoad(path, policy ?? TosImage.DefaultPolicy)` (:323 — the accept-list `roms/tos-hashes.json`), takes the first verifying file per slot whose id starts `1.62-uk` / `1.62-fr` (:293-297, :329) |
| the page | `ui/main.js:863` `showBootImages` — `option.title = image.reason ?? '…'`, `option.disabled = !image.available` (a refused entry keeps its reason in the tooltip) |
| the rows | `check-boot-image`: **21 ok + 2 skipped** with no flag, **23 ok** with `--tos-dir /opt/data/cache/tos162-owner`; `CheckBootImage.cs:112` asserts the no-flag reason contains `--tos-dir`; `validate.sh:1044-1052` passes `--tos-dir $TOS162_DIR` when the env var is set |
| the host's copies | `/opt/data/cache/tos162-owner` (2 files, both verify: 23 ok); `/opt/data/cache/tos162` (3 files, incl. `tos162fr-262145.img`); `/opt/data/attachments` (`tos162fr.img` **262 145 B** — the extra-byte dump, refused; `tos162uk.rom` 262 144 B) |
| the store directory | already holds `spool.json` (`src/TheST.Emulator/Media/SpoolStore.cs:71`) — a sibling `shell.json` sits naturally beside it |
| remembered today | nothing: the flag is per start-up only; no default directory is consulted |

### #415 — the picture that is the tube's

| bullet | the tree today |
|---|---|
| the fit | `ui/main.js:662-672`: `scale = min(availW/nativeW, availH/nativeH)` — one uniform factor; `displayW/H = floor(native × scale)`, `integerFit` → `pixelated`, else `auto` |
| the geometry rule | `design/host-layer.md` §5 (:228-280): colour window **750 × 556**, mono **672 × 416**; `Z` the largest integer multiple, **both axes the same** — "no pixel is ever resampled"; cells 0.2880 × 0.2878 mm; area aspect 1.3489 : 1 / 1.6154 : 1 |
| the mm table | `design/video.md` §5.1 (:309-318): colour low-res pixel 2 cols × 1 row = 0.514 × 0.563 mm → 0.91; medium 1 × 1 = 0.257 × 0.563 mm → **0.46**; mono 0.328 × 0.325 mm → 1.01; buffer aspect 1.35 : 1; "square-pixel output would stretch it by 2.2× in width" |
| the recorded residuals | `design/host-layer.md` §5: colour picture 9.53 % wider (the arithmetic of 2 against 2.1909), mono 4.8 % smaller — recorded, not hidden |
| the row | `check-geometry` **48 ok** — the §6.6 table, the equal borders and the integer zoom |

## 2. The asks

### A1 — #335: the close (no commit)

1. Re-take the row on the tip: `$H check-trace` → `trace PASS`, 1 ok.
2. Re-take the image's verdict on the tip with the store's own image (≈ 5 min, 14 000 frames):
   `$H boot --frames 14000 --floppy /opt/data/the-st/store/79c2d1d15e908ed2.stx --out /opt/data/cache/scratch-334/gods335`
   and quote `run.state` / `probes.log` — the ticket's reading is the hang at `pc=00007c` (`60fe`).
3. Close #335 (`gh issue close 335 --reason completed`) with a comment: the owner's 2026-12-14
   confirmation that the image fails in Hatari and Steem too; the trace fix `e6869d4` on `main` and
   its row (`check-trace`, 1 ok); the boot verdict re-taken on the tip; and the standing offer — a
   working CopyLock title is a new ticket.
**Witness:** no new row; the comment carries the two readings and the sha.

### A2 — #546: pace the arming (one helper, both scripts)

- Put the pacing in `scripts/hatari-oracle.py` as one helper both scripts call (the oracle's own
  ladder has the same burst, `:362-369`): send one rung, then wait until the log carries that rung's
  confirmation — `CPU condition breakpoint <n> with 1 condition(s) added:` (count occurrences from
  the start of the arming, or match the rung's `-> Execute debugger commands from '<path>'` line) —
  before sending the next; a bounded wait per rung (it already polls the log) that ends the arming
  with a named event/failure when a confirmation never arrives; and an `ERROR:` line in the fresh
  log text aborts the arming naming the rung instead of running to the timeout.
- `hatari-shots.py` and `hatari-oracle.py` keep their flags and JSON shapes; the doc lines that
  describe the arming (`design/machine-debugging.md` §4.3, §4.3b) get the one sentence.
- **Witness (unit):** rows in `self_check()` (`hatari-oracle.py:192-248`, run by `check-probe`):
  (a) 80 rungs → 80 `breakpoint_command` lines in order, `:1` only on hit 1; (b) the pacing state
  machine on a fake log that reveals the confirmations one at a time → one send per confirmation, in
  order; (c) a log that never confirms → the arming gives up after the bounded wait and names the
  rung; (d) an `ERROR:` line → abort naming the rung. `check-probe` 49 ok today → its own new count;
  `python3 scripts/hatari-oracle.py --self-check` 22 ok today → more.
- **Witness (live):** a ladder past 40 rungs completes — the #544 ladder's own ranges (85 rungs):
  `python3 scripts/hatari-shots.py --disk-a /opt/data/the-st/store/9079582d5988370c.msa --disk-b /opt/data/the-st/store/e5afa1ae565c150c.msa --break-pc 0c3062 --hits "$(seq -s, 3285 10 3545),$(seq -s, 2235 10 2805)" --out /opt/data/cache/scratch-334/ladder85`
  → `summary.json` lists **85** shots, `timedOut false`, `hatari.log` has 85
  `CPU condition breakpoint` lines and no `ERROR:` line beyond the joystick one at line 1.
**Witness cost:** no machine change; the pair unmoved.

### A3 — #334: the remembered TOS directory (after Q1; with the recommendation, one commit)

- The shell (`src/TheST.Host/Program.cs`) resolves the directory: `--tos-dir` if given, else the path
  in `<store>/shell.json` if that file exists and reads; when `--tos-dir` is given the shell writes
  the resolved absolute path to `<store>/shell.json`. The store directory is the one the shell already
  resolves (`Program.cs:84`, default beside the binary). The seam keeps no host state: the resolved
  path goes into `BootImageCatalogue.Describe` exactly as the flag does today (ADR 0016).
- Nothing else changes: the same accept-list verification, the same option-title sentences; with no
  flag and no file the reason is the sentence of today; with a remembered path the reason/title names
  the remembered directory (a refused remembered directory says the accept-list's own refusal).
- `--help`'s `--tos-dir` line gains the remembered default sentence.
- **Witness:** a leg of `check-serve` (it already starts the real shell and reads its projections):
  start 1 `--store <tmp> --tos-dir /opt/data/cache/tos162-owner` → the `images` projection shows the
  two TOS entries verified; stop; start 2 `--store <tmp>` with **no flag** → the same two verified
  (read from `shell.json`); start 3 `--store <tmp>` where `shell.json` names an empty directory →
  both unavailable and the reason is the accept-list's; start 4 `--store <tmp> --tos-dir <other>`
  overrides the file. `check-serve` 12 ok today → its own new count; `check-boot-image` unchanged
  (21 ok + 2 skipped / 23 ok) — if a seam-side helper is added, its rows go there.
**Witness cost:** host only; the pair unmoved.

### A4 — #415: the ruling (after Q2)

- If he keeps the tube: add his sentence to `design/host-layer.md` §5 beside the residuals (the owner's
  ruling, dated), close #415 with a comment quoting the measurements of §1 and his words. No code.
- If he wants the override: file the new ticket (title, what he approved, the page option off by
  default, its row in `check-geometry`, the design qualification), close #415 naming the number. No
  code in this batch.
**Witness:** none beyond the record; `check-geometry` stays 48 ok.

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat c8d74a19..HEAD -- src/TheST.Machine` empty.
- Folds unmoved (Release `boot --frames 1400` on the final tree): 82335cea / 8c4f675e / 1121 colour,
  12c25539 / 7ab87ff8 / 1191 mono — no bless owed.
- `scripts/validate.sh` PASS on the final tree alone (stamp quoted with the commit); its rows move
  only where the batch edits them: `check-probe` (49 ok → its own), `check-serve` (12 ok → its own),
  `check-boot-image` (21 ok + 2 skipped / 23 ok if the seam helper moves); all others as in §0.
- `python3 scripts/hatari-oracle.py --self-check` PASS (22 ok → its own) and the live 80-rung ladder
  (`summary.json` 80 shots, `timedOut false`).
- The four comments (one per ticket) and the close states: #335 closed, #415 closed (or closed naming
  the override ticket), #546 and #334 closed with the merged sha.

## 4. Traps

1. **A split line is echoed too** — `> b pc = $c3062 :3350 :trace :once :file /op` appears in the log
   for the broken command, so pacing on the `> b pc` echo still sends the next rung into the same
   split. Pace on the debugger's confirmation (`CPU condition breakpoint <n> with 1 condition(s)
   added:` — 40 of them in the #544 log — or the per-rung `-> Execute debugger commands from '<path>'`).
2. **Two scripts arm the same way** — `hatari-shots.py:77-88` and `hatari-oracle.py:362-369`; fix one
   helper in `hatari-oracle.py` and have both use it, or the oracle's ladder keeps the burst.
3. **`--self-check` is graded through `check-probe`** (`CheckProbe.cs:597-650`) — run `$H check-probe`
   after editing the script, and quote the check's own count, not the self-check's.
4. **The #335 image is a host file** (`/opt/data/the-st/store/79c2d1d15e908ed2.stx`, not in the tree):
   a boot reading of it is a reading of this host's store; say so in the comment.
5. **Every start verifies** — a remembered directory is a path, not a verdict: `TosImage.TryLoad` with
   the accept-list refuses `/opt/data/attachments/tos162fr.img` (262 145 B) and the
   `tos162fr-262145.img` beside `/opt/data/cache/tos162`; `/opt/data/cache/tos162-owner` verifies both.
6. **ADR 0016**: the shell reads and writes files; the seam keeps none and carries no host path — the
   resolved directory goes into `Describe` as the flag does.
7. **The no-flag sentence is asserted** (`CheckBootImage.cs:112` contains `--tos-dir`): a start with
   neither flag nor state file must still say it.
8. **The rulings are his** — do not write a verdict cell for #334's option pick or #415's aspect; the
   brief's recommendation is what to propose, his answer is what lands.
9. **Box hygiene**: `MSBUILDDISABLENODEREUSE=1` (a stale node-reuse worker prints `MSB4223` on a tree
   that builds by hand) and `dotnet build-server shutdown` before the gate; a sibling session runs
   harnesses on this host — a G8 red alone is the box's, quote the series.

## 5. Reading list

- **#335** — the ticket's body (the TPEND law, the measurements); `scripts/validate.sh:182-186`;
  `docs/handoffs/the-st-after-m1-six-reports-record.md` (report 6).
- **#546** — the ticket's log excerpt; `docs/handoffs/the-st-544-after-dotsphere-entry-drift.md` §3
  (the residue bullet); `design/machine-debugging.md` §4.3 and §4.3b;
  `scripts/hatari-oracle.py:94-248`; `scripts/hatari-shots.py:67-120`.
- **#334** — the ticket's "Decision needed" three options; `docs/handoffs/the-st-295-after-boot-image.md`;
  `docs/handoffs/the-st-after-m1-six-reports-record.md` (report 5);
  `src/TheST.Emulator/Seam/BootImages.cs:229-350`; `src/TheST.Host/Program.cs:80-95, 913-1005`;
  `ui/main.js:863-885`; `tools/validation-harness/CheckBootImage.cs:78-146`; `design/host-layer.md` §8.
- **#415** — the ticket's measurements; `design/host-layer.md` §5; `design/video.md` §5.1;
  `ui/main.js:645-675`; `tools/validation-harness/CheckGeometry.cs`; #413 (the crop/centring fix).
