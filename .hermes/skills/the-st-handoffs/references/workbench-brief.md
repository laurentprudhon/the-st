# The workbench brief — a ticket whose deliverable is instruments and process

When the owner asks to capture a cross-session debugging practice as a ticket and brief — the
process, what the sessions learned, the tools that live in scratch, and the debugger/analysis
extensions that would make the next run start from the tree — the brief is both the inventory and
the program.

## Filing the ticket and landing the brief

- **File the issue before writing the brief** so its number names the file. A body written first may
  carry `<n>` in the brief's filename and is PATCHed once the number exists. Create and patch through
  `gh api --method POST/PATCH … --input <json>` — never shell-quoted text with backticks.
- Write the brief in its own worktree (`docs/handoffs/the-st-<n>-<slug>.md`), commit it docs-only, open
  a docs-only PR, merge, fast-forward the shared clone, then add the brief's path to the issue body.
- State the scope fence in the header: which sibling ticket is in flight and is not re-litigated by
  this one.

## The sections that make it executable

- **§0 setup** — the copy-paste worktree/env/build block the next session runs first.
- **§1 is the loop, not a narrative** — number the steps in the order the sessions actually converged
  on them (freeze the live failure; turn the report into a deterministic replay; compare against the
  oracle at a natural guest anchor; bisect RAM by class then instruction streams; localize the
  mechanism; prove it with a small bench; witness unit + replay + oracle agreement; bless and
  record), with each pitfall attached to the step it affects.
- **§2 is the knowledge map** — the subject's addresses, clocks, counters, state machines and frame
  timelines, plus the machine laws the chain landed, each with the design section it lives in. Keep
  the map out of the implementation slices; a brief that restates design prose grows stale against
  it and loses the authority of the doc.
- **§3 is the tool inventory with paths, flags, outputs and the tree's own gaps** — say where each
  tool really is. A stable cache outside the temporary scratch is the place to point; scratch is
  pruned, so a tool that lives only in a session scratch copy is rescued in the first slice. Give
  its exact flags and output formats, and check what the tree already owns before listing a gap:
  `boot` may already carry an option an older handoff calls missing — check before asking for a
  duplicate.
- **§4 gives each slice its exact surface and its witness** — API/CLI verb and option names, exit and
  JSON contract, output file formats, and which existing rows must stay green. Each new capability
  is a slice with its own check, not a trailing suggestion.
- **§5 traps** — numbered rule plus mechanism, with the ones that cost a session in the field
  preserved verbatim in spirit.
- **§6 reading list**, **§7 evidence map** (one line per artifact and what it holds), **§8 bar**.

## Workbench-specific rules

- **An instrument observes and never moves the machine.** The bar includes `src/TheST.Machine` diff
  empty, folds/digest/wake chains/G8 unchanged by probe runs, and the probe's own read-only status
  stated in its design note. Do not let the bar be only the new check.
- **New capability rows are not red→green bug fixes** — say so in the record and bar, since their
  first run is green. Each still gets a literal fixture (no committed binaries), a named refusal for
  unsupported build modes, and its `validate.sh` row; a Release-only refusal is recorded from the
  Release binary because `check-*` gate rows run Debug.
- **The skill and design capture is a deliverable slice with exact directories and reference
  names** (process, subject map, tools, evidence map) — not a prose hope at the end. Name the files,
  the README table row and the profile-copy refresh in the brief.
- **Keep scratch tools' build notes in the brief.** If the scratch probe's csproj points at an
  absolute worktree path, say to make it relative on promotion; if a handle option works only in
  Release or only in Debug, say which and why.
