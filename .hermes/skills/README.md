# Project skills — the-st's own procedural knowledge

These are **the project's** skills: the rules a session needs *because it is working on this repository*, versioned
with the code they describe. The generic method skills (`research-silicon-chip-implementation`,
`technical-schematics`, `grounded-citations`, `code-review`, …) live in the agent's profile, not here — they apply to
any project. What belongs here is everything that would be wrong, stale or meaningless somewhere else: the corpus
gate, the register's rules, the push protocol for a remote another session also writes to.

| skill | when it loads |
|---|---|
| `the-st-68000-core/` | any work on `src/TheST.Machine/Cpu/`, the MAME/CLK corpus, or the comments pass — the gate, the measured rules, the pitfalls |
| `the-st-analysis-toolchain/` | extending or fixing `TheST.Emulator.Analysis` and the `analysis-cli` verbs (volume, PRG, disassembly, reversible C, assets, inputs) — boundaries, envelopes, reversec rules, checks |
| `the-st-boot-instruments/` | measuring or debugging a the-st boot run — the boot window, RAM/screen dumps, the VDI/AES doors, stalled-title diagnosis |
| `the-st-disk-analysis/` | reverse-engineering an ST disk image offline with `analysis-cli` (`run`, `session`, `init`, `decompile`, `compile --verify`, `assets`, `keys`) — the process, the reversible-C grammar, the evidence rule for names, the pitfalls |
| `the-st-emutos-patches/` | deriving, witnessing and storing a media compatibility patch for an EmuTOS/TOS difference — the self-decrypting boot sector's re-encryption, the record + offline script in `the-st-software` `patches/`, the rules and pitfalls |
| `the-st-game-revival/` | reviving an ST title from the owner's disk image — the unpack (probe/RAM, a packer's format), the reversible-C project at scale, the rebuild to byte-identical files and disk image, the cited guide and its self-contained HTML edition (the #477 campaign: process, formats, tooling gaps, witnesses) |
| `the-st-handoffs/` | writing the-st's session briefs and after-records — the brief as a program, landing the branch, the fold blessing, gate/merge traps, answering "what is left?" |
| `the-st-host-layer/` | serving the-st's page — the shell, the seam, host traps (a row authored, a stuck host diagnosed, the page handed to the owner, audio/page witnesses) |
| `the-st-machine-debugging/` | debugging the-st machine behaviour against a demo — the replay/compare loop (`analysis-cli probe` / `trace-diff`, `ReplayProbe`, `scripts/hatari-oracle.py`), the braindamage map, the machine laws and the traps |
| `the-st-perf-measurement/` | measuring frame time and the `G8` row — the harness, the instruments, and what a figure is allowed to mean |
| `the-st-research-studies/` | writing or correcting a study under `research/`, running a chip's closing audit, or landing a study's corrections in `design/` |
| `the-st-virtual-chips/` | building or auditing a the-st virtual chip — the die's blocks, their state model, the tickets and handoffs of the chip work |

## The rule for adding one

**When a session learns something about *this repo* that the next session needs, it goes in a skill here and is
committed with the work that taught it.** A lesson that lives only in a chat, or only in the agent's profile, is lost
to the next reader of the repository — and this repository is read by several agents and by one human who does not
want to re-derive a gate.

- **A procedure goes in a skill; a fact about the machine goes in `design/` or `research/`.** If the lesson is "the
  `GPIP4` bit is channel 6", it belongs in `design/timers-and-events.md`. If it is "run the gate on the uncommitted
  tree with the parent commit as its baseline", it belongs here.
- **One rule per bullet, with the reason.** Every rule in these files exists because a session lost time without it;
  write the loss, not the moral.
- **No dates, no PR numbers, no incident narration** in the body — the git history carries those.

## Keeping the two copies honest

The agent profile holds a live copy under its skills directory (synced separately to `hermes-sync`), and these
repository copies are the ones a reader of the repo gets. **Every `the-st-*` skill in the profile is mirrored here**
(12 at the last mirroring) — a new one is copied the same session it is created. They are copies of one text, and a
silent divergence is a bug: when you edit one, edit the other in the same session, and treat the **profile copy as
the one agents load** (`skill_view`) while this one is authoritative for what the project says it does.

```sh
# refresh every repository copy from the profile (rsync is not installed in this image; cp -a is equivalent)
# the profile skills directory is /opt/data/skills on this host (~/.hermes/skills on another layout)
P=${HERMES_SKILLS:-/opt/data/skills}
for pair in \
  "autonomous-ai-agents/the-st-boot-instruments:the-st-boot-instruments" \
  "software-development/the-st-host-layer:the-st-host-layer" \
  "software-development/the-st-perf-measurement:the-st-perf-measurement" \
  "the-st-68000-core:the-st-68000-core" \
  "the-st-analysis-toolchain:the-st-analysis-toolchain" \
  "the-st-disk-analysis:the-st-disk-analysis" \
  "the-st-emutos-patches:the-st-emutos-patches" \
  "the-st-game-revival:the-st-game-revival" \
  "the-st-handoffs:the-st-handoffs" \
  "the-st-machine-debugging:the-st-machine-debugging" \
  "the-st-research-studies:the-st-research-studies" \
  "the-st-virtual-chips:the-st-virtual-chips"
do
  src=${pair%%:*}; dst=${pair##*:}
  rm -rf ".hermes/skills/$dst" && cp -a "$P/$src" ".hermes/skills/$dst"
done
```

A mirror is a full replacement, not a file overwrite: `cp -a` over an existing directory leaves files the profile no
longer carries; removing the target first keeps the two trees identical (`diff -rq` empty).

## Tools

`scripts/verify-research.sh` is the citation gate for a study, with the ledger's ids and the 30 % floor baked in:

```sh
scripts/verify-research.sh research/ikbd-implementation.md
scripts/verify-research.sh --all          # every study under research/
```

The gate is a *publishing* check, not a correctness one: it says every third sentence carries a source, and that no
id exists that the ledger does not hold. What the study claims is still the study's problem.
