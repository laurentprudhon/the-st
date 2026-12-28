# D — Sources

Where did any claim in this book come from — and what does a citation's number mean?

> **In one page.** Two kinds of source stand behind the book. The first is the campaign's ledger: **177** entries,
> one number each, stable for the whole campaign — a study's number 47 is this appendix's row 47, and the number
> never changes when a chapter is added. The second is the repository's own: **73** files under `research/`,
> `design/`, `docs/`, `scripts/`, `tests/` and `atari-st-hardware/`, each listed with the chapters that name it.
> What is not an entry is deliberate: a service manual or a schematic is a document a chapter opens at a sheet, not
> a work the campaign read once and numbered.

## 1. How to read a citation

The book cites in one of two ways, by path or by number. A section rarely needs both, and where it does the number
follows the path, because a drawing and its sheet's id are two facts about one claim. By path: a `*Sources:*` line
names a repository file and its section, and §3 below is the index of those paths. By number: `[n]` is row `n` of §2,
an entry of the campaign's ledger — a vendor manual, a recovered design archive, a forum measurement, a paper. The
numbering is shared with the studies in `research/`, which is why a number quoted in a study resolves here: one entry
per document read, one number, and the number never changes. The ledger itself is `research/ledger.json` — the
snapshot this appendix renders, kept in the repository so that the book's citations do not depend on a file outside
it.

*Sources: `research/ledger.json` (the entries and their ids); `research/README.md` §3 (the studies and the chapters they feed); `book/README.md` §"How this book is sourced".*

## 2. The ledger

**177** ids, in number order. A study's `[n]` is the row with id `n`.

| id | source | url |
|---|---|---|
| 1 | Christian Zietz — recovered Atari ASIC designs (asic-web) | https://www.chzsoft.de/asic-web |
| 2 | ASICs-new.zip — recovered Atari CAD archive (Zietz + fpgaarcade) | https://www.chzsoft.de/asic-web/ASICs-new.zip |
| 3 | Miro Kropacek — Atari Falcon custom chips decap initiative | https://mikrosk.github.io/decap |
| 4 | siliconpr0n archive — search result for 'atari' | https://siliconpr0n.org/archive/doku.php?do=search&id=atari |
| 5 | siliconpr0n — furrtek:atari:c301719-001 (Lynx Mikey) | https://siliconpr0n.org/archive/doku.php?id=furrtek:atari:c301719-001 |
| 6 | Info-Coach — Atari STE hardware (GST MCU chapter) | http://info-coach.fr/atari/hardware/STE-HW.php |
| 7 | Atari-Forum — GST MCU part numbers C300589 vs C302183 | https://www.atari-forum.com/viewtopic.php?t=42655 |
| 8 | Atari Wiki — STE (blitter combined with C302183) | https://www.atari-wiki.com/index.php?title=STE |
| 9 | gyurco/gstmcu — simulation model of the Atari STE GSTMCU | https://github.com/gyurco/gstmcu |
| 10 | exxos forum — microscopic chip analysis thread (ijor: whole ST chipset) | https://www.exxosforum.co.uk/forum/viewtopic.php?t=1436 |
| 11 | Dan B — Atari chips page (part numbers and codenames) | https://atarihq.com/danb/atarichips.shtml |
| 12 | visual6502 — photographed-parts index (die shots) | http://visual6502.org/images |
| 13 | Atari-Forum — "MMU control of CPU/BLITTER versus Shifter access cycles" (refresh on every MMU phase that is not a video access) | https://www.atari-forum.com/viewtopic.php?t=22673 |
| 14 | Atari Wiki — Introduction to the STE (genlock, $FF820A bit 0, paddles and pen) | https://atari-wiki.co.uk/index.php?title=Introduction_to_the_STE |
| 15 | Atari ST Internals — hardware register reference ($FF820A sync bits, factory test modes) | https://www.atarimania.com/documents/Atari-ST-Internals.pdf |
| 16 | Atari-Forum — "ST Chipset decap" (ijor's reverse engineering thread, 2016-2022) | https://www.atari-forum.com/viewtopic.php?t=29658 |
| 17 | AtariForumWiki — ST STE Scanlines (GLUE/Shifter state machines, Troed et al.) | https://temlib.org/AtariForumWiki/index.php/ST_STE_Scanlines |
| 18 | Atari STE FAQ (The Paranoid/Paradox) — register tables and STE pitfalls | https://temlib.org/AtariForumWiki/index.php/Atari_STE_FAQ_compiled_by_The_Paranoid_/_Paradox |
| 19 | Info-Coach — Atari Video Presentation (STE video schematic, monitor output) | http://info-coach.fr/atari/hardware/video.php |
| 20 |  | https://archive.org/stream/ACSI_DMA_Guide_6-28-1991/ACSI_DMA_Guide_6-28-1991_djvu.txt |
| 21 |  | https://mikrosk.github.io/doitarchive/doit_st/0f0a.htm |
| 22 |  | https://atari.8bitchip.info/AcsiDmaExD.html |
| 23 | Info-Coach — DMA / WD1772 Programming | http://info-coach.fr/atari/documents/_mydoc/FD-HD_Programming.pdf |
| 24 |  | https://github.com/mamedev/mame/blob/mame0289/src/mame/atari/stmmu.cpp |
| 25 |  | https://github.com/mamedev/mame/blob/mame0289/src/mame/atari/atarist.cpp |
| 26 |  | https://github.com/MiSTer-devel/AtariST_MiSTer/blob/master/rtl/dma.v |
| 27 |  | https://www.exxosforum.co.uk/atari/last/DMASG/index.htm |
| 28 |  | http://info-coach.fr/atari/documents/_mydoc/WD1772-JLG.pdf |
| 29 |  | https://github.com/hatari/hatari/blob/master/src/fdc.c |
| 30 |  | https://github.com/mattiasgustavsson/steem-crt/blob/main/steem/disk_dma.cpp |
| 31 | Atari — User Manual for the Atari ST Bit-Block Transfer Processor (BLiTTER), 25 Jan 1990 (archived copy) | https://web.archive.org/web/2020id_/http://dev-docs.atariforge.org/files/BLiTTER_1-25-1990.pdf |
| 32 | AtariST_MiSTer rtl/stBlitter.sv — Jorge Cwik's blitter reconstruction | https://github.com/MiSTer-devel/AtariST_MiSTer/blob/master/rtl/stBlitter.sv |
| 33 | Hatari src/blitter.c — cycle-exact blitter model | https://github.com/hatari/hatari/blob/master/src/blitter.c |
| 34 | Hatari tests/blitter — blitemu.c, the TOS blitter test program | https://github.com/hatari/hatari/tree/master/tests/blitter |
| 35 | NeoST — src/core/Blitter.cpp, a third blitter model | https://github.com/neost/neost |
| 36 | Atari-Forum — STE Blitter (Cyprian's real-STE measurement, npomarede and ijor's mechanism) | https://www.atari-forum.com/viewtopic.php?t=38994 |
| 37 | Atari — 520/1040 STE Field Service Manual (sheet 1: CPU, BLITTER, ROM and Cartridge) | https://www.meezenest.nl/mees/manuals/atari/520ste_service_manual.pdf |
| 38 | Motorola — MC68901 Multi-Function Peripheral, advance information ADI-984, January 1984 | https://www.bitsavers.org/components/motorola/68000/MC68901_Multi-Function_Peripheral_Jan84.pdf |
| 39 | Yamaha — YM2149 Software-Controlled Sound Generator (SSG), catalogue LSI-2121492, September 1992 | https://www.bitsavers.org/components/yamaha/YM2149_199209.pdf |
| 40 | Motorola — MC6850/MC68A50/MC68B50 Asynchronous Communications Interface Adapter, data sheet | http://www.sprow.co.uk/bbc/hardware/extraserial/6850datasheet.pdf |
| 41 | Atari — STe 520/1040 Computer Field Service Manual, C302481-001 Rev A, August 1991 (2017 retyped/redrawn copy) | https://jsobola.atari8.info/DEREATARI/atarisch/1040ste_fsm.pdf |
| 42 | Hatari — src/mfp.c (the per-machine MFP pin tables, the GPIP channel map, the prescaler table) | https://github.com/hatari/hatari/blob/master/src/mfp.c |
| 43 | Hatari — src/dmaSnd.c (the 74LS164 delay of XSINT before TAI, 8 shifts at 2 MHz) | https://github.com/hatari/hatari/blob/master/src/dmaSnd.c |
| 44 | Western Digital — WD1772 Floppy Disk Controller Specification V1.1, J.-L. Guérin edition, November 2008 | https://hxc2001.com/download/datasheet/floppy/thirdparty/FDC/WesternDigital/WD1772-JLG-V11.pdf |
| 45 | Hatari — src/psg.c (the YM2149 pin table: 2 MHz clock, A8/A9 straps, port A's control lines) | https://github.com/hatari/hatari/blob/master/src/psg.c |
| 46 |  | http://info-coach.fr/atari/documents/_mydoc/Pasti-documentation.pdf |
| 47 |  | http://info-coach.fr/atari/documents/_mydoc/FD_Image_File_Format.pdf |
| 48 |  | https://www.kryoflux.com/download/ipf_documentation_v1.6.pdf |
| 49 |  | https://www.hxc2001.com/floppy_drive_emulator/HFE-file-format.html |
| 50 |  | https://www.cbmstuff.com/downloads/scp/scp_image_specs.txt |
| 51 |  | https://info-coach.fr/atari/software/pc-projects/kfanalysis.php |
| 52 |  | http://dmweb.free.fr/community/documentation/copy-protection/copy-protection-atari-st |
| 53 |  | https://en.wikipedia.org/wiki/Rob_Northen_copylock |
| 54 |  | https://www.atarimania.com/games/atari-st-games-leisure-suit-larry-i-in-the-land-of-the-lounge-lizards-9818 |
| 55 |  | https://github.com/sarnau/The-Pawn-Atari-ST |
| 56 |  | https://github.com/hatari/hatari/blob/master/src/floppies/stx.c |
| 57 |  | https://github.com/hatari/hatari/blob/master/src/floppies/ipf_dsk.c |
| 58 |  | https://github.com/hatari/hatari/blob/master/src/floppies/scp.c |
| 59 |  | https://github.com/hatari/hatari/blob/master/src/includes/floppies/stx.h |
| 60 |  | https://github.com/hatari/hatari/blob/master/src/includes/fdc.h |
| 61 |  | https://github.com/steem/steem/raw/master/steem/diskman.cpp |
| 62 |  | https://info-coach.fr/atari/documents/_mydoc/Atari-Copy-Protection-v12.pdf |
| 63 | Atari Corp — Intelligent Keyboard (IKBD) Protocol (text reproduced in the Linux kernel docs; tree copy: steemsse-V4.2.0_R10/3rdparty/doc/IKBD Atari Corp.txt) | https://docs.kernel.org/input/devices/atarikbd.html |
| 64 | Hatari — src/ikbd.c (ROM analysis, command table with parameter counts, measured delays) | https://github.com/hatari/hatari/blob/master/src/ikbd.c |
| 65 | EmuTOS — bios/ikbd.c (ACIA set-up, reset ACK, key repeat, mouse set-up) | https://github.com/emutos/emutos/blob/master/bios/ikbd.c |
| 66 | EmuTOS — bios/aciavecs.S (the ST's IKBD packet parser: the 0xF6 threshold and the ten packet lengths) | https://github.com/emutos/emutos/blob/master/bios/aciavecs.S |
| 67 | EmuTOS — bios/mouse.c (the mouse-mode commands TOS sends) | https://github.com/emutos/emutos/blob/master/bios/mouse.c |
| 68 | EmuTOS — include/sysconf.h (KB_INITIAL 15, KB_REPEAT 2) | https://github.com/emutos/emutos/blob/master/include/sysconf.h |
| 69 | Hitachi — 8-bit single-chip microcomputer data book (HD6301V1: 4 kB ROM, 128 B RAM, SCI table 6, RMCR, free-running counter) | https://bitsavers.trailing-edge.com/components/hitachi/_dataBooks/1988_U71_8-bit_Single_Chip_Microcomputer_Data_Book.pdf |
| 70 | Steem SSE — the tree's vendored 4.2.0 R10 distribution (steem/ikbd.cpp, steem/doc/SSE/) | https://sourceforge.net/projects/steemsse |
| 71 | Stephane Catala (Belzebub/ST Connexion) — 'The IKBD bible', ST Magazine 53-55 (1991), compiled by Tobe/MJJPROD; vendored in the tree | steemsse-V4.2.0_R10/3rdparty/doc/IKBD%20bible.txt |
| 72 | Steem SSE — commented HD6301 ROM disassembly of the Atari IKBD firmware (plus the RAM map and 'HD6301V1 on ST.txt' beside it) | steemsse-V4.2.0_R10/steem/doc/SSE/Atari%20ST%206301%20Rom%20disassemby%20commented.txt |
| 73 | siliconpr0n archive: Motorola 68000 die shots, vectorized layers, schematics | https://siliconpr0n.org/archive/doku.php?id=motorola:68000 |
| 74 | og.kervella.org /m68k file index (archived) | https://web.archive.org/web/20260728132147/https://og.kervella.org/m68k |
| 75 | 68000 microcode ROM dump (Galibert) | https://web.archive.org/web/2026/https://og.kervella.org/m68k/microcode.txt |
| 76 | A1 decode PLA terms read from the die | https://web.archive.org/web/2026/https://og.kervella.org/m68k/a1-decode.txt |
| 77 | micro/nanocode ROM row-to-address map | https://web.archive.org/web/2026/https://og.kervella.org/m68k/rommap.txt |
| 78 | an.cc: micro/nanocode analysis and nanocode field decode | https://web.archive.org/web/2026/https://og.kervella.org/m68k/an.cc |
| 79 | eclock.v: E-clock divider extracted from the netlist | https://web.archive.org/web/2026/https://og.kervella.org/m68k/eclock.v |
| 80 | 544 microcode address labels | https://web.archive.org/web/2026/https://og.kervella.org/m68k/adr-names.txt |
| 81 | visual6502: Motorola 68000 die photographs | http://visual6502.org/images/pages/Motorola_68000.html |
| 82 | visual6502 project status: Motorola 68000 | https://github.com/trebonian/visual6502/wiki/Home |
| 83 | Starnes, Design Philosophy Behind Motorola's MC68000, Byte May 1983 (labeled die photo) | http://www.easy68k.com/paulrsm/doc/dpbm68k2.htm |
| 84 | SpritesMind: M68000 microcode-level emulation (2012) | https://gendev.spritesmind.net/forum/viewtopic.php?t=1091 |
| 85 | SpritesMind: 68K inner workings (Gigasoft, 2019-2021) | https://gendev.spritesmind.net/forum/viewtopic.php?t=2962 |
| 86 | SpritesMind: building a microcode-level 68000 core (Nemesis et al.) | https://gendev.spritesmind.net/forum/viewtopic.php?t=3023 |
| 87 | US 4,325,121: Two-level control store for microprogrammed data processor | https://patents.google.com/patent/US4325121A/en |
| 88 | US 4,296,469: Execution unit for data processor using segmented bus structure | https://patents.google.com/patent/US4296469A/en |
| 89 | Stritter and Tredennick, Microprogrammed implementation of a single chip microprocessor (1978) | https://dl.acm.org/doi/pdf/10.1145/1014198.804299 |
| 90 | 68000 microcode primer (RichardBrown384) | https://github.com/RichardBrown384/68000-microcode-division/blob/main/docs/microcode.md |
| 91 | m68k-microcode: microword format and microcode dump | https://github.com/larsbrinkhoff/m68k-microcode |
| 92 | rm68000: tick-accurate MC68000 in SystemVerilog | https://github.com/rmonic79/rm68000 |
| 93 | rm68000 docs: microcode structure | https://raw.githubusercontent.com/rmonic79/rm68000/master/docs/microcode-structure.md |
| 94 | rm68000 docs: silicon-structured datapath | https://raw.githubusercontent.com/rmonic79/rm68000/master/docs/silicon-datapath.md |
| 95 | rm68000 docs: clock-enable and DTACK generation | https://raw.githubusercontent.com/rmonic79/rm68000/master/docs/clock-dtack.md |
| 96 | rm68000 docs: multiply and divide | https://raw.githubusercontent.com/rmonic79/rm68000/master/docs/mul-div.md |
| 97 | rm68000 docs: which data come from the chip | https://raw.githubusercontent.com/rmonic79/rm68000/master/docs/chip-data-sources.md |
| 98 | FX68K: cycle-accurate 68000 in Verilog from the decap | https://github.com/ijor/fx68k |
| 99 | Wikipedia: Microcode (68000 area and transistor claims) | https://en.wikipedia.org/wiki/Microcode |
| 100 | Wikimedia Commons: Motorola 68000 die photograph | https://commons.wikimedia.org/wiki/File:Motorola_68000_die.JPG |
| 101 | sheets.works: gallery of photographed processor dies | https://sheets.works/data-viz/cpu-dies |
| 102 | Microarchitecture of the MC 68000 and Evaluation of a Self Checking Version (Springer) | https://link.springer.com/chapter/10.1007/978-94-009-5143-3_10 |
| 103 | Retrocomputing SE: states, bus cycles, clock cycles on the M68000 | https://retrocomputing.stackexchange.com/questions/11821/how-does-states-bus-cycles-and-clock-cycles-differ-in-the-m68000 |
| 104 |  | https://katalog.atcomp.cz/katalog/2051001001/HW_HF_C929_C940_C991_Rev-A.pdf |
| 105 |  | http://bitsavers.trailing-edge.com/pdf/chinon/Chinon_F-354C_135TPI_Double-Sided_3.5_In_Specifications.pdf |
| 106 |  | https://ecma-international.org/wp-content/uploads/ECMA-125_1st_edition_december_1987.pdf |
| 107 |  | https://ecma-international.org/publications-and-standards/standards/ecma-100 |
| 108 |  | https://ia801905.us.archive.org/35/items/bitsavers_motorolaapandWritingInFloppyDiskSystems_1029819/AN-0917_Reading_and_Writing_In_Floppy_Disk_Systems_text.pdf |
| 109 |  | https://info-coach.fr/atari/hardware/_fd-hard/floppy-ug.pdf |
| 110 |  | https://info-coach.fr/atari/hardware/FD-Hard.php |
| 111 |  | https://www.retrotechnology.com/herbs_stuff/drive.html |
| 112 |  | https://bitsavers.trailing-edge.com/pdf/santaClaraUniversity/IIST/Katz_-_Erase_Profiles_of_Floppy_Disk_Heads_1984.pdf |
| 113 |  | https://github.com/emutos/emutos/blob/master/bios/keyb_fr.h |
| 114 |  | https://github.com/emutos/emutos/blob/master/bios/ikbd.h |
| 115 |  | https://github.com/hatari/hatari/blob/master/src/str.c |
| 116 |  | https://github.com/th-otto/tos1x/blob/master/bios/keytbl.c |
| 117 |  | https://www.unicode.org/Public/MAPPINGS/ISO8859/8859-2.TXT |
| 118 |  | https://www.unicode.org/Public/MAPPINGS/ISO8859/8859-9.TXT |
| 119 |  | https://www.atariworld.org/download.php?id=104 |
| 120 |  | https://raw.githubusercontent.com/Abdess/retrobios/e9ef630b3afde71523b56c902bc79efda3abf4b4/bios/Atari/ST/tos162uk.img |
| 121 |  | https://github.com/th-otto/tos1x/blob/master/bios/chardev.S |
| 122 |  | https://github.com/emutos/emutos/blob/master/bios/keyb_gr.h |
| 123 |  | https://alive.atari.org/alive9/ovrscn1.php |
| 124 |  | https://alive.atari.org/alive11/oscan2a.php |
| 125 |  | https://alive.atari.org/alive11/oscan2b.php |
| 126 |  | https://alive.atari.org/alive11/oscan2c.php |
| 127 |  | https://alive.atari.org/alive11/oscan2d.php |
| 128 |  | https://aldabase.com/atari-st-fullscreen-demos-history |
| 129 |  | https://arnaud-carre.github.io/2024-09-08-4ktribute |
| 130 |  | https://pub.dss.in.tum.de/brandt-research/fullscreen.txt |
| 131 |  | https://github.com/tcriess/lockstep |
| 132 |  | https://github.com/neilrackett/atarist-overscan |
| 133 |  | https://bus-error.nokturnal.pl/article8-Hardware-scrolling-stuff-and-a-trick-for-Falcon-TC-mode |
| 134 |  | https://www.hatari-emu.org/doc/compatibility.html |
| 135 |  | https://hatari.tuxfamily.org/doc/release-notes.txt |
| 136 |  | https://github.com/jayoung99/Atari-STE-Hardware-Phase-Scrolling |
| 137 |  | https://www.atari-forum.com/viewtopic.php?t=34108 |
| 138 |  | https://temlib.org/AtariForumWiki/index.php/Fullscreen_programming_on_the_Atari_ST |
| 139 | Stephane Perez — atari-st-claude-playbook, 03: Reverse engineering an Atari binary (the method) | https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/03-reverse-engineering.md |
| 140 | Stephane Perez — atari-st-claude-playbook, 04: Testing — headless Hatari, measurements, debugger recipes | https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/04-testing-hatari.md |
| 141 | Stephane Perez — atari-st-claude-playbook, 05: Hardware and TOS versions (IKBD, joysticks, memory) | https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/05-hardware-and-tos.md |
| 142 | Stephane Perez — atari-st-claude-playbook, 15: Atari disk structures (boot sector, FAT, directories) | https://github.com/stephane-perez/atari-st-claude-playbook/blob/main/docs/15-disk-structures.md |
| 143 | geogeo28/atari_reverse — Binary formats (GEMDOS .PRG header, relocations, .ST/.STX containers) | https://github.com/geogeo28/atari_reverse/blob/main/docs/binary-formats.md |
| 144 | geogeo28/atari_reverse — 68000 disassembly (linear sweep traps, relocation, jump tables, idioms) | https://github.com/geogeo28/atari_reverse/blob/main/docs/m68k-disassembly.md |
| 145 | geogeo28/atari_reverse — Ghidra pipeline (PrgLoader, trap annotation, decompile export, small-model C) | https://github.com/geogeo28/atari_reverse/blob/main/docs/ghidra-pipeline.md |
| 146 | geogeo28/atari_reverse — Packed / crunched executables (detect, dynamic dump, static depack) | https://github.com/geogeo28/atari_reverse/blob/main/docs/packed-executables.md |
| 147 | geogeo28/atari_reverse — Graphics (planar format, palettes, masked sprites, compression) | https://github.com/geogeo28/atari_reverse/blob/main/docs/graphics.md |
| 148 | geogeo28/atari_reverse — Sound (YM2149 access, drivers, SNDH, STE mixer) | https://github.com/geogeo28/atari_reverse/blob/main/docs/sound.md |
| 149 | geogeo28/atari_reverse — TOS / OS calls (traps, Line-A, startup patterns, cookie jar) | https://github.com/geogeo28/atari_reverse/blob/main/docs/tos-os-calls.md |
| 150 | geogeo28/atari_reverse — Methodology: naming functions and variables | https://github.com/geogeo28/atari_reverse/blob/main/docs/methodology.md |
| 151 | Synacktiv — 2018 Summer Challenge Writeup (Atari ST ROM: Steem debugger, memory dump, IDA, IKBD hook) | https://www.synacktiv.com/publications/2018-summer-challenge-writeup |
| 152 | Marin Comics — Making Time Bandit Smooth on the Atari STE (disk image, decryption, disassembly, test bench) | https://marincomics.com/time-bandit-ste.html |
| 153 | Reservoir Gods — rg-dis documentation (680x0 disassembler, containers, disk images, unpack, annotations) | https://rg.atari.org/tools/rg-dis/readme.html |
| 154 | Atari-Forum — Ghidra or IDA? (68k game reversing, decompiler quality, czietz's scripts) | https://www.atari-forum.com/viewtopic.php?t=43516 |
| 155 | Hatari — Debugger User's Manual (breakpoints, tracing, profiling, symbols, dumps) | https://www.hatari-emu.org/doc/debugger.html |
| 156 | Info-Coach (J.-L. Guérin) — Atari ST FD Software: low- and high-level formatting, boot sector, directory, FAT | https://info-coach.fr/atari/software/FD-Soft.php |
| 157 | Info-Coach (J.-L. Guérin) — Atari ST protection mechanisms and image formats (ST/MSA/DIM/STT/STX/IPF) | https://info-coach.fr/atari/software/Images-formats.php |
| 158 | Info-Coach (J.-L. Guérin) — Atari FD protection analysis (per-title) | https://info-coach.fr/atari/software/GameAnalysis.php |
| 159 | th-otto/tos1x — bios/startup.S (diskboot: lea _dskbuf,a0; jsr (a0)) | https://github.com/th-otto/tos1x/blob/master/bios/startup.S |
| 160 | th-otto/tos1x — bios/blkdev.c (bhdv_boot checksum, protobt) | https://github.com/th-otto/tos1x/blob/master/bios/blkdev.c |
| 161 | EmuTOS — bios/blkdev.c (boot sector checksum and regsafe_call(dskbufp)) | https://github.com/emutos/emutos/blob/master/bios/blkdev.c |
| 162 | Martin Backschat — Turbo ST reverse-engineered source and technical analysis (Atari ST 1987) | https://github.com/mbackschat/atari-st-turbost |
| 163 | Fabien Sanglard — The polygons of Another World: Atari ST | https://www.fabiensanglard.net/another_world_polygons_atariST/index.html |
| 164 | Reservoir Gods — rg-dis: STOS BASIC disassembly and decompilation | https://rg.atari.org/tools/rg-dis/stos-disassembly.html |
| 165 | SNDH — SNDH file format specification v2.2 | https://sndh.atari.org/fileformat.php |
| 166 | fileformat.info — Atari ST graphics formats (Encyclopedia of Graphics File Formats) | https://www.fileformat.info/format/atari/egff.htm |
| 167 | Bob Pritchett — Atari ST picture file formats (DEGAS, NEOchrome, Tiny Stuff, Doodle) | https://old-file-viewer.bobpritchett.com/docs/atari-st-picture-file-formats |
| 168 | czietz — ghidraScripts_for_Atari | https://github.com/czietz/ghidraScripts_for_Atari |
| 169 | LLM4Decompile: Decompiling Binary Code with Large Language Models (arXiv 2403.05286) | https://arxiv.org/abs/2403.05286 |
| 170 | REBench: A Procedural, Fair-by-Construction Benchmark for LLMs on Stripped-Binary Types and Names (arXiv 2604.27319) | https://arxiv.org/html/2604.27319 |
| 171 | Ahoy SAILR! There is No Need to DREAM of C — compiler-aware structuring for binary decompilation (USENIX Security 2023) | https://www.usenix.org/system/files/sec23winter-prepub-301-basque.pdf |
| 172 | No More Gotos: Decompilation Using Pattern-Independent Control-Flow Structuring (NDSS 2017) | https://www.ndss-symposium.org/wp-content/uploads/2017/09/11_4_2.pdf |
| 173 | A Systematic Survey of Decompilation: Mapping Classical and Machine-Learning Approaches | https://arxiv.org/html/2611.21612 |
| 174 | fileformats.org — .ST File Format: Boot sector | https://fileformats.org/system/floppy/st/boot-sector |
| 175 | geogeo28/atari_reverse — Hardware map (I/O registers, screen, interrupts, low memory) | https://github.com/geogeo28/atari_reverse/blob/main/docs/hardware-map.md |
| 176 | START Magazine — Resourceful GFA Basic part one (GEM .RSC resource files) | https://www.atarimagazines.com/startv3n1/resourcefulgfabasicpartone.php |
| 177 | Haiku — The Atari ST port: Atari ST executables (PRG header, FIXUP table, ABSFLAG) | https://www.haiku-os.org/docs/develop/kernel/arch/m68k/atari.html |

*Sources: `research/ledger.json` (version 1) — rendered, not retyped; the studies quote the same ids in their `## Sources` blocks.*

## 3. The repository's own sources

**73** files, each with the chapters that name it. A study's own subject is in `research/README.md`; this table adds what that index does not carry — the design, docs and script files a chapter cites, beside the studies it also read.

| path | what it is | the chapters that cite it |
|---|---|---|
| `atari-st-hardware/architecture/04-custom-silicon-chips.md` | Custom Silicon Chips — Functional Overview | 1.1, 1.2, 1.3, 1.5 |
| `atari-st-hardware/pins/01-din13-monitor-port.md` | DIN13 Monitor Port | 1.2, 1.3, 1.5 |
| `atari-st-hardware/pins/03-db25-rs232-port.md` | DB25 RS232 Port | 1.2, 1.5 |
| `atari-st-hardware/pins/04-din14-floppy-port.md` | DIN14 Floppy Port | 1.2, 1.4 |
| `atari-st-hardware/pins/05-acsi-interface.md` | ACSI (Atari Computer System Interface) | 1.4 |
| `atari-st-hardware/pins/06-db9-mouse-joystick-port.md` | DB9 Mouse/Joystick Port | 1.2, 1.3, 1.5 |
| `atari-st-hardware/pins/08-rom-cartridge-port.md` | ROM Cartridge Port | 1.4 |
| `atari-st-hardware/pins/09-rom-cartridge-variants.md` | ROM Cartridge Variants | 1.2 |
| `atari-st-hardware/power-supply/01-power-supply.md` | Power Supply | 1.2 |
| `atari-st-hardware/ste-enhancements/01-ste-chips.md` | Super Glue / GST MCU / SH2 | 1.1 |
| `atari-st-hardware/ste-enhancements/04-new-io.md` | New I/O Ports on STe / Mega STE | 1.2, 1.3, 1.5 |
| `design/board-inventory.md` | Physical board inventory — Atari 1040STE (CA4003290 family) | 1.1, 1.2, 1.4, 1.5, 2.1, 2.2, 2.3, 2.4, 2.7, 2.8, 2.9, 3.1, 4.1, 4.4, 4.6, 4.7 |
| `design/cpu-core.md` | The 68000 core — structure around the bus interface | 4.8, 5.1, 5.2, 5.4, 5.5, 5.7 |
| `design/cpu-scripts.md` | The core's instruction scripts — the microcode expanded, not interpreted | 4.8, 5.3 |
| `design/cpu-silicon.md` | The core's shape: the die's blocks, as partial files | 4.8, 5.1, 5.2, 5.3, 5.4 |
| `design/crossings.md` | The crossing catalogue — a subscription table | 2.1, 2.3, 2.4, 2.5, 2.6, 2.7, 2.9, 3.2, 3.4, 3.5, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 5.5 |
| `design/disk-drive-model.md` | The disk drive model — state, track map, write path, and the view | 2.7, 4.6, 4.7, 4.8 |
| `design/disk-path.md` | The disk path — image model, track, deadlines, registers, drives | 1.2, 1.3, 1.4, 2.1, 2.7, 3.5, 4.5, 4.6, 4.7 |
| `design/emulator-limitations.md` | Documented emulator limitations — the questions a board would settle, and what the record already settles | 1.5, 2.3, 2.4, 2.5, 2.6, 2.7, 2.8, 2.9, 3.3, 3.4, 3.5, 4.4, 4.5, 4.6, 4.7, 5.3, 6.9 |
| `design/scheduler.md` | The scheduler — the loop, the store, the assertions | 4.2, 4.3 |
| `design/st-ste-equivalence.md` | ST → STE equivalence, and the composite naming scheme | 2.3, 2.4 |
| `design/subsystems-spec.md` | Subsystems specification | 1.2, 1.3, 1.5, 2.1, 2.3, 2.4, 2.5, 2.6, 2.7, 2.8, 3.3, 4.1, 4.4, 4.5 |
| `design/system-control-unit.md` | The System Control Unit — the counter, the owner equation, the stores, the clients | 2.1, 2.3, 2.4, 2.5, 2.6, 3.2, 3.3, 3.4, 3.5, 4.1, 4.2, 4.3, 4.5, 4.7 |
| `design/timers-and-events.md` | The Timers and events chip — one encoder, four counters, one line | 2.9, 3.1, 3.5, 4.2, 4.6, 4.7 |
| `design/validation.md` | What proves the timing model — the validation plan | 4.8 |
| `design/video.md` | The Video chip — the shifter, the screen, and what it never records | 2.5, 2.6, 3.2, 4.5, 4.6, 4.8 |
| `design/virtual-chips.md` | Virtual chips and their pins | 4.1, 4.5, 4.6, 4.8 |
| `design/walking-skeleton.md` | The walking skeleton — scope, build order, and what it may fake | 2.1, 2.3, 2.4, 4.2, 4.3, 4.4, 4.5 |
| `docs/adr/0001-one-oscillator-one-time-domain.md` | One oscillator, one time domain | 3.1, 3.5, 4.2 |
| `docs/adr/0003-chips-are-independent-timelines.md` | Chips are independent timelines, ordered by one scheduler | 4.1, 4.3 |
| `docs/adr/0004-wires-are-append-only-value-logs.md` | Wires are append-only value logs with per-driver state | 4.1, 4.2, 4.3 |
| `docs/adr/0006-machine-loop-subscriptions.md` | The machine loop: one queue, two entry kinds, two read shapes | 4.2, 4.3 |
| `docs/adr/0007-same-instant-order-is-arrival-order.md` | Same-instant order is arrival order: the machine has no priority table | 4.2 |
| `docs/adr/0008-the-schedulers-rules.md` | The scheduler's rules: a store, two writes, a horizon, and a digest | 4.2, 4.3, 4.8 |
| `docs/adr/0009-the-68000-core-on-the-bus-contract.md` | The 68000 core is three nested machines on one bus contract | 2.3, 3.3, 4.2, 4.3 |
| `docs/adr/0010-tos-image-provisioning.md` | 0010 — EmuTOS ships as the boot image; TOS 1.62 is a user-supplied file | 2.1, 4.8, 6.1 |
| `docs/adr/0011-memory-owns-the-slot.md` | The System Control Unit owns the slot: one counter, one owner equation, three client kinds | 3.2, 3.3, 3.4, 3.5, 4.1, 4.2, 4.3, 4.5, 4.7 |
| `docs/adr/0012-the-shifter-commits-a-screen.md` | The Shifter commits a screen, not a pixel stream | 2.5, 2.6, 4.5 |
| `docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md` | The MFP is one encoder on one line | 2.1, 2.3, 2.9, 3.1, 4.2, 4.4, 4.6 |
| `docs/adr/0014-the-stores-are-data-structures.md` | The stores are data structures, not chips: `Ram`, `Rom`, and the System Control Unit | 2.1, 4.1, 4.8 |
| `docs/adr/0015-the-core-is-the-silicon.md` | The core is the silicon: the manual's names outside, the parts' names inside | 4.8 |
| `docs/adr/0016-three-projects-three-namespaces.md` | Three projects, three namespaces: the Machine, the Emulator and the Windows host | 4.8 |
| `docs/handoffs/documentation-phase.md` | Handoff — the documentation phase: one authoritative reference, the machine and the emulator | 2.1, 2.2, 2.4, 2.5, 4.4, 4.7, 4.8, 5.6, 6.1 |
| `research/archive/software/01-boot-process.md` | Atari ST Boot Process and Disk Loading | 1.3 |
| `research/archive/software/01-boot-sector-and-disk-format.md` | Boot Sector, Disk Format, and File System | 1.3, 1.4 |
| `research/archive/software/02-apis-bios-gemdos-xbios.md` | BIOS, GEMDOS, XBIOS API Reference | 6.1 |
| `research/archive/ste-hardware-overview.md` | Atari STE hardware overview for emulation | 2.4 |
| `research/blitter-implementation.md` | The Blitter (C101643) at the silicon level | 2.1, 2.3, 3.3, 4.4, 4.5, 4.7 |
| `research/bus-arbitration.md` | How the STE allocates access to the RAM bus | 2.1, 2.3, 3.3, 4.1 |
| `research/cpu-prefetch-and-interrupt-sampling.md` | The 68000 prefetch phase, its reset sequence, and when an interrupt is sampled | 2.9, 5.4 |
| `research/dma-controller-implementation.md` | The DMA controller (C398739-001) at the silicon level | 2.1, 2.3, 2.7, 2.9, 3.3, 3.4, 4.1, 4.5, 4.7 |
| `research/floppy-drive-mechanics.md` | The drive and the diskette | 2.7, 4.7 |
| `research/floppy-media-and-images.md` | The drive, the medium and the images | 1.1, 1.3, 1.4, 1.5, 4.7 |
| `research/gst-shifter-implementation.md` | The GST Shifter (C300588-001) at the silicon level | 2.1, 2.3, 2.4, 2.5, 2.6, 3.2, 4.5, 4.7 |
| `research/gstmcu-silicon-implementation.md` | The GSTMCU (C300589-001) at the silicon level | 2.1, 2.3, 2.4, 2.5, 2.6, 3.1, 3.2, 3.3, 3.4, 3.5, 4.5, 4.7 |
| `research/ikbd-implementation.md` | The IKBD (HD6301V1): the link, the commands and the two packet families | 1.2, 1.5, 2.1, 2.2, 2.8, 4.4, 4.6, 4.7, 6.9 |
| `research/keyboard-layouts.md` | The keyboard layouts the images carry — one table per image | 1.5 |
| `research/m68000-silicon-implementation.md` | The Motorola 68000 at the silicon level | 4.7, 5.1, 5.2, 5.3 |
| `research/memory-bus-slots.md` | STE memory controller — DRAM bus slot allocation per scanline | 3.2, 3.3, 3.4, 3.5, 4.7 |
| `research/pin-event-rate.md` | Pin event rate: how many cross-chip signals per frame? | 3.5 |
| `research/schematic-evidence.md` | What the schematics and the service manual settle | 6.5 |
| `research/standard-parts-implementation.md` | The four standard parts at the board level | 2.1, 2.2, 2.3, 2.4, 2.6, 2.7, 2.8, 2.9, 3.1, 3.4, 4.4, 4.6, 4.7 |
| `research/ste-analog-pads.md` | Do STE-era games use the enhanced controller ports and analog pads? | 2.8, 4.6 |
| `research/ste-super-hires.md` | Is there a "Super Hi-Res" mode on the Atari STE? — and what `MWE`/`MWD`/`MWK` really carry | 2.2, 2.6 |
| `scripts/check-layers.sh` | — | 4.8 |
| `scripts/fetch-m68000-microcode.sh` | — | 5.3 |
| `scripts/fetch-m68000-tests.sh` | — | 5.2 |
| `scripts/microcode-walk.py` | — | 5.3 |
| `scripts/validate.sh` | — | 4.8 |
| `scripts/verify-book.sh` | — | 4.7 |
| `tests/680x0/FINDINGS.md` | What the corpus says about the 68000 core | 5.2, 5.4, 5.7 |
| `tests/680x0/LENGTH.md` | The `length` column, measured | 5.2, 5.3, 5.4, 5.7 |
| `tests/680x0/README.md` | The 680x0 corpus (vendored) | 5.1, 5.2, 5.3, 5.5, 5.6, 5.7 |

*Sources: the `*Sources:*` lines of the 44 chapters — the 37 that name a repository path — and the chapters' `Where this comes from` lists; the chapter ids are the files' own numbers.*

## 4. What is not listed, and why

The ledger tracks what the studies read, and that includes the emulators and the vendored trees: Steem SSE's
distribution and its two IKBD documents are ids 70–72 — the last two are paths inside the vendored tree, entry for a
file that has no URL — Hatari's sources are ids 29, 30, 33, 34, 42, 43 and 45, and four EmuTOS files are ids 65–68;
the block they sit in also holds Atari's blitter manual (31), the MiSTer reconstruction (32), a real-STE measurement
(36) and the WD1772's specification (44). What is *not* an entry is the kind of document a chapter opens at a sheet:
the service manuals, the schematics and the vendor datasheets in `atari-st-hardware/docs/downloads/` are primary
documents, cited by sheet and page, and a reprint of a manual is not a work the campaign read once. The `tos1x` tree
has no entry yet either: Part 6 pins it by commit and cites it by `file:line`, and the gate lists those paths without
resolving them. The vendored EmuTOS tree is not indexed either: `roms/emutos-1.4/src/` is cited by eight chapters and
the gate resolves it, but its files are the source of a build rather than works the campaign read, so each chapter's
own `*Sources:*` line carries the path and this table does not.

*Sources: `research/ledger.json` (ids 29–33, 42–45, 64–72); `book/README.md` §"How this book is sourced"; `docs/adr/0010-tos-image-provisioning.md` (the pinned TOS); `docs/handoffs/documentation-phase.md` §5 (the provenance rule).*

## Where this comes from

1. `research/ledger.json` — the campaign's ledger, 177 entries; the working copy is shared across the project's devices and this file is its snapshot.
2. The `*Sources:*` line of every chapter — the path citations §3 indexes.
3. `research/ledger.json` — the entries, their ids and the two paths that stand in for a URL.
4. `book/README.md` — the sourcing rules a chapter obeys.
