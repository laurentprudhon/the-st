// ============================================================================================
// SystemControlUnit.AddressPath.cs — the multiplexed address: one decode, four owners, ten muxes
// (study §3.6, §5.1; sheets 20, 22, 23, 25; design/system-control-unit.md §4; #134, block 1).
//
// THE TABLE. The designer printed the whole address path on sheet 23, "MEMORY ADDR MUX 1 OF 3":
//
//      X  X  1  1   REF          (IXDMAB SADSEL REF ADDRSELB)
//      X  1  0  1   SOUND
//      X  0  0  1   VIDEO
//      1  X  X  0   CPU
//      0  X  X  0   DMA
//
// Read exactly: `ADDRSELB = 1` is the internal slot and inside it `REF = 1` wins over `SADSEL`;
// `ADDRSELB = 0` is the external slot and there `IXDMAB = 1` selects the CPU, `0` the DMA
// controller. Nothing in the table ranks internal against external — that is the phase
// (`SlotIsInternal`, the `TIME0` polarity), which is why the two halves of this decode are the two
// halves of the window and not a priority rule.
//
// A DECODE, NOT A PRIORITY. The printed order refresh → sound → video is not a ranking: `REFB` and
// `SNDEN` come out of one gate group gated by the same `ADDRSELB` (sheet 20, `PK020`/`PK023`/`PK030`
// and `PK015`/`PK017`), so the arms are complementary by construction and exactly one is live. The
// owner equation (`design/system-control-unit.md` §4) survives as a consequence. A model that
// ranked the arms would answer correctly on every slot the machine takes today and would be wrong
// only on a contested one — which is what `check-address-path`'s REF-over-SADSEL row is for.
//
// THE ATOMS. There are no mux objects here, and there will not be: sheet 25 read in full is one
// `MX41` cell, and the drawing-level netlist holds exactly **ten 4:1 muxes, one per `MAD` line**,
// all thrown by the same select — `MAD9` takes `RA9`, `VA9`, `MA9` and `A9` (pads `PN037`…). So
// changing the address bus's owner costs one select line and nothing else, and the ten cells are a
// comment rather than a class (`design/chips-silicon.md` §1: a function must be readable without
// the netlist, and its comment must name the sheet it implements).
//
// The four data inputs are the four owners and there are only four because two lanes share one
// wire: `RA` is the refresh row's ten taps, `VA` the video address, `MA` the sound address and `A`
// the bus address — which serves both the CPU and the DMA controller, because on an external slot
// the granted master *is* driving the bus (`IXDMAB` selects between lanes already distinguishable
// in time, not between two wires).
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    /// <summary>
    /// The five owners sheet 23's table can name. Values, never a bit pattern: the select is one
    /// line and the address is one of four wires, so the enum names the wire the muxes threw to.
    /// </summary>
    public enum AddressSource
    {
        /// <summary>`VA` — the video address counter (sheets 4, 12, 15): the internal slot while the display window is open.</summary>
        Video,

        /// <summary>`MA` — the sound address counter (sheet 17): the internal slot while `SREQ` is pending outside the window.</summary>
        Sound,

        /// <summary>`RA` — the refresh row's ten taps (sheet 11): the internal slot with nobody else claiming it.</summary>
        Refresh,

        /// <summary>`A` — the bus address, the CPU driving it: the external slot while no granted master asks.</summary>
        Cpu,

        /// <summary>`A` — the same wire, the granted master driving it (sheet 19): the external slot while `BGACK` is held.</summary>
        Dma,
    }

    /// <summary>
    /// Sheet 23's decode, in the table's own order. The four arguments are the four select terms the
    /// sheet prints — `ADDRSELB`, `REF`, `SADSEL` and `IXDMAB` — and the answer is the wire the ten
    /// `MX41` cells put on `MAD0–MAD9` (sheet 25). The `X` entries are the sheet's "don't care":
    /// `REF` wins over `SADSEL`, and on an external slot neither of them is consulted.
    /// </summary>
    public static AddressSource SourceFor(bool internalSlot, bool refresh, bool soundSelect, bool cpuSelect)
    {
        if (internalSlot)
        {
            //   X  X  1  1   REF
            //   X  1  0  1   SOUND
            //   X  0  0  1   VIDEO
            if (refresh)
            {
                return AddressSource.Refresh;
            }

            return soundSelect ? AddressSource.Sound : AddressSource.Video;
        }

        //   1  X  X  0   CPU
        //   0  X  X  0   DMA
        return cpuSelect ? AddressSource.Cpu : AddressSource.Dma;
    }

    /// <summary>
    /// `REF` — the refresh's select term, `ADDRSELB &amp; ~REFB` (sheet 20, `PK020`/`PK023`/`PK030`;
    /// `gstmcu.v:142`). `REFB = HDE1 | SREQ`: the row counter is filler, so it is selected only on an
    /// internal slot that neither the display window nor a sound request has claimed — which is
    /// precisely the "unused time slots" the April 1988 memo speaks of, and why the term cannot
    /// preempt anything (design §4 consequence 2).
    /// </summary>
    public static bool RefreshIsOwed(bool internalSlot, bool windowOpen, bool soundRequest) =>
        internalSlot && !windowOpen && !soundRequest;

    /// <summary>
    /// `SADSEL` — `SNDEN`'s decode, `~HDE1 &amp; SREQ` (sheet 20, `PK015`/`PK017`;
    /// `mcucontrol.v:95`): sound is enabled only outside the window, so the two request terms are
    /// complementary and a sounded slot is never a display slot.
    /// </summary>
    public static bool SoundIsEnabled(bool windowOpen, bool soundRequest) =>
        !windowOpen && soundRequest;

    /// <summary>
    /// The owner of the address at an instant, from the chip's own state and its two request levels.
    /// The class is the phase's (`TIME0`'s polarity, never a schedule); the window is this chip's
    /// registered copy of `HDE1`; the two requests are sampled pins. This is the only place the four
    /// select terms exist outside a net, and the live path the ten muxes see.
    /// </summary>
    public AddressSource SourceAt(long instant)
    {
        bool internalSlot = SlotIsInternal(instant);
        bool windowOpen = _de;                    // HDE1, the registered horizontal window
        bool soundRequest = Pads.SREQ;            // SREQ, Sound's refill request

        // `IXDMAB` is the external slot's owner select, and after #163 it is *the bus's ownership*:
        // the CPU answers only while it holds the bus, and the granted master answers while it holds
        // `BGACK` (ADR 0019 §1, §4). It used to read `!RDY`, which was the same answer only because
        // the burst was performed behind a silent request; the burst is a real transfer now, and the
        // term that says who owns the bus is the acknowledge — any driver's, because this chip sees
        // the net and not only its own pin (`U400.BGACK` 26 is an output; the blitter's acknowledge
        // is on the same wired-OR net).
        bool busHeld = (Engine.ValueAt(Wires.Bgack, instant) & 0x0001) != 0;
        bool cpuSelect = !busHeld;

        return SourceFor(
            internalSlot,
            RefreshIsOwed(internalSlot, windowOpen, soundRequest),
            SoundIsEnabled(windowOpen, soundRequest),
            cpuSelect);
    }

    /// <summary>
    /// The bank select `CAS` waits on, as a function of the source: `CAS0L = ~(TIME2 &amp; LCYCSELB &amp;
    /// RAM1A &amp; VOS)` (sheet 22, pads `PM002`/`PM019`/`PM024`). It is stated on the source and never on
    /// the phase, because the equation carries **no `ADDRSEL` term**: `CasIsAsserted` answers true in
    /// a refresh slot exactly as in a video one, and a model that "fixed" the phase decode to make
    /// refresh CAS-less would break every cycle the chart draws. Sheet 49 draws the shape — `CAS` in
    /// every cycle but the refresh one (the memo's "RAS only") — and sheet 22's `VOS` is the term it
    /// drops, a registered video-active net this model does not invent a formula for (study §5.1's
    /// `inferred` reading is recorded there rather than here).
    /// </summary>
    public static bool BankSelectIsAsserted(AddressSource source) =>
        source != AddressSource.Refresh;

    // ---- the address the muxes throw to ------------------------------------------------------

    /// <summary>
    /// The bus's `A` lanes, as the last exchange carried them: on an external slot the ten muxes pass
    /// the CPU's address — or the granted master's — straight through (sheet 19), so there is no
    /// value in this chip to keep. This is the pin read back, and it is why the two external rows of
    /// the table answer one address rather than two.
    /// </summary>
    uint _busAddress;

    /// <summary>
    /// The address the ten 4:1 muxes put on `MAD0–MAD9` for a source (sheet 25, `MAD9`'s `PN037` read
    /// in full and the other nine symmetric): `RA` the refresh row's taps, `VA` the video counter,
    /// `MA` the sound counter, `A` the bus. Every internal value is a counter this chip steps; the
    /// external one is the wire's, because the master driving it *is* the bus.
    /// </summary>
    public uint AddressFor(AddressSource source) => source switch
    {
        AddressSource.Video => VideoAddressAt(Clock),
        AddressSource.Sound => _soundAddress,
        AddressSource.Refresh => _refreshRow,
        _ => _busAddress,
    };
}
