# #554 — EmuTOS reversed C migrated to the v2 notation (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**: code commit **`c20f6430`**, docs commit
> **`4896be84`**; the record is
> `docs/handoffs/the-st-554-after-emutos-reversec-migration.md`. Numbers below were re-taken on
> `c20f6430`. The design is `design/analysis-toolchain.md` §5.5 (5.5.1–5.5.14), §9.

## Next ticket

**#555 — the Rick Dangerous reversible-C projects migrated to v2.** Brief:
`docs/handoffs/the-st-555-rick-dangerous-v2.md`. #555 was blocked on #554's vocabulary (the v2
emitter, `rename`/`retype`, the parser-based guide vocabulary); that vocabulary now exists and the
shipped EmuTOS artifact is its first user. Then **#556** (shared structures and tables), then
**#595** (register-alias locals in the emitter). **#597** is the collision #554 found (below).

## 1. What the tree hands you (on `c20f6430`)

| mechanism | where | state |
|---|---|---|
| the shipped artifact | `roms/emutos-1.4/etos256uk-reversec/` | **v2** — `project.json` 3 907 561 B sha256 `b9d35e1bbc00563028f72ceb04dd082728fc819ab7599c1a43bac14e254c9f3c`; `project.json.gz` 811 222 B sha256 `72088e9e285aaa0e8ca298c774267f73e47c1e075cded91ec19dfdb743b8a2b0`; `LICENSE.txt` 17 987 B, `README.md`, `verify` |
| the build script | `scripts/build-emutos-reversec.sh` | runs the default v2 emitter (no `--notation old`); two runs reproduce both files byte-identically; `compile --verify` inside the script exits 0 |
| the census | the regenerated `project.json` | 54 528 instructions (tier 1 **25 538**, tier 2 **28 505**, tier 3 485: 90 OS-call sugars over 440 instructions, 45 machine idioms over 45), 54 178 statements, 1 287 functions, 84 198 data bytes, 1 019 of 1 199 symbols, 177 946 code bytes, 82 934 unknown |
| the round trip | `compile --verify project.json` | `equal: true`, rebuilt image 262 144 B sha256 `3bfdc561…` |
| the shipping check | `CheckEmutosReversible.cs` `Shipping` | pins 3 907 561 / 811 222 and both sha256s; regeneration row and script both on the default emitter; `EmutosShipped` 54 178 statements, `IsBijection` holds over the v2 lines; `check-emutos-reversible` **18 ok, 0 FAIL (40.2 s of 120 s)** |
| the embedded resource | `TheST.Emulator.emutos-1.4-reversec.json.gz` (csproj links the shipped `.gz`) | rebuilt from the new file; `check-emutos-step` **18 ok** with the v2 line numbers; `debug-emutos` resolves through it |
| the legacy emitter | `--notation old` / `Notation.Old` | **kept** for #555; the old-notation census rows in `check-emutos-reversible` §2/§3 still assert it (tier 1 25 690 / tier 2 28 353) |
| the docs | `design/analysis-toolchain.md` §5.5, §7.1, §9; `roms/.../README.md`; `.hermes/skills/the-st-analysis-toolchain/SKILL.md` | new sizes, hashes, tier split, v2 provenance; `--notation old` described as #555's escape |
| the gates | `check-reversec` 137 ok; `check-lowering-table` 17 ok (1 839 rows); `check-citations` 15 ok; `check-emutos-reversible` 18 ok; `check-emutos-step` 18 ok; RD body `compile --verify` equal 226 120 B; `check-layers.sh` PASS; `src/TheST.Machine` diff empty | green on `c20f6430` |
| must not move | `src/TheST.Machine`; the RD projects (that is #555) | — |

## 2. What is not this ticket's

- **#555** — the four Rick Dangerous projects (`body/`, `unpacked/`, `rickdat/`, `rickprg/` under
  `/opt/data/the-st-software/revivals/rick-dangerous/project/`) to v2, keeping the store's 181
  names. Brief filed: `docs/handoffs/the-st-555-rick-dangerous-v2.md`.
- **#556** — the RD shared structures and tables declared with evidence.
- **#595** — register-alias locals (`T name @ dN;`) in the v2 emitter.
- **#597** — filed by this sitting: a hex literal ending in a lowercase `b` is read as a v2 typed
  byte literal (§5.5.1's `<b|w|l>` suffix), so old-notation projects holding `0x6b`/`0x4b` no longer
  round-trip (`rickprg/verify` is red today, inherited). The suffix spelling is the owner's ruling.

## 3. Reading list

- Tickets **#555**, **#556**, **#595**, **#597**; map **#549**.
- `design/analysis-toolchain.md` §5.5.1 (typed literals, the collision), §7.1, §9;
  `docs/handoffs/the-st-554-after-emutos-reversec-migration.md`.
- `scripts/build-emutos-reversec.sh`; `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `tools/validation-harness/{CheckEmutosReversible,CheckEmutosStep}.cs`.
