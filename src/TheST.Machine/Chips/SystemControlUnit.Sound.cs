// ============================================================================================
// SystemControlUnit.Sound.cs — the sound channel: `SCNTL`, the frame's base and top, the counter
// it walks, and the three pins the channel leaves by (#135, block 2; April 1988 memo,
// `research/gstmcu-silicon-implementation.md` §4; sheet 17).
//
// **The memo's four sentences, which are the falsifiers.**
//
//   1. "A frame boundary occurs when the sound address counter value equals the value in the frame
//      top register." — the boundary is an equality against the counter (`AtSoundBoundary`), not a
//      counter expiry, so a `top` written mid-frame cannot move the frame in progress.
//   2. "The frame base and top registers can be written at any time. Their values only have effect
//      at frame boundaries." — the software's three bytes are a *pending* pair; `_soundFrameBase`/
//      `_soundFrameTop` are the ones the counter walks, latched at a boundary.
//   3. "When SCNTL bit 0 is low (sound off), the logic is held in a frame boundary condition so
//      that values written to the frame base and top registers before sound is enabled are
//      effective immediately." — so `AtSoundBoundary` is true while the channel is off, and a
//      write to base or top while it is off reaches the frame at once.
//   4. "SINT: go high for 480 ns following the detection of a frame boundary." — a pulse, not a
//      level: two records on `Wires.SoundFrameEnd`, 480 ns apart, and the MFP sees the same line on
//      `GPIP7` at once and on `TAI` 128 ticks later (`design/timers-and-events.md` §1, #137).
//
// **Where the detection happens, and why it is not "every instant".** `AtSoundBoundary` is the
// predicate the memo states and it is evaluated continuously — but a *detection* needs the counter
// to have moved, and the counter moves only when the address path gives it a slot: on an internal
// slot outside the display window while `SREQ` stands (`SADSEL = ~HDE1 & SREQ`, sheet 20). So the
// boundary action (latch the values, reload the counter, pulse `SINT`) runs where the chip next
// looks, at the granted slot — one detection per grant, which is the only clock this channel has.
// A model that fired on the predicate alone would pulse for ever on a channel enabled with
// `top == count`, and the machine would never leave that instant.
//
// **The counter's grain is the slot, not the line.** `AdvanceSound` used to take one word a line
// (`Pads.SREQ ? 1 : 0` at the line start) because blanking had no per-slot event here. It has one
// now: `SoundSlot` serves one word per granted slot, asserts `SLOAD` at `SoundLoadStrobe(slot)` —
// the same cell as `DCYC`, one phase after `TIME1` (sheet 21, study §5.2) — and steps the counter
// once. The requester itself (U401's four-word FIFO, the byte split, "up to four words back to
// back") is **not** this chip's and not built: `SREQ` is an input, and this file is its consumer.
//
// **A frame boundary with nothing to play.** Base equal to top with the repeat bit clear turns the
// channel off without a pulse: measured on a real STE by the vendored oracle, whose comment names
// the title that relies on it (`hatari/src/dmaSnd.c:471`, "Amberstar cracktro"). The repeat bit's
// absence otherwise means one-shot playback: the channel stops at the boundary, which is that same
// bit cleared in `SCNTL`.
//
// **Model choices, named rather than decided silently** (`design/chips-silicon.md` §1, and every
// one is a row of that document's list):
//
//   · The counter steps **on the grant**, not on the load. The RTL clocks it when the slot is
//     granted and the memo's `SLOADB` wording ("latch on the rising edge") is consistent with the
//     word arriving in the same slot; which of the two the part does is the study's §7 q2 and its
//     experiment §8.3 (poll `$FF8909/0B/0D` between two refills) — `unknown`, and the difference is
//     one slot's address, unobservable to any software this machine can run today.
//   · The register bytes are latches and read back as written; the **effective** values are masked
//     to the counter's 21 bits and word-aligned. Hatari masks the stored high byte instead
//     (`DMA_MaskAddressHigh`); no software in the corpus reads these registers back.
//   · The gate is `HDE1`, the window this chip registers. The memo distinguishes horizontal from
//     composite blanking (sound takes slots only in horizontal blanking); sheet 20's `SADSEL`
//     carries no second term, and the vertical-blanking silence the memo describes is the
//     requester's own behaviour — U401's, named in `design/crossings.md` §2 and left to its ticket.
//   · An enable that ends a held boundary reloads the counter from the frame's base and does **not**
//     pulse `SINT`: the memo's pulse follows the *detection* of a boundary, and a condition that
//     was already held is not a transition. A spurious edge there would also count a Timer A event
//     software never scheduled.
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    // ---- the register block's cells for this channel (the memo's own map) --------------------

    /// <summary>`SCNTL` — `$FF8901`: bit 0 enable (0 = off, the reset state), bit 1 repeat at a frame end.</summary>
    const int SoundControlCell = 0x901;

    const uint SoundControlAddress = 0xFF8901;
    const uint SoundBaseHighAddress = 0xFF8903;
    const uint SoundBaseMidAddress = 0xFF8905;
    const uint SoundBaseLowAddress = 0xFF8907;
    const uint SoundCountHighAddress = 0xFF8909;
    const uint SoundCountMidAddress = 0xFF890B;
    const uint SoundCountLowAddress = 0xFF890D;
    const uint SoundTopHighAddress = 0xFF890F;
    const uint SoundTopMidAddress = 0xFF8911;
    const uint SoundTopLowAddress = 0xFF8913;

    /// <summary>
    /// The counter's width: 21 bits (`SFTH`/`SFTM`/`SFTL`, sheet 17) — 2 MB, which is every byte a
    /// 1040STE has and every byte its frame registers can name.
    /// </summary>
    public const uint SoundAddressMask = 0x1FFFFF;

    /// <summary>
    /// `SINT`'s width: the memo's 480 ns is 15.36 ticks of the 32 MHz master, so the pulse is
    /// 15 ticks — 468.75 ns, the nearer grid point, and the width the `IPL`-side trace records.
    /// </summary>
    public const int SoundInterruptTicks = 15;

    // ---- the frame the counter walks (the *effective* pair, latched at a boundary) -----------

    uint _soundFrameBase;
    uint _soundFrameTop;

    /// <summary>The boundary pulse's release instant, or -1 when the line is at rest.</summary>
    long _sintReleaseAt = -1;

    /// <summary>The window whose internal slot the sound counter has already been served in.</summary>
    long _soundWindow = -1;

    /// <summary>`SCNTL` as software reads it back: bit 0 playing, bit 1 repeat.</summary>
    public byte SoundControl => _regs[SoundControlCell];

    /// <summary>Bit 0 of `SCNTL`: the channel fetches, and a boundary can be detected.</summary>
    public bool SoundEnabled => (SoundControl & 0x01) != 0;

    /// <summary>Bit 1 of `SCNTL`: a boundary starts the frame again instead of stopping the channel.</summary>
    public bool SoundRepeats => (SoundControl & 0x02) != 0;

    /// <summary>
    /// The memo's predicate, evaluated continuously: the counter stands at the frame's top — or the
    /// channel is off, which holds the logic in a boundary condition (memo sentence 3).
    /// </summary>
    public bool AtSoundBoundary => !SoundEnabled || _soundAddress == _soundFrameTop;

    /// <summary>The base the counter walks — the *latched* pair, not the registers' pending bytes.</summary>
    public uint SoundFrameBase => _soundFrameBase;

    /// <summary>The top the boundary is detected against — the *latched* pair.</summary>
    public uint SoundFrameTop => _soundFrameTop;

    /// <summary>Frame boundaries detected since reset: one `SINT` pulse each (except a bare stop).</summary>
    public long SoundInterrupts { get; private set; }

    /// <summary>Words fetched for the channel — one per granted slot, the counter's own clock.</summary>
    public long SoundFetches { get; private set; }

    /// <summary>
    /// The three byte latches software writes, as a 21-bit word address: `$FF8903/05/07` for the
    /// base and `$FF890F/11/13` for the top. The low bit is the DRAM's, not the register's — the
    /// memo's "first word of the data" — so it is cleared on the value the frame uses.
    /// </summary>
    public uint SoundBaseRegister =>
        (((uint)_regs[0x903] << 16) | ((uint)_regs[0x905] << 8) | (_regs[0x907] & 0xFEu)) & SoundAddressMask;

    public uint SoundTopRegister =>
        (((uint)_regs[0x90F] << 16) | ((uint)_regs[0x911] << 8) | (_regs[0x913] & 0xFEu)) & SoundAddressMask;

    // ---- the decode -------------------------------------------------------------------------

    /// <summary>
    /// The memo's ten addresses, and nothing else in the page: `SCNTL` at `$FF8901`, base at
    /// `$FF8903/05/07`, count at `$FF8909/0B/0D` (**read only** — "the current value of the sound
    /// address counter"), top at `$FF890F/11/13`. Every other byte of `$FF8900–$FF89FF` is not on
    /// the memo's map and keeps the block's own behaviour (a latch nothing reads back).
    /// <para>
    /// A byte access is the only one the 68000 can make to these odd addresses, so `size` plays no
    /// part and the lane is already in `address` (the caller puts it back). A load answers the
    /// register's byte — or, for the count, the running counter's — and a store lands where the
    /// memo draws a `W` (nowhere for the count).
    /// </para>
    /// </summary>
    bool AccessSoundChannel(long instant, uint address, bool isWrite, ref ushort data, ushort writeValue)
    {
        switch (address)
        {
            case SoundControlAddress:
            case SoundControlAddress & ~1u:
                // **`$FF8900` is the same register's word**, and a word access there is not a curiosity:
                // `clr.w $FF8900` is a read-modify-write on the 68000, so TOS 1.62's own boot reads SCNTL
                // before it clears it (`bios/startup.S:536`, the STE's microwire setup) — with the byte-only
                // case, that read reached the hole rule and the STE's OS bus-errored before its desktop
                // (#294, measured `R ff8900 size 1 pc e002f6`). A byte write still lands the byte; a word
                // read answers the byte register the way the 8-bit register on a 16-bit bus reads.
                // D6 — the same switch arm answers a *byte* access at the even base $FF8900 too,
                // where both oracles list $FF8900 as a SIZE_WORD register; the arm is shared because
                // #294 needed the word base for the `clr.w` RMW, and splitting byte from word there
                // would add a size test with no user in the corpus. Named divergence D6.
                if (isWrite)
                {
                    WriteSoundControl(instant, (byte)(writeValue & 0xFF));
                }
                else
                {
                    data = SoundControl;
                }

                return true;

            case SoundBaseHighAddress:
            case SoundBaseMidAddress:
            case SoundBaseLowAddress:
            case SoundTopHighAddress:
            case SoundTopMidAddress:
            case SoundTopLowAddress:
                if (isWrite)
                {
                    _regs[address - 0xFF8000] = (byte)(writeValue & 0xFF);
                    RegisterWrites++;

                    // the held boundary condition's other half: while the channel is off, a value
                    // written now is the frame's at once (the memo's "effective immediately")
                    if (!SoundEnabled)
                    {
                        LatchSoundFrame();
                    }
                }
                else
                {
                    data = _regs[address - 0xFF8000];
                }

                return true;

            case SoundCountHighAddress:
            case SoundCountMidAddress:
            case SoundCountLowAddress:
            {
                if (isWrite)
                {
                    return true;   // no `W` on the memo's map: the counter is read only
                }

                int shift = address == SoundCountHighAddress ? 16 : address == SoundCountMidAddress ? 8 : 0;
                data = (ushort)((_soundAddress >> shift) & 0xFF);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A store to `SCNTL`. Two edges matter: the enable's rise ends the held boundary condition —
    /// the frame's value takes effect at once and the counter starts from its base — and a repeat
    /// bit cleared while the channel plays is simply the next boundary's rule.
    /// </summary>
    void WriteSoundControl(long instant, byte value)
    {
        bool wasEnabled = SoundEnabled;
        _regs[SoundControlCell] = value;
        RegisterWrites++;

        // The requester's ask is gated by this bit, so the edge is told to the chip that owns it:
        // `SREQ` is a wire it publishes, and a wire is the only level this chip can subscribe to.
        _machine.Sound.ChannelEnabled(instant, SoundEnabled);

        if (wasEnabled || !SoundEnabled)
        {
            return;
        }

        // the rise: the logic leaves a held boundary, so the frame the software programmed is the
        // frame from this instant
        LatchSoundFrame();
        _soundAddress = _soundFrameBase;
        StopIfNothingToPlay();
    }

    /// <summary>The base and top the counter uses, taken from the registers' latches.</summary>
    void LatchSoundFrame()
    {
        _soundFrameBase = SoundBaseRegister;
        _soundFrameTop = SoundTopRegister;
    }

    /// <summary>
    /// `top == base` with no repeat: the part stops at once and raises no frame-end pulse (measured
    /// on a real STE, `hatari/src/dmaSnd.c:471`'s note and the title it names).
    /// </summary>
    void StopIfNothingToPlay()
    {
        if (_soundFrameBase == _soundFrameTop && !SoundRepeats)
        {
            _regs[SoundControlCell] &= 0xFE;
            _machine.Sound.ChannelEnabled(Clock, false);
        }
    }

    // ---- the slot service: the counter's clock ----------------------------------------------

    /// <summary>
    /// The next granted slot's strobe, at or after the chip's clock — and **never in the past**,
    /// which is the trap: a request that arrives four phases into a window must wait for the next
    /// one, or the event loop re-serves an instant it has already passed. The instant is `SLOAD`'s
    /// own, one phase after `TIME1` (sheet 21), and one word a window is one word a bus cycle.
    /// </summary>
    long SoundSlotAt()
    {
        long window = (Clock - StrobePhase + CycleTicks - 1) / CycleTicks;

        if (window == _soundWindow)
        {
            window++;
        }

        return (window * CycleTicks) + StrobePhase;
    }

    /// <summary>`SLOAD`'s offset inside the window: one phase after `TIME1` (`Time1 + 1`, sheet 21).</summary>
    const int StrobePhase = Time1 + 1;

    /// <summary>
    /// One granted slot: the counter's clock (`SNDCLK`, sheet 17). The boundary is checked against
    /// the counter *before* it moves — the memo's equality — and the word the slot holds is then the
    /// frame's next one, announced by `SLOAD` at the instant the sheet's `NA3(TIME1, ADDRSELB, SNDEN)`
    /// cell asserts.
    /// </summary>
    void SoundSlot(long instant)
    {
        _soundWindow = (instant - StrobePhase) / CycleTicks;

        if (AtSoundBoundary)
        {
            SoundBoundary(instant);

            if (!SoundEnabled)
            {
                // the boundary stopped the channel: the slot fetched nothing
                return;
            }
        }

        // The word the slot put on MD0–MD15. Read *before* the counter moves: the address names the
        // word this slot is delivering, and `AdvanceSound` is the next slot's.
        ushort word = ReadSoundMemory(_soundAddress);

        AdvanceSound(1);
        SoundFetches++;

        // `SLOAD` — the sound port latches the memory data on the rising edge of this strobe, so the
        // record carries the **word the slot fetched**: the requester's FIFO is written from this
        // value, and one record per word is the crossing (the group's four words are four records on
        // `md`; this one is the sound port's whole transfer, `design/sound-path.md` §4.1).
        Write(instant, Wires.SoundLoad, 0xFFFF, word);
    }

    /// <summary>
    /// The frame's end, at the instant the counter reached the top: the pending pair becomes the
    /// frame, the counter reloads, and `SINT` rises for 480 ns — released by its own record, so the
    /// pulse is an event the chip wakes for and not a level the trace shows as one slot.
    /// </summary>
    void SoundBoundary(long instant)
    {
        LatchSoundFrame();
        _soundAddress = _soundFrameBase;

        bool empty = _soundFrameBase == _soundFrameTop;

        // the repeat bit: without it the channel stops at the boundary, so the frame the boundary
        // starts is never fetched — and an empty frame with no repeat is the part's "stops at once,
        // no frame-end pulse" (dmaSnd.c:471, and the title it names)
        if (!SoundRepeats)
        {
            _regs[SoundControlCell] &= 0xFE;
            _machine.Sound.ChannelEnabled(instant, false);

            if (empty)
            {
                return;
            }
        }

        SoundInterrupts++;
        Write(instant, Wires.SoundFrameEnd, 0x0001, 0x0001);
        _sintReleaseAt = instant + SoundInterruptTicks;
    }

    /// <summary>
    /// The pulse's trailing edge: `SINT` back to idle, which is the transition the MFP's `TAI` sees
    /// 128 ticks behind the rise (the 74LS164, `design/timers-and-events.md` §1).
    /// </summary>
    void ReleaseSoundInterrupt(long instant)
    {
        Write(instant, Wires.SoundFrameEnd, 0x0001, 0x0000);
        _sintReleaseAt = -1;
    }
}
