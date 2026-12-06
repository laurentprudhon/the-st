// ============================================================================================
// Chips/Blitter.cs — U101, the ST Blitter: **the pads and the relay, and nothing behind them**
// (#163).
//
// WHAT THIS FILE IS NOT. There is no register file and no decode: `$FF8A00–$FF8A3F` keeps faulting
// in the System Control Unit's decode, because EmuTOS *finds* the blitter by that bus error and the
// AES then uses a blitter it must use (`design/blitter.md` §8). The decode flip is #165, the
// operation loop and the 64-access window are #164, and both inherit this surface.
//
// WHAT IT IS. The board's relay station, read off the drawing (`design/board-inventory.md` §3.2,
// `design/emulator-limitations.md` B3/B4): `BGI` 28 in from the CPU on `XCPUBG`, `BGO` 37 out to
// the System Control Unit's `BGI` on `XBLTBG`, `BGACK` 29 out to the CPU, `BGKI` 40 in from the
// System Control Unit's `BGACK`, and the chip's own request on `BR` 30, wired-OR with the GSTMCU's.
// A *station* in the chain, not a requester that bypasses it — which is why a disk burst's grant
// arrives at the memory controller through this chip.
//
// THE RELAY IS COMBINATIONAL, AND THAT IS THE DESIGN'S SENTENCE. `BGO` = `BGI` while this chip is
// not the master: it passes the grant on with no clock of its own and therefore **adds no wake**
// (`design/crossings.md` §5). A model that gave the pass-through a record would make every disk
// burst cost two more class-1 events than the catalogue counts — six per burst, never eight — and
// would put a scheduler entry between the CPU's grant and the memory controller's acknowledge,
// which the hardware does not have. So `Pads.Bgo` is a predicate, read where it lands.
//
// **The acknowledge's return is a tap.** `BGKI` 40 reads the same `BGACK` net the System Control
// Unit pulls (`U400.26`), which is what "the acknowledge comes back to it before it acknowledges
// the CPU" means on a wired-OR net. In #163 the chip never asserts `BGACK` — it has no `BUSY` and
// no window — so its own driver is silent and the net carries one master's level.
//
// The discrete board is this model's board. The later CA4003290 revision folds the blitter into
// `U400`; that machine exists, this model is not it, and the choice is written down here so the
// question does not return in six months (`the-st-virtual-chips`, ADR 0019 §2).
// ============================================================================================

namespace TheST.Machine.Chips;

/// <summary>
/// The Blitter (<c>U101</c>, <c>C101643</c>): a pad surface with the grant relay behind it. It has
/// no coroutine — nothing in it waits for anything until #164 gives it a window — so the machine
/// does not <c>Engine.Add</c> it, and its records are the two wired-OR nets' edges other chips move.
/// </summary>
public sealed class Blitter : Chip
{
    readonly BusGrant _grant;

    public Blitter(Engine engine, int id, BusGrant grant)
        : base(engine, id, "Blitter")
    {
        _grant = grant;
        Pads = new Pins(this);
    }

    public Pins Pads { get; }

    /// <summary>
    /// The chip's edge: five pads of the chain and the request's own. A pad is a *level* the engine's
    /// wires carry — never a view of the chip's insides — so a reader reads the same records the
    /// machine's other chips do (the same rule as the System Control Unit's surface, ADR 0015 §2).
    /// </summary>
    public sealed class Pins
    {
        readonly Blitter _chip;

        internal Pins(Blitter chip) => _chip = chip;

        BusGrant Grant => _chip._grant;

        /// <summary>
        /// `BR` (pad 30) — the chip's own request out, wired-OR with the System Control Unit's.
        /// **Silent in #163**: the request exists only with a window to spend it on (#164), so the
        /// pad answers the net's state for this driver, which is nothing.
        /// </summary>
        public bool BR => Grant.Br.AssertedBy(_chip.Id);

        /// <summary>`BGI` (pad 28) — the CPU's grant, in, on `XCPUBG`.</summary>
        public bool BGI => Grant.Bg.Level;

        /// <summary>
        /// `BGO` (pad 37) — the grant **relayed**, out, on `XBLTBG` to the System Control Unit.
        /// Combinational: the grant passes while this chip is not the master; a master consumes it.
        /// </summary>
        public bool BGO => BGI && !BGACK;

        /// <summary>
        /// `BGACK` (pad 29) — this chip's own acknowledge, out to the CPU. Only a master that took
        /// the bus asserts it, and this chip takes the bus only once it has a `BUSY` and a window
        /// (#164); the pad reads the wired-OR net's entry for this driver.
        /// </summary>
        public bool BGACK => Grant.Bgack.AssertedBy(_chip.Id);

        /// <summary>
        /// `BGKI` (pad 40) — the acknowledge coming **back** from the System Control Unit
        /// (`U400.26`), in. The same net this chip drives, so it reads the net's level: that is what
        /// makes the relay's acknowledge path a tap rather than a second wire.
        /// </summary>
        public bool BGKI => Grant.Bgack.Level;
    }
}
