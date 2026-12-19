// ============================================================================================
// BusGrant.cs — the bus's ownership nets and their resolvers (ADR 0019 §1–§3; `crossings.md` §5;
// #163).
//
// THE CHAIN. `design/board-inventory.md` §3.2 reads it off the drawing: the CPU's `BR` 10 joins
// `U400.29` and `U101.30` on one **wired-OR** net; the CPU's grant leaves on `BG` 11 for
// `U101.BGI` 28, which relays it on its own pad `BGO` 37 to the System Control Unit's `BGI` 28
// (`XCPUBG` then `XBLTBG` — two segments, one crossing); and the acknowledge, `BGACK` 12, is
// wired-OR from `U101.29` and `U400.26`, which is why the System Control Unit's acknowledge is
// tapped by the relay on `BGKI` 40 before the blitter drives the CPU's pin.
//
// THE RESOLVERS, and what each one is allowed to be:
//   * `BR` is a **level**: an OR over the drivers that pull it in the instant, which is what an
//     open-collector net does. Two requesters pulling is normal — the design's own politeness rule
//     exists because both can (`canRequest` waits while `BR` is up). The record's value is the
//     resolved level, so the record is the same whichever driver goes first (ADR 0007's sentence).
//   * `BGACK` is **exclusive**: exactly one master may acknowledge at a time. Two devices pulling
//     it in one instant is a **reported conflict** — ADR 0007's rule for a resolver with two
//     asserted writers — never a silently arbitrated win.
//   * a driver id the net does not declare is a conflict too: the board has two, and a third
//     asserted driver is either a wiring error or a chip reaching a net it is not on.
//
// The conflict is *reported in the trace*: the record's bit 15 is raised and the count is kept.
// Nothing here arbitrates, ranks or waits — the CPU's own unit (ADR 0019 §4) is the only place a
// grant is decided, and it is decided by the manual's state machine, not by this file.
//
// WHO DROVE. The resolver holds one `bool` per declared driver, and a driver moves only its own
// entry (`Drive` takes the chip). So "who pulled it" is the writers' own state, not a second copy
// of the net's level — which is what makes the conflict countable at all.
// ============================================================================================

namespace TheST.Machine;

/// <summary>
/// The grant chain's nets: <c>BR</c> and <c>BGACK</c> wired-OR with two drivers each, <c>BG</c> point
/// to point. One instance per machine, held by <see cref="Machine.Grant"/>.
/// </summary>
public sealed class BusGrant : IBusView
{
    /// <summary>The conflict lane of a wired-OR record's value (ADR 0007: reported, not arbitrated).</summary>
    public const ushort ConflictLane = 0x8000;

    /// <summary>
    /// One net. A wired-OR is an OR over the declared drivers in the instant; the record is written
    /// when the *level* moves, by the driver whose edge moved it, so two requesters collapsing into
    /// one value leave one record and not two.
    /// <para>
    /// <paramref name="mask"/> is the lanes every record on the net drives. The grant chain's two nets
    /// take the whole word; `/RESET` (#239) takes its one lane, `0x0001`, because that is what the wire
    /// carried before it had a resolver and the mask is folded into the digest — a net that changed it
    /// would move every golden of a run that touches it.
    /// </para>
    /// </summary>
    public sealed class WiredOr
    {
        readonly Engine _engine;
        readonly int[] _drivers;
        readonly bool[] _pulled;
        readonly bool _exclusive;
        readonly ushort _mask;
        bool _level;

        internal WiredOr(Engine engine, Channel channel, bool exclusive, ushort mask, params int[] drivers)
        {
            _engine = engine;
            Channel = channel;
            _exclusive = exclusive;
            _mask = mask;
            _drivers = drivers;
            _pulled = new bool[drivers.Length];
        }

        public Channel Channel { get; }

        /// <summary>The net's level: the OR of the drivers' own states.</summary>
        public bool Level => _level;

        /// <summary>Declared drivers — the board's two, never a number a chip chooses.</summary>
        public int DriverCount => _drivers.Length;

        /// <summary>Instants at which the net was pulled by more devices than the board allows.</summary>
        public long Conflicts { get; private set; }

        /// <summary>The last instant the resolver named a conflict, or −1.</summary>
        public long LastConflictAt { get; private set; } = -1;

        public bool AssertedBy(int driver)
        {
            int slot = Index(driver);
            return slot >= 0 && _pulled[slot];
        }

        /// <summary>How many declared drivers pull the net now (an OR's terms, counted).</summary>
        public int Pullers
        {
            get
            {
                int count = 0;
                foreach (bool pull in _pulled)
                {
                    if (pull)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>
        /// One device pulls or releases its own lane. The record is the level's edge; the conflict is
        /// the instant two devices hold the net at once on a net the board gives one master.
        /// </summary>
        public void Drive(Chip driver, long instant, bool asserted) => Drive(driver.Id, driver, instant, asserted);

        /// <summary>
        /// A driver id the net does not declare: a bench reaches a net through this, and the machine
        /// never does — an undeclared id pulling is reported as a conflict and changes no level.
        /// </summary>
        public void Drive(int driver, Chip author, long instant, bool asserted)
        {
            int slot = Index(driver);
            if (slot < 0)
            {
                Conflict(author, instant);
                return;
            }

            if (_pulled[slot] == asserted)
            {
                return;
            }

            _pulled[slot] = asserted;

            bool conflict = asserted && _exclusive && Pullers > 1;
            if (conflict)
            {
                Conflicts++;
                LastConflictAt = instant;
            }

            bool level = Pullers > 0;
            if (level == _level && !conflict)
            {
                return;
            }

            _level = level;
            Report(author, instant, (ushort)((level ? 1 : 0) | (conflict ? ConflictLane : 0)));
        }

        int Index(int driver)
        {
            for (int slot = 0; slot < _drivers.Length; slot++)
            {
                if (_drivers[slot] == driver)
                {
                    return slot;
                }
            }

            return -1;
        }

        void Conflict(Chip author, long instant)
        {
            Conflicts++;
            LastConflictAt = instant;
            Report(author, instant, (ushort)((_level ? 1 : 0) | ConflictLane));
        }

        void Report(Chip author, long instant, ushort value) =>
            _engine.Write(author, instant, Channel, _mask, value);
    }

    /// <summary>
    /// A point-to-point net: one declared driver per segment and no resolver. `BG` is the CPU's
    /// alone on the first segment; the relay's second segment is a pad (`U101.BGO`), read where it
    /// lands rather than recorded, because a combinational relay adds no wake (`crossings.md` §5).
    /// </summary>
    public sealed class PointToPoint
    {
        readonly Engine _engine;
        bool _level;

        internal PointToPoint(Engine engine, Channel channel)
        {
            _engine = engine;
            Channel = channel;
        }

        public Channel Channel { get; }

        public bool Level => _level;

        public void Drive(Chip driver, long instant, bool asserted)
        {
            if (_level == asserted)
            {
                return;
            }

            _level = asserted;
            _engine.Write(driver, instant, Channel, 0xFFFF, (ushort)(asserted ? 1 : 0));
        }
    }

    internal BusGrant(Engine engine, int scuId, int blitterId)
    {
        Br = new WiredOr(engine, Wires.Br, exclusive: false, mask: 0xFFFF, scuId, blitterId);
        Bg = new PointToPoint(engine, Wires.Bg);
        Bgack = new WiredOr(engine, Wires.Bgack, exclusive: true, mask: 0xFFFF, blitterId, scuId);
    }

    /// <summary>`BR` — wired-OR: the System Control Unit pulls it on `RDY`'s behalf, the Blitter on its own.</summary>
    public WiredOr Br { get; }

    /// <summary>`BG` — the CPU's grant, point to point on `XCPUBG`.</summary>
    public PointToPoint Bg { get; }

    /// <summary>`BGACK` — wired-OR and exclusive: the Blitter's own acknowledge, or the System Control Unit's.</summary>
    public WiredOr Bgack { get; }

    // ---- IBusView: the grant chain as the debugger reads it (live, no copy) ------------------------

    bool IBusView.Br => Br.Level;
    bool IBusView.Bg => Bg.Level;
    bool IBusView.Bgack => Bgack.Level;
    bool IBusView.ScuRequests => Br.AssertedBy(Machine.ScuId);
    bool IBusView.BlitterRequests => Br.AssertedBy(Machine.BlitterId);
    bool IBusView.ScuAcknowledges => Bgack.AssertedBy(Machine.ScuId);
    bool IBusView.BlitterAcknowledges => Bgack.AssertedBy(Machine.BlitterId);
    long IBusView.Conflicts => Br.Conflicts + Bgack.Conflicts;
}
