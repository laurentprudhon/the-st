# #702, #703 — after-record: the placed `.stx` field's size code, and EmuTOS's cached floppy track

Both tickets landed on `main` in `f1cd824a` (PR #721: first parent `bde1fd1f`, the pre-merge tip; second parent
06bf4cc9, the branch tip): #702 is the code fix (`7a41f413`), #703 is the incompatibility dossier (`42b32f70`).
`origin/main` moved twice while the branch waited, so the branch merged inbound `origin/main` (`02e246ba`, the
#698/#701/#719 range) as `9e4975d7` before the gate, and `scripts/validate.sh` ran on that merged tree: stamp
`runs/20261229T213320Z`, **3201 `ok`, 1 `FAIL`** — only the G8 row (`FAIL G8: 12.30 ms a frame of 20.03 (budget
11.50, 11.06 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a
bus cycle)`). The owner ruled 2026-12-29: **accept G8 as is** (the alternating child/parent host proof is below:
both trees read 12–13 ms against the 11.50 ms budget with identical `pops_per_frame` 68251.5 and a +0.05 ms
delta). The first gate on `fc26612b` (stamp `runs/20261228T200509Z`, 3183 ok / 1 FAIL G8 25.57 ms, read with
four sibling `validate.sh` gates live at load average 8.15) is superseded by the `9e4975d7` run. Sources at
`9e4975d7`: `51458b22…`; `src/TheST.Machine` `4da357bb…` = the inbound #712/#686/#705 tree (this branch's own
commits touched no machine source; at `7a41f413` the machine hash was `fd0764ab…`, the base's).

**Post-merge proof on `f1cd824a`**: the merge's first parent is `bde1fd1f` (carrying #705 and #714, which landed
after the gate) and the merged tree's machine hash is `41e8c90b…` = `bde1fd1f`'s; full sources `220d6524…`.
`git diff --stat 06bf4cc9 f1cd824a -- <the branch's seven paths>` is empty. Debug `boot --frames 1400` on
`f1cd824a` and on `bde1fd1f` alone are both `82335cea` / `8c4f675e`, desktop 1121, `pops_per_frame` 68251.5 —
`run.digest`/`run.stream` byte-identical; probes on `f1cd824a` read the same numbers (`003908`/20 107 060,
`e13ca2`/5 899 090, `021186`/20 245 667, P1 `021180`/19 049 691); `check-stx` 76 / `check-loader` 120 /
`check-disk` 68 (`check-disk` grows with #705's rows on the landed tree).

## What landed

| ticket | commit | what |
|---|---|---|
| #702 | `7a41f413` | `StxReader.ReadImageTrack` passes `descriptor.IdSize & 0x03` as `sizeCode` to `DiskFormat.WriteField` and `WriteFieldCircular`; `CheckStx.cs` gains `PlacedSizes()` (7 rows: linear + index-crossing placed 1024-byte fields); `design/disk-loader.md` §5.4 one sentence |
| #702 | `fc26612b`, `9e4975d7` | merges of inbound `origin/main` (`12a2908a` = #712 input(#685) + #685's docs; then `02e246ba` = #698/#701/#719 and the #686 correction; harness, `Blitter.cs`, `KeyResolver`, Seam moved) so the gate ran on the merged tree |
| #703 | `42b32f70` | `design/os-incompatibilities.md`: C6 row in §2, §3A dossier (guest code, both OSes' answers, P3/P1/P2); docs-only; no source file |
| docs | `7c5fc23f` and this commit | `docs/handoffs/the-st-702-after-disk-loads.md`, the closed brief `docs/handoffs/the-st-702-703-disk-loads.md`, the `the-st-disk-analysis` skill trap (mirrored to `.hermes/skills/`), and the PR #721 / merged-tree numbers |

## Witnesses

### #702 — check rows and the probe

| witness | before | after |
|---|---|---|
| `check-stx` (`PlacedSizes` rows, parent library at the base) | 69 `ok`, 4 new FAILs: `ID size byte = 2`; `513 bytes` (linear and circular) | **76 `ok`**, `stx PASS` |
| `check-loader` | 120 `ok`, `loader PASS` | 120 `ok`, `loader PASS` |
| `check-disk` | 64 `ok`, `disk PASS` | 64 `ok`, `disk PASS` |
| `probe --rom etos256uk.img --floppy store/4d0592758edff164.stx --frames 1500 --picture-at 1000,1500` | `pc 0711e0`, 20 492 974 instructions; `picture-1500.ppm` all black (0 non-zero bytes) | `pc 003908`, 20 107 060 instructions; Psygnosis logo frame 1000 (196 120 non-zero bytes), title frame 1500 (810 948) |
| merged tree `9e4975d7`: `check-stx` / `check-loader` / `check-disk`, Lemmings probe | — | 76 / 120 / 64 ok; `pc 003908`, 20 107 060 instructions; inbound rows green in the gate (`check-pexec` 11 assertions; `check-resolver` 92 ok, `check-input-post` 44 ok, `check-blitter` 108 ok on the earlier merge) |
| `scripts/validate.sh` on `9e4975d7` | — | stamp `runs/20261229T213320Z`: **3201 ok / 1 FAIL (G8 only)**; boot reached desktop at 1121; folds `82335cea` / `8c4f675e` / desktop 1121 |
| `boot --frames 1400` Debug pair: merged `9e4975d7` vs inbound `02e246ba` | inbound alone `82335cea` / `8c4f675e`, desktop 1121, pops 68251.5 | merged `82335cea` / `8c4f675e`, desktop 1121, pops 68251.5 — `run.digest`/`run.stream` byte-identical (`cmp` clean) |
| `cpu-tests --corpus mame` merged / inbound | — | both `317,500 / 317,500 passed, 0 failed`; exact-clock 317,500 (100.0 %) |
| host proof, alternating Release `boot --frames 1400` child (merged `9e4975d7`) / parent (inbound `02e246ba`), loadavg 1.27–1.35, pops 68251.5 in all four | — | child `12.05` ms / desktop `10.84`; `12.59` / `12.24` — parent `12.54` / `12.06`; `11.99` / `10.93`; pooled child 12.32, parent 12.27 (delta +0.05 ms), both over the 11.50 ms budget |

`src/TheST.Machine` is byte-identical between the base (`f38da28e`/`8059c8ad`) and `7a41f413`: `fd0764ab…`; the
merged tree's `4da357bb…` is the inbound #712/#686/#705 machine change, not this branch's.

### #703 — the two OS readings and the dossier

Measured on `8059c8ad` (sources identical to `f38da28e`), re-taken on the merged trees `fc26612b` and `9e4975d7`:

| reading | EmuTOS 1.4 UK | TOS 1.62 UK |
|---|---|---|
| `probe --frames 1500` on `store/ed91a6e7080774d2.stx` | `pc e13ca2`, 5 899 090 instructions; panic frame 513 (`_proc_stk` SR `2708` PC `00021000`; `0200A4 jmp $00021000` → `021000 F409`; vector 11 = `$00E00676`) | `pc 021186`, 20 245 667 instructions; BATMAN credits/intro screen at frame ~1200 (picture at 1200/1500) |
| re-taken on `fc26612b` and `9e4975d7` | `pc e13ca2`, 5 899 090 instructions | `pc 021186`, 20 245 667 instructions |
| P1 patched copy (`253d7245…`) | `pc 021180`, 19 049 691 instructions; frame-1500 picture byte-identical to TOS 1.62's unpatched frame-1500 picture; FDC Restore `$03` at frame 465, Floprd reads at frame 496 with T0 S2–S9 | `pc 021182`, 20 371 684 instructions; frame-1200 picture byte-identical to the unpatched TOS run |

`design/os-incompatibilities.md` only for #703 (docs-only): `git ls-tree -r HEAD -- src tools tests '*.sln' |
sha256sum` unchanged across the #703 commit (`e38975ae…` on both sides at the time). The C6 dossier is §3A in the
file. The P1 patch is now stored in the-st-software under the owner's ruling of 2026-12-29:
`laurentprudhon/the-st-software` main `798b275`, `patches/batman-a-emutos-1.4/` (`patch.json`, `apply.py`,
`README.md`) plus the `patches/` README and root README rows — text and structured data only, no image bytes in
git; the patched image is a derived copy keyed by sha256 `253d7245…` (store handle `253d7245256b5180`). The
original store image was not rewritten.

## Found beside the ticket, each with its disposition

- **The boot loader is a self-decrypting body used twice** — pass 1 reads track 1 sector 5, pass 2 is re-entered at
  `$1084` with operands patched by the layer at `$20040` (`$105` `5 → 8`, `$C6–$C9` `lea $FF68`, tail `$182–$189`
  `jmp $0001FD66`). Recorded in the C6 dossier §3A.1/§3A.3 (the P1 site). No ticket: it is the guest's own code,
  not a the-st defect.
- **P1's stored-sector delta** — the boot sector's plaintext is an XOR chain (`P[i] = C[i] ^ P[i-46]`), so the
  patch is re-encrypted in `$17C–$199` and the checksum word moves `$7726 → $C82B`; both `.stx` copies (`$16C`,
  `$1930`) patched. Recorded in §3A.3 and in the-st-software `patches/batman-a-emutos-1.4/patch.json` (14 byte
  runs, 70 bytes); script `apply.py` re-derives the patched copy and checks its hash.
- **Skill trap patched** — `the-st-disk-analysis` SKILL.md gains the self-decrypting boot-sector compatibility-patch
  rule (plaintext delta vs stored delta, re-encrypt and re-sum, pass discrimination); mirrored to
  `.hermes/skills/the-st-disk-analysis/`.
- **The owner's 2026-12-29 rulings** — accept G8 as is; merge the fixes; store the Batman patch for EmuTOS in a new
  patch directory in the-st-software (`patches/`, landed `798b275`). Nothing else left open.

## Traps that were real

1. **The gate tree was retired twice by inbound `origin/main` before landing**: #712 and then #698/#701/#719 touched
   the harness, `KeyResolver`/Seam and `Blitter.cs`. Each inbound range was merged with `--no-ff` (`fc26612b`, then
   `9e4975d7`), the tree rebuilt and the gate re-run on the merge commit.
2. **A P1 patch to the boot sector's tail is overwritten on pass 2** — the layer at `$20040` rewrites
   `$182–$189` to `jmp $0001FD66`; the hook goes in shared code (`clr.w $FF8240` at `$17C`) and discriminates the
   passes from the loader's own patched sector immediate (`$105`: 5 vs 8), not from the tail.
3. **The stored boot sector is not the plaintext** — the decrypt loop is a self-referential XOR chain
   overlapping its own output (`P[i] = C[i] ^ P[i-46]`); patch the plaintext, re-encrypt, re-take the `$1234`
   checksum.
4. **A G8 row read on a busy box is the host's number**: on `9e4975d7` the gate read 12.30 ms and the alternating
   child/parent Release boots read 12.05/12.59 vs 12.54/11.99 ms (pops 68251.5, loadavg 1.27–1.35, delta
   +0.05 ms); on `fc26612b` it read 25.57 ms at load average 8.15. The owner accepted the row as the host's.

## What was not found

- No machine change is owed for either ticket: #702 is `src/TheST.Emulator/Media/StxReader.cs` plus harness and
  design doc; #703 is a design dossier plus a derived media patch. The machine hash moved only by inbound
  `Blitter.cs` (#686/#712) and #705's `SystemControlUnit.cs`.
- No EmuTOS source change; `cur_track` is guest RAM and `set_track`'s early return (`bios/floppy.c:1512`) is
  EmuTOS's own logic (same on real hardware).

## The bar, as it now stands, stamped

- `scripts/validate.sh` on merged `9e4975d7`: **3201 ok, 1 FAIL — G8 only**, stamp `runs/20261229T213320Z`, log
  `/opt/data/cache/scratch-702-703/gate-702-703-merge2.log`; the owner accepted G8 as is on 2026-12-29.
- G8: `12.30 ms a frame of 20.03 (budget 11.50, 11.06 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM)
  i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)`; host proof series child 12.05 / 12.59 vs parent
  12.54 / 11.99 (pops 68251.5, loadavg 1.27–1.35) — the row is the host's, not the branch's.
- boot desktop frame 1121; `EXPECT_DIGEST=82335cea`, `EXPECT_STREAM=8c4f675e`, `EXPECT_DESKTOP=1121` (read from
  `scripts/cpu-shape-check.sh`); folds `82335cea` / `8c4f675e`, byte-identical to inbound `02e246ba` alone;
  corpus `317,500 / 317,500` on both.
- Source hashes: base/branch code `7a41f413` `src/TheST.Machine` `fd0764ab…`, full sources `1b676a72…`; merged
  tree `9e4975d7` machine `4da357bb…`, full sources `51458b22…`; #703 and the docs commits keep `51458b22…`.
- PR #721 merged into `main` as `f1cd824a` on the owner's 2026-12-29 rulings (accept G8 as is; merge the fixes;
  store the Batman patch for EmuTOS in the-st-software `798b275`); merged-main proof pair vs `bde1fd1f`:
  `82335cea` / `8c4f675e`, desktop 1121, byte-identical; sources `220d6524…`, machine `41e8c90b…`.
