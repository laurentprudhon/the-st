# The keyboard layouts the images carry — one table per image

The data behind ADR 0017's character mapping: which layout each accepted image carries, the three
128-byte tables that hold it, the Alt layer and the dead-key lists that come with it, and the character
set that turns the user's character into the image's code. It feeds `book/part-1/1.5` §2 (the reader's
rule), #21 (the input path's build, which consumes the data) and #12 (the host layer, which produces the
characters). The generated blocks below are the output of `scripts/derive-keyboard-layouts.py`, and
`--check` fails when they drift from the tree [113].

**What this study is not.** It is not the mapping rule — that is ADR 0017 §3.1–§3.3, and nothing here
changes it. It is not the host's key map (ADR 0017 §3.5), not the IKBD link (#21) and not the window
(#12). It answers one question per image: *what does this image print for this key position, in each
state its own decoder distinguishes?*

## 1. The answer

<!-- layouts:counts:begin -->

- **29 image rows** — 16 shipped EmuTOS images and 13 accepted TOS 1.62 images — over **22 distinct layouts**, because a layout is its three 128-byte tables, its Alt layer and its dead lists together, so two images that carry the same bytes share one layout and still keep two rows below [113] [116].
- **17 distinct unshifted tables** among them: the machine's QWERTY is one table with several spellings, and two layouts can differ in their shifted column or their Alt layer while printing the same letters unshifted [113].
- **2 shipped images excluded** — etos256gr.img, etos256ru.img — both carrying a non-Latin layout, which is out of scope by the owner ruling of 2026-12-01; the emulator flags such an image and boots the default rather than typing it (ADR 0017 §3.2; [122]).

<!-- layouts:counts:end -->

Three things follow from the counts, and each is a design fact rather than a convenience:

- **The image decides the layout, and the layout is more than one array.** A layout is three 128-byte
  tables — unshifted, shifted, Caps — plus, in EmuTOS, an Alt layer in one of two shapes, plus, for two
  languages, the dead-key lists [113] [114].
- **The character set is the image's too.** The codes at and above `$80` are not ASCII, and four of the
  supported EmuTOS images print a different table of them (ISO 8859-2) from the eleven that print the
  ST's own set [113].
- **Every shipped image declares its own country.** The eighteen EmuTOS images each carry a country in their header and none of them defers to the NVRAM, so the read ADR 0017 §3.2 specifies always answers for the images the tree ships [113].
- **Two shipped images are out of scope by ruling.** The Greek and Russian images carry their national
  letters in a second full table reached by a key chord, and the project supports Latin layouts only
  (owner ruling, 2026-12-01); they are recorded as excluded and the emulator flags them.

## 2. The evidence, and what each layer can answer

| the layer | what it is | what it can answer | what it cannot |
|---|---|---|---|
| the shipped image | the bytes of an image in the tree | every table, at a byte offset, in the state the image prints it | why the layout is what it is |
| the image's source | `keyb_<lang>.h` for EmuTOS, `keytbl.c` for TOS 1.62 | the same tables in readable form, with the Alt and dead pointers named | that the built image carries them |
| the build's control file | EmuTOS's `localise.ctl` | which keyboard and which charset each country is built with | nothing about a TOS image |
| the accept-list | `roms/tos-hashes.json` | which TOS dumps the machine will boot, and their sha256 | what is inside one |
| the character set | Hatari's `mapAtariToUnicode[]`, ISO 8859-2 and 8859-9 | the character a code stands for | whether the code has a glyph in a given font |

The EmuTOS half is derived twice and compared: the tables are parsed from the source and then found in
the image, and a table the image does not carry is a failure, not a warning [113].
That is what makes an EmuTOS row a `measured` claim: the image is the witness, and the offset is in its
row [115].
The TOS half cannot be derived from the tree at all, because no TOS image is vendored, so each row
carries the accept-list's sha256 and the offset at which its tables sit in that image [116].
The offsets are found by the tables themselves: three 128-byte runs at a 128-byte stride whose first
element is zero, whose Escape, Backspace, Tab, Space and Delete positions hold their codes, and whose Caps
column is the unshifted one with the letters upcased — exactly one place in each image answers [116].
The character set's three tables come from three places: Hatari's own code-to-character array for the ST
set, and the published ISO 8859-2 and 8859-9 mappings for the other two [115] [117] [118].
The session that built this table had the thirteen accepted images to hand — fetched from the
reconstruction's own release tree and from two public mirrors — and every hash was checked against the
accept-list before a byte was read [116] [119] [120].
Their tables were cross-checked against `tos1x`'s eleven country blocks at the pinned commit [116], and
twelve of the thirteen agree byte for byte.

## 3. What a layout is, in each family

**EmuTOS.** The decoder is not a shift key: the BIOS reads a `shifty` word carrying Shift, Caps, Alt and
Ctrl and picks a table by it [65].
The three tables are direct lookups by key position, each exactly 128 entries [113].
Return, Escape, Backspace, Tab and Undo are read from the unshifted column whatever the modifiers hold, which is the one place the decoder overrides its own table choice [65].
The Alt layer is the part that differs by language: fifteen languages carry it as a list of
(scancode, character) pairs, and two — Greek and Russian, both excluded here — carry a second full
128-entry table instead, selected by a `features` bit and a hot-switch chord [122] [114].
The Caps column is stored in every image and is what the machine prints while its own Caps key is latched [113].
Dead keys are EmuTOS's own extension: a character code in the range `DEADMIN`–`DEADMAX` starts a
composition whose list belongs to the language, and two languages carry such lists — French with two, and
Greek with two [114] [113].
The build chooses the keyboard and the charset per country in its own control file, so a French and a
Canadian image can share the Spanish table and neither shares the Czech one [113].
That file is also where the charset is settled, which is why a Czech image is read as ISO 8859-2 and a
German one as the ST set without any inference from the language's name [113].

**TOS 1.62.** The same three arrays exist, one block per country, eleven blocks in the reconstruction's
source [116].
The decoder switches the table it reads between them with the state its own keyboard driver keeps, and
there is no Alt layer and no per-image dead-key list anywhere in the block [121] [116].
One pointer names the column the driver reads, which is why the image needs no Alt list to reach its
letters: the layout is chosen by the state, not by a modifier [121].
That asymmetry is a fact about the machine, not a gap in the record: an accent a French EmuTOS image can
compose is a key position on a French TOS image, and a character that exists only in an EmuTOS Alt pair
has no key on the TOS image at all.
A table that ignored the asymmetry would make the two families look like one machine with two
arrangements, which they are not.

**What both families agree on.** The unshifted and shifted columns of the machine's QWERTY are the same
bytes in both operating systems, and so are Dutch's and the United Kingdom's, which is why 26 tables come
down to 17 distinct ones [116] [113].
The national layouts are not shared: French, German, Italian, Spanish and the Swiss pair differ between
the families [116] [113].

## 4. The images, one row each

<!-- layouts:images:begin -->

| image | family | country `$1D` | charset | Alt layer | dead lists | witness |
|---|---|---|---|---|---|---|
| `etos256ca.img` | emutos | 54 | `st` | pairs | — | `norm@0x3f4c shift@0x3fcc caps@0x404c` |
| `etos256cz.img` | emutos | 15 | `l2` | — | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256de.img` | emutos | 1 | `st` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256es.img` | emutos | 4 | `st` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256fi.img` | emutos | 10 | `st` | pairs | — | `norm@0x3f54 shift@0x3fd4 caps@0x4054` |
| `etos256fr.img` | emutos | 2 | `st` | pairs | 2 lists | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256hu.img` | emutos | 16 | `l2` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256it.img` | emutos | 5 | `st` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256nl.img` | emutos | 14 | `st` | — | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256no.img` | emutos | 11 | `st` | pairs | — | `norm@0x3f4c shift@0x3fcc caps@0x404c` |
| `etos256pl.img` | emutos | 17 | `l2` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256ro.img` | emutos | 24 | `l2` | — | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256se.img` | emutos | 6 | `st` | pairs | — | `norm@0x3f4c shift@0x3fcc caps@0x404c` |
| `etos256sg.img` | emutos | 8 | `st` | pairs | — | `norm@0x3f50 shift@0x3fd0 caps@0x4050` |
| `etos256tr.img` | emutos | 9 | `tr` | pairs | — | `norm@0x3f4c shift@0x3fcc caps@0x404c` |
| `etos256uk.img` | emutos | 3 | `st` | — | — | `norm@0x3f4c shift@0x3fcc caps@0x404c` |
| `1.62-cz` | tos | 15 | `st` | — | — | `norm@0x2a334` |
| `1.62-de` | tos | 1 | `st` | — | — | `norm@0x2a334` |
| `1.62-es` | tos | 4 | `st` | — | — | `norm@0x2a360` |
| `1.62-fr` | tos | 2 | `st` | — | — | `norm@0x2a352` |
| `1.62-fr-trimmed` | tos | 2 | `st` | — | — | `norm@0x2a352` |
| `1.62-it` | tos | 5 | `st` | — | — | `norm@0x2a342` |
| `1.62-nl` | tos | 14 | `st` | — | — | `norm@0x2a302` |
| `1.62-se-rebuild` | tos | 6 | `st` | — | — | `norm@0x2a352` |
| `1.62-se-retail` | tos | 6 | `st` | — | — | `norm@0x2a352` |
| `1.62-sf` | tos | 7 | `st` | — | — | `norm@0x2a360` |
| `1.62-sg` | tos | 8 | `st` | — | — | `norm@0x2a360` |
| `1.62-uk-a` | tos | 3 | `st` | — | — | `norm@0x2a304` |
| `1.62-uk-b` | tos | 3 | `st` | — | — | `norm@0x2a304` |

<!-- layouts:images:end -->

The witness column is the image and the offset at which its unshifted table begins, and the shifted table
follows 128 bytes later with the Caps table 128 after that in every image of both families [113] [116].
A row's country is the byte the image itself declares, read from the `os_conf` word at `$1C`: its low bit
is the PAL flag and the rest is the country code of the machine's own list [113].
Two entries of the TOS accept-list are one image with a trailing byte and two are one image twice — a
retail dump and its own reconstruction — and the table is the same in each pair, which is what the
accept-list's provenance column says [116].

## 5. Which keys move, relative to the machine's QWERTY

The reference is the United Kingdom table, because it is the machine's QWERTY and the one both families
spell identically [116].
Every difference between two layouts here is a difference in the main block: the keypad's digits, its
`(`/`)` pair, its operators and Return keep the same positions in every layout of both families,
including the French and German ones [113] [116].
The counts below are computed from the bytes of the tables themselves, not read off a document [113].

<!-- layouts:diffs:begin -->

| the table | positions moved vs the UK table | the first six |
|---|---|---|
| emutos:ca, emutos:es | 8 | `1A`, `1B`, `27`, `28`, `29`, `2B` … |
| emutos:cz | 22 | `02`, `03`, `04`, `05`, `06`, `07` … |
| emutos:de | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| emutos:fi, emutos:se | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| emutos:fr | 25 | `02`, `03`, `04`, `05`, `06`, `07` … |
| emutos:hu | 13 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| emutos:it | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| emutos:nl, emutos:uk, tos:1.62-nl, tos:1.62-uk-a, tos:1.62-uk-b | 0 | — |
| emutos:no | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| emutos:pl | 2 | `2B`, `60` |
| emutos:ro | 6 | `1A`, `1B`, `27`, `28`, `2B`, `60` |
| emutos:sg | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| emutos:tr | 13 | `0C`, `0D`, `17`, `1A`, `1B`, `27` … |
| tos:1.62-cz | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| tos:1.62-de | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| tos:1.62-es | 8 | `1A`, `1B`, `27`, `28`, `29`, `2B` … |
| tos:1.62-fr, tos:1.62-fr-trimmed | 25 | `02`, `03`, `04`, `05`, `06`, `07` … |
| tos:1.62-it | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| tos:1.62-se-rebuild | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| tos:1.62-se-retail | 10 | `0C`, `0D`, `1A`, `1B`, `27`, `28` … |
| tos:1.62-sf | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |
| tos:1.62-sg | 12 | `0C`, `0D`, `15`, `1A`, `1B`, `27` … |

<!-- layouts:diffs:end -->

The reading is the one the machine gives: a French image puts `a` where a UK image puts `q`, and the
emulator types `a` from whichever key prints it in the image it booted — the rule ADR 0017 §3.3 states,
and the reason this table exists.

## 6. The character set: from the user's character to the image's code

<!-- layouts:charsets:begin -->

**`st`** — hatari/src/str.c (mapAtariToUnicode[])

| code | char | code | char | code | char | code | char |
|---|---|---|---|---|---|---|---|
| `80` | Ç | `A0` | á | `C0` | ĳ | `E0` | α |
| `81` | ü | `A1` | í | `C1` | Ĳ | `E1` | β |
| `82` | é | `A2` | ó | `C2` | א | `E2` | Γ |
| `83` | â | `A3` | ú | `C3` | ב | `E3` | π |
| `84` | ä | `A4` | ñ | `C4` | ג | `E4` | Σ |
| `85` | à | `A5` | Ñ | `C5` | ד | `E5` | σ |
| `86` | å | `A6` | ª | `C6` | ה | `E6` | µ |
| `87` | ç | `A7` | º | `C7` | ו | `E7` | τ |
| `88` | ê | `A8` | ¿ | `C8` | ז | `E8` | Φ |
| `89` | ë | `A9` | ⌐ | `C9` | ח | `E9` | Θ |
| `8A` | è | `AA` | ¬ | `CA` | ט | `EA` | Ω |
| `8B` | ï | `AB` | ½ | `CB` | י | `EB` | δ |
| `8C` | î | `AC` | ¼ | `CC` | כ | `EC` | ∮ |
| `8D` | ì | `AD` | ¡ | `CD` | ל | `ED` | φ |
| `8E` | Ä | `AE` | « | `CE` | מ | `EE` | ∈ |
| `8F` | Å | `AF` | » | `CF` | נ | `EF` | ∩ |
| `90` | É | `B0` | ã | `D0` | ס | `F0` | ≡ |
| `91` | æ | `B1` | õ | `D1` | ע | `F1` | ± |
| `92` | Æ | `B2` | Ø | `D2` | פ | `F2` | ≥ |
| `93` | ô | `B3` | ø | `D3` | צ | `F3` | ≤ |
| `94` | ö | `B4` | œ | `D4` | ק | `F4` | ⌠ |
| `95` | ò | `B5` | Œ | `D5` | ר | `F5` | ⌡ |
| `96` | û | `B6` | À | `D6` | ש | `F6` | ÷ |
| `97` | ù | `B7` | Ã | `D7` | ת | `F7` | ≈ |
| `98` | ÿ | `B8` | Õ | `D8` | ן | `F8` | ° |
| `99` | Ö | `B9` | ¨ | `D9` | ך | `F9` | ∙ |
| `9A` | Ü | `BA` | ´ | `DA` | ם | `FA` | · |
| `9B` | ¢ | `BB` | † | `DB` | ף | `FB` | √ |
| `9C` | £ | `BC` | ¶ | `DC` | ץ | `FC` | ⁿ |
| `9D` | ¥ | `BD` | © | `DD` | § | `FD` | ² |
| `9E` | ß | `BE` | ® | `DE` | ∧ | `FE` | ³ |
| `9F` | ƒ | `BF` | ™ | `DF` | ∞ | `FF` | ¯ |

**`l2`** — ISO 8859-2

| code | char | code | char | code | char | code | char |
|---|---|---|---|---|---|---|---|
| `A0` | U+00A0 | `B8` | ¸ | `D0` | Đ | `E8` | č |
| `A1` | Ą | `B9` | š | `D1` | Ń | `E9` | é |
| `A2` | ˘ | `BA` | ş | `D2` | Ň | `EA` | ę |
| `A3` | Ł | `BB` | ť | `D3` | Ó | `EB` | ë |
| `A4` | ¤ | `BC` | ź | `D4` | Ô | `EC` | ě |
| `A5` | Ľ | `BD` | ˝ | `D5` | Ő | `ED` | í |
| `A6` | Ś | `BE` | ž | `D6` | Ö | `EE` | î |
| `A7` | § | `BF` | ż | `D7` | × | `EF` | ď |
| `A8` | ¨ | `C0` | Ŕ | `D8` | Ř | `F0` | đ |
| `A9` | Š | `C1` | Á | `D9` | Ů | `F1` | ń |
| `AA` | Ş | `C2` | Â | `DA` | Ú | `F2` | ň |
| `AB` | Ť | `C3` | Ă | `DB` | Ű | `F3` | ó |
| `AC` | Ź | `C4` | Ä | `DC` | Ü | `F4` | ô |
| `AD` | U+00AD | `C5` | Ĺ | `DD` | Ý | `F5` | ő |
| `AE` | Ž | `C6` | Ć | `DE` | Ţ | `F6` | ö |
| `AF` | Ż | `C7` | Ç | `DF` | ß | `F7` | ÷ |
| `B0` | ° | `C8` | Č | `E0` | ŕ | `F8` | ř |
| `B1` | ą | `C9` | É | `E1` | á | `F9` | ů |
| `B2` | ˛ | `CA` | Ę | `E2` | â | `FA` | ú |
| `B3` | ł | `CB` | Ë | `E3` | ă | `FB` | ű |
| `B4` | ´ | `CC` | Ě | `E4` | ä | `FC` | ü |
| `B5` | ľ | `CD` | Í | `E5` | ĺ | `FD` | ý |
| `B6` | ś | `CE` | Î | `E6` | ć | `FE` | ţ |
| `B7` | ˇ | `CF` | Ď | `E7` | ç | `FF` | ˙ |

**`tr`** — ISO 8859-9

| code | char | code | char | code | char | code | char |
|---|---|---|---|---|---|---|---|
| `A0` | U+00A0 | `B8` | ¸ | `D0` | Ğ | `E8` | è |
| `A1` | ¡ | `B9` | ¹ | `D1` | Ñ | `E9` | é |
| `A2` | ¢ | `BA` | º | `D2` | Ò | `EA` | ê |
| `A3` | £ | `BB` | » | `D3` | Ó | `EB` | ë |
| `A4` | ¤ | `BC` | ¼ | `D4` | Ô | `EC` | ì |
| `A5` | ¥ | `BD` | ½ | `D5` | Õ | `ED` | í |
| `A6` | ¦ | `BE` | ¾ | `D6` | Ö | `EE` | î |
| `A7` | § | `BF` | ¿ | `D7` | × | `EF` | ï |
| `A8` | ¨ | `C0` | À | `D8` | Ø | `F0` | ğ |
| `A9` | © | `C1` | Á | `D9` | Ù | `F1` | ñ |
| `AA` | ª | `C2` | Â | `DA` | Ú | `F2` | ò |
| `AB` | « | `C3` | Ã | `DB` | Û | `F3` | ó |
| `AC` | ¬ | `C4` | Ä | `DC` | Ü | `F4` | ô |
| `AD` | U+00AD | `C5` | Å | `DD` | İ | `F5` | õ |
| `AE` | ® | `C6` | Æ | `DE` | Ş | `F6` | ö |
| `AF` | ¯ | `C7` | Ç | `DF` | ß | `F7` | ÷ |
| `B0` | ° | `C8` | È | `E0` | à | `F8` | ø |
| `B1` | ± | `C9` | É | `E1` | á | `F9` | ù |
| `B2` | ² | `CA` | Ê | `E2` | â | `FA` | ú |
| `B3` | ³ | `CB` | Ë | `E3` | ã | `FB` | û |
| `B4` | ´ | `CC` | Ì | `E4` | ä | `FC` | ü |
| `B5` | µ | `CD` | Í | `E5` | å | `FD` | ı |
| `B6` | ¶ | `CE` | Î | `E6` | æ | `FE` | ş |
| `B7` | · | `CF` | Ï | `E7` | ç | `FF` | ÿ |

<!-- layouts:charsets:end -->

The join has two steps and both are data: the user's character becomes a code in the image's set, and
the code plus its state becomes a key position [113].
Below `$80` the three sets agree with ASCII, so the ASCII half of every table is the identity [113].
Above `$7F` they do not: the ST set has `é` at `$82` and `ß` at `$9E`, ISO 8859-2 has `č` at `$E8` and
`ř` at `$F8`, and ISO 8859-9 has `ğ` at `$F0` and `ı` at `$FD` [115] [117] [118].
The ST set's table is Hatari's own, the only one in the vendored trees, and it is the reading a second
source would have to be compared against [115].
The Czech, Hungarian, Polish and Romanian images are the `l2` ones, and their tables use exactly the codes
ISO 8859-2 gives the letters they print, which is how the charset assignment was checked rather than
assumed [117] [113].
Turkish is Latin script and stays in scope, with ISO 8859-9's codes [118].
A character with no code in the image's set is not typeable through the table at all: it takes ADR 0017
§3.1's ASCII fallback or, failing that, the host key's position.

## 7. What the model needs

| the consumer | what it takes from here | what it must not do |
|---|---|---|
| #21, the input path's build | the per-image tables, the Alt layer, the charset of each image | invent a layout for an excluded image |
| #12, the host layer | the character a key event carries, and the ASCII fallback list | read the host's layout |
| `book/part-1/1.5` §2 | the fact that the image's layout decides, and that four keys have no host counterpart | print a table of positions |

The data file is `research/keyboard-layouts.json`; it carries the tables as hex, one entry per layout,
and every image row names its layout so a consumer never has to match bytes [113].
Its shape is versioned by a `schema` string, because #21 compiles against it and a silent reshape would
break the build rather than a document.

## 8. What is still unknown, and what is out of scope

- **The Greek and Russian images are excluded by ruling**, and the exclusion is recorded with its reason
  rather than left as a missing row; a session that reads only the table should not have to guess why two
  shipped images are absent (owner ruling, 2026-12-01).
- **`1.62-se-retail` and `1.62-se-rebuild` differ in six positions of the shifted column.** The
  reconstruction maps Shift with the keypad's `7 8 4 6 2 0` to the digits themselves and the retail dump
  maps them to nothing; both are carried as they are, because both images are accepted and each prints
  what it prints [116] [119].
- **The `1.62-cz` image prints no code above `$7F` in any state**, so its Czech letters are unreachable
  through the keyboard at all — the reconstruction has the QWERTZ arrangement and not the accented
  characters, and the image is carried as it is rather than completed by guesswork [116].

  > **Correction — 2026-12-02 (#148).** "Any state" is one code too strong: `shift[$04]` is `$DD`, the
  > section sign `§` in the ST's set, and it is the only code above `$7F` in the image's three columns
  > (`norm` and `caps` carry none). The sentence's point survives and is now the measured one: **no
  > accented letter has a position** — `é č ř š ž ý á í ú ů ě ť ď ň` all fall to the host key's position,
  > which `check-resolver`'s row 5 asserts letter by letter, and the one reachable high character
  > (`§` from Shift+`$04`) is printed beside the count.

- **The Alt lists are not all inside the charsets §6 draws** — and the four that are not are now *recorded*,
  not merely counted. The Turkish and Hungarian EmuTOS pair lists name `$80` (the euro, twice), `$93` and
  `$94` (the curly double quotes): C1 codes in ISO 8859-2/9, below the `$A0` those charsets start at, so a
  host euro or curly quote has no code in those images and takes ADR 0017 §3.1's position rule. **Decided
  2026-12-11 (#151):** the charsets keep their ISO extent — the codes the images' *three columns* use, which
  is the column every non-Alt lookup goes through — and the Alt pairs that fall outside it are carried in
  the file's `residue`, per layout, with the reason under the table. The generator derives them, so a
  charset that grew a code would drop its entry and `check-resolver`'s count row would fail on purpose.
  Whether `$80`, `$93` and `$94` print the euro and the quotes at all is the *build font's* fact and needs
  a boot, not a table; until one, the position rule is the answer.

  One further Alt pair names code `$00` on purpose (`0512adee7a42/$27`), which is a position the image's
  Alt layer prints nothing at, not a missing entry.

**The residue, as the file carries it** — generated from `research/keyboard-layouts.json`, so a charset that
grew one of these codes would drop its row here and fail `check-resolver`'s count on purpose:

<!-- layouts:residue:begin -->

| the layout | its charset | the Alt pair |
|---|---|---|
| `emutos:hu` | `l2` | `$16` → `$80` |
| `emutos:tr` | `tr` | `$12` → `$80` |
| `emutos:tr` | `tr` | `$2F` → `$93` |
| `emutos:tr` | `tr` | `$30` → `$94` |

Alt pairs whose target code the image's own charset does not name: the charsets carry $A0-$FF only ($80-$9F are C1 controls in ISO 8859-2/9), while EmuTOS's Turkish and Hungarian Alt lists write the euro and the two curly quotes at the cp1252 positions ($80, $93, $94). The glyph those codes print is the build font's, which no table here carries, so a host character with no code keeps ADR 0017 §3.1's position rule until a boot with the image settles what the desktop prints (#151).

<!-- layouts:residue:end -->

- **The TOS tables are read out of the images, not derived from a source in the tree.** A future session
  without the images can verify the accept-list hashes and the study's numbers, but not the bytes; that is
  why the offsets and the sha256 travel in the row, which is the rule the disk images already follow [116].
- **No image's layout is checked against hardware.** The witness is the shipped artefact, which is what a
  dump can prove; whether a particular machine printed a particular glyph from a particular key is the
  owner's eyes, and the register keeps that class of question, not this study [113].

## Sources

[65] https://github.com/emutos/emutos/blob/master/bios/ikbd.c — EmuTOS — `bios/ikbd.c` (the `shifty` word and the table it selects, the invariant keys read from the unshifted column, the Alt handling)
[113] https://github.com/emutos/emutos/blob/master/bios/keyb_fr.h — EmuTOS — `bios/keyb_*.h` (the three 128-byte tables per language; the pair-list Alt layer; the `keytbl` struct with `DUAL_KEYBOARD`; the dead lists)
[114] https://github.com/emutos/emutos/blob/master/bios/ikbd.h — EmuTOS — `bios/ikbd.h` (`DEADMIN`/`DEAD()`, the dead-key composition model, the `features` bit)
[115] https://github.com/hatari/hatari/blob/master/src/str.c — Hatari — `src/str.c` (`mapAtariToUnicode[128]`, the Atari ST character set)
[116] https://github.com/th-otto/tos1x/blob/master/bios/keytbl.c — th-otto/tos1x at `7c6680d` — `bios/keytbl.c` (the eleven country blocks, three 128-byte tables each)
[117] https://www.unicode.org/Public/MAPPINGS/ISO8859/8859-2.TXT — Unicode Consortium — ISO/IEC 8859-2 mapping
[118] https://www.unicode.org/Public/MAPPINGS/ISO8859/8859-9.TXT — Unicode Consortium — ISO/IEC 8859-9 mapping
[119] https://www.atariworld.org/download.php?id=104 — atariworld.org — the Swedish TOS 1.62 dump (sha256 `220fc9b3…`, in the accept-list)
[120] https://raw.githubusercontent.com/Abdess/retrobios/e9ef630b3afde71523b56c902bc79efda3abf4b4/bios/Atari/ST/tos162uk.img — Abdess/retrobios at `e9ef630b` — the United Kingdom TOS 1.62 variant B dump (sha256 `7f8148b3…`)
[121] https://github.com/th-otto/tos1x/blob/master/bios/chardev.S — th-otto/tos1x at `7c6680d` — `bios/chardev.S` (the keyboard driver's table switch)
[122] https://github.com/emutos/emutos/blob/master/bios/keyb_gr.h — EmuTOS — `bios/keyb_gr.h` (the second full table behind `DUAL_KEYBOARD`, the case excluded here)
