// ============================================================================================
// SystemControlUnit.Counters.cs — the three counters the address select chooses between
// (study §3.4, §5.2, §5.3; sheets 4, 11, 12, 15, 17; design/system-control-unit.md §9, §12; #134).
//
// **Three named fields, never a struct of counters and never a base class.** The part's state is
// what these are: the video address the ten muxes put on `MAD` while the window is open, the sound
// address they put there while `SREQ` is pending, and the refresh row's ten taps. Each has one
// clock, and nothing in this chip reads them as a group.
//
// THE CLOCKS, as the drawings name them:
//
//   video    one word (two bytes) per 500 ns cycle while the display window is open, reloaded at
//            each line's start from the software base plus that line's offset (sheets 4, 12, 15;
//            `FRAME` is the reload pulse, sheet 20 — study §5.3, design §5.3's "an offset added at
//            reload"). Since #391 it is DERIVED from the line base and the line phase
//            (`VideoAddressAt`), never a field advanced by `DeliverGroup`: one word per 500 ns slot
//            (16 ticks), floor at the slot edge, clamped to the line's own slots (80 colour, 40 mono)
//   sound    `SNDCLK`, the slot the internal half grants to `SREQ` (sheet 17, memo §4)
//   refresh  `REFCLKB`, ten stages on ONE shared clock, a flop on sheet 27 clocked by the 500 kHz
//            tap: one step per 2 µs, no stage reset (sheet 11, `NCBMS` + seven `NLCBN` + `NLCB1`)
//
// **Refresh is arithmetic, not a wake.** It meets no other chip, so §12 of the design keeps it off
// the deadline list and the row is computed from the chip's own clock once a line — 32 steps, no
// wake. The walk itself would be ~10 000 assignments a frame if it were a wake, which is why it is
// not one. The row is still *anchored* once in four lines (the cadence the witness was built
// around, 78 records a frame): the owner kept that record on 2026-11-30 — "not many records a
// frame, i revert my ruling, keep the memory refresh records" — so refresh shows in the trace while
// still scheduling nothing.
//
// **The tap order is the sheet's, and it is not a binary count.** Tap 1 is `RA9` and tap 10 is
// `RA0` (owner's reading at 600 dpi, `PB001`…`PB010`), so the chain's first stage drives the
// address register's MOST significant bit: after one step it is `RA9` that is set, and the row the
// DRAM sees is the bit-reversed step. Ten stages are 1 024 states against 512 rows a bank, so each
// row is charged twice per walk — 1.02 ms, four to eight times inside the 41256's 8 ms, which is
// the deliberate over-refreshing the board's four 30-pin SIMMs make harmless (study §3.4).
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    // ---- the state ---------------------------------------------------------------------------

    /// <summary>
    /// The current line's reload base for `VA`, 24 bits (#391): `VideoBase` plus the line's
    /// offset (`BeginVideoLine`), or re-anchored by a software write to the counter triple. The
    /// counter itself is derived from this and the line phase (`VideoAddressAt`); there is no
    /// second mutable copy advanced by `DeliverGroup`.
    /// </summary>
    uint _lineBase;

    /// <summary>`MA` — the sound address counter: 22-bit byte address, 21-bit word (`SFTH`/`SFTM`/`SFTL`, sheet 17).</summary>
    uint _soundAddress;

    /// <summary>`RA9`…`RA0` — the refresh row's ten stages (sheet 11), one step per 2 µs of the 500 kHz tap.</summary>
    uint _refreshRow;

    /// <summary>The video counter at the chip's clock (24 bits, word-aligned on reads).</summary>
    public uint VideoAddress => VideoAddressAt(Clock);

    /// <summary>
    /// `VA` at an instant (#391): one word (2 bytes) per 500 ns bus cycle (16 ticks) while the
    /// display window is open, clamped to the line's own slots — 80 words (160 bytes) in colour,
    /// 40 words (80 bytes) in mono. Before `DE` it is the reload base, after `DE` the end value;
    /// on a blanking line it stays the reload base. Floor at the slot edge: the word belonging to
    /// `deAssert + 16k` is counted from that instant (Hatari `Video_CalculateAddress`,
    /// video.c:1470-1560; Steem `UpdateVideoCounter`, mmu.cpp:620-680).
    /// </summary>
    public uint VideoAddressAt(long instant)
    {
        int words = VideoSlotsAt(instant);
        return (_lineBase + (uint)(2 * words)) & 0xFFFFFF;
    }

    /// <summary>Words the video counter has stepped at <paramref name="instant"/> on this line.</summary>
    int VideoSlotsAt(long instant)
    {
        Raster geometry = RasterNow;
        bool active = _line >= geometry.FirstActive && _line < geometry.FirstActive + geometry.Active;
        if (!active)
        {
            return 0;
        }

        int slots = geometry.DisplayTicks / CycleTicks;
        long elapsed = instant - (_lineStart + geometry.DeAssert);
        if (elapsed <= 0)
        {
            return 0;
        }

        long last = (long)slots * CycleTicks;
        return elapsed >= last ? slots : (int)(elapsed / CycleTicks);
    }

    /// <summary>
    /// A store to the STE counter triple `$FF8205`/`$FF8207`/`$FF8209` (#391): replace the
    /// addressed byte of the counter at <paramref name="instant"/> and mask to the 22-bit STE
    /// address space (`&amp; 0x3FFFFE`: high byte `&amp; $3F`, bit 0 clear — Hatari
    /// `Video_ScreenCounter_WriteByte`, video.c:5186-5210, `DMA_MaskAddressHigh()`, m68000.c:958-975;
    /// Steem `VideoCounter &amp;= 0x003FFFFE`, mmu.cpp:760-775). The line base is then re-anchored
    /// so `VideoAddressAt(instant) == written` and later slots continue from there; the next
    /// `BeginVideoLine` reloads from the programmed base as before.
    /// </summary>
    void WriteVideoCounter(int shift, byte value, long instant)
    {
        uint current = VideoAddressAt(instant);
        uint written = ((current & ~(0xFFu << shift)) | ((uint)value << shift)) & 0x3FFFFE;
        int words = VideoSlotsAt(instant);
        _lineBase = (written - (uint)(2 * words)) & 0xFFFFFF;
    }

    /// <summary>The counter the select would put on `MAD` for a sound slot.</summary>
    public uint SoundAddress => _soundAddress;

    /// <summary>The ten stages' value, `RA9` in bit 9 down to `RA0` in bit 0.</summary>
    public uint RefreshRow => _refreshRow;

    // ---- the parts of them the drawings state as numbers --------------------------------------

    /// <summary>
    /// One refresh step: 2 µs of the 500 kHz tap — `REFCLK` is a registered decode of it on sheet 27
    /// (`PR027` combines `HCTR` and `LC`, `PR028` mixes the result with `K500CLK` into the flop's
    /// clock), so a step is on the 2 µs grid and never free-running (study §3.4).
    /// </summary>
    public const int RefreshStepTicks = 64;

    /// <summary>The row counter's stages: ten taps printed 1…10, one shared clock, no reset (sheet 11).</summary>
    public const int RefreshStages = 10;

    /// <summary>The software's video base, as the three STE latches hold it: `$FF8201`/`$FF8203`/`$FF820D`.</summary>
    /// <remarks>
    /// **The three bytes are A23–A16, A15–A8, A7–A0, and only `A0` is dropped** — the fetch is a word.
    /// The model masked `0xFE` on all three until 2026-12-06, which silently lost `A16`: TOS writes
    /// `$0F`/`$80`/`$00` for the screen its `_v_bas_ad` names as `$0F8000`, and the counter fetched at
    /// `$0E8000` — 64 K below the desktop, which is why the picture was garbage and no one could see it.
    /// **#341:** on the STE the low byte is `$FF820D`, not `$FF8205` (which is the counter's high
    /// byte); writing `$FF8201`/`$FF8203` resets `$FF820D` to zero (Hatari, EmuTOS, Steem SSE).
    /// </remarks>
    public uint VideoBase =>
        ((uint)_regs[0x201] << 16)
        | ((uint)_regs[0x203] << 8)
        | (uint)(_regs[0x20D] & 0xFE);

    // ---- the video counter --------------------------------------------------------------------

    /// <summary>
    /// The video counter's reload, at a line's start: the software base plus the line's own offset
    /// (`WLOCH`/`WLOCM`/`WLOCL`, sheet 15 — the STE's hard-scroll registers, which is why they are
    /// read-back pairs and why the address a line starts from is software-visible). Lines above the
    /// display never fetch, so they start at the base: `FRAME`'s reload value is the base itself
    /// (sheet 20 feeding sheets 11 and 15, study §5.3).
    /// <para>
    /// The first active line is the **current raster's** since #180: 39 in colour, 66 in high res. The
    /// colour constant here read line 66 as offset 27 and fetched a mono frame 27 lines' worth of
    /// bytes up into the screen.
    /// </para>
    /// </summary>
    void BeginVideoLine()
    {
        int offsetLines = _line - RasterNow.FirstActive;
        if (offsetLines < 0)
        {
            offsetLines = 0;
        }

        _lineBase = (VideoBase + (uint)(offsetLines * LineWidthBytes())) & 0xFFFFFF;
    }

    // ---- the sound counter --------------------------------------------------------------------

    /// <summary>
    /// `AdvanceSound` — one word per slot the internal half grants to `SREQ` (`SNDCLK`, sheet 17;
    /// the memo's "up to four words back to back" is the requester's, not the slot's).
    /// <para>
    /// **The grain, and why it is a grain**: in blanking this model has no per-slot event — for the
    /// same reason the refresh walk is arithmetic (design §12) — so a line in which `SREQ` stood is
    /// one granted slot here. Nothing on this machine raises `SREQ` at all: the requester, the
    /// four-word FIFO and the byte split are U401's (`research/gst-shifter-implementation.md` §3.7,
    /// #135), so the count is zero on every line of every run and the counter holds its reset
    /// value. When #135 lands the requester, this is the number it replaces with the slot cadence.
    /// </para>
    /// </summary>
    void AdvanceSound(int grantedSlots) =>
        _soundAddress = (_soundAddress + (uint)(2 * grantedSlots)) & SoundAddressMask;

    /// <summary>
    /// The word a granted slot delivers on <c>MD0–MD15</c>, read through the same path the video
    /// groups use: the counter is a 22-bit byte address whose low bit is the DRAM's, so bit 0 is
    /// cleared and the address handed on is even (`design/sound-path.md` §4.1, #372).
    /// </summary>
    ushort ReadSoundMemory(uint address) => ReadMemory(address & SoundAddressMask);

    // ---- the refresh counter ------------------------------------------------------------------

    /// <summary>
    /// The refresh walk as arithmetic on the tap: the steps a clock instant has seen, in the order
    /// the ten taps are wired — **tap 1 is `RA9`, tap 10 is `RA0`**, so the first stage drives the
    /// address register's most significant bit and the tenth drives its least (sheet 11, the carry
    /// chain read cell by cell). The value is a permutation of the steps, not an accumulator: two
    /// readings of the same instant cannot disagree, and no wake is owed.
    /// </summary>
    public static uint RefreshRowAt(long instant) => TapOrder((uint)((instant / RefreshStepTicks) & 0x3FF));

    /// <summary>
    /// `RA9`…`RA0` for a step: bit `k` of the walk drives `RA(9−k)`. One step therefore sets `RA9`,
    /// two set `RA8`, and 512 steps return the register to zero — the 1 024 states the ten stages
    /// have, of which the low nine are the bank's 512 rows.
    /// </summary>
    static uint TapOrder(uint steps)
    {
        uint address = 0;

        for (int stage = 0; stage < RefreshStages; stage++)
        {
            address |= ((steps >> stage) & 0x1) << (RefreshStages - 1 - stage);
        }

        return address;
    }

    /// <summary>
    /// One line's worth of the walk: the row the chain has reached. The steps between two lines are the
    /// walk's own arithmetic (32 a line) and nothing observes them; the anchored expiry and the store's
    /// charge live with the anchor, at the cadence the witness was built around.
    /// </summary>
    void AdvanceRefresh(long instant) => _refreshRow = RefreshRowAt(instant);
}
