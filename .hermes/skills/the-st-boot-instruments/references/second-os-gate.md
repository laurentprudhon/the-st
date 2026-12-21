# Grading the machine on a second operating system

Depth for the boot skill's §8. The subject is a *shipped* OS image the repository may not contain, so
everything here is about identity, addresses without a symbol file, and the defects only that guest finds.

## The image: identity, refusals, and where it lives

- The policy is a file of facts in the tree (`roms/tos-hashes.json`): the accepted entries with their
  language, size, SHA-256, CRC32 and **provenance** (a retail dump, or a reconstruction with a warning),
  the entries it refuses (the NTSC image), the structural pre-filter and the country-code table.
- The image never enters the tree. Keep the owner's originals in a scratch cache outside the checkout, and
  a trimmed copy beside them rather than editing his file in place.
- A verifier applies the rules in the order the ADR states them, and each refusal is a sentence for the
  console, never an exception:

  | rule | check | refusal |
  |---|---|---|
  | size | 262 144, or 262 145 | "every TOS 1.62 image is 262 144 (or 262 145 with one trailing 0xFF)" |
  | trim | last byte is `0xFF` → strip it, print the note | a 262 145-byte file that does not end in `0xFF` |
  | header | first four bytes `60 2E 01 62` | names the bytes it found |
  | country | byte at `$1D` is not 0 | "NTSC — this machine is PAL" |
  | hash | equals an accepted entry's SHA-256 | "not on the accept-list" with the hash it computed |

- The hash is the contract: a structurally perfect image nobody can vouch for is refused, and the row
  that grades this must match the *sentence* — an argument typo also exits non-zero.
- A row whose input is user-supplied cannot be mandatory in the tree's gate: wire it as a conditional row
  (an environment variable names the directory, a documented `ok skipped` otherwise).

## Addresses without a `.sym`

The rows need a handful of addresses and the OS ships no symbol file; the vendor's maps are as encumbered
as the ROM. The route that works:

1. Clone the pinned source tree read-only into scratch at its pinned commit (never into the repository).
2. Grep its own linker map, `glue/tos162<lang>.map`, for the symbols the rows ask for — the map's
   spelling, one line each.
3. Store them as facts in the tree keyed by the image's SHA-256, with the map and the commit in the file's
   own header. Keying by hash is what stops an anchor set drifting from the image whose boot it describes.

The symbols, and what each one grades:

| anchor | what it is | what it witnesses |
|---|---|---|
| desktop text (`_deskmain`) | the desktop application's main loop | "the desktop is seen" — the same rule the EmuTOS rows use for their own desktop-start symbol, with a ±0x20000 window |
| desktop paint (`_evnt_multi`) | the AES's event wait | the paint is finished and the app waits on the keyboard — the settle window counts from here, exactly as for EmuTOS |
| IKBD ring (`ikbdiorec`) | buf/size/head/tail | a typed character reached the machine (the ring is *not* at the EmuTOS address) |
| AES application id (`_gl_apid`) | the id the AES gives a *client* | 0 on TOS by construction — see the clause swap below |
| vbl slots (`_nvbls`) | the queue's slot count (8) | reported, never a frame counter |
| desktop object tree (`_thedesk`) | the pointer the desktop builds | the desktop application is really running — the TOS substitute for the application id |
| newdesk (`_gl_newdesk`) | the AES's newdesk block | a second corroboration of the same state |

Sysvars are ABI and identical in both systems: `_frclock $466`, `_vbclock $462`, `_hz_200 $4BA`,
`_drvbits $4C2`. Anything the ROM keeps in its own BSS is not.

## G6's application clause, on a system that has no client application

| | EmuTOS | TOS 1.62 |
|---|---|---|
| application id | `_gl_apid` non-zero — the AES handed the *client* it started an id | 0 by construction: the desktop **is** the AES's own application inside the ROM |
| witness it is running | the same id | `_thedesk` non-zero — the desktop's own object tree |

Print which clause the row used. A row that silently swaps witnesses reads as the other system's.

## What a second OS finds that the first one cannot

A compatible replacement does not exercise the corners a shipped BIOS does. Two rules worth carrying:

- **A write-read-compare loop in shipped firmware is evidence about the silicon.** A BIOS that writes a
timer's data register, reads it back and spins while the two differ is telling you the hardware answers
  the value it was given. A model that answers "the counter as the last bus cycle captured it" is right
  for a *running* timer and wrong for a **stopped** one: with no prescaler there is no roll-over to
  re-load the register at, so the write reaches the counter at once. The condition is the timer's own
  control byte (a control byte of zero for the two simple timers; the three prescaler bits for the two
  that share one), which is also how the reference emulators gate their data-register write handlers.
- **`clr.w <device>` is a read.** See the boot skill's §5.11: a "holes fault" rule must exempt an access
  whose own bytes lie inside a register's span, or an OS that clears a word in the window bus-errors
  before its desktop.

Both defects present the same way at the instrument: no desktop, an exception storm, `HALT` at a low PC
with garbage sysvars, and a fault count in the hundreds. Read the first faulting access — address, size,
PC — and resolve the PC through the map before touching anything else.

## Grading the verdict

The script's rows, in the order that keeps the two systems comparable:

1. identity of each image (language, provenance, the trim note printed);
2. one boot per language to the blessed pair — desktop frame, paint frame, digest, stream, and the rate /
   clock rows green;
3. determinism: the same boot twice, and once with the host's scheduling perturbed;
4. the refusal rows, each matching its sentence;
5. a re-run of the *first* system's blessed boot in the same script, so a machine change the second OS
   wants and the first does not survive is caught in one run.

What this rung still cannot grade, and should say so by name rather than borrow: a **typed** boot on the
second OS needs *that* image's own character→position tables, so a `--type` flag must refuse rather than
measure the first system's table; and a mono tube reads red on the rate rows for either system because the
catalogue is the colour machine's.
