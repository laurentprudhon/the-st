---
name: the-st-emutos-patches
description: "Use when patching an ST image for an EmuTOS/TOS difference."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, emutos, tos, patches, disk, catalogue]
    related_skills: [the-st-disk-analysis, the-st-handoffs, the-st-software-catalogue]
---

# EmuTOS compatibility patches — derive, witness, record, store

The workflow for a title that fails under one OS image and runs under the other: classify it as an OS
incompatibility, derive a media patch when the owner wants one, witness it on both OSes, and store the
patch as data plus an offline script in `the-st-software` `patches/`.

Load beside `the-st-disk-analysis` (survey/probe/disasm), `the-st-handoffs` (record, gate, merge) and
`the-st-software-catalogue` (the catalogue's own rules).

## When to use

- a title panics or fails under EmuTOS 1.4 UK and runs under TOS 1.62 UK (or the reverse);
- the register `design/os-incompatibilities.md` names P1 for a row;
- the owner asks to store an EmuTOS patch in the-st-software `patches/`.

## The non-negotiables

- **No machine change, no OS ROM change.** The machine stays faithful: `cur_track` and the FDC answer
  for themselves, and neither an EmuTOS nor a TOS image is edited (`design/os-incompatibilities.md` §1,
  §6). A patch lives in the media or in data about media — never a chip conditional, a `MachineHost`
  title table or an OS ROM byte.
- **A patch is a record plus an offline script; the patched image is a derived copy keyed by sha256.**
  `the-st-software` holds no image bytes; the source image is never rewritten in place, and the result is
  a new store entry whose handle is the first 16 hex digits of `result.sha256`.
- **The owner rules whether a patch is stored.** The register §7 questions stay open until he answers:
  measure the candidate, ask, then store under his ruling.

## The process

1. **Register the difference first.**
   - `probe --rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames 1500 --no-digest` and the same
     with `/opt/data/cache/tos162-owner/tos162uk.rom`; record the failing signature (pc, instruction
     count, panic frame, vector) and the working OS's reading.
   - Write the dossier in `design/os-incompatibilities.md` in C1's shape (§3): the guest's own code
     (addresses, FDC commands, frames), what each OS answers at the same step, the exact OS source line,
     the candidate patches P3/P1/P2. Add the row to §2.
2. **Find the patch site in the guest's own decrypted code.**
   - An FDC command trace with issuing PC and register state (`cmdtrace`, `probe --fdc-log`), a RAM dump
     at the frame (`probe --ram-at <frame>`) and `analysis-cli disasm` name the site.
   - Patch the guest loader, not the emulator: make its raw-FDC work leave the head and the FDC Track
     register on the track the next OS call expects (C6: a Restore `$03` on pass 2, before the stage-2
     Floprd).
   - Keep the hook in shared code the loaded layer does not rewrite, and discriminate passes from a
     value that layer itself patches into the loader (C6: sector immediate `$105`, 5 on pass 1 vs 8 on
     pass 2).
   - If the sector is self-decrypting, edit the **plaintext** and re-encrypt it: for `P[i] = C[i] ^
     P[i-46]`, compute `C'[i] = P'[i] ^ (i < 46 ? S[i] : P'[i-46])`, then re-sum the 256 big-endian words
     to `$1234` (adjust the last word). Patch every copy (`.stx`: the track image and the descriptor
     payload at `TrackData + DataOffset`).
3. **Witness the candidate in scratch before storing it.**
   - EmuTOS on the patched copy reaches the screen; the frame picture is byte-identical to the working
     OS's picture at the same frame; TOS on the patched copy is unchanged (its picture is identical).
   - The FDC trace shows the inserted command and the reads at the intended track/sector.
   - Record the delta: the plaintext delta (readable bytes), the stored delta (contiguous byte runs with
     offsets and original/patched hex), the result sha256 and both OSes' readings.
4. **Store the record in `the-st-software`** (work on a worktree off `origin/main`; never edit the shared
   clone, whose hourly SNAPSHOT commits sweep the tree).
   - `patches/<patch-id>/patch.json` — the §6 record fields: `source` (`name`, `store_handle`, `sha256`,
     `size`, `format`, `provenance`, `label`), `case`, `register`, `format`, `size`, `patches[]`
     (contiguous `{offset, original, patched}` hex runs), `reason`, `changes` (plaintext and stored),
     `witness`, `date`, `author`, `result` (`sha256`, `size`, `store_handle`), and flat `source_sha256` /
     `result_sha256`.
   - `patches/<patch-id>/apply.py` — Python stdlib only: load the record beside it; refuse a wrong
     `size` or `sha256` source; refuse when any `original` differs at its offset; apply; refuse when the
     result `size`/`sha256` disagrees; write the output and print its sha256 and store handle.
   - `patches/<patch-id>/README.md` — provenance, why (the OS difference and its source line), what
     changes (plaintext delta and stored delta), witness readings, apply command, labels
     (`counted`/`derived`).
   - `patches/README.md` (the section rules and apply command, when new) and the root README layout row
     plus a State line. Commit, `git push origin HEAD:main`, then fast-forward the shared clone.
5. **Witness the stored artefact.**
   - `python3 patches/<patch-id>/apply.py <source> <scratch-out>` writes the derived copy with
     `result.sha256`; a different or already-patched image is refused by name (non-zero exit).
   - `git diff --stat` / `git ls-tree` proves no image bytes entered the repository.
6. **Close the loop.**
   - The the-st ticket's closing comment quotes the record path, before/after readings, gate/merge sha,
     the-st-software main sha and the apply result.
   - Update the register dossier (§3A.3 or its row's dossier) to name the stored patch directory and
     `result.sha256`; P1/P3 status now points at the catalogue record.

## Pitfalls

- **The stored boot sector is not the plaintext.** A self-decrypting loader's stored bytes are an XOR
  chain over its own output; edit the plaintext, re-encrypt the stored sector and re-take the `$1234`
  checksum, or the OS refuses the sector with no visible explanation.
- **A tail hook is overwritten on pass 2.** The loaded layer rewrites the loader's tail (`jmp $...`)
  between passes; hook shared code it leaves alone and branch on its patched operand, not on the tail.
- **`.stx` carries the boot sector twice.** The track image and the descriptor payload (`TrackData +
  DataOffset`) both hold it; patch both and confirm the bytes in RAM.
- **Track register and head are hardware state, not guest RAM.** EmuTOS's `finfo[].cur_track` cache
  does not see a guest that drives the WD1772 directly; fix the guest's raw work (leave track 0), never
  teach the emulator to guess.
- **The picture test must be byte-identical at the same frame** against the working OS, and the working
  OS must stay identical with the patch; a similar-looking screen is not a witness.
- **Do not store the image or a host path.** The catalogue is text and data only; the derived image is
  identified by its sha256 and store handle.

Reference: `references/batman-a-c6.md` — the worked C6 example with addresses, byte deltas and record.
