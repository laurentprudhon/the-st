# #702, #703 — after-record: the placed `.stx` field's size code, and EmuTOS's cached floppy track

Both tickets are executed and their commits sit on branch `702-703-disk-loads`, pushed at `42b32f70`: #702 is
the code fix (`7a41f413`), #703 is the incompatibility dossier (`42b32f70`); the branch was merged onto inbound
`origin/main` (`12a2908a`, the #712 input(#685) landing and its docs commit) as `fc26612b` before the gate, and
`scripts/validate.sh` ran on that merged tree: stamp `runs/20261228T200509Z`, **3183 `ok`, 1 `FAIL`** — only the
G8 row, red on the busy host (`FAIL G8: 25.57 ms a frame of 20.03 (budget 11.50, 17.52 on the desktop) — n 1399,
12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)`, read while four sibling
`validate.sh` gates were live, load average 8.15 at 21:04; the alternating host proof is below). The branch is
pushed at `42b32f70`; the PR is opened from the prepared payload in scratch, and **the merge waits on the owner's
word for that red row** (or a re-run on a quiet box). Sources at
`fc26612b`: `e38975ae…`; `src/TheST.Machine` `833453cb…` = the inbound #712/#686 tree (this branch's own commits
touched no machine source; at `7a41f413` the machine hash was `fd0764ab…`, the base's).

## What landed

| ticket | commit | what |
|---|---|---|
| #702 | `7a41f413` | `StxReader.ReadImageTrack` passes `descriptor.IdSize & 0x03` as `sizeCode` to `DiskFormat.WriteField` and `WriteFieldCircular`; `CheckStx.cs` gains `PlacedSizes()` (7 rows: linear + index-crossing placed 1024-byte fields); `design/disk-loader.md` §5.4 one sentence |
| #702 | `fc26612b` | merge of inbound `origin/main` (`12a2908a` = #712 input(#685) + #685's landing-name docs; harness and `Blitter.cs` moved) so the gate ran on the merged tree |
| #703 | `42b32f70` | `design/os-incompatibilities.md`: C6 row in §2, §3A dossier (guest code, both OSes' answers, P3/P1/P2); docs-only; no source file |
| docs | commit above `42b32f70` | `docs/handoffs/the-st-702-after-disk-loads.md`, the closed brief `docs/handoffs/the-st-702-703-disk-loads.md`, and the `the-st-disk-analysis` skill trap (profile copy mirrored to `.hermes/skills/`) |

## Witnesses

### #702 — check rows and the probe

| witness | before | after |
|---|---|---|
| `check-stx` (`PlacedSizes` rows, parent library at the base) | 69 `ok`, 4 new FAILs: `ID size byte = 2`; `513 bytes` (linear and circular) | **76 `ok`**, `stx PASS` |
| `check-loader` | 120 `ok`, `loader PASS` | 120 `ok`, `loader PASS` |
| `check-disk` | 64 `ok`, `disk PASS` | 64 `ok`, `disk PASS` |
| `probe --rom etos256uk.img --floppy store/4d0592758edff164.stx --frames 1500 --picture-at 1000,1500` | `pc 0711e0`, 20 492 974 instructions; `picture-1500.ppm` all black (0 non-zero bytes) | `pc 003908`, 20 107 060 instructions; Psygnosis logo frame 1000 (196 120 non-zero bytes), title frame 1500 (810 948) |
| merged tree `fc26612b`: `check-stx` / `check-loader` / `check-disk`, Lemmings probe | — | 76 / 120 / 64 ok; `pc 003908`, 20 107 060 instructions; inbound checks also green (`check-resolver` 92 ok, `check-input-post` 44 ok, `check-blitter` 108 ok) |
| `scripts/validate.sh` on `fc26612b` | — | stamp `runs/20261228T200509Z`: 3183 ok / 1 FAIL (G8 only, host); boot reached desktop at 1121; folds `82335cea` / `8c4f675e` / desktop 1121 |
| `boot --frames 1400` Debug pair: merged vs inbound `12a2908a` | inbound alone `82335cea` / `8c4f675e`, desktop 1121, pops 68251.5 | merged `82335cea` / `8c4f675e`, desktop 1121, pops 68251.5 — `run.digest`/`run.stream` byte-identical (`cmp` clean) |
| `cpu-tests --corpus mame` merged / inbound | — | both `317,500 / 317,500 passed, 0 failed`; exact-clock 317,500 (100.0 %) |
| host proof, alternating Release `boot --frames 1400` child (merged) / parent (inbound), loadavg 5.22–5.35, pops 68251.5 in all four | — | child `15.89` ms / desktop `13.35`; `14.02` / `12.67` — parent `14.69` / `12.46`; `14.76` / `12.91`; pooled child 14.96, parent 14.73 (delta +0.23 ms), both over the 11.50 ms budget |

`src/TheST.Machine` is byte-identical between the base (`f38da28e`/`8059c8ad`) and `7a41f413`: `fd0764ab…`; the
merged tree's `833453cb…` is the inbound #712/#686 `Blitter.cs` change, not this branch's.

### #703 — the two OS readings and the dossier

Measured on `8059c8ad` (sources identical to `f38da28e`), re-taken on the merged tree `fc26612b`:

| reading | EmuTOS 1.4 UK | TOS 1.62 UK |
|---|---|---|
| `probe --frames 1500` on `store/ed91a6e7080774d2.stx` | `pc e13ca2`, 5 899 090 instructions; panic frame 513 (`_proc_stk` SR `2708` PC `00021000`; `0200A4 jmp $00021000` → `021000 F409`; vector 11 = `$00E00676`) | `pc 021186`, 20 245 667 instructions; BATMAN credits/intro screen at frame ~1200 (picture at 1200/1500) |
| re-taken on `fc26612b` | `pc e13ca2`, 5 899 090 instructions | `pc 021186`, 20 245 667 instructions |
| P1 patched copy (`253d7245…`, scratch) | `pc 021180`, 19 049 691 instructions; frame-1500 picture byte-identical to TOS 1.62's unpatched frame-1500 picture; FDC Restore `$03` at frame 465, Floprd reads at frame 496 with T0 S2–S9 | `pc 021182`, 20 371 684 instructions; frame-1200 picture byte-identical to the unpatched TOS run |

`design/os-incompatibilities.md` only for #703 (docs-only): `git ls-tree -r HEAD -- src tools tests '*.sln' |
sha256sum` unchanged across the #703 commit (`e38975ae…` on both sides); no gate to re-take beyond the
content-address proof. The C6 dossier is §3A in the file; the P1 scratch patch stays
`/opt/data/cache/scratch-702-703/batman-p1.stx` (`patch-bat-boot.py`) awaiting the owner's ruling under #695 §7;
the store was not touched.

## Found beside the ticket, each with its disposition

- **The boot loader is a self-decrypting body used twice** — pass 1 reads track 1 sector 5, pass 2 is re-entered at
  `$1084` with operands patched by the layer at `$20040` (`$105` `5 → 8`, `$C6–$C9` `lea $FF68`, tail `$182–$189`
  `jmp $0001FD66`). Recorded in the C6 dossier §3A.1/§3A.3 (the P1 site). No ticket: it is the guest's own code,
  not a the-st defect.
- **P1's stored-sector delta** — the boot sector's plaintext is an XOR chain (`P[i] = C[i] ^ P[i-46]`), so the
  patch is re-encrypted in `$17C–$199` and the checksum word moves `$7726 → $C82B`; both `.stx` copies (`$16C`,
  `$1930`) patched. Recorded in §3A.3; scratch script `patch-bat-boot.py`, patched file sha256
  `253d7245256b5180bb3739654446e19f60b507f7a7d32422b21c5b13744a2904`.
- **Skill trap patched** — `the-st-disk-analysis` SKILL.md gains the self-decrypting boot-sector compatibility-patch
  rule (plaintext delta vs stored delta, re-encrypt and re-sum, pass discrimination); mirrored to
  `.hermes/skills/the-st-disk-analysis/`.
- **Nothing filed** — the two tickets cover the work; the only open question is the owner's P1/P3 ruling under
  `#695` §7, recorded in the register and this record.

## Traps that were real

1. **The gate tree was retired by inbound `origin/main` before the gate finished**: #712 touched
   `tools/validation-harness`, `src/TheST.Emulator` and `Blitter.cs`. The first run was killed cleanly, the
   inbound merged (`fc26612b`), the tree rebuilt and the gate re-run on the merge commit.
2. **A P1 patch to the boot sector's tail is overwritten on pass 2** — the layer at `$20040` rewrites
   `$182–$189` to `jmp $0001FD66`; the hook goes in shared code (`clr.w $FF8240` at `$17C`) and discriminates the
   passes from the loader's own patched sector immediate (`$105`: 5 vs 8), not from the tail.
3. **The stored boot sector is not the plaintext** — the decrypt loop is a self-referential XOR chain
   overlapping its own output (`P[i] = C[i] ^ P[i-46]`); patch the plaintext, re-encrypt, re-take the `$1234`
   checksum.
4. **A G8 row read on a box holding four sibling `validate.sh` gates is the host's number**: the merged and
   inbound trees read 14–16 ms against the 11.50 ms budget with identical `pops_per_frame` 68251.5 and a pooled
   +0.23 ms delta; the gate's own reading was 25.57 ms at load average 8.15.

## What was not found

- No machine change is owed for either ticket: #702 is `src/TheST.Emulator/Media/StxReader.cs` plus harness and
  design doc; #703 is a design dossier plus a scratch media patch. The machine hash moved only by inbound
  `Blitter.cs` (#686 correction carried by #712).
- No EmuTOS source change; `cur_track` is guest RAM and `set_track`'s early return (`bios/floppy.c:1512`) is
  EmuTOS's own logic (same on real hardware).

## The bar, as it now stands, stamped

- `scripts/validate.sh` on merged `fc26612b`: **FAIL**, stamp `runs/20261228T200509Z` (3183 ok, 1 FAIL — G8 only),
  log `/opt/data/cache/scratch-702-703/gate-702-703.log`.
- G8: `25.57 ms a frame of 20.03 (budget 11.50, 17.52 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM)
  i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)`; host proof series child 15.89 / 14.02 vs parent
  14.69 / 14.76 (pops 68251.5, loadavg 5.22–5.35) — the row is the busy host's, not the branch's.
- boot desktop frame 1121; `EXPECT_DIGEST=82335cea`, `EXPECT_STREAM=8c4f675e`, `EXPECT_DESKTOP=1121` (read from
  `scripts/cpu-shape-check.sh`); folds `82335cea` / `8c4f675e`, byte-identical to inbound `12a2908a` alone;
  corpus `317,500 / 317,500` on both.
- Source hashes: base/branch code `7a41f413` `src/TheST.Machine` `fd0764ab…`, full sources `1b676a72…`; merged
  tree `fc26612b` machine `833453cb…`, full sources `e38975ae…`; #703 docs commit keeps sources `e38975ae…`.
- What is left: the owner's word on the red G8 row (or a re-run on a quiet box) and then the merge; the store
  decision for C6's P1 under #695 §7.
