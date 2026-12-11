namespace TheST.Machine.Cpu;

/// <summary>
/// The instruction scripts: one method per microcode script, written in the elementary operations of
/// <c>M68000.Micro.cs</c> and in the microcode's own order (ticket #78).
///
/// <para>
/// The expansion source is the generated C++ for the same opcode shape —
/// <c>python3 research/vendor/m68000/m68000gen.py sdf research/vendor/m68000/m68000.lst out.cpp</c>
/// then <c>void m68000_device::or_l_dd_ais_df()</c> — and the verdict is the corpus record's own
/// transaction list. Each method's comment names the states it expands in order, so the three things
/// this file exists to get right can be read off it: <b>how many reads and writes</b>, <b>where the
/// one idle run sits</b>, and <b>when a register write commits</b>.
/// </para>
///
/// <para>
/// The families are ported one at a time and the decode's own **scripted terms** are the port's ledger
/// (<c>M68000.Decode.cs</c>, "the scripted terms"): a family is scripted when a term there routes its
/// word here and its entry in <c>M68000.Timing.cs</c> is gone, because a script carries its own clocks. <b>OR.l was the first</b>; the two-operand longs
/// followed (AND, EOR, ADD, SUB, CMP) and their address-register forms (ADDA, SUBA, CMPA). All of
/// them are the <em>same</em> state blocks: the operand's two words, three destination tails, and the
/// shape's closing idle run — so a family is a dispatch (<see cref="AluLongShapeAsync"/>) and an
/// <see cref="AluLong"/> value, not a copy.
/// </para>
/// </summary>
public sealed partial class M68000
{
    // =========================================================================================
    // The two-operand longs — `or/and/eor/add/sub .l` in both directions, and ADDA/SUBA/CMPA
    // =========================================================================================

    /// <summary>
    /// "direction: 0 = EA→Dn, 1 = Dn→EA" (§4).
    /// The dispatch of one line's family: the line picks the ALU's operation, the opmode picks where
    /// the result goes — a data register (<c>&lt;ea&gt;,Dn</c>), memory (<c>Dn,&lt;ea&gt;</c>) or an
    /// address register (<c>ADDA</c>/<c>SUBA</c>). Line B carries three scripts and is the one line
    /// whose opmode is not enough: CMP reads and sets flags, CMPA does the same against <c>An</c>, and
    /// EOR writes.
    /// </summary>
    async SimTask AluLongAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);

        switch (op >> 12)
        {
            case 0x8:
                await AluLongShapeAsync(op);
                return;

            case 0x9:
                await AluLongShapeAsync(op);
                return;

            case 0xC:
                await AluLongShapeAsync(op);
                return;

            case 0xD:
                await AluLongShapeAsync(op);
                return;

            case 0xB:
                if (((op >> 6) & 0x7) == 6)
                {
                    await AluLongShapeAsync(op);                   // eor_l_dd_<shape>
                }
                else
                {
                    await CompareLongAsync(op);                   // cmp_l_<shape>_dd / cmpa_l_<shape>_ad
                }

                return;
        }
    }

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// One family in its three directions. The operand's read block is shared by all of them; only the
    /// tail differs, and `ADD.l An,Dn` (mode 1) is the shape OR.l does not have.
    /// </summary>
    async SimTask AluLongShapeAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);
        int opmode = (op >> 6) & 0x7;
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        if (opmode == 2)                                   // <ea>, Dn — the destination is a data register
        {
            uint? source = await ReadLongSourceAsync(mode, reg);
            if (source is null)
            {
                return;
            }

            await AluIntoRegisterAsync(Decode.DestinationFile(op), rx, row, source.Value,
                                       clocks: ClosingIdleClocks(mode, reg));
            return;
        }

        if (opmode == 6)                                   // Dn, <ea>
        {
            if (mode == 0)                                 // eor_l_dd_ds — the destination is a *register*
            {
                if (row != AluRow.R13)                     // only EOR has this form: row 13's Dn,Dn
                {
                    return;
                }

                // roal1..roal4
                await AluIntoRegisterAsync(Decode.DestinationFile(op), reg, row, _d[rx], clocks: 4);
                return;
            }

            if (mode == 1 || (mode == 7 && reg > 1))
            {
                return;                                    // nothing alterable in memory here
            }

            uint? address = await ReadLongEaAsync(mode, reg);
            if (address is null)
            {
                return;
            }

            await AluIntoMemoryLongAsync(_d[rx], address.Value, row);
            return;
        }

        // opmode 7 — ADDA.l / SUBA.l: the destination is an address register and the flags do not move
        uint? operand = await ReadLongSourceAsync(mode, reg);
        if (operand is null)
        {
            return;
        }

        await AluIntoRegisterAsync(Decode.DestinationFile(op), rx, row, operand.Value,
                                   clocks: ClosingIdleClocks(mode, reg));
    }

    /// <summary>
    /// "a microinstruction costs two clocks" (§6.1).
    /// The shape's closing idle run: two micro-states (4 clocks) for a source that misses the bus —
    /// a data or address register direct, an immediate — and one (2 clocks) for a memory operand.
    /// </summary>
    static int ClosingIdleClocks(int mode, int reg) => mode <= 1 || (mode == 7 && reg == 4) ? 4 : 2;

    // ---- the operand's two words, one block per EA shape ------------------------------------

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// adrl1, adrl2 — a long operand at an address: the high word, then the low one. The high word is
    /// what the script latches into <c>m_alub</c>/<c>m_alue</c>; the low one stays in <c>m_dbin</c>.
    /// </summary>
    /// <remarks>
    /// The PC-relative shapes use <see cref="ReadLongOperandFromStreamAsync"/> instead: their first
    /// word carries the instruction stream's bus status.
    /// </remarks>
    async SimTask ReadLongOperandAsync(uint address)
    {
        // adrl1, adrl2 — the operand's two words, each state one read (`microcode-walk.py --op 8090`).
        // The two source classes that rename the pair are named here too, where the reads are: `ablw3`
        // is the first read of an absolute source and `pinl1`…`pinl3` the post-increment's (its latch in
        // `pinl2`, its read in `pinl3`, its register commit `ReadLongEaAsync`'s).
        //
        //   ours: adrl2's latch (`m_alub = m_dbin; m_alue = m_dbin`) is bound to the *first* read's
        //   result here, because that read is what fills `m_dbin`; the adder's moves are the derivation's.
        //
        // adrl1 (00b)  m_aob = m_da[ry]; m_au = m_da[ry] + 2; alu_and(m_dbin, 0xffff); read at m_aob  4
        // ablw3 (008)  m_aob = m_au; m_au = m_au + 2; alu_and(m_dbin, 0xffff); read at m_aob          4
        // pinl1 (00f)  m_aob = m_da[ry]; m_au = m_da[ry] + 2; alu_and(m_dbin, 0xffff); read at m_aob  4
        _alub = await ReadWordAsync(address);              // adrl1 — m_dbin -> m_alub, m_alue
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // adrl2 (005)  m_aob = m_au; m_alub = m_dbin; m_alue = m_dbin; m_at = m_au; m_au = m_pc + 2;
        //              read at m_aob                                                                  4
        // pinl2 (21a)  m_aob = m_au; m_alub = m_dbin; m_alue = m_dbin; m_at = m_au; m_au = m_au + 2   0
        // pinl3 (21b)  m_da[ry] = m_au; m_au = m_pc + 2; read at m_aob                                4
        _dbin = await ReadWordAsync(address + 2);          // adrl2 — m_dbin
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// adsl2, adsl3 as the PC-relative shapes read them — the high word with the instruction stream's
    /// bus status (<see cref="ReadOperandProgramAsync"/>), the low one as a data read.
    /// </summary>
    async SimTask ReadLongOperandFromStreamAsync(uint address)
    {
        // adsl2, adsl3 — the PC-relative shapes' pair: the same two reads, the first one a program read
        // so a fault frames an access class (`--op 80b1`).
        //
        // adsl2 (00c)  m_aob = m_au; m_au = m_au + 2; alu_and(m_dbin, 0xffff); read at m_aob          4
        _alub = await ReadOperandProgramAsync(address);    // adsl2 — SSW_PROGRAM | SSW_R
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // adsl3 (026)  m_aob = m_au; m_alub = m_dbin; m_alue = m_dbin; m_at = m_au; m_au = m_pc + 4;
        //              read at m_aob                                                                  4
        _dbin = await ReadWordAsync(address + 2);          // adsl3 — SSW_DATA | SSW_R
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The source operand of a script, its two halves left in <c>m_alub</c>/<c>m_dbin</c>: a register
    /// direct (no bus cycle at all), an immediate or a PC-relative shape (both out of the queue), or
    /// anything with an address. <c>null</c> when a bus cycle faulted, which ends the instruction.
    /// </summary>
    async SimTask<uint?> ReadLongSourceAsync(int mode, int reg)
    {
        switch (mode)
        {
            case 0:                                        // ds — rorl1's operand is the register
                TransferDbhToLatch(_d[reg]);
                TransferDblToDbin(_d[reg]);
                return _d[reg];

            case 1:                                        // as — ADD.l An,Dn / SUB.l An,Dn
                TransferDbhToLatch(GetA(reg));
                TransferDblToDbin(GetA(reg));
                return GetA(reg);

            case 7 when reg >= 2:
                return await ReadLongStreamOrImmediateAsync(reg) ? Merge16_32(_alub, _dbin) : null;

            default:
                return await ReadLongEaAsync(mode, reg) is null ? null : Merge16_32(_alub, _dbin);
        }
    }

    /// <summary>
    /// "a PC-relative operand (d16(PC)) is measured from the address of its own extension word,
    /// not from the next instruction" (§1.4).
    /// The two shapes whose operand is not at an address the EA machine builds: <c>(d16,PC)</c>,
    /// <c>(d8,PC,Xn)</c> — read out of the instruction stream, and their first word carries the
    /// stream's bus status — and an immediate, whose two words are the queue's own.
    /// </summary>
    async SimTask<bool> ReadLongStreamOrImmediateAsync(int reg)
    {
        if (reg == 4)                                      // imm32 — e#l1, e#w1
        {
            //   ours: both reads are `FetchAsync`, and neither is preceded by a `BeginFetchState()` — a
            //   fault inside an immediate read is a fetch fault, whose frame the entry (`RaiseException`)
            //   takes from `_au`, so the counter `e#w1`'s `m_pc = m_au` names is not consulted here;
            //   `ReadLongImmediateAsync` states the same pair with the call.
            //
            // e#l1 (0a7)  m_aob = m_au; set_16h(m_dt, m_dbin); m_au = m_au + 2; read at m_aob         4
            _alub = await FetchAsync();
            if (_busFaulted) return false;
            // e#w1 (0ea)  m_aob = m_au; m_pc = m_au; set_16h(m_at, m_dbin); set_16l(m_dt, m_dbin);
            //             m_au = m_au + 2; read at m_aob                                              4
            _dbin = await FetchAsync();
            return !_busFaulted;
        }

        //   ours: the two PC-relative shapes' displacement read is the same state with `m_pc` for its
        //   base — `adsl1` named in `ReadLongEaAsync`'s case 5, where the shape's own base is `m_da[ry]`
        if (reg == 2)                                      // dpc — adsl1
        {
            ushort displacement = await FetchAsync();
            if (_busFaulted) return false;
            await ReadLongOperandFromStreamAsync(ConsumedAddress + Ext32(displacement));
            return !_busFaulted;
        }

        // dpci — aixw0 (2 clocks), then the refill, adsl2, adsl3
        await IdleAsync();
        ushort extension = await FetchAsync();
        if (_busFaulted) return false;
        await ReadLongOperandFromStreamAsync(
            ConsumedAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension));
        return !_busFaulted;
    }

    /// <summary>
    /// "Twelve exist, all encoded in a single 6-bit field (mmm:rrr), so the mode and the register
    /// supplying the base form one unit" (§3).
    /// The operand's address for the shapes that have one — the same states the source side uses —
    /// the two words read, and the post-increment's commit. <c>null</c> when a bus cycle faulted.
    /// </summary>
    /// <remarks>
    /// The increment commits <em>after</em> both words (<c>pinl3</c>), so a word pair that faults
    /// leaves the register where it was; the predecrement's own decrement commits before the read
    /// (<c>pdcl2</c>), because the CPU has already moved the register when the cycle is issued.
    /// </remarks>
    async SimTask<uint?> ReadLongEaAsync(int mode, int reg)
    {
        uint address;

        switch (mode)
        {
            case 2:                                        // ais — adrl1's address
                address = GetA(reg);
                break;

            case 3:                                        // aips — pinl1's address
                address = GetA(reg);
                break;

            case 4:                                        // pais — pdcl1 (2 clocks), pdcl2 (the decimal)
                //   ours: `pdcl1`'s decrement and its 2 clocks are the adder and `IdleAsync`; `pdcl2`'s
                //   read is the operand block's first one (`ReadLongOperandAsync`, `adrl1`), which is why
                //   the state is named here, where the class's register commit is, and not above that read.
                //
                // pdcl1 (179)  m_au = m_da[ry] - 4; alu_and(m_dbin, 0xffff)                           2
                // pdcl2 (17a)  m_aob = m_au; m_da[ry] = m_au; m_au = m_au + 2; read at m_aob          4
                address = GetA(reg) - 4;
                await IdleAsync();
                SetA(reg, address);
                break;

            case 5:                                        // das — adsl1, out of the queue
            {
                // adsl1 (1c6)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob           4
                ushort displacement = await FetchAsync();
                if (_busFaulted) return null;
                address = GetA(reg) + Ext32(displacement);
                break;
            }

            case 6:                                        // dais — aixw0 (2 clocks), then the refill
                //   ours: `aixw0` is the extension word's `alu_ext` — the shape's own idle run — and
                //   the index is one call, `IndexValue`, where the listing leaves two alternatives:
                //   `aixw1` tests `m_irc & 0x0800` and `aixw2` (`ext32` of the register) or `aixw4`
                //   follows. `step_movem()` in those two states is MOVEM's walk, named where this
                //   core steps it. `aixw1`'s base is the shape's: `--op 81b3` renders it `m_da[ry]`,
                //   `--op 80bb` `m_pc` — the same script.
                //
                // aixw0 (1e7)  alu_ext(m_dbin)                                                        2
                await IdleAsync();
                {
                    // aixw1 (3e6)  m_aob = m_au; m_t = m_irc & 0x0800;
                    //              m_au = m_da[ry] + ext32(m_aluo)                                    0
                    ushort extension = await FetchAsync();
                    if (_busFaulted) return null;
                    // aixw2 (124)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob;
                    //              step_movem()                                                       4
                    // aixw4 (1e4)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob;
                    //              step_movem()                                                       4
                    address = GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                }

                break;

            default:                                       // mode 7 — the absolute shapes only
                //   ours: `abww1` is the word form's one read and `ablw1`/`ablw2` the long form's pair;
                //   `m_at`/`m_au`'s `ext32` is the address's own build, and `m_pc = m_au` is the fetch
                //   state's — `ablw1` has none, which is why the long form's second read sets it. The
                //   operand's first word, for a source that has one, is `ablw3` of `ReadLongOperandAsync`.
                //
                // abww1 (00e)  m_aob = m_au; m_pc = m_au; m_dcr = 0; m_at = ext32(m_dbin)
                //              m_au = ext32(m_dbin); read at m_aob                                    4
                // ablw1 (1e6)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob    4
                // ablw2 (00d)  m_aob = m_au; m_pc = m_au; m_dcr = 0; set_16l(m_at, m_dbin)
                //              m_au = merge_16_32(high16(m_at), m_dbin); read at m_aob                4
                if (reg == 0)
                {
                    BeginFetchState();                     // abww1 — m_pc = m_au
                    ushort absolute = await FetchAsync();
                    if (_busFaulted) return null;
                    address = Ext32(absolute);
                }
                else
                {
                    ushort high = await FetchAsync();      // ablw1 — no m_pc of its own
                    if (_busFaulted) return null;
                    BeginFetchState();                     // ablw2 — m_pc = m_au
                    ushort low = await FetchAsync();
                    if (_busFaulted) return null;
                    address = Merge16_32(high, low);
                }

                break;
        }

        await ReadLongOperandAsync(address);
        if (_busFaulted) return null;

        if (mode == 3)
        {
            SetA(reg, address + 4);                        // pinl3 — the increment commits, after the words
        }

        return address;
    }

    // ---- the destination tails, one per place a result goes --------------------------------

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// The ALU's result into a register — <b>one</b> destination tail over its two listings, selected
    /// by the decode's register-file answer (<see cref="Decode.DestinationFile"/>): a data register
    /// (`roml*`/`roal*`) or an address register (`romm*`/`rorm*` — ADDA/SUBA, whose flags do not move).
    /// The structure is the listing's in both: the low half, the instruction's one read, then the high
    /// half. <paramref name="clocks"/> is the shape's closing idle run (see
    /// <see cref="ClosingIdleClocks"/>).
    /// </summary>
    async SimTask AluIntoRegisterAsync(Decode.RegisterFile file, int rx, AluRow row, uint source,
                                       int clocks)
    {
        if (file == Decode.RegisterFile.Address)
        {
            //   ours: the two source classes are one call — `AluWide` below — where the
            //   listing has `romm1` for a memory operand and `rorm1` for a register or immediate one, and
            //   both end on `rorm2`/`rorm3` and the shared tail `roml3` (named once, in the data
            //   register's block below). The 32-bit ALU is one call where `rorm3` is the high half's
            //   carry, and `IdleAsync(clocks)` spends `rorm3`'s 2 and `roml3`'s 2 *after* `set_16h`
            //   where the listing runs `rorm3` before it. The long forms reach this block from
            //   `rorl1`/`roml1` (`--op d1c0`/`d1d0`), the quicks into `An` from `raql1` (`--op 5088`), and
            //   SUBA's listings are the same states with `alu_sub`/`alu_subc`.
            //
            // romm1 (1c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin)
            //              alu_add(m_dbin, m_da[rx])                                                  0
            // rorm1 (1c9)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
            //              alu_add(m_da[ry], m_da[rx])                                                0
            // rorm2 (3c8)  set_16l(m_da[rx], m_aluo); read at m_aob                                   4
            // rorm3 (25f)  alu_addc(high16(m_at), high16(m_da[rx]))                                   2
            uint addressDestination = GetA(rx);

            // romm1/romm2 have no `sr_` call at all: an address destination is INHCC's case.
            uint addressResult = AluWide(row, source, addressDestination, inhibitCcr: true);

            SetA(rx, (addressDestination & 0xFFFF0000) | Low16(addressResult));    // 25c — set_16l on An

            await TrailingFetchAsync();                        // rorm2
            if (_busFaulted) return;

            SetA(rx, (GetA(rx) & 0xFFFF) | (High16(addressResult) << 16));  // 25d — set_16h on An

            await IdleAsync(clocks);
            return;
        }

        //   ours: the long ALU is one `AluWide` (two cells) where the listing splits it into a half per state —
        //   `roml1`/`roml2`'s low and high halves for a memory source, `rorl1`/`rorl3`'s for a register
        //   one — and the closing idle run (`clocks`, `ClosingIdleClocks`) belongs to the shape, not to
        //   a state. `roml3` is the tail both listings end on (`m_ird = m_ir`, the high half's write).
        //   EOR's register form is a third listing on the same call (`--op b180`): `roal1`/`roal2` are
        //   its low half and read, `roal3`/`roal4` the high half and the write, 2 clocks each — the run
        //   `clocks` spends (4 for EOR, closing its own script).
        //
        // roml1 (1cb)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin);
        //              alu_or(m_dbin, m_da[rx]); sr_nzvc()                                            0
        // roml2 (25c)  set_16l(m_da[rx], m_aluo); alu_or(m_alub, high16(m_da[rx])); sr_nzvc_u();
        //              read at m_aob                                                                  4
        // rorl1 (1c5)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry]);
        //              alu_and(m_da[ry], m_da[rx]); sr_nzvc()                                         0
        // raql1 (2dc)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dt = ext32(m_ftu)
        //              alu_add(m_ftu, m_da[ry]); sr_xnzvc()                                           0
        // rorl2 (3c0)  set_16l(m_da[rx], m_aluo); read at m_aob                                       4
        // rorl3 (25e)  alu_and(high16(m_da[ry]), high16(m_da[rx])); sr_nzvc_u()                       2
        // roml3 (25d)  m_ird = m_ir; set_16h(m_da[rx], m_aluo); m_au = m_pc + 2                       2
        // roal1 (10c)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; alu_eor(m_da[rx], m_da[ry]); sr_nzvc()0
        // roal2 (259)  set_16l(m_da[ry], m_aluo); read at m_aob                                       4
        // roal3 (25a)  alu_eor(high16(m_da[rx]), high16(m_da[ry])); sr_nzvc_u()                       2
        // roal4 (25b)  m_ird = m_ir; set_16h(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        uint destination = _d[rx];

        uint result = AluWide(row, source, destination);   // roml1 low, rorl3/roml2 high — the two cells

        Set16L(rx, Low16(result));                         // 25c — set_16l

        await TrailingFetchAsync();                        // roml2 — the one read of the instruction
        if (_busFaulted) return;

        Set16H(rx, High16(result));                        // 25d — set_16h

        await IdleAsync(clocks);                           // the shape's closing idle clocks
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// morl1, morl2, morw2 — the destination's words ALUed with Dn and written back. The prefetch is
    /// <b>before</b> the writes (that is what a faulting or an interrupted instruction's frame saves),
    /// and the low word goes out first: the chip's ALU is sixteen bits wide, so a long write is two
    /// word cycles, `m_au - 2` in between.
    /// </summary>
    async SimTask AluIntoMemoryLongAsync(uint source, uint address, AluRow row)
    {
        // morl1 (29d)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_at; alu_or(m_da[rx], m_dbin);
        //              sr_nzvc(); read at m_aob                                                       4
        // maql1 (2f7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dt = ext32(m_ftu); m_au = m_at
        //              alu_add(m_ftu, m_dbin); sr_xnzvc(); read at m_aob                              4
        await TrailingFetchAsync();                        // morl1 — m_aob = m_au, the one read
        if (_busFaulted) return;

        uint destination = Merge16_32(_alub, _dbin);

        uint result = AluWide(row, source, destination);   // morl1 low, morl2 high — the two cells

        // morl2 (34d)  m_aob = m_au; m_dbout = m_aluo; m_au = m_au - 2;
        //              alu_or(high16(m_da[rx]), m_alue); sr_nzvc_u(); write m_dbout at m_aob          4
        await WriteWordAsync(address + 2, (ushort)Low16(result));   // morl2 — m_aob = m_at + 2
        if (_busFaulted) return;
        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2;
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(address, (ushort)High16(result));      // morw2 — m_au -= 2, the high word
    }

    /// <summary>
    /// "computes Dn − source and keeps only the flags: the comparison of an if" (§5.2).
    /// CMP.l / CMPA.l — cpml1, cpml2, rcal3. Nothing is written back, so both halves are subtracted
    /// <em>before</em> the closing prefetch (the destination's words in the OR tail are what put a
    /// fetch between the halves there), and the flags are all the instruction leaves. X is untouched:
    /// a comparison is not an arithmetic operation.
    /// </summary>
    async SimTask CompareLongAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);

        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        // CMPA.l compares against an address register: its opmode 7 is the operation, not a mode
        bool toAddressRegister = ((op >> 6) & 0x7) == 7;

        uint? source = await ReadLongSourceAsync(mode, reg);
        if (source is null)
        {
            return;
        }

        uint destination = toAddressRegister ? GetA(rx) : _d[rx];
        await CompareLongTailAsync(row, source.Value, destination, clocks: 2);
    }

    /// <summary>
    /// "computes Dn − source and keeps only the flags: the comparison of an if" (§5.2).
    /// The comparison's tail, shared by CMP.l, CMPA.l and CMPI.l: cpml1, cpml2 (rcal1, rcal2 for the
    /// CMPI shapes), the closing prefetch, then rcal3's idle. Both ALU halves run <em>before</em> the
    /// fetch — a comparison writes nothing, so nothing else puts a read between them. X is untouched:
    /// a comparison is not an arithmetic operation.
    /// </summary>
    /// <param name="clocks">
    /// rcal3's run: 2 for a shape whose script ends on it (`cmp.l <ea>,Dn`, `cmpi.l #,Dn`), 0 for one
    /// that ends on the prefetch (`cpdl2` — the CMPI shapes with a memory destination).
    /// </param>
    async SimTask CompareLongTailAsync(AluRow row, uint source, uint destination, int clocks)
    {
        //   ours: the `<ea>` source's pair and the register source's are the listing's own — `cpmm1`/
        //   `cprm2` (`--op b0d0`) and `cprl1`/`cprl2` (`--op b1c0`) — over one `AluWide` where the
        //   listing has a half per state, and `rcal3`'s `m_au = m_pc + 2` is the adder's. The state's
        //   own 2 clocks are `clocks` (0 for a CMPI whose script ends on the read, `cpdl2`). The
        //   memory destination's pair is `cpdl1`/`cpdl2` (`--op 0c90`), the same two halves with the
        //   operand in `m_dbin`/`m_alue`; a memory source at an address register adds `cpml1`/`cpml2`
        //   (`--op b090`), whose high half comes from `m_alub`.
        //
        // cpmm1 (1cf)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin)
        //              alu_sub(m_dbin, m_da[rx]); sr_nzvc()                                           0
        // cprl1 (1d5)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
        //              alu_sub(m_da[ry], m_da[rx]); sr_nzvc()                                         0
        // rcal1 (104)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; alu_sub(m_dt, m_da[ry]); sr_nzvc()    0
        // cpdl1 (08f)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2; alu_sub(m_dt, m_dbin)
        //              sr_nzvc()                                                                      0
        // cpml1 (1d7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin)
        //              alu_sub(m_dbin, m_da[rx]); sr_nzvc()                                           0
        // cprm1 (1d9)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
        //              alu_sub(m_da[ry], m_da[rx]); sr_nzvc()                                         0
        // cprm2 (174)  alu_subc(high16(m_at), high16(m_da[rx])); sr_nzvc_u(); read at m_aob           4
        // cprl2 (173)  alu_subc(high16(m_da[ry]), high16(m_da[rx])); sr_nzvc_u(); read at m_aob       4
        // rcal2 (239)  alu_subc(high16(m_dt), high16(m_da[ry])); sr_nzvc_u(); read at m_aob           4
        // cpdl2 (171)  m_ird = m_ir; alu_subc(high16(m_dt), m_alue); sr_nzvc_u(); read at m_aob       4
        // cpml2 (172)  alu_subc(m_alub, high16(m_da[rx])); sr_nzvc_u(); read at m_aob                 4
        // rcal3 (08d)  m_ird = m_ir; m_au = m_pc + 2                                                  2
        AluWide(row, source, destination);                 // cpml1 low, cpml2 high — row 6's NZVC (no X)

        await TrailingFetchAsync();                        // cpml2/rcal2 — the one read
        if (_busFaulted) return;

        await IdleAsync(clocks);                           // 08d rcal3
    }

    // =========================================================================================
    // CMPM — the one family whose two operands are both `(Ay)+`, and whose register writes are
    // what its corpus records actually disagree about
    // =========================================================================================

    /// <summary>
    /// "compares two memory operands while advancing both pointers: a string compare in one
    /// instruction" (§5.2).
    /// <c>cmpm</c> — <c>cmpm_b/w/l_aips_aipd</c>, one state list for sizes 0 and 1 (<c>cmmw1</c>…
    /// <c>cmmw4</c>) and a four-read one for size 2 (<c>cmml1</c>…<c>cmml7</c>). Three facts the
    /// generic <c>CMP</c> handler could not have, each measured on the last 162/165 records of
    /// <c>CMP.w</c>/<c>CMP.l</c>:
    /// <list type="number">
    /// <item><b>the frame's counter moves before the first read</b> — <c>cmmw1</c> is
    /// <c>m_pc = m_au</c>, so a source fault frames the queue's word (<see cref="BeginFetchState"/>);
    /// 115 records of <c>CMP.w</c> saved 2 too low without it;</item>
    /// <item><b>the destination's increment lands after its read</b> — <c>cmmw4</c>/<c>cmml6</c> is
    /// <c>m_da[rx] = m_au</c>, with the read at <c>cmmw3</c>/<c>cmml4</c>…<c>cmml5</c> before it, so a
    /// destination fault leaves <c>Ax</c> where it stood (47 <c>CMP.w</c> and 165 <c>CMP.l</c> records
    /// were 2 high, the long ones 2 high by the first word's step: <c>cmml2</c> commits
    /// <c>A + 2</c> and <c>cmml3</c> <c>A + 4</c>, so a long source fault is a 2-clock step and not
    /// a 4);</item>
    /// <item><b>no idle states</b> — the listing's own footer (<c># bus accesses … idle states: 0</c>),
    /// which is why the family's entry in <c>M68000.Timing.cs</c> has to be zero: the long form's
    /// opmode was charged the two-operand long's 4 on 82 records of <c>CMP.l</c>.</item>
    /// </list>
    /// A faulting record's clocks are the aborted read's own 4 (<see cref="ChargeAbortedReadAsync"/>)
    /// on top of the cycle's, at every read and in both sizes.
    /// </summary>
    async SimTask CompareMemoryAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);

        int rx = (op >> 9) & 0x7;                          // the destination: the second An
        int ry = op & 0x7;                                 // the source
        int size = FtuSize;

        // Two listings, one per width (`microcode-walk.py --op b108` for the byte and the word,
        // `--op b188` for the long) and the same shape: the source's word(s), stepped before the read,
        // then the destination's, then the flags with the closing read.
        //
        //   ours: the adder's moves (`m_au = m_da[ry] + 1|2`, `m_au = m_au + 2`, `m_au = m_pc + 2`) are
        //   the reads' now — each access is issued at the adder and moves it (#195) — so what the states
        //   decide and this code keeps is each *commit* (`m_da[ry]`, `m_da[rx]`) and where it
        //   sits. The instruction register's shift (`m_ird = m_ir`) is the closing pair's, which the loop
        //   runs after this read, and the long form's two ALU halves (`alu_sub`, then `alu_subc` in
        //   cmml7) are one `AluWide`: no bus cycle separates them in the listing either.
        //
        // cmmw1 (06b)  m_aob = m_da[ry]; m_pc = m_au; m_au = m_da[ry] + (ry < 15 ? 1 : 2)             0
        // cmml1 (06f)  m_aob = m_da[ry]; m_pc = m_au; m_au = m_da[ry] + 2                             0
        BeginFetchState();                                 // cmmw1 / cmml1 — `m_pc = m_au`

        // a byte steps by one, except on A7, whose byte forms move a whole word (row 48)
        uint sourceStep = ConstInstructionSize(ry, size);
        uint destinationStep = ConstInstructionSize(rx, size);

        uint sourceAddress = GetA(ry);

        // the destination's address is read at its own state, *after* the source has committed: when
        // both operands name the same register (`(A4)+,(A4)+`) the second address is the first one's
        // stepped value, not its own old one (18 + 21 records of the two files)
        uint source;
        uint destination;

        if (size == 2)
        {
        // cmml2 (08e)  m_at = m_au; m_da[ry] = m_au; m_au = m_au + 2; read at m_aob                   4
            ushort sourceHigh = await ReadWordAsync(sourceAddress);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();
                return;
            }

            SetA(ry, sourceAddress + 2);                   // cmml2 — the step lands with the word

        // cmml3 (154)  m_aob = m_at; m_alub = m_dbin; m_da[ry] = m_au; read at m_aob                  4
            ushort sourceLow = await ReadWordAsync(sourceAddress + 2);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();
                return;
            }

            SetA(ry, sourceAddress + 4);                   // cmml3 — the second word's commit

            source = Merge16_32(sourceHigh, sourceLow);

        // cmml4 (12e)  m_aob = m_da[rx]; m_ir = m_irc; m_au = m_da[rx] + 2; alu_and(m_dbin, 0xffff);
        //              read at m_aob                                                                  4
            uint destAddress = GetA(rx);                                          // cmml4 — m_da[rx]
            ushort destinationHigh = await ReadWordAsync(destAddress);            // cmml4
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();
                return;
            }

        // cmml5 (155)  m_aob = m_au; m_alue = m_dbin; m_au = m_au + 2; read at m_aob                  4
            ushort destinationLow = await ReadWordAsync(destAddress + 2);         // cmml5
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();
                return;
            }

            destination = Merge16_32(destinationHigh, destinationLow);
        // cmml6 (156)  m_aob = m_pc; m_da[rx] = m_au; m_au = m_pc + 2; alu_sub(m_aluo, m_dbin);
        //              sr_nzvc                                                                        0
            SetA(rx, destAddress + destinationStep);             // cmml6 — after both words

            AluWide(row, source, destination);                   // cmml6 — alu_sub, then alu_subc

        // cmml7 (157)  m_ird = m_ir; alu_subc(m_alub, m_alue); sr_nzvc_u; read at m_aob               4
            await TrailingFetchAsync();                          // cmml7 — the closing prefetch
            return;
        }

        // cmmw2 (086)  m_at = m_au; m_da[ry] = m_au; m_au = m_au + 2; read at m_aob                   4
        source = await ReadAtAsync(sourceAddress, size);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        SetA(ry, sourceAddress + sourceStep);              // cmmw2 — the step lands with the word

        // cmmw3 (122)  m_aob = m_da[rx]; m_ir = m_irc; m_au = m_da[rx] + (rx < 15 ? 1 : 2);
        //              alu_and8(m_dbin, 0xffff); read at m_aob                                        4
        uint destinationAddress = GetA(rx);                         // cmmw3 — after the source's step
        destination = await ReadAtAsync(destinationAddress, size);   // cmmw3
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // cmmw4 (170)  m_aob = m_pc; m_ird = m_ir; m_da[rx] = m_au; m_au = m_pc + 2;
        //              alu_sub8(m_aluo, m_dbin); sr_nzvc; read at m_aob                               4
        SetA(rx, destinationAddress + destinationStep);    // cmmw4 — after the read, before the fetch
        SetCompareFlags(source, destination, (destination - source) & SizeMask(size), size);

        await TrailingFetchAsync();                        // cmmw4's read at `m_pc`
    }

    // =========================================================================================
    // The status-register moves — MOVE from SR, MOVE to CCR, MOVE to SR
    // =========================================================================================

    /// <summary>
    /// "loads the whole status register: the instruction that enters and leaves supervisor mode" (§5.1).
    /// <c>move_sr_*</c>, <c>move_*_ccr</c> and <c>move_*_sr</c>. Two scripts, not three: the to-CCR and
    /// to-SR blocks are the same states (<c>mstw1</c>/<c>stiw4</c> for one, <c>stiw1</c>…<c>stiw3</c>
    /// for the other) and differ only in which bits of the status register they write.
    /// <list type="bullet">
    /// <item><b>the write direction reads its operand first.</b> <c>move_sr_ais</c> is
    /// <c>r w</c> — a read at the destination, the instruction's program read, then the store — so
    /// every memory record of <c>MOVEfromSR</c> was 4 clocks short while the handler only stored
    /// (1 118 records), and a fault on it is a <em>read</em> fault, which is also what its frame's
    /// status word records;</item>
    /// <item><b>the register destination ends on one idle</b> (<c>move_sr_ds</c>'s last
    /// <c>m_icount -= 2</c>): 6 clocks, not 4;</item>
    /// <item><b>the read direction refills its queue after the status write</b> — <c>move_dais_sr</c>
    /// ends <c>n 4</c> then two program reads at the next opcode and the word after it (a status write
    /// can change which stack and bus the CPU runs on, so MAME re-fetches the stream), which is why
    /// every supervisor record was exactly 8 short: 4 of idle and 4 of read. <see cref="RefillAsync"/>
    /// is that pair, at <c>_au</c> — the measured addresses are the instruction's own next word
    /// (<c>5722028</c> for a <c>(d16,An)</c> shape, i.e. the extension word read again, then
    /// <c>+2</c>);</item>
    /// <item><b>its clock charge is nothing of its own</b>: the whole difference is that pair plus the
    /// idle, and a privilege violation (<c>move_dais_sr</c>'s first state) frames before any of it —
    /// which is why the 354 user-mode records were already exact.</item>
    /// </list>
    /// A fault at the operand's read costs the aborting state's own 4 on every shape but the
    /// predecrement block, exactly as in the memory shifts (the same measure: 242 + 444 records).
    /// </summary>
    async SimTask MoveToStatusAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        bool fromStatus = (op & 0xFFC0) == 0x40C0;
        bool toStatus = (op & 0xFFC0) == 0x46C0;

        // the privilege check is the script's first state, before any effective address is built
        if (await PrivilegeCheckAsync(op))
        {
            return;
        }

        if (mode == 0)                                     // move_sr_ds / move_ds_ccr / move_ds_sr
        {
            if (fromStatus)
            {
                //   ours: `strw1`'s latch is the masked copy of `_sr` below, and `strw2` is one state
                //   over two statements of this core — its `set_16l` is the register write, its read
                //   is the instruction's own closing fetch (`b`/`mmrw3`, named in
                //   `CloseInstructionAsync`). The branch's closing state, `rcal3`, is the one idle
                //   below, spent with that read inside its wait.
                //
                // strw1 (3a5)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_ftu = m_sr                  0
                // strw2 (340)  set_16l(m_da[ry], m_ftu); read at m_aob                                4
                Set16L(reg, (uint)(_sr & DefinedSr));
                await ClocksAsync(2, prefetch: true);       // rcal3's one idle, the read inside it
                return;
            }

            //   ours: the status write's own pair of idle states — `rstw1` latches the source (a data
            //   register here; the immediate forms latch `m_dt` after `e#w1`, and a memory source
            //   `mstw1` instead, named at its call) and `stiw4` is the write itself, whose line is on
            //   `WriteStatusRegister` because all three blocks end there.
            //
            // rstw1 (301)  m_movemr = m_dbin; m_ftu = m_da[ry]; m_au = m_au - 2                       2
            WriteStatusRegister(toStatus, _d[reg] & 0xFFFF);
            await StatusWriteRefillAsync();                 // `n 4`, then the queue's two reads
            return;
        }

        if (mode == 7 && reg == 4)                         // `move.w #,ccr` / `,sr`: the immediate word
        {
            uint immediate = await FetchAsync();
            if (_busFaulted)
            {
                return;
            }

            WriteStatusRegister(toStatus, immediate);
            await StatusWriteRefillAsync();
            return;
        }

        // the predecrement's 2 clocks carry no read in these three scripts — the queue is refilled
        // after the operand, not behind the decrement (`move_pais_sr` is `n 2`, `r`, `n 4`, `r`, `r`),
        // so the state is spent here and the block below builds the address without one (the indexed
        // classes keep their idle inside the block, where `aixw0` is: 200 of MOVEtoCCR and 109 of
        // MOVEtoSR were 4 over when the block spent one here too)
        uint address;
        if (mode == 4)
        {
            await ClocksAsync(2);                          // `pdcl1`'s idle, and no read inside it
            address = await EaAddressAfterIdleAsync(mode, reg, 1);
        }
        else
        {
            address = await EaAddressAsync(mode, reg, 1);
        }

        if (_busFaulted)
        {
            return;
        }

        // the same frame rule the memory shifts carry: `asr_adr16`/`adr32` move `m_pc`, `aixl1`
        // does not (83 records of ASR.w and 412 of these three files measured it)
        FrameCounterForExtensionShape(mode, reg);

        // a PC-relative shape's operand read is still the instruction stream: `move_dpc_sr`'s adsw1
        // and adrw2 both set `SSW_PROGRAM`, so a fault there frames a program access (0xF6, not the
        // data class's 0xF5) — 25 records of MOVEtoSR and 49 of MOVEtoCCR
        bool pcRelative = mode == 7 && reg is 2 or 3;
        uint operand = pcRelative ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
        if (_busFaulted)
        {
            // every shape pays the aborting state's own 4 here, the predecrement included — its idle
            // is spent above and carries no read, so there is no other state to pay it (444 records)
            await ChargeAbortedReadAsync();
            return;
        }

        if (fromStatus)
        {
            // `r w`: the instruction's own program read sits between the destination's read and its
            // store, so the store goes out after the trailing fetch rather than before it
            //
            //   ours: the memory destination's block has no `b`. `stmw1` is the latch the die takes
            //   before its program read (`m_ftu = m_sr`, `m_pc` set to the adder) and `sftm2` is that
            //   read, at the word the instruction has not consumed. It then restores `m_au` from
            //   `m_at`, which is why the store after it writes at `m_au` (`morw2`, named in
            //   `AluIntoMemoryLongAsync`; one write, 4 clocks, already counted).
            //
            // stmw1 (3a1)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_ftu = m_sr                      0
            // sftm2 (324)  m_au = m_at; alu_and(m_ftu, 0xffff); read at m_aob                         4
            await TrailingFetchAsync();
            if (_busFaulted)
            {
                return;
            }

            await WriteWordAsync(address, (ushort)(_sr & DefinedSr));
            return;
        }

        //   ours: a memory source's latch is `mstw1` where a register's or an immediate's is `rstw1`
        //   (named above); the write after it is `stiw4`, in `WriteStatusRegister`.
        //
        // mstw1 (159)  m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au - 2                             2
        WriteStatusRegister(toStatus, operand);
        await StatusWriteRefillAsync();
    }

    /// <summary>
    /// "PC always points at the next word to be fetched, not at the instruction being executed" (§1.4).
    /// A status write's tail: <c>n 4</c>, then the queue's two reads at the instruction's own next
    /// word. <see cref="RefillAsync"/> is the pair and it marks the flow transferred, so the closing
    /// steps do not fetch a third word behind them.
    /// </summary>
    async SimTask StatusWriteRefillAsync()
    {
        await ClocksAsync(4);                              // `mstw1`/`stiw*`: two idle states
        await RefillAsync(ConsumedAddress + 2);            // the instruction's own next word (#195)
    }

    /// <summary>
    /// "combines a constant with the whole status register; privileged" (§5.1).
    /// </summary>
    void WriteStatusRegister(bool toStatus, uint value)
    {
        // the undefined bits (7–5) read back as zero — the corpus compares the register, not the wire
        //   ours: one state over the register's two forms — the `toStatus` false branch is the
        //   listing's own CCR merge, the true one `m_ftu & (SR_CCR|SR_SR)` followed by the machine's
        //   `update_user_super()`/`update_interrupt()` (the stack and the pending interrupt follow the
        //   status word, which is why the queue behind it is refilled: `StatusWriteRefillAsync`).
        //
        // stiw4 (321)  m_sr = m_isr = (m_ftu & SR_CCR) | (m_sr & SR_SR)                               2
        _sr = toStatus
            ? (ushort)(value & DefinedSr)
            : (ushort)((_sr & 0xFF00u) | (value & 0x00FFu));
    }

    /// <summary>
    /// "a PC-relative operand (d16(PC)) is measured from the address of its own extension word,
    /// not from the next instruction" (§1.4).
    /// Where MAME's <c>m_pc</c> stands when an operand's read faults in an extension-addressed shape:
    /// <c>asr_adr16</c>'s first state and <c>asr_adr32</c>'s second are <c>m_pc = m_au</c> (the word
    /// past the extension words, which this core reads as the adder less one word — <c>_au − 2</c>),
    /// while <c>aixl1</c> never moves it (the first extension word's own address, <c>opcode + 2</c>), and
    /// <c>(d16,An)</c>, <c>(An)</c>, <c>(An)+</c> and <c>-(An)</c> already frame what the core's own
    /// state leaves. Measured over <c>ASR.w</c> (83) and the three status files (412).
    /// </summary>
    void FrameCounterForExtensionShape(int mode, int reg)
    {
        switch (mode)
        {
            case 4:                                            // the predecrement block's own `m_pc = m_au`
                FrameSavesOnFetch(_at + 4);
                break;
            case 6:                                            // aixl1 — never moves `m_pc`
                FrameSavesOnFetch(_at + 2);
                break;
            case 7 when reg <= 1:                              // adr16/adr32 — `m_pc = m_au` twice
                FrameSavesOnFetch(_au - 2);                     // the position the shape's own reads left
                break;
            case 7:                                            // dpc/axpc — `m_pc` is the operand's own base
                FrameSavesOnFetch(_at + 2);
                break;
        }
    }

    // =========================================================================================
    // Line 0's immediates and line 5's quicks — the same tails, a different operand block
    // =========================================================================================

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// o#l1, o#w1 — a line-0 immediate's two words. They are the instruction's first two reads, in
    /// program space, and the second is the state that begins a prefetch (`m_pc = m_au`), so the
    /// frame's counter moves at it. `m_dt` is the immediate in MAME's own register; here it is the
    /// returned value, because nothing else in a long immediate shape reads it.
    /// </summary>
    async SimTask<uint?> ReadLongImmediateAsync()
    {
        // o#l1 (3e0)  m_aob = m_au; set_16h(m_dt, m_dbin); m_au = m_au + 2; read at m_aob             4
        ushort high = await FetchAsync();                  // 3e0 o#l1 — set_16h(m_dt, m_dbin)
        if (_busFaulted) return null;

        // o#w1 (2b9)  m_aob = m_au; m_pc = m_au; set_16l(m_dt, m_dbin); m_au = m_au + 2; read at m_aob4
        BeginFetchState();                                 // 2b9 o#w1 — m_pc = m_au
        ushort low = await FetchAsync();                   // 2b9 o#w1 — set_16l(m_dt, m_dbin)
        return _busFaulted ? null : Merge16_32(high, low);
    }

    /// <summary>
    /// "adds a constant to the operand and writes it back" (§5.2).
    /// Line 0's long immediates — `ori/andi/eori/addi/subi/cmpi .l`, destination in a register or in
    /// memory. The script is the immediate's two reads and then #79's tail for the same destination;
    /// what the table could not say is <em>where</em> those two reads sit and that the register tail
    /// ends on two idle states (roal3, roal4) rather than the closing fetch.
    /// </summary>
    async SimTask ImmediateLongAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);

        // A2 (M68000.Decode.cs) is the entry after the immediate's two words are in the buffer: which
        // register file the value lands in, and which ALU operation it feeds. The script used to re-derive
        // both from bits 11-9 and the mode field, in two copies (this one and the word form's).
        var (kind, feed) = Decode.A2(op);
        int mode = FtuMode;
        int reg = FtuRegister;

        uint? immediate = await ReadLongImmediateAsync();
        if (immediate is null)
        {
            return;
        }

        uint value = immediate.Value;

        if (feed == Decode.ImmediateFeed.CompareDataRegister)          // CMPI — a comparison, nothing is written
        {
            await CompareLongTailAsync(row, value, _d[reg], clocks: 2);    // rcal1, rcal2, rcal3
            return;
        }

        if (feed == Decode.ImmediateFeed.DataRegister)
        {
            // roal1 (free), roal2, roal3, roal4
            await AluIntoRegisterAsync(Decode.DestinationFile(op), reg, row, value, clocks: 4);
            return;
        }

        uint? destination = await ReadLongEaAsync(mode, reg);
        if (destination is null)
        {
            return;
        }

        if (feed == Decode.ImmediateFeed.CompareMemory)
        {
            await CompareLongTailAsync(row, value, Merge16_32(_alub, _dbin), clocks: 0);   // cpdl1, cpdl2
            return;
        }

        await AluIntoMemoryLongAsync(value, destination.Value, row);   // morl1, morl2, morw2
    }

    /// <summary>
    /// "adds 1–8, encoded in the opcode: the cheapest way to move a pointer" (§5.2).
    /// Line 5's long quicks — `addq.l`/`subq.l`. There is no extension word: the value is the opcode's
    /// own field (`m_ftu`, bits 11–9, a zero meaning 8), so the script starts at the destination and
    /// runs the same tails as the immediates. An address register takes the whole 32 bits and moves no
    /// flags (MAME's raql1 says `m=.....`, the empty flag mask).
    /// </summary>
    async SimTask QuickLongAsync(ushort op)
    {
        AluRow row = Decode.AluRowOf(op);

        int data = (op >> 9) & 0x7;
        if (data == 0)
        {
            data = 8;
        }

        int mode = FtuMode;
        int reg = FtuRegister;
        AluLong kind = (op & 0x0100) != 0 ? AluLong.Sub : AluLong.Add;

        if (mode == 1)                                     // raql1 — An, no flags, two set_16 writes
        {
            await AluIntoRegisterAsync(Decode.DestinationFile(op), reg, row, (uint)data, clocks: 4);
            return;
        }

        if (mode == 0)                                     // raql1 (free), roal2, roal3, roal4
        {
            await AluIntoRegisterAsync(Decode.DestinationFile(op), reg, row, (uint)data, clocks: 4);
            return;
        }

        uint? address = await ReadLongEaAsync(mode, reg);  // adrl1, adrl2
        if (address is null)
        {
            return;
        }

        await AluIntoMemoryLongAsync((uint)data, address.Value, row);  // maql1, morl2, morw2
    }

    // =========================================================================================
    // The single-operand families — NOT, NEG, NEGX, CLR, TST, and their one read-modify-write block
    // =========================================================================================
    //
    // Five mnemonics, one script shape: the operand's two words (`adrl1`/`adrl2`, `pinl1`..`pinl3`,
    // `pdcl1`/`pdcl2`, `adsl1`..`adsl3`, `aixw*`, `abww1`/`ablw3`), then `nnml1`/`nnml2`/`morw2` for the
    // four that write back and `tsml1`/`tsml2` for the one that does not. `nnml1` is the state that both
    // runs the ALU's low half and issues the instruction's closing prefetch (`m_pc = m_au`); `nnml2`
    // writes the low word at `address + 2`; `morw2` writes the high one at `address`.
    //
    // `CLR` reads the operand it is about to zero (the corpus's frames record the read) — so it is the
    // same block, with `alu_and(word, 0)`, and not a store.

    /// <summary>
    /// The five single-operand members, keyed by the line-4 operation field (<c>op &gt;&gt; 8</c> is 0, 2, 4,
    /// 6 and 10 — the field read as four bits, so `TST`'s 10 is its own value).
    /// </summary>
    enum SingleOperand
    {
        Negx,
        Clr,
        Neg,
        Not,
        Tst
    }

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// </summary>
    static SingleOperand SingleOperandKindOf(ushort op) => ((op >> 8) & 0xF) switch
    {
        0x0 => SingleOperand.Negx,
        0x2 => SingleOperand.Clr,
        0x4 => SingleOperand.Neg,
        0x6 => SingleOperand.Not,
        _ => SingleOperand.Tst                                  // 0xA
    };

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// The cell each kind asks for — the row the PLA gives the opcode and the column, operand order and
    /// mask the listing gives its states (`--op 4210`, `4410`, `4610`, `4010`, `4a10`; the long forms are
    /// the same rows at column 3). Three facts a kind-by-kind switch at the call site would hide:
    /// <list type="bullet">
    /// <item>each of the four write-back members has its <em>own</em> row and mask — `CLR` is `R4`'s
    /// column-2 `and`/NZVC, `NEG` `R5`'s `sub`/XNZVC, `NOT` `R11`'s `not`/NZVC — so nothing here is
    /// `INHCC`'s zero-mask row (`R15`), which is `TAS` and `Scc`'s.</item>
    /// <item><c>TST</c> rides <b>column 1</b>, the width pass, while its four siblings ride column 2 —
    /// which is why its long form is the width pass twice and its `_u` second pass is the column-1
    /// rule rather than a cell's mask.</item>
    /// <item>`NEGX` is the one whose first pass is already the clear-only form (`sr_xnzvc_u` at both
    /// passes): the extend chain. `NEG` is not — its low pass writes the ordinary XNZVC. MAME spells
    /// that `_u` either as the finish bit or as the `arx` bit, and at column 2 the two agree — the dump's
    /// two mask sets differ in column 1 alone — so the flag is `Alu`'s `finish`, which is also the
    /// clear-only form.</item>
    /// </list>
    /// The operand order is `b − a` for the sub families with the register in `b`, `b &amp; a` for the
    /// logic ones (`NOT` reads `a` alone), so the second operand is the constant each listing passes.
    /// </summary>
    static (AluRow Row, AluColumn Column, uint Second, bool Chain) SingleOperandCell(SingleOperand kind)
        => kind switch
        {
            SingleOperand.Clr => (AluRow.R4, AluColumn.Two, 0, false),
            SingleOperand.Neg => (AluRow.R5, AluColumn.Two, 0, false),
            SingleOperand.Not => (AluRow.R11, AluColumn.Two, 0, false),
            SingleOperand.Negx => (AluRow.R10, AluColumn.Two, 0, true),
            _ => (AluRow.R15, AluColumn.One, 0xFFFF, false),    // TST
        };

    /// <summary>
    /// "replaces the operand with 0 − operand" (§5.2).
    /// One long single-operand instruction: the operand block, the ALU, and either the two writes
    /// (`nnml2`, `morw2`) or none (`tsml2`).
    ///
    /// <para>
    /// The register form is the same block with no bus cycle of its own: `nnrl1` latches the prefetch's
    /// start and runs the ALU on the low half, `nnrl2` writes it back (`set_16l`) and finishes the flags,
    /// and `roal4` — the shape's closing 2 clocks — writes the high half after the prefetch read. That is
    /// why a fault at the prefetch leaves the destination half-updated, and why the idle state is `TST`'s
    /// to omit (`tsrl2` ends the script).
    /// </para>
    /// </summary>
    async SimTask SingleOperandLongAsync(ushort op)
    {
        SingleOperand kind = SingleOperandKindOf(op);
        (AluRow row, AluColumn column, uint second, bool chain) = SingleOperandCell(kind);

        // A3 (M68000.Decode.cs): the entry after the effective address — is the operand read, or read and
        // written back? TST is the one of the five that does not write, and the plane is where that is
        // decided, not each of this block's four tails.
        bool writesBack = Decode.A3(op) == Decode.EaUse.ReadModifyWrite;

        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 0)                                     // nnrl1, nnrl2, roal4 / tsrl1, tsrl2
        {
            //   ours: the head is `nnrl1` for the four that write back and `tsrl1` for `TST` — the ALU
            //   and its `sr_nzvc`, with `tsrl1`'s `m_at` the register latch — and the closing pair is
            //   `roal4` (`set_16h` and the 2 clocks), named in `AluIntoRegisterAsync`.
            //
            // nnrl1 (137)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2; alu_not(m_da[ry])
            //              sr_nzvc()                                                                  0
            // tsrl1 (125)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = m_da[ry]; m_au = m_au + 2
            //              alu_and(m_da[ry], 0xffff); sr_nzvc()                                       0
            uint result = AluWide(row, _d[reg], second, column: column, chain: chain);

            if (!writesBack)
            {
                // tsrl2 (362)  m_ird = m_ir; alu_and(high16(m_da[ry]), 0xffff); sr_nz_u()
                //              read at m_aob                                                          4
                await TrailingFetchAsync();                // tsrl2 — the instruction's one read
                return;
            }

            // nnrl2 (15e)  set_16l(m_da[ry], m_aluo); alu_not(high16(m_da[ry])); sr_nzvc_u()
            //              read at m_aob                                                              4
            Set16L(reg, Low16(result));                    // nnrl2 — set_16l, before the fetch
            await TrailingFetchAsync();                    // nnrl2 — the instruction's one read
            if (_busFaulted) return;

            Set16H(reg, High16(result));                   // roal4 — set_16h
            await IdleAsync();                             // roal4 — the shape's closing 2 clocks
            return;
        }

        uint? address = await ReadLongEaAsync(mode, reg);
        if (address is null)
        {
            return;
        }

        // nnml1 (2bc)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_at; alu_and(m_dbin, 0x0000)
        //              sr_nzvc(); read at m_aob                                                       4
        await TrailingFetchAsync();                        // nnml1/tsml1 — m_pc = m_au, the one read
        if (_busFaulted) return;

        //   ours: `TST`'s two states are this block's — `tsml1` is the low word's ALU and flags, which
        //   this core makes part of the flags call below, and `tsml2` is the closing read just spent
        //   plus that call's high half (`sr_nz_u`); nothing is written back.
        //
        // tsml1 (3cb)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
        //              alu_and(m_dbin, 0xffff); sr_nzvc()                                             0
        // tsml2 (361)  m_ird = m_ir; alu_and(m_alub, 0xffff); sr_nz_u(); read at m_aob                4
        uint operand = Merge16_32(_alub, _dbin);
        uint outcome = AluWide(row, operand, second, column: column, chain: chain);

        if (!writesBack)
        {
            return;                                        // tsml2 — nothing is written back
        }

        // nnml2 (15d)  m_aob = m_at; m_dbout = m_aluo; m_au = m_at - 2; alu_and(m_alub, 0x0000)
        //              sr_nzvc_u(); write m_dbout at m_aob                                            4
        await WriteWordAsync(address.Value + 2, (ushort)Low16(outcome));   // nnml2 — m_aob = m_at
        if (_busFaulted) return;
        await WriteWordAsync(address.Value, (ushort)High16(outcome));      // morw2 — m_au = m_at - 2
    }

    /// <summary>
    /// "replaces the operand with 0 − operand" (§5.2).
    /// One <b>word</b> or <b>byte</b> single-operand instruction — the same five families, the same ALU
    /// and flags, a different block: `adrw1`/`adrw2`, `pinw1`/`pinw2`, `pdcw1`/`pdcw2`,
    /// `adsw1`/`adsw2`, `aixw*`, `abwl1`/`abll3`, then `nnmw1` + `morw2` (`TST`: `tsmw1` + `mmrw3`,
    /// and no write).
    ///
    /// <para>
    /// The byte forms are the <em>same</em> block, not a third one: `adrw1`/`adrw2` are one script for
    /// both sizes, and only the access's width (and the EA's unit step, one byte instead of two) tells
    /// them apart — the reference's byte read is the word read with a lane mask, `m_edb >>= 8` on an
    /// even address. So <paramref name="size"/> is 1 (word) or 0 (byte) and nothing else in the state
    /// list moves.
    /// </para>
    ///
    /// <para>
    /// Three ways the word block is not the long one shrunk. (1) The register form is `nnrw1` + `roaw2`
    /// with <b>no closing idle</b>: `NOT.w Dn` is 4 clocks (`NOT.l Dn` is 6, `roal4`'s 2 being the
    /// difference). (2) `pdcw1` is a state that writes `m_pc = m_au` before it steps `An` down — the
    /// long form's `pdcl1` does not — so a `-(An)` word operand's fault saves the counter from there.
    /// (3) `pinw2` commits the post-increment <em>before</em> its read (the long form's `pinl3` commits
    /// after both words), so a faulting `(An)+` word read leaves `An` incremented.
    /// </para>
    ///
    /// <para>
    /// `CLR` is in here with a read: the microcode's `clr_bw_*` reads the operand it zeroes (`nnmw1`
    /// runs `alu_and8/alu_and(word, 0)` on `m_dbin`, not on a constant), so a byte `CLR` that only
    /// wrote was 4 clocks short on its 2 099 memory records — the read is the missing access, and it
    /// costs the same 4 as the write. That is the whole reason the byte batch is a port and not a
    /// timing-table edit.
    /// </para>
    /// </summary>
    async SimTask SingleOperandWordOrByteAsync(ushort op, int size)
    {
        SingleOperand kind = SingleOperandKindOf(op);
        (AluRow row, AluColumn column, uint second, bool chain) = SingleOperandCell(kind);

        // A3 (M68000.Decode.cs): as in the long block, the plane says whether the operand is read or read
        // and written back — `TST` is the one that is not.
        bool writesBack = Decode.A3(op) == Decode.EaUse.ReadModifyWrite;

        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 0)                                     // nnrw1, roaw2 / tsrw1, mmrw3
        {
            //   ours: the head is `nnrw1` (the four that write back) or `tsrw1` (`TST`), and the
            //   closing `roaw2` — `set_16l`/`set_8` and the read — is named once, in `QuickWordAsync`,
            //   where the same tail runs; `TST` closes on the pair (`mmrw3`, named in `M68000.cs`).
            //
            // nnrw1 (133)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2; alu_not(m_da[ry])
            //              sr_nzvc()                                                                  0
            // tsrw1 (12d)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = m_da[ry]; m_au = m_au + 2
            //              alu_and(m_da[ry], 0xffff); sr_nzvc()                                       0
            _aluWidth = size;                                          // i=.b or i=.w
            Alu(row, column, _d[reg], second, finish: chain);          // NEGX's is already `_u`
            uint result = _aluo;

            if (!writesBack)
            {
                await TrailingFetchAsync();                // mmrw3 — the instruction's one read
                return;
            }

            if (size == 0)
            {
                SetD(reg, result, 0);   // roaw2 — set_8, before the fetch
            }
            else
            {
                Set16L(reg, result);                       // roaw2 — set_16l, before the fetch
            }

            await TrailingFetchAsync();                    // roaw2 — the instruction's one read
            return;                                        // no closing idle: the word form ends here
        }

        uint? address = await ReadSmallEaAsync(mode, reg, size);
        if (address is null)
        {
            return;
        }

        // tsmw1 (3c3)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
        //              alu_and(m_dbin, 0xffff); sr_nzvc()                                             0
        uint operand = _dbin;                              // a byte arrives in the low lane (adrw2's shift)
        _aluWidth = size;                                  // i=.b or i=.w
        Alu(row, column, operand, second, finish: chain);   // nnmw1/tsmw1 — the ALU and its flags
        uint outcome = _aluo;

        // nnmw1 (2b8)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_at; alu_and(m_dbin, 0x0000)
        //              sr_nzvc(); read at m_aob                                                       4
        await TrailingFetchAsync();                        // nnmw1/tsmw1 — m_pc = m_au, the one read
        if (_busFaulted) return;

        if (!writesBack)
        {
            return;                                        // mmrw3 closes; nothing is written back
        }

        if (size == 0)
        {
            await WriteByteAsync(address.Value, (byte)outcome);   // morw2 — the byte, in its lane
            return;
        }

        await WriteWordAsync(address.Value, (ushort)outcome);     // morw2 — the word at m_at
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The word or byte operand's address and its read — the same EA states the long script uses, with
    /// the word block's own three differences (`adrw1` is a latch with no bus cycle, `pdcw1` begins a
    /// fetch state, `pinw2` commits the increment before the read) and one size-dependent fact: the
    /// unit step is a byte for the byte forms, except on <c>A7</c>, whose byte forms step by two —
    /// MAME's `m_au = m_da[ry] + (ry &lt; 15 ? 1 : 2)` in `pinw1`/`pdcw1`.
    /// </summary>
    async SimTask<uint?> ReadSmallEaAsync(int mode, int reg, int size)
    {
        int step = size == 1 || reg == 7 ? 2 : 1;
        uint address;

        switch (mode)
        {
            case 2:                                        // ais — adrw1, the address and nothing else
                //   ours: one method for the byte and word shapes, so these are the byte listing's text
                //   (`--op 8010`); a word shape renders the same blocks with a plain read (`m_aob & 1`
                //   is the byte's lane). The closing read is `adrw2`'s for `(An)`, `(d16,An)` and the
                //   indexed forms; `pinw2`/`pdcw2` carry theirs in the state that commits the register.
                //
                // adrw1 (006)  m_aob = m_da[ry]; m_at = m_da[ry]; alu_and8(m_dbin, 0xffff)            0
                address = GetA(reg);
                break;

            case 3:                                        // aips — pinw1
                // pinw1 (21c)  m_aob = m_da[ry]; m_alub = m_dbin; m_dcr = m_da[rx]; m_at = m_da[ry];
                //              m_au = m_da[ry] + (ry < 15 ? 1 : 2); alu_or8(m_da[rx], m_dbin)         0
                address = GetA(reg);
                break;

            case 4:                                        // pais — pdcw1 (2 clocks), pdcw2 (the commit)
                // pdcw1 (103)  m_alub = m_dbin; m_pc = m_au; m_dcr = m_da[rx];
                //              m_au = m_da[ry] - (ry < 15 ? 1 : 2); alu_or8(m_da[rx], m_dbin)         2
                BeginFetchState();                         // pdcw1 — m_pc = m_au
                address = GetA(reg) - (uint)step;
                await IdleAsync();
                // pdcw2 (17b)  m_aob = m_au; m_at = m_au; m_da[ry] = m_au; m_au = m_pc;
                //              alu_and8(m_alub, 0xffff); read at m_aob, m_aob & 1 ? 0x00ff : 0xff00;
                //              m_edb >>= 8                                                            4
                SetA(reg, address);
                break;

            case 5:                                        // das — adsw1, out of the queue
            {
                //   adsw2, the latch step that follows, charges 0 — it is named in the indexed
                //   case below, where the same two statements are the shape's.
                //
                // adsw1 (1c2)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob           4
                ushort displacement = await FetchAsync();
                if (_busFaulted) return null;
                address = GetA(reg) + Ext32(displacement);
                break;
            }

            case 6:                                        // dais — aixw0 (2 clocks), then the refill
                //   aixl1's `m_irc & 0x0800` is the branch: aixl2 (`ext32` of the register) or
                //   aixl5 follows, decided inside `IndexValue`; `step_movem()` there is MOVEM's
                //   walk, named where this core steps it. And adsw2 charges 0 — it is the latch
                //   and the counter (`m_at`, `m_au = m_pc + 4`) that `address` derives.
                //   aixl2/aixl5 end on the operand's read, which this core issues once, at the
                //   closing `ReadWordAsync` (adrw2) — one access where the listing has two states.
                //
                // aixl0 (1e3)  alu_ext(m_dbin)                                                        2
                await IdleAsync();
                {
                    // aixl1 (3e2)  m_aob = m_au; m_t = m_irc & 0x0800;
                    //              m_au = m_da[ry] + ext32(m_aluo)                                    0
                    ushort extension = await FetchAsync();
                    if (_busFaulted) return null;
                    // aixl2 (120)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob;
                    //              step_movem()                                                       4
                    // aixl5 (1e0)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob;
                    //              step_movem()                                                       4
                    // adsw2 (02a)  m_aob = m_au; m_at = m_au; m_au = m_pc + 4;
                    //              alu_and8(m_dbin, 0xffff)                                           0
                    address = GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                }

                break;

            case 7:                                        // the absolutes, and `BTST`'s PC-relative pair
                if (reg is 2 or 3)
                {
                    //   ours: `BTST` is the one bit operation whose operand may be PC-relative, and
                    //   the microcode reads it with the *same* two blocks as `(d16,An)` and
                    //   `(d8,An,Xn)` (`adsw1`/`adsw2`, `aixl0`…`aixl5`) with `m_pc` where the mode's
                    //   own base is — so those states are named once, in the two cases above, and
                    //   only the base differs here. The address is the instruction's own PC, the one
                    //   `ConsumedAddress` names (`EaAddressAsync`'s mode 7 case reads it the same way).
                    if (reg == 2)
                    {
                        //   `(d16,PC)` is `adsw1`/`adsw2` — the pair already named in `case 5`, whose
                        //   only difference is the base (`m_pc` here, `m_da[ry]` there), so naming it
                        //   again would be the same state twice in one method
                        ushort displacement = await FetchAsync();
                        if (_busFaulted) return null;
                        address = ConsumedAddress + Ext32(displacement);
                        break;
                    }

                    await IdleAsync();                     // aixl0 — alu_ext(m_dbin), 2 clocks
                    ushort extension = await FetchAsync();
                    if (_busFaulted) return null;
                    address = ConsumedAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                    break;
                }

                if (reg == 0)
                {
                    BeginFetchState();                     // abwl1 — m_pc = m_au
                    // abwl1 (00a)  m_aob = m_au; m_pc = m_au; m_dcr = m_da[rx];
                    //              m_at = ext32(m_dbin); m_au = ext32(m_dbin);
                    //              alu_or8(m_da[rx], m_dbin); read at m_aob                           4
                    ushort absolute = await FetchAsync();
                    if (_busFaulted) return null;
                    address = Ext32(absolute);
                }
                else
                {
                    // abll1 (1e2)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2;
                    //              read at m_aob                                                      4
                    ushort high = await FetchAsync();      // abll1 — no m_pc of its own
                    if (_busFaulted) return null;
                    BeginFetchState();                     // abll2 — m_pc = m_au
                    // abll2 (009)  m_aob = m_au; m_pc = m_au; m_dcr = m_da[rx];
                    //              set_16l(m_at, m_dbin); m_au = merge_16_32(high16(m_at), m_dbin);
                    //              alu_or8(m_da[rx], m_dbin); read at m_aob                           4
                    ushort low = await FetchAsync();
                    if (_busFaulted) return null;
                    address = Merge16_32(high, low);
                }

                break;

            default:                                       // register direct: no address, no operand
                return null;
        }

        // pinw2 (21d)  m_da[ry] = m_au; m_au = m_pc + 2; alu_and8(m_alub, 0xffff);
        //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8                    4
        //
        //   ours: the `(An)+` commit is **after** the access — the long forms' rule and the hardware's.
        //   WinUAE's tester leaves `An` where it stood on a faulting word `(An)+` read, where MAME's
        //   `pinw2` commits before it (#72, T2); the register's value is identical on a clean read, so
        //   only a fault can see the difference.  See the commit below the read.

        //   abll3 is both absolutes' operand read (`(xxx).w` after abwl1, `(xxx).l` after
        //   abll1 and abll2) — the statement the data shapes read through adrw2.
        //
        // adrw2 (024)  m_dcr = m_da[rx]; read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8      4
        // abll3 (004)  m_aob = m_at; m_au = m_pc + 2; alu_and8(m_dbin, 0xffff);
        //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8                        4
        _dbin = size == 0
            ? await ReadByteAsync(address)                 // adrw2 / abll3, in the byte's own lane
            : await ReadWordAsync(address);

        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return null;
        }

        if (mode == 3)
        {
            SetA(reg, address + (uint)step);               // pinw2 — the increment, after the access
        }

        return address;
    }

    // =========================================================================================
    // The two-operand families in size 1 — the word block and three tails
    // =========================================================================================
    //
    // The word forms are **not** the long ones with a mask: the microcode gives them their own state
    // list, and three facts separate it (each one read off the generated handlers and then measured on
    // the corpus's own cycle lists).
    //
    //  (1) The destination's tail is `roaw1`/`roaw2` (`rorw1`/`rrgw2` for `<ea>,Dn`): the ALU and its
    //      flags in a state that has no bus cycle and no idle charge, then `set_16l` and the
    //      instruction's one prefetch read — and **no closing idle**, because `roaw2` ends the script.
    //      So `OR.w Dn,Dn` is 4 clocks where `OR.l Dn,Dn` is 6 (the long form's `roal4`).
    //  (2) The memory tail is `morw1` + `morw2`, and the ALU runs **before** the closing prefetch —
    //      where the long form's `morl1` fetches first and ALUs after. The one write follows the read.
    //  (3) `ADDA`/`SUBA`/`CMPA` in size 1 are the **long** tails. A word source is sign-extended
    //      (`m_at = ext32(m_dbin)` in `romm1`/`cpmm1`) and the ALU runs twice — `alu_add`/`alu_sub` on
    //      the low half, `alu_addc`/`alu_subc` on the high — which is exactly what
    //      `AluIntoRegisterAsync` and the long compare tail already expand. That reuse is where
    //      the timing table's flat 4 was measured short: `ADDA.w` was 144 exact of 2 500.
    //
    // The register-destination and memory-destination word tails are shared by three families that are
    // not ALU families at all — line 0's word immediates (`o#w1` first) and line 5's word quicks (no
    // source read at all) — which is why they are one block and not three.

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// One word instruction of the two-operand families: `<ea>,Dn` (opmode 1), `<ea>,An` (opmode 3 —
    /// ADDA/SUBA/CMPA, which are the long tails) or `Dn,<ea>` (opmode 5, where mode 0 is `EOR.w Dn,Dn`
    /// and the only one of these shapes that writes a register).
    /// </summary>
    async SimTask AluWordAsync(ushort op)
    {
        int line = op >> 12;
        int opmode = (op >> 6) & 0x7;
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        bool comparison = line == 0xB;
        AluLong kind = line switch
        {
            0x8 => AluLong.Or,
            0x9 => AluLong.Sub,
            0xC => AluLong.And,
            0xD => AluLong.Add,
            _ => opmode == 5 ? AluLong.Eor : AluLong.Sub,          // line B: EOR writes, CMP does not
        };

        // The matrix's row is the instruction word's PLA, not this switch: `kind` above is the long
        // tail's spelling, and `row` is the cell's — one selector, keyed on the word (brief trap 4).
        AluRow row = Decode.AluRowOf(op);

        if (opmode == 1)                                          // <ea>,Dn — rorw1/rrgw2, cpmw1/rcaw2
        {
            uint? source = await ReadWordSourceAsync(mode, reg);
            if (source is null)
            {
                return;
            }

            if (comparison)
            {
                await CompareWordTailAsync(row, source.Value, _d[rx] & 0xFFFF);
                return;
            }

            await AluWordIntoDataRegisterAsync(rx, row, source.Value);
            return;
        }

        if (opmode == 3)                                          // <ea>,An — the long tails
        {
            uint? operand = await ReadWordSourceAsync(mode, reg);
            if (operand is null)
            {
                return;
            }

            uint extended = Ext32((ushort)operand.Value);          // romm1/cpmm1 — a word, sign-extended

            if (comparison)
            {
                await CompareLongTailAsync(row, extended, GetA(rx), clocks: 2);    // cpmm1, cprm2, rcal3
                return;
            }

            // romm1, rorm2, rorm3, roml3
            await AluIntoRegisterAsync(Decode.DestinationFile(op), rx, row, extended, clocks: 4);
            return;
        }

        if (mode == 0)                                            // eor_w_dd_ds_df — a register destination
        {
            await AluWordIntoDataRegisterAsync(reg, row, _d[rx] & 0xFFFF);
            return;
        }

        if (mode == 1)
        {
            return;                                                // nothing alterable in memory here
        }

        uint? address = await ReadSmallEaAsync(mode, reg, 1);
        if (address is null)
        {
            return;
        }

        await AluWordIntoMemoryAsync(_d[rx] & 0xFFFF, address.Value, row);
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// Line 0's word immediates — `ori/andi/eori/addi/subi/cmpi .w`: `o#w1` (one program read, and the
    /// state that moves the frame's counter) and then the destination's word tail. The immediate comes
    /// out of the stream <b>before</b> the destination's extension word, which is the whole reason the
    /// old handlers read them the other way round on every indexed and absolute destination.
    /// </summary>
    async SimTask ImmediateWordAsync(ushort op)
    {
        // A2 (M68000.Decode.cs): the entry after `o#w1` — the value's destination and the ALU operation it
        // feeds, named once for the word form and the long one.
        var (kind, feed) = Decode.A2(op);
        AluRow row = Decode.AluRowOf(op);
        int mode = FtuMode;
        int reg = FtuRegister;

        BeginFetchState();                                         // o#w1 — m_pc = m_au
        ushort immediate = await FetchAsync();                     // o#w1 — the one read
        if (_busFaulted)
        {
            return;
        }

        if (feed == Decode.ImmediateFeed.CompareDataRegister)      // rcaw1/rcaw2 — nothing is written
        {
            await CompareWordTailAsync(row, immediate, _d[reg] & 0xFFFF);
            return;
        }

        if (feed == Decode.ImmediateFeed.DataRegister)             // roaw1/roaw2
        {
            await AluWordIntoDataRegisterAsync(reg, row, immediate);
            return;
        }

        uint? address = await ReadSmallEaAsync(mode, reg, 1);
        if (address is null)
        {
            return;
        }

        if (feed == Decode.ImmediateFeed.CompareMemory)            // cpdw1 + mmrw3 — nothing is written
        {
            await CompareWordTailAsync(row, immediate, _dbin);
            return;
        }

        await AluWordIntoMemoryAsync(immediate, address.Value, row);
    }

    /// <summary>
    /// "adds 1–8, encoded in the opcode: the cheapest way to move a pointer" (§5.2).
    /// Line 5's word quicks — `addq.w`/`subq.w`: no extension word (the value is the opcode's own
    /// field, a zero meaning 8), so the script starts at the destination and runs the same three tails.
    /// An address register takes the whole 32 bits and moves no flags (`raql1`'s `m=.....`).
    /// </summary>
    async SimTask QuickWordAsync(ushort op)
    {
        int data = (op >> 9) & 0x7;
        if (data == 0)
        {
            data = 8;
        }

        int mode = FtuMode;
        int reg = FtuRegister;
        AluLong kind = (op & 0x0100) != 0 ? AluLong.Sub : AluLong.Add;
        AluRow row = Decode.AluRowOf(op);

        if (mode == 1)                                             // raql1, roal2, roal3, roal4
        {
            await AluIntoRegisterAsync(Decode.DestinationFile(op), reg, row, (uint)data, clocks: 4);
            return;
        }

        if (mode == 0)                                             // raqw1/roaw1 + roaw2
        {
            await AluWordIntoDataRegisterAsync(reg, row, (uint)data);
            return;
        }

        uint? address = await ReadSmallEaAsync(mode, reg, 1);
        if (address is null)
        {
            return;
        }

        await AluWordIntoMemoryAsync((uint)data, address.Value, row);   // maqw1 + morw2
    }

    // =========================================================================================
    // MOVEP — four byte accesses and two shared tails
    // =========================================================================================
    //
    // `MOVEP` moves a word or a long between a data register and memory as *bytes*, at `(d16,An)` and
    // every other address after it (`+0`, `+2`, `+4`, `+6`), high byte first. The listing is four
    // scripts, and they share their tails: `mpiw3`/`mpiw4` close the word load *and* the long one
    // (`mpil4` is the third byte, `mpiw3` the fourth), and `mpow2`/`mpow3` are the last two bytes of
    // both store forms. That sharing is the ROM's, so it is this method's: one block per byte,
    // named once and reached from both sizes.
    //
    // No state of the family is an idle — the listing's footer reads "0 idle states" — and the family
    // carries no `_own` (`M68000.Timing.cs` answered 0 and all 5 000 records were exact before the
    // port), so what the port adds is the names and the order they sit in. The order is the one the
    // corpus's `transactions` print for every record: the extension word, the two or four bytes, then
    // the instruction's closing read. The handler already did that, and one placement it did not have
    // is `mpil4`'s: the long load commits its high word **before** the last two byte reads, so a fault
    // on either leaves the register half-written.
    //
    // A byte write's mask is the address's own, `(m_aob & 1) ? 0x00ff : 0xff00`, which is why
    // `set_8xh`/`set_8xl` land in the high lane on an even base and in the low one on an odd.

    /// <summary>
    /// "moves 2 or 4 bytes between Dn and every second byte of memory: the 8-bit-peripheral
    /// transfer" (§5.1).
    /// `MOVEP` — `mpiw1`–`mpiw4` (word, memory → Dn), `mpil1`–`mpil4` then the shared
    /// `mpiw3`/`mpiw4` (long), `mpow1`–`mpow3` (word, Dn → memory) and `mpol1`–`mpol3` then the
    /// shared `mpow2`/`mpow3` (long). Bits 7-6 are the form: `00`/`01` memory → register,
    /// `10`/`11` register → memory, word then long.
    /// </summary>
    async SimTask MovepAsync(ushort op)
    {
        int dataReg = (op >> 9) & 0x7;
        int addressReg = op & 0x7;
        int form = (op >> 6) & 0x3;

        // Bits 7-6: 00 and 01 are memory → register (word, long), 10 and 11 are register → memory.
        bool toMemory = form >= 2;
        bool isLong = (form & 1) != 0;

        // the four listings' first state, one statement: the displacement is the queue's own word, so
        // the pop *is* its read, and the address is the register plus it (an address register, which
        // the core maps in `GetA`)
        // mpiw1 (1d2)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob                   4
        // mpil1 (1d6)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob                   4
        // mpow1 (1ca)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob                   4
        // mpol1 (1ce)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]; read at m_aob                   4
        uint address = GetA(addressReg) + (uint)(short)await FetchAsync();
        if (_busFaulted)
        {
            return;
        }

        if (toMemory)
        {
            uint value = _d[dataReg];

            if (isLong)
            {
                // `set_8xh`/`set_8xl` of `high16(m_da[rx])`: the long store's first two bytes are the
                // high half's, high byte first
                // mpol2 (36b)  m_aob = m_au; set_8xh(m_dbout, high16(m_da[rx])); m_au = m_au + 2;
                //              m_program.write_interruptible(m_aob & ~1, m_dbout,
                //              (m_aob & 1) ? 0x00ff : 0xff00)                                         4
                await WriteByteAsync(address, (byte)(value >> 24));
                if (_busFaulted)
                {
                    return;
                }

                // mpol3 (36c)  m_aob = m_au; set_8xl(m_dbout, high16(m_da[rx])); m_au = m_au + 2;
                //              m_program.write_interruptible(m_aob & ~1, m_dbout,
                //              (m_aob & 1) ? 0x00ff : 0xff00)                                         4
                await WriteByteAsync(address + 2, (byte)(value >> 16));
                if (_busFaulted)
                {
                    return;
                }
            }

            // …and these two are the *low* half's, in both sizes: the word store is the long store's
            // last two states, which is why they are named once (`set_8xh`, then `set_8xl`)
            // mpow2 (36d)  m_aob = m_au; m_ir = m_irc; set_8xh(m_dbout, m_da[rx]); m_au = m_au + 2;
            //              m_program.write_interruptible(m_aob & ~1, m_dbout,
            //              (m_aob & 1) ? 0x00ff : 0xff00)                                             4
            await WriteByteAsync(isLong ? address + 4 : address, (byte)(value >> 8));
            if (_busFaulted)
            {
                return;
            }

            // mpow3 (36e)  m_aob = m_au; set_8xl(m_dbout, m_da[rx]); m_au = m_pc + 4;
            //              m_program.write_interruptible(m_aob & ~1, m_dbout,
            //              (m_aob & 1) ? 0x00ff : 0xff00)                                             4
            await WriteByteAsync(isLong ? address + 6 : address + 2, (byte)value);

            // the closing pair is the loop's, in `CloseInstructionAsync`: b (363) + mmrw3 (34c)
            return;
        }

        uint loaded;

        if (isLong)
        {
            // mpil2 (29e)  m_aob = m_au; m_au = m_au + 2; read at m_aob, m_aob & 1 ? 0x00ff : 0xff00;
            //              m_edb >>= 8; set_8h(m_dbin, m_edb)                                         4
            loaded = (uint)await ReadByteAsync(address) << 24;
            if (_busFaulted)
            {
                return;
            }

            // mpil3 (34e)  m_aob = m_au; m_au = m_au + 2; read at m_aob, m_aob & 1 ? 0x00ff : 0xff00;
            //              m_edb >>= 8; set_8(m_dbin, m_edb)                                          4
            loaded |= (uint)await ReadByteAsync(address + 2) << 16;
            if (_busFaulted)
            {
                return;
            }

            // the long load's register commit sits before its last two reads: `set_16h` of the two
            // bytes just read, which is what `m_dbin` holds at that point
            // mpil4 (34f)  m_aob = m_au; set_16h(m_da[rx], m_dbin); m_au = m_au + 2;
            //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8;
            //              set_8h(m_dbin, m_edb)                                                      4
            Set16H(dataReg, High16(loaded));           // mpil4 — set_16h, before the third byte
            loaded |= (uint)await ReadByteAsync(address + 4) << 8;
            if (_busFaulted)
            {
                return;
            }
        }
        else
        {
            // mpiw2 (29a)  m_aob = m_au; m_au = m_au + 2; read at m_aob, m_aob & 1 ? 0x00ff : 0xff00;
            //              m_edb >>= 8; set_8h(m_dbin, m_edb)                                         4
            loaded = (uint)await ReadByteAsync(address) << 8;
            if (_busFaulted)
            {
                return;
            }
        }

        // the last byte — the word load's second and the long load's fourth, which is the one state
        // the ROM gives both listings
        // mpiw3 (368)  m_aob = m_au; m_ir = m_irc; m_au = m_pc + 4;
        //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8; set_8(m_dbin, m_edb)  4
        loaded |= await ReadByteAsync(isLong ? address + 6 : address + 2);
        if (_busFaulted)
        {
            return;
        }

        // `set_16l` of `m_dbin` — the low word, in both sizes, and the closing read after it
        // mpiw4 (36a)  m_aob = m_au; m_ird = m_ir; m_pc = m_au; set_16l(m_da[rx], m_dbin);
        //              m_au = m_au + 2; read at m_aob                                                 4
        Set16L(dataReg, Low16(loaded));                // mpiw4 — set_16l, before the closing read
        await TrailingFetchAsync();                    // mpiw4 — the instruction's one read
    }

    // =========================================================================================
    // The bit operations — BTST/BCHG/BCLR/BSET: one block, five scripts
    // =========================================================================================
    //
    // Bits 7-6 are the operation (0 test, 1 change, 2 clear, 3 set) and bit 8 says where the bit
    // number lives — a data register's value, or the extension word behind the opcode — so the
    // operation field shares its space with the number's own source. `MOVEP` sits in that space too
    // (`mode = 1`, which no bit operation can use) and stays a handler; the inventory's 69 shapes
    // are these four mnemonics, on every data-alterable EA and on the two PC-relative forms `BTST`
    // alone may use.
    //
    // **The four are four methods, not one**, because the ROM reuses the states and changes the
    // ALU's text under them: `bcsr2` is `alu_eor` for `BCHG` and `alu_or` for `BSET`, `bclr2` is its
    // own — and a state may be named once in a method, so one method carrying all four would have to
    // name `bcsr2` twice with two different statements. `BTST` takes a fifth: `013c` is a listing of
    // its own whose `btsr2` reads `m_dt` (`alu_and8`) where `0100`'s reads `m_da[ry]` (`alu_and`),
    // and the ROM keeps that pair in both.
    //
    // A data-register destination is a **long** operand whatever the operation field says, and the
    // half a state touches is chosen by the bit number's bit 4 (`m_t = m_dcr & 0x10` in
    // `btsr2`/`bcsr2`/`bclr2`): below 16 the low word, at 16 and above the high one. So `bit & 31`
    // is the whole rule, and the branch the listing takes at its read state is the branch below —
    // which is also why `BTST`'s two register tails are alternatives and not a sequence.
    //
    // The memory forms end three different ways, and that is the ROM's own text: `BTST` runs `btsm1`
    // (its ALU and `sr_z`) and then the closing read (`mmrw3`); `BCHG`/`BSET` land their read
    // (`bcsm1`) **before** the write (`bcsm2`); `BCLR` gets two states of its own for that same work
    // — `bclm1`, uncharged, its latch and ALU, then `bclm2`'s read — before the shared write.
    //
    //   ours: the head states (`btsr1`/`bcsr1`/`bclr1`/`btsi1`) are the decoder's bookkeeping —
    //   `m_pc = m_au` is the position `TrailingFetchAsync` copies, `m_dcr`/`m_at` latches this core
    //   reads straight off the registers — and the operand's address states are `ReadSmallEaAsync`'s,
    //   named there (`adrw1`, `pinw1`, `pdcw1`/`pdcw2`, `adsw1`/`adsw2`, `aixl0`…`aixl5`, `abwl1`,
    //   `abll1`/`abll2`, `adrw2`/`abll3`), as are the two extension-word reads (`o#w1` in
    //   `ReadLongImmediateAsync`, `e#w1` in `ReadLongStreamOrImmediateAsync`). The flag is the last
    //   register state's `alu_and`, asked of the half the write did not change, so `sr_z()` is the
    //   complement of the tested bit — one expression serves both halves.

    /// <summary>
    /// "Z always reports the bit's previous value, complemented: Z=1 means the bit was 0" (§5.3).
    /// Line 0's bit operations: the bit number first — the static form reads it out of the extension
    /// word (`o#w1`, one read), the register form out of a data register — then the operation's own
    /// script.
    /// </summary>
    async SimTask BitOperationAsync(ushort op)
    {
        int operation = (op >> 6) & 0x3;   // 0 BTST, 1 BCHG, 2 BCLR, 3 BSET
        bool registerBit = (op & 0x0100) != 0;

        uint bitNumber = registerBit ? _d[(op >> 9) & 0x7] : (uint)(await FetchAsync() & 0xFF);
        if (_busFaulted) return;
        DcrEquals(bitNumber);              // the head states' m_dcr = m_da[rx] / the extension word

        switch (operation)
        {
            case 1: await BitChangeAsync(op, bitNumber); return;
            case 2: await BitClearAsync(op, bitNumber); return;
            case 3: await BitSetAsync(op, bitNumber); return;
            default: await BitTestAsync(op, bitNumber); return;
        }
    }

    /// <summary>
    /// "tests one bit and nothing else; the only bit op that is pure read" (§5.3).
    /// `BTST` — the one operation that writes nothing. A data-register destination ends on
    /// `btsr3`/`bcsr4` (either, by the bit number's bit 4; `bcsr4` writes the low half back
    /// unchanged); the memory byte ends on `btsm1` and the closing read.
    /// </summary>
    async SimTask BitTestAsync(ushort op, uint bitNumber)
    {
        int reg = FtuRegister;

        if (FtuMode == 0)
        {
            // btsr1 (3e7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]; m_at = m_da[rx]
            //              m_au = m_da[ry]; alu_eor(m_da[rx], m_da[ry])                               0
            // btsr2 (0e7)  m_t = m_dcr & 0x10; m_alub = m_da[ry]; m_au = m_pc + 2
            //              alu_and(m_da[ry], 0xffff); read at m_aob                                   4
            // btsr3 (044)  m_ird = m_ir; alu_and(high16(m_da[ry]), 1 << (m_dcr & 15)); sr_z()         2
            // bcsr4 (0c4)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); alu_and(m_alub, 1 << (m_dcr & 15))
            //              sr_z()                                                                     2
            ushort line = Decoder4To16(_dcr);           // the decoder's one-hot line
            bool high = Branch(BranchCondition.D4).Level;   // btsr2's m_t = m_dcr & 0x10
            bool set = ((high ? High16(_d[reg]) : _d[reg] & 0xFFFF) & line) != 0;

            await TrailingFetchAsync();                // btsr2 — the instruction's one read
            if (_busFaulted) return;

            _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
            await IdleAsync();                         // btsr3 / bcsr4 — the shape's closing 2
            return;
        }

        if (FtuMode == 7 && reg == 4)
        {
            await BitTestImmediateAsync(bitNumber);
            return;
        }

        uint? address = await ReadSmallEaAsync(FtuMode, reg, 0);
        if (address is null) return;

        // btsm1 (215)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
        //              alu_and8(m_dbin, 1 << (m_dcr & 7)); sr_z()                                     0
        bool wasSet = (((byte)_dbin >> (int)(bitNumber & 7)) & 1) != 0;
        _sr = (ushort)(wasSet ? _sr & ~FlagZ : _sr | FlagZ);
        // mmrw3 (34c)  m_ird = m_ir; read at m_aob                                                    4
        await TrailingFetchAsync();                    // mmrw3 — the instruction's one read
    }

    /// <summary>
    /// "tests one bit and nothing else; the only bit op that is pure read" (§5.3).
    /// `BTST Dn,#data` — the test's third shape and a listing of its own (`013c`): the data word is
    /// the EA's immediate (`e#w1`), `btsi1` latches the number, and the tail is the same pair with
    /// the byte ALU (`alu_and8`) on `m_dt` instead of the register's `alu_and`.
    /// </summary>
    async SimTask BitTestImmediateAsync(uint bitNumber)
    {
        // btsi1 (0ab)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]
        //              set_16h(m_dt, high16(m_at))                                                    0
        ushort immediate = await FetchAsync();         // e#w1 — the data word
        if (_busFaulted) return;

        // btsr2 (0e7)  m_t = m_dcr & 0x10; m_alub = m_dt; m_au = m_pc + 2; alu_and8(m_dt, 0xffff)
        //              read at m_aob                                                                  4
        await TrailingFetchAsync();                    // btsr2 — the instruction's second read
        if (_busFaulted) return;

        // bcsr4 (0c4)  m_ird = m_ir; set_16l(m_dt, m_aluo); alu_and8(m_alub, 1 << (m_dcr & 7));
        //              sr_z()                                                                         2
        // btsr3 (044)  m_ird = m_ir; alu_and8(high16(m_dt), 1 << (m_dcr & 7)); sr_z()                 2
        bool immediateSet = (((immediate & 0xFF) >> (int)(bitNumber & 7)) & 1) != 0;
        _sr = (ushort)(immediateSet ? _sr & ~FlagZ : _sr | FlagZ);
        await IdleAsync();                             // bcsr4 / btsr3 — the shape's closing 2
    }

    /// <summary>
    /// "tests a bit, complements it, writes the operand back" (§5.3).
    /// `BCHG` — the exchange, in a method of its own because `bcsr2`'s ALU is `alu_eor` where
    /// `BSET`'s is `alu_or`. The low half below 16 (`bcsr4`), the high one at 16 and above
    /// (`bcsr3`, then `bcsr5`'s `set_16h`); the memory byte reads (`bcsm1`) before it writes.
    /// </summary>
    async SimTask BitChangeAsync(ushort op, uint bitNumber)
    {
        int reg = FtuRegister;

        if (FtuMode == 0)
        {
            // bcsr1 (3ef)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]; m_at = m_da[rx]
            //              m_au = m_da[ry]; alu_eor(m_da[rx], m_da[ry])                               0
            // bcsr2 (06a)  m_t = m_dcr & 0x10; m_alub = m_da[ry]; m_au = m_pc + 2
            //              alu_eor(m_da[ry], 1 << (m_dcr & 15)); read at m_aob                        4
            ushort line = Decoder4To16(_dcr);           // bcsr1's m_dcr = m_da[rx]
            bool high = Branch(BranchCondition.D4).Level;   // bcsr2's m_t = m_dcr & 0x10
            bool set = ((high ? High16(_d[reg]) : _d[reg] & 0xFFFF) & line) != 0;
            await TrailingFetchAsync();                // bcsr2 — the instruction's one read
            if (_busFaulted) return;

            if (!high)
            {
                // bcsr4 (0c4)  m_ird = m_ir; set_16l(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
                Set16L(reg, _d[reg] ^ line);
                _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
                await IdleAsync();                     // bcsr4 — the shape's closing 2
                return;
            }

                // bcsr3 (084)  m_alub = high16(m_da[ry]); alu_eor(high16(m_da[ry]),;
                //              1 << (m_dcr & 15))                                                     2
                // bcsr5 (0a1)  m_ird = m_ir; set_16h(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
            Set16H(reg, High16(_d[reg]) ^ line);
            _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
            await IdleAsync();                         // bcsr3 — the high word's exchange
            await IdleAsync();                         // bcsr5 — the shape's closing 2
            return;
        }

        uint? address = await ReadSmallEaAsync(FtuMode, reg, 0);
        if (address is null) return;

        byte current = (byte)_dbin;
        int position = (int)(bitNumber & 7);
        bool wasSet = ((current >> position) & 1) != 0;
        // bcsm1 (081)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_pc = m_au; m_au = m_au + 2
        //              alu_eor8(m_dbin, 1 << (m_dcr & 7)); read at m_aob                              4
        await TrailingFetchAsync();                    // bcsm1 — the fetch lands before the write
        if (_busFaulted) return;

        // bcsm2 (082)  m_aob = m_at; m_ird = m_ir; set_8xl(m_dbout, m_aluo)
        //              alu_and8(m_alub, 1 << (m_dcr & 7)); sr_z()
        //              m_program.write_interruptible(m_aob & ~1, m_dbout,
        //              (m_aob & 1) ? 0x00ff : 0xff00)                                                 4
        await WriteByteAsync(address.Value, (byte)(current ^ (1u << position)));
        if (_busFaulted) return;
        _sr = (ushort)(wasSet ? _sr & ~FlagZ : _sr | FlagZ);
    }

    /// <summary>
    /// "tests a bit, clears it, writes back" (§5.3).
    /// `BCLR` — the one operation whose memory form has states of its own: `bclm1` is the latch and
    /// the ALU (uncharged), `bclm2` the read, and the write is the family's shared `bcsm2`. The
    /// register form clears the low word at `bclr4` + `bcsr4`, or the high one across `bclr3`,
    /// `bclr5` and `bcsr5`.
    /// </summary>
    async SimTask BitClearAsync(ushort op, uint bitNumber)
    {
        int reg = FtuRegister;

        if (FtuMode == 0)
        {
            // bclr1 (3eb)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]; m_at = m_da[rx]
            //              m_au = m_da[ry]; alu_or(m_da[rx], m_da[ry])                                0
            // bclr2 (06e)  m_t = m_dcr & 0x10; m_alub = m_da[ry]; m_au = m_pc + 2
            //              alu_or(m_da[ry], 1 << (m_dcr & 15)); read at m_aob                         4
            ushort line = Decoder4To16(_dcr);           // bclr1's m_dcr = m_da[rx]
            bool high = Branch(BranchCondition.D4).Level;   // bclr2's m_t = m_dcr & 0x10
            bool set = ((high ? High16(_d[reg]) : _d[reg] & 0xFFFF) & line) != 0;
            await TrailingFetchAsync();                // bclr2 — the instruction's one read
            if (_busFaulted) return;

            if (!high)
            {
                // bclr4 (0cc)  alu_eor(m_aluo, 1 << (m_dcr & 15))                                     2
                // bcsr4 (0c4)  m_ird = m_ir; set_16l(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
                Set16L(reg, _d[reg] & ~(uint)line);
                _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
                await IdleAsync();                     // bclr4 — the clear itself
                await IdleAsync();                     // bcsr4 — the shape's closing 2
                return;
            }

                // bclr3 (08c)  m_alub = high16(m_da[ry]); alu_or(high16(m_da[ry]), 1 << (m_dcr & 15)) 2
                // bclr5 (0c8)  alu_eor(m_aluo, 1 << (m_dcr & 15))                                     2
                // bcsr5 (0a1)  m_ird = m_ir; set_16h(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
            Set16H(reg, High16(_d[reg]) & ~(uint)line);
            _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
            await IdleAsync();                         // bclr3 — the high word's latch
            await IdleAsync();                         // bclr5 — the clear itself
            await IdleAsync();                         // bcsr5 — the shape's closing 2
            return;
        }

        uint? address = await ReadSmallEaAsync(FtuMode, reg, 0);
        if (address is null) return;

        byte current = (byte)_dbin;
        int position = (int)(bitNumber & 7);
        bool wasSet = ((current >> position) & 1) != 0;
        // bclm1 (069)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_ftu = m_sr
        //              alu_or8(m_dbin, 1 << (m_dcr & 7))                                              0
        // bclm2 (067)  m_pc = m_au; m_au = m_au + 2; alu_eor8(m_aluo, 1 << (m_dcr & 7));
        //              read at m_aob                                                                  4
        await TrailingFetchAsync();                    // bclm2 — the instruction's trailing fetch
        if (_busFaulted) return;

        // bcsm2 (082)  m_aob = m_at; m_ird = m_ir; set_8xl(m_dbout, m_aluo)
        //              alu_and8(m_alub, 1 << (m_dcr & 7)); sr_z()
        //              m_program.write_interruptible(m_aob & ~1, m_dbout,
        //              (m_aob & 1) ? 0x00ff : 0xff00)                                                 4
        await WriteByteAsync(address.Value, (byte)(current & ~(1u << position)));
        if (_busFaulted) return;
        _sr = (ushort)(wasSet ? _sr & ~FlagZ : _sr | FlagZ);
    }

    /// <summary>
    /// "tests a bit, sets it, writes back" (§5.3).
    /// `BSET` — `BCHG`'s script with `alu_or` under it: `bcsr2` sets, `bcsr4`/`bcsr5` commit the low
    /// or the high half, and the memory form reads (`bcsm1`) before it writes (`bcsm2`).
    /// </summary>
    async SimTask BitSetAsync(ushort op, uint bitNumber)
    {
        int reg = FtuRegister;

        if (FtuMode == 0)
        {
            // bcsr1 (3ef)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]; m_at = m_da[rx]
            //              m_au = m_da[ry]; alu_or(m_da[rx], m_da[ry])                                0
            // bcsr2 (06a)  m_t = m_dcr & 0x10; m_alub = m_da[ry]; m_au = m_pc + 2
            //              alu_or(m_da[ry], 1 << (m_dcr & 15)); read at m_aob                         4
            ushort line = Decoder4To16(_dcr);           // bcsr1's m_dcr = m_da[rx]
            bool high = Branch(BranchCondition.D4).Level;   // bcsr2's m_t = m_dcr & 0x10
            bool set = ((high ? High16(_d[reg]) : _d[reg] & 0xFFFF) & line) != 0;
            await TrailingFetchAsync();                // bcsr2 — the instruction's one read
            if (_busFaulted) return;

            if (!high)
            {
                // bcsr4 (0c4)  m_ird = m_ir; set_16l(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
                Set16L(reg, _d[reg] | line);
                _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
                await IdleAsync();                     // bcsr4 — the shape's closing 2
                return;
            }

                // bcsr3 (084)  m_alub = high16(m_da[ry]); alu_or(high16(m_da[ry]), 1 << (m_dcr & 15)) 2
                // bcsr5 (0a1)  m_ird = m_ir; set_16h(m_da[ry], m_aluo)
                //              alu_and(m_alub, 1 << (m_dcr & 15)); sr_z()                             2
            Set16H(reg, High16(_d[reg]) | line);
            _sr = (ushort)(set ? _sr & ~FlagZ : _sr | FlagZ);
            await IdleAsync();                         // bcsr3 — the high word's latch
            await IdleAsync();                         // bcsr5 — the shape's closing 2
            return;
        }

        uint? address = await ReadSmallEaAsync(FtuMode, reg, 0);
        if (address is null) return;

        byte current = (byte)_dbin;
        int position = (int)(bitNumber & 7);
        bool wasSet = ((current >> position) & 1) != 0;
        // bcsm1 (081)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_pc = m_au; m_au = m_au + 2
        //              alu_or8(m_dbin, 1 << (m_dcr & 7)); read at m_aob                               4
        await TrailingFetchAsync();                    // bcsm1 — the fetch lands before the write
        if (_busFaulted) return;

        // bcsm2 (082)  m_aob = m_at; m_ird = m_ir; set_8xl(m_dbout, m_aluo)
        //              alu_and8(m_alub, 1 << (m_dcr & 7)); sr_z()
        //              m_program.write_interruptible(m_aob & ~1, m_dbout,
        //              (m_aob & 1) ? 0x00ff : 0xff00)                                                 4
        await WriteByteAsync(address.Value, (byte)(current | (1u << position)));
        if (_busFaulted) return;
        _sr = (ushort)(wasSet ? _sr & ~FlagZ : _sr | FlagZ);
    }

    // ---- the three word tails ----------------------------------------------------------------

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// rorw1/roaw1 + rrgw2/roaw2 — the word result into a data register: the ALU and its flags (a state
    /// with no bus cycle and no idle), `set_16l` <em>before</em> the instruction's one read, and no
    /// closing idle. `X` follows `C` for ADD/SUB and stays put for OR/AND/EOR.
    /// </summary>
    async SimTask AluWordIntoDataRegisterAsync(int rx, AluRow row, uint source)
    {
        uint destination = _d[rx] & 0xFFFF;
        //   ours: the two sources' ALU states are one cell — `Alu(row, AluColumn.Two, …)` — where the
        //   listing has `romw1` for a memory operand and `rorw1` for a register or an immediate one,
        //   and both listings end on the same tail `rrgw2`: the destination's write and the
        //   instruction's one read. The byte shapes render those three states as `alu_or8`/`set_8`
        //   (`--op 8010`); the states are the same ones. EOR's word form is a third pair on the same
        //   request (`--op b140`, and `b100` for the byte one, whose `set_16l` is a
        //   `set_8`) — the same shape with `alu_eor`; and the quicks' head (`raqw1`, `--op 5040`) is a
        //   fifth on the same call, its `m_dt = ext32(m_ftu)` the opcode's own value.
        //
        // romw1 (1c3)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin);
        //              alu_or(m_dbin, m_da[rx]); sr_nzvc()                                            0
        // rorw1 (1c1)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry]);
        //              alu_or(m_da[ry], m_da[rx]); sr_nzvc()                                          0
        // raqw1 (2d8)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dt = ext32(m_ftu)
        //              alu_add(m_ftu, m_da[ry]); sr_xnzvc()                                           0
        // rrgw2 (27a)  m_ird = m_ir; set_16l(m_da[rx], m_aluo); m_au = m_pc + 2; read at m_aob        4
        // roaw1 (100)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; alu_eor(m_da[rx], m_da[ry]); sr_nzvc()0
        // roaw2 (08b)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2; read at m_aob        4
        _aluWidth = 1;                                             // i=.w
        Alu(row, AluColumn.Two, source, destination);              // the row's primary cell
        uint result = _aluo;

        Set16L(rx, result);                                        // roaw2 — set_16l, before the read
        await TrailingFetchAsync();                                // roaw2 — the instruction's one read
    }

    /// <summary>
    /// "computes Dn − source and keeps only the flags: the comparison of an if" (§5.2).
    /// cpmw1 + rcaw2 (`cmpi`'s rcaw1/rcaw2, `cpdw1`/`mmrw3` for a memory destination) — a word
    /// comparison: the subtract and its flags, the one read, nothing written and no closing idle. The
    /// long compare's `rcal3` is a long-shape state and the word form does not have it.
    /// </summary>
    async SimTask CompareWordTailAsync(AluRow row, uint source, uint destination)
    {
        //   ours: one subtract and one flags call carry four heads — `cpmw1` when the operand came from
        //   memory (`--op b050`), `cprw1` when it was a register (`b040`), `cpdw1` when the *destination*
        //   is the memory side (`0c50`, `CMPI`'s form) and `rcaw1` for an immediate against a data
        //   register (`0c40`); the one read after the flags is `rcaw2` (`mmrw3` for a memory
        //   destination, named in `M68000.cs`).
        //
        // cpmw1 (1d3)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_dbin)
        //              alu_sub(m_dbin, m_da[rx]); sr_nzvc()                                           0
        // cprw1 (1d1)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
        //              alu_sub(m_da[ry], m_da[rx]); sr_nzvc()                                         0
        // cpdw1 (087)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2; alu_sub(m_dt, m_dbin)
        //              sr_nzvc()                                                                      0
        // rcaw1 (108)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; alu_sub(m_dt, m_da[ry]); sr_nzvc()    0
        _aluWidth = 1;                                             // i=.w
        Alu(row, AluColumn.Two, source, destination);              // cpmw1 — the subtract, and its mask
                                                                    // leaves X alone (row 6's NZVC)

        // rcaw2 (23a)  m_ird = m_ir; m_au = m_pc + 2; read at m_aob                                   4
        await TrailingFetchAsync();                                // rcaw2
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// morw1 + morw2 — the word written back to memory. The ALU and its flags run <b>before</b> the
    /// closing prefetch (the long tail fetches first), and the store follows it, so an odd destination
    /// still leaves the flags of the operation that was made.
    /// </summary>
    async SimTask AluWordIntoMemoryAsync(uint source, uint address, AluRow row)
    {
        uint destination = _dbin;
        _aluWidth = 1;                                             // i=.w
        Alu(row, AluColumn.Two, source, destination);
        uint result = _aluo;

        // morw1 (299)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_at; alu_or8(m_dt, m_dbin);
        //              sr_nzvc(); read at m_aob                                                       4
        // maqw1 (2f3)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dt = ext32(m_ftu); m_au = m_at
        //              alu_add(m_ftu, m_dbin); sr_xnzvc(); read at m_aob                              4
        await TrailingFetchAsync();                                // morw1 — m_pc = m_au, the one read
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; set_8xl(m_dbout, m_aluo); m_au = m_pc + 2;
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(address, (ushort)result);              // morw2
    }

    // =========================================================================================
    // MOVE — lines 3 (word) and 2 (long), and MOVEA
    // =========================================================================================
    //
    // `MOVE` is the family whose *destination* tail is not the ALU families' tail for the same
    // effective address, and the difference is where the instruction's one closing read sits. The
    // microcode's own handlers say it per class, and the corpus's transactions confirm every one
    // (`R` a program read, `W` the store, `n2` an idle state):
    //
    //   dest         register/immediate source        memory source
    //   Dn           R                                (source reads) R
    //   An (MOVEA)   R                                R
    //   (An)         W R
    //   (An)+        W R                              (source reads) W R
    //   -(An)        R W
    //   (d16,An)     R W R                            R W R
    //   (d8,An,Xn)   n2 R W R
    //   (xxx).w      R W R
    //   (xxx).l      R R W R                          R W R R
    //
    // Two of those are the classes #74 and row 74 already pinned, and they are why this family was
    // left for last: a plain `MOVE` into `-(An)` issues its closing read **before** the store (an
    // odd destination keeps the read and loses the write), where every other instruction stores
    // first; and an `(xxx).l` destination takes the address's low word **out of the queue** rather
    // than reading it, which is `FetchMoveAbsoluteLongAsync`/`_queueShort` and the two closing reads
    // `CloseAfterLongDestinationAsync` already performs. With a source that cost no bus cycle the
    // class prefetches the word after the address *before* the store — the R R W R row above.
    //
    // The register commits are the other half: `(An)+` steps its register **after** the store
    // (`mmiw2`/`rmil3`) and `-(An)` steps it **with** the store (`mmmw2`), so a faulting store
    // leaves `An` where it stood in both — where the old handlers committed the step while they
    // addressed the operand. MOVEA takes the whole 32-bit value and calls **no flag update at all**
    // (`i=......f` on every one of its states).

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// One <c>MOVE</c>/<c>MOVEA</c>: the source block the ALU families use, the flags the move sets
    /// (not the store), then the destination class's own tail.
    /// </summary>
    async SimTask MoveScriptAsync(ushort op, int size)
    {
        int sourceMode = (op >> 3) & 0x7;
        int sourceReg = op & 0x7;
        int destinationMode = (op >> 6) & 0x7;
        int destinationReg = (op >> 9) & 0x7;

        uint? source = size == 2
            ? await ReadLongSourceAsync(sourceMode, sourceReg)
            : await ReadWordSourceAsync(sourceMode, sourceReg);
        if (source is null)
        {
            return;
        }

        uint value = size == 2 ? source.Value : source.Value & 0xFFFF;
        bool noBusCycle = MoveSourceTakesNoBusCycle(sourceMode, sourceReg);

        // the flags are the *move's*, and where inside the store they land is per class (they are
        // `sr_nzvc` on the low word and `sr_nz_u` on the high one, in the state the class puts them).
        // A word destination latches the whole value in one state, so its flags are always up before
        // the store and this sets them once; a long memory store's two updates are the block's own
        // business (see <see cref="WriteMoveLongAsync"/>), because a fault can fall between them.
        if (destinationMode != 1 && (size == 1 || destinationMode == 0))
        {
            if (size == 2)
            {
                AluWide(AluRow.R2, value, 0xFFFF, column: AluColumn.One);   // rrgl1/rrgl2
            }
            else
            {
                _aluWidth = 1;                                              // i=.w
                Alu(AluRow.R2, AluColumn.One, value, 0xFFFF);               // rrgw1/mrgw1 · sr_nzvc
            }
        }

        await MoveStoreAsync(destinationMode, destinationReg, size, value, noBusCycle);
    }

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// Whether the <c>MOVE</c>'s source cost a bus cycle of its own — a data or address register
    /// direct, or an immediate. Only the absolute-long destination reads it (the reference's
    /// `MOVE_bw_AbsoluteLong_prefetch_first` class), and it is the source field of the *opcode*, not
    /// a property of the tail.
    /// </summary>
    static bool MoveSourceTakesNoBusCycle(int mode, int reg) =>
        mode is 0 or 1 || (mode == 7 && reg == 4);

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// The destination class's tail — one block per row of the table above, the states in the
    /// microcode's order.
    /// </summary>
    async SimTask MoveStoreAsync(int mode, int reg, int size, uint value, bool sourceTakesNoBusCycle)
    {
        switch (mode)
        {
            case 0:                                            // mrgw1 + mmrw3 / mrgl1 + mrgl2
                //   ours: the head is the *source's* class — `rrgw1`/`rrgl1` when the source cost no
                //   bus cycle (a register or an immediate: `--op 3000`, `303c`, `2000`) and
                //   `mrgw1`/`mrgl1` when it did (`--op 3033`, `2033`); the read that follows is
                //   `rrgw2`/`rrgl2` for the first class and the loop's closing pair for the second. The
                //   long destination's flags are the listing's two updates (the low word's `sr_nzvc`,
                //   then the high one's `sr_nz_u`) — `rrgl1`/`rrgl2` are the *width pass* run twice, so
                //   `MoveScriptAsync` asks row 2's column 1 for both; `rrgw1`'s latch is
                //   `m_at = m_dt` on an immediate and `m_at = m_da[ry]` on a register source, and
                //   the byte shapes render the same heads with `set_8`/`alu_and8` (`--op 1000`).
                //
                // rrgw1 (121)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = m_dt; m_au = m_au + 2;
                //              alu_and(m_dt, 0xffff); sr_nzvc()                                       0
                // mrgw1 (29b)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; set_16l(m_da[rx], m_dbin);
                //              m_au = m_au + 2; alu_and(m_dbin, 0xffff); sr_nzvc()                    0
                // rrgw2 (27a)  m_ird = m_ir; set_16l(m_da[rx], m_aluo); m_au = m_pc + 2;
                //              read at m_aob                                                          4
                // rrgl1 (129)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = m_da[ry];
                //              m_au = m_au + 2; alu_and(m_da[ry], 0xffff); sr_nzvc()                  0
                // rrgl2 (278)  m_ird = m_ir; alu_and(high16(m_da[ry]), 0xffff); sr_nz_u();
                //              m_da[rx] = m_at; read at m_aob                                         4
                // mrgl1 (29f)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; set_16l(m_da[rx], m_dbin);
                //              m_au = m_au + 2; alu_and(m_dbin, 0xffff); sr_nzvc()                    0
                // mrgl2 (36f)  m_ird = m_ir; set_16h(m_da[rx], m_alue); alu_and(m_alub, 0xffff);
                //              sr_nz_u(); read at m_aob                                               4
                if (size == 2)
                {
                    SetD(reg, value);
                }
                else
                {
                    Set16L(reg, value);
                }

                BeginFetchState();                             // mrgw1 — m_pc = m_au
                await TrailingFetchAsync();                    // mmrw3
                return;

            case 1:                                            // MOVEA — rrgm1/rrgl2, no flag call at all
                //   ours: `rrgm1` is the word form's head when the source took no bus cycle and
                //   `mrgm1` when it was a memory operand (the same latch off the source's read); its
                //   `m_at`/`m_da[rx]`, the ALU and the flags are `MoveScriptAsync`'s, and `rrgl1` the
                //   long form's (case 0). The tail is `rrgl2`, named in `TrailingFetchAsync` too, where
                //   its read is.
                //
                // rrgm1 (279)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
                //              m_au = m_au + 2                                                        0
                // mrgm1 (158)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_da[rx] = ext32(m_dbin)
                //              m_au = m_au + 2                                                        0
                SetA(reg, size == 2 ? value : Ext32((ushort)value));
                BeginFetchState();
                await TrailingFetchAsync();
                return;

            case 2:                                            // (An) — mmrw1/mmrw2/mmrw3, rmrl1..rmrl3
            {
                //   ours: the store's head is the *source's* class — `rmrw1` for a register or an
                //   immediate one (`--op 3080`), `mmrw1` for a memory operand (`--op 3090`) — and a
                //   long store is that class's two writes: `rmrl1`/`rmrl2`/`rmrl3` (`--op 2080`), where
                //   `rmrl3` is the closing read, and `mmrl1`/`mmrl2` (`--op 2090`), whose closing read
                //   is the loop's. `mmrw2` is the latch that hands the closing fetch its address
                //   (`m_aob = m_pc`), and both classes' flags are the listing's pair — `sr_nzvc` on the
                //   low word, `sr_nz_u` on the high one.
                //
                // mmrw2 (025)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                            0
                uint address = GetA(reg);
                BeginFetchState();                             // mmrw1 — m_pc = m_au
                await WriteMoveAsync(address, size, value,
                    sourceTakesNoBusCycle ? MoveLongFlags.AfterFirstWord : MoveLongFlags.BetweenWords);
                if (_busFaulted)
                {
                    return;                                    // a faulted store cancels the closing read
                }

                await TrailingFetchAsync();                    // mmrw3 — after the store
                return;
            }

            case 3:                                            // (An)+ — mmiw1/mm iw2, rmil1..rmil3
            {
                //   ours: `rmiw1`/`mmiw1` are the store, the source's class picking which, and `mmiw2`
                //   is the state that both steps the register (`m_da[rx] = m_au`) and makes the closing
                //   read — the one shape where the two are one state, which is why `SetA` sits before
                //   `TrailingFetchAsync` here. A long store is `rmil1`/`rmil2`/`rmil3` (`--op 20c0`,
                //   the step and the read in `rmil3`) or `mmil1`/`mmil2` then `mmiw2` (`--op 20d0`).
                //
                // rmil3 (23d)  m_aob = m_pc; m_ird = m_ir; m_da[rx] = m_au; m_au = m_pc + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); read at m_aob                      4
                // mmiw2 (349)  m_aob = m_pc; m_ird = m_ir; m_da[rx] = m_au; m_au = m_pc + 2
                //              read at m_aob                                                          4
                uint address = GetA(reg);
                BeginFetchState();                             // mmiw1 — m_pc = m_au
                await WriteMoveAsync(address, size, value,
                    sourceTakesNoBusCycle ? MoveLongFlags.AfterFirstWord : MoveLongFlags.BetweenWords);
                if (_busFaulted)
                {
                    return;
                }

                SetA(reg, address + ConstInstructionSize(reg, size));    // mmiw2 — the step lands with the store
                await TrailingFetchAsync();                    // mmiw2 — the closing read
                return;
            }

            case 4:                                            // -(An) — rmmw1/mmmw2, rmml1..mmmw2
            {
                //   ours: the read comes first — `rmmw1`/`mmmw1` for the word forms, `rmml1`/`mmml1`
                //   for the long ones, each `m_aob = m_au` and a read before the flags — and the store
                //   follows. `mmmw2` is the state that steps the register (`m_da[rx] = m_au`) and
                //   writes; the long form's low word is `rmml2`'s at An − 2 with the high half's
                //   `sr_nz_u`, the high word is `mmmw2`'s at An − 4.
                //
                // rmmw1 (2f8)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_da[rx] - 2
                //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                    4
                // mmmw1 (38b)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_da[rx] - 2
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob                      4
                // rmml1 (2fc)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_da[rx] - 2
                //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                    4
                // rmml2 (23e)  m_aob = m_au; m_dbout = m_aluo; m_au = m_au - 2
                //              alu_and(high16(m_da[ry]), 0xffff); sr_nz_u(); write m_dbout at m_aob   4
                // mmml1 (38f)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_da[rx] - 2
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob                      4
                // mmml2 (34a)  m_aob = m_au; m_dbout = m_aluo; m_au = m_au - 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); write m_dbout at m_aob             4
                // mmmw2 (34b)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_da[rx] = m_au
                //              m_au = m_pc + 2; write m_dbout at m_aob                                4
                BeginFetchState();                             // rmmw1 — m_pc = m_au
                await TrailingFetchAsync();                    // rmmw1 — the read comes *before* the store
                if (_busFaulted)
                {
                    return;
                }

                uint start = GetA(reg);
                if (size == 1)
                {
                    // rmmw1 does `m_ir = m_irc` and mmmw2 `m_ird = m_ir`, so a group-0 frame taken by
                    // this store records the queue head — the instruction's next word — and not the
                    // opcode. The long form's first write is rmml2, which reassigns nothing, so its
                    // frame still records the opcode: the difference is measured (115 records).
                    FrameSavesInstructionWord(_ir);
                    SetA(reg, start - 2);                      // mmmw2 — the step lands with the store
                    await WriteMoveWordAsync(start - 2, (ushort)value);
                    return;
                }

                // rmml2 writes the **low** word at A − 2 (m_aluo is rmml1's `alu_and(src)`), then
                // mmmw2 steps the register to A − 4 and writes the high word there — so the step is
                // committed after the first word and an odd register keeps it
                MoveLongLowFlags(value);                     // rmml1 — sr_nzvc on the low word
                MoveLongHighFlags(value);                    // rmml2 — sr_nz_u on the high one
                await WriteMoveWordAsync(start - 2, (ushort)Low16(value));
                if (_busFaulted)
                {
                    return;
                }

                SetA(reg, start - 4);
                await WriteMoveWordAsync(start - 4, (ushort)High16(value));
                return;
            }

            case 5:                                            // (d16,An) — rmdw1/rmdw2/b/mmrw3
            {
                //   ours: the displacement read is one state with four names — `rmdw1` (`(d16,An)`'s
                //   word form), `rmdl1` (its long form), `mmdw1` (either form with a memory source,
                //   which ALUs the extension word and reads) and `mmdl1` (the long form with a memory
                //   source); the store is `WriteMoveAsync`'s, named there once for every class.
                //
                // rmdw1 (2da)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_dbin) + m_da[rx]
                //              read at m_aob                                                          4
                // rmdl1 (2de)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_dbin) + m_da[rx]
                //              read at m_aob                                                          4
                // mmdw1 (38a)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_aluo) + m_da[rx]
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob                      4
                // mmdl1 (38e)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_aluo) + m_da[rx]
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob                      4
                BeginFetchState();                             // rmdw1 — m_pc = m_au
                ushort displacement = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                uint address = GetA(reg) + Ext32(displacement);
                await WriteMoveAsync(address, size, value,
                    sourceTakesNoBusCycle ? MoveLongFlags.HighBeforeFirstWord : MoveLongFlags.BeforeBoth);
                if (_busFaulted)
                {
                    return;
                }

                BeginFetchState();                             // b — m_pc = m_au
                await TrailingFetchAsync();                    // mmrw3
                return;
            }

            case 6:                                            // (d8,An,Xn) — rmxw0..rmxw3/rmdw2/b/mmrw3
            {
                //   ours: the class's four listings, one set of states each — `rmxw0`…`rmxw3` for a
                //   data-register source (`--op 3180`, `2180`), `mmxw0`…`mmxw3` for a memory operand
                //   (`--op 3190`, `2190`), and the long forms' own names for the same code. `rmxw0`'s
                //   `alu_ext` is `IdleAsync` (2 clocks, the index's own); `rmxw1` is the fetch state's
                //   `m_pc = m_au` and the base's adder; `rmxw2`/`rmxw3` are the one state's two picks
                //   on the extension's long-index bit (`m_t = m_irc & 0x0800`), its read `FetchAsync`
                //   and its index add the address line — so they are named above the pair, as
                //   `jsrx2`/`jsrx3` are. `step_movem()` is the MOVEM hook that state shares with the
                //   walk, not a statement of this class. The store is `WriteMoveAsync`'s (`rmdw2`,
                //   `rmdl2`/`rmdl3` + `rmrl3`; `maww2`, `mawl2`/`mawl3`, all named there), and the
                //   closing `b`/`mmrw3` is `M68000.cs`'s.
                //
                // rmxw0 (1eb)  alu_ext(m_dbin)                                                        2
                // mmxw0 (298)  alu_ext(m_aluo)                                                        2
                // rmxl0 (1ef)  alu_ext(m_dbin)                                                        2
                // mmxl0 (29c)  alu_ext(m_aluo)                                                        2
                await IdleAsync();                             // rmxw0 — the index's own state
                // rmxw1 (109)  m_aob = m_au; m_t = m_irc & 0x0800; m_pc = m_au
                //              m_au = m_da[rx] + ext32(m_aluo)                                        0
                // mmxw1 (101)  m_aob = m_au; m_t = m_irc & 0x0800; m_pc = m_au
                //              m_au = m_da[rx] + ext32(m_aluo)                                        0
                // rmxl1 (105)  m_aob = m_au; m_t = m_irc & 0x0800; m_pc = m_au
                //              m_au = m_da[rx] + ext32(m_aluo)                                        0
                // mmxl1 (10d)  m_aob = m_au; m_t = m_irc & 0x0800; m_pc = m_au
                //              m_au = m_da[rx] + ext32(m_aluo)                                        0
                BeginFetchState();                             // rmxw1 — m_pc = m_au, the read's address
                // rmxw2 (128)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob
                //              step_movem()                                                           4
                // rmxw3 (1e8)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob; step_movem()   4
                // mmxw2 (028)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; alu_and(m_dbin, 0xffff)
                //              sr_nzvc(); read at m_aob                                               4
                // mmxw3 (0e8)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; alu_and(m_dbin, 0xffff)
                //              sr_nzvc(); read at m_aob                                               4
                // rmxl2 (12c)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob
                //              step_movem()                                                           4
                // rmxl3 (1ec)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob; step_movem()   4
                // mmxl2 (02c)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; alu_and(m_dbin, 0xffff)
                //              sr_nzvc(); read at m_aob                                               4
                // mmxl3 (0ec)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; alu_and(m_dbin, 0xffff)
                //              sr_nzvc(); read at m_aob                                               4
                ushort extension = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                uint address = GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                await WriteMoveAsync(address, size, value,
                    sourceTakesNoBusCycle ? MoveLongFlags.HighBeforeFirstWord : MoveLongFlags.BeforeBoth);
                if (_busFaulted)
                {
                    return;
                }

                BeginFetchState();                             // b
                await TrailingFetchAsync();                    // mmrw3
                return;
            }

            default:
                switch (reg)
                {
                    case 0:                                    // (xxx).w — raww1/maww2/b/mmrw3
                    {
                        //   ours: the address read is one state with four names — `raww1` (the word
                        //   form) and `rawl1` (the long one) when the source took no bus cycle,
                        //   `maww1`/`mawl1` when it was a memory operand (whose `alu_and` is the source
                        //   block's flags, and whose byte forms render `alu_and8`); the store is
                        //   `WriteMoveAsync`'s (`maww2` or `rall3`+`mawl3`, named there).
                        //
                        // raww1 (2d9)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_da[ry])
                        //              m_au = ext32(m_dbin); alu_and(m_da[ry], 0xffff); sr_nzvc()
                        //              read at m_aob                                                  4
                        // rawl1 (2dd)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_da[ry])
                        //              m_au = ext32(m_dbin); alu_and(m_da[ry], 0xffff); sr_nzvc()
                        //              read at m_aob                                                  4
                        // maww1 (388)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_aluo)
                        //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob             4
                        // mawl1 (38c)  m_aob = m_au; m_pc = m_au; m_au = ext32(m_aluo)
                        //              alu_and(m_dbin, 0xffff); sr_nzvc(); read at m_aob              4
                        BeginFetchState();                     // raww1 — m_pc = m_au
                        ushort absolute = await FetchAsync();
                        if (_busFaulted)
                        {
                            return;
                        }

                        await WriteMoveAsync(Ext32(absolute), size, value, MoveLongFlags.BeforeBoth);
                        if (_busFaulted)
                        {
                            return;
                        }

                        BeginFetchState();                     // b
                        await TrailingFetchAsync();            // mmrw3
                        return;
                    }

                    case 1:                                    // (xxx).l — the queue-short class
                    {
                        // mall1 sets `m_pc = m_au` for the pair's one read when the source took a bus
                        // cycle; when it did not, the class's second read (rall2) is the one that sets
                        // it, which is the prefetch-first `TrailingFetchAsync` below
                        if (!sourceTakesNoBusCycle)
                        {
                            BeginFetchState();
                        }

                        uint address = await FetchMoveAbsoluteLongAsync();   // mall1/mall2, or ralw1/ralw2
                        if (_busFaulted)
                        {
                            return;
                        }

                        // the prefetch-first half: with the queue a word short, a source that took no
                        // bus cycle leaves the bus free, so the word after the address is read before
                        // the store (records `33fc` keep that read on a fault, `33ea` lose it)
                        if (sourceTakesNoBusCycle)
                        {
                            await TrailingFetchAsync();
                            if (_busFaulted)
                            {
                                return;
                            }
                        }

                        await WriteMoveAsync(address, size, value,             // malw2/maww2
                            sourceTakesNoBusCycle ? MoveLongFlags.BeforeBoth : MoveLongFlags.BetweenWords);
                        return;                                             // the close pays the two reads
                    }
                }

                return;
        }
    }

    /// <summary>
    /// Where a long <c>MOVE</c>'s two flag updates sit relative to its two writes. The microcode gives
    /// the family two, `sr_nzvc` on the low word and `sr_nz_u` on the high one, and the *state* each
    /// runs in differs by destination class — which is visible only when a store faults between them.
    /// </summary>
    enum MoveLongFlags
    {
        /// <summary>`rmml1`/`rmml2`, `raw l1`/`rall3`, `mmdl1`/`mawl2`: both updates before either word.</summary>
        BeforeBoth,

        /// <summary>`rmrl1`…`rmrl3`, `rmil1`…`rmil3`: the high word, then `sr_nzvc`, then the low word, then `sr_nz_u`.</summary>
        AfterFirstWord,

        /// <summary>`mmrl1`/`mmrl2`, `mall2`/`mall3`: `sr_nzvc`, the high word, `sr_nz_u`, the low word.</summary>
        BetweenWords,

        /// <summary>
        /// `rmdl2`/`rmdl3` (a displacement or indexed destination with a source that took no bus cycle):
        /// `sr_nz_u`, the high word, `sr_nzvc`, the low word, `sr_nz_u` — so a fault on the first word
        /// leaves N and Z from the high half and V and C exactly as the instruction found them.
        /// </summary>
        HighBeforeFirstWord,
    }

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// <c>alu_and(m_dbin, 0xffff)</c> + <c>sr_nzvc</c> — the low word's N, Z, V, C; X untouched.
    /// </summary>
    void MoveLongLowFlags(uint value)
    {
        _aluWidth = 1;
        Alu(AluRow.R2, AluColumn.One, value, 0xFFFF);       // the low word, masked: sr_nzvc
    }

    /// <summary>
    /// "Flags column: * = set from the result, 0 = cleared, – = unaffected, u = undefined" (§5).
    /// <c>alu_and(high16(...), 0xffff)</c> + <c>sr_nz_u</c> — the high word's N, its Z (which can only
    /// be <em>cleared</em>), and V and C left as they were. That pair, run in this order, is exactly a
    /// thirty-two-bit logic flag update; run separately they are what a fault in between leaves behind.
    /// It is <b>not</b> the <c>_u</c> form of the low pass: that one clears V and C, which a fault between
    /// a long store's two words makes visible (it is the difference between `0x10` and `0x12` on 252
    /// records).
    /// </summary>
    void MoveLongHighFlags(uint value)
    {
        _aluWidth = 1;
        Alu(AluRow.R2, AluColumn.One, High16(value), 0xFFFF, finish: true);   // N|Z, Z clear-only
    }

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// A word store of the <c>MOVE</c> block, plus the aborting state's own 4 clocks when the address is
    /// odd. A word store at an odd address never reaches the wire, but the microcode still charges the
    /// state that issued it and then 4 more for the abandoned cycle — the corpus's record shows both
    /// (`we` for 4, then the entry's `n 8`), so an aborted store is 8 clocks and every faulting record of
    /// the family was exactly 4 short without the second half (1 042 records).
    /// </summary>
    async SimTask WriteMoveWordAsync(uint address, ushort data)
    {
        await WriteWordAsync(address, data);
        if (_busFaulted && _addressError)
        {
            await ClocksAsync(4);
        }
    }

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// The store itself: <c>maww2</c>/<c>malw2</c> and their siblings. A long value goes out **high word
    /// first**, then the low one at <c>address + 2</c> (the <c>-(An)</c> form is the exception and writes
    /// it in the block above), with the class's two flag updates where the microcode puts them.
    /// </summary>
    async SimTask WriteMoveAsync(uint address, int size, uint value, MoveLongFlags flags)
    {
        if (size == 1)
        {
            //   ours: the store states of every class that reaches this branch — `rmrw1`/`mmrw1` for
            //   `(An)`, `rmiw1`/`mmiw1` for `(An)+`, `rmdw2` for `(d16,An)` and the indexed shape,
            //   `maww2` for the memory-source store and `(xxx).w`, and `malw2` for the absolute-long
            //   class (whose address is two words already taken) — named once, here, because the write
            //   is here. The states' `m_pc = m_au`, ALU and flags are the caller's (`MoveScriptAsync`,
            //   the case's `BeginFetchState`).
            //
            // rmrw1 (2fa)  m_aob = m_da[rx]; m_ir = m_irc; m_dbout = m_da[ry]; m_pc = m_au
            //              m_au = m_da[rx] + 2; alu_and(m_da[ry], 0xffff); sr_nzvc()
            //              write m_dbout at m_aob                                                     4
            // mmrw1 (3ab)  m_aob = m_da[rx]; m_dbout = m_dbin; m_pc = m_au; m_au = m_da[rx] + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc(); write m_dbout at m_aob                 4
            // rmiw1 (2fe)  m_aob = m_da[rx]; m_ir = m_irc; m_dbout = m_da[ry]; m_pc = m_au
            //              m_au = m_da[rx] + 2; alu_and(m_da[ry], 0xffff); sr_nzvc()
            //              write m_dbout at m_aob                                                     4
            // mmiw1 (3af)  m_aob = m_da[rx]; m_ir = m_irc; m_dbout = m_dbin; m_pc = m_au
            //              m_au = m_da[rx] + 2; alu_and(m_dbin, 0xffff); sr_nzvc()
            //              write m_dbout at m_aob                                                     4
            // rmdw2 (2db)  m_aob = m_au; m_ir = m_irc; m_dbout = m_da[ry]; m_au = m_pc + 2
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); write m_dbout at m_aob               4
            // maww2 (389)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            // malw2 (32e)  m_aob = merge_16_32(high16(m_at), m_dbin); m_ir = m_irc; m_dbout = m_aluo
            //              m_au = m_pc + 2; write m_dbout at m_aob                                    4
            await WriteMoveWordAsync(address, (ushort)value);
            return;
        }

        switch (flags)
        {
            case MoveLongFlags.BeforeBoth:
                //   ours: the absolutes' two writes — `rall3` (the high word, at the address) and
                //   `mawl3` (the low one at `m_at`) — and `mawl2` for a memory source at `(d16,An)`/the
                //   indexed shape; both flag updates are before the first word.
                //
                // rall3 (2ba)  m_aob = m_au; m_dbout = high16(m_da[ry]); m_alub = high16(m_da[ry])
                //              m_au = m_au + 2; alu_and(high16(m_da[ry]), 0xffff); sr_nz_u()
                //              write m_dbout at m_aob                                                 4
                // mawl2 (32f)  m_aob = m_au; m_dbout = m_alue; set_16l(m_at, m_aluo); m_au = m_au + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); write m_dbout at m_aob             4
                // mawl3 (348)  m_aob = m_au; m_ird = m_ir; m_dbout = m_at; m_au = m_pc + 2
                //              write m_dbout at m_aob                                                 4
                MoveLongLowFlags(value);                       // rawl1 / mmdl1
                MoveLongHighFlags(value);                      // rall3 / mawl2
                await WriteMoveWordAsync(address, (ushort)High16(value));
                if (_busFaulted)
                {
                    return;
                }

                await WriteMoveWordAsync(address + 2, (ushort)Low16(value));
                return;

            case MoveLongFlags.AfterFirstWord:
                //   ours: `rmrl1`-`rmrl3` (`(An)`) and `rmil1`/`rmil2` (`(An)+`) expanded here, where
                //   the two words and both flag updates are; `rmil3`, whose step is the case's, keeps
                //   its line in case 3 and the read in `TrailingFetchAsync`.
                //
                // rmrl1 (2f9)  m_aob = m_da[rx]; m_dbout = high16(m_da[ry]); m_alub = high16(m_da[ry])
                //              m_pc = m_au; m_au = m_da[rx] + 2; write m_dbout at m_aob               4
                // rmrl2 (23f)  m_aob = m_au; m_ir = m_irc; m_dbout = m_da[ry]; m_au = m_pc
                //              alu_and(m_da[ry], 0xffff); sr_nzvc(); write m_dbout at m_aob           4
                // rmrl3 (258)  m_aob = m_au; m_ird = m_ir; m_pc = m_au; m_au = m_au + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); read at m_aob                      4
                // rmil1 (2fd)  m_aob = m_da[rx]; m_dbout = high16(m_da[ry]); m_alub = high16(m_da[ry])
                //              m_pc = m_au; m_au = m_da[rx] + 2; write m_dbout at m_aob               4
                // rmil2 (23c)  m_aob = m_au; m_ir = m_irc; m_dbout = m_da[ry]; m_au = m_au + 2
                //              alu_and(m_da[ry], 0xffff); sr_nzvc(); write m_dbout at m_aob           4
                await WriteMoveWordAsync(address, (ushort)High16(value));   // rmrl1 / rmil1
                if (_busFaulted)
                {
                    return;
                }

                MoveLongLowFlags(value);                       // rmrl2 / rmil2
                await WriteMoveWordAsync(address + 2, (ushort)Low16(value));
                if (_busFaulted)
                {
                    return;
                }

                MoveLongHighFlags(value);                      // rmrl3 / rmil3
                return;

            case MoveLongFlags.HighBeforeFirstWord:
                //   ours: `rmdl2`/`rmdl3` are `(d16,An)`'s and the indexed shape's long store, the high
                //   word's `sr_nz_u` first — the placement the corpus measures, not a preference.
                //
                // rmdl2 (2be)  m_aob = m_au; m_dbout = high16(m_da[ry]); m_alub = high16(m_da[ry])
                //              m_au = m_au + 2; alu_and(high16(m_da[ry]), 0xffff); sr_nz_u()
                //              write m_dbout at m_aob                                                 4
                // rmdl3 (2df)  m_aob = m_au; m_ir = m_irc; m_dbout = m_da[ry]; m_au = m_pc + 2
                //              alu_and(m_da[ry], 0xffff); sr_nzvc(); write m_dbout at m_aob           4
                MoveLongHighFlags(value);                      // rmdl2
                await WriteMoveWordAsync(address, (ushort)High16(value));
                if (_busFaulted)
                {
                    return;
                }

                MoveLongLowFlags(value);                       // rmdl3
                await WriteMoveWordAsync(address + 2, (ushort)Low16(value));
                if (_busFaulted)
                {
                    return;
                }

                MoveLongHighFlags(value);                      // rmrl3
                return;

            default:                                           // BetweenWords
                //   ours: the memory-source long stores — `mmrl1`/`mmrl2` (`(An)`), `mmil1`/`mmil2`
                //   (`(An)+`) and `mall2`/`mall3` (the absolute-long class) — where the two words go
                //   out with the flags between them; the address they write at is the class's own
                //   (`m_aob = merge_16_32(high16(m_at), m_dbin)` is `FetchMoveAbsoluteLongAsync`'s pair).
                //
                // mmrl1 (3a9)  m_aob = m_da[rx]; m_dbout = m_alue; m_pc = m_au; m_au = m_da[rx] + 2
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); write m_dbout at m_aob             4
                // mmrl2 (3aa)  m_aob = m_au; m_ir = m_irc; m_dbout = m_aluo; m_au = m_au + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); write m_dbout at m_aob             4
                // mmil1 (3ad)  m_aob = m_da[rx]; m_dbout = m_alue; m_pc = m_au; m_au = m_da[rx] + 2
                //              alu_and(m_dbin, 0xffff); sr_nzvc(); write m_dbout at m_aob             4
                // mmil2 (3ae)  m_aob = m_au; m_ir = m_irc; m_dbout = m_aluo; m_au = m_au + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); write m_dbout at m_aob             4
                // mall2 (329)  m_aob = merge_16_32(high16(m_at), m_dbin); m_dbout = m_aluo
                //              m_au = merge_16_32(high16(m_at), m_dbin) + 2; alu_and(m_at, 0xffff)
                //              sr_nzvc(); write m_dbout at m_aob                                      4
                MoveLongLowFlags(value);                       // mmrl1 / mall2
                await WriteMoveWordAsync(address, (ushort)High16(value));
                if (_busFaulted)
                {
                    return;
                }

                // mall3 (32a)  m_aob = m_au; m_ir = m_irc; m_dbout = m_aluo; m_au = m_pc + 2
                //              alu_and(m_alub, 0xffff); sr_nz_u(); write m_dbout at m_aob             4
                MoveLongHighFlags(value);                      // mmrl2 / mall3
                await WriteMoveWordAsync(address + 2, (ushort)Low16(value));
                return;
        }
    }

    // =========================================================================================
    // The control transfers — BSR, JMP, UNLK
    // =========================================================================================
    //
    // Three measured facts separate these from the families above. (1) A transfer **abandons the stream**
    // it would refill, so its extension word comes out of the queue free — `JumpWordAsync(0)` — and the
    // reads it costs are the target's (`n2 r r` for `JMP (d16,An)`, 18 clocks for `BSR` in both sizes).
    // (2) Its own clocks **lead** (a branch's 2, a jump's shape-dependent 0/2/6), because a transfer never
    // runs the closing fetch that spends `_own`. (3) The frame's saved counter is the script's: `BSR`
    // puts the target in `m_pc` before its fetch, `JMP` never does, and `UNLK` takes the boundary's word.

    /// <summary>
    /// "pushes the address of the next instruction, then branches: a subroutine call" (§5.5).
    /// `BSR` — bsrw1, bsrw2, bsrw3, then `malw3`, `b`, `mmrw3` at the target.
    ///
    /// <para>
    /// The return address is the word past the opcode, and it is latched at bsrw1 — after the word form's
    /// displacement has been taken out of the queue, which is why it is `opcode + 2` on `BSR.b` and
    /// `opcode + 4` on `BSR.w` (the corpus's push says both). The high word goes out first (`bsrw2` at
    /// `sp − 4`, then `bsrw3` at `sp − 2`, where the low word is `m_aluo` — the latched address, not a
    /// re-read of `m_au`). And the fetch at the target <em>is</em> a fetch state (`malw3`: `m_pc = m_au`),
    /// so an odd target's frame saves the target itself and not the word before it, which is what #76's
    /// default rule would give: 1 271 records of the file, `saved − opcode` = the displacement.
    /// </para>
    /// </summary>
    async SimTask BranchSubroutineAsync(ushort op)
    {
        int displacement = op & 0xFF;

        if (displacement == 0)
        {
            // the word form: the displacement is the queue's own word, and a branch does not refill the slot
            // behind it — the fetch that would is the one the branch abandons (`BSR.w` is 18 clocks, like
            // `BSR.b`; pop it with `FetchAsync` and the six word-form records are 4 clocks long)
            displacement = (short)await JumpWordAsync(0);
            if (_busFaulted) return;
        }
        else if (displacement >= 0x80)
        {
            displacement -= 0x100;      // the byte form's displacement is signed (0xEC is −20, not 236)
        }

        // The script, in the listing's order (`microcode-walk.py --op 6100`; `61ec` is the same six states
        // for the byte form). The two writes push the return address high word first, the target's read is
        // `malw3` — a fetch state, so an odd target's frame saves itself — and the loop's pair follows.
        //
        //   ours: the word form's displacement is a free pop (`JumpWordAsync(0)`): the listing's `bsrw3`
        //   takes `ext32(m_dbin)`, the word the previous instruction's closing fetch already landed, and a
        //   branch never refills the slot behind it. `alu_and(m_au, 0xffff)` is the constants ROM's route to
        //   `m_aluo` (bsrw3's `m_dbout`), so the low word here is `Low16` of the latched address. And the
        //   two writes are `PushReturnAddressAsync`'s (below, where both call families' pairs are named)
        //   and the refill `RefillAsync`'s (`malw3` with the `b`/`mmrw3` behind it, named there) — one
        //   helper each, the listing's states named where the code expands them.
        //
        //   ours: the byte form has its own copies of the three states (`bsri1`–`bsri3`), and they
        //   differ in where the return address is latched — `m_at = m_pc` against the word form's
        //   `m_at = m_au` — and in the target's operand (`ext32(m_ftu)`, the opcode's low byte, against
        //   `ext32(m_dbin)`, the queue's word). Both name the word after the opcode, which is `_au`.
        //
        // bsrw1 (0a9)  m_at = m_au; alu_and(m_au, 0xffff); m_au = m_da[m_sp] - 4                      2
        // bsri1 (089)  m_at = m_pc; alu_and(m_pc, 0xffff); m_au = m_da[m_sp] - 4                      2
        await IdleAsync();                                 // bsrw1 — `alu r=0 c=1`, the transfer's own 2

        // `A7 = stack` inside `PushReturnAddressAsync` is bsrw2's `m_da[m_sp] = m_au`: the stack pointer
        // is a register here, so the commit is a plain write and it lands before the first store.
        await PushReturnAddressAsync(ConsumedAddress + 2); // bsrw2 + bsrw3 — the latch is bsrw1's m_at
        if (_busFaulted) return;

        long target = (long)_at + 2 + displacement;
        FrameSavesOnFetch((uint)target);                   // `b`: `m_pc = m_au` = the target
        await RefillAsync((uint)target);                   // malw3 then `b`/`mmrw3`: the target's pair

        // an odd target aborts on that fetch, and this family is scripted: the aborting state's own 4 is the
        // port's to charge (the shape table carried it in BSR's row, and that row is gone)
        await ChargeAbortedReadAsync();
    }

    // ---- the conditional branches -------------------------------------------------------------
    //
    // `Bcc` is two scripts and not one, because the byte form's displacement is the opcode's own low
    // byte (`m_ftu`) and the word form's is the queue's word (`m_dbin`) — and the ROM gives the byte
    // form its own copies of the two leading states (`bbci1`, `bbci2` for `bbcw1`, `bbcw3`). The taken
    // arm is one state for both listing sizes: `bbci3`'s read at the target, then `b`/`mmrw3`.
    //
    //   byte, taken    bbci1 → bbci3 → b + mmrw3              10 clocks, two reads
    //   byte, fall     bbci1 → bbci2 → b + mmrw3               8 clocks, one read
    //   word, taken    bbcw1 → bbci3 → b + mmrw3              10 clocks, two reads
    //   word, fall     bbcw1 → bbcw3 → malw3 → b + mmrw3      12 clocks, two reads
    //
    // The word form's fall-through is the family's one long path: `bbcw3`'s `m_au = m_pc + 2` is the
    // fall-through's own word, `malw3` reads it, and the pair reads the word behind. The byte form's
    // `bbci2` stops at `m_pc + 2`, so its fall-through is one read — and the corpus's clock column
    // says the same 8 against 12 on every record of the two shapes.
    //
    // `microcode-walk.py` printed the *word* listing for a byte-form opcode until this batch: its
    // generator's `i` mode passed the instruction's operand list where the mask belongs, so the
    // `# Avoid the rel16 case when looking for rel8` branch never fired (`bbci1`/`bbci2` against the
    // word form's `bbcw1`/`bbcw3`). The tool is fixed; the corpus is what says which listing is real.

    /// <summary>
    /// "branches if the condition holds, otherwise continues with the next instruction" (§5.5).
    /// `Bcc` — the byte form's `bbci1`/`bbci2` and the word form's `bbcw1`/`bbcw3`, the shared taken
    /// arm `bbci3`, the word form's `malw3`, and the loop's `b`/`mmrw3`.
    /// </summary>
    async SimTask BranchAsync(ushort op)
    {
        int condition = (op >> 8) & 0xF;
        int displacement = op & 0xFF;
        bool wordForm = displacement == 0;

        if (wordForm)
        {
            // the word form's displacement is the queue's own word (`bbcw1` takes `ext32(m_dbin)`) —
            // peeked here, consumed where the branch decides what to do with the stream: free when
            // taken (the target's two reads are the only ones), a real fetch when falling through
            displacement = (short)_ir;
        }
        else if (displacement >= 0x80)
        {
            // the 68000 has no 32-bit branch form: 0xFF is a displacement of −1, not an escape (adding
            // the 68020's long form here turned every "branch back one byte" into a four-byte read)
            displacement -= 0x100;
        }

        //   ours: the first state's `m_t` is `Condition(condition)` in the test below — the fourteen
        //   conditions are fourteen ALU texts (`m_t = !(m_sr & SR_Z)` for `bne`, `m_t = 1` for `bra`),
        //   one state — and its `m_au` is the target this core computes from the boundary instead of
        //   stepping the adder. The word form's peek of the queue's word is the same state's
        //   `m_dbin`, and the pop that consumes it is `JumpWordAsync(0)` below, which costs no read.
        //
        // bbci1 (308)  m_t = !(m_sr & SR_Z); m_au = m_pc + ext32(m_ftu)                               2
        // bbcw1 (068)  m_t = !(m_sr & SR_Z); m_au = ext32(m_dbin) + m_pc                              2
        long target = (long)_at + 2 + displacement;

        if (Branch(BranchCondition.Cc).Level)
        {
            await ClocksAsync(2);                         // bbci1/bbcw1 — the transfer's own 2

            if (wordForm)
            {
                await JumpWordAsync(0);                   // free: the stream is abandoned
                if (_busFaulted)
                {
                    return;
                }
            }

            // an odd target's fault is `bbci3`'s read, and `m_pc` has not moved since the boundary:
            // it saves the extension word's own address (`opcode + 2`), not the word behind the queue
            // — the one measured record of the family (a rel16 branch to an odd address, saved
            // `00de2886` for an opcode at `00de2884`)
            FrameSavesOnFetch(_at + 2);
            await RefillAsync((uint)target);              // bbci3 then `b`/`mmrw3`: the target's pair
            if (_busFaulted)
            {
                // the refill's first read is the branch's own (`bbci3`), so an odd target pays the
                // aborting state's 4 on top of the abandoned cycle's (669 records of the file)
                await ChargeAbortedReadAsync();
                return;
            }
        }
        else
        {
            //   ours: the not-taken arm's two leading states are one run here — no bus cycle lies
            //   between `bbci1`/`bbcw1` and `bbci2`/`bbcw3`, so a single 4-clock charge is the same
            //   two instants. The word form's third state is `malw3`, which is the `FetchAsync` below
            //   (that state is named in `RefillAsync`, where a transfer's first read lands); the byte
            //   form has none, which is its one read against the word form's two.
            //
        // bbci2 (045)  m_ird = m_ir; m_au = m_pc + 2                                                  2
        // bbcw3 (085)  m_ird = m_ir; m_au = m_pc + 2                                                  2
            await ClocksAsync(4);                         // not taken: 8 clocks (byte) or 12 (word)

            if (wordForm)
            {
                await FetchAsync();                       // malw3 — the fall-through's own read
                if (_busFaulted)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// "continues at the address the operand gives; pushes nothing" (§5.5).
    /// `JMP &lt;ea&gt;` — MAME's seven scripts, one per addressing mode: their address states' idle run
    /// (`jmpd1` 2, `jmaw1` 2, `jmaw1`+`jmal2` for the long word, `jmpx0`/`jmpx1`/`jmpx2|3` 6), then
    /// `bbci3`'s read at the target, then `b`/`mmrw3`'s fetch at its successor.
    ///
    /// <para>
    /// The target read is <b>not</b> a fetch state: `m_pc` keeps the boundary's word until `b` sets it, so
    /// a `JMP` frame saves `opcode + 2` on <em>every</em> shape — whatever its address cost (911 records,
    /// the same number for `(An)`, `(d16,An)`, `(d8,An,Xn)` and the absolutes). The idle runs are charged
    /// here for the same reason the saved counter is: `_own` is only spent at the closing fetch, and a jump
    /// never runs it — which is why the jump's clock column sat at −2/−4/+6/−8 per shape before this port.
    /// </para>
    /// </summary>
    async SimTask JumpAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        long target;

                // The seven scripts, one per addressing mode (`microcode-walk.py --op 4ed0`, `4ee8`, `4ef0`,
        // `4ef8`, `4ef9`, `4efa`, `4efb`; `4efa` is `4ee8`'s listing and `4efb` is `4ef0`'s), and one shape: the
        // target's address, its read, then the pair at its successor.
        //
        //   ours: the target's read is one call (`ReadTargetAsync`, below) where the listing gives it to `bbci3`
        //   on every shape but the two absolutes — `(xxx).w` ends on `jmaw1`'s latch and `(xxx).l` on `jmal2`,
        //   the state that builds the address and reads it, so that read is the tail's as well. The adder's
        //   moves are the derivation's, and the pair at the target is `RefillFromAsync`'s — `RefillAsync`
        //   without its first read, since this script's own last state is that read.
        //
        switch (mode)
        {
            case 2:                                            // jmp_an — jmpa1: a read at the register
                // jmpa1 (255)  m_aob = m_da[ry]; m_au = m_da[ry] + 2; read at m_aob                   4
                target = GetA(reg);
                break;

            case 5:                                            // jmp_das — jmpd1
                // jmpd1 (2b4)  m_au = ext32(m_dbin) + m_da[ry]                                        2
                await IdleAsync();
                target = GetA(reg) + (uint)(short)await JumpWordAsync(0);
                if (_busFaulted) return;
                break;

            case 6:                                            // jmp_dais — jmpx0, jmpx1, jmpx2/jmpx3
            {
                // jmpx0 (1f7)  alu_ext(m_dbin)                                                        2
                await IdleAsync(2);                            // jmpx0 — `alu_ext` of the brief extension word
                ushort extension = await JumpWordAsync(0);
        //   jmpx1's `m_t` is the branch: jmpx2 is the word index (`ext32`), jmpx3 the long one, decided
        //   inside `IndexValue`.
                // jmpx1 (2b6)  m_t = m_irc & 0x0800; m_au = ext32(m_aluo) + m_da[ry]                  2
                // jmpx2 (02d)  m_au = m_au + ext32(m_da[map_sp(m_irc >> 12)])                         2
                // jmpx3 (0ed)  m_au = m_au + m_da[map_sp(m_irc >> 12)]                                2
                await IdleAsync(4);                            // jmpx1 and the index state
                target = GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                break;
            }

            case 7 when reg == 0:                              // jmp_adr16 — jmaw1
                // jmaw1 (297)  m_at = ext32(m_dbin)                                                   2
                await IdleAsync();
                target = (uint)(short)await JumpWordAsync(0);
                break;

            case 7 when reg == 1:                              // jmp_adr32 — jmal1, jmal2
            {
                // no idle run at all: `jmal1` merges the queue's word with the one read at the fetch pointer,
                // and `jmal2` reads at the address it built (12 clocks, three reads, nothing between them)
                // jmal1 (1f6)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob    4
                uint high = await JumpWordAsync(0);             // jmal1 — the word the queue holds
                uint low = await JumpWordAsync(1);              // jmal2 — one read at the fetch pointer
                if (_busFaulted) return;
                target = (high << 16) | low;
                break;
            }

            case 7 when reg == 2:                              // jmp_dpc — jmpd1, then the same bbci3
                await IdleAsync();
                target = (long)_at + 2 + (short)await JumpWordAsync(0);
                break;

            case 7 when reg == 3:                              // jmp_dpci — jmpx0..jmpx3 off the counter
            {
                await IdleAsync(2);
                ushort extension = await JumpWordAsync(0);
                await IdleAsync(4);
                target = (long)_at + 2
                         + ExtensionDisplacement(extension) + IndexValue(extension);
                break;
            }

            default:                                           // (An)+, -(An), Dn… : not a JMP encoding
                RaiseException((int)Decode.Vector(op));
                return;
        }

        uint address = (uint)target;

        // bbci3 — the target's read, in program space and outside any fetch state. An odd target aborts
        // here: the frame saves the word the boundary left, and the state's own 4 is the port's to charge
        // bbci3 (0c5)  m_aob = m_au; m_au = m_au + 2; read at m_aob                                   4
        // jmal2 (2b3)  m_aob = merge_16_32(high16(m_at), m_dbin);
        //              m_au = merge_16_32(high16(m_at), m_dbin) + 2; read at m_aob                    4
        FrameSavesOnFetch(_at + 2);
        ushort first = await ReadTargetAsync(address);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // b + mmrw3 — `m_pc = m_au`, then the one fetch that lands the queue at the target: the pair
        // `RefillAsync` expands from its own first read, here from this script's (`RefillFromAsync`)
        await RefillFromAsync(address, first);
    }

    /// <summary>
    /// "pushes the return address, then continues at the address the operand gives" (§5.5).
    /// `JSR &lt;ea&gt;` — `jsra1`/`jsrd2`+`jsrd3` (the target's read, which comes <b>before</b> the push),
    /// `jsaw2`/`jsaw3` (the return address, high word first), then `b`/`mmrw3` at the target.
    ///
    /// <para>
    /// The same two facts as `JMP` (the address states' idle run is the shape's own, the extension word is
    /// free), plus the one that makes the pushes land where the corpus puts them: <c>m_pc</c> is advanced
    /// past each extension word <em>as it is consumed</em> (`m_au = m_pc + 2; m_pc = m_au`), so the return
    /// address is the counter past the last one — `opcode + 2` for `(An)`, `+4` for one extension word,
    /// `+6` for `(xxx).l` — and an odd <em>target</em> faults on that read with the same counter saved
    /// (`FrameSavesOnFetch(_au)`), the stack untouched and nothing pushed (FINDINGS row 43). The pushes
    /// are the stacked copy of that counter, so both are `_au` at one instant.
    /// </para>
    /// </summary>
    async SimTask JumpSubroutineAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        long target;

                // The seven scripts, one per addressing mode (`microcode-walk.py --op 4e90`, `4ea8`, `4eb0`,
        // `4eb8`, `4eb9`, `4eba`, `4ebb`; `4eba` is `4ea8`'s listing and `4ebb` is `4eb0`'s, off the counter),
        // and one shape throughout: the target's address, the target's read, the return address's two words
        // high word first, then the pair at the target.
        //
        //   ours: the read is one call for every mode (`ReadTargetAsync`, below) where the listing gives it to
        //   the mode's last address state — `jsra1`, `jsrd3`, `jsaw1`, `jsal2` — so each block below is that
        //   state's address half and the tail is its read. The adder's moves are the reads themselves —
        //   `jsal2`'s queue read advances it by two (#195), so no explicit step is spent here. And the
        //   pair at the target is `RefillFromAsync`'s (with the push `PushReturnAddressAsync`'s), one
        //   helper each where the listing's states are expanded.
        //
        switch (mode)
        {
            case 2:                                            // jsr_ais — jsra1, no idle run
                // jsra1 (273)  m_aob = m_da[ry]; m_at = m_da[ry]; m_au = m_da[m_sp] - 4; read at m_aob;
                //                                                                                     4
                target = GetA(reg);
                break;

            case 5:                                            // jsr_das — jsrd1
                // jsrd1 (2b0)  m_au = ext32(m_dbin) + m_da[ry]                                        2
                await IdleAsync();
                target = GetA(reg) + (uint)(short)await JumpWordAsync(0);
                if (_busFaulted) return;
                break;

            case 6:                                            // jsr_dais — jsrx0, jsrx1, jsrx2/jsrx3
            {
                // jsrx0 (1f3)  alu_ext(m_dbin)                                                        2
                await IdleAsync(2);                            // jsrx0 — `alu_ext` of the brief extension word
                ushort extension = await JumpWordAsync(0);
                //   jsrx1's `m_t` is the branch: jsrx2 is the word index (`ext32`), jsrx3 the long one,
                //   decided inside `IndexValue`; one of the two, with jsrx1's 2, is the clocks below.
                //   (Prose above the block: a paragraph after a state line would take its charge.)
                //
                // jsrx1 (2b2)  m_t = m_irc & 0x0800; m_au = ext32(m_aluo) + m_da[ry]                  2
                // jsrx2 (029)  m_au = m_au + ext32(m_da[map_sp(m_irc >> 12)])                         2
                // jsrx3 (0e9)  m_au = m_au + m_da[map_sp(m_irc >> 12)]                                2
                await IdleAsync(4);                            // jsrx1 and the index state
                target = GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                break;
            }

            case 7 when reg == 0:                              // jsr_adr16 — one idle state
                // jsaw0 (293)  m_at = ext32(m_dbin)                                                   2
                // jsaw1 (270)  m_aob = m_at; m_pc = m_au; m_au = m_da[m_sp] - 4; read at m_aob        4
                await IdleAsync();
                target = (uint)(short)await JumpWordAsync(0);
                break;

            case 7 when reg == 1:                              // jsr_adr32 — jsal1, jsal2, no idle run
            {
                // jsal1 (1f2)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob    4
                uint high = await JumpWordAsync(0);            // jsal1 — the word the queue holds
                // jsal2 (256)  m_aob = merge_16_32(high16(m_at), m_dbin); m_pc = m_au;
                //              set_16l(m_at, m_dbin); m_au = m_da[m_sp] - 4; read at m_aob            4
                uint low = await JumpWordAsync(1);             // jsal2 — one read at the adder
                if (_busFaulted) return;

                // jsal2 also commits `m_pc = m_au`, and that read *is* the adder's step since #195 —
                // the queue read advances it, so no explicit step is spent here (the return address
                // and the frame are both a word low without the read: 90 records)
                target = (high << 16) | low;
                break;
            }

            case 7 when reg == 2:                              // jsr_dpc — jsrd1, then jsrd2
                await IdleAsync();
                target = (long)_at + 2 + (short)await JumpWordAsync(0);
                break;

            case 7 when reg == 3:                              // jsr_dpci — jsrx0..jsrx3 off the counter
            {
                await IdleAsync(2);
                ushort extension = await JumpWordAsync(0);
                await IdleAsync(4);
                target = (long)_at + 2
                         + ExtensionDisplacement(extension) + IndexValue(extension);
                break;
            }

            default:                                           // Dn, (An)+, -(An), #imm : not a JSR encoding
                RaiseException((int)Decode.Vector(op));
                return;
        }

        uint address = (uint)target;

        // jsra1/jsrd3 — the target's read, before the push, and the state that advanced `m_pc` past the
        // last extension word is also the one an odd target's frame saves
        //   `jsr_dpc`'s two states are `jsrd1`'s listing again, named once in `case 5`; the indexed mode's
        //   four are `case 6`'s.
        // jsrd2 (274)  m_aob = m_au; m_at = m_au; m_au = m_pc + 2                                     0
        // jsrd3 (2b1)  m_pc = m_au; m_au = m_da[m_sp] - 4; read at m_aob                              4
        //
        // the counter an odd target's frame saves is the one past the *opcode*, not the position the
        // pipeline had retired (#195's `ConsumedAddress`, which was MAME's `m_pc` here): WinUAE's tester
        // answers `instruction + 2` for every `JSR` shape where MAME's trace saves `+ 4`
        // (CONFORMANCE.md §3, #72).  The return address pushed below is the other value and stays.
        FrameSavesOnFetch(_at + 2);
        ushort first = await ReadTargetAsync(address);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // jsaw2, jsaw3 — the return address's two words, high first, the stack pointer committed with
        // the first one (`m_da[m_sp] = m_au`): `PushReturnAddressAsync` below, where both the call
        // families' pairs are named once
        await PushReturnAddressAsync(ConsumedAddress + 2);
        if (_busFaulted) return;

        // b + mmrw3 — `m_pc = m_au` at the target's successor, `m_ird = m_ir` (the target's own word),
        // the pair `RefillAsync` expands from its own first read
        await RefillFromAsync(address, first);
    }

    /// <summary>
    /// "pushes the address of the next instruction, then branches: a subroutine call" (§5.5).
    /// The return address a subroutine call pushes: one long, high word first, at <c>A7 - 4</c>, with
    /// the stack pointer committed before the first store (<c>m_da[m_sp] = m_au</c> in both listings).
    /// The listing's two pairs are the same two writes — <c>BSR</c>'s and <c>JSR</c>'s — so one helper
    /// names both, each pair where its write is.
    /// </summary>
    async SimTask PushReturnAddressAsync(uint value)
    {
        uint stack = A7 - 4;
        A7 = stack;

        //   ours: the latch is the caller's — `bsrw2`'s `high16(m_at)` is `bsrw1`'s `m_at = m_au` and
        //   `jsaw2`'s is `m_pc`'s, while the value here is passed in; `bsrw3`'s `m_au = ext32(m_dbin) +
        //   m_pc` and `jsaw3`'s `m_au = m_at + 2` are the adder's own steps, which this core's reads
        //   make (#195) rather than a separate arithmetic.
        //
        // bsrw2 (10e)  m_aob = m_au; m_dbout = high16(m_at); m_da[m_sp] = m_au; m_au = m_au + 2;
        //              write m_dbout at m_aob                                                         4
        // bsri2 (102)  m_aob = m_au; m_dbout = high16(m_at); m_da[m_sp] = m_au; m_au = m_au + 2;
        //              write m_dbout at m_aob                                                         4
        // jsaw2 (271)  m_aob = m_au; m_dbout = high16(m_pc); m_da[m_sp] = m_au; m_au = m_au + 2;
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(stack, (ushort)High16(value));
        if (_busFaulted)
        {
            return;
        }

        // bsrw3 (0aa)  m_aob = m_au; m_dbout = m_aluo; m_au = ext32(m_dbin) + m_pc;
        //              write m_dbout at m_aob                                                         4
        // bsri3 (0a8)  m_aob = m_au; m_dbout = m_aluo; m_au = ext32(m_ftu) + m_pc;
        //              write m_dbout at m_aob                                                         4
        // jsaw3 (272)  m_aob = m_au; m_ir = m_irc; m_dbout = m_pc; m_au = m_at + 2;
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(stack + 2, (ushort)Low16(value));
    }
    /// <summary>
    /// `UNLK An` — "tears the frame down: `SP` = `An`, then pops `An`" (§5.1). The die's script is
    /// `unlk1`..`unlk4`: the two words are read at the frame pointer the register names, the new stack
    /// pointer is committed to `m_da[m_sp]` **after** both are in (an odd `An` therefore enters the
    /// address error with the stack pointer untouched — 1 115 records, whose first differing field was
    /// `ssp`/`usp`), and the instruction's one trailing fetch is `unlk4`'s read at `m_pc`. That
    /// `m_pc = m_au` of unlk1 is also the frame's saved counter for an odd `An`: `opcode + 4`, the
    /// boundary's word, not the word before it.
    /// </summary>
    async SimTask UnlinkAsync(ushort op)
    {
        int reg = FtuRegister;

        // unlk_as (the prologue: `int ry = map_sp((m_irdi & 7) | 8)` — the FTU's register field)
        //
        //   ours: the two states' accesses are one helper — `ReadLongAsync` reads at An and at An + 2
        //   and merges them, so unlk1's `m_aob`/`m_au` bookkeeping and unlk2's are the call's halves.
        //
        // unlk1 (119)  m_aob = m_da[ry]; m_pc = m_au; m_at = m_da[ry]; m_au = m_da[ry] + 2;
        //              read at m_aob                                                                  4
        // unlk2 (1fe)  m_aob = m_au; m_ir = m_irc; set_16h(m_at, m_dbin); m_au = m_au + 2;
        //              read at m_aob                                                                  4
        BeginFetchState();                                 // unlk1 — `m_pc = m_au`
        uint address = GetA(reg);                          // m_at = m_da[ry]; m_aob = m_da[ry]
        uint value = await ReadLongAsync(address);         // unlk1 then unlk2, at An and An + 2
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        //   ours: unlk3's `m_aob`/`m_au` pair and unlk4's read are the loop's closing fetch
        //   (`CloseInstructionAsync`'s trailing fetch, which the script lets fall through), so a
        //   fault above cancels it, as the die's own abort does.
        //
        // unlk3 (27c)  m_aob = m_pc; m_da[m_sp] = m_au; m_au = m_pc + 2                               0
        A7 = address + 4;                                  // unlk3 — m_da[m_sp] = m_au
        // unlk4 (27d)  m_ird = m_ir; m_da[ry] = merge_16_32(high16(m_at), m_dbin);
        //              read at m_aob                                                                  4
        SetA(reg, value);                                  // unlk4 — merge_16_32 of the two words
    }

    // =========================================================================================
    // ADDX.l / SUBX.l — the long exchange arithmetic, `<ea>,Dn` and `Dn,<ea>`
    // =========================================================================================

    /// <summary>
    /// "Dx + Dy + X: the carry-propagating add of a multi-word sum" (§5.2).
    /// ADDX.l / SUBX.l — two scripts, and both step their operands <b>a word at a time</b>, which is
    /// the one place they differ from the other long forms.
    ///
    /// <para>
    /// The register form is <c>rorl1</c> (the whole 32-bit operation and its flags, no bus cycle),
    /// <c>rorl2</c> (<c>set_16l</c> then the instruction's one read), <c>rorl3</c> + <c>roml3</c>
    /// (<c>set_16h</c> between two 2-clock idles) — 8 clocks, 4 of them off the bus.
    /// </para>
    /// <para>
    /// The memory form is <c>asxl1</c>…<c>asxl8</c> + <c>morw2</c>: one idle state, the source's low
    /// word at <c>A − 2</c>, <b>the register's commit</b>, the source's high word at <c>A − 4</c>, the
    /// destination's low word at <c>A − 2</c>, its commit, its high word at <c>A − 4</c>, the low
    /// result written at <c>rx − 2</c>, the instruction's one read, and the high result at
    /// <c>rx − 4</c>. Three facts the corpus pins and the word form does not share: the commit comes
    /// <em>after</em> each pair's first read (<c>asxl3</c>/<c>asxl6</c> — an odd register is left
    /// where it was, 797 records), the low word goes out <em>before</em> the closing fetch
    /// (<c>asxl7</c>), and the two halves are ALUed word by word.
    /// </para>
    /// </summary>
    async SimTask ExchangeLongAsync(ushort op, bool subtract)
    {
        int rx = (op >> 9) & 0x7;
        int ry = op & 0x7;
        AluRow row = subtract ? AluRow.R10 : AluRow.R12;   // subx / addx — the PLA's own two rows

        if ((op & 0x0008) == 0)                            // rorl1 … roml3, the register form
        {
            // rorl1 (1c5)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry]);
            //              alu_addx(m_da[ry], m_da[rx]); sr_xnzvc_u()                                 0
            // rorl3 (25e)  alu_addx(high16(m_da[ry]), high16(m_da[rx])); sr_xnzvc_u()                 2
            //
            //   both cells write the `_u` form — `chain`: the low word's carry leaves in X, which the
            //   high word's AddX reads (column 3 of an `arx` row is the same op, not `addc`).
            uint registerResult = AluWide(row, _d[ry], _d[rx], chain: true);

            Set16L(rx, Low16(registerResult));             // rorl2 — set_16l, before the read
            await TrailingFetchAsync();                    // rorl2 — the instruction's one read
            if (_busFaulted)
            {
                return;
            }

            await IdleAsync();                             // rorl3
            Set16H(rx, High16(registerResult));            // roml3 — set_16h, after the read
            await IdleAsync();                             // roml3
            return;
        }

        // asxl1 (10b)  m_alub = m_dbin; m_pc = m_au; m_dcr = 0; m_au = m_da[ry] - 2                   2
        BeginFetchState();
        await IdleAsync();
        _alub = _dbin;

        // asxl2 (048)  m_aob = m_au; m_alub = m_dbin; m_au = m_au - 2; read at m_aob                  4
        _dbin = await ReadWordAsync(GetA(ry) - 2);         // asxl2 — the source's low word, at A − 2
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        //   ours: the register commits <b>after</b> the low word came back, so a first read that
        //   faults leaves it where it stood (the word form's `asxw2` commits before its read), and
        //   the listing's `m_au = m_au - 2` and this four-byte step are the one `SetA` here.
        //
        // asxl3 (139)  m_aob = m_au; m_da[ry] = m_au; alu_and(m_dbin, 0xffff)                         0
        SetA(ry, GetA(ry) - 4);
        uint sourceLow = _dbin;                            // asxl3 — alu_and(m_dbin, 0xffff)

        // asxl4 (13a)  m_au = m_da[rx] - 2; read at m_aob                                             4
        _dbin = await ReadWordAsync(GetA(ry));             // asxl4 — the source's high word, at A − 4
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        uint sourceHigh = _dbin;
        // asxl5 (04c)  m_aob = m_au; m_alub = m_dbin; m_au = m_au - 2; read at m_aob                  4
        _alub = _dbin;                                     // asxl5 — m_alub = the source's high word

        uint destinationAddress = GetA(rx) - 2;            // asxl4/asxl5
        _dbin = await ReadWordAsync(destinationAddress);   // asxl5 — the destination's low word
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        uint destinationLow = _dbin;
        // asxl6 (047)  m_aob = m_au; m_at = m_au; m_da[rx] = m_au; m_au = m_au + 2
        //              alu_addx(m_aluo, m_dbin); sr_xnzvc_u(); read at m_aob                          4
        SetA(rx, GetA(rx) - 4);                            // asxl6 — the destination commits

        _dbin = await ReadWordAsync(GetA(rx));             // asxl6 — the destination's high word
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        uint source = Merge16_32(sourceHigh, (ushort)sourceLow);
        uint destination = Merge16_32(_dbin, (ushort)destinationLow);

        //   ours: the two cells are `asxl6`'s and `asxl8`'s own ALU lines, named where their statements
        //   run — the destination's high word above, the closing read below — so this one call spends
        //   both. MAME ALUs the halves and calls sr_xnzvc_u on each; the same row's two cells give the
        //   same result and the same final flags, because the low half's carry out is X for the high
        //   half and `_u` only ever clears Z. No fault can land between the halves here (a long
        //   predecrement's two words have the same parity), so the two calls have one value.
        uint result = AluWide(row, source, destination, chain: true);

        // asxl7 (061)  m_aob = m_au; m_ir = m_irc; m_dbout = m_aluo; m_au = ext32(m_dbin)
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(destinationAddress, (ushort)Low16(result));   // asxl7 — low word, before the read
        if (_busFaulted)
        {
            return;
        }

        // asxl8 (062)  m_aob = m_pc; m_au = m_at; alu_addx(m_alub, m_dbin); sr_xnzvc_u()
        //              read at m_aob                                                                  4
        await TrailingFetchAsync();                        // asxl8 — the instruction's one read
        if (_busFaulted)
        {
            return;
        }

        await WriteWordAsync(GetA(rx), (ushort)High16(result));    // morw2 — the high word, at m_at
    }

    // =========================================================================================
    // The variable-time families — MULU/MULS, DIVU/DIVS, CHK
    // =========================================================================================
    // Their clocks are a counter on a value the core holds: a multiply's loop shifts the multiplier one
    // bit (MULU) or one Booth digit (MULS) at a time, a divide restores its remainder sixteen times, and
    // CHK is the six clocks of its three comparison states. So a wrong value is a wrong clock, and the
    // only transcription that can be right is the microcode's own loop, state for state. Each loop
    // state's flag write is its ALU cell's: the multiply's states are `r=7` and the divides' are `r=1`,
    // so `Alu(AluRow.R7/R1, column, …)` carries the operation, the mask and the clear-only Z
    // (`m68000gen.py`'s `alu_masks`), and the only by-hand rules left are the states whose listing has
    // **no** `sr_` line at all (mask 0) — the divide's shifts, and its two sign probes.
    //
    // **The operand read is one block for all five**, because the microcode's word-EA states (`adrw1`,
    // `adsw1`, `aixl0`, `abwl1` …) are the word block the single-operand families already use — with one
    // difference the corpus measures: a PC-relative shape reads its operand through the *instruction
    // stream* (`SSW_PROGRAM`), so a fault there records a program access in the frame's status word.
    //
    // The counter is MAME's `m_au`, loaded from the instruction's own timing constant (`m_ftu`): **15**
    // for all five (the loop tests `au & 0x3f` and the MUL loops run sixteen bit-positions, the divide
    // sixteen bits of quotient). Measured, not chosen: with 15 every non-faulting record of the four
    // loops reproduces the corpus's own internal clocks, its destination register and its flags.

    /// <summary>
    /// "a PC-relative operand (d16(PC)) is measured from the address of its own extension word,
    /// not from the next instruction" (§1.4).
    /// MAME's <c>m_pc</c> while one of these families reads its operand: the boundary leaves it at the
    /// instruction's <b>first extension word</b> (`opcode + 2`), and only an absolute address's fetch
    /// state moves it (<see cref="BeginFetchState"/>). Measured on the group-0 frames of all five
    /// families: `opcode + 2` when the extension words are a displacement or an index, `opcode + 4` for
    /// `(xxx).w`, `opcode + 6` for `(xxx).l` — the same +2 the old handlers were high by on all 1 459
    /// faulting records.
    /// </summary>
    void FrameSavesFirstExtensionWord() => FrameSavesOnFetch(_at + 2);

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The source operand of MULU/MULS/DIVU/DIVS/CHK: MAME's word-EA blocks, in the states' own order,
    /// with their own idles. <c>null</c> when a bus cycle faulted, which ends the instruction.
    /// </summary>
    /// <remarks>
    /// The two shapes with their own 2-clock state are `-(An)` (`pdcw1`, before the read) and the indexed
    /// one (`aixl0`); everything else is the read alone. A PC-relative shape's read carries the
    /// instruction stream's bus status (<see cref="ReadOperandProgramAsync"/>) — that is what makes its
    /// fault frame a *program* access, and it is the one field the old handlers had wrong on every
    /// PC-relative record.
    /// </remarks>
    async SimTask<uint?> ReadWordSourceAsync(int mode, int reg)
    {
        uint value;

        switch (mode)
        {
            case 0:                                            // ds — the register itself
                return _d[reg] & 0xFFFF;

            case 1:                                            // as
                return GetA(reg) & 0xFFFF;

            case 2:                                            // ais — adrw1, adrw2
                value = await ReadWordAsync(GetA(reg));
                break;

            case 3:                                            // aips — pinw1, pinw2
            {
                uint address = GetA(reg);
                value = await ReadWordAsync(address);
                if (!_busFaulted)
                {
                    SetA(reg, address + 2);                    // pinw2, after the access — T2 (#72)
                }

                break;
            }

            case 4:                                            // pais — pdcw1 (2 clocks), pdcw2
            {
                uint address = GetA(reg) - 2;
                BeginFetchState();                             // pdcw1 moves m_pc, unlike pinw1
                await IdleAsync();
                SetA(reg, address);
                value = await ReadWordAsync(address);
                break;
            }

            case 5:                                            // das — adsw1, adsw2, adrw2
            {
                ushort displacement = await FetchAsync();
                if (_busFaulted) return null;
                value = await ReadWordAsync(GetA(reg) + Ext32(displacement));
                break;
            }

            case 6:                                            // dais — aixl0, aixl1, adrw2
            {
                await IdleAsync();
                ushort extension = await FetchAsync();
                if (_busFaulted) return null;
                value = await ReadWordAsync(
                    GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension));
                break;
            }

            default:                                           // mode 7
                switch (reg)
                {
                    case 0:                                    // adr16 — abwl1 (a fetch state), abwl2
                        BeginFetchState();
                        {
                            ushort absolute = await FetchAsync();
                            if (_busFaulted) return null;
                            value = await ReadWordAsync(Ext32(absolute));
                        }

                        break;

                    case 1:                                    // adr32 — abll1, abll2 (a fetch state), abll3
                    {
                        ushort high = await FetchAsync();
                        if (_busFaulted) return null;
                        BeginFetchState();
                        ushort low = await FetchAsync();
                        if (_busFaulted) return null;
                        value = await ReadWordAsync(Merge16_32(high, low));
                        break;
                    }

                    case 2:                                    // dpc — adsw1, adsw2, adrw2
                    {
                        ushort displacement = await FetchAsync();
                        if (_busFaulted) return null;
                        value = await ReadOperandProgramAsync(ConsumedAddress + Ext32(displacement));
                        break;
                    }

                    case 3:                                    // dpci — aixl0, aixl1, adrw2
                    {
                        await IdleAsync();
                        ushort extension = await FetchAsync();
                        if (_busFaulted) return null;
                        value = await ReadOperandProgramAsync(
                            ConsumedAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension));
                        break;
                    }

                    default:                                   // imm16 — e#w1, one read in the stream
                        //   ours: one read, and no `BeginFetchState()` before it — the fault this
                        //   fetch can take is a fetch fault, whose frame is `_au`'s
                        //   (the entry `RaiseException` asks for). `MOVE.b #,Dn` expands this same state (`--op
                        //   103c`).
                        //
                        // e#w1 (0ea)  m_aob = m_au; m_pc = m_au; set_16h(m_at, m_dbin);
                        //             set_16l(m_dt, m_dbin); m_au = m_au + 2; read at m_aob           4
                        value = await FetchAsync();
                        break;
                }

                break;
        }

        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return null;
        }

        return value;
    }

    /// <summary>
    /// "unsigned 16×16 → 32-bit product, left in Dn" (§5.2).
    /// MULU / MULS — <c>mulr1</c>/<c>mulm1</c>, <c>mulm2</c>, the loop (<c>mulm3</c>/<c>mulm4</c>/<c>mulm5</c>),
    /// then <c>mulm6</c>. The product is M x sum(b_i · 2^i) over the multiplier's sixteen bits — a
    /// shift-and-add, run as sixteen states because the ALU is sixteen bits wide and the chip has no
    /// multiplier to call.
    /// </summary>
    /// <remarks>
    /// <para>M = <c>m_alub</c> = the destination's low word, Q = <c>m_alue</c> = the source word. The pair
    /// (<c>m_aluo</c> : <c>m_alue</c>) is the whole state — the accumulator in the high half, the
    /// multiplier in the low half — and each rotate is the recurrence
    /// <c>P = floor((P + b·M·2^16) / 2)</c> with <c>P0 = Q</c>. Each step halves the register, so the
    /// weight of the add shrinks to the bit's own place, and after sixteen rotates the accumulator has
    /// absorbed exactly <c>sum(b_i·M·2^i) = M·Q</c>. The multiplier's bits leave through the bottom, one
    /// per rotate — which is why the branch tests bit 1 and not bit 0: bit 0 was consumed by the previous
    /// rotate — while the partial product arrives at the top through the add's carry. The pair then *is*
    /// the product, and <c>mulm6</c> stores it whole.</para>
    /// <para>MULS is the same register with Booth's recoding. A negative multiplier is a two's-complement
    /// bit string, so its raw bits do not sum to the right thing; the digits are the bit *differences*
    /// (<c>d_i = b_i − b_(i−1)</c>, so -1, 0 or +1), which is why one state adds (<c>mulm3</c>), one
    /// subtracts (<c>mulm5</c>) and one does neither, and why the rotate shifts in the accumulator's sign
    /// instead of the carry: the multiplier is sign-extended into the register, so a negative
    /// multiplier's run of leading 1s is digit 0 and costs nothing. Its clock is therefore 38 + 2k with k
    /// the number of signed digits — *not* the source's popcount, which is what the old timing table
    /// guessed (<c>34 + 2 × popcount</c>) and got wrong on 60 % of the records.</para>
    /// <para>Flags: N from bit 31 of the product, Z from "the whole product is zero" (Z is *set* before
    /// the loop and the loop's flag update can only clear it), V and C cleared by <c>mulm6</c>, X
    /// untouched. Clocks: 4 for the read + 2 × 16 for the rotates + 2n for the adds + 2 for the closing
    /// state = 38 + 2n, the manual's own formula, emerging from the loop instead of from a table.</para>
    /// </remarks>
    async SimTask MultiplyAsync(ushort op)
    {
        bool signed = (op & 0x0100) != 0;
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        FrameSavesFirstExtensionWord();

        uint? operand = await ReadWordSourceAsync(mode, reg);
        if (operand is null)
        {
            return;
        }

        // mulr1 / mulm1 — the chip's operands: m_alub takes the multiplicand (the destination register's
        // low word) and m_alue the multiplier (the source word), which makes the pair
        // (accumulator : multiplier) the multiply's entire state. The flags start at *Z set* —
        // alu_and(Dn, 0) — because the loop updates them with sr_nzvc_u, which can only clear Z: a Z left
        // standing after sixteen states therefore means every partial product was zero, i.e. the product
        // is zero. That is how a clear-only flag ends up carrying the instruction's Z.
        //   ours: the two source classes differ only in where `m_alue` takes the multiplier
        //   (`m_da[ry]` for a data register, `m_dbin` for the addressing class's read), so both lines
        //   sit above the one latch; and `m_au = ext32(m_ftu)` — the countdown the ROM loads from the
        //   constants ROM — is `ConstToFtu(15)`/`AuEqualsFtu()` below, because on this tree the adder
        //   is also the loop's counter.
        //
        // mulr1 (15b)  m_aob = m_au; m_ir = m_irc; m_alub = m_da[rx]; m_alue = m_da[ry]; m_at = m_au
        //              m_au = ext32(m_ftu); alu_and(m_da[rx], 0x0000); sr_nzvc()                      0
        // mulm1 (15a)  m_aob = m_au; m_ir = m_irc; m_alub = m_da[rx]; m_alue = m_dbin; m_at = m_au
        //              m_au = ext32(m_ftu); alu_and(m_da[rx], 0x0000); sr_nzvc()                      0
        //
        //   and every flag write below is the cell the state names, not a by-hand rule: the multiply's
        //   states print `alu r=7` on every ALU line, so their masks and clear-only Z come from
        //   `AluCell(R7, column)` (`--op 0xc0c0`: mulr1 c=1 nzvc, mulm3 c=3 nzvc_u, mulm5 c=2
        //   nzvc_u, mulm4 c=4 nzvc_u, mulm6 c=1 nzvc_u). The one variant the matrix does not hold is
        //   the rotate's width — `is_mul` selects `roxr32mu`/`roxr32ms`, `AluMulRotate`'s own note.
        uint multiplicand = _d[rx] & 0xFFFF;
        _alue = operand.Value & 0xFFFF;
        _aluWidth = 1;                                            // i=.w
        Alu(AluRow.R7, AluColumn.One, _d[rx], 0x0000);            // mulr1 — alu_and(Dn, 0), sr_nzvc

        // mulm2 — the first multiplier bit (bit 0, tested here because the loop's test reads bit 1: the
        // register shifts between the two tests), the latch — still the zero mulm1 left — into Dn's low
        // word, and the instruction's one bus read. The read sits *inside* the instruction, after the
        // operands are already latched, which is why a fault here saves the pc the later states leave.
        // mulm2 (3c4)  m_t = m_alue & 1; set_16l(m_da[rx], m_aluo); read at m_aob                     4
        bool bit = Branch(BranchCondition.Ms0).Level;
        Set16L(rx, _aluo);
        await TrailingFetchAsync();
        if (_busFaulted)
        {
            return;
        }

        if (bit)
        {
            // mulm2's branch — the first digit. MULU adds the multiplicand for a 1 bit; MULS *subtracts*
            // it, because Booth's first digit looks at bit 0 against an implied bit -1 of zero, so a 1 at
            // bit 0 is the digit -1. Getting this one branch the wrong way round still multiplies, but by
            // the complement — it was the first bug this port had.
            if (signed)
            {
                Alu(AluRow.R7, AluColumn.Two, multiplicand, _aluo, finish: true);    // mulm5
            }
            else
            {
                Alu(AluRow.R7, AluColumn.Three, multiplicand, _aluo, finish: true);  // mulm3
            }

            await IdleAsync();
        }

        // m_au = ext32(m_ftu) — **the loop counts in the address adder**, loaded from the field register by
        // the nanocode's `const_to_ftu` mid-state field (a different field from the adder's constants ROM,
        // `AuConstant`), because the trip count is the instruction's timing constant and not a literal in
        // the microcode: 15 for all five variable-time families, and the
        // sixteen rotates it gives are the multiply's sixteen bits. (Found by brute force against the
        // corpus's clocks: no vendored file sets it, and 15 is the value that reproduces every
        // non-faulting record.) The adder is free here because a loop forms no address and issues no
        // fetch, and `AT` holds the position the loop is about to spend (the die's `mulr1` is
        // `m_aob = m_au; m_ir = m_irc; ...; m_at = m_au; m_au = ext32(m_ftu)`) so `AuEqualsAt()` at the
        // exit puts it back.
        AtEqualsAu();
        FtuConstant(15);
        AuEqualsFtu();

        // mulm4's row, as the ROM lays it out — the four words the branch unit chooses between, at
        // NMBA | C1C0 << 6 with NMBA = 0e0 & 33f = 020: mulm6 (020) is `m_t` = 0, mulm3 (060) is 1,
        // where mulm5 (0a0) is 2 and mulm4 itself (0e0) is 3 — the next rotate. MULU's row has three
        // (`cgoto` slot0/slot1/slot3: there is no subtract, so 2 and 3 are the same word's arm);
        // MULS's has all four.
        const int Mulm4Row = 0x020;
        FormatII row = NextByCondition(Mulm4Row, BranchCondition.M01);

        while (true)
        {
            // The branch is decided *before* the rotate, on the bits the register holds now.
            // For MULU it is the next multiplier bit (bit 1). For MULS it is a Booth digit read off the low
            // two bits — 01 adds, 10 subtracts, 00 and 11 do neither — which is the whole difference
            // between the two instructions' clock columns. The counter's zero test comes first, so the
            // sixteenth rotate is the one that ends the loop.
            // mulm4 (0e0)  m_t = !(m_au & 0x3f) ? 0 : m_alue & 2 ? 1 : 2; set_16l(m_pc, m_at)
            //              m_au = m_au - 1; alu_roxr32mu(m_aluo); sr_nzvc_u(); else if(m_t == 1)      2
            int arm = row.Target(Branch(row));

            AuMinusOne();

            // the half-step of the recurrence: the pair shifts right one bit, with the previous add's
            // carry (MULU) or the accumulator's sign (MULS) entering at bit 31. The counter has already
            // been decremented, so the rotate's own clock is charged before the exit is taken.
            AluMulRotate(signed);                       // mulm4 — row 7 column 4, the 32mu/32ms width

            await IdleAsync();

            if (arm == Mulm4Row)
            {
                // the exit — m_t = 0: the sixteen rotations are done and the pair is the product
                break;
            }

            if (arm == Mulm4Row + 0x40)
            {
                // mulm3 — add the multiplicand to the accumulator's high half. The carry out of this
                // sixteen-bit add is the bit the next rotate shifts back in at bit 31: the accumulator is
                // only half of a thirty-two-bit register, so the bit that falls off its top is caught in
                // C and put back. That round trip is the multiply's column arithmetic.
                // mulm3 (060)  alu_add(m_alub, m_aluo); sr_nzvc_u()                                   2
                Alu(AluRow.R7, AluColumn.Three, multiplicand, _aluo, finish: true);   // mulm3
                await IdleAsync();
            }
            else if (arm == Mulm4Row + 0x80 && signed)
            {
                // mulm5 — MULS's digit is -1: subtract the multiplicand instead. A borrow here means the
                // accumulator went negative, and the next rotate's sign-in bit is what keeps that from
                // corrupting the multiplier's remaining digits.
                // mulm5 (0a0)  alu_sub(m_alub, m_aluo); sr_nzvc_u()                                   2
                Alu(AluRow.R7, AluColumn.Two, multiplicand, _aluo, finish: true);     // mulm5
                await IdleAsync();
            }

            // the fourth arm — mulm4's own address (0e0) — is the next rotate: nothing between it and
            // the loop's head, which is why the branch cost no statement of its own.
        }

        // the adder was the counter; the position it is about to give back is the one `mulr1` latched
        // in `AT` — the loop issues no fetch, so nothing else moved it
        AuEqualsAt();

        // mulm6 — the pair read whole is the product: the high half is the accumulator, the low half what
        // is left of the multiplier (which is why the product's low sixteen bits were never a separate
        // value). The flags come from the high half: N is bit 31, and Z — set before the loop and only
        // ever cleared — is "the whole product is zero". V and C are cleared by this same and, X survives.
        // mulm6 (020)  m_ird = m_ir; set_16h(m_pc, high16(m_at))
        //              m_da[rx] = merge_16_32(m_aluo, m_alue); m_au = m_at + 2
        //              alu_and(m_aluo, 0xffff); sr_nzvc_u()                                           2
        SetD(rx, AluPair());
        Alu(AluRow.R7, AluColumn.One, _aluo, 0xFFFF, finish: true);   // mulm6 — sr_nzvc_u
        await IdleAsync();
    }

    /// <summary>
    /// "32÷16 unsigned: quotient into the low word, remainder into the high word" (§5.2).
    /// DIVU — <c>dvur1</c>, <c>dvum2</c>, <c>dvum3</c>, the sixteen times <c>dvum5</c>…<c>dvumc</c>, then
    /// <c>dvum0</c>. Restoring long division in base 2: N = Q·D + R with 0 ≤ R &lt; D, one bit per
    /// iteration, sixteen iterations because the quotient is sixteen bits wide.
    /// </summary>
    /// <remarks>
    /// <para>The schoolbook step, per bit: <c>R = 2R + n_i</c>, then "if R is at least D, R = R − D and
    /// the quotient bit is 1, else the quotient bit is 0" — with <c>Q = sum(q_i · 2^(15−i))</c>. What
    /// makes the microcode cheap is that both halves of one register do the work: (<c>m_aluo</c> :
    /// <c>m_alue</c>) holds the remainder in its high half and the dividend's *remaining bits* in its low
    /// half, so one left shift is the doubling *and* the bring-down of the next bit — free, because the
    /// dividend is already in the register — and the bit the shift pushes in at the bottom is the
    /// quotient bit being assembled in the low half's tail. After sixteen shifts the dividend's bits have
    /// all been consumed into comparisons and the low half holds the quotient, which <c>dvum0</c> stores;
    /// the remainder is left in the high half, which <c>dvumc</c>/<c>dvum9</c> store.</para>
    /// <para><c>m_at</c> is the safety net: its low word keeps the remainder as it stood *before* each
    /// subtract, so the restore path (<c>dvume</c>) puts it back by moving a word (and its flags) rather
    /// than adding the divisor again, and its high word keeps the divisor.</para>
    /// <para>The two exits. A zero divisor is the group-1/2 exception (vector 5), taken at <c>dvum2</c>
    /// before anything is written. And <c>dvum3</c> subtracts the divisor from the dividend's high half:
    /// a borrow means the high half is smaller than the divisor, i.e. the quotient fits — no borrow means
    /// it does not, and <c>dvum4</c> sets <b>N and V</b> (<c>alu_over</c>) with Z and C cleared and Dn
    /// untouched. The manual says V; the corpus's 585 DIVU and 874 DIVS overflow records all want
    /// <c>N|V</c>, and that difference is 1 459 records of the gate.</para>
    /// </remarks>
    async SimTask DivideUnsignedAsync(ushort op)
    {
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        FrameSavesFirstExtensionWord();

        uint? operand = await ReadWordSourceAsync(mode, reg);
        if (operand is null)
        {
            return;
        }

        uint dividend = _d[rx];
        _alub = operand.Value & 0xFFFF;

        // dvur1 — the divisor into the working register's high word (where the states that need it read
        // it), the dividend's low word into the shift register's low half (its bits are the ones the loop
        // will compare, one per shift), `m_pc = m_au` (the position latch every tail of this instruction
        // takes its address from), and the divisor's own flags. The two source classes are one state
        // each: a memory operand has already arrived in `m_dbin`, which is `dvum1` — the same state with
        // the operand's home changed — so both lines sit above the one group of latches.
        //
        // dvur1 (0a6)  m_alub = m_da[ry]; m_alue = m_da[rx]; m_pc = m_au; set_16h(m_at, m_da[ry])
        //              alu_and(m_da[ry], 0xffff); sr_nzvc()                                           2
        // dvum1 (0a4)  m_alub = m_dbin; m_alue = m_da[rx]; m_pc = m_au; set_16h(m_at, m_dbin)
        //              alu_and(m_dbin, 0xffff); sr_nzvc()                                             2
        _alue = dividend & 0xFFFF;
        uint at = _alub << 16;
        _aluWidth = 1;                                    // i=.w — every cell below is the word form
        Alu(AluRow.R1, AluColumn.One, _alub, 0xFFFF);     // dvur1/dvum1 — alu_and(divisor, 0xffff)
        await IdleAsync();

        // dvum2 — the divide-by-zero test is "is the divisor zero" read off the flags just set, and the
        // same state measures the dividend's high half against the divisor: subtracting the divisor from
        // it leaves a borrow in C exactly when the high half is smaller, i.e. when the quotient fits.
        //
        // dvum2 (213)  m_t = m_isr & SR_Z; alu_sub(m_alub, high16(m_da[rx])); sr_nzvc()               2
        bool zero = Branch(BranchCondition.Z).Level;
        Alu(AluRow.R1, AluColumn.Two, _alub, High16(dividend));   // dvum2 — the divisor's flags
        await IdleAsync();
        if (zero)
        {
            //   ours: the entry is `Decode.Vector(op)`'s code, and this listing gives its first two
            //   states labels of their own — `dvur2`/`dvur3` rather than CHK's `trap1`/`trap2`, the second
            //   fusing `b`'s `m_pc = m_au` into the status-register move. `trap3`…`trap9` and the closing
            //   pair are the same ROM states, so they are pasted once, in `CheckAsync`'s block, and not
            //   named again here; these two are the divide's own, and DIVS's listing carries the same pair
            //   at the same addresses — so both methods name them.
            //
            // dvur2 (0e3)  m_ftu = m_sr; m_au = m_pc - 2                                              2
            // dvur3 (217)  m_sr = (m_sr & ~SR_T) | SR_S; update_user_super(); update_interrupt()
            //              m_pc = m_au; alu_and(m_au, 0xffff); m_au = m_da[16] - 2                    2
            RaiseException((int)Decode.Vector(op));
            return;
        }

        // dvum3 — latch the borrow (the overflow verdict), put the dividend's high half into the working
        // register's low word (it is the loop's starting remainder), and load the counter with ftu + 1:
        // sixteen iterations, because sixteen quotient bits are what has to be produced. The counter load
        // is made at the loop's entry below, because the overflow exit leaves before it can run.
        //
        // dvum3 (023)  m_t = m_isr & SR_C; set_16l(m_at, high16(m_da[rx]))
        //              m_au = merge_16_32(0, m_ftu) + 1; alu_and(high16(m_da[rx]), 0xffff); sr_nzvc() 2
        bool borrow = Branch(BranchCondition.C).Level;
        at = Set16L(at, (ushort)(High16(dividend)));
        Alu(AluRow.R1, AluColumn.One, High16(dividend), 0xFFFF);   // dvum3 — the high half's flags
        await IdleAsync();

        if (!borrow)
        {
            // dvum4 — the quotient does not fit in sixteen bits: N and V (alu_over), Z and C cleared, Dn
            // untouched, and the one closing read. Ten clocks in total: this exit is why the corpus's
            // shortest DIVU records are ten long.
            //
            //   ours: the ROM gives this exit copies of the closing pair of its own — `dvum4` is `b`'s
            //   statements with `m_pc`'s position standing where `b` has the adder's, and `dvuma` is
            //   `mmrw3`'s read with `alu_over` fused into it. This tree spends the shared pair
            //   (`TrailingFetchAsync`, named in `M68000.cs`), so the two lines name the exit's own states
            //   beside the call that expands them.
            //
            // dvum4 (2d1)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                                0
            // dvuma (0e6)  m_ird = m_ir; alu_over(0x0000); sr_nzvc(); read at m_aob                   4
            Alu(AluRow.R1, AluColumn.Five, 0);                // dvuma — alu_over(0x0000), sr_nzvc
            await TrailingFetchAsync();
            return;
        }

        // dvum3 falls into dvum5's shift with a 0, which is the first "bring down a bit" of the divide.
        // The counter is the address adder again, one above the field register's constant (`au = ftu + 1`
        // — sixteen iterations for sixteen quotient bits), and the adder is free for it for the same
        // reason as the multiply's: the loop forms no address and issues no fetch. This is `dvum3`'s own
        // `m_au = merge_16_32(0, m_ftu) + 1`, made here because the overflow exit leaves before it.
        AtEqualsAu();          // m_at = m_au — the position the adder is about to spend
        FtuConstant(15);
        AuEqualsFtu();
        AuPlusOne();
        bool shiftOne = false;
        //   ours: the listing lays this loop out as its two chains interleaved — `dvum5`, `dvum8`,
        //   `dvum7`, `dvumb`, `dvumc` (the states a 0-in shift goes through), then `dvum6`, `dvum9`,
        //   `dvume` and the two exits — while this method has one call site per operation. So the lines
        //   cannot all come out in the printed order: `dvum6` shares its call with `dvum5` and lands
        //   22nd where `dvum8`/`dvum7` are 18th/19th, `dvumc` (21st) sits inside the loop's last-bit `if`
        //   while `dvumb`'s test (20th) follows it, and `dvumd`/`dvumf` (25th/26th) precede that test in
        //   the source. The order test reads the listing's `goto`s (`#94`), where a loop is legal in any
        //   rotation, so `--complete --op 80c0` reads 0; the states are exact — 2 500/2 500.
        while (true)
        {
            // dvum5 / dvum6 — the shift: the pair moves left one bit, doubling the remainder and pulling
            // the next dividend bit up into it, with the *previous* comparison's quotient bit entering at
            // the bottom (1 for "the subtraction stood", 0 for "it was restored"). The sign the previous
            // subtract left is what chooses between the two, so a reader should follow N, not a variable.
            //
            //   ours: `shiftOne` is the class the listing splits the two states on — false for `dvum5`
            //   (`alu_sla0`: the first shift, and every restore's) and true for `dvum6` (`alu_sla1`: after
            //   a subtraction that stood) — so both lines sit above the one shifter call.
            //
            // dvum5 (291)  m_t = m_isr & SR_N; m_au = m_au - 1; alu_sla0(m_aluo)                      2
            // dvum6 (2d0)  m_t = m_isr & SR_N; m_au = m_au - 1; alu_sla1(m_aluo)                      2
            bool negative = Branch(BranchCondition.N).Level;
            AuMinusOne();
            // dvum5 / dvum6 — the shift cell writes **no** flags: the listing's line is
            // `alu r=1 c=4/6 m=.....` (mask 0), and the next state's branch reads `m_isr`'s own N, not
            // the status word's. The `sr_nzvc_u` that stood here was a by-hand copy the die never makes.
            Alu(AluRow.R1, shiftOne ? AluColumn.Six : AluColumn.Four, _aluo);
            await IdleAsync();

            // dvum8 / dvum7 — the comparison, which is one sixteen-bit subtract of the remainder's high
            // half minus the divisor, and at the same time the copy of the pre-subtract remainder into
            // the working register (the value the restore path will want). The counter's zero test is the
            // last bit's exit, taken after the subtract so the final quotient bit is decided.
            //
            //   ours: the two states are one subtract again, and the listing's `m_t` is `negative` — the
            //   sign the *previous* comparison left — which is why they have identical statements and
            //   differ only in where they go: `dvum7` (N set) sends the last bit to `dvum9` and the rest
            //   of the loop to `dvum6`, `dvum8` (N clear) tests the borrow at `dvumb` and takes `dvumc`
            //   on the last bit.
            //
            // dvum8 (252)  m_t = !(m_au & 0x3f); set_16l(m_at, m_aluo); alu_sub(m_alub, m_aluo)
            //              sr_nzvc()                                                                  2
            // dvum7 (2d2)  m_t = !(m_au & 0x3f); set_16l(m_at, m_aluo); alu_sub(m_alub, m_aluo)
            //              sr_nzvc()                                                                  2
            bool last = Branch(BranchCondition.Auz).Level;
            at = Set16L(at, (ushort)(_aluo));
            Alu(AluRow.R1, AluColumn.Two, _alub, _aluo);      // dvum8/dvum7 — the comparison's flags
            await IdleAsync();

            if (last)
            {
                // dvumc (the borrow test) or dvum9 — the remainder, which is the pair's high half, into
                // Dn's high word; then the last quotient bit into the low half. There are two states
                // because the very last bit still has to be shifted in, and which of them runs is what
                // costs the divide its final two clocks.
                //
                //   ours: both states are this one store. `dvumc` is the tested variant — `dvum8`'s exit,
                //   whose carry then picks `dvumf` or `dvumd` — and `dvum9` the untested one, `dvum7`'s
                //   exit, which always lands on `dvumd`; the `if` below is that difference and nothing else.
                //
                // dvumc (369)  m_t = m_isr & SR_C; set_16h(m_da[rx], m_aluo); alu_and(m_aluo, 0x0000) 2
                // dvum9 (250)  set_16h(m_da[rx], m_aluo); alu_and(m_aluo, 0x0000)                     2
                bool carry = Branch(BranchCondition.C).Level;
                Set16H(rx, _aluo);
                Alu(AluRow.R1, AluColumn.One, _aluo, 0);      // dvumc/dvum9 — alu_and(aluo, 0), mask 0
                await IdleAsync();
                //   ours: the two exits are this one `if`. `dvumf` is the taken door — `dvumc`'s carry
                //   says the last subtraction borrowed, so the pre-subtract remainder (the latch `at`)
                //   goes back into Dn's high word and a 0 shifts in — and `dvumd` the other, the
                //   subtraction's own result standing with a 1 shifted in.
                //
                // dvumd (0c0)  m_aob = m_pc; m_ir = m_irc; m_alub = m_aluo; m_au = m_pc + 2
                //              alu_sla1(m_aluo)                                                       0
                // dvumf (080)  m_aob = m_pc; m_ir = m_irc; m_alub = m_aluo; set_16h(m_da[rx], m_at)
                //              m_au = m_pc + 2; alu_sla0(m_aluo)                                      0
                if (!negative && carry)
                {
                    _alub = _aluo;                            // dvumf — the remainder's high half stands
                    Set16H(rx, at);
                    Alu(AluRow.R1, AluColumn.Four, _aluo);    // dvumf — alu_sla0, mask 0
                }
                else
                {
                    _alub = _aluo;                            // dvumd — the restored remainder
                    Alu(AluRow.R1, AluColumn.Six, _aluo);     // dvumd — alu_sla1, mask 0
                }

                break;
            }

            if (negative)
            {
                // dvum7 falls into dvum6's shift with a 1: the previous subtract's value stands as the new
                // remainder, and this bit's quotient bit is a 1. This path is one state shorter than the
                // restore path, which is the other half of why a divide's clock follows its quotient.
                shiftOne = true;
                continue;
            }

            // dvumb — the borrow test: no borrow means the subtraction stood, so the next shift brings in
            // a 1; a borrow means the remainder went negative and must be restored — the flags (and the
            // latch) are reloaded from the working register's low word, and the next shift brings in a 0.
            //
            // dvumb (3e9)  m_t = m_isr & SR_C                                                         2
            bool restore = Branch(BranchCondition.C).Level;
            await IdleAsync();
            if (!restore)
            {
                shiftOne = true;
                continue;
            }

            // dvume — the restore: reload the pre-subtract remainder and its flags. Note this is the only
            // place a divide adds a state for a *zero* quotient bit, so more 0s in the quotient means more
            // restores, i.e. a slower instruction — the data-dependent clock in its plainest form.
            //
            // dvume (290)  alu_and(m_at, 0xffff); sr_nzvc()                                           2
            Alu(AluRow.R1, AluColumn.One, at, 0xFFFF);        // dvume — the restored remainder's flags
            await IdleAsync();
            shiftOne = false;
        }

        // the adder was the counter; the position it latched at the loop's entry comes back
        AuEqualsAt();

        // dvum0 — the quotient into Dn's low word (the pair's low half after sixteen shifts *is* the
        // quotient), and the flags from a subtract of zero: so N and Z are the quotient's, V and C are
        // clear, and X survives. The closing read is the instruction's second bus cycle.
        //
        // dvum0 (212)  m_ird = m_ir; set_16l(m_da[rx], m_alue); alu_sub(m_alub, m_alue); sr_nzvc()
        //              read at m_aob                                                                  4
        Set16L(rx, _alue);
        Alu(AluRow.R1, AluColumn.Two, _alub, _alue);          // dvum0 — alu_sub(divisor, quotient), sr_nzvc
        await TrailingFetchAsync();
    }

    /// <summary>
    /// "the signed form; 120–158 clocks" (§5.2).
    /// DIVS — the signed division: the same sixteen-bit restoring loop inside a sign-fixing prologue and
    /// epilogue. Written as MAME's states with their own labels, because the flow doubles back on itself
    /// (the quotient's sign decides where the remainder's is fixed) in a way a structured loop cannot
    /// state without a state variable that is harder to check against the listing.
    /// </summary>
    /// <remarks>
    /// <para>The algorithm is <c>|N| / |D|</c> with the signs put back afterwards. Both operands are
    /// two's-complement, so the loop can only divide magnitudes: the prologue complements the divisor
    /// when it is negative (<c>dvs05</c>) and the dividend's high word — with <c>alu_subc</c>, whose
    /// borrow chain is what makes a sixteen-bit complement of a thirty-two-bit value come out right
    /// (<c>dvs10</c>/<c>dvs11</c>) — so that what the loop sees is positive. The overflow test is the
    /// same borrow as DIVU's, taken on the sign-adjusted high half.</para>
    /// <para>The epilogue then fixes two signs, independently, which is the part people get wrong: the
    /// quotient's is the exclusive or of the operands' (<c>dvs16</c>/<c>dvs17</c> against
    /// <c>dvs1d</c>/<c>dvs1e</c>), and the **remainder takes the dividend's sign** — the 68000's rule,
    /// and the reason a signed remainder here is not C's <c>N % D</c>. <c>leaa2</c> then stores the whole
    /// working register: quotient in the low word, remainder in the high, which is also why this
    /// instruction's destination is written once rather than half at a time.</para>
    /// </remarks>
    async SimTask DivideSignedAsync(ushort op)
    {
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        FrameSavesFirstExtensionWord();

        uint? operand = await ReadWordSourceAsync(mode, reg);
        if (operand is null)
        {
            return;
        }

        uint dividend = _d[rx];
        uint at = 0;
        bool flag;

        // dvs02 — the divisor into m_alub and into the working register's high word, the dividend's low
        // word into the shift register, and the divisor's flags (which is how the next state reads its
        // sign without touching it again).
        //
        //   ours: a memory operand has already arrived in `m_dbin`, which is `dvs01` — the same state
        //   with the operand's home changed — so both lines sit above the one group of latches.
        //
        // dvs02 (0ae)  m_alub = m_da[ry]; m_alue = m_da[rx]; m_pc = m_au; set_16h(m_at, m_da[ry])
        //              alu_and(m_da[ry], 0xffff); sr_nzvc()                                           2
        // dvs01 (0ac)  m_alub = m_dbin; m_alue = m_da[rx]; m_pc = m_au; set_16h(m_at, m_dbin)
        //              alu_and(m_dbin, 0xffff); sr_nzvc()                                             2
        _alub = operand.Value & 0xFFFF;
        _alue = dividend & 0xFFFF;
        at = _alub << 16;
        _aluWidth = 1;                                    // i=.w — every cell below is the word form
        Alu(AluRow.R1, AluColumn.One, _alub, 0xFFFF);     // dvs02/dvs01 — alu_and(divisor, 0xffff)
        await IdleAsync();

        // dvs03 — three cases in one branch: zero divisor (the exception), negative divisor (the dividend
        // is complemented first, so the loop still divides magnitudes while the dividend keeps its own
        // sign for the epilogue), positive divisor. `alu_sub(m_alub, 0)` is the divisor's own sign read
        // back out of the ALU, N being bit 15 of the word.
        //
        // dvs03 (0c9)  m_t = (m_isr & SR_Z) ? 2 : (m_isr & SR_N) ? 1 : 0; alu_sub(m_alub, 0x0000)
        //              sr_nzvc(); else if(m_t == 1)                                                   2
        int sign = Branch(BranchCondition.Nz1).Value;
        Alu(AluRow.R1, AluColumn.Two, _alub, 0);
        await IdleAsync();

        if (sign == 2)
        {
            //   ours: the entry pair DIVU names, at the same addresses — `dvur2`/`dvur3` are this
            //   family's own copies of `trap1`/`trap2` (the second fusing `b`'s `m_pc = m_au` in), and
            //   `trap3`…`trap9` are pasted once, in `CheckAsync`'s block; both methods name the pair.
            //
            // dvur2 (0e3)  m_ftu = m_sr; m_au = m_pc - 2                                              2
            // dvur3 (217)  m_sr = (m_sr & ~SR_T) | SR_S; update_user_super(); update_interrupt()
            //              m_pc = m_au; alu_and(m_au, 0xffff); m_au = m_da[16] - 2                    2
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (sign == 1)
        {
            // dvs05 — the divisor is negative: its complement stays in the ALU latch (the subtract's
            // result) and becomes m_alub, so the loop divides by |D|.
            _alub = _aluo;
        }

        goto dvs04;

    dvs04:
        // dvs04 / dvs05 — the dividend's high word into the working register's low word (the loop's
        // starting remainder) and the sixteen-iteration counter, which is **the address adder**: the
        // die loads it from the field register (`m_au = merge_16_32(0, m_ftu) + 1`, the constants ROM's
        // 15 plus the one bit the sixteen quotient bits need), exactly as DIVU does. `AT` keeps the
        // position while the adder counts (`m_pc = m_au` at `dvs02` is the die's own latch; on this
        // tree it is `AtEqualsAu()`), because this family's trailing fetch comes *after* the loop, so
        // the fetch state's own declaration is not the consumed position.
        //
        //   ours: `dvs05` is this same block with `m_alub = m_aluo` already spent — the
        //   negative-divisor branch above does that half — so both lines sit above the one group.
        //
        // dvs04 (0a3)  set_16l(m_at, high16(m_da[rx])); m_au = merge_16_32(0, m_ftu) + 1
        //              alu_and(high16(m_da[rx]), 0xffff); sr_nzvc()                                   2
        // dvs05 (063)  m_alub = m_aluo; set_16l(m_at, high16(m_da[rx]))
        //              m_au = merge_16_32(0, m_ftu) + 1; alu_and(high16(m_da[rx]), 0xffff); sr_nzvc() 2
        AtEqualsAu();          // m_at = m_au — the position the adder is about to spend
        at = Set16L(at, (ushort)(High16(dividend)));
        FtuConstant(15);
        AuEqualsFtu();
        AuPlusOne();
        Alu(AluRow.R1, AluColumn.One, High16(dividend), 0xFFFF);
        await IdleAsync();
        goto dvs06;

    dvs06:
        // dvs06 — the dividend's own sign decides whether the first subtraction is a plain one or a
        // complemented one: a negative dividend is complemented here (its high word, through the borrow
        // chain), which is the "divide the magnitudes" step for the other operand.
        //
        // dvs06 (176)  m_t = m_isr & SR_N; alu_sub(m_da[rx], 0x0000)                                  2
        flag = Branch(BranchCondition.N).Level;
        Alu(AluRow.R1, AluColumn.Two, dividend, 0);   // dvs06 — alu_sub(dividend, 0), mask 0
        await IdleAsync();
        if (flag)
        {
            goto dvs10;
        }

        // dvs07 — positive dividend: the ordinary overflow test, high half minus divisor.
        // dvs07 (042)  alu_sub(m_alub, m_at); sr_nzvc()                                               2
        Alu(AluRow.R1, AluColumn.Two, _alub, at);
        await IdleAsync();
        goto dvs08;

    dvs10:
        // dvs10 / dvs11 — the negative dividend: complement the high word with the borrow chain
        // (alu_subc, whose borrow-in is the previous subtract's C — that is what carries through the
        // thirty-two bits), then the overflow test against the complemented value.
        //
        // dvs10 (0c2)  m_alue = m_aluo; alu_subc(high16(m_da[rx]), 0x0000)                            2
        _alue = _aluo;
        Alu(AluRow.R1, AluColumn.Three, High16(dividend), 0);
        await IdleAsync();

        // dvs11
        // dvs11 (177)  set_16l(m_at, m_aluo); alu_sub(m_alub, m_aluo); sr_nzvc()                      2
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.Two, _alub, _aluo);
        await IdleAsync();

    dvs08:
        // dvs08 — the borrow is the overflow verdict, exactly as in DIVU: no borrow means the quotient
        // will not fit, and the exit is dvuma's (N and V, register untouched).
        //
        // dvs08 (216)  m_t = m_isr & SR_C; alu_and(m_at, 0xffff); sr_nzvc()                           2
        flag = Branch(BranchCondition.C).Level;
        Alu(AluRow.R1, AluColumn.One, at, 0xFFFF);
        await IdleAsync();
        if (!flag)
        {
            // dvumz — the quotient does not fit, so the loop never runs: the die restores the adder
            // from its latch in this state (`m_au = m_pc + 2`) and reads at the latched position, which
            // is why this exit is one state, not the loop's tail
            //
            // dvumz (2d5)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                                0
            AuEqualsAt();
            goto dvuma;
        }

    dvs09:
        // dvs09 — the loop's shift, 0 in at the bottom: entered from dvs08 with the first bit, and from
        // dvs0f after a restore, so it is the same "bring down a bit" state DIVU calls dvum5. Its
        // `m_au = m_au - 1` is the counter's step — the adder, counting down from the field register's
        // constant plus one.
        //
        // dvs09 (295)  m_au = m_au - 1; alu_sla0(m_aluo)                                              2
        AuMinusOne();
        Alu(AluRow.R1, AluColumn.Four, _aluo);
        await IdleAsync();

    dvs0c:
        // dvs0c — the comparison: remainder's high half minus divisor, the pre-subtract remainder copied
        // into the working register, and the counter's zero test (`!(m_au & 0x3f)`, the six low bits —
        // the adder is shaped like a small address) as the last bit's exit.
        //
        // dvs0c (2d6)  m_t = !(m_au & 0x3f); set_16l(m_at, m_aluo); alu_sub(m_alub, m_aluo)
        //              sr_nzvc()                                                                      2
        flag = Branch(BranchCondition.Auz).Level;
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.Two, _alub, _aluo);
        await IdleAsync();
        if (flag)
        {
            goto dvs0e;
        }

        goto dvs0d;

    dvs0d:
        // dvs0d — the borrow test that DIVU calls dvumb: a borrow sends the loop to the restore state
        // (dvs0f), no borrow to the shift that brings in a 1 (dvs0a).
        //
        // dvs0d (3ed)  m_t = m_isr & SR_C                                                             2
        flag = Branch(BranchCondition.C).Level;
        await IdleAsync();
        if (flag)
        {
            goto dvs0f;
        }

        goto dvs0a;

    dvs0a:
        // dvs0a — the shift with a 1 at the bottom: the subtraction stood, so this quotient bit is a 1.
        // dvs0a (2d4)  m_au = m_au - 1; alu_sla1(m_aluo)                                              2
        AuMinusOne();
        Alu(AluRow.R1, AluColumn.Six, _aluo);
        await IdleAsync();
        goto dvs0c;

    dvs0f:
        // dvs0f — the restore: the pre-subtract remainder's flags back from the working register, then
        // the 0-in shift at dvs09.
        //
        // dvs0f (294)  alu_and(m_at, 0xffff); sr_nzvc()                                               2
        Alu(AluRow.R1, AluColumn.One, at, 0xFFFF);
        await IdleAsync();
        goto dvs09;

    dvs0e:
        // dvs0e — the division loop is done; the last quotient bit is still to be shifted in, and which
        // way depends on the last comparison's borrow, so the epilogue starts with that branch.
        //
        //   ours: `dvs0e` is stated here, after `dvs0a` and `dvs0f`, because this is where the branch
        //   runs; the listing prints it 26th, between `dvs0d` and `dvs0a`, which is a layout the
        //   execution order does not demand (`#94`: the test reads the `goto`s), so the line stays on
        //   its statement and `--complete` reads 0. The state's own statement is the same carry test as
        //   `dvs0d`'s, at the loop's exit.
        //
        // dvs0e (32d)  m_t = m_isr & SR_C                                                             2
        flag = Branch(BranchCondition.C).Level;
        await IdleAsync();
        if (flag)
        {
            goto dvs12;
        }

        goto dvs13;

    dvs13:
        // dvs13 — the last bit was a 1: the subtraction stands, and its quotient bit is shifted in.
        // dvs13 (254)  set_16l(m_at, m_aluo); alu_sla1(m_aluo)                                        2
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.Six, _aluo);
        await IdleAsync();
        goto dvs14;

    dvs12:
        // dvs12 — the last bit was a 0: restore, and shift in a 0. Its `m_au = m_au - 1` is a *dead*
        // decrement the loop has already left — the counter is not read again — which is why the adder
        // is restored at dvs14 and not at either of these two states.
        //
        // dvs12 (214)  m_au = m_au - 1; alu_sla0(m_aluo)                                              2
        AuMinusOne();
        Alu(AluRow.R1, AluColumn.Four, _aluo);
        await IdleAsync();
        goto dvs14;

    dvs14:
        // dvs14 — the division is over, and the adder gives the position back from its latch before any
        // of the tails reads it: from here every exit (`dvuma`, `dvum4`, `leaa2`) is a closing read at
        // the latched position. The die states the same restore at each tail (`m_au = m_pc + 2`), and
        // one state earlier is the same machine because nothing between writes the adder or the bus.
        //
        // dvs14 (210)  alu_and(high16(m_at), 0xffff); sr_nzvc()                                       2
        AuEqualsAt();
        // the remainder's sign, read off the working register's high word; then the quotient's,
        // read off the dividend's own sign. Those two bits are the whole of the epilogue's decision.
        Alu(AluRow.R1, AluColumn.One, High16(at), 0xFFFF);
        await IdleAsync();

        // dvs15 — `m_alub = m_alue` keeps the quotient in reach (m_alue is where the low half's tail
        // holds it) while the dividend's sign is latched: the remainder must follow the dividend, not the
        // quotient.
        //
        // dvs15 (211)  m_t = m_isr & SR_N; m_alub = m_alue; alu_and(high16(m_da[rx]), 0xffff)
        //              sr_nzvc()                                                                      2
        flag = Branch(BranchCondition.N).Level;
        _alub = _alue;
        Alu(AluRow.R1, AluColumn.One, High16(dividend), 0xFFFF);
        await IdleAsync();
        if (flag)
        {
            goto dvs1d;
        }

        goto dvs16;

    dvs16:
        // dvs16 — positive quotient: copy the remainder's high word down (set_16h(m_at, m_at) is
        // at_hi = at_lo, the value the epilogue works on), re-read the dividend's sign for the
        // remainder's, and branch on it.
        //
        // dvs16 (041)  m_t = m_isr & SR_N; set_16h(m_at, m_at); alu_and(m_alub, 0xffff); sr_nzvc()    2
        flag = Branch(BranchCondition.N).Level;
        at = (at & 0xFFFF) | ((at & 0xFFFF) << 16);            // set_16h(m_at, m_at)
        Alu(AluRow.R1, AluColumn.One, _alub, 0xFFFF);
        await IdleAsync();
        if (flag)
        {
            goto dvs1a;
        }

        goto dvs17;

    dvs1d:
        // dvs1d — negative quotient: the same two fetches, then the other pair of exits.
        // dvs1d (0c1)  m_t = m_isr & SR_N; set_16h(m_at, m_at); alu_and(m_alub, 0xffff); sr_nzvc()    2
        flag = Branch(BranchCondition.N).Level;
        at = (at & 0xFFFF) | ((at & 0xFFFF) << 16);
        Alu(AluRow.R1, AluColumn.One, _alub, 0xFFFF);
        await IdleAsync();
        if (flag)
        {
            goto dvs1e;
        }

        goto dvs1f;

    dvs17:
        // dvs17 — positive quotient, positive dividend: no complement, the result is final. The `if` is
        // on the *remainder's* sign because a zero remainder or a zero quotient takes the other door.
        //
        // dvs17 (04d)  m_aob = m_pc; m_ir = m_irc; m_t = m_isr & SR_N; set_16l(m_at, m_aluo)
        //              m_au = m_pc + 2; alu_and(m_aluo, 0xffff); sr_nzvc()                            0
        flag = Branch(BranchCondition.N).Level;
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.One, _aluo, 0xFFFF);
        if (flag)
        {
            goto dvuma;
        }

        goto leaa2;

    dvs1a:
        // dvs1a / dvs1b — positive quotient, negative dividend: the remainder must be complemented, and
        // a zero remainder is left alone (Z or N sends it to the overflow-checked exit instead).
        //
        // dvs1a (0cd)  alu_sub(m_alub, 0x0000); sr_nzvc()                                             2
        Alu(AluRow.R1, AluColumn.Two, _alub, 0);
        await IdleAsync();

        // dvs1b
        // dvs1b (0ce)  m_t = (m_isr & (SR_Z|SR_N)) != 0; m_alub = m_aluo; set_16l(m_at, m_aluo)
        //              alu_sub(high16(m_at), 0x0000)                                                  2
        flag = Branch(BranchCondition.Nz2).Level;
        _alub = _aluo;
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.Two, High16(at), 0);   // mask 0 — the sign read, no status write
        await IdleAsync();
        if (flag)
        {
            goto dvs1c;
        }

        goto dvum4;

    dvs1f:
        // dvs1f / dvs20 — negative quotient, positive dividend: the quotient's magnitude is final, only
        // the remainder's sign is still to be decided.
        //
        // dvs1f (08a)  m_ir = m_irc; alu_sub(m_alub, 0x0000); sr_nzvc()                               2
        Alu(AluRow.R1, AluColumn.Two, _alub, 0);
        await IdleAsync();

        // dvs20
        // dvs20 (049)  m_aob = m_pc; m_t = (m_isr & (SR_Z|SR_N)) != 0; set_16l(m_at, m_aluo)
        //              m_au = m_pc + 2; alu_and(m_aluo, 0xffff); sr_nzvc()                            0
        flag = Branch(BranchCondition.Nz2).Level;
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.One, _aluo, 0xFFFF);
        if (flag)
        {
            goto leaa2;
        }

        goto dvuma;

    dvs1e:
        // dvs1e — negative quotient, negative dividend: both complement, so the quotient is the
        // magnitude and the remainder keeps the dividend's (negative) sign.
        //
        // dvs1e (0ca)  m_t = m_isr & SR_N; m_alub = m_aluo; set_16l(m_at, m_aluo)
        //              alu_sub(high16(m_at), 0x0000)                                                  2
        flag = Branch(BranchCondition.N).Level;
        _alub = _aluo;
        at = Set16L(at, (ushort)(_aluo));
        Alu(AluRow.R1, AluColumn.Two, High16(at), 0);   // mask 0 — the sign read, no status write
        await IdleAsync();
        if (flag)
        {
            goto dvum4;
        }

        goto dvs1c;

    dvs1c:
        // dvs1c — the remainder's complement into the high word (the low word already holds the
        // quotient), then leaa2.
        //
        //   ours: `dvs1c` closes the method but is the listing's last state (43rd); `leaa2` (41st) and
        //   `dvum4` (42nd) are the shared tails both divisions expand, printed after it here. That is a
        //   tail's second home, not an inversion the execution order demands, so the line stays on its
        //   statement and `--complete --op 81c0` reads 0.
        //
        // dvs1c (251)  m_aob = m_pc; m_ir = m_irc; set_16h(m_at, m_aluo); m_au = m_pc + 2
        //              alu_and(m_alub, 0xffff); sr_nzvc()                                             0
        at = (at & 0x0000FFFF) | (_aluo << 16);
        Alu(AluRow.R1, AluColumn.One, _alub, 0xFFFF);
        goto leaa2;

    dvum4:
    dvuma:
        // dvum4 / dvuma — the overflow exit, shared with DIVU: N and V (alu_over), Z and C cleared, the
        // register untouched, then the closing read. Every path to it costs the same two clocks, which is
        // why the corpus's shortest DIVS records sit just above their shortest DIVU ones.
        //
        //   ours: `dvum4` and `dvuma` are the pair DIVU's overflow block describes — `b`'s statements
        //   with `m_pc`'s position, and `mmrw3`'s read with `alu_over` fused — and this tree spends
        //   `TrailingFetchAsync` for both exits, here as there.
        //
        // dvum4 (2d1)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                                    0
        // dvuma (0e6)  m_ird = m_ir; alu_over(0x0000); sr_nzvc(); read at m_aob                       4
        Alu(AluRow.R1, AluColumn.Five, 0);                // dvuma — alu_over(0x0000), sr_nzvc
        await TrailingFetchAsync();
        return;

    leaa2:
        // leaa2 — the working register read whole is the result: quotient in the low word, remainder in
        // the high, written in one go (which is why DIVS's destination is never half-written the way
        // DIVU's is), then the closing read.
        //
        // leaa2 (066)  m_ird = m_ir; m_da[rx] = m_at; m_au = m_pc + 2; read at m_aob                  4
        SetD(rx, at);
        await TrailingFetchAsync();
    }

    /// <summary>
    /// "raises exception 6 if Dn is negative or above the bound, and sets N to say which" (§5.5).
    /// CHK — <c>chkm1</c>/<c>chkr1</c>, <c>chkr2</c>, then <c>chkr3</c> or the trap (vector 6), then
    /// <c>chkr4</c>'s closing read. `CHK <ea>,Dn` traps when the signed value in Dn is outside
    /// 0 … bound — and the two tests that decide it are the whole instruction.
    /// </summary>
    /// <remarks>
    /// <para>The first test is one signed subtract, <c>bound − value</c>: N or V means the value is out of
    /// range — N because the result went negative (the value is above the bound), V because the true
    /// difference did not fit in sixteen bits (a value far below zero against a large bound). Those two
    /// flags do not catch every negative value (a slightly negative one against a small bound subtracts
    /// cleanly to a positive result), and that is exactly why there is a second test: <c>chkr2</c> reads
    /// the value's own sign, and a negative value traps there. So the two comparisons partition the
    /// range, and the flags the instruction *leaves* are the second one's — <b>N and Z from the value,
    /// V and C cleared</b>, X untouched.</para>
    /// <para>Six clocks clean and four on the trap path: <c>chkr2</c> branches straight to <c>trap1</c>,
    /// so the trap never runs <c>chkr3</c>. Charging three states on both paths made 924 records two
    /// clocks long, and the old table's flat six was the same error from the other side.</para>
    /// <para><b>And this family has no loop, so `B1` has nothing to convert here.</b> The listing is
    /// <c>chkr1</c>, <c>chkr2</c>, then <c>chkr3</c> (clean) or <c>trap1</c> — four states and no
    /// counter. Its adder traffic is a net-zero transfer pair: <c>chkr1</c> steps it down one word
    /// (<c>m_au = m_au - 2</c>) and <c>chkr2</c> takes the fetch-state copy and steps it back
    /// (<c>m_pc = m_au; m_au = m_au + 2</c>), which is the counter the trap's frame is built from.
    /// Our script expresses no adder arithmetic at all and the frame's counter is the fetch state's own
    /// declaration (<see cref="FrameSavesFirstExtensionWord"/>), which the corpus measures directly: 2 500/2 500 state and exact-clock, with **both** paths present —
    /// 1 447 records carry vector 6 (the trap) and 1 053 vector 3 (an address error on a memory
    /// operand), so CHK's trap path is <em>not</em> latent, unlike the trace exception's.</para>
    /// </remarks>
    async SimTask CheckAsync(ushort op)
    {
        int rx = (op >> 9) & 0x7;
        int mode = FtuMode;
        int reg = FtuRegister;

        FrameSavesFirstExtensionWord();

        uint? operand = await ReadWordSourceAsync(mode, reg);
        if (operand is null)
        {
            return;
        }

        uint value = _d[rx] & 0xFFFF;

        // The script, in the listing's order (`microcode-walk.py --op 4180` — the `Dn` source form; every
        // other form's bound is the addressing class's read above, `ReadWordSourceAsync`).
        //
        //   ours: no adder arithmetic, which is `chkr1`'s `m_au = m_au - 2` and `chkr2`'s `m_pc = m_au;
        //   m_au = m_au + 2` — a net-zero transfer pair, and the trap's frame counter is the fetch
        //   state's declaration above. And
        //   the two source classes are one state each: a data register's bound is `chkr1`, which reads
        //   `m_da[ry]`; every other form's arrives in `m_dbin` from the addressing class's read above
        //   (`ReadWordSourceAsync`, `adrw2`), which is `chkm1` — the same state with the operand's home
        //   changed, so both lines sit above the one ALU call. The corpus's CHK file measures the pair
        //   directly: 2 500/2 500 state and exact-clock, both paths present (1 447 records vector 6,
        //   1 053 vector 3).
        //
        // chkm1 (151)  m_alub = m_da[rx]; m_au = m_au - 2; alu_sub(m_da[rx], m_dbin); sr_nzvc()       2
        // chkr1 (152)  m_alub = m_da[rx]; m_au = m_au - 2; alu_sub(m_da[rx], m_da[ry]); sr_nzvc()     2
        _alub = value;
        AluSub16(value, operand.Value & 0xFFFF);
        SrNzvc();
        await IdleAsync();

        // chkr2 (153)  m_t = !(m_isr & (SR_V|SR_N)); m_pc = m_au; m_au = m_au + 2;
        //              alu_and(m_alub, 0xffff); sr_nzvc()                                             2
        bool outOfRange = !Branch(BranchCondition.Nv).Level;
        AluAnd16(_alub, 0xFFFF);                // chkr2 — row 6's width pass, still a primitive
        SrNzvc();
        await IdleAsync();

        //   ours: the trap path is the exception entry's code, not this method's — `Decode.Vector(op)`,
        //   which `chkr2`'s branch below and `chkr3`'s sign test both call — so its states are pasted once
        //   here, in the listing's order, rather than expanded by CHK. The entry closes on the handler's
        //   fetch, the pair `b`/`mmrw3` (`RefillAsync`'s second half, named there), and `chkr4` below is
        //   the in-range path's own `b` — the same four statements, uncharged — whose read is that same
        //   pair.
        //
        // trap1 (1d0)  m_ftu = m_sr; m_au = m_pc - 2                                                  2
        // trap2 (347)  m_sr = (m_sr & ~SR_T) | SR_S; update_user_super(); update_interrupt();
        //              m_au = m_da[16] - 2; alu_and(m_pc, 0xffff)                                     2
        // trap3 (3c2)  m_aob = m_au; m_dbout = m_aluo; m_au = m_au - 4; alu_and(m_ftu, 0xffff);
        //              write m_dbout at m_aob                                                         4
        // trap4 (360)  m_aob = m_au; m_dbout = m_aluo; debugger_exception_hook(0x06);
        //              m_da[16] = m_au; m_ftu = 0x0018; m_au = m_au + 2;
        //              alu_and(high16(m_pc), 0xffff); write m_dbout at m_aob                          4
        // trap5 (0ef)  m_aob = m_au; m_dbout = m_aluo; m_at = ext32(m_ftu); m_au = m_au - 4;
        //              alu_and(m_alub, 0xffff); write m_dbout at m_aob                                4
        // trap6 (367)  m_aob = m_at; m_pc = m_at; m_au = m_at + 2; read at m_aob                      4
        // trap7 (11a)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob            4
        // trap8 (2b7)  m_aob = merge_16_32(high16(m_at), m_dbin);
        //              m_au = merge_16_32(high16(m_at), m_dbin) + 2; read at m_aob                    4
        // trap9 (11c)  (no statement of its own: the `n 2` the vector's read is followed by)          2
        if (outOfRange)
        {
            RaiseException((int)Decode.Vector(op));   // chkr2 branches straight to the trap
            return;
        }

        // chkr3 (110)  m_t = m_isr & SR_N                                                             2
        bool negative = Branch(BranchCondition.N).Level;
        await IdleAsync();
        if (negative)
        {
            RaiseException((int)Decode.Vector(op));
            return;
        }

        // chkr4 (150)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2                       0
        await TrailingFetchAsync();                           // chkr4 — the closing read
    }

    // =============================================================================================
    // Line E: the shifts and rotates — eight scripts over one state set
    // =============================================================================================
    //
    // The register forms' states are one set named for the whole family — `srrw1`/`sriw1` (the count's
    // two homes), `srrw2`, `srrw3`, `nbcr3` for byte and word, `srrl1`…`srrl5` for long — and the ROM
    // changes only the ALU's text under them: `srrw3` is `alu_asr` for `ASR` and `alu_lsr` for `LSR`.
    // A state may be named once in a method, so the text's owner is the method's owner (`bcsr2`'s rule,
    // one family over): eight methods, whose bodies differ in the **row** they hand the matrix and in
    // nothing else (`AluRow.R2` is `ASR`'s, `R3` `ASL`'s, `R4` `LSL`'s, `R5` `LSR`'s, `R8` `ROXR`'s,
    // `R9` `ROL`'s, `R10` `ROR`'s, `R11` `ROXL`'s — the PLA's answer, `Decode.AluRowOf`).
    //
    // The clock structure is the listing's. The register form's one read is `srrw2`/`srrl2` and the run
    // is `srrw3`/`srrl3`, one state per turn — that state repeats, which is where the family's
    // data-dependent clock comes from — with `nbcr3` (byte and word) or `srrl4` + `srrl5` (long)
    // writing back and spending the closing 2. The handler had those clocks as the table's `_own` and no
    // states at all, so the run could not be read against the listing; its bus order was already the
    // listing's (`ClocksAsync(_own, prefetch: true)` issues the read before the charge), and its total is
    // unchanged. Two placements did move: the memory form's `stmw2` issues the closing read before
    // `morw2` writes, where the handler read, wrote and fetched last; and the long form's merge
    // (`srrl4`) is its own state rather than part of the write-back.
    //
    // `ours:`, in all eight — **the matrix's column 4, one place a microcycle, and no whole-count
    // rule at all.** The run is `ShiftRunAsync`: the count in the address adder (`srrw1`/`sriw1`'s
    // `m_au = ext32(m_ftu)` / `ext32(m_da[rx])`), one turn per `!(m_au & 0x3f)`, each turn running the
    // row's column-4 cell on the latch (`Alu(row, AluColumn.Four, _aluo)`) — the listing's
    // `alu_asr`/`alu_lsr`/… plus its `sr_xnzvc` — so the last turn's cell is the instruction's flags
    // and a shift past the width saturates in the latch by itself (that is where `ASR`'s sign keeps
    // coming out and `LSL`'s zeros do). The 2 clocks a turn are the loop state's own idle, one instant
    // per `goto`, so the run costs as many states as the corpus counts, and a count of zero spends
    // none. The width pass that opens each block is column **1** (`srrw2`'s
    // `alu_and(m_da[ry], 0xffff)` with `sr_nzvc`, `alu_andx` on `ROXL`/`ROXR`'s rows so that a zero
    // count leaves `C` holding `X`), and the latch states' `alu_and(high16(m_da[ry]), 0xffff)` is that
    // same cell with the dump's zero mask, uncharged — not repeated as C#.

    /// <summary>
    /// "encoding 1110 CCC D SS I TT RRR" (§5.4).
    /// Line E's dispatcher: the direction is bit 8, and the operation lives in two places — bits 4-3 of a register form and bits 10-9 of a memory one, where bits 5-3 are the EA's mode — so one method reads the line and hands each word to the shift or rotate it names.
    /// Line E's <b>dispatcher</b>: the direction is bit 8, and the operation lives in two places —
    /// bits 4-3 of a register form and bits 10-9 of a memory one, where bits 5-3 are the EA's mode.
    /// </summary>
    SimTask LineEAsync(ushort op)
    {
        bool left = (op & 0x0100) != 0;
        bool memory = (op & 0x00C0) == 0x00C0;
        int kind = memory ? (op >> 9) & 0x3 : (op >> 3) & 0x3;

        switch (kind * 2 + (left ? 1 : 0))
        {
            case 0: return ShiftArithmeticRightAsync(op);
            case 1: return ShiftArithmeticLeftAsync(op);
            case 2: return ShiftLogicalRightAsync(op);
            case 3: return ShiftLogicalLeftAsync(op);
            case 4: return RotateThroughExtendRightAsync(op);
            case 5: return RotateThroughExtendLeftAsync(op);
            case 6: return RotateRightAsync(op);
            default: return RotateLeftAsync(op);
        }
    }

    /// <summary>
    /// "shifts right copying the top bit into the vacated positions: signed divide by 2" (§5.4).
    /// `ASR` — the arithmetic right shift. It is the one kind whose `C` and `X` are not cleared past
    /// the width: the sign keeps propagating, so a run longer than the width leaves the last bit out
    /// equal to the operand's own sign (the cell keeps propagating it, turn after turn). CLK's suite follows the
    /// manual here instead, which is a documented split — 2 673 of its records, and none of MAME's.
    /// </summary>
    async SimTask ShiftArithmeticRightAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R2, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_asr(m_aluo); sr_xnzvc(); read at m_aob                    4
            Alu(AluRow.R2, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R2, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R2, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R2, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R2, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R2, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "shifts left, zeros in at the bottom: multiply by 2" (§5.4).
    /// `ASL` — the arithmetic left shift, the one kind that moves `V`: it is set when the sign changes
    /// at any turn of the run.
    /// </summary>
    async SimTask ShiftArithmeticLeftAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R3, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_asl(m_aluo); sr_xnzvc(); read at m_aob                    4
            Alu(AluRow.R3, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R3, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R3, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R3, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R3, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R3, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "shifts right, zeros in at the top: unsigned divide by 2" (§5.4).
    /// `LSR` — the logical right shift: zeros in at the top, so past the width the last bit out is zero
    /// and `C` and `X` follow it — the rule the arithmetic kind does not share.
    /// </summary>
    async SimTask ShiftLogicalRightAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R5, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_lsr(m_aluo); sr_xnzvc(); read at m_aob                    4
            Alu(AluRow.R5, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R5, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R5, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R5, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R5, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R5, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "shifts left, zeros in at the bottom: unsigned multiply by 2" (§5.4).
    /// `LSL` — the logical left shift: zeros in at the bottom, and `V` is not affected by a logical
    /// shift at all.
    /// </summary>
    async SimTask ShiftLogicalLeftAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R4, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_lsl(m_aluo); sr_xnzvc(); read at m_aob                    4
            Alu(AluRow.R4, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R4, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R4, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R4, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R4, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R4, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "rotates right through X" (§5.4).
    /// `ROXR` — the rotate right through extend: the operand and `X` are one ring of width + 1 bits, so
    /// the run writes `X` itself, and at a count of zero the ring does not turn — `X` stands and `C`
    /// takes its value.
    /// </summary>
    async SimTask RotateThroughExtendRightAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_andx(m_dbin, 0xffff); sr_nzvc()                                        0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R8, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_roxr(m_aluo); sr_xnzvc(); read at m_aob                   4
            Alu(AluRow.R8, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R8, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R8, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R8, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R8, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R8, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "rotates left through X: the bit leaving the top enters X, the old X enters the bottom" (§5.4).
    /// `ROXL` — the rotate left through extend, `ROXR`'s ring the other way: `C` and `X` both follow
    /// the bit that leaves the top, and `V` is cleared.
    /// </summary>
    async SimTask RotateThroughExtendLeftAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_andx(m_dbin, 0xffff); sr_nzvc()                                        0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R11, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_roxl(m_aluo); sr_xnzvc(); read at m_aob                   4
            Alu(AluRow.R11, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R11, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R11, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R11, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R11, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R11, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "rotates right in a ring; X untouched" (§5.4).
    /// `ROR` — the plain rotate right: a ring of width bits with no extend in it, so `X` is untouched
    /// and `C` is the last bit that came round.
    /// </summary>
    async SimTask RotateRightAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R10, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_ror(m_aluo); sr_nzvc(); read at m_aob                     4
            Alu(AluRow.R10, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R10, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R10, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R10, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R10, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asr(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R10, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }

    /// <summary>
    /// "rotates left in a ring of the operand's own size; X untouched" (§5.4).
    /// `ROL` — the plain rotate left: `ROR`'s ring the other way, `X` untouched and `C` the last bit
    /// that came round.
    /// </summary>
    async SimTask RotateLeftAsync(ushort op)
    {
        int reg = FtuRegister;

        if ((op & 0x00C0) == 0x00C0)
        {
            // the memory form: one word, shifted by one. The operand's read is the EA block's
            // (`adrw2` and its class's, named in `ReadSmallEaAsync`), so `sftm1` is the ALU it feeds.
            uint address = await EaAddressAsync(FtuMode, reg, 1);
            if (_busFaulted) return;
            FrameCounterForExtensionShape(FtuMode, reg);

            uint operand = await ReadWordAsync(address);
            if (_busFaulted)
            {
                if (FtuMode != 4)
                {
                    await ChargeAbortedReadAsync();     // the aborting read's own 4 — not -(An)'s
                }

                return;
            }

            // sftm1 (3c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_and(m_dbin, 0xffff); sr_nzvc()                                         0
            _aluWidth = 1;                                     // i=.w, the memory form's word
            Alu(AluRow.R9, AluColumn.One, operand, 0xFFFF);   // sftm1 — alu_and(m_dbin, 0xffff), sr_nzvc

            // stmw2 (304)  m_au = m_at; alu_rol(m_aluo); sr_nzvc(); read at m_aob                     4
            Alu(AluRow.R9, AluColumn.Four, _aluo);                  // stmw2 — the row's shift, one place
            uint shifted = _aluo;
            await TrailingFetchAsync();                 // stmw2 — the fetch lands before the write
            if (_busFaulted) return;

            // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)shifted);   // morw2 — m_au = m_at, the write
            return;
        }

        int size = FtuSize;

        if (size == 2)
        {
            // the long form: the register whole, and the merge at `srrl4`
            // srrl1 (385)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            // sril1 (386)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
            //              alu_and(high16(m_da[ry]), 0xffff)                                          0
            int longCount = (op >> 9) & 0x7;             // the immediate's count, 1-8 (0 means 8)
            if (longCount == 0)
            {
                longCount = 8;
            }

            // srrl2 (387)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
            //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                        4
            _alue = High16(_d[reg]);                    // srrl2 — m_alue = m_aluo, the high word
            _aluWidth = 2;                              // i=.l
            Alu(AluRow.R9, AluColumn.One, _d[reg], 0xFFFF);  // srrl2 — alu_and(m_da[ry], 0xffff), sr_nzvc
            await TrailingFetchAsync();                 // srrl2 — the instruction's one read
            if (_busFaulted) return;

            // srrl3 (2d7)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl32(m_aluo); sr_xnzvc()       2
            await ShiftRunAsync(AluRow.R9, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, longCount);
            // srrl4 (257)  m_alub = m_alue; m_da[ry] = merge_16_32(m_alue, m_aluo)                    2
            uint longResult = Merge16_32(_alue, (ushort)_aluo);   // srrl4 — merge_16_32(m_alue, m_aluo)
            SetD(reg, longResult);                       // srrl4 — both halves merged back
            await IdleAsync();

            // srrl5 (306)  m_ird = m_ir; m_au = m_pc + 2; alu_and(m_alub, 0xffff); sr_nz_u()          2
            _aluWidth = 1;                              // the closing pass is alu_and's word form
            Alu(AluRow.R9, AluColumn.One, _alue, 0xFFFF, finish: true);   // srrl5 — sr_nz_u on the high word
            await IdleAsync();                          // srrl5 — the shape's closing 2
            return;
        }

        // srrw1 (381)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_ftu)
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        // sriw1 (382)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_da[rx])
        //              alu_and(high16(m_da[ry]), 0xffff)                                              0
        int count = (op >> 9) & 0x7;                   // the immediate's count, 1-8 (0 means 8)
        if (count == 0)
        {
            count = 8;
        }

        uint value = _d[reg] & SizeMask(size);

        // srrw2 (383)  m_t = !(m_au & 0x3f); m_alue = m_aluo; m_au = m_au - 1
        //              alu_and(m_da[ry], 0xffff); sr_nzvc(); read at m_aob                            4
        _aluWidth = size;                              // i=.b or i=.w
        Alu(AluRow.R9, AluColumn.One, value, 0xFFFF);   // srrw2 — alu_and(m_da[ry], 0xffff), sr_nzvc
        await TrailingFetchAsync();                     // srrw2 — the instruction's one read
        if (_busFaulted) return;

        // srrw3 (2d3)  m_t = !(m_au & 0x3f); m_au = m_au - 1; alu_asl(m_aluo); sr_xnzvc()             2
        await ShiftRunAsync(AluRow.R9, (op & 0x0020) != 0 ? (int?)((op >> 9) & 0x7) : null, count);
        uint result = _aluo;

        // nbcr3 (253)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2                       2
        SetD(reg, result, size);
        await IdleAsync();                              // nbcr3 — the shape's closing 2
    }


    // =============================================================================================
    // MOVEM — four listings over one walk: the mask, the class's address block, and PREN's turns
    // =============================================================================================
    //
    // `MOVEM` is four scripts wearing one mnemonic, and each is the same three parts: a latch that
    // takes the list out of the queue, the class's address block, and then a walk of **one register
    // per state**. The walk's carrier is the encoder `PREN` — the list itself, whose lowest set line
    // is the turn's register and which loses that line every turn (`LoadPren`/`StepPren` in
    // M68000.ControlStores.cs) — so nothing counts and `PrenEmpty` *is* the exit test (`m_t =
    // !m_movemr`). The register a line names is `m_da[m_movems]`: `D0`–`D7` for lines 0–7 and
    // `A0`–`A7` above them, `map_sp` on the stack pointer included.
    //
    //   ours: the mask costs no bus cycle — it is the word the decoder prefetched (`m_movemr =
    //   m_dbin`), and `FetchAsync` is its pop. A class's first *read* (a displacement, an index word,
    //   an absolute address) is that same pop's own refill, so **one call expands two states** and
    //   each class's block says which; `BeginFetchState` is a state's `m_pc = m_au`; and `_au` names
    //   the word the instruction consumes next, so a state's `m_au = m_au + 2` is a `FetchAsync`.
    //   `m_at`/`m_aob` are the address register and the bus address buffer, and a state's own charge
    //   is its bus cycle (4) or its idle run (the indexed class's 2). An aborted transfer pays the
    //   state's own 4 as well as `Cycle`'s (`ChargeAbortedReadAsync`), which is the one charge the
    //   corpus's faulting records pin.
    //
    // **What the port moves.** The handler issued the transfer's own prefetch (`PrefetchAsync`)
    // before the walk, so the instruction's closing read landed *before* the first store: a
    // `MOVEM.l #,(A0)` read both of its words up front and then wrote 22, where the reference reads
    // its trailing word, writes, and reads the closing one last (`stmr2` … `mmrw2`+`mmrw3`, and
    // `popm1` … `popm6`+`mmrw3` for a load). The **counts** do not move — five thousand records stay
    // exact on both columns — and the *instants* do, which is why `--trace` and the folds, not the
    // corpus, are this port's verdict (references/comments-pass.md §6).

    /// <summary>
    /// "A mode switch copies nothing — it renames A7" (§1.3).
    /// The register an encoder line names: D0–D7 for lines 0–7, A0–A7 above them.
    /// </summary>
    uint MovemRegister(int line) => line < 8 ? _d[line] : GetA(line - 8);

    /// <summary>
    /// "the mask is a word: bit 0 = D0 … bit 7 = D7, bit 8 = A0 … bit 15 = A7" (§5.1).
    /// `m_da[m_movems] = …` — the same line, written (`map_sp` on the stack pointer).
    /// </summary>
    void SetMovemRegister(int line, uint value)
    {
        if (line < 8)
        {
            SetD(line, value);
        }
        else
        {
            SetA(line - 8, value);
        }
    }

    /// <summary>
    /// "copies any chosen set of registers to or from consecutive memory words or longs" (§5.1).
    /// Registers → memory (`movem &lt;list&gt;,&lt;ea&gt;`), every class but `-(An)`: the mask, the
    /// class's address block, the walk (`stmr5` a word a turn, `stmr4`+`stmr6` a long), then
    /// `mmrw2`'s closing latch and the instruction's closing read.
    /// </summary>
    async SimTask MovemStoreAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        // register-direct, `(An)+` and the PC-relative/immediate forms do not exist in this
        // direction — `movem <list>,(An)+` (0x48D8/0x48F8) is illegal on the part, and MAME's decode
        // table has no entry for it. The test comes **before** the mask's fetch because the part
        // decodes the opcode first: an illegal form raises the exception with no extension word read.
        // Unreachable since `#81` — the decode answers `Illegal` outside this set and the dispatch
        // traps at the decode — and kept as the record of what the part refuses (the ROM's own
        // `state_illegal_df`).
        if (mode is 0 or 1 or 3 || (mode == 7 && reg >= 2))
        {
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (mode == 4)
        {
            await MovemPredecrementAsync(op);
            return;
        }

        // the bank's size answer — MOVEM's bit 6 (word/long), not the encoding's size code
        int size = Decode.OperandSize(op);

        ushort mask;
        uint address;

        switch (mode)
        {
            case 2:                                            // (An) — stmr1 + stmr2
            {
                //   ours: `stmr1`'s latch and `stmr2`'s read are one `FetchAsync` — the pop takes the
                //   queue's word and the refill reads the word behind it.
                // stmr1 (3a0)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2       0
                // stmr2 (323)  m_t = !m_movemr; m_pc = m_au; m_au = m_da[ry]; read at m_aob
                //              step_movem()                                                           4
                mask = await FetchAsync();
                if (_busFaulted) return;
                address = GetA(reg);
                break;
            }

            case 5:                                            // (d16,An) — stmd1..stmd3
            {
                // stmd1 (1f1)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                //              m_au = m_au + 2; read at m_aob                                         4
                mask = await FetchAsync();
                if (_busFaulted) return;
                // stmd2 (3c9)  m_aob = m_au; m_at = ext32(m_dbin); m_au = m_au + 2                    0
                // stmd3 (322)  m_t = !m_movemr; m_pc = m_au; m_au = m_da[ry] + ext32(m_dbin)
                //              read at m_aob; step_movem()                                            4
                short displacement = (short)await FetchAsync();
                if (_busFaulted) return;
                address = GetA(reg) + (uint)displacement;
                break;
            }

            case 6:                                            // (d8,An,Xn) — stmx1..stmx5
            {
                // stmx1 (325)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 4
                //              read at m_aob                                                          4
                mask = await FetchAsync();
                if (_busFaulted) return;
                // stmx2 (326)  m_pc = m_au; set_16l(m_at, m_dbin); m_au = m_au - 2; alu_ext(m_dbin)   2
                await IdleAsync();                             // stmx2 — the index arithmetic's 2 clocks
                // stmx3 (02f)  m_aob = m_au; m_t = m_irc & 0x0800; m_au = m_da[ry] + ext32(m_aluo)    0
                // stmx4 (138)  m_t = !m_movemr; m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au
                //              read at m_aob; step_movem()                                            4
                // stmx5 (1f8)  m_t = !m_movemr; m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob
                //              step_movem()                                                           4
                ushort index = await FetchAsync();
                if (_busFaulted) return;
                address = GetA(reg) + (uint)ExtensionDisplacement(index) + IndexValue(index);
                break;
            }

            default:                                           // mode 7 — the two absolute classes
            {
                if (reg == 0)
                {
                    // smaw1 (1ed)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                    //              m_au = m_au + 2; read at m_aob                                     4
                    mask = await FetchAsync();
                    if (_busFaulted) return;
                    //   ours: `smaw3`, this class's trailing read, is named once in the long class
                    //   below — the ROM keeps one copy of the state and both listings use it.
                    //
                    // smaw2 (3c1)  m_aob = m_au; m_at = ext32(m_dbin); m_au = m_au + 2                0
                    address = Ext32(await FetchAsync());
                    if (_busFaulted) return;
                }
                else
                {
                    // smal1 (1e5)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                    //              m_au = m_au + 2; read at m_aob                                     4
                    mask = await FetchAsync();
                    if (_busFaulted) return;
                    // smal2 (112)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob4
                    ushort high = await FetchAsync();
                    if (_busFaulted) return;
                    // smal3 (305)  m_aob = m_au; set_16l(m_at, m_dbin); m_au = m_au + 2               0
                    // smaw3 (04b)  m_t = !m_movemr; m_pc = m_au; m_au = m_at; read at m_aob
                    //              step_movem()                                                       4
                    ushort low = await FetchAsync();
                    if (_busFaulted) return;
                    address = Merge16_32(high, low);
                }

                break;
            }
        }

        //   ours: every class has one state that is `m_pc = m_au` — `stmr2` for `(An)`, `stmd3`, the
        //   indexed class's `stmx2`, and `smaw1`/`smaw3` for the absolutes — and it is the fetch state
        //   the exception logic reads a fault by, so it is set here, once, after the block.
        BeginFetchState();

        // the walk: one register a turn, the address rising by the transfer's own width. `stmr5`
        // (0a5) is the word form's single write and `stmr4`/`stmr6` the long form's high-then-low
        // pair — `m_dbout = m_da[m_movems]` takes the register's low word on the bus, which is why
        // the long form writes `high16` first.
        LoadPren(mask);
        while (!Branch(BranchCondition.Enl).Level)
        {
            int line = StepPren();

            if (size == 2)
            {
                // stmr4 (0e5)  m_aob = m_au; m_dbout = high16(m_da[m_movems]); m_au = m_au + 2
                //              write m_dbout at m_aob                                                 4
                await WriteWordAsync(address, (ushort)(MovemRegister(line) >> 16));
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted store's own 4
                    return;
                }

                address += 2;

                // stmr6 (0ad)  m_aob = m_au; m_t = !m_movemr; m_dbout = m_da[m_movems]
                //              m_au = m_au + 2; write m_dbout at m_aob; step_movem()                  4
                await WriteWordAsync(address, (ushort)MovemRegister(line));
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted store's own 4
                    return;
                }

                address += 2;
                continue;
            }

            // stmr5 (0a5)  m_aob = m_au; m_t = !m_movemr; m_dbout = m_da[m_movems]; m_au = m_au + 2
            //              write m_dbout at m_aob; step_movem()                                       4
            await WriteWordAsync(address, (ushort)MovemRegister(line));
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted store's own 4
                return;
            }

            address += 2;
        }

        //   ours: the closing read is `TrailingFetchAsync`'s, where `mmrw3` is named, and `mmrw2`'s
        //   `m_aob = m_pc` is the address it derives — so the read lands **after** the last store.
        //
        // mmrw2 (025)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                        0
        // mmrw3 (34c)  m_ird = m_ir; read at m_aob                                         4
        await TrailingFetchAsync();
    }

    /// <summary>
    /// "with −(An) each register is written at An −= size before the write, so the frame ends up
    /// in ascending order and An points at its base" (§5.1).
    /// Registers → memory through `-(An)`, <b>two methods</b>: the word form is the ROM's
    /// `movem_w_listp_pais` (`push5 (083)` writes its only word) and the long form's `movem_l_listp_pais`
    /// keeps a copy of the same state under a second address (`push5 (21f)` writes the high word after
    /// `push4`'s low one) — so a state named once per method means one method per listing, the shifts'
    /// ruling one family over.
    /// </summary>
    async SimTask MovemPredecrementAsync(ushort op)
    {
        if (Decode.OperandSize(op) == 2)
        {
            await MovemPredecrementLongAsync(op);
            return;
        }

        int reg = FtuRegister;

        // push1 (3a4)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2               0
        ushort mask = await FetchAsync();
        if (_busFaulted) return;

        //   ours: this class has **no** idle clock — the die's decrement is `push2`'s own address
        //   arithmetic and the ROM's footer reads "0 idle states" — so its 2 reads are the mask's and
        //   the closing one's, and nothing is charged between them.
        //
        // push2 (21e)  m_t = !m_movemr; m_pc = m_au; m_at = m_da[ry]; m_au = m_da[ry] - 2
        //              read at m_aob; step_movem_predec()                                             4
        BeginFetchState();
        uint address = GetA(reg) - 2;
        LoadPren(mask);

        while (!Branch(BranchCondition.Enl).Level)
        {
            int line = StepPrenReversed();                     // `r ^ 0xf`: line 0 is A7

            // push5 (083)  m_aob = m_au; m_t = !m_movemr; m_dbout = m_da[m_movems]; m_at = m_au
            //              m_au = m_au - 2; write m_dbout at m_aob; step_movem_predec()               4
            await WriteWordAsync(address, (ushort)MovemRegister(line));
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted store's own 4
                return;
            }

            address -= 2;
        }

        //   ours: `push3`'s `m_da[ry] = m_at` is the commit, and it lands only when every store did —
        //   `m_at` is the last write's address, so `An` ends one width above it, exactly.
        //
        // push3 (043)  m_aob = m_pc; m_ir = m_irc; m_da[ry] = m_at; m_au = m_pc + 2                   0
        SetA(reg, address + 2);
        await TrailingFetchAsync();                            // mmrw3 — the closing read
    }

    /// <summary>
    /// "with −(An) each register is written at An −= size before the write, so the frame ends up
    /// in ascending order and An points at its base" (§5.1).
    /// The long form of `-(An)`: `push4` writes the register's **low** word at the higher address and
    /// `push5` the high one below it — memory still reads high-then-low, but the access order is
    /// inverted, which is why an odd base faults on the low word at `A − 2`.
    /// </summary>
    async SimTask MovemPredecrementLongAsync(ushort op)
    {
        int reg = FtuRegister;

        // push1 (3a4)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2               0
        ushort mask = await FetchAsync();
        if (_busFaulted) return;

        //   ours: as the word form's — no idle clock, and `push2`'s read is the trailing fetch.
        //
        // push2 (21e)  m_t = !m_movemr; m_pc = m_au; m_at = m_da[ry]; m_au = m_da[ry] - 2
        //              read at m_aob; step_movem_predec()                                             4
        BeginFetchState();
        uint address = GetA(reg) - 2;
        LoadPren(mask);

        while (!Branch(BranchCondition.Enl).Level)
        {
            int line = StepPrenReversed();                     // `r ^ 0xf`: line 0 is A7

            // push4 (0c3)  m_aob = m_au; m_dbout = m_da[m_movems]; m_at = m_au; m_au = m_au - 2
            //              write m_dbout at m_aob                                                     4
            await WriteWordAsync(address, (ushort)MovemRegister(line));
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted store's own 4
                return;
            }

            address -= 2;

            // push5 (21f)  m_aob = m_au; m_t = !m_movemr; m_dbout = high16(m_da[m_movems])
            //              m_at = m_au; m_au = m_au - 2; write m_dbout at m_aob; step_movem_predec()  4
            await WriteWordAsync(address, (ushort)(MovemRegister(line) >> 16));
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted store's own 4
                return;
            }

            address -= 2;
        }

        //   ours: the commit is the word form's — the last store's address, one width above `An`.
        //
        // push3 (043)  m_aob = m_pc; m_ir = m_irc; m_da[ry] = m_at; m_au = m_pc + 2                   0
        SetA(reg, address + 2);
        await TrailingFetchAsync();                            // mmrw3 — the closing read
    }

    /// <summary>
    /// "loading with word size sign-extends each register to 32 bits" (§5.1).
    /// Memory → registers (`movem &lt;ea&gt;,&lt;list&gt;`), every class but `(An)+`: the mask, the
    /// class's address block, the first register's read, the walk, then `mmaw2`'s latch and the
    /// closing read. A load reads **one word ahead** of the list — the state that publishes a
    /// register also starts the next read — so a clean transfer ends with one discarded read past the
    /// last register, which is the whole of its clock.
    /// </summary>
    async SimTask MovemLoadAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        // `-(An)`, the register-direct forms and the immediate form do not exist in this direction;
        // the test comes before the mask's fetch, as in the store direction. Unreachable since `#81`
        // — the decode answers `Illegal` outside the arm's set (the class list *and* the encoding's
        // `1s`) and the dispatch traps at the decode — and kept as the record of what the part
        // refuses.
        if (mode is 0 or 1 or 4)
        {
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (mode == 3)
        {
            await MovemPostIncrementAsync(op);
            return;
        }

        int size = Decode.OperandSize(op);          // MOVEM's bit 6, not the encoding's size code

        // MAME's two PC-relative classes (`movem_l_dpc_list`, `movem_l_axpc_list`) set
        // `m_base_ssw = SSW_PROGRAM | SSW_R` for the address's states and never reset it, so the
        // transfer's own reads carry the instruction stream's status — a fault there records a
        // *program* access in the frame's status word (corpus 0x4CF2, not the data 0x4CF1), which is
        // 73 records. It is not a fetch: the saved counter does not move. Their base is the counter,
        // which is `ConsumedAddress` here (`m_pc`'s own substitution, M68000.ControlStores.cs).
        bool programBus = mode == 7 && reg is 2 or 3;

        ushort mask;
        uint address;

        switch (mode)
        {
            case 2:                                            // (An) — ldmr1, then ldmr2
            {
                // ldmr1 (127)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2
                //              read at m_aob                                                          4
                mask = await FetchAsync();
                if (_busFaulted) return;
                address = GetA(reg);
                break;
            }

            case 5:
            case 7 when reg == 2:                              // (d16,An) and (d16,PC) — ldmd1..ldmd4
            {
                // ldmd1 (1fd)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                //              m_au = m_au + 2; read at m_aob                                         4
                mask = await FetchAsync();
                if (_busFaulted) return;
                // ldmd2 (2f6)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]                          0
                // ldmd3 (276)  m_at = m_au; m_au = m_pc + 4; read at m_aob                            4
                short displacement = (short)await FetchAsync();
                if (_busFaulted) return;
                address = (programBus ? ConsumedAddress : GetA(reg)) + (uint)displacement;
                break;
            }

            case 6:
            case 7 when reg == 3:                              // (d8,An,Xn) and (d8,PC,Xn)
            {
                // ldmx0 (1f5)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                //              m_au = m_au + 2; read at m_aob                                         4
                mask = await FetchAsync();
                if (_busFaulted) return;
                // ldmx1 (027)  alu_ext(m_dbin)                                                        2
                await IdleAsync();                             // ldmx1 — the index arithmetic's 2 clocks
                // ldmx2 (02b)  m_aob = m_au; m_t = m_irc & 0x0800; m_au = m_da[ry] + ext32(m_aluo)    0
                // ldmx3 (021)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob          4
                // ldmx4 (0e1)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob                 4
                ushort index = await FetchAsync();
                if (_busFaulted) return;
                // ldmx5 (02e)  m_aob = m_au; m_at = m_au; m_au = m_pc + 4; alu_and(m_dbin, 0xffff)    0
                address = (programBus ? ConsumedAddress : GetA(reg))
                    + (uint)ExtensionDisplacement(index) + IndexValue(index);
                break;
            }

            default:                                           // mode 7 — the two absolute classes
            {
                if (reg == 0)
                {
                    // lmaw1 (1f9)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                    //              m_au = m_au + 2; read at m_aob                                     4
                    mask = await FetchAsync();
                    if (_busFaulted) return;
                    // lmaw2 (30e)  m_aob = m_au; m_dt = ext32(m_dbin); m_au = m_au + 2; read at m_aob 4
                    address = Ext32(await FetchAsync());
                    if (_busFaulted) return;
                }
                else
                {
                    // lmal1 (1e9)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin
                    //              m_au = m_au + 2; read at m_aob                                     4
                    mask = await FetchAsync();
                    if (_busFaulted) return;
                    // lmal2 (0af)  m_aob = m_au; set_16h(m_dt, m_dbin); m_au = m_au + 2; read at m_aob4
                    ushort high = await FetchAsync();
                    if (_busFaulted) return;
                    // lmal3 (0ee)  m_aob = m_au; m_pc = m_au; set_16h(m_at, m_dbin)
                    //              set_16l(m_dt, m_dbin); m_au = m_au + 2; read at m_aob              4
                    ushort low = await FetchAsync();
                    if (_busFaulted) return;
                    address = Merge16_32(high, low);
                }

                break;
            }
        }

        //   ours: the class's `m_pc = m_au` state (`ldmr1`, `ldmd1`, `ldmx0`, `lmaw1`, `lmal1`) is
        //   this fetch state, and the first register's read follows it.
        BeginFetchState();

        // The two indexed shapes are the one class whose operand fault finds the die's counter still on
        // the index extension word: MAME's `m_pc` has already moved on (its `ldmx4` read is the word
        // past it), and the referee stacks `instruction + 4` against MAME's `+ 8` on all 306 of them
        // (`tests/680x0/CONFORMANCE.md` §3, #72). The declaration has to be here, after
        // `BeginFetchState`, because that state's `m_pc = m_au` is unconditional and would overwrite
        // one made inside the switch. The word named is the instruction's last: the opcode and the
        // mask are the four bytes behind it.
        if (mode == 6 || (mode == 7 && reg == 3))
        {
            FrameSavesOnFetch(_at + 4);
        }

        // `m_movemr = m_dbin`: the list lives in the encoder for the whole transfer, and the first
        // line it answers is the first-read block's below
        LoadPren(mask);

        // the first register's read: `ldmr2` for the (An) and the two absolute classes, `ldmd4` and
        // `ldmx6` for the two whose address block ends on it — alternatives, each with its own name,
        // and the read they share is one call's.
        int line;
        ushort word;

        if (mode == 2 || (mode == 7 && reg <= 1))
        {
            // ldmr2 (111)  m_aob = m_da[ry]; m_t = !m_movemr; m_pc = m_au; m_at = m_da[ry]
            //              m_au = m_da[ry] + 2; read at m_aob; step_movem()                           4
            word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted read's own 4
                return;
            }

            line = StepPren();
        }
        else if (mode == 5 || (mode == 7 && reg == 2))
        {
            // ldmd4 (237)  m_aob = m_at; m_t = !m_movemr; m_pc = m_au; m_au = m_at + 2; read at m_aob
            //              step_movem()                                                               4
            word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted read's own 4
                return;
            }

            line = StepPren();
        }
        else
        {
            // ldmx6 (277)  m_t = !m_movemr; m_pc = m_au; m_au = m_at + 2; read at m_aob; step_movem() 4
            word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();                // the aborted read's own 4
                return;
            }

            line = StepPren();
        }

        address += 2;
        address = await MovemLoadWalkAsync(size, line, address, word, programBus);

        //   ours: the closing read is `TrailingFetchAsync`'s (where `mmrw3` is named) and it lands
        //   **after** the walk, which is the placement the handler's early prefetch used to take.
        //
        // mmaw2 (328)  m_aob = m_pc; m_ir = m_irc; m_au = m_pc + 2                              0
        // mmrw3 (34c)  m_ird = m_ir; read at m_aob                                               4
        await TrailingFetchAsync();
    }

    /// <summary>
    /// "loading with word size sign-extends each register to 32 bits" (§5.1).
    /// The load's walk, over the encoder's remaining lines: one word a turn — `ldmr3` then `ldmr5`
    /// for a long (the high half is published by the state that starts the next read, the low half by
    /// the one after it), `ldmr4` alone for a word (`ext32` into the register). Returns the address of
    /// the last read, which is the discarded read-ahead and the value `An` takes.
    /// </summary>
    async SimTask<uint> MovemLoadWalkAsync(int size, int line, uint address, ushort word, bool programBus)
    {
        while (true)
        {
            if (size == 2)
            {
                // ldmr3 (3e8)  m_aob = m_au; set_16h(m_da[m_movems], m_dbin); m_au = m_au + 2
                //              read at m_aob                                                          4
                SetMovemRegister(line, Set16H(MovemRegister(line), word));
                word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return 0;
                }

                address += 2;

                // ldmr5 (2f0)  m_aob = m_au; m_t = !m_movemr; m_at = m_au
                //              set_16l(m_da[m_movems], m_dbin); m_au = m_au + 2; read at m_aob
                //              step_movem()                                                           4
                SetMovemRegister(line, Set16L(MovemRegister(line), word));
                word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return 0;
                }

                address += 2;
            }
            else
            {
                // ldmr4 (3a8)  m_aob = m_au; m_t = !m_movemr; m_at = m_au
                //              m_da[m_movems] = ext32(m_dbin); m_au = m_au + 2; read at m_aob
                //              step_movem()                                                           4
                SetMovemRegister(line, Ext32(word));
                word = programBus ? await ReadOperandProgramAsync(address) : await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return 0;
                }

                address += 2;
            }

            if (PrenEmpty)
            {
                return address - 2;                            // the read-ahead: `m_at`
            }

            line = StepPren();
        }
    }

    /// <summary>
    /// "copies any chosen set of registers to or from consecutive memory words or longs" (§5.1).
    /// Memory → registers through `(An)+`: `popm1` (the mask and the trailing read), `popm2` (the
    /// base's first word), the walk (`popm4` a word a turn, `popm3`+`popm5` a long), then `popm6`'s
    /// commit — `m_da[ry] = m_at`, the read-ahead's address — and the closing read. **`An` moves once,
    /// after the whole transfer**: any fault leaves it where it stood, and `MOVEM.l (A0)+,A0` takes
    /// the address because `popm6` runs after the loads.
    /// </summary>
    async SimTask MovemPostIncrementAsync(ushort op)
    {
        int size = Decode.OperandSize(op);          // MOVEM's bit 6, not the encoding's size code
        int reg = FtuRegister;

        // popm1 (123)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2; read at m_aob4
        ushort mask = await FetchAsync();
        if (_busFaulted) return;

        // popm2 (115)  m_aob = m_da[ry]; m_ir = m_irc; m_t = !m_movemr; m_pc = m_au; m_at = m_da[ry]
        //              m_au = m_da[ry] + 2; read at m_aob; step_movem()                               4
        LoadPren(mask);
        BeginFetchState();                                     // popm2 — m_pc = m_au
        uint address = GetA(reg);
        ushort word = await ReadWordAsync(address);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();                    // the aborted read's own 4
            return;
        }

        address += 2;
        int line = StepPren();

        while (true)
        {
            if (size == 2)
            {
                // popm3 (3ec)  m_aob = m_au; set_16h(m_da[m_movems], m_dbin); m_au = m_au + 2
                //              read at m_aob                                                          4
                SetMovemRegister(line, Set16H(MovemRegister(line), word));
                word = await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return;
                }

                address += 2;

                // popm5 (2f4)  m_aob = m_au; m_t = !m_movemr; m_at = m_au
                //              set_16l(m_da[m_movems], m_dbin); m_au = m_au + 2; read at m_aob
                //              step_movem()                                                           4
                SetMovemRegister(line, Set16L(MovemRegister(line), word));
                word = await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return;
                }

                address += 2;
            }
            else
            {
                // popm4 (3ac)  m_aob = m_au; m_t = !m_movemr; m_at = m_au
                //              m_da[m_movems] = ext32(m_dbin); m_au = m_au + 2; read at m_aob
                //              step_movem()                                                           4
                SetMovemRegister(line, Ext32(word));
                word = await ReadWordAsync(address);
                if (_busFaulted)
                {
                    await ChargeAbortedReadAsync();            // the aborted read's own 4
                    return;
                }

                address += 2;
            }

            if (PrenEmpty)
            {
                break;
            }

            line = StepPren();
        }

        // popm6 (32c)  m_aob = m_pc; m_da[ry] = m_at; m_au = m_pc + 2                                 0
        SetA(reg, address - 2);                                // popm6 — m_da[ry] = m_at
        await TrailingFetchAsync();                            // mmrw3 — the closing read
    }

    // =============================================================================================
    // Scc and TAS — the two read-modify-writes whose whole ALU is one flag test
    // =============================================================================================
    //
    // Both are one byte wide and both store a byte they have just read. `Scc` asks its condition once
    // (`m_t`, `Condition`) and the answer picks the ROM's arm — `sccb2` ORs 0xff into the byte,
    // `sccb3` leaves it at zero — while `TAS` ORs 0x80 and sets the flags on the byte **as it stood**.
    // Neither stored value depends on what the read returned, which is why the memory forms read the
    // byte at all: it is the state's access, not the operand.
    //
    // The four listings are two shapes each:
    //
    //   register   sccr1 → (sccr2 → nbcr3 | roaw2)       `Scc Dn` — 6 clocks when it holds, 4 if not
    //   memory     adrw1/adrw2 → sccb1 → (sccb2 | sccb3) → morw2             `Scc <ea>`
    //   register   tasr1 → tasr2                         `TAS Dn` — 4
    //   memory     adrw1/adrw2 → tasm1 → tasm2 → b+mmrw3 `TAS <ea>` — `tasm1`'s 2, then 14 for `(An)`
    //
    //   ours: the memory forms' operand read is the byte EA block's (`adrw1`/`adrw2`, named in
    //   `ReadSmallEaAsync`); `step_movem()` inside `sccb3` is MOVEM's walk step in a state `Scc`
    //   shares, which this core performs in the MOVEM methods and nowhere else; and `m_t`/`m_alub`
    //   are the locals each method takes before its branch (`Condition`, and the byte as it stands).
    //
    // **What the port moves.** `Scc`'s two forms keep the order the handler already had — read, the
    // closing fetch, the store, and the true register form's 2 after the read — because
    // `ClocksAsync(_own, prefetch: true)` issued that prefetch before the charge, and `--trace` reads
    // the reference's order on all four classes. `TAS`'s memory form does move: the handler took its
    // address through `EaAddressAsync`, which spends a predecrement's or an indexed EA's 2 with
    // `prefetch: true`, so `TAS -(A2)` read the next opcode **before** the operand (`--trace 38`: ours
    // `r fc6, r fc5, w fc5` against the reference's `n 2, r fc5, n 2, w fc5, r fc6`). The byte block
    // charges the same 2 with no read, and that is `Scc -(A7)`'s order already, so the two families
    // now share it — and a placement is invisible to the clock column, which reads 2 500 exact-clock
    // on both sides of the move.

    /// <summary>
    /// "writes $FF if the condition is true and $00 if not: a branch-free boolean" (§5.5).
    /// <b>Scc</b>: the condition's answer is `m_t`, and the byte written is the listing's own —
    /// `alu_or8(m_aluo, 0xff)` for `sccb2`/`sccr2`, the uncharged zero `sccb1`'s `alu_and8(0, 0)`
    /// leaves in `m_aluo` otherwise. A register's 2 clocks when it holds are `nbcr3`'s; when it does
    /// not, `roaw2` is the store and the instruction's read in one state, at 4.
    /// </summary>
    async SimTask SetConditionAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        bool set = Branch(BranchCondition.Cc).Level;

        if (mode == 0)
        {
            //   ours: `m_t = 1` is the condition's answer, computed above; `m_ir`/`m_pc` are the
            //   latch `BeginFetchState` names elsewhere in this file, and no charge of its own.
            //
            // sccr1 (384)  m_aob = m_au; m_ir = m_irc; m_t = 1; m_pc = m_au
            //              alu_and8(0x0000, 0x0000)                                                   0
            if (!set)
            {
                // roaw2 (08b)  m_ird = m_ir; set_8(m_da[ry], m_aluo); m_au = m_pc + 2; read at m_aob  4
                _d[reg] &= 0xFFFF_FF00u;                   // roaw2 — set_8(m_da[ry], 0), then the read
                await TrailingFetchAsync();
                return;
            }

            // sccr2 (0cb)  m_au = m_at; alu_or8(m_aluo, 0xff); read at m_aob                          4
            await TrailingFetchAsync();                    // sccr2 — the read, before the store
            if (_busFaulted)
            {
                return;
            }

            // nbcr3 (253)  m_ird = m_ir; set_8(m_da[ry], m_aluo); m_au = m_pc + 2                     2
            _d[reg] |= 0xFFu;                              // nbcr3 — set_8(m_da[ry], m_aluo)
            await IdleAsync();                             // nbcr3 — the shape's 2, after the read
            return;
        }

        // the memory form: the operand's read is the byte EA block's, and the byte written does not
        // depend on what came back (2 096 records were 4 short while the handler only stored)
        uint? address = await ReadSmallEaAsync(mode, reg, 0);
        if (address is null)
        {
            return;
        }

        // sccb1 (380)  m_aob = m_au; m_ir = m_irc; m_t = 1; m_pc = m_au; alu_and8(0x0000, 0x0000)     0

        //   ours: sccb3 and sccb2 are the ROM's two arms of `m_t` and each *is* the instruction's one
        //   read — sccb2 only ORs 0xff in first — so both are named above the call, in the listing's
        //   own order (sccb3 is the label the ROM emits first), and `set` is the branch here.
        //
        // sccb3 (04f)  m_pc = m_au; m_au = m_at; read at m_aob; step_movem()                          4
        // sccb2 (0cf)  m_au = m_at; alu_or8(m_aluo, 0xff); read at m_aob                              4
        await TrailingFetchAsync();
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
        //              write m_dbout at m_aob                                                         4
        await WriteByteAsync(address.Value, set ? (byte)0xFF : (byte)0x00);
    }

    /// <summary>
    /// "reads the byte, sets its bit 7 and writes it back as one uninterruptible pair:
    /// test-and-set" (§5.3).
    /// <b>TAS</b>: `alu_or8` on the byte and `sr_nzvc` on the value before it. A register is 4 clocks
    /// (`tasr1` uncharged, `tasr2` the store and the instruction's read); memory adds `tasm1`'s 2
    /// between the read and the store, which the handler charged as an `IdleAsync` and which is the
    /// residue row 81 closed — never on the fault path.
    /// </summary>
    async SimTask TestAndSetAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 1)
        {
            // an address register is not a data EA, and no script in the ROM decodes this form —
            // the part raises vector 4 (MAME's table has no entry; the corpus carries no record)
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (mode == 0)
        {
            byte value = (byte)(_d[reg] & 0xFF);

            //   ours: `m_alub` is the byte as it stands (`value`) and `m_aluo` the ORed result; the
            //   flags are `sr_nzvc` on the former, taken here where the listing takes them.
            //
            // tasr1 (345)  m_aob = m_au; m_ir = m_irc; m_alub = m_da[ry]; m_pc = m_au
            //              alu_or8(m_ftu, m_da[ry])                                                   0
            // tasr2 (346)  m_ird = m_ir; set_8(m_da[ry], m_aluo); m_au = m_au + 2
            //              alu_and8(m_alub, 0xffff); sr_nzvc(); read at m_aob                         4
            _aluWidth = 0;                                  // i=.b
            Alu(AluRow.R15, AluColumn.Two, 0x80, value);    // tasr1 — alu_or8, and the row's zero mask
            SetD(reg, _aluo, 0);                            // tasr2 — set_8(m_da[ry], m_aluo)
            Alu(AluRow.R15, AluColumn.One, value, 0xFFFF);  // tasr2 — the flags on the byte as it stood
            await TrailingFetchAsync();
            return;
        }

        // the memory form: `ReadSmallEaAsync` is the byte EA block, and it spends a predecrement's or
        // an indexed EA's 2 without a read — where `EaAddressAsync` prefetched first
        uint? address = await ReadSmallEaAsync(mode, reg, 0);
        if (address is null)
        {
            return;
        }

        uint operand = _dbin;                              // m_dbin — the byte the EA block read

        // tasm1 (343)  m_pc = m_au; m_au = m_at; alu_or8(m_ftu, m_dbin)                               2
        _aluWidth = 0;                                     // i=.b
        Alu(AluRow.R15, AluColumn.Two, 0x80, operand);     // tasm1 — the OR, and the row's zero mask
        uint tasValue = _aluo;
        await IdleAsync();                                 // tasm1 — the 2 between read and store

        // tasm2 (344)  m_aob = m_au; m_dbout = m_aluo; m_au = m_pc; alu_and8(m_dbin, 0xffff)
        //              sr_nzvc(); m_tas_write_callback(m_aob, m_dbout); write m_dbout at m_aob        4
        Alu(AluRow.R15, AluColumn.One, operand, 0xFFFF);   // tasm2 — sr_nzvc() on the byte as it stood
        await WriteByteAsync(address.Value, (byte)tasValue);
        if (_busFaulted)
        {
            return;
        }

        // the closing pair is the loop's, in `CloseInstructionAsync`: b (363) + mmrw3 (34c)
        await TrailingFetchAsync();
    }

    // =========================================================================================
    // The packed-decimal group — NBCD, ABCD, SBCD — three methods over two state sets
    // =========================================================================================
    //
    // One cell serves all three — the matrix's `Abcd` (`ABCD` is row 3 column 2) and `Sbcd` (`SBCD`
    // and `NBCD` are row 9 column 2), each a binary add or subtract of the two bytes with X as the
    // carry in and then the decimal adjust nibble by nibble, transcribed from `m68000.h` and flagged
    // clear-only-Z because the dump marks both cells `arx`. The flags were measured, not derived: the
    // corpus pins them on operands that are not valid BCD (the `#91` FINDINGS row). The ROM gives the
    // arithmetic pair one script with two forms and `NBCD` a second script, so there are three
    // methods and not one:
    //
    //   register   nbcr1 → nbcr2 → nbcr3                                   `NBCD Dn` — 6 clocks
    //   memory     byte EA block → nbcm1 → asbb6 → morw2                    `NBCD <ea>`
    //   register   rbrb1 → rbrb2 → rbrb3                                   `ABCD Dn,Dn` / `SBCD Dn,Dn` — 6
    //   memory     asbb1 → asbb2 → asbb3 → asbb4 → asbb5 → asbb6 → morw2   `ABCD -(Ay),-(Ax)` — 18
    //
    //   ours: the memory forms' operand read is the byte EA block's (`adrw1`/`adrw2` and the classes
    //   beside them, named in `ReadSmallEaAsync`); `m_alub` is the source byte and `m_dbin` the
    //   destination byte as the reads leave them; and `m_aob`/`m_au` are the address the derivation
    //   names, not latches this core keeps.
    //
    // Three facts are the port, and every one of them is the listing's:
    //
    // 1. **The instruction's read lands before the store.** `asbb6` is `m_au = m_at; read at m_aob` —
    //    the state `Scc`'s and `TAS`'s memory forms end on one script over — and `morw2` writes after
    //    it. The handler wrote first and let the closing fetch follow: exact on the clock column,
    //    wrong on the bus (`--trace` on `NBCD (A0)`: the reference reads operand, program, then
    //    writes; ours read, wrote, and read the program word last).
    // 2. **`asbb1`'s 2 clocks lead.** The 2 a `-(Ay),-(Ax)` shape spends on the source's decrement is
    //    the memory form's *first* state, where the timing table charged `_own` at the close — after
    //    the store. `asbb2` (the commit) and `asbb5` (the ALU) charge nothing of their own.
    // 3. **The register forms do not move.** `ClocksAsync(_own, prefetch: true)` issued the read
    //    before its charge, so `nbcr1`/`rbrb1`'s ALU and `set_8` sat on the same side of the read as
    //    the listing puts them — and a register write is no bus cycle, so the two register forms were
    //    never visible to the bus at all (`--trace`: `r fc2`, `n 2` on both trees).

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is
    /// non-zero" (§5.2).
    /// <b>NBCD</b>: the register's low byte or the byte the EA block read, negated in packed BCD. A
    /// register is 6 clocks — `nbcr2`'s read and `nbcr3`'s idle 2 — and memory is the EA block's,
    /// the read `asbb6`, and the store `morw2`.
    /// </summary>
    async SimTask NegateBcdAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 1 || (mode == 7 && reg >= 2))
        {
            // `NBCD` is data-alterable: an address register, PC-relative and immediate are not
            // classes the part's decode offers it, the ROM has no script for these encodings, and
            // neither corpus carries a record. Through the EA machine an address register answered
            // address 0 and the three mode-7 classes answered `m_pc` — so the instruction read low
            // memory and stored the negate of what it found there. The part raises vector 4, which
            // is `TAS`'s mode 1 one encoding over (row 81's finding).
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (mode == 0)
        {
            //   ours: `m_alub` is the register's low byte as it stands and `m_aluo` the negated
            //   result; the flags are `sr_xnzvc_u` on that result, taken here where the listing
            //   takes them.
            //
            // nbcr1 (13b)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2
            //              alu_sbcd8(m_da[ry], 0x0000); sr_xnzvc_u()                                  0
            _aluWidth = 0;                                          // i=.b
            Alu(AluRow.R9, AluColumn.Two, _d[reg], 0, finish: true);   // nbcr1 — alu_abcd8/alu_sbcd8, Z clear-only
            uint result = _aluo;

            // nbcr2 (117)  m_au = m_at; read at m_aob                                                 4
            await TrailingFetchAsync();                // nbcr2 — the instruction's one read
            if (_busFaulted)
            {
                return;
            }

            // nbcr3 (253)  m_ird = m_ir; set_8(m_da[ry], m_aluo); m_au = m_pc + 2                     2
            SetD(reg, result, 0);   // nbcr3 — set_8(m_da[ry], m_aluo)
            await IdleAsync();                         // nbcr3 — the shape's 2, after the read
            return;
        }

        // the byte EA block: it spends a predecrement's or an indexed EA's 2 without a read, where
        // `EaAddressAsync` prefetched first (the shape `TAS`'s memory form had before its port)
        uint? address = await ReadSmallEaAsync(mode, reg, 0);
        if (address is null)
        {
            return;
        }

        //   ours: `m_dbin` is the byte the EA block's read left on the internal bus.
        //
        // nbcm1 (15c)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; alu_sbcd8(m_dbin, 0x0000)
        //              sr_xnzvc_u()                                                                   0
        _aluWidth = 0;                                          // i=.b
        Alu(AluRow.R9, AluColumn.Two, _dbin, 0, finish: true);   // nbcm1 — alu_abcd8/alu_sbcd8, Z clear-only
        uint negated = _aluo;

        // asbb6 (113)  m_au = m_at; read at m_aob                                                     4
        await TrailingFetchAsync();                    // asbb6 — the read, before the store
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; set_8xl(m_dbout, m_aluo); m_au = m_pc + 2
        //              write m_dbout at m_aob                                                         4
        await WriteByteAsync(address.Value, (byte)negated);
    }

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is
    /// non-zero" (§5.2).
    /// <b>ABCD</b> — packed BCD addition between two bytes, with the extend bit as the carry in. The
    /// register form is the ALU, the read and `rbrb3`'s idle 2; the memory form reads the source's
    /// and the destination's byte (both before either is written, the source first) around `asbb1`'s
    /// 2 clocks and the ALU's own state.
    /// </summary>
    async SimTask AddBcdAsync(ushort op)
    {
        int sourceReg = op & 0x7;
        int destinationReg = (op >> 9) & 0x7;

        if ((op & 0x0008) == 0)
        {
            //   ours: `m_alub`/`m_dbin` are the two registers' low bytes as they stand, and
            //   `sr_xnzvc_u` runs on the adjusted result.
            //
            // rbrb1 (1cd)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
            //              alu_abcd8(m_da[ry], m_da[rx]); sr_xnzvc_u()                                0
            _aluWidth = 0;                                          // i=.b
            Alu(AluRow.R3, AluColumn.Two, _d[sourceReg], _d[destinationReg], finish: true);   // rbrb1 — alu_abcd8/alu_sbcd8, Z clear-only
            uint result = _aluo;

            // rbrb2 (11b)  m_au = m_at; read at m_aob                                                 4
            await TrailingFetchAsync();                // rbrb2 — the instruction's one read
            if (_busFaulted)
            {
                return;
            }

            // rbrb3 (238)  m_ird = m_ir; set_8(m_da[rx], m_aluo); m_au = m_pc + 2                     2
            SetD(destinationReg, result, 0);   // rbrb3 — set_8
            await IdleAsync();                         // rbrb3 — the shape's 2, after the read
            return;
        }

        // the memory form: -(Ay),-(Ax), the source's byte first and both before the store
        //
        // asbb1 (107)  m_alub = m_dbin; m_pc = m_au; m_dcr = 0; m_au = m_da[ry] - (ry < 15 ? 1 : 2)   2
        await IdleAsync();                             // asbb1 — the source's decrement, leading

        // asbb2 (135)  m_aob = m_au; m_da[ry] = m_au; alu_and8(m_dbin, 0xffff)                        0
        uint sourceAddress = GetA(sourceReg) - (sourceReg == 7 ? 2u : 1u);   // asbb2 — the commit
        SetA(sourceReg, sourceAddress);

        // asbb3 (136)  m_au = m_da[rx] - (rx < 15 ? 1 : 2); read at m_aob, m_aob & 1 ? 0x00ff : 0xff00
        //              m_edb >>= 8                                                                    4
        uint source = await ReadByteAsync(sourceAddress);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // asbb4 (04e)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_at = m_au; m_da[rx] = m_au
        //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8                        4
        uint destinationAddress = GetA(destinationReg) - (destinationReg == 7 ? 2u : 1u);
        SetA(destinationReg, destinationAddress);
        uint destination = await ReadByteAsync(destinationAddress);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // asbb5 (040)  m_aob = m_pc; alu_abcd8(m_alub, m_dbin); sr_xnzvc_u()                          0
        _aluWidth = 0;                                          // i=.b
        Alu(AluRow.R3, AluColumn.Two, source, destination, finish: true);   // asbb5 — alu_abcd8/alu_sbcd8, Z clear-only
        uint sum = _aluo;

        // asbb6 (113)  m_au = m_at; read at m_aob                                                     4
        await TrailingFetchAsync();                    // asbb6 — the read, before the store
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; set_8xl(m_dbout, m_aluo); m_au = m_pc + 2
        //              write m_dbout at m_aob                                                         4
        await WriteByteAsync(destinationAddress, (byte)sum);
    }

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is
    /// non-zero" (§5.2).
    /// <b>SBCD</b> — packed BCD subtraction, the same two forms and the same state names as
    /// <see cref="AddBcdAsync"/>: the ROM duplicates the script per ALU operation (`alu_sbcd8` where
    /// `ABCD` has `alu_abcd8`), and a state may be named once in a method, so the mnemonics are two
    /// methods — `bcsr2`'s ruling in the bit operations, one family over.
    /// </summary>
    async SimTask SubtractBcdAsync(ushort op)
    {
        int sourceReg = op & 0x7;
        int destinationReg = (op >> 9) & 0x7;

        if ((op & 0x0008) == 0)
        {
            //   ours: `m_alub`/`m_dbin` are the two registers' low bytes as they stand, and
            //   `sr_xnzvc_u` runs on the adjusted result.
            //
            // rbrb1 (1cd)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
            //              alu_sbcd8(m_da[ry], m_da[rx]); sr_xnzvc_u()                                0
            _aluWidth = 0;                                          // i=.b
            Alu(AluRow.R9, AluColumn.Two, _d[sourceReg], _d[destinationReg], finish: true);   // rbrb1 — alu_abcd8/alu_sbcd8, Z clear-only
            uint result = _aluo;

            // rbrb2 (11b)  m_au = m_at; read at m_aob                                                 4
            await TrailingFetchAsync();                // rbrb2 — the instruction's one read
            if (_busFaulted)
            {
                return;
            }

            // rbrb3 (238)  m_ird = m_ir; set_8(m_da[rx], m_aluo); m_au = m_pc + 2                     2
            SetD(destinationReg, result, 0);   // rbrb3 — set_8
            await IdleAsync();                         // rbrb3 — the shape's 2, after the read
            return;
        }

        // the memory form: -(Ay),-(Ax), the source's byte first and both before the store
        //
        // asbb1 (107)  m_alub = m_dbin; m_pc = m_au; m_dcr = 0; m_au = m_da[ry] - (ry < 15 ? 1 : 2)   2
        await IdleAsync();                             // asbb1 — the source's decrement, leading

        // asbb2 (135)  m_aob = m_au; m_da[ry] = m_au; alu_and8(m_dbin, 0xffff)                        0
        uint sourceAddress = GetA(sourceReg) - (sourceReg == 7 ? 2u : 1u);   // asbb2 — the commit
        SetA(sourceReg, sourceAddress);

        // asbb3 (136)  m_au = m_da[rx] - (rx < 15 ? 1 : 2); read at m_aob, m_aob & 1 ? 0x00ff : 0xff00
        //              m_edb >>= 8                                                                    4
        uint source = await ReadByteAsync(sourceAddress);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // asbb4 (04e)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_at = m_au; m_da[rx] = m_au
        //              read at m_aob, m_aob & 1 ? 0x00ff : 0xff00; m_edb >>= 8                        4
        uint destinationAddress = GetA(destinationReg) - (destinationReg == 7 ? 2u : 1u);
        SetA(destinationReg, destinationAddress);
        uint destination = await ReadByteAsync(destinationAddress);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // asbb5 (040)  m_aob = m_pc; alu_sbcd8(m_alub, m_dbin); sr_xnzvc_u()                          0
        _aluWidth = 0;                                          // i=.b
        Alu(AluRow.R9, AluColumn.Two, source, destination, finish: true);   // asbb5 — alu_abcd8/alu_sbcd8, Z clear-only
        uint difference = _aluo;

        // asbb6 (113)  m_au = m_at; read at m_aob                                                     4
        await TrailingFetchAsync();                    // asbb6 — the read, before the store
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; set_8xl(m_dbout, m_aluo); m_au = m_pc + 2
        //              write m_dbout at m_aob                                                         4
        await WriteByteAsync(destinationAddress, (byte)difference);
    }

    // =========================================================================================
    // EXG — three states, three forms
    // =========================================================================================
    //
    // No ALU and no operand: `exge1` reads both registers (MAME's `m_dcr`/`m_at` hold the left one,
    // `m_au` takes the right), `exge2` commits both writes and makes the instruction's **one** read,
    // and `rcal3` copies the queue and spends the form's 2 clocks *after* that read. The corpus prints
    // exactly that shape — `r fc2 …, n 2` on every record — and the handler's row charged the same two
    // clocks through `CloseInstructionAsync`'s `prefetch: true`, which issues its read before its
    // charge, so the bus order and the boot do not move (measured below).
    //
    // The three forms differ in one thing only: which file each opcode field names. `Dn,Dn` (`0xC140`)
    // names two data registers, `An,An` (`0xC148`) two address registers, and `Dn,An` (`0xC188`) the
    // high field a data register and the low one an address register — the decode table's own three
    // masks, and the reason the two flags below are read off bits 7-3 rather than guessed.
    //
    //   ours: `exge1`'s `m_pc`/`m_ir` copies and `m_dcr` are the derivation's (the boundary keeps the
    //   queue in `_ird`/`_ir`); what the state is here is the two register reads.

    /// <summary>
    /// "swaps the whole 32-bit contents of two registers" (§5.1).
    /// `EXG` — `exge1` (the two register reads, 0 clocks), `exge2` (both writes and the instruction's
    /// read, 4) and `rcal3` (`m_ird = m_ir; m_au = m_pc + 2`, the 2 clocks after it).
    /// </summary>
    async SimTask ExchangeAsync(ushort op)
    {
        int rx = (op >> 9) & 0x7;
        int ry = op & 0x7;

        // Dn,Dn is the one form whose low field is a data register; An,An the one whose high field is
        // an address register. `An` is A7's active stack pointer through `GetA`/`SetA`, which is
        // MAME's `map_sp`.
        bool ryIsData = (op & 0x00F8) == 0x40;
        bool rxIsData = (op & 0x00F8) != 0x48;

        // exge1 (3e3)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[rx]; m_at = m_da[rx];
        //              m_au = m_da[ry]                                                                0
        uint at = rxIsData ? _d[rx] : GetA(rx);
        uint other = ryIsData ? _d[ry] : GetA(ry);

        // the writes are the listing's order — `rx` first — and they are the same statement when the
        // two fields name one register (`EXG D0,D0`: both writes carry the value it already had)
        // exge2 (231)  m_da[rx] = m_au; m_da[ry] = m_at; read at m_aob                                4
        if (rxIsData) SetD(rx, other); else SetA(rx, other);
        if (ryIsData) SetD(ry, at); else SetA(ry, at);
        await TrailingFetchAsync();                // exge2 — the instruction's one read

        // rcal3 (08d)  m_ird = m_ir; m_au = m_pc + 2                                                  2
        await IdleAsync();                         // rcal3 — the queue copy's 2, after the read
    }

    // =========================================================================================
    // LEA and PEA — the two pure-address families
    // =========================================================================================
    //
    // Neither reads nor writes the operand: the effective address *is* the result, so each script is
    // the EA block and nothing else, and every clock in it belongs to a state of that block. Both
    // were handlers through `EaAddressAsync` + `IndexedBlockIdleAsync` + `WriteLongAsync`, and the
    // clock column was exact on both files — 2 500 / 2 500 and 2 500 exact-clock either side — which
    // is the point: what the port moves is where the accesses sit, and only the trace sees it.
    //
    // Two facts separate the listings from that EA machine:
    //
    // 1. **The indexed block spends its first 2 clocks *before* the index word is read, and its
    //    second 2 after the address is built** (`leax0`/`peax0`, then `leax4`/`peax4`), where
    //    `EaAddressAsync` charged 2 with `prefetch: true` — the read first, then the charge. Totals
    //    agree (4 + 4 either way); the order does not: `--trace 0` on `LEA (d8,A2,Xn)` read
    //    `r, r` on the old tree against the reference's `n 2, r, n 2, r`.
    // 2. **PEA reads the instruction stream before it pushes** for `(An)` (`peaa1`), `(d16,An)`
    //    (`pead3`), `(d8,An,Xn)` (`peax5`) and their PC-relative twins, and **after the two stores**
    //    for the two absolute classes (`paaw1`/`paal2` read the address words, `mawl3` ends on
    //    `m_pc + 2`). `--trace 4` on `PEA (d16,A1)`: ours wrote, wrote, then read; the reference
    //    reads, reads, writes, writes — the BCD group's "read before the store" one family over.
    //
    // Neither family charges an `_own`: `M68000.Timing.cs` keeps nothing for them.

    /// <summary>
    /// "computes the effective address and puts it in An; reads no memory" (§5.1).
    /// <b>LEA</b>: the address into an address register, through the classes' own states. A register
    /// form is 4 clocks (`leaa2`'s one read), `(d16,An)` 8 (`lead2` + the pair), an indexed shape 12
    /// (`leax0` 2, the index word's read, `leax4` 2, the pair) and `(xxx).l` 12 (two address words and
    /// the pair).
    /// </summary>
    async SimTask LeaAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int destination = (op >> 9) & 0x7;

        if (mode is 0 or 1 or 3 or 4 || (mode == 7 && reg >= 4))
        {
            // `LEA` is address-only and the part decodes exactly four forms — `lea ais` (`41d0 f1f8`),
            // `lea dais` (`41f0 f1f8`), `lea adr16/adr32/dpc/dpci` (`41f8`…`41fb f1ff`). Modes 0, 1, 3
            // and 4 and mode 7's four data registers have no script in the ROM and no entry in MAME's
            // table, and no record in either corpus. Through `EaAddressAsync` a register-direct mode
            // answered address 0 — so `LEA D0,A0` wrote 0 into an address register: `NBCD`'s and
            // `TAS`'s disease one block over, eight encodings wide.
            RaiseException((int)Decode.Vector(op));
            return;
        }

        switch (mode)
        {
            case 2:                                        // ais — leaa1, leaa2
            {
                // leaa1 (2f1)  m_aob = m_au; m_ir = m_irc; m_movemr = m_dbin; m_pc = m_au
                //              m_at = m_da[ry]; m_ftu = m_dbin                                        0
                uint address = GetA(reg);
                SetA(destination, address);                // leaa2 — m_da[rx] = m_at, before the read

                // leaa2 (066)  m_ird = m_ir; m_da[rx] = m_at; m_au = m_pc + 2; read at m_aob          4
                await TrailingFetchAsync();                // leaa2 — the instruction's one read
                return;
            }

            case 5:                                        // das — lead1, lead2
            case 7 when reg == 2:                          // dpc — the same two states, base `m_pc`
            {
                // lead1 (2f2)  m_aob = m_au; m_au = ext32(m_dbin) + m_da[ry]                          0
                ushort displacement = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                //   ours: `lead1`'s base is `m_da[ry]` here and `m_pc` for `(d16,PC)` — the one
                //   statement the two listings differ in, `ReadSmallEaAsync`'s `adsw1` pair one
                //   family over.
                uint address = (mode == 5 ? GetA(reg) : ConsumedAddress) + Ext32(displacement);
                SetA(destination, address);                // lead2 — m_da[rx] = m_au, before the read

                // lead2 (309)  m_da[rx] = m_au; m_au = m_pc + 4; read at m_aob                        4
                await TrailingFetchAsync();                // lead2 — the instruction's own read
                return;
            }

            case 6:                                        // dais — leax0 … leax4
            case 7 when reg == 3:                          // dpci — the same four states, base `m_pc`
            {
                // leax0 (1fb)  alu_ext(m_dbin)                                                        2
                await IdleAsync();                         // leax0 — the 2 before the index word

                // leax1 (3ea)  m_aob = m_au; m_t = m_irc & 0x0800; m_au = m_da[ry] + ext32(m_aluo)    0
                // leax2 (130)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob
                //              step_movem()                                                           4
                // leax3 (1f0)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob; step_movem()   4
                ushort extension = await FetchAsync();      // leax2/leax3 — the index word's read
                if (_busFaulted)
                {
                    return;
                }

                //   ours: `leax1`'s base is `m_da[ry]` here and `m_pc` for `(d8,PC,Xn)`; `leax2` is
                //   the long index's `ext32` and `leax3` the word index's sign-extended add, decided
                //   inside `IndexValue`; `step_movem()` is `PREN`'s walk, named where this core steps
                //   it. The address is one expression, so the branch `m_t` takes is `IndexValue`'s.
                uint baseAddress = mode == 6 ? GetA(reg) : ConsumedAddress;
                uint address = baseAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension);

                // leax4 (30a)  m_da[rx] = m_au; m_au = m_pc + 4                                       2
                SetA(destination, address);                // leax4 — m_da[rx] = m_au
                await IdleAsync();                         // leax4 — the 2 after the address is built
                return;
            }

            case 7 when reg == 0:                          // adr16 — laaw1
            {
                // laaw1 (275)  m_aob = m_au; m_da[rx] = ext32(m_dbin); m_au = m_au + 2; read at m_aob 4
                BeginFetchState();                         // laaw1 — m_aob = m_au, no `m_pc` of its own
                ushort absolute = await FetchAsync();       // laaw1 — the address word's own read
                if (_busFaulted)
                {
                    return;
                }

                //   ours: the listing writes `m_da[rx]` before its read, and this core's one pop
                //   issues the read and hands the word over together — one statement's order, and
                //   no record in either corpus has this read fault.
                SetA(destination, Ext32(absolute));         // laaw1 — m_da[rx] = ext32(m_dbin)
                return;                                    // the closing pair's read is the loop's
            }

            default:                                       // adr32 (reg 1) — laal1, laal2
            {
                // laal1 (3e4)  m_aob = m_au; set_16h(m_da[rx], m_dbin); m_au = m_au + 2
                //              read at m_aob                                                          4
                ushort high = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                BeginFetchState();                         // laal2 — m_pc = m_au

                // laal2 (2bd)  m_aob = m_au; m_pc = m_au; set_16l(m_da[rx], m_dbin); m_au = m_au + 2
                //              read at m_aob                                                          4
                ushort low = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                //   ours: the listing sets the register by halves between its two reads (`set_16h`
                //   at `laal1`, `set_16l` at `laal2`); one 32-bit write after both gives the same
                //   value, and only a fault between the words could tell them apart.
                SetA(destination, Merge16_32(high, low));
                return;                                    // the closing pair's read is the loop's
            }
        }
    }

    /// <summary>
    /// "computes the effective address and pushes it on the stack" (§5.1).
    /// <b>PEA</b>: the address pushed as a long at `A7 - 4`, high word first. The instruction's read
    /// lands **before** the two stores for the effective-address classes and **after** them for the
    /// two absolutes, and that placement is the port.
    /// </summary>
    async SimTask PeaAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode is 0 or 1 or 3 or 4 || (mode == 7 && reg >= 4))
        {
            // `pea` decodes seven forms — `ais`, `das`, `dais` (`4850`/`4868`/`4870 fff8`) and
            // `adr16`, `adr32`, `dpc`, `dpci` (`4878`…`487b ffff`) — and the four modes it shares
            // with `SWAP`/`EXT` are not among them: no ROM script, no MAME entry, no corpus record.
            // The handler pushed address 0 for them (`EaAddressAsync`'s register-direct answer).
            RaiseException((int)Decode.Vector(op));
            return;
        }

        uint address;
        bool pushBeforeTheRead;                            // the absolutes: `mawl3` ends on `m_pc + 2`

        switch (mode)
        {
            case 2:                                        // ais — peaa1
            {
                // peaa1 (17c)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = m_da[ry]
                //              m_au = m_da[m_sp] - 4; alu_and(m_da[ry], 0xffff); read at m_aob        4
                await TrailingFetchAsync();                // peaa1 — the read, before the push
                if (_busFaulted)
                {
                    return;
                }

                address = GetA(reg);
                pushBeforeTheRead = false;
                break;
            }

            case 5:                                        // das — pead1, pead2, pead3
            case 7 when reg == 2:                          // dpc — the same three, base `m_pc`
            {
                // pead1 (17d)  m_aob = m_au; m_at = m_da[ry]; m_au = m_au + 2; alu_and(m_dbin, 0xffff)
                //              read at m_aob                                                          4
                ushort displacement = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                //   ours: `m_at` is `m_da[ry]` here and `m_pc` for `(d16,PC)` — the listing's one
                //   differing statement between the two classes.
                //
                // pead2 (17e)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = ext32(m_aluo) + m_at   0
                address = (mode == 5 ? GetA(reg) : ConsumedAddress) + Ext32(displacement);

                // pead3 (17f)  m_at = m_au; alu_and(m_au, 0xffff); m_au = m_da[m_sp] - 4
                //              read at m_aob                                                          4
                await TrailingFetchAsync();                // pead3 — the read, before the push
                if (_busFaulted)
                {
                    return;
                }

                pushBeforeTheRead = false;
                break;
            }

            case 6:                                        // dais — peax0 … peax5
            case 7 when reg == 3:                          // dpci — the same six, base `m_pc`
            {
                // peax0 (1ff)  alu_ext(m_dbin)                                                        2
                await IdleAsync();                         // peax0 — the 2 before the index word

                // peax1 (3ee)  m_aob = m_au; m_t = m_irc & 0x0800; m_au = m_da[ry] + ext32(m_aluo)    0
                // peax2 (134)  m_au = ext32(m_da[map_sp(m_irc >> 12)]) + m_au; read at m_aob
                //              step_movem()                                                           4
                // peax3 (1f4)  m_au = m_da[map_sp(m_irc >> 12)] + m_au; read at m_aob; step_movem()   4
                ushort extension = await FetchAsync();      // peax2/peax3 — the index word's read
                if (_busFaulted)
                {
                    return;
                }

                //   ours: `peax1`'s base is `m_da[ry]` here and `m_pc` for `(d8,PC,Xn)`; `peax2` is
                //   the long index and `peax3` the word one, decided inside `IndexValue`.
                uint baseAddress = mode == 6 ? GetA(reg) : ConsumedAddress;
                address = baseAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension);

                // peax4 (218)  m_ir = m_irc; m_at = m_au; alu_and(m_au, 0xffff); m_au = m_pc + 4      2
                await IdleAsync();                         // peax4 — the 2 after the address is built

                // peax5 (219)  m_aob = m_au; m_pc = m_au; m_au = m_da[m_sp] - 4; read at m_aob        4
                await TrailingFetchAsync();                // peax5 — the read, before the push
                if (_busFaulted)
                {
                    return;
                }

                pushBeforeTheRead = false;
                break;
            }

            case 7 when reg == 0:                          // adr16 — paaw1, paaw2, mawl3
            {
                BeginFetchState();                         // paaw1 — m_pc = m_au

                // paaw1 (178)  m_aob = m_au; m_pc = m_au; m_at = ext32(m_dbin); m_au = m_da[m_sp] - 4
                //              read at m_aob                                                          4
                ushort absolute = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                address = Ext32(absolute);
                pushBeforeTheRead = true;
                break;
            }

            default:                                       // adr32 (reg 1) — paal1, paal2
            {
                // paal1 (1fa)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob    4
                ushort high = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                BeginFetchState();                         // paal2 — m_pc = m_au

                // paal2 (15f)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_dbin); m_au = m_da[m_sp] - 4
                //              read at m_aob                                                          4
                ushort low = await FetchAsync();
                if (_busFaulted)
                {
                    return;
                }

                address = Merge16_32(high, low);
                pushBeforeTheRead = true;
                break;
            }
        }

        if (pushBeforeTheRead)
        {
            // the absolutes read their two address words and then store; the instruction's last read
            // is the closing pair's, after `mawl3` — so nothing is fetched again here.

            // paaw2 (10a)  m_aob = m_au; m_dbout = high16(m_at); m_da[m_sp] = m_au
            //              m_au = m_au + 2; write m_dbout at m_aob                                4
            uint absoluteStack = A7 - 4;
            A7 = absoluteStack;                            // paaw2 — m_da[m_sp] = m_au
            await WriteWordAsync(absoluteStack, (ushort)High16(address));
            if (_busFaulted)
            {
                return;
            }

            // mawl3 (348)  m_aob = m_au; m_ird = m_ir; m_dbout = m_at; m_au = m_pc + 2
            //              write m_dbout at m_aob                                                 4
            await WriteWordAsync(absoluteStack + 2, (ushort)Low16(address));
            return;
        }

        // peax6 (106)  m_aob = m_au; m_dbout = high16(m_at); m_da[m_sp] = m_au
        //              m_au = m_au + 2; write m_dbout at m_aob                                4
        uint stack = A7 - 4;
        A7 = stack;                                        // peax6 — m_da[m_sp] = m_au
        await WriteWordAsync(stack, (ushort)High16(address));
        if (_busFaulted)
        {
            return;
        }

        // morw2 (38d)  m_aob = m_au; m_ird = m_ir; m_dbout = m_aluo; m_au = m_pc + 2
        //              write m_dbout at m_aob                                                 4
        await WriteWordAsync(stack + 2, (ushort)Low16(address));
    }
    // =========================================================================================
    // The one-shape families — the twelve the inventory left, one listing and one method each
    // =========================================================================================
    //
    // The inventory's last twelve shapes are twelve *handlers*: nothing in the C# expanded their
    // listings, so their states could not be named (`references/comments-pass.md` §1). Each one is a
    // script now, with its own method here, and every one of them was 2 500 / 2 500 **and**
    // exact-clock before the port — `M68000.Timing.cs` answered 0 for all twelve — so what these
    // methods add is the states' names and the order they run in, not a clock. Three carry a
    // behaviour the handler did not have, each named in its own paragraph: `LINK`'s two commits,
    // `STOP`'s queue pop in place of a bus read, and `SWAP`'s two flag halves.
    //
    // Their listings are short — two states for `SWAP`, `EXT.L`, `MOVEQ` and each `MOVE` to/from USP;
    // three for `RTS`; four for `LINK` and for the returns' frame; ten for `DBcc`, the only one of the
    // twelve with a counter. `M68000.cs`'s `CloseInstructionAsync` already names the pair every
    // fall-through ends on, so these methods name their own states and let the helper's block carry
    // `b`/`mmrw3`.

    /// <summary>
    /// "loads a sign-extended 8-bit constant: the shortest way to load a small number" (§5.1).
    /// `MOVEQ #data,Dn` — the value is the opcode's own low byte, sign-extended, and the instruction
    /// has no idle state at all: `rlql1` is the write and the flags, and the instruction's one read is
    /// the closing pair's. That is 4 clocks, and the line's "size" and "mode" fields are part of the
    /// value — which is why the plain two-operand row used to claim the family and charge it
    /// (`M68000.Timing.cs`'s `case 0x7` stands above it for that reason).
    /// </summary>
    async SimTask MoveQuickAsync(ushort op)
    {
        int data = op & 0xFF;
        if (data >= 0x80)
        {
            data -= 0x100;
        }

        // rlql1 (23b)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_da[rx] = ext32(m_ftu)
        //              m_au = m_au + 2; alu_and(m_ftu, 0xffff); sr_nzvc()                             0
        _aluWidth = 1;                                     // i=.w — the width pass, not a long operation
        Alu(AluRow.R2, AluColumn.One, (uint)data, 0xFFFF);
        SetD((op >> 9) & 0x7, (uint)data);
    }

    /// <summary>
    /// "exchanges the high and low words of Dn" (§5.1).
    /// `SWAP Dn` — `swap1` is the exchange's first half and its flags, `swap2` the register's commit
    /// and the second half of the flags with the instruction's one read. No idle, 4 clocks.
    /// </summary>
    async SimTask SwapAsync(ushort op)
    {
        int reg = FtuRegister;
        uint operand = _d[reg];

        //   ours: the exchange is one expression — `swap1`'s `set_16h(m_at, m_da[ry])` is where the
        //   low half waits for `swap2`'s merge — and the listing's two partial flag updates are two
        //   cells of `R9`'s column 1: `sr_nzvc` on the high word clears V and C and computes N/Z from
        //   it, then `sr_nz_u` on the low word re-computes N (the result's own top bit) and can only
        //   *clear* Z, so Z means both halves were zero — the column-1 finish rule, no second mask.
        //   The register the state writes is the one the ALU read, so the operand is latched first
        //   (`m_alub`).
        //
        // swap1 (341)  m_aob = m_au; m_ir = m_irc; m_alub = m_da[ry]; m_pc = m_au
        //              set_16h(m_at, m_da[ry]); alu_and(high16(m_da[ry]), 0xffff); sr_nzvc()          0
        uint result = (operand >> 16) | (operand << 16);

        // swap2 (342)  m_ird = m_ir; m_da[ry] = merge_16_32(high16(m_at), m_aluo); m_au = m_au + 2
        //              alu_and(m_alub, 0xffff); sr_nz_u(); read at m_aob                              4
        _aluWidth = 1;
        Alu(AluRow.R9, AluColumn.One, High16(operand), 0xFFFF);        // swap1 — sr_nzvc on the high word
        SetD(reg, result);
        Alu(AluRow.R9, AluColumn.One, operand, 0xFFFF, finish: true);  // swap2 — sr_nz_u on the low one
    }

    /// <summary>
    /// "sign-extends the low byte into the word, or the low word into the long, of the same
    /// register" (§5.2).
    /// `EXT.L Dn` — `extr1` is the sign extension and its flags, `extr2` the register's commit and the
    /// instruction's one read: 4 clocks and no idle. `extr2` is also `MOVE USP,An`'s tail
    /// (<see cref="MoveFromUserStackAsync"/>), which is why it is named in both methods — the ROM has
    /// it in both listings.
    /// </summary>
    async SimTask ExtendLongAsync(ushort op)
    {
        int reg = FtuRegister;

        // extr1 (232)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_at = ext32(m_da[ry])
        //              alu_and(m_da[ry], 0xffff); sr_nzvc()                                           0
        //
        //   column 3, not the row's column-2 `ext`: the extension itself is the adder's `m_at =
        //   ext32(...)`, and the ALU's whole job in this state is the low word's flags — which is why
        //   EXT.L and EXT.W are the same row and not the same cell.
        _aluWidth = 1;
        Alu(AluRow.R8, AluColumn.Three, _d[reg], 0xFFFF);
        uint value = Ext32((ushort)_d[reg]);

        // extr2 (233)  m_ird = m_ir; m_da[ry] = m_at; m_au = m_pc + 2; read at m_aob                  4
        SetD(reg, value);
    }

    /// <summary>
    /// "reads or writes the stack pointer that is not current" (§5.1).
    /// `MOVE An,USP` — `lusp1` latches the register and `leaa2` publishes it as the *other* stack
    /// pointer, with the instruction's one read. `leaa2` is `LEA`'s tail, named in
    /// <see cref="LeaAsync"/>, and its destination here is `m_da[15]`: the ROM draws no state of its
    /// own for this move, so neither does this method.
    /// </summary>
    async SimTask MoveToUserStackAsync(ushort op)
    {
        // lusp1 (2f5)  m_aob = m_au; m_ir = m_irc; m_movemr = m_dbin; m_pc = m_au; m_at = m_da[ry]
        //              m_ftu = m_dbin                                                                 0
        _usp = GetA(op & 0x7);
    }

    /// <summary>
    /// "reads or writes the stack pointer that is not current" (§5.1).
    /// `MOVE USP,An` — `susp1` latches the user stack pointer and `extr2` writes it into the address
    /// register with the instruction's one read (4 clocks, no idle). The value is the whole 32 bits:
    /// the state's `m_da[ry] = m_at` has no size field.
    /// </summary>
    async SimTask MoveFromUserStackAsync(ushort op)
    {
        //   ours: the two states' latch and commit are one local and one `SetA` — `m_dcr`/`m_at` of
        //   susp1 are the value read out of `m_da[15]`, and extr2's `m_da[ry] = m_at` is the write.
        //
        // susp1 (230)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_dcr = m_da[15]; m_at = m_da[15]
        //              m_au = m_da[ry]                                                                0
        // extr2 (233)  m_ird = m_ir; m_da[ry] = m_at; m_au = m_pc + 2; read at m_aob                  4
        SetA(op & 0x7, _usp);
    }

    /// <summary>
    /// "builds a stack frame: pushes An, makes An the frame pointer, then adds d16 to SP" (§5.1).
    /// `LINK An,#d` — `link1` latches the register, `link2` reads the displacement, `link3`/`link4`
    /// push the old value high word first, and `mmiw2` publishes the new stack pointer as it issues the
    /// instruction's one read. Four accesses and 16 clocks, no idle state.
    /// <para>
    /// Two commits are the listing's and neither was the handler's: the register is written in
    /// `link3`, <b>before</b> the first store, so a fault there leaves `An` moved; and the stack
    /// pointer in `mmiw2`, <b>after</b> both, so a fault leaves it where it stood. The old value is
    /// latched first (`link1`'s `m_at`) because `LINK A7,#d` names one register twice, and the new
    /// stack pointer is the displacement plus the register's new value (`link4`'s
    /// `m_au = ext32(m_dbin) + m_da[ry]`) — never the old one.
    /// </para>
    /// </summary>
    async SimTask LinkAsync(ushort op)
    {
        int reg = FtuRegister;

        // link1 (30b)  m_aob = m_au; m_at = m_da[ry]; m_au = m_au + 2; alu_and(m_da[ry], 0xffff)      0
        uint previous = GetA(reg);

        // link2 (2b5)  m_pc = m_au; m_au = m_da[m_sp] - 4; read at m_aob                              4
        uint stack = A7 - 4;
        short displacement = (short)await FetchAsync();
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // link3 (30c)  m_aob = m_au; m_ir = m_irc; m_dbout = high16(m_at); m_da[ry] = m_au
        //              m_au = m_au + 2; write m_dbout at m_aob                                        4
        SetA(reg, stack);
        await WriteWordAsync(stack, (ushort)High16(previous));
        if (_busFaulted)
        {
            return;
        }

        // link4 (30d)  m_aob = m_au; m_dbout = m_aluo; m_au = ext32(m_dbin) + m_da[ry]
        //              write m_dbout at m_aob                                                         4
        await WriteWordAsync(stack + 2, (ushort)Low16(previous));
        if (_busFaulted)
        {
            return;
        }

        // mmiw2 (349)  m_aob = m_pc; m_ird = m_ir; m_da[m_sp] = m_au; m_au = m_pc + 2; read at m_aob  4
        A7 = stack + (uint)displacement;
    }

    /// <summary>
    /// "loads SR, then stops executing until an interrupt above the new mask (or level 7) arrives" (§5.5).
    /// `STOP #sr` — `stop1` takes the status word out of the queue and `aaa01` loads it and rolls the
    /// adder back, because the machine stops *inside* the instruction (MAME's `aaa01` does
    /// `m_au = m_au - 2`; #76's measurement of the single-step seam).
    /// <para>
    /// <b>The status word is a queue word, not a read.</b> Both states spend 2 clocks and touch
    /// nothing, so the instruction is 4 clocks and <b>no</b> bus cycle — and the handler's `FetchAsync`
    /// issued one, refilling the slot behind the head for an instruction that never consumes it. The
    /// corpus's clock column cannot see the difference (4 either way); its record for a supervisor
    /// `STOP` is `n 4` alone, and `--trace` reads `n 4` on both sides now.
    /// </para>
    /// </summary>
    async SimTask StopAsync(ushort op)
    {
        if (await PrivilegeCheckAsync(op))
        {
            return;
        }

        // stop1 (3a2)  m_ird = m_ir; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin; m_au = m_au + 2
        //              alu_and(m_dbin, 0x0000)                                                        2
        ushort status = await JumpWordAsync(0);
        await IdleAsync();

        // aaa01 (327)  m_ird = m_ir; m_pc = m_au; m_sr = m_isr = m_ftu & (SR_CCR|SR_SR)
        //              update_user_super(); update_interrupt(); m_au = m_au - 2; debugger_wait_hook() 2
        _sr = (ushort)(status & DefinedSr);
        await IdleAsync();
        _stopped = true;
        // the machine's loop keeps the successor so an `RTE` resumes past the STOP; the single-step
        // seam reports the opcode's own address instead (#76)
        _flowTransferred = true;
    }

    /// <summary>
    /// "raises exception 7 if V is set, does nothing otherwise: an overflow check" (§5.5).
    /// `TRAPV` — `trpv1` tests V, `trpv2` is the fall-through's one read (4 clocks), and `trpv3` is the
    /// entry's first state (4 + the frame).
    /// <para>
    /// The trap path's `trpv3` read is the one statement this core does not issue: the instruction's
    /// read at `m_aob`, before the frame, where <see cref="RaiseException"/>'s entry charges the
    /// own `n 4` instead. Both are 4 clocks, and the file is exact on both columns either way (34
    /// clocks on all 1 250 trap records) — but the trace separates them, and the record's first
    /// transaction is that read. `chkr2`'s trap is the same entry (`trap1`…`trap9`, pasted once in
    /// <see cref="CheckAsync"/>), so this read is the family's only divergence from its listing.
    /// </para>
    /// </summary>
    async SimTask TrapOnOverflowAsync(ushort op)
    {
        //   ours: `m_isr` is MAME's own copy of the status register; this core tests `_sr`, the one the
        //   machine's flags live in.
        //
        // trpv1 (06d)  m_aob = m_au; m_ir = m_irc; m_t = m_isr & SR_V; m_alub = m_dbin; m_ftu = m_sr  0
        if (!Branch(BranchCondition.V).Level)
        {
            // trpv2 (0e2)  m_ird = m_ir; m_pc = m_au; m_au = m_au + 2; read at m_aob                  4
            return;                              // the closing steps issue the state's one read
        }

        //   ours: `m_aob` is `trpv1`'s — the word **two** past the opcode, the prefetch the entry
        //   abandons — and that read is this state's 4 (the record's first transaction), where every
        //   other entry charges an `n 4` (FINDINGS row 88's one divergence). The entry raises SR first,
        //   as `trpv3` does, so the read is supervisor space even when the instruction ran in user mode.
        //
        // trpv3 (022)  m_sr = (m_sr & ~SR_T) | SR_S; update_user_super(); update_interrupt()
        //              m_au = m_da[16] - 2; alu_and(m_pc, 0xffff); read at m_aob                      4
        RaiseException((int)Decode.Vector(op), leadingReadAt: _au);
    }

    /// <summary>
    /// "pops the return address into PC" (§5.5).
    /// `RTS` — the return address's two words (`rts1`, `rts2`, data space), then `rts3`: the stack
    /// pointer moves past them, the target is read in <b>program</b> space, and the closing pair refills
    /// the queue behind it. Four reads and 16 clocks, no idle — and an odd target faults on `rts3`'s
    /// read, which is the state whose 4 the return owes (`ChargeAbortedReadAsync`, 1 237 records).
    /// </summary>
    async SimTask ReturnFromSubroutineAsync(ushort op)
    {
        //   ours: the pair is one `ReadLongAsync` — the high word at the stack pointer, the low one at
        //   `SP + 2`, merged as `set_16h`/`merge_16_32` do.
        //
        // rts1 (126)  m_aob = m_da[m_sp]; m_au = m_da[m_sp] + 2; alu_and(m_dbin, 0xffff)
        //             read at m_aob                                                                   4
        // rts2 (116)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob             4
        uint target = await ReadLongAsync(A7);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        // rts3 (303)  m_aob = merge_16_32(high16(m_at), m_dbin); m_da[m_sp] = m_au
        //             m_au = merge_16_32(high16(m_at), m_dbin) + 2; read at m_aob                     4
        A7 += 4;                                     // rts3 — m_da[m_sp] = m_au, before its read
        await RefillAsync(target);                   // rts3's read is the refill's first, `b`+`mmrw3` the second
        await ChargeAbortedReadAsync();
    }

    /// <summary>
    /// "pops SR, then PC: return from an exception; privileged" (§5.5).
    /// `RTE` and `RTR` — one method for two listings, because MAME's `rte_df` and `rtr_df` are the same
    /// four states (`rtr1`…`rtr4`) and the same tail (`jmal2`, then the pair): the status word at the
    /// stack pointer, the return address's two words, the target's read. No idle state; 20 clocks.
    /// <para>
    /// The status word is applied at `rtr4`, after the address's low word has been read and
    /// <b>before</b> the target's read, and only its defined bits are taken: `RTE` loads
    /// `m_ftu & (SR_CCR|SR_SR)` — it <em>is</em> the whole register — while `RTR` keeps the processor
    /// status and takes only the condition codes, `(m_ftu & SR_CCR) | (m_sr & SR_SR)`. The stack
    /// pointer is committed before the status is applied, which is what lets the user/supervisor swap
    /// happen afterwards. `RTE` tests privilege before its first access; `RTR` does not.
    /// </para>
    /// </summary>
    async SimTask ReturnFromInterruptAsync(ushort op)
    {
        bool fromException = op == 0x4E73;

        if (await PrivilegeCheckAsync(op))     // RTE is privileged, RTR is not — the decode's PRIV says which
        {
            return;
        }

        bool wasSupervisor = (_sr & 0x2000) != 0;

        // rtr1 (12a)  m_aob = m_da[m_sp]; m_au = m_da[m_sp] + 2; alu_and(m_dbin, 0xffff)
        //             read at m_aob                                                                   4
        ushort status = await ReadWordAsync(A7);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        A7 += 2;

        //   ours: the two words are one `ReadLongAsync` at the stack pointer, and `m_ftu = m_dbin` is
        //   `status` — the state latches the word it read first, which is the status register.
        //
        // rtr2 (12b)  m_aob = m_au; m_movemr = m_dbin; m_ftu = m_dbin; m_au = m_au + 2; read at m_aob 4
        // rtr3 (3c5)  m_aob = m_au; m_at = ext32(m_dbin); m_au = m_au + 2                             0
        uint target = await ReadLongAsync(A7);
        if (_busFaulted)
        {
            await ChargeAbortedReadAsync();
            return;
        }

        //   ours: the stack pointer's commit is the call below, and `SR_SR` is `SR_I|SR_S|SR_T`
        //   (MAME's own mask) — so `RTR` keeps the old interrupt mask, the supervisor bit and the trace
        //   bit and takes X/N/Z/V/C from the word it popped, while `RTE` loads the whole defined
        //   register (`rte_df`'s `m_new_sr = m_isr = m_ftu & (SR_CCR|SR_SR)`), then `update_user_super`.
        //
        // rtr4 (302)  set_16h(m_at, m_dbin); m_da[m_sp] = m_au
        //             m_sr = m_isr = (m_ftu & SR_CCR) | (m_sr & SR_SR); read at m_aob                 4
        A7 += 4;                                     // rtr4 — m_da[m_sp] = m_au, before the status
        _sr = fromException
            ? (ushort)(status & DefinedSr)
            : (ushort)((status & 0x001F) | (_sr & 0xA700));

        bool nowSupervisor = (_sr & 0x2000) != 0;
        if (wasSupervisor && !nowSupervisor)
        {
            // update_user_super — the two stack pointers change places with the mode
            uint userStack = _usp;
            _usp = A7;
            A7 = userStack;
        }

        // jmal2 (2b3)  m_aob = merge_16_32(high16(m_at), m_dbin)
        //              m_au = merge_16_32(high16(m_at), m_dbin) + 2; read at m_aob                    4
        await RefillAsync(target);
        await ChargeAbortedReadAsync();
    }

    /// <summary>
    /// "if the condition is true, falls through at once; otherwise decrements Dn's low word and
    /// branches back unless it reached −1: a counted loop with an early exit" (§5.5).
    /// `DBcc Dn,#d` — the counter branch. `dbcc1` evaluates the condition and builds the target,
    /// `dbcc2`/`dbcc3` decrement it and read the target, `dbcc4`/`roaw2` write the counter back and
    /// read the target's second word, and `dbcc6`/`bbci3`/`dbcc5` are the two paths that do not branch.
    /// <para>
    /// Two of the three paths have records and the third does not. The condition true is 12 clocks —
    /// `dbcc1`, `dbcc6`, then the two reads `bbci3` and the closing pair — and leaves the counter alone
    /// (1 257 records). The decrement that branches is 10: `dbcc1`, `dbcc3`'s read of the target, then
    /// `dbcc4`/`roaw2`'s read with the counter's commit (611). The 632 odd-target records are
    /// `dbcc3`'s read faulting, which owes its state's own 4 (<see cref="ChargeAbortedReadAsync"/>).
    /// The third path — the decrement that reaches `-1`, `dbcc5`'s read then `dbcc4` — is 14 clocks and
    /// has <b>no</b> record: every one of the file's 2 500 has a counter of 40 or more.
    /// </para>
    /// </summary>
    async SimTask DecrementAndBranchAsync(ushort op)
    {
        int reg = FtuRegister;

        //   ours: the condition is a flag test, not a machine state — `Condition` reads `_sr` — and the
        //   target `dbcc1` builds is this core's `ConsumedAddress` plus the queue's own word, taken
        //   where the branch takes it. The 2 clocks below are `dbcc1`'s, on every path.
        //
        // dbcc1 (06c)  m_t = 0; m_au = ext32(m_dbin) + m_pc                                          2
        bool satisfied = Branch(BranchCondition.Cc).Level;
        uint counter = (uint)((short)(_d[reg] & 0xFFFF) - 1) & 0xFFFF;

        if (satisfied)
        {
            //   ours: `dbcc1`'s 2 and `dbcc6`'s are one run above the read, and `bbci3`'s read is the
            //   displacement's pop — the slot behind it is refilled, which is the word the closing pair
            //   then reads.
            //
            // dbcc6 (0c6)  m_ird = m_ir; m_au = m_pc + 2                                              2
            // bbci3 (0c5)  m_aob = m_au; m_au = m_au + 2; read at m_aob                               4
            await ClocksAsync(4);
            await FetchAsync();
            return;
        }

        await IdleAsync();                           // dbcc1's 2, before anything is read

        if (counter != 0xFFFF)
        {
            //   ours: the displacement is the queue's own word, so its pop is free — the fetch it would
            //   issue is the one the branch abandons (611 records read the target's pair only).
            //
            // dbcc2 (046)  m_aob = m_au; m_alub = m_da[ry]; m_at = m_au; m_au = m_pc + 2
            //              alu_and(m_da[ry], 0xffff)                                                  0
            short displacement = (short)await JumpWordAsync(0);
            if (_busFaulted)
            {
                return;
            }

            //   ours: `m_t` is the counter's test in this core — the decrement above — and
            //   `m_pc = m_au` is the frame's own declaration below.
            //
            // dbcc3 (175)  m_t = m_isr & SR_Z; m_pc = m_au; m_au = m_at + 2; alu_add(m_alub, 0xffff)
            //              read at m_aob                                                              4
            //
            // an odd target's frame saves the *target* past its own word, not the counter MAME's `m_pc`
            // had retired: WinUAE's tester answers `target + 2` where MAME's trace saves `instruction + 4`
            // (CONFORMANCE.md §3, #72).
            uint target = ConsumedAddress + (uint)displacement;
            FrameSavesOnFetch(target + 2);
            await RefillAsync(target);
            if (_busFaulted)
            {
                await ChargeAbortedReadAsync();
                return;
            }

            //   ours: `roaw2` is the word block's own tail (`AluWordAsync`'s), the ROM sharing it; here
            //   its `set_16l` is the counter and its read is the refill's second.
            //
            // dbcc4 (0c7)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2                   0
            // roaw2 (08b)  m_ird = m_ir; set_16l(m_da[ry], m_aluo); m_au = m_pc + 2; read at m_aob    4
            Set16L(reg, counter);
            return;
        }

        //   ours: the counter reached −1 and the branch still read the target; the listing then reads
        //   the stream's own word before `dbcc4`'s second read. No record has this path (above).
        //
        // dbcc5 (007)  m_aob = m_pc; m_ird = m_ir; m_au = m_pc + 2; read at m_aob                     4
        await ClocksAsync(4);
        await FetchAsync();
        if (_busFaulted)
        {
            return;
        }

        Set16L(reg, counter);
    }

    // =========================================================================================
    // The dispatch's families — where the file that held them went (#201)
    // =========================================================================================
    //
    // `M68000.Instructions.cs`'s remaining members are, by the map's own rule
    // (`design/cpu-silicon.md` §1), scripts: each names a listing's states for one family shape, and
    // the entry that picks between them is `Decode.EntryOf`'s. They land here family by family; the
    // comment above each says which slice of #201 it came with where the move needed one.
    //
    // MOVE.B first, because it is the one every reading of the old file gets wrong: `IsScriptedMove`
    // is lines 2 and 3 only, and the byte form's body was never dead code — it is this family's
    // script, with its own idle placement (`SpendsAddressIdle`, `WriteEaAfterIdleAsync`).

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// The line's dispatcher: a scripted word goes to the MOVE scripts, and the shapes without one stay here, named by the class the decode gave them.
    /// </summary>
    SimTask MoveAsync(ushort op, int size)
    {
        if (Decode.IsScriptedMove(op))
        {
            Claim("script:move");
            return MoveScriptAsync(op, size);
        }

        return MoveByteAsync(op, size);
    }

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// `MOVE.B`'s body: the source, the flags MOVE leaves, and the destination class.
    /// </summary>
    async SimTask MoveByteAsync(ushort op, int size)
    {
        int sourceReg = op & 0x7;
        int sourceMode = (op >> 3) & 0x7;
        int destinationMode = (op >> 6) & 0x7;
        int destinationReg = (op >> 9) & 0x7;

        uint value = await ReadEaAsync(sourceMode, sourceReg, size);
        if (_busFaulted) return;

        // The flags are the corpus's, and they are set by the *move*, not by the store landing: a
        // destination that faults on an odd address still leaves N, Z, V and C read off the value
        // that was on its way there (the model's `move()` updates the status, then the bus cycle
        // raises the address error).
        if (destinationMode != 1)
        {
            SetLogicFlags(value, size);
        }

        // MAME's `move_bw` blocks charge the EA's own 2 clocks **per operand**, but the machinery's
        // idle is one per instruction: a source that has the state spends it, and a *second* block
        // builds its address without one. The destination block's own rule is narrower still: a
        // `-(An)` destination has **no** idle state at all (`move_bw`'s destination reuses the
        // machinery's — 281 records of MOVE.b are exactly 2 over when it spends one, and the
        // corpus's `length` carries none for `D2,-(A7)` either), while an *indexed* destination
        // spends `aixw0`'s, unless the source already spent the shared one. The word and long forms
        // are scripts and never take this path.
        bool sourceSpentTheIdle = SpendsAddressIdle(sourceMode, sourceReg);
        bool destinationReusesTheIdle =
            destinationMode == 4 || (destinationMode == 6 && sourceSpentTheIdle);

        if (destinationReusesTheIdle)
        {
            await WriteEaAfterIdleAsync(destinationMode, destinationReg, size, value);
        }
        else
        {
            await WriteEaAsync(destinationMode, destinationReg, size, value);
        }

        if (_busFaulted) return;

        // aixw1's own idle, spent after the store and before the instruction's closing read — one
        // wait with that read inside it (`prefetch: true`), which is where the closing steps put it
        if (sourceSpentTheIdle && destinationMode == 6)
        {
            await ClocksAsync(2, prefetch: true);
        }
    }

    // ---- line 0: the immediates, the bit operations' neighbours, and the status forms --------------
    //
    // `Line0Async` is the line's entry (its scripts' own tests, in the listing's order) and
    // `Line0ImmediateBodyAsync` is the byte-size immediate family's states — the one size whose
    // immediates no script block claims (`IsScriptedImmediateWord`/`Long` are sizes 1 and 2).
    // `AddValue`/`SubtractValue` came with it: the ALU does not own them (`AluAdd16`/`AluSub16` are
    // the die's own 16-bit adders with no size mask), and they are the size-masked sum/difference the
    // immediate and quick shapes ask for. `ImmediateToCcrOrSrAsync` is line 0's status family, whose
    // four `stiw` states are named in its own block.

    /// <summary>
    /// "the only bit op that is pure read" (§5.3).
    /// Line 0's dispatcher: the immediate and bit block, whose order is the decode's (the to-CCR/to-SR terms first, then the bit operations, then MOVEP and the immediates), so the word that arrives here is one no script claimed.
    /// </summary>
    SimTask Line0Async(ushort op)
    {
        int size = FtuSize;
        int mode = FtuMode;
        int reg = FtuRegister;
        int operation = (op >> 9) & 0x7;

        if (Decode.IsImmediateToStatus(op))
            return ImmediateToCcrOrSrAsync(op, operation);

        // the long immediates are scripts (M68000.Scripts.cs): o#l1/o#w1 and #79's tails
        if (Decode.IsScriptedImmediateLong(op)) { Claim("script:immediate-long"); return ImmediateLongAsync(op); }

        // MOVEP sits in the bit-operation block's space: mode 001 (address-register direct, which no bit
        // operation can use) with bit 8 set — and it is a script now (M68000.Scripts.cs: mpiw1…mpol3),
        // its four byte accesses being the states. Its own bits 7-6 are the form, so a word form has
        // size 0 — testing size here sent every MOVEP.w memory → register into the bit-operation path,
        // where it silently did nothing.
        if (Decode.IsScriptedMovep(op)) { Claim("script:movep"); return MovepAsync(op); }

        // the bit operations: bit 8 selects the register form (BITNUM in Dn), the 0x08xx block is the
        // static form (bit number in the instruction word's bits 11-9). Reading bit 8 as "immediate"
        // sent every static form (BTST #0,D1 and friends) down the immediate-arithmetic path instead,
        // where operation 4 means nothing and the flags were left as they were. The four are scripts
        // (M68000.Scripts.cs), one method each and a fifth for `BTST Dn,#data`.
        if (Decode.IsScriptedBitOperation(op)) { Claim("script:bit-operation"); return BitOperationAsync(op); }
        return Line0ImmediateBodyAsync(size, mode, reg, operation);
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// Line 0's immediate families: the operand is read, the ALU runs, the memory form writes back.
    /// </summary>
    async SimTask Line0ImmediateBodyAsync(int size, int mode, int reg, int operation)
    {

        uint immediate = await ReadImmediateAsync(size);
        if (_busFaulted) return;

        if (mode == 0)
        {
            uint mask = SizeMask(size);
            uint old = _d[reg] & mask;
            uint result = operation switch
            {
                0 => old | immediate,          // ORI
                1 => old & immediate,          // ANDI
                2 => SubtractValue(old, immediate, size),  // SUBI
                3 => AddValue(old, immediate, size),       // ADDI
                5 => old ^ immediate,          // EORI
                _ => old,                      // CMPI
            };

            if (operation == 6)   // CMPI: a comparison, so X is untouched
            {
                SetCompareFlags(immediate, old, old - immediate, size);
                return;
            }

            _d[reg] = (_d[reg] & ~mask) | (result & mask);
            if (operation == 3) SetAddFlags(immediate, old, result, size);
            else if (operation == 2) SetSubFlags(immediate, old, result, size);
            else SetLogicFlags(result, size);

            return;
        }

        // adrw1/adrw2 (or the byte shapes' pair): the address and its read are the scripts'
        // block's states, named once in `ReadSmallEaAsync` (#201)
        uint? ea = await ReadSmallEaAsync(mode, reg, size);
        if (ea is null) return;

        uint address = ea.Value;
        uint current = _dbin;

        uint computed = operation switch
        {
            0 => current | immediate,
            1 => current & immediate,
            2 => SubtractValue(current, immediate, size),
            3 => AddValue(current, immediate, size),
            5 => current ^ immediate,
            _ => current,
        };

        if (operation == 6)   // CMPI: a comparison, so X is untouched
        {
            SetCompareFlags(immediate, current, current - immediate, size);
            return;
        }

        await WriteAtAsync(address, size, computed);
        if (_busFaulted) return;
        if (operation == 3) SetAddFlags(immediate, current, computed, size);
        else if (operation == 2) SetSubFlags(immediate, current, computed, size);
        else SetLogicFlags(computed, size);

    }

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The sum of two operands, masked to the operation's size.
    /// </summary>
    uint AddValue(uint left, uint right, int size) => (left + right) & SizeMask(size);

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The difference of two operands, masked to the operation's size.
    /// </summary>
    uint SubtractValue(uint left, uint right, int size) => (left - right) & SizeMask(size);

    /// <summary>
    /// "combines a constant with the whole status register; privileged" (§5.1).
    /// ORI / ANDI / EORI to CCR and to SR — the same three operations on the status register, with the
    /// SR forms privileged and their unused bits written back as zero.
    /// </summary>
    /// <remarks>
    /// The clocks are the script's own (ADR 0015 §5). `stiw1`…`stiw4` are four idle states of two
    /// clocks each, and the to-CCR form adds **one more** four-clock state — <c>o#w1</c>, the immediate
    /// word's own bus state, which MAME's script performs as a cycle and this core's queue answers for
    /// free. That extra 4 is the whole of the fetch-model difference this family carries, and it is why
    /// the two forms read 12 and 8 in the corpus's clock column rather than one number
    /// (<c>tests/680x0/LENGTH.md</c> §5).
    /// </remarks>
    async SimTask ImmediateToCcrOrSrAsync(ushort op, int operation)
    {
        const ushort DefinedSr = 0xA71F;

        bool toStatusRegister = Decode.Priv(op);

        // the privilege check IS the script's first state — `andi_i16u_sr` branches to
        // S_PRIVILEDGE before `o#w1`, so a user-mode record never reads the immediate word and
        // pays no bus cycle for it (1 207 + 1 301 + 1 222 records were 4 clocks over until the
        // fetch moved behind this test)
        if (await PrivilegeCheckAsync(op))
        {
            return;
        }

        int clocks = 0;                                    // the script's own time, never a field

        // o#w1 (2b9)  the immediate word's bus state — 4 clocks and no access here, because the queue
        //             already holds the word; the to-SR form's fetch below *is* a cycle, so only the
        //             CCR form charges this state                                                     4
        if (!toStatusRegister)
        {
            clocks += 4;
        }

        uint immediate = await FetchAsync();
        if (_busFaulted) return;

        // stiw1 (1cc)  m_ftu = m_sr; m_au = m_pc - 2                                                  2
        clocks += 2;
        // stiw2 (307)  alu_or8(m_ftu, m_dt)                                                           2
        clocks += 2;
        // stiw3 (320)  m_movemr = m_dbin; m_ftu = m_aluo; m_au = m_au + 2                            2
        clocks += 2;

        ushort mask = toStatusRegister ? DefinedSr : (ushort)0x00FF;
        ushort value = (ushort)(immediate & mask);

        _sr = operation switch
        {
            0 => (ushort)(_sr | value),                    // ORI
            1 => (ushort)(_sr & (value | ~mask)),          // ANDI
            _ => (ushort)(_sr ^ value),                    // EORI
        };

        _sr = (ushort)(_sr & DefinedSr);

        // stiw4       the write itself — `WriteStatusRegister` is the one home of the store              2
        clocks += 2;

        if (!toStatusRegister)
        {
            // the four status states are spent before the instruction's closing fetch, and the read the
            // closing steps issue rides inside the wait (`prefetch: true`) — the same one wait the
            // closing helper used to make, one state earlier than it could name
            await ClocksAsync(clocks, prefetch: true);
            return;
        }

        // the to-SR script's tail is the status moves' own: four 2-clock states (`stiw1`…`stiw4`) and
        // then **two** program reads at the instruction's own next word (`malw3` then the branch's
        // `mmrw3`), because a write to SR can change which stack and bus the CPU runs on.
        // `CloseInstructionAsync` would issue only the first of the two, so the tail is spent here and
        // the refill marks the flow transferred — 1 199 + 1 293 + 1 278 supervisor records were exactly
        // 4 clocks short with a single trailing fetch.
        await ClocksAsync(clocks);
        await RefillAsync(ConsumedAddress + 2);
    }

    // ---- line 4: the line, its residue, and the misc column ----------------------------------------
    //
    // `Line4Async`'s chain is the line's own order (the status moves first, because `0x46xx`/`0x44xx`
    // collide with NOT and NEG/CLR; then the single-operand drives in all three sizes; then LEA and
    // CHK), and `Line4BodyAsync` is what is left when those claim: `EXT.W` and the misc column.
    // `MiscAsync` is NOP…RESET, the returns, LINK/UNLK, TRAP, STOP and MOVE USP — every one of them
    // either its own script or the exception the part raises.

    /// <summary>
    /// "replaces the operand with 0 − operand" (§5.2).
    /// Line 4's dispatcher: the single-purpose block — the status moves, LEA/PEA, CHK and the RMW families — with the words a script owns already routed away, so the arm here is the class the decode named.
    /// </summary>
    SimTask Line4Async(ushort op)
    {
        // MOVE to SR / to CCR — the 0x46xx and 0x44xx blocks otherwise collide with NOT and NEG/CLR.
        // Scripted (M68000.Scripts.cs): both read their operand, idle 4 clocks and refill the queue;
        // MOVE from SR is the same block in the other direction (`0x40C0`, below in the line-4 cases)
        if (Decode.IsScriptedMoveToStatus(op)) { Claim("script:status-move"); return MoveToStatusAsync(op); }

        // MOVE from CCR (0x42C0–0x42FF, i.e. the whole 0x42xx block with operand size 11) is a 68010
        // instruction: on this 68000 it is not an instruction at all. Executing it was not a cosmetic
        // problem — EmuTOS's _detect_cpu probes exactly here first (bios/processor.S: MOVEW_CCR_D0,
        // commented "legal on 68010+") and only an illegal-instruction trap tells it "68000". With the
        // probe silently succeeding, _mcpu came back non-zero, _longframe was set, and every exception
        // frame afterwards carried a word the 68000 does not push: the first BIOS trap read its
        // argument two bytes high (a0 = $74CA0000 instead of $000074CA) and the ROM panicked at
        // _getmpb, about 170 frames into the boot.
        if (Decode.IsMoveFromCcr(op))
        {
            RaiseException((int)Decode.Vector(op));
            return default;      // 68010+ — the boundary takes vector 4
        }

        // scripted (M68000.Scripts.cs): NOT/CLR/NEG/NEGX/TST .l — one RMW block (nnml1 -> nnml2 ->
        // morw2, or tsml1/tsml2 for TST), which is where the table had nothing to charge: CLR.l's
        // clock column was 8 short on 1 580 records because the microcode charges two states there
        if (Decode.IsScriptedSingleOperandLong(op)) { Claim("script:single-operand-long"); return SingleOperandLongAsync(op); }

        // and the same five in .w, over the word block: adrw1/adrw2, pinw1/pinw2, pdcw1/pdcw2,
        // adsw1/adsw2, aixw*, abwl1/abll3, then nnmw1 + morw2 (TST: tsmw1 + mmrw3)
        if (Decode.IsScriptedSingleOperandWord(op)) { Claim("script:single-operand-word"); return SingleOperandWordOrByteAsync(op, 1); }

        // and in .b over the *same* block — the byte forms are the word ones with a lane and a
        // one-byte unit step (A7's step stays two). CLR reads the byte it zeroes, which is the
        // whole of the byte clock column: 4 clocks on every memory record
        if (Decode.IsScriptedSingleOperandByte(op)) { Claim("script:single-operand-byte"); return SingleOperandWordOrByteAsync(op, 0); }

        // LEA — scripted (M68000.Scripts.cs): leaa1/leaa2, lead1/lead2, leax0-leax4 and the
        // absolutes' laaw1/laal1/laal2 are the whole instruction — the address is the result, so
        // the EA block's states are its clocks and it has no `_own`. The script also traps the eight
        // encodings the part does not decode (modes 0, 1, 3, 4 and mode 7's four data registers),
        // which the EA machine ran against address 0.
        if (Decode.IsScriptedLea(op)) { Claim("script:lea"); return LeaAsync(op); }

        // CHK (bits 8-6 = 110) — scripted (M68000.Scripts.cs): `CHK <ea>,Dn` traps when a *signed* Dn
        // is outside 0 … bound, and the two subtraction states that decide it are the whole
        // instruction — chkm1/chkr1, chkr2 and chkr3 are its six clocks, chkr2 branching straight to
        // the trap is why the trap path is four. The flags left behind are the *second* comparison's —
        // N and Z from the value, V and C cleared — and its three shapes' frames were two bytes high on
        // all 410 failing records until the predecrement write path began a fetch state.
        if (Decode.IsScriptedChk(op)) { Claim("script:chk"); return CheckAsync(op); }
        return Line4BodyAsync(op);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 4's residue: `EXT.W` and the misc column. **The five single-operand families are not
    /// here**: `CLR`, `NEG`, `NOT`, `NEGX` and `TST` in all three sizes are `IsScriptedSingleOperand*`
    /// terms, claimed in `Line4Async` before this body is reached, and `MOVE from SR`/`MOVE from CCR`
    /// are `IsScriptedMoveToStatus`/`IsMoveFromCcr`'s. The NEGX/CLR/NEG/NOT/TST arms that stood here
    /// were therefore unreachable code (#201 — the golden proves it: no word of the 65 536 claims
    /// `line:4` after reaching them, and the corpus and the golden are unmoved by their deletion).
    /// </summary>
    async SimTask Line4BodyAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        switch ((op >> 8) & 0xF)
        {
            case 0x8:   // NBCD / SWAP / EXT / PEA / MOVEM store — EXT.W is the one left unscripted
            {
                if (Decode.IsScriptedSwap(op))   // SWAP Dn — scripted (M68000.Scripts.cs): swap1/swap2
                {
                    Claim("script:swap");
                    await SwapAsync(op);
                    return;
                }

                if (Decode.IsExtendWord(op))   // EXT.W Dn
                {
                    _d[reg] = Set16L(_d[reg], (ushort)((uint)(ushort)(short)(sbyte)(_d[reg] & 0xFF)));
                    SetLogicFlags(_d[reg] & 0xFFFF, 1);
                    return;
                }

                if (Decode.IsScriptedExtendLong(op))   // EXT.L Dn — scripted: extr1/extr2
                {
                    Claim("script:ext");
                    await ExtendLongAsync(op);
                    return;
                }

                // MOVEM registers → memory is scripted (M68000.Scripts.cs): shares this block with
                // EXT, where 0x4880/0x48C0 with a mode and a register is the transfer and only its
                // mode-0 form (0x4880-0x4887/0x48C0-0x48C7) is EXT.W/EXT.L Dn. Without this the
                // instruction fell through to NBCD below, which is exactly the shape of "memset wrote
                // one zero byte per movem and walked its pointer down through the stack".
                if (Decode.IsScriptedMovemStore(op))
                {
                    Claim("script:movem");
                    await MovemStoreAsync(op);
                    return;
                }

                // PEA is a script (M68000.Scripts.cs): peaa1, pead1-pead3, peax0-peax6 and the
                // absolutes' paaw1/paaw2, paal1/paal2 — and the instruction's read lands BEFORE the
                // two stores for the effective-address classes and AFTER them for the absolutes.
                // The handler wrote first and let the closing fetch follow (exact on the clock
                // column, wrong on the bus), and it pushed address 0 for the modes the part does not
                // decode — both fixed in the method, where the class is decided.
                if (Decode.IsScriptedPea(op))
                {
                    Claim("script:pea");
                    await PeaAsync(op);
                    return;
                }

                // NBCD is a script (M68000.Scripts.cs): nbcr1/nbcr2/nbcr3 in a register, and
                // nbcm1/asbb6/morw2 in memory after the byte EA block — and its PC-relative and
                // immediate encodings, which the ROM has no script for, trap inside the method where
                // the EA is decided. Until the port this block read address 0 and stored to it.
                if (Decode.IsScriptedBcdNegate(op))
                {
                    Claim("script:nbcd");
                    await NegateBcdAsync(op);
                    return;
                }

                // nothing else reaches this block: SWAP, EXT, MOVEM's store, PEA and NBCD are the
                // whole of `0100 1000 …`, and every one of them returned above
                return;
            }

            case 0xA:   // TST / TAS
            {
                // TAS is a script (M68000.Scripts.cs): tasr1/tasr2 in a register, adrw1/adrw2 →
                // tasm1 → tasm2 → the closing pair in memory — and `tasm1` is the 2-clock state
                // between the read and the write that both corpora time (a byte `TAS (An)` is 14
                // clocks, not 12). 2 108 MAME records and 6 828 CLK records were exactly 2 short
                // before row 81 put that charge in the handler; the script carries it now.
                if (Decode.IsScriptedTas(op))
                {
                    Claim("script:tas");
                    await TestAndSetAsync(op);
                    return;
                }

                // TST in all three sizes is `IsScriptedSingleOperand*`'s, claimed in `Line4Async`;
                // this read is what a word that got here would have done, and no word of the 65 536
                // does (`decode-golden`'s handler column has no `line:4` row in `0x4Axx` but TAS's).
                uint current = await ReadEaAsync(mode, reg, size);
                if (_busFaulted) return;
                SetLogicFlags(current, size);
                return;
            }

            case 0xC:   // MOVEM memory → registers — scripted (M68000.Scripts.cs): popm*/ldmr*
                Claim("script:movem");
                await MovemLoadAsync(op);
                return;

            case 0xE:
                await MiscAsync(op);
                return;
        }

        RaiseException((int)Decode.Vector(op));   // illegal / unimplemented
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 4's misc column: NOP…RESET, the returns, LINK/UNLK, TRAP, STOP and MOVE USP.
    /// </summary>
    async SimTask MiscAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        switch (op)
        {
            case 0x4E71:   // NOP
                return;

            case 0x4E70:   // RESET
                if (await PrivilegeCheckAsync(op))
                {
                    return;
                }

                // The die's script, one block per micro-state (`scripts/microcode-walk.py --op 4e70`;
                // the states' own charge is 2 and an access is 4). Thirty-one passes of rset3/rset4 take
                // 0xFFFFFFFE to 0xFFFFFFC0 (six low bits zero), so the hold is `4 + 4 × 31 = 128` clocks
                // derived from the loop and the line is low for 124 of them; the one read is issued where
                // the die issues it — in rset5, after the hold.
                //
                //   ours: a state's statements are computed and then awaited in state order, so the count
                //   is taken before the clocks are spent — `passes` is rset3/rset4's branch taken once and
                //   the two waits further down repeat it (every state waits on its own, #92).
                //
                // rset1 (3a6)  m_ird = m_ir; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin;
                //              m_au = m_au + 2; alu_and(m_dbin, 0)                                    2
                AtEqualsAu();                    // rset1  m_pc = m_au — the position, kept in AT
                FtuConstant(0);                  // rset1  alu_and(m_dbin, 0) — the constant the countdown starts from
                //
                // rset2 (27b)  m_ir = m_irc; m_au = ext32(m_aluo) - 2; m_reset_cb(1)                  2
                AuEqualsFtu();
                AuPlus(AuConstant.MinusTwo);      // rset2  m_au = ext32(m_aluo) - 2
                // rset3 (0e4)  m_au = m_au - 2                                                        2
                // rset4 (114)  m_t = !(m_au & 0x3f); if(!m_t) goto rset3                              2
                //
                //   ours: rset1's and rset2's clocks are hoisted out of the two blocks above, and
                //   rset2's assert follows its 2 clocks, as the listing has it (`m_icount -= 2` before
                //   `m_reset_cb(1)`). The countdown's own waits sit **inside** the state now: the loop
                //   is the adder's, and one iteration is rset3's instant and rset4's — one instant per
                //   state, not one run, which is also why the pair `ClocksAsync(4 + 4 × passes)` the
                //   old table used is the same number.
                await IdleAsync();               // rset1  2 clocks
                await IdleAsync();               // rset2  2 clocks
                DriveReset(asserted: true);      // rset2  m_reset_cb(1) — /RESET low
                while (!Branch(BranchCondition.Auz).Level)         // rset4  m_t = !(m_au & 0x3f)
                {
                    AuPlus(AuConstant.MinusTwo);  // rset3  m_au = m_au - 2
                    await IdleAsync();            // rset3  2 clocks
                    await IdleAsync();            // rset4  2 clocks
                }

                //
                // rset5 (064)  m_reset_cb(0); m_aob = m_pc; m_ird = m_ir; m_au = m_pc + 2;
                //              read at m_aob                                                          4
                DriveReset(asserted: false);     // rset5  m_reset_cb(0) — /RESET high
                AuEqualsAt();                    // rset5  m_au = m_pc + 2 — the position comes back
                await TrailingFetchAsync();      // rset5  read at m_pc (the instruction's one access)
                return;

            case 0x4E73:   // RTE — scripted (M68000.Scripts.cs): rte_df's rtr1..rtr4 + jmal2
                Claim("script:rte");
                await ReturnFromInterruptAsync(op);
                return;

            case 0x4E75:   // RTS — scripted (M68000.Scripts.cs): rts1..rts3 + the pair
                Claim("script:rts");
                await ReturnFromSubroutineAsync(op);
                return;

            case 0x4E76:   // TRAPV — scripted: trpv1/trpv2 on the fall-through, trpv3 then the entry
                Claim("script:trapv");
                await TrapOnOverflowAsync(op);
                return;

            case 0x4E77:   // RTR — scripted: rtr_df is rte_df's four states and their tail
                Claim("script:rtr");
                await ReturnFromInterruptAsync(op);
                return;

            case 0x4E72:   // STOP — scripted: stop1 + aaa01, and the status word is a queue word
                Claim("script:stop");
                await StopAsync(op);
                return;
        }

        if (Decode.IsTrap(op))   // TRAP #n
        {
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (Decode.IsScriptedLink(op))   // LINK
        {
            // scripted (M68000.Scripts.cs): link1..link4 + mmiw2. The handler wrote `An` *after* both
            // stores and the stack pointer *before* them; the listing has it the other way round on
            // both (link3 commits the register before the first store, mmiw2 publishes the stack
            // pointer after the second), so a faulting store leaves the two registers where the part
            // does
            Claim("script:link");
            await LinkAsync(op);
            return;
        }

        if (Decode.IsScriptedUnlink(op))   // UNLINK
        {
            // scripted (M68000.Scripts.cs): unlk1..unlk4, with the frame's saved counter taken from the
            // boundary's word and the stack pointer committed after both reads. An odd An therefore enters
            // the address error with the stack pointer untouched and saves `opcode + 4` — which is the
            // 1 115 records the file was red on, in both columns
            Claim("script:unlink");
            await UnlinkAsync(op);
            return;
        }

        if (Decode.IsScriptedUserStackMove(op))   // MOVE An,USP (bit 3 clear) / MOVE USP,An (bit 3 set)
        {
            // scripted (M68000.Scripts.cs): lusp1 + leaa2 one way, susp1 + extr2 the other, neither
            // with a state of its own for the write — `leaa2` is LEA's tail and `extr2` EXT.L's
            if (await PrivilegeCheckAsync(op))
            {
                return;
            }

            if ((op & 0x0008) != 0)
            {
                Claim("script:move-usp");
                await MoveFromUserStackAsync(op);
            }
            else
            {
                Claim("script:move-usp");
                await MoveToUserStackAsync(op);
            }

            return;
        }

        if (Decode.IsScriptedJsr(op))   // JSR
        {
            // scripted (M68000.Scripts.cs): the seven `jsr_*` scripts — the target's read before the push,
            // the shape's own leading idle run, the free extension word, and a frame that saves the counter
            // past the last extension word
            Claim("script:jsr");
            await JumpSubroutineAsync(op);
            return;
        }

        if (Decode.IsScriptedJump(op))   // JMP
        {
            // scripted (M68000.Scripts.cs): the seven `jmp_*` scripts. The target's read is `bbci3` — not a
            // fetch state — so an odd target's frame saves `opcode + 2` on every shape (911 records), and
            // the shape's idle run is charged here because a jump never runs the closing fetch that spends
            // `_own` (which is why the clock column was short by 2/4/6/8 per shape before the port)
            Claim("script:jmp");
            await JumpAsync(op);
            return;
        }

        RaiseException((int)Decode.Vector(op));
    }

    // ---- line 5: the quicks, the two condition families, and the one RMW whose address is once ---
    //
    // `Line5Async` is the line's entry — `Scc` and `DBcc` in size 3, the long quicks, then
    // `ADDQ`/`SUBQ` by destination class — and `Line5MemoryAsync` is the memory form, the one
    // read-modify-write whose operand can carry extension words, so its address is resolved once and
    // the store goes to it.

    /// <summary>
    /// "subtracts 1–8" (§5.2).
    /// Line 5's dispatcher: ADDQ/SUBQ in three sizes, and size 3's Scc and DBcc, which the mode field separates.
    /// </summary>
    SimTask Line5Async(ushort op)
    {
        int size = FtuSize;
        if (size == 3)
        {
            // Scc is a script (M68000.Scripts.cs): sccr1/sccr2/roaw2/nbcr3 in a register and
            // sccb1/sccb3/sccb2/morw2 in memory, and its 2 clocks when the condition holds are
            // `nbcr3`'s — so nothing is charged here and no `_own` is set
            if (Decode.IsScriptedScc(op)) { Claim("script:scc"); return SetConditionAsync(op); }

            // DBcc is a script (M68000.Scripts.cs): dbcc1's leading 2, the two paths that fall
            // through (dbcc6/bbci3 and dbcc5) and the two that branch (dbcc3, then dbcc4/roaw2), with
            // the counter's commit after the last read and the target's read as the refill's first
            if (Decode.IsScriptedDecrementBranch(op)) { Claim("script:dbcc"); return DecrementAndBranchAsync(op); }
        }

        // the long quicks are scripts (M68000.Scripts.cs): raql1/maql1 and #79's tails
        if (Decode.IsScriptedQuickLong(op)) { Claim("script:quick-long"); return QuickLongAsync(op); }

        int data = (op >> 9) & 0x7;
        if (data == 0) data = 8;
        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 1)
        {
            SetA(reg, GetA(reg) + (uint)((op & 0x0100) != 0 ? -data : data));
            return default;
        }

        if (mode == 0)
        {
            uint inRegister = _d[reg] & SizeMask(size);
            uint registerResult;
            if ((op & 0x0100) != 0)
            {
                registerResult = (inRegister - (uint)data) & SizeMask(size);
                SetSubFlags((uint)data, inRegister, registerResult, size);
            }
            else
            {
                registerResult = (inRegister + (uint)data) & SizeMask(size);
                SetAddFlags((uint)data, inRegister, registerResult, size);
            }

            _d[reg] = (_d[reg] & ~SizeMask(size)) | registerResult;
            return default;
        }

        return Line5MemoryAsync(op, data, mode, reg, size);
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// Line 5's memory form: ADDQ/SUBQ to memory, the one read-modify-write whose address is resolved once.
    /// </summary>
    async SimTask Line5MemoryAsync(ushort op, int data, int mode, int reg, int size)
    {

        // The memory form is the one read-modify-write whose operand can carry extension words, so its
        // address is resolved once here and the store goes to that address: resolving it a second time
        // (as ReadEaAsync + WriteEaAsync would) fetched the *next instruction's* opcode word as a second
        // displacement, wrote to it and skipped a word — which is how EmuTOS's VBL handler died on its
        // first `subq.w #1,_vblsem.w`, with an address error at 0x004EB9 (the following `jsr` word).
        // the operand's address and its read are the scripts' block's byte/word states
        uint? ea = await ReadSmallEaAsync(mode, reg, size);
        if (ea is null) return;
        uint addAddress = ea.Value;
        uint current = _dbin;
        uint result;
        if ((op & 0x0100) != 0)
        {
            result = (current - (uint)data) & SizeMask(size);
            await WriteAtAsync(addAddress, size, result);
            if (_busFaulted) return;
            SetSubFlags((uint)data, current, result, size);
        }
        else
        {
            result = (current + (uint)data) & SizeMask(size);
            await WriteAtAsync(addAddress, size, result);
            if (_busFaulted) return;
            SetAddFlags((uint)data, current, result, size);
        }

    }

    // ---- line 6: the branches ---------------------------------------------------------------------
    //
    // The line is two scripts and no handler: `BSR`'s two prologues take the displacement out of the
    // queue itself or from the opcode, and the conditional branches' `bbci1`/`bbci2` (byte) and
    // `bbcw1`/`bbcw3`/`malw3` (word) with the taken arm's `bbci3` + `b`/`mmrw3` are the other. What is
    // left is the choice between them, and it is `Decode.IsScriptedBranch`/`IsScriptedConditionalBranch`.

    /// <summary>
    /// "pushes the address of the next instruction, then branches: a subroutine call" (§5.5).
    /// Line 6's dispatcher: BRA, BSR and the conditional branches. A scripted branch never reaches the arms below — the prologue reads its displacement out of the queue, so the word form costs no read here.
    /// </summary>
    SimTask Line6Async(ushort op)
    {
        // scripted (M68000.Scripts.cs): the two prologues bsrw1..bsrw3/bsri1..bsri3 take the
        // displacement out of the queue itself or from the opcode, so the word form costs no read
        // and the return address is latched after the pop (1 271 records wanted the target in the
        // frame, and the six `BSR.w` records wanted the free extension word)
        if (Decode.IsScriptedBranch(op)) { Claim("script:bsr"); return BranchSubroutineAsync(op); }

        // the conditional branches are a script too (M68000.Scripts.cs): `bbci1`/`bbci2` for the byte
        // form, `bbcw1`/`bbcw3`/`malw3` for the word one, and the taken arm's `bbci3` + `b`/`mmrw3`.
        // The two are the whole line: `IsScriptedConditionalBranch` is every condition but `BSR`'s
        if (Decode.IsScriptedConditionalBranch(op))
        {
            Claim("script:bcc");
            return BranchAsync(op);
        }

        return default;
    }

    // ---- lines 8 and 9: OR/DIV/SBCD and SUB/SUBX/SUBA, with the carry-propagating form -----------
    //
    // `Line8Async` and `Line9Async` are the two lines' entries: each is the scripted families' claims
    // first (SBCD/ABCD, the long ALU tails, DIVS/DIVU, MULS/MULU) and what is left is the **byte**
    // size's own body — the one size no script block claims on lines 8–D. `ExchangeArithmeticAsync`
    // is ADDX/SUBX in .b/.w, shared by lines D and 9, and its `asxw1`…`asxw5` comment block moves
    // with it: the five states are its call sites' order, `PredecrementAsync` among them.

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 8: OR, DIVU/DIVS and SBCD.
    /// </summary>
    async SimTask Line8Async(ushort op)   // OR / DIVU / DIVS / SBCD
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedBcdArithmetic(op))   // SBCD — scripted (M68000.Scripts.cs)
        {
            Claim("script:sbcd");
            await SubtractBcdAsync(op);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // OR Dn,<ea> (opmode 100)
        {
            if (size == 2)
            {
                // the long forms are scripted (M68000.Scripts.cs): the shape's read block and the
                // RMW tail, in the microcode's order, charging their own clocks
                Claim("script:alu-long");
                await AluLongAsync(op);
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
            uint result = current | value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // DIVU / DIVS
        {
            // scripted (M68000.Scripts.cs): N = Q·D + R with 0 <= R < D, one bit per iteration, sixteen
            // iterations because the quotient is sixteen bits — and those iterations *are* the clocks
            // (84 to 130 of them, following the quotient). Its overflow exit sets N *and* V (MAME's
            // alu_over) where the old handler set V alone
            if ((op & 0x0100) != 0)
            {
                Claim("script:divs");
                await DivideSignedAsync(op);
            }
            else
            {
                Claim("script:divu");
                await DivideUnsignedAsync(op);
            }

            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // or.l <ea>, Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint combined = destination | source;
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | (combined & SizeMask(size));
        SetLogicFlags(combined, size);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 9: SUB, SUBX and SUBA.
    /// </summary>
    async SimTask Line9Async(ushort op)   // SUB / SUBX / SUBA
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedExchangeLong(op))   // SUBX.l — scripted (M68000.Scripts.cs)
        {
            Claim("script:subx-long");
            await ExchangeLongAsync(op, subtract: true);
            return;
        }

        if (Decode.IsScriptedExchangeArithmetic(op))   // SUBX.b / SUBX.w — scripted
        {
            Claim("script:subx");
            await ExchangeArithmeticAsync(op, subtract: true);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // SUB Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // sub.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
            uint result = (current - value) & SizeMask(size);
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetSubFlags(value, current, result, size);
            return;
        }

        if (size == 3)   // SUBA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // suba.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            SetA((op >> 9) & 0x7, GetA((op >> 9) & 0x7) - value);
            return;
        }

        if (Decode.IsScriptedAluLong(op))
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // sub.l <ea>,Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint difference = (destination - source) & SizeMask(size);
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | difference;
        SetSubFlags(source, destination, difference, size);
    }

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is
    /// non-zero" (§5.2).
    /// ADDX/SUBX (word and byte): the carry-propagating form, register or through the predecrement pair.
    /// </summary>
    async SimTask ExchangeArithmeticAsync(ushort op, bool subtract)
    {
        int size = FtuSize;
        int sourceReg = op & 0x7;
        int destinationReg = (op >> 9) & 0x7;
        bool predecrement = (op & 0x0008) != 0;

        //   ours: only the byte and word sizes reach this method — the long form is the `asxl` block
        //   (`ExchangeLongAsync`), whose own idle sits with it — and this handler is the listing's
        //   five states one call site each: `asxw1`'s `m_au = m_da[ry] − …` is the source's
        //   `PredecrementAsync` and `asxw3`'s the destination's, because each call steps its register
        //   and then reads (`asxw2`'s commit before `asxw3`'s read). `asxw5`'s `read at m_aob` is the
        //   prefetch, which this core issues *before* the two reads (#76 — the memory forms charge no
        //   own clocks, and MAME's frame still saves one prefetch deeper) where the listing runs it
        //   after them, and its `alu_addx` is the flag call below. The listing quoted is the word
        //   form's (`--op d148`); `--op d108` is the same five names with `alu_and8`, `alu_addx8` and
        //   the byte lane's `set_8xl`.
        //
        // asxw1 (10f)  m_alub = m_dbin; m_pc = m_au; m_dcr = 0; m_au = m_da[ry] - 2                   2
        if (predecrement)
        {
            await IdleAsync();
        }

        // ADDX/SUBX issue their prefetch before the access even with no idle clock to spend (#76: their
        // memory forms charge no own clocks, and MAME's frame still saves one prefetch deeper)
        await PrefetchAsync();
        if (_busFaulted) return;

        uint source;
        uint destination;

        if (predecrement)
        {
            // asxw2 (131)  m_aob = m_au; m_da[ry] = m_au; alu_and(m_dbin, 0xffff)                     0
            source = await PredecrementAsync(sourceReg, size);

            // The source's read decides the rest: if it faulted, the destination register is untouched.
            // The corpus pins it — on an odd address the CPU never reaches the destination's own
            // predecrement, so `ADDX.w -(A2), -(A6)` leaves A6 where it was (FINDINGS row 39).
            if (_busFaulted) return;

            // asxw3 (132)  m_au = m_da[rx] - 2; read at m_aob                                         4
            // asxw4 (04a)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_at = m_au; m_da[rx] = m_au
            //              read at m_aob                                                              4
            destination = await PredecrementAsync(destinationReg, size);
            if (_busFaulted) return;
        }
        else
        {
            source = _d[sourceReg] & SizeMask(size);
            destination = _d[destinationReg] & SizeMask(size);
        }

        uint extended = (uint)((_sr & FlagX) != 0 ? 1 : 0);
        uint result = subtract
            ? (destination - source - extended) & SizeMask(size)
            : (destination + source + extended) & SizeMask(size);

        // asxw5 (065)  m_aob = m_pc; m_au = m_at; alu_addx(m_alub, m_dbin); sr_xnzvc_u()
        //              read at m_aob                                                                  4
        // the extend bit is read inside the flag setter, from the status as it stands before the
        // flags move — passing `source + extended` here would count it twice
        if (subtract) SetExchangeFlags(true, source, destination, result, size);
        else SetExchangeFlags(false, source, destination, result, size);

        if (predecrement)
        {
            await WriteAtAsync(GetA(destinationReg), size, result);
            if (_busFaulted) return;
        }
        else
        {
            _d[destinationReg] = (_d[destinationReg] & ~SizeMask(size)) | result;
        }

    }

    // ---- lines B and D: CMP/CMPA/EOR/CMPM and ADD/ADDA/ADDX -------------------------------
    //
    // Two lines, four members: each line's entry (the scripted families' claims — CMPM, the long ALU
    // tail, EOR to memory, CMPA/ADDA's long forms, ADDX/SUBX) and each line's byte-size body, which
    // is the same shape one line over and the only one of the two operand's sizes no script block
    // claims. `EOR`'s mode-0 case keeps its comment: a register destination is not an address, and
    // reading it as one ran EmuTOS's monitor-detect loop for ever.

    /// <summary>
    /// "bitwise exclusive-OR into memory; there is no EOR <ea>,Dn form" (§5.3).
    /// Line B's dispatcher: CMP, CMPA, EOR and CMPM, each arm the class the decode gave the word — the four families share the line and differ in bit 8 and the size field.
    /// </summary>
    SimTask LineBAsync(ushort op)   // CMP / CMPA / EOR / CMPM
    {
        if (Decode.IsScriptedCmpm(op))   // CMPM — scripted (M68000.Scripts.cs)
        {
            Claim("script:cmpm");
            return CompareMemoryAsync(op);
        }

        if (Decode.IsScriptedAluLong(op)) { Claim("script:alu-long"); return AluLongAsync(op); }
        return LineBBodyAsync(op, FtuMode, FtuRegister, FtuSize);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line B: CMP, CMPA, EOR and CMPM.
    /// </summary>
    async SimTask LineBBodyAsync(ushort op, int mode, int reg, int size)
    {

        if (Decode.IsEorToMemory(op))   // EOR Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);        // eor.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);

            // EOR Dn,Dm — mode 000 is a *register* destination, not an address. Without this case the
            // EA helper answered "no address" (0) and the instruction read and wrote low memory
            // instead: EmuTOS's monitor-detect loop (`eor.b d0,d1` over two GPIP reads) set its flags
            // from whatever byte sits at address 0, `blt` never stopped branching, and the boot span
            // for ever inside detect_monitor_change at frame 258.
            if (mode == 0)
            {
                uint registerResult = (_d[reg] ^ value) & SizeMask(size);
                _d[reg] = (_d[reg] & ~SizeMask(size)) | registerResult;
                SetLogicFlags(registerResult, size);
                return;
            }

            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
            uint result = current ^ value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // CMPA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);        // cmpa.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            if (_busFaulted) return;
            uint destination = GetA((op >> 9) & 0x7);
            SetCompareFlags(value, destination, destination - value, 2);
            return;
        }

        if (Decode.IsScriptedAluLong(op))
        {
            Claim("script:alu-long");
            await AluLongAsync(op);            // cmp.l <ea>,Dn — scripted
            return;
        }

        uint operand = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint current2 = _d[(op >> 9) & 0x7] & SizeMask(size);
        SetCompareFlags(operand, current2, (current2 - operand) & SizeMask(size), size);
    }

    /// <summary>
    /// "adds to an address register; word sources sign-extend; never touches a flag" (§5.2).
    /// Line D's dispatcher: ADD, ADDX and ADDA — the long ADDX goes to `ExchangeArithmeticAsync`'s script, and the rest is named by size and direction.
    /// </summary>
    SimTask LineDAsync(ushort op)   // ADD / ADDX / ADDA
    {
        int size = FtuSize;
        if (Decode.IsScriptedExchangeLong(op))   // ADDX.l — scripted (M68000.Scripts.cs)
        {
            Claim("script:addx-long");
            return ExchangeLongAsync(op, subtract: false);
        }

        if (Decode.IsScriptedExchangeArithmetic(op))   // ADDX.b / ADDX.w — scripted
        {
            Claim("script:addx");
            return ExchangeArithmeticAsync(op, subtract: false);
        }

        if (Decode.IsScriptedAluLong(op)) { Claim("script:alu-long"); return AluLongAsync(op); }
        return LineDBodyAsync(op, FtuMode, FtuRegister, FtuSize);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line D: ADD, ADDA and ADDX.
    /// </summary>
    async SimTask LineDBodyAsync(ushort op, int mode, int reg, int size)
    {

        if (((op >> 6) & 0x4) != 0 && size != 3)   // ADD Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // add.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
            uint result = (current + value) & SizeMask(size);
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetAddFlags(value, current, result, size);
            return;
        }

        if (size == 3)   // ADDA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // adda.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            SetA((op >> 9) & 0x7, GetA((op >> 9) & 0x7) + value);
            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // add.l <ea>,Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint sum = (destination + source) & SizeMask(size);
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | sum;
        SetAddFlags(source, destination, sum, size);
    }

    // ---- line C: AND, MULU/MULS, ABCD, EXG --------------------------------------------------------
    //
    // The last line entry: ABCD, EXG and the multiply are scripts, the long ALU tails are the scripted
    // two-operand families', and what is left is the byte size's body — `and.b` in both directions.

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line C: AND, MULU/MULS, ABCD and EXG.
    /// </summary>
    async SimTask LineCAsync(ushort op)   // AND / MULU / MULS / ABCD / EXG
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedBcdArithmetic(op))   // ABCD — scripted (M68000.Scripts.cs)
        {
            Claim("script:abcd");
            await AddBcdAsync(op);
            return;
        }

        // EXG is a script (M68000.Scripts.cs): exge1 reads both registers, exge2 writes both and makes
        // the instruction's one read, and rcal3 spends the form's 2 clocks after it
        if (Decode.IsScriptedExchange(op))
        {
            Claim("script:exg");
            await ExchangeAsync(op);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // AND Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // and.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
            uint result = current & value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // MULU / MULS
        {
            // scripted (M68000.Scripts.cs): M x sum(b_i · 2^i) as sixteen shift-add states, so the clock
            // is the loop's own length — 38 + 2n on set bits for MULU, 38 + 2k on Booth digits for MULS
            // (which is why the old table's `34 + 2 x popcount` was wrong on 60 % of the records)
            Claim("script:mul");
            await MultiplyAsync(op);
            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // and.l <ea>,Dn — scripted
            return;
        }

        uint operand = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination2 = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint combined = destination2 & operand;
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | combined;
        SetLogicFlags(combined, size);
    }

    // ---- the address machine, and the two size helpers --------------------------------------------
    //
    // The manual's addressing modes (§3) expanded in C#: the address alone (`EaAddressAfterIdleAsync`),
    // the address with the machinery's one idle (`EaAddressAsync`, the `pdcl1`/`aixw0` 2 clocks), the
    // source read in three sizes, the store's three wrappers (the MOVE block's placement rules are
    // `WriteEaCoreAsync`'s), the predecrement's step, and the two extension-word helpers.
    //
    // These are **not** duplicates of `ReadSmallEaAsync`/`ReadLongEaAsync`: those are the scripts'
    // own blocks, named state by state, and this machine is what the families that are not scripts
    // still ask for the address — file a class's coverage gap by naming the state in the block, never
    // by adding a second call path beside it (#201). `EaAddressAsync` keeps 17 callers in this file:
    // the eight shifts' memory forms, `Scc`, `CMPM` and the MOVE tails.
    //
    // `SizeBytes` is the size field's width in bytes and belongs to the machine that steps addresses
    // with it. `BitLength` (the significant bits of a quotient) came with the file and had no caller
    // left — the divides count their own loop's iterations — so it went rather than moved.

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The size field's width in bytes — what one access moves.
    /// </summary>
    static int SizeBytes(int size) => size == 0 ? 1 : size == 1 ? 2 : 4;

    // ---- effective addressing -------------------------------------------------------------
    /// <summary>
    /// "a microinstruction costs two clocks" (§6.1).
    /// True for the address classes whose block spends the machinery's idle: the predecrement's
    /// decrement (<c>pdcl1</c>) and the indexed shapes' index arithmetic (<c>aixw0</c>).
    /// </summary>
    static bool SpendsAddressIdle(int mode, int reg) => mode is 4 or 6 || (mode == 7 && reg == 3);

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The effective address, with the address machinery's idle — the block's own 2 clocks, spent
    /// before the access it serves. An instruction has **one** such idle however many of its operands
    /// predecrement or index (`ADDX -(An),-(An)` and `MOVE.w &lt;ea&gt;,-(An)` are one <c>n2</c> in both
    /// corpora), so the second operand's block asks for the address alone —
    /// <see cref="EaAddressAfterIdleAsync"/>.
    /// </summary>
    async SimTask<uint> EaAddressAsync(int mode, int reg, int size)
    {
        if (SpendsAddressIdle(mode, reg))
        {
            await ClocksAsync(2, prefetch: true);
        }

        return await EaAddressAfterIdleAsync(mode, reg, size);
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The effective address alone: the machinery's idle is another state's (the instruction's first
    /// operand block, or a script that spends the state where the listing puts it).
    /// </summary>
    async SimTask<uint> EaAddressAfterIdleAsync(int mode, int reg, int size)
    {
        switch (mode)
        {
            case 2:
                return GetA(reg);

            case 3:
            {
                uint address = GetA(reg);
                SetA(reg, address + (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size)));
                PostIncremented(reg, address);
                return address;
            }

            case 4:
            {
                uint delta = (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size));
                uint address = GetA(reg) - delta;
                SetA(reg, address);
                return address;
            }

            case 5:
            {
                short displacement = (short)await FetchAsync();
                return GetA(reg) + (uint)displacement;
            }

            case 6:
            {
                // (d8, An, Xn): the displacement is the brief extension word's low byte, the index its
                // top bits — forgetting the index here makes every indexed operand point elsewhere
                ushort extension = await FetchAsync();
                if (_busFaulted) return 0;
                return GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
            }

            case 7:
                switch (reg)
                {
                    case 0: return (uint)(short)await FetchAsync();
                    // the full 32-bit address: the bus is 24-bit and truncates at the wire, but the
                    // program counter a jump stores is the whole value the corpus hands back
                    case 1: return await FetchLongAsync();
                    case 2:
                    {
                        short displacement = (short)await FetchAsync();
                        return ConsumedAddress + (uint)displacement;
                    }

                    case 3:
                    {
                        ushort extension = await FetchAsync();
                        if (_busFaulted) return 0;
                        return ConsumedAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                    }
                }

                break;
        }

        return 0;   // register-direct or immediate: no address
    }

    /// <summary>
    /// "A .W index is sign-extended before the add; an An used as index is used whole" (§3).
    /// The 8-bit displacement of an indexed effective address, sign-extended.
    /// </summary>
    static int ExtensionDisplacement(ushort extension)
    {
        int displacement = (int)(extension & 0xFF);
        return displacement >= 0x80 ? displacement - 0x100 : displacement;
    }

    /// <summary>
    /// "A .W index is sign-extended before the add; an An used as index is used whole" (§3).
    /// The brief extension word's index: a data or address register, sign-extended at `.W`.
    /// </summary>
    uint IndexValue(ushort extension)
    {
        int indexRegister = (extension >> 12) & 0x7;
        bool addressRegister = (extension & 0x8000) != 0;
        uint value = addressRegister ? GetA(indexRegister) : _d[indexRegister];
        if ((extension & 0x0800) == 0)
        {
            value = (uint)(short)(value & 0xFFFF);   // word index, sign-extended
        }

        return value;
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// A source operand by mode: the register itself, or the address machinery's read.
    /// </summary>
    async SimTask<uint> ReadEaAsync(int mode, int reg, int size)
    {
        switch (mode)
        {
            case 0:
                return _d[reg] & SizeMask(size);

            case 1:
                return size == 1 ? (uint)(short)(GetA(reg) & 0xFFFF) : GetA(reg);

            case 7 when reg == 4:
                return await ReadImmediateAsync(size);
        }

        // The byte and word classes are the scripts' block's states — `adrw2`/`abll3`'s read at the
        // address the block built — so this is one rule with `ReadSmallEaAsync`, not a second
        // machine (#201). A long source keeps the address machine's own pair: no handler left reads
        // one (every long family is a script), and the long block's read is `ReadLongEaAsync`'s
        // two-wire merge.
        if (size == 2)
        {
            uint longAddress = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return 0;
            return await ReadLongAsync(longAddress);
        }

        uint? address = await ReadSmallEaAsync(mode, reg, size);
        return address is null ? 0 : (uint)_dbin;
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// The immediate: one word, or two for a long, taken out of the instruction stream.
    /// </summary>
    async SimTask<uint> ReadImmediateAsync(int size)
    {
        if (size == 2)
        {
            return await FetchLongAsync();
        }

        uint word = await FetchAsync();
        if (_busFaulted) return 0;
        return size == 0 ? (word & 0xFF) : word;
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// A store to an effective address: the destination block builds the address (spending the
    /// machinery's idle when its class has one), applies the class's own placement rules, and writes.
    /// </summary>
    async SimTask WriteEaAsync(int mode, int reg, int size, uint value) =>
        await WriteEaCoreAsync(mode, reg, size, value, afterIdle: false);

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// The same store when the instruction's **first** operand block has already spent the machinery's
    /// idle: the address is built without a second one — `MOVE.b -(An),-(An)` is one `n2`, not two.
    /// </summary>
    async SimTask WriteEaAfterIdleAsync(int mode, int reg, int size, uint value) =>
        await WriteEaCoreAsync(mode, reg, size, value, afterIdle: true);

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// The store by mode: a register, or the address's write — the body the two `WriteEa…` wrappers share.
    /// </summary>
    async SimTask WriteEaCoreAsync(int mode, int reg, int size, uint value, bool afterIdle)
    {
        switch (mode)
        {
            case 0:
            {
                uint mask = SizeMask(size);
                int shift = size == 0 ? 0 : size == 1 ? 0 : 0;
                _d[reg] = (_d[reg] & ~mask) | (value & mask);
                _ = shift;
                return;
            }

            case 1:
                SetA(reg, size == 1 ? (uint)(short)(value & 0xFFFF) : value);
                return;
        }

        // the prefetch class: a plain MOVE's trailing fetch is issued before its write. The corpus's
        // traces put it there only for a `-(An)` destination — that address's own step is where the
        // bus comes free — while `(An)`/`(An)+` and the stream-built addresses take it at the closing
        // steps or lose it to the fault
        if (PrefetchBeforeWrite && mode == 4)
        {
            await TrailingFetchAsync();
        }

        // A long store into -(An) steps down a word at a time and writes the low word first, so an
        // odd register faults on that first word with the register down 2, not 4 — while a long
        // *read* steps down 4 and faults at A − 4. The corpus measures both (FINDINGS row 44).
        bool plainMove = (_opcode >> 12) is 1 or 2 or 3;
        if (plainMove && mode == 4 && size == 2 && (GetA(reg) & 1) != 0)
        {
            uint start = GetA(reg);
            SetA(reg, start - 2);
            await WriteWordAsync(start - 2, (ushort)value);
            return;
        }

        // A plain MOVE's absolute-long destination is ADR 0009 §4's per-opcode placement: the pair is
        // consumed by one pop (the reference's MOVE_bw_AbsoluteLong), so the address costs one read
        // and the queue is left a word short — see FetchMoveAbsoluteLongAsync for the whole rule.
        bool moveAbsoluteLong = plainMove && mode == 7 && reg == 1;
        uint address = moveAbsoluteLong
            ? await FetchMoveAbsoluteLongAsync()
            : afterIdle ? await EaAddressAfterIdleAsync(mode, reg, size)
                        : await EaAddressAsync(mode, reg, size);
        if (_busFaulted) return;

        // The class's other half: a source that cost no bus cycle of its own — a register or an
        // immediate (the reference's MOVE_bw/MOVE_l_AbsoluteLong_prefetch_first states) — leaves the
        // bus free, so the word after the address is fetched *before* the store and an odd
        // destination's fault keeps it. Every other source stores first and the fault cancels it:
        // that single datum is all that separates records `33ea` (2 reads) and `33fc` (3).
        if (moveAbsoluteLong && MoveSourceNeedsNoBusCycle)
        {
            await TrailingFetchAsync();
            if (_busFaulted) return;
        }

        // An address the instruction stream built is validated where it is built: a word access to an
        // odd `(d16,An)`/`(d8,An,Xn)`/absolute destination faults there, *before* the trailing fetch,
        // which is why the corpus's traces show one fetch fewer for those destinations than for a
        // `-(An)` one (whose address comes from a register and is checked at the bus cycle).
        if (size != 0 && (address & 1) != 0 && mode is 5 or 6 or 7)
        {
            _faultAddress = address;
            _faultWrite = true;
            _faultIsFetch = false;
            _addressError = true;
            _busFaulted = true;
            return;
        }

        if (size == 0) await WriteByteAsync(address, (byte)value);
        else if (size == 1) await WriteWordAsync(address, (ushort)value);
        else await WriteLongAsync(address, value);
    }

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// A read by size: a byte, a word, or the two word cycles of a long.
    /// </summary>
    async SimTask<uint> ReadAtAsync(uint address, int size)
    {
        if (size == 0) return await ReadByteAsync(address);
        if (size == 1) return await ReadWordAsync(address);
        return await ReadLongAsync(address);
    }

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// A write by size — high word first for a long.
    /// </summary>
    async SimTask WriteAtAsync(uint address, int size, uint value)
    {
        if (size == 0) await WriteByteAsync(address, (byte)value);
        else if (size == 1) await WriteWordAsync(address, (ushort)value);
        else await WriteLongAsync(address, value);
    }

    /// <summary>
    /// "(An)+ and −(An) step by 2 even for a byte operand, so a stack of bytes never becomes
    /// misaligned" (§3).
    /// <c>-(An)</c>: the register steps down <em>before</em> the read, one access at a time. A long
    /// steps down a word at a time and reads the low word first (at <c>A − 2</c>), which is what the
    /// corpus pins: an odd <c>A</c> faults on that first word with the register down 2, not 4
    /// (FINDINGS row 40).
    /// <para>
    /// The long form's <b>commit</b> is the ADDX rule, not the word rule: <c>asxl3</c> writes the
    /// register only once the low word has come back, so an odd <c>A</c> leaves it where it stood.
    /// Since <c>asxl</c> is a script, <see cref="ExchangeLongAsync"/> is the call site that does this
    /// in the microcode's order; the branch here keeps the same rule for any long that still comes
    /// through the EA machine.
    /// </para>
    /// </summary>
    async SimTask<uint> PredecrementAsync(int reg, int size)
    {
        if (size == 2)
        {
            uint start = GetA(reg);

            ushort low = await ReadWordAsync(start - 2);
            if (_busFaulted) return 0;

            SetA(reg, start - 4);                          // asxl3 — the commit, after the low word
            ushort high = await ReadWordAsync(start - 4);
            if (_busFaulted) return 0;

            return ((uint)high << 16) | low;
        }

        uint delta = (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size));
        uint address = GetA(reg) - delta;
        SetA(reg, address);
        return await ReadAtAsync(address, size);
    }
}
