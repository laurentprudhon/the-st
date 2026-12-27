# 0017 — How the host becomes the machine: characters, counts, and the switches it turns

- **Status**: accepted (owner, 2026-12-01) — every ruling below is quoted from the ticket.
- **Ticket**: #106 "docs(book): Part 1 — the manual" — the host-input decision that 1.5 needs before it can
  describe the emulator's keyboard, pointer and pad.
- **Amends**: `book/part-1/1.5-the-emulator-from-where-you-sit.md` §§2–3 in place, the note under its status box,
  and the audit row that called the keyboard table `ours`; `docs/adr/0010` §3's sentence on the layout table; and
  ticket #25's deliverable (see §6).
- **Feeds**: #21 (the IKBD link and the input path), #25 (the per-image layout table), #12 (the host layer), and
  the disk tickets only by reference.

## 1. The rulings, verbatim

> priority to the user experience : we must define a correspondance between host chars / digit / special keys with
> the atari ste char / digits / special keys once once and for all. then we must ensure that this logical (not
> positional) mapping stays constant, whatever the host OS culture/manguage is, and whatever the tos/emutos
> language image is used. it means the tos/emutos language must be read by the emulator before the boot to
> configure the mapping correctly.

On the five questions put with it, the owner ruled **(a)** on each — one count per emulated pixel with a
fractional accumulator (§3.4), F11/F12/PageUp/PageDown for the keys a PC lacks (§3.5), no key chord belonging to
the emulator (§3.6), and the pad's socket chosen per session, defaulting to the second (§3.7) — and added:

> in case of [the emulator's own controls and the pad's socket], i will build a visual selector, not a complex
> menu system

So the record fixes **the actions and their consequences** and leaves the selector's presentation to the host's
own work; nothing here says "menu", "dialog" or "toolbar".

## 2. Context

**The machine sends positions, and the image prints characters.** The IKBD's make and break codes name matrix
positions: 94 keys in a 120-cell table, a make byte plain and a break byte OR `$80`
(`research/ikbd-implementation.md` §5.1, §6.1, §6.4). What a position *prints* is the operating system's
business, and each image carries its own table for it: EmuTOS ships one per language, `keytbl_<lang>_norm[]` and
`keytbl_<lang>_shift[]`, 128 entries indexed by scancode — `roms/emutos-1.4/src/bios/keyb_fr.h` is the French
pair, and its index 16 holds `'a'` where a UK table holds `'q'`. TOS 1.62 does the same with its own tables inside
the accepted images.

**Which table an image uses is in its header.** The OS header's `os_conf` word at `$1C` carries the PAL flag in bit
0 and the country code in the rest (`os_conf >> 1`), read by the image itself at boot
(`roms/emutos-1.4/src/bios/country.c`, `roms/emutos-1.4/src/include/biosdefs.h`, and the codes in
`ctrycodes.h`). The value `$FF` (`OS_CONF_MULTILANG`) means the image carries no country and takes its language
and layout from the NVRAM instead — a machine store, so a value the emulator supplies.

**The host is the other side, and it produces characters.** A PC keyboard is a set of legends over a national
layout; the platform's text input already resolves them, Accent and AltGr composition included. What a
*positional* mapping sends therefore depends on the host's culture and on the image's — the two independent
variables the ruling names — and the reader sees the image's layout rather than what they typed: a French host on
a UK image types `q` where the cap says `a`.

**A positional mapping is what the first draft of 1.5 described, and it is what the oracle does.** Hatari maps
*symbols* to scancodes with a default arm and a per-country arm (`hatari/src/sdl/keymap.c:274` onward is one arm
per layout), which is character mapping with the host's layout assumed rather than read. The ruling makes that
shape ours — with the image, not the host, deciding the right-hand column, which is the difference.

## 3. Decision

### 3.1 One correspondence, fixed once

The emulator holds **one table whose left column is the character the user typed** — a letter, a digit, a
punctuation mark, or a key that carries a character in the machine's own set (Return, Tab, Backspace, Escape,
Delete, the keypad's digits, `.`, `(`, `)`, `/`, `*`, `+`, `-`, Return) — and whose right column is the key that
types it. The table is not per host layout and not per key: it is per **character**, and it is written once.

Three policies cover everything the table cannot hold, and they are decided here so that no later session has to
invent them:

| the case | the policy | why |
|---|---|---|
| the host produces a character the machine's set has | identity — the character is the character | the two sets agree on ASCII, and the national block is the image's own |
| the host produces a typographic variant the machine has no glyph for — the curly quotes, the en and em dashes, the ellipsis, the non-breaking space | fall back to the ASCII equivalent (`'` `"` `-` `-` `...` ` `) | the machine's set is 8-bit and predates them; a signed quotation mark would otherwise be an untypeable key |
| the host produces something with no equivalent at all — a glyph outside the machine's set, or a control character the image has no key for | **position fallback** — the keystroke is sent as the host key's own position | a key that does nothing is the one failure a reader cannot diagnose; a wrong-but-visible character is the image's answer, which §4's invariant permits |

The **block** is part of the key: a `1` from the host's keypad and a `1` from the main row are the same character
and different keys, on both machines. The table therefore carries the block, and the host's physical key decides
which row is consulted; when the intended block has no row for that character the main block's row answers, and
the position is the last resort.

### 3.2 The image is read before the machine boots

The mapping is configured from the image, once, before the processor's first fetch:

1. **Read `os_conf` at `$1C`.** Bit 0 is the PAL flag (always set, on this single machine); `os_conf >> 1` is the
   country code of `ctrycodes.h`. That is the image's own statement of its language.
2. **`$FF` means the image defers to the NVRAM.** The emulator then sets the NVRAM's language from the same rule
   ADR 0010 applies to image choice — the host's UI language, English (UK) when it has no counterpart — and the
   machine boots with that, so the image's table and the image's message strings agree.
3. **The image's identity corrects a header that disagrees with its table.** Two images in the accept-list are
   known to declare one language and carry another (the `no`/`se` pair ticket #25 names); the identity comes from
   the hash accept-list of ADR 0010 (`roms/tos-hashes.json`), so the correction is data, not a guess.
4. **Unknown image, unknown country, or a code with no table shipped**: the default is English (UK), and the
   mismatch is **flagged** where the loader already flags a container's mismatch — not silently guessed.

What is loaded is the table #25 compiles: for every scancode and for the states that image's own decoder
distinguishes, the character that image prints. The decoder's state is the image's, not ours, and it is more than
shift — the BIOS reads a `shifty` word with Shift, Caps, Alt and Ctrl in it and picks a table by it
(`roms/emutos-1.4/src/bios/ikbd.c:580-680`). Concretely, an image carries **three 128-byte tables** — unshifted,
shifted and Caps — plus an **Alt override list** of (scancode, character) pairs for the extra characters Alt adds,
and **dead-key lists** for the accents whose composition is the image's own
(`roms/emutos-1.4/src/bios/keyb_fr.h` is the French one: `keytbl_fr_norm`, `_shft`, `_caps`, `_altnorm`,
`_altshft`, `_altcaps`, `_dead0`, `_dead1`). For EmuTOS this is in the tree, seventeen languages of it; for the
accepted TOS 1.62 images it is the equivalent transcribed from the image's own tables, and #25 carries both with
their witnesses.

**The Caps column is read, and never used to type.** It is what the machine prints when its *own* Caps key has
latched — a machine state the emulator neither reads nor compensates for — so the resolver takes the unshifted entry
first, the shifted one second, and leaves the Caps column where it belongs: inside the image, deciding what a
position prints while the latch is on (`roms/emutos-1.4/src/bios/ikbd.c:849-851` is the key that sets it). A reader
who latches Caps on the machine therefore gets capitals, and a reader who latches it on the host gets the character
their own keyboard produces; neither is a special case.

**Ruling — owner, 2026-12-01, given on the plan for #25.** Two facts came out of reading the images, and both
widen this section rather than change it:

- **The character set is part of what is read, not a constant.** The codes above `$7F` in a table are the image's
  own: eleven of the sixteen supported EmuTOS images print the ST's set, four (Czech, Hungarian, Polish,
  Romanian) print ISO 8859-2, and Turkish prints ISO 8859-9. So the join is the typed character → a code in the
  image's set → a key position, and the middle step is a table of its own. #25 ships it
  (`research/keyboard-layouts.md`).
- **A non-Latin image is not supported, and it takes step 4's path.** The Greek and Russian images carry their
  national letters in a second full table reached by the image's own key toggle, which starts off; the project
  supports the Latin layouts only (the owner's ruling of 2026-12-01), so such an image is an image "with no table
  shipped" for this section's purposes. The emulator boots the default language and flags the mismatch, and
  ADR 0010's selection passes over the image for the same reason.

### 3.3 A keystroke's path

1. The host resolves the physical key into a **character**, by its own layout, with its own dead-key and AltGr
   composition. The emulator never reads the host's layout and never asks which one it is: the character arrives
   with the event, so there is nothing to read. That is what makes the mapping constant across host cultures.
2. The character is looked up in the image's table (block first, main block second) and becomes a **scancode plus
   the shift state that entry requires** — the unshifted entry preferred, the shifted one when that is where the
   image prints it, and the Alt list only if the character exists nowhere else and the chord carries an Alt.
3. **Shift is derived for a keystroke that carries a character** — sent or released to match the entry, and
   restored afterwards if it differed from what the user holds — because Shift is what decides which half of the
   layout prints, and the character already includes the user's own Shift. **For a keystroke that carries no
   character** (arrows, the F-keys, Insert, Clr Home, Delete, Help, Undo, the modifiers themselves) the key goes
   by **position** and Shift passes through untouched, so a program that reads Shift as a modifier sees what the
   user holds.
4. **Ctrl and Alt are passed through and make nothing positional by themselves.** They change no character on
   either machine — the machine's Ctrl and Alt are modifiers a program reads — so a chord that produces no
   character falls to the position rule by policy, and an AltGr combination that produces one is typed. The image
   keeps its own say: its Alt layer adds characters, and its own rule zeroes the character for letters under Alt
   (`roms/emutos-1.4/src/bios/ikbd.c:638-664`), so what an Alt chord finally prints is the machine's decision when
   the mapping only sent the position. On a host whose layout matches the image's (which ADR 0010 arranges from the
   host's language) the positions coincide with what a program expects anyway.
5. **No entry, no key**: the position of the host key is sent, per §3.1's third policy.

Two rules travel with the path and are not new: **the machine's own repeat is the machine's** — TOS waits about
300 ms and repeats every 40 ms, so the host's auto-repeat is suppressed and only press and release cross
(`research/ikbd-implementation.md` §6.5) — and **the host keeps no key state but its own**: on losing focus it
sends the break for every key it has sent a make for, so nothing sticks.

The host's **Caps Lock is not read**. The machine has its own Caps key, sent by position like any other, and the
character the user typed already reflects the host's state; a machine left with Caps latched will therefore
capitalise, as the machine does. The host's Shift, Ctrl and Alt are keys with their own scancodes and are sent as
such.

### 3.4 The pointer becomes counts

The ST's mouse reports **relative counts** — about 200 to the inch, tracking to 10 inches a second, in three-byte
records carrying up to ±127 an axis, accumulated while the link is busy (at most 260 records a second)
(`research/ikbd-implementation.md` §5.2, §7.4;
`atari-st-hardware/pins/06-db9-mouse-joystick-port.md`). The host gives motion in window pixels, and the window
shows the ST's screen at a scale. So:

> **One count per emulated pixel of displayed motion**: `counts += Δhost / scale`, with the remainder carried in a
> fractional accumulator.

At ×1, ×2 and ×4 the pointer keeps the speed the host's pointer has on screen, and the desktop's own speed setting
stays the thing that decides pointer speed on the machine — the emulator adds no sensitivity control, because a
number nobody can verify against hardware is a fabricated precision. The accumulator is not optional: at ×4 a
quarter count is the normal case, and rounding it away makes slow motion disappear.

> **Amended — 2026-12-10 ([#12](https://github.com/laurentprudhon/the-st/issues/12), ADR 0020).** The *scale* is
> no longer one number. The screen's aspect is fixed before the zoom (`design/host-layer.md` §5), so a **low-res**
> emulated pixel is 2Z × 2Z host pixels (one scale, 2Z), a **medium-res** one is **Z × 2Z** — its own 0.46 : 1
> cell, faithfully — and the **mono** picture is Z × Z. The formula and its fraction are unchanged; only `scale`
> becomes a pair where the mode's own pixel is not square.

> **Amended — 2026-12-27 ([#634](https://github.com/laurentprudhon/the-st/issues/634)), against the Display
> rectangle #603 made the display size.** The pairs above were the 840 × 284 raster's; a count's size on the face
> is now the Display rectangle's cells over the picture's own pixels (`design/beam-raster.md` §6.6): at Z 1 low
> res **2 × 2.4215** host pixels, medium **1 × 2.4215** (both the colour tube's 640 × 484.3 cells over 320 × 200
> and 640 × 200), mono **1 × 1.108** (the SM124's 640 × 443.2 over 640 × 400); at zoom Z each axis times Z. The
> decision — a pair per mode and axis, the fraction carried — is unchanged; `design/host-layer.md` §5 and
> `PointerScale.Of(mode, monitor, zoom)` carry it.

The rest of the pointer, decided in the same ruling:

- Left becomes the ST's left button and right its right; the wheel and a middle button produce nothing, since the
  ST has neither.
- The host's Y grows downward and the ST's default origin is at the top (`$10`'s default sense), so ΔY is negated
  on the way in; a program that inverts the sense with `$0F` changes the machine's side, not the emulator's.

  > **Correction — 2026-12-02 (#147), against the guide it cites.** "Negated on the way in" is inverted.
  > With `$10` the guide says "this causes mouse motion **toward the user to be positive**" (`IKBD Atari
  > Corp.txt:367-370`), and the host's `dy` is positive toward the user, so the default reports it
  > **unchanged**; `$0F` is the negation. Hatari agrees by construction: `Mouse.YAxis = 1 /* Y origin at
  > top */` and `ByteRelY * YAxis` with `DeltaY` set from SDL's downward-positive motion (`ikbd.c:568`,
  > `:1208`, `:1415`). `design/input-path.md` §5.2 already has it right ("up the screen negative with the
  > default Y origin at the top"); `check-controllers` row 16 measures both senses.
- **The pointer is captured while the machine has it** — relative motion needs it, and a pointer that stops at
  the window edge is a machine whose mouse has run out of desk. It is released when the window loses focus and
  from the host's own control (§3.6); no key is taken for the purpose.

### 3.5 The keys the machine has and the PC does not

Four keys have no PC counterpart, and one protocol byte has none either. The table below is the whole of it; every
other key is §3.1's table or §3.3's position rule.

| the ST key | its scancode | the host key | why that one |
|---|---|---|---|
| Help | `$62` | **F11**, and `PrintScreen` as an alias | F11 is top-right where Help is, and it is the oracle's own choice (`hatari/src/sdl/keymap.c:240`) |
| Undo | `$61` | **F12**, and `End` as an alias | beside Help, same reason (`hatari/src/sdl/keymap.c:241`) |
| keypad `(` | `$63` | **PageUp** | a PC keypad has no `(` (`hatari/src/sdl/keymap.c:227`) |
| keypad `)` | `$64` | **PageDown** | likewise (`hatari/src/sdl/keymap.c:228`) |
| keypad `=` | — the ST has no such key | the host's keypad `=` sends nothing | it is the host's key, not the machine's |

The host's Windows, Menu, Pause and ScrollLock keys carry no character and have no position on the machine: they
send nothing, and the press is not passed on. The ST's own keypad `/`, `*`, `+`, `-`, `.`, digits and Return keep
their own scancodes, which is why §3.1's table carries the block.

### 3.6 The emulator's own controls

> **The machine sees every key the host delivers.** The emulator takes **no key chord**, and therefore no
> combination a program could have used. Its own actions are host controls, presented visually — the selector is
> the owner's, and this record only fixes what the actions are and what each does:

| action | what it does |
|---|---|
| **Reset** | asserts the machine's reset input at an instant; the machine's own reset sequence runs from there (register row M9). It is not a keystroke and not a three-key gesture: the reset switch (`S100`) is host input (`design/partition-audit.md`) |
| **Mount / eject a disk** | hands the drive an image or takes it away, per §3 of the disk rulings (`design/disk-path.md` §1, `design/disk-drive-model.md` §5.3) |
| **The pad's socket** | §3.7 |

The window's own size, fullscreen and closing the program are the host's business and reach no machine input. On
a platform that does deliver Ctrl+Alt+Del to a window, those three keys go through to the machine like any other,
and the machine's own gesture happens rather than a shortcut impersonating it; Windows does not deliver it, which
is why the action exists at all.

### 3.7 The pad's socket

The machine has two DB9 ports, and `pins/06` records port 0 as "mouse (or joystick)" and port 1 as "joystick":
software decides which one it polls, and no rule can know in advance. So **the pad is plugged into whichever socket
the user chooses** — the same act as reaching behind the machine, offered as a control with two positions and
defaulting to the **second port**, which is what 1.5 says today.

What crosses, whichever socket it is in: the d-pad or stick's four directions become the port's four switch
lines, and the first button becomes fire. A second button is the port's second fire line; the rest do nothing. An
analogue stick is read as directions at a threshold, because the port is a set of switches and not a pair of axes.
Paddles and the light pen remain the STE's analogue extension of those pins with no host device: a paddle game has
no paddle, and the pen has nothing to point with.

The socket is **session state, not configuration**: the machine is still one machine, and switching a socket is
plugging, not selecting a model.

> **Amended — 2026-12-10 ([#12](https://github.com/laurentprudhon/the-st/issues/12), ADR 0020).** Until now the
> **mouse was implicitly always plugged** and only the joystick had a socket. The owner's V1 command bar makes the
> ports explicit: **port 0 is the mouse or one joystick; port 1 is nothing or one joystick.** So the mouse is a
> *device* — it can be displaced by a joystick, and §3.4's capture and counts apply only while it is plugged.
> "Nothing" is a position of both selectors, and an empty port is what its registers already answer.

> **Correction — 2026-12-01** (owner's instruction, after #21's resolution): *"we emulate the keyboard,
> mouse and joysticks, but not pads and pen"*. The paragraph above let a **pad** cross — a d-pad, a second fire
> button, and an analogue stick read as directions. None of that is in v1. What crosses is a **joystick**: its
> four directions and **its first fire button**, which the keyboard controller reports as `$FE`/`$FF` records.
> A joypad's second button (`$FF9200`'s bits) and an analogue pad or paddle (`$FF9211`–`$FF9217`) are **not
> emulated** — those registers decode and answer the idle state of an empty port, and no host control produces
> them (owner's instruction of 2026-12-01; `design/input-path.md` §8). The socket paragraph stands unchanged:
> the *joystick* is plugged into whichever port the user chooses, defaulting to the second. The paddle-and-pen
> sentence stands too, and is now one sentence with the pad. `book/part-1/1.5` §3's pad paragraph follows at
> the next book pass.

> **Two pads, two sockets — 2026-12-13 ([#311](https://github.com/laurentprudhon/the-st/issues/311)).** The
> sentence above ("port 0 is the mouse or one joystick; port 1 is nothing or one joystick") stands, and the
> *one* does not: the IKBD reads a stick on each port and reports them with two headers, so **each socket holds
> a joystick of its own** and no selection unplugs its neighbour. The chip grew the missing half — `Stick(port,
> …)`, `$FE`'s record, port 0's four switch lines on DR4's low nibble (the pins the mouse's pairs ride), its
> trigger on DR2's bit 1, its level in `$16`'s first data byte and `$17`'s high nibble. A device is still one
> device: two sockets cannot hold the same pad, which the page's lists draw (`ui/main.js`, `drawPort`). The
> boot's pair did not move (a disk-less, pad-less boot never reads those lines), which is the evidence the two
> paths are the machine's and not a second machine.

## 4. Invariants

1. **A keystroke that carries a character is typed; one that does not is sent by position.** There is no third
   case, and the character is the user's, always.
2. **The emulator reads the image and never the host's layout**, and it reads the image before the machine's first
   instruction, so the mapping cannot change under a running program.
3. **No key chord belongs to the emulator.** Every chord is the machine's.
4. **One count per emulated pixel**, with the remainder carried.
5. **The host offers events; the machine owns instants.** Nothing here schedules an instant of the host's
   choosing (`research/archive/ste-hardware-overview.md` §10.3 rule 7; ADR 0007).

## 5. Consequences

- **The reader types what they type.** A French host on a UK image gets `a` from the `a` key, `é` from `é`, and
  `$` from `$`; what changes is which ST key carries it. The mis-typing that a positional mapping produced
  disappears, and with it the chapter's excuse about "the ST's own layout of `\` and `#`".
- **A program that tells the user "press the key marked `\` on a UK keyboard" is now wrong about the reader's
  keys** — the reader's key is right, the machine's key is what the image says, and a printed diagram of the ST's
  keyboard no longer matches the host keyboard above it. That is the price of the ruling, and it is the price the
  ruling chose.
- **Ctrl and Alt chords are positional**, because a chord carries no character. With the host's layout and the
  image's matched — the normal case, since ADR 0010 selects the image from the host's language — the positions are
  the ones the program expects; the exception is a host whose layout differs from the image's, where `Ctrl`+`A` is
  whatever sits where the image's `A` is not.
- **A dead key is composed by the host**, so the machine receives the finished character and never sees the accent-key
  stroke — even though the image carries its own composition lists (`keytbl_fr_dead[]`, two of them for French). A
  program that composes its own accents (a word processor with its own dead-key handling) therefore gets the letter,
  not the composition; the machine's own dead keys are unreachable through the host.
- **The machine's character set bounds the correspondence.** A character outside the image's set cannot be typed
  and falls back to the host key's position, and the ASCII fallback list is the only place the emulator edits what
  the user typed.
- **The input path gains a table it did not have.** #21's build consumes it; #25's transcription becomes a
  prerequisite for typing at all, not a nicety; the mapping lives in the Emulator (ADR 0016), because it is a host
  concern in front of a machine that only ever sees scancodes.
- **Nothing in the Machine changes.** It receives make and break bytes and knows nothing about characters, which
  is what keeps the machine's determinism independent of the host's keyboard.

## 6. The ticket corrections this record carries

| where | what changes | date |
|---|---|---|
| `docs/adr/0010` §3 | its sentence that the layout table exists "so host keystrokes reach the IKBD as the right scancodes" now dates: the mapping is by character, and the table is the image's, read before boot | 2026-12-01 |
| ticket #25 | its deliverable is **the per-image table** — for every scancode and each state the image's decoder uses (unshifted, shifted, Caps), the character the image prints, plus the image's Alt list and its dead-key lists, with the image's identity and the country byte it was read from — not a rule that turns a host key into a scancode | 2026-12-01 |
| `book/part-1/1.5` §§2–3 | rewritten to this record; the audit row that called the keyboard table `ours` becomes `found` | 2026-12-01 |
| `book/part-1/1.5` §2 | one sentence: a Greek or Russian image is flagged and runs the default language, because the project supports the Latin layouts | 2026-12-01 |

## 7. What this does not decide

- **The far side of the boundary**: the IKBD's ring and drop rules, the link's byte timing, the ACIA's one-byte
  buffer and overrun, and the command sink — #21 owns all of it, and this record only says what crosses.
- **The selector's presentation** — the owner builds it; nothing here fixes a menu, a dialog or a toolbar.
- **The layout tables' contents** — #25's data, with its witnesses.
- **The window's scale, the framebuffer path and the audio device** — #12, ADR 0012.
- **The image formats and the write path** — ruled already (`design/disk-path.md` §1, `design/disk-loader.md` §2,
  `design/disk-drive-model.md` §5.3); 1.5 restates them for the reader and this record adds nothing.
- **The NVRAM's other bytes** — its language is the only one the mapping reads.

## 8. What would reopen this

| falsifier | what it reopens |
|---|---|
| an accepted image whose layout cannot be described by its three columns and its Alt list — a key that prints a different character under a state the decoder has and the table does not | §3.2's table gains that state, and the loader reads it too |
| a title in the validation ladder that needs a character the image reaches only through its Alt layer or a dead-key composition | §3.1 — the resolver must then drive Alt or the composition, and the "characters come from the host" rule needs the exception written into it |
| a host platform that cannot deliver composed text (no text input, key codes only) | §3.1's left column has to be fed from the host's layout after all, and §3.3's "never reads the host's layout" becomes false there |
| a user's Ctrl+Alt chord failing in a title because the host's layout and the image's differ | §3.3's step 4 — the chord may need the host's layout, read and not assumed |
