#if DEBUG
// ============================================================================================
// check-sound — #157: the YM2149 as a part. The sixteen registers and the select that is held,
// the three tone counters, the noise shift register, the envelope generator, the two ports and the
// reset.
//
// **Every expectation below is the datasheet's arithmetic, recomputed here** — never the chip's own
// helper. Sources: `design/sound-path.md` §3 (clock, the formulas of §3.2, the ports of §3.3, the
// reset of §3.4) and `research/standard-parts-implementation.md` §6.1–§6.3:
//
//   1. `$FF8800` selects, `$FF8802` reads and writes the selected register, and the select is held
//      until the next address ("is not affected by the read, write, or inactive mode") — and a *read*
//      at `$FF8800` answers the selected register too, because the board's software says so: EmuTOS's
//      `Giaccess` and its port-A shadow read the control address back (`bios/sound.c:101-106`,
//      `bios/floppy.c:1411-1412`). The boot's own trace found this row: the model first answered the
//      released bus (`$FF`) and the ROM's registers moved.
//   2. `fT = 2 MHz ÷ (16 × TP)`: TP 284 is 440.1 Hz, TP 254 is 492.1 Hz, TP 1 is the 125 kHz
//      ceiling — and the counter's half-period is exactly TP × 128 ticks, 128 being 4 µs
//   3. `fN = 2 MHz ÷ (16 × NP)`, the register being the working implementations' 17-stage LFSR with
//      taps 17 and 14 — **`inferred`**, the study records the period formula and not the polynomial
//   4. `fE = 2 MHz ÷ (256 × EP)` with the counter at 32 × fE: EP 1 is a 4 µs step, and the four shape
//      bits CONT/ATT/ALT/HOLD spell the datasheet's sixteen diagrams
//   5. the ports are latches with pull-ups: an input reads `$FF`, `R7` bit 6 is port A's direction
//      (`IOA`), bit 7 port B's (`IOB`) — the YM2149 datasheet's order — and port A's bits 1/2 reach
//      the drives (active low)
//   6. the reset clears the register file and the counters, leaves both ports inputs and seeds
//      `R14`'s latch to `$FF` (no drive selected, side 0) — Hatari `PSG_Reset` psg.c:223 and Steem
//      `psg.cpp` both seed R14 to `$FF` (#370); the rest of the seed is declared, not a datasheet fact
//
// **The bus carries the programming, so the instants are the chip's.** A write staged at tick *t*
// reaches the register file a couple of dozen ticks later (`SystemControlUnit.Run` answers at the
// instant the chip is awake), so no row asserts an absolute instant computed from the harness's own
// clock: the edge rows *find* two successive toggles on the 250 kHz grid and assert the distance
// between them, which is the datasheet's period and nothing else.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class PsgChecks
{
    static int _failures;

    const uint Select = 0xFF8800;
    const uint Data = 0xFF8802;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-sound — the PSG (#157) and the requester (#158): the register file, the counters, the ports, the reset, the FIFO, the divider and the split");
        Console.WriteLine();

        TheRegisterFile();
        TheRegisterAnchors();
        TheWidths();
        TheToneChannels();
        TheNoise();
        TheEnvelope();
        ThePorts();
        TheReset();

        _failures += RequesterChecks.Run();
        _failures += MicrowireChecks.Run();
        _failures += BlockChecks.Run();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "sound PASS — the PSG's arithmetic, the requester's FIFO/divider/split/D2, the Microwire link and the LMC1992, and the committed block"
            : $"sound FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the register file -----------------------------------------------------------------

    static void TheRegisterFile()
    {
        Console.WriteLine("the register file — `$FF8800` selects and reads it, `$FF8802` writes it, and a data-port read floats `$FF`");

        var bench = new Bench();
        bench.Register(100, 0x00, 0x55);      // R0 = $55
        bench.Register(150, 0x0F, 0x3A);      // the select reaches R15
        bench.Register(200, 0x0F, 0xC3);      // a second data write, no new select: still R15
        bench.Read(300, Data);                // #350 decision 3: the data port reads $FF
        bench.Read(400, Select);              // and a read in address mode answers R15
        bench.RunTo(600);

        Check(bench.Psg.Psg(0) == 0x55 && bench.Psg.Psg(0x0F) == 0xC3,
            "a write to `$FF8802` lands on the selected register, and `$0F` reaches R15",
            $"R0 = ${bench.Psg.Psg(0):X2} (written $55), R15 = ${bench.Psg.Psg(0x0F):X2} (written $3A, then $C3)");

        Check(bench.Psg.SelectedRegister == 0x0F && bench.Psg.Psg(0) == 0x55,
            "the select is held across accesses — two data writes with one select both land on R15, and R0 is untouched",
            $"selected = {bench.Psg.SelectedRegister} after both writes, R0 = ${bench.Psg.Psg(0):X2}");

        Check(bench.Answer(0) == 0xFF && bench.Psg.SelectedRegister == 0x0F,
            "a data read ($FF8802) floats $FF — not the selected register (#350 decision 3; Hatari psg.c:531–535, Steem ior.cpp:437–467)",
            $"$FF8802 answered ${bench.Answer(0):X2} after $C3 was written to R15 (wanted $FF)");

        Check(bench.Answer(1) == 0xC3 && bench.Psg.SelectedRegister == 0x0F,
            "and a read in address mode answers the selected register — EmuTOS's port shadow reads `$FF8800` back after selecting",
            $"$FF8800 answered ${bench.Answer(1):X2} (R15 = $C3), selected still {bench.Psg.SelectedRegister} " +
            "(`bios/floppy.c:1411-1412`: `PSG->control = PORT_A; old_a = PSG->control;`; Hatari psg.c:510–514)");

        // #370 — the select is a full byte, values above 15 name no register, and a select write
        // moves the read latch to the masked stored register (or $FF when the select is invalid).
        var invalid = new Bench();
        invalid.Register(100, 0x10, 0x55);    // select $10: data write ignored, latch stays $FF
        invalid.Read(200, Select);            // $FF
        invalid.Register(300, 0x00, 0x00);    // select 0: latch = R0 (still 0)
        invalid.Read(400, Select);            // $00
        invalid.RunTo(600);

        Check(invalid.Answer(0) == 0xFF && invalid.Answer(1) == 0x00
              && invalid.Psg.SelectedRegister == 0 && invalid.Psg.Psg(0) == 0x00,
            "a select above 15 is stored unmasked — reads answer `$FF` and its data writes are ignored (Hatari psg.c:252–267; Steem iow.cpp 0x88)",
            $"select $10: $FF8800 answered ${invalid.Answer(0):X2} after the ignored data write, then select 0 answered " +
            "${invalid.Answer(1):X2} (R0 = ${invalid.Psg.Psg(0):X2}); selected = {invalid.Psg.SelectedRegister}");

        // #370 — the unmasked read latch: an immediate read after writing $FF shows $FF, while
        // reselecting the register shows its masked stored value.
        var unmasked = new Bench();
        unmasked.Register(100, 0x01, 0xFF);   // R1 = $FF masked to $0F, latch = $FF
        unmasked.Read(200, Select);           // immediate $FF
        unmasked.SelectOnly(300, 0x01);       // reselect only: latch = masked stored $0F
        unmasked.Read(400, Select);           // $0F
        unmasked.RunTo(600);

        Check(unmasked.Answer(0) == 0xFF && unmasked.Answer(1) == 0x0F && unmasked.Psg.Psg(0x01) == 0x0F,
            "an immediate read after writing `$FF` to a masked register answers `$FF` (the unmasked latch); reselecting it answers the masked stored value",
            $"R1 stored ${unmasked.Psg.Psg(0x01):X2}, immediate read ${unmasked.Answer(0):X2}, after reselect ${unmasked.Answer(1):X2} " +
            "(Hatari PSG_Set_DataRegister: `PSGRegisterReadData = val`; Steem iow.cpp `psg_reg_data = hibyte`)");

        // #370 — the odd byte of each pair is a void alias: reads float $FF, stores are ignored.
        var odd = new Bench();
        odd.Register(100, 0x00, 0x55);
        odd.Read(200, Select);                // $55
        odd.Read(300, Select + 1);            // $FF
        odd.Read(400, Data + 1);              // $FF
        odd.RunTo(600);

        Check(odd.Answer(0) == 0x55 && odd.Answer(1) == 0xFF && odd.Answer(2) == 0xFF,
            "the odd aliases `$FF8801`/`$FF8803` read `$FF` (the even pair alone reaches the register)",
            $"$FF8800 = ${odd.Answer(0):X2}, $FF8801 = ${odd.Answer(1):X2}, $FF8803 = ${odd.Answer(2):X2}");

        Console.WriteLine();
    }

    // ---- 1b. the PSG register anchors (#451) --------------------------------------------------

    static void TheRegisterAnchors()
    {
        Console.WriteLine("the register anchors — every accepted data write appends one record to Channels.PsgRegisters; selects and ignored writes none");

        var bench = new Bench();
        bench.Register(100, 0x00, 0x55);       // R0 = $55
        bench.SelectOnly(200, 0x07);           // a select write: no anchor
        bench.Register(300, 0x01, 0xFF);       // R1 = $FF (stored masked to $0F), recorded as written
        bench.WriteByte(400, Select + 1, 0x99); // the odd alias: ignored, no anchor
        bench.SelectOnly(500, 0x10);           // a select above 15
        bench.WriteByte(501, Data, 0x66);      // data write with no register selected: ignored, no anchor
        bench.Register(600, 0x0F, 0xA5);       // R15 = $A5
        bench.RunTo(800);

        IWireLog anchors = bench.Machine.Engine.Log(Channels.PsgRegisters);

        // The bus wire's own cycles, decoded here as a literal reader: address high/low, control,
        // data, release (0x8000) — the release's instant is when the slave's store landed, which
        // is the instant the System Control Unit answered and called the chip.
        IWireLog bus = bench.Machine.Engine.Log(Wires.Bus);
        var cycles = new List<(uint Address, bool Word, ushort Data, long Release)>();
        ushort high = 0, low = 0, control = 0, data = 0;
        bool haveHigh = false, haveLow = false, expectData = false, pending = false;

        for (int index = 0; index < bus.Count; index++)
        {
            Record record = bus[index];
            switch (record.Mask)
            {
                case 0xFF00:
                    high = record.Value;
                    haveHigh = true;
                    break;
                case 0xFFFE:
                    low = record.Value;
                    haveLow = true;
                    break;
                case 0xFFFF:
                    if (!expectData)
                    {
                        control = record.Value;
                        expectData = true;
                    }
                    else
                    {
                        data = record.Value;
                        expectData = false;
                        pending = haveHigh && haveLow;
                        haveHigh = haveLow = false;
                    }
                    break;
                case 0x8000:
                    if (pending)
                    {
                        int size = (control >> 4) & 0x1;
                        int lane = control & 0xF;
                        uint address = (((uint)high << 16) | low | (uint)(size == 0 ? (lane & 1) : 0)) & 0x00FFFFFF;
                        if ((control & 0x0100) != 0)
                        {
                            cycles.Add((address, size != 0, data, record.Instant));
                        }

                        pending = false;
                    }
                    break;
            }
        }

        var accepted = new List<(long Release, int Register, byte Value)>();
        byte selected = 0;

        foreach ((uint address, bool word, ushort word0, long release) in cycles)
        {
            _ = word;
            _ = word0;
            if (address < 0xFF8800 || address > 0xFF88FF)
            {
                continue;
            }

            int offset = (int)(address & 0xFF);
            if ((offset & 0x01) != 0)
            {
                continue;               // the odd alias: ignored
            }

            if ((offset & 0x02) == 0)
            {
                selected = (byte)(word0 & 0xFF);
                continue;               // the select
            }

            if (selected >= 16)
            {
                continue;               // a data write with no register selected: ignored
            }

            accepted.Add((release, selected, (byte)(word0 & 0xFF)));
        }

        (int Register, byte Value)[] expected = [(0, 0x55), (1, 0xFF), (0x0F, 0xA5)];
        bool same = anchors.Count == expected.Length && accepted.Count == expected.Length;

        for (int index = 0; index < accepted.Count && index < anchors.Count && same; index++)
        {
            Record record = anchors[index];
            same &= record.Instant == accepted[index].Release
                && record.Mask == 0xFFFF
                && (record.Value >> 8) == expected[index].Register
                && (record.Value & 0xFF) == expected[index].Value
                && accepted[index].Register == expected[index].Register
                && accepted[index].Value == expected[index].Value;
        }

        Check(same,
            "Channels.PsgRegisters equals the decoded bus-wire writes record for record, instant for instant — three anchors at the bus cycles' release instants, select and ignored writes absent",
            same
                ? string.Join(" ", Enumerable.Range(0, anchors.Count).Select(i => $"{anchors[i].Instant}:R{anchors[i].Value >> 8}=${anchors[i].Value & 0xFF:X2}"))
                : $"{anchors.Count} anchor(s) vs {accepted.Count} accepted bus cycle(s): " +
                  string.Join(" ", Enumerable.Range(0, anchors.Count).Select(i => $"{anchors[i].Instant}:R{anchors[i].Value >> 8}=${anchors[i].Value & 0xFF:X2}")) +
                  " | bus " +
                  string.Join(" ", accepted.Select(a => $"{a.Release}:R{a.Register}=${a.Value:X2}")));

        bool ordered = anchors.Count == 3 && anchors[0].Instant < anchors[1].Instant && anchors[1].Instant < anchors[2].Instant;

        Check(ordered,
            "the anchors are stamped in the order the bus cycles reached the chip",
            $"{anchors.Count} anchor(s), instants " + string.Join(", ", Enumerable.Range(0, anchors.Count).Select(i => anchors[i].Instant.ToString())));

        Console.WriteLine();
    }

    // ---- 2. the registers' own widths ---------------------------------------------------------

    static void TheWidths()
    {
        Console.WriteLine("the registers' implemented bits — the datasheet's widths, not the byte");

        var bench = new Bench();
        bench.Register(100, 0x01, 0xFF);      // the tone period's coarse byte is four bits
        bench.Register(150, 0x06, 0xFF);      // the noise period is five
        bench.Register(200, 0x08, 0xFF);      // a level is five (bit 4 = the envelope mode)
        bench.Register(250, 0x0D, 0xFF);      // the envelope shape is four
        bench.Register(300, 0x07, 0xFF);      // the mixer and direction byte is all eight
        bench.RunTo(500);

        Check(bench.Psg.Psg(0x01) == 0x0F && bench.Psg.Psg(0x06) == 0x1F && bench.Psg.Psg(0x08) == 0x1F
              && bench.Psg.Psg(0x0D) == 0x0F && bench.Psg.Psg(0x07) == 0xFF,
            "each register holds only its own bits — 4, 5, 5, 4 and the full byte of `R7` — so a `$FF` write reads back masked",
            $"R1 ${bench.Psg.Psg(0x01):X2}, R6 ${bench.Psg.Psg(0x06):X2}, R8 ${bench.Psg.Psg(0x08):X2}, " +
            $"R13 ${bench.Psg.Psg(0x0D):X2}, R7 ${bench.Psg.Psg(0x07):X2} after `$FF` writes");

        Check(bench.Psg.TonePeriod(0) == 0x0F00,
            "the two tone registers spell one 12-bit period: eight fine bits and four coarse",
            $"R1/R0 = ${bench.Psg.Psg(0x01):X2}/${bench.Psg.Psg(0x00):X2} is TP = {bench.Psg.TonePeriod(0)} " +
            "(=$0F00: R1's four bits are the high nibble)");
        Console.WriteLine();
    }

    // ---- 3. the three tone counters -----------------------------------------------------------

    static void TheToneChannels()
    {
        Console.WriteLine("the three tone channels — fT = 2 MHz ÷ (16 × TP), and a half-period of exactly TP × 128 ticks");

        var bench = new Bench();
        bench.Register(100, 0x00, 0x1C);      // TP A = 284  (the data sheet's A4 row)
        bench.Register(110, 0x01, 0x01);
        bench.Register(120, 0x02, 0xFE);      // TP B = 254
        bench.Register(130, 0x03, 0x00);
        bench.Register(140, 0x04, 0x01);      // TP C = 1
        bench.Register(150, 0x05, 0x00);
        bench.RunTo(1_000);

        int[] periods = [284, 254, 1];

        Check(bench.Psg.TonePeriod(0) == periods[0] && bench.Psg.TonePeriod(1) == periods[1]
              && bench.Psg.TonePeriod(2) == periods[2],
            "each channel's period is its own pair of registers",
            $"TP = {bench.Psg.TonePeriod(0)} / {bench.Psg.TonePeriod(1)} / {bench.Psg.TonePeriod(2)}");

        // the datasheet's own arithmetic, recomputed: §6.3's table
        double a4 = 2_000_000.0 / (16 * periods[0]);
        double next = 2_000_000.0 / (16 * periods[1]);
        double ceiling = 2_000_000.0 / (16 * periods[2]);

        Check(Math.Abs(a4 - 440.1) < 0.1 && Math.Abs(next - 492.1) < 0.1 && Math.Abs(ceiling - 125_000) < 1,
            "TP 284 is A4's 440.1 Hz, TP 254 is 492.1 Hz, and TP 1 is the part's 125 kHz ceiling",
            $"2 MHz ÷ (16 × 284) = {a4:N1} Hz, ÷ (16 × 254) = {next:N1} Hz, ÷ (16 × 1) = {ceiling:N0} Hz " +
            "(the study's §6.3 table)");

        long cursor = 200_000;

        for (int channel = 0; channel < 3; channel++)
        {
            (long first, long second) = Edges(bench, channel, cursor, periods[channel]);
            cursor = second;

            long half = 128L * periods[channel];

            Check(second - first == half && first > 0,
                $"channel {"ABC"[channel]} toggles every {half} ticks — TP {periods[channel]} × 128, 4 µs a step",
                $"toggles at {first} and {second}, {second - first} ticks apart; fT = " +
                $"{2_000_000.0 / (16 * periods[channel]):N1} Hz, so half a period is {half} ticks");
        }

        Check(bench.Psg.ToneToggles(2) > bench.Psg.ToneToggles(1) && bench.Psg.ToneToggles(1) > bench.Psg.ToneToggles(0),
            "the three counters are independent — the fast channel counts more half-periods than the slow one",
            $"A {bench.Psg.ToneToggles(0)} / B {bench.Psg.ToneToggles(1)} / C {bench.Psg.ToneToggles(2)} toggles " +
            "for TP 284 / 254 / 1");
        Console.WriteLine();
    }

    // ---- 4. the noise generator ---------------------------------------------------------------

    static void TheNoise()
    {
        Console.WriteLine("the noise generator — fN = 2 MHz ÷ (16 × NP), a 17-stage LFSR at taps 17/14 (`inferred`)");

        var bench = new Bench();
        bench.Register(100, 0x06, 0x01);      // NP = 1: the 125 kHz ceiling
        bench.RunTo(1_000);

        Check(bench.Psg.NoisePeriod == 1,
            "NP = 1 is the five-bit period's fastest setting and the manual's own ceiling",
            $"NP = {bench.Psg.NoisePeriod}, fN = {2_000_000.0 / (16 * bench.Psg.NoisePeriod):N0} Hz");

        // The check's own recurrence: the same rule as the part's, worked here — never asked of the
        // chip. Seed 1 and taps 17/14 are the working implementations' choice, `inferred`.
        var bits = new List<bool>();
        var registers = new List<int>();
        var instants = new List<long>();

        // The first sample carries the counters several shifts; take the chain's reference after it.
        bench.Sample(2_048);

        int previous = bench.Psg.NoiseRegister;
        long shifts = bench.Psg.NoiseShifts;

        for (long instant = 2_048 + Sound.StepTicks; bits.Count < 32 && instant < 2_048 + (80 * 256);
             instant += Sound.StepTicks)
        {
            bench.Sample(instant);

            if (bench.Psg.NoiseShifts != shifts)
            {
                shifts = bench.Psg.NoiseShifts;
                bits.Add(bench.Psg.NoiseHigh);
                registers.Add(bench.Psg.NoiseRegister);
                instants.Add(instant);
            }
        }

        bool sequence = bits.Count == 32;

        if (instants.Count < 2)
        {
            Check(false, "the noise generator shifted at least twice in the window", $"{instants.Count} shift(s) seen");
            Console.WriteLine();
            return;
        }

        // The chain's own invariant: bit 0 leaves as the level, and the register becomes the exclusive-or
        // of stages 17 and 14 when it was high. Checked against the state the previous step left, so the
        // row does not depend on where in the sequence the window happens to start.
        for (int index = 0; sequence && index < bits.Count; index++)
        {
            sequence = bits[index] == ((previous & 1) != 0) && registers[index] == Next(previous, bits[index]);
            previous = registers[index];
        }

        Check(sequence,
            "the register's first 32 outputs are the 17-stage recurrence's — bit 0 out, `>> 1 ^ $12000` back",
            $"{bits.Count} shift(s) from ${bench.Psg.NoiseRegister:X5}, chain holds {sequence} " +
            "(taps 17 and 14, `inferred`: `hatari/src/sound.c:971`)");

        Check(instants.Count > 2 && instants[1] - instants[0] == 256,
            "the counter runs at 125 kHz — one shift every 256 ticks, eight PSG clocks",
            $"{instants.Count} shifts, {instants[1] - instants[0]} ticks apart (fN = {2_000_000.0 / (16 * 1):N0} Hz)");

        // The maximal period: 2^17 − 1 shifts, and then the register is back where it started.
        long period = (1 << 17) - 1;
        long at = instants[^1];
        long startShifts = bench.Psg.NoiseShifts;
        int startRegister = bench.Psg.NoiseRegister;

        bench.Sample(at + (period * 256));

        Check(bench.Psg.NoiseShifts - startShifts == period && bench.Psg.NoiseRegister == startRegister,
            "the sequence's period is 2¹⁷ − 1 shifts — the register returns to its own state, and not before",
            $"{period} shifts, ${startRegister:X5} → ${bench.Psg.NoiseRegister:X5}");

        bench.Sample(at + ((period + 1) * 256));

        Check(bench.Psg.NoiseRegister != startRegister,
            "and one shift further it is somewhere else — the period is not a divisor of itself",
            $"${bench.Psg.NoiseRegister:X5} one shift after the period");
        Console.WriteLine();
    }

    // ---- 5. the envelope ----------------------------------------------------------------------

    static void TheEnvelope()
    {
        Console.WriteLine("the envelope — fE = 2 MHz ÷ (256 × EP), the counter at 32 × fE, and the four shape bits");

        var bench = new Bench();
        bench.Register(100, 0x0B, 0x01);      // EP = 1: 4 µs a step
        bench.Register(110, 0x0C, 0x00);
        bench.Register(120, 0x0D, 0x08);      // shape 8, `\\\\`
        bench.RunTo(1_000);

        Check(bench.Psg.EnvelopePeriod == 1,
            "EP is the one period a byte write cannot set — two registers, sixteen bits",
            $"EP = {bench.Psg.EnvelopePeriod} (written $01 to R11, $00 to R12)");

        bench.Sample(2_048);
        long steps = bench.Psg.EnvelopeSteps;
        bench.Sample(2_048 + 1_280);

        Check(bench.Psg.EnvelopeSteps - steps == 10,
            "EP 1 is a 4 µs step — 32 × fE is 250 kHz, so ten steps in 1 280 ticks",
            $"{bench.Psg.EnvelopeSteps - steps} step(s) in 1 280 ticks, {2_000_000.0 / (256 * 1):N0} Hz × 32 " +
            $"= {32 * (2_000_000.0 / 256):N0} Hz");

        // The datasheet's shape figure, transcribed as its rows: each is three blocks of 32 values.
        (int Shape, string Name, int[] Values)[] shapes =
        [
            (0x0, @"\___  one decay, then low", [.. Segment(31, -1), .. Flat(0, 64)]),
            (0x8, @"\\\\  three decays", [.. Segment(31, -1), .. Segment(31, -1), .. Segment(31, -1)]),
            (0xC, @"////  three attacks", [.. Segment(0, 1), .. Segment(0, 1), .. Segment(0, 1)]),
            (0xA, @"\/\/  decay, attack, decay", [.. Segment(31, -1), .. Segment(0, 1), .. Segment(31, -1)]),
            (0xE, @"/\/\  attack, decay, attack", [.. Segment(0, 1), .. Segment(31, -1), .. Segment(0, 1)]),
            (0x9, @"\___  decay once, hold low", [.. Segment(31, -1), .. Flat(0, 64)]),
            (0xB, @"\---  decay once, hold high", [.. Segment(31, -1), .. Flat(31, 64)]),
            (0xF, @"/___  attack once, then low", [.. Segment(0, 1), .. Flat(0, 64)]),
        ];

        foreach ((int shape, string name, int[] values) in shapes)
        {
            var sequence = EnvelopeBench(100, shape);
            sequence.RunTo(1_000);
            (int matched, int sampled, bool walking) = Walk(sequence, values);

            Check(sampled == 96 && matched == 96 && walking,
                $"shape ${shape:X} — {name}",
                $"{matched} of {sampled} position(s) match the figure, the counter walking its 0…31 / 32…95 " +
                $"cycle: {walking} · datasheet ${values[0]}…${values[^1]}");
        }

        // The channel's level: bit 4 of `R8`–`RA` selects the envelope's five bits, and its low nibble is
        // the fixed four-bit level. The two widths are the datasheet's; the mix's expansion is #160's.
        var levels = new Bench();
        levels.Register(100, 0x08, 0x10);
        levels.Register(110, 0x09, 0x03);
        levels.RunTo(1_000);
        levels.Sample(2_048);

        Check(levels.Psg.Enveloped(0) && !levels.Psg.Enveloped(1) && levels.Psg.FixedLevel(1) == 3
              && levels.Psg.EnvelopeLevel is >= 0 and <= 31,
            "`M` = 1 gives channel A the envelope's five bits; channel B keeps R9's fixed four-bit level",
            $"enveloped A {levels.Psg.Enveloped(0)}, B {levels.Psg.Enveloped(1)}, B's fixed level " +
            $"{levels.Psg.FixedLevel(1)}, the envelope at ${levels.Psg.EnvelopeLevel} of 31");
        Console.WriteLine();
    }

    // ---- 6. the ports -------------------------------------------------------------------------

    static void ThePorts()
    {
        Console.WriteLine("the ports — `R14`/`R15` latches, `R7`'s direction bits, the pull-ups, and the drives");

        var bench = new Bench();

        // Every step is staged before the run: the driver walks its script with a live enumerator, so a
        // step added after `Launch` never runs at all (the harness's own trap).
        bench.Register(100, 0x0E, 0x05);      // R14 written while the port is still an input
        bench.Register(300, 0x07, 0x40);      // port A an output (R7 bit 6, IOA), port B still an input
        bench.Register(500, 0x0E, 0x06);      // both drive selects high: nothing selected
        bench.Register(700, 0x0E, 0x05);      // IOA1 low: drive 0
        bench.Register(900, 0x0E, 0x04);      // bit 0 low: side 1, and drive 0 still selected
        bench.Register(1_100, 0x07, 0xC0);    // both ports outputs (bits 6 and 7)
        bench.Register(1_200, 0x0F, 0xA5);    // port B's latch

        bench.RunTo(200);

        Check(bench.Psg.PortA == 0xFF,
            "a port that is an input reads `$FF` — the pull-up, not the latch it was written with",
            $"R14 = ${bench.Psg.Psg(0x0E):X2}, port A = ${bench.Psg.PortA:X2}, R7 = ${bench.Psg.Psg(0x07):X2}");

        bench.RunTo(400);

        Check(bench.Psg.PortA == 0x05 && bench.Psg.PortB == 0xFF,
            "`R7` bit 6 high makes port A an output — the latch drives it; bit 7 low leaves port B an input",
            $"port A = ${bench.Psg.PortA:X2} (R14 = $05), port B = ${bench.Psg.PortB:X2} (R7 = ${bench.Psg.Psg(0x07):X2})");

        bench.RunTo(600);

        Check(bench.Psg.PortA == 0x06 && bench.Machine.Disk.SelectedDrive == -1,
            "`IOA1`/`IOA2` are the drive selects and they are active low — both high selects nothing",
            $"port A = ${bench.Psg.PortA:X2}, the disk's selected drive = {bench.Machine.Disk.SelectedDrive}");

        bench.RunTo(800);

        Check(bench.Psg.PortA == 0x05 && bench.Machine.Disk.SelectedDrive == 0
              && bench.Machine.Disk.Drive(0).DriveSelect && !bench.Machine.Disk.Drive(1).DriveSelect,
            "and `IOA1` low selects drive 0 — `Disk` reads the latch the instant it is written",
            $"port A = ${bench.Psg.PortA:X2}, drive {bench.Machine.Disk.SelectedDrive} selected");

        bench.RunTo(1_000);

        Check(bench.Machine.Disk.SelectedDrive == 0 && bench.Psg.PortA == 0x04,
            "`IOA0` is the side select, also active low, and it does not disturb the drive select",
            $"port A = ${bench.Psg.PortA:X2}, drive {bench.Machine.Disk.SelectedDrive} still selected");

        bench.RunTo(1_300);

        Check(bench.Psg.PortB == 0xA5 && bench.Psg.PortA == 0x04,
            "port B is the parallel port's data lines — an output when `R7` bit 7 is high, and port A is undisturbed",
            $"port B = ${bench.Psg.PortB:X2} (R15 = $A5), port A = ${bench.Psg.PortA:X2} (R14 = $04)");

        // #371 — bit 7 alone makes port B the output; port A stays an input and R14 never reaches
        // the drive selects (Steem iow.cpp `psg.cpp` BIT_6 check; YM2149 datasheet R7 bits 6/7 = IOA/IOB).
        var directions = new Bench();
        directions.Register(100, 0x07, 0x80); // port B output, port A input
        directions.Register(200, 0x0F, 0x5A);
        directions.Register(300, 0x0E, 0x04); // R14 = $04: must not select a drive
        directions.RunTo(500);

        Check(directions.Psg.PortA == 0xFF && directions.Psg.PortB == 0x5A
              && directions.Machine.Disk.SelectedDrive == -1,
            "`R7` = $80 makes port B the output only — port A reads `$FF`, and R14 writes leave the drive select at −1",
            $"port A = {directions.Psg.PortA:X2}, port B = {directions.Psg.PortB:X2}, " +
            $"selected drive = {directions.Machine.Disk.SelectedDrive} (R7 = ${directions.Psg.Psg(0x07):X2})");

        // #740 — an ordinary mixer value with bit 6 clear (0x3E) turns port A into an input: the
        // pull-ups read $FF and the board's drive/side selects see no drive. Restoring bit 6 brings
        // the unchanged R14 latch back to the pins (design/sound-path.md §3.3's 2027-01-02 note).
        var mixer = new Bench();
        mixer.Register(100, 0x0E, 0xBD);     // R14 = drive A, side 0 — written while port A is an input
        mixer.Register(200, 0x07, 0x3E);     // mixer: tone A on, noise off — bit 6 clear
        mixer.Register(400, 0x07, 0x7E);     // the guest restores bit 6
        mixer.Register(500, 0x0E, 0xBD);     // and EmuTOS's set_psg_porta rewrites the same latch
        mixer.RunTo(300);

        Check(mixer.Psg.PortA == 0xFF && mixer.Machine.Disk.SelectedDrive == -1,
            "`R7` = $3E (bit 6 clear) makes port A an input — it reads $FF and leaves no drive selected",
            $"port A = {mixer.Psg.PortA:X2}, R14 = ${mixer.Psg.Psg(0x0E):X2}, selected = {mixer.Machine.Disk.SelectedDrive} (R7 = ${mixer.Psg.Psg(0x07):X2})");

        mixer.RunTo(600);

        Check(mixer.Psg.PortA == 0xBD && mixer.Machine.Disk.SelectedDrive == 0,
            "restoring `R7` bit 6 ($7E) puts the unchanged `R14` latch ($BD) back on the pins — drive A selected again",
            $"port A = {mixer.Psg.PortA:X2}, R14 = ${mixer.Psg.Psg(0x0E):X2}, selected = {mixer.Machine.Disk.SelectedDrive} (R7 = ${mixer.Psg.Psg(0x07):X2})");
        Console.WriteLine();
    }

    // ---- 7. the reset -------------------------------------------------------------------------

    static void TheReset()
    {
        Console.WriteLine("the reset — the register file cleared with `R14` = `$FF`, the ports inputs, the counters at zero (declared)");

        var fresh = new Bench();
        fresh.RunTo(0);

        Check(fresh.Psg.PortA == 0xFF && fresh.Psg.PortB == 0xFF && fresh.Psg.SelectedRegister == 0
              && fresh.Psg.Psg(0x0E) == 0xFF
              && fresh.Psg.EnvelopePosition == 0 && fresh.Psg.NoiseShifts == 0 && fresh.Psg.ToneToggles(0) == 0
              && fresh.Psg.NoiseRegister == 1,
            "at power-on both ports are inputs reading `$FF`, `R14` sits at `$FF` (no drive selected), the select is 0, no counter has moved and the shift register sits at its declared seed",
            $"port A ${fresh.Psg.PortA:X2}, port B ${fresh.Psg.PortB:X2}, R14 ${fresh.Psg.Psg(0x0E):X2}, " +
            $"selected {fresh.Psg.SelectedRegister}, R7 ${fresh.Psg.Psg(0x07):X2}, LFSR ${fresh.Psg.NoiseRegister:X5}");

        var bench = new Bench();
        bench.Register(100, 0x00, 0x1C);
        bench.Register(110, 0x01, 0x01);
        bench.Register(120, 0x07, 0xC0);
        bench.Register(130, 0x0E, 0x05);
        bench.Register(140, 0x0B, 0x01);
        bench.Register(150, 0x0D, 0x0B);
        bench.RunTo(2_000);

        long toggles = bench.Psg.ToneToggles(0);
        long envelopeSteps = bench.Psg.EnvelopeSteps;

        Check(toggles > 0 && envelopeSteps > 0 && bench.Psg.Psg(0x0E) == 0x05,
            "the part is running before the reset — a period written, toggles behind it, the port driving",
            $"{toggles} tone toggle(s), {envelopeSteps} envelope step(s), R14 ${bench.Psg.Psg(0x0E):X2}, " +
            $"port A ${bench.Psg.PortA:X2}");

        bench.Psg.Reset(2_048);

        bool cleared = true;

        for (int register = 0; register < Sound.RegisterCount; register++)
        {
            byte expected = register == 14 ? (byte)0xFF : (byte)0;
            cleared &= bench.Psg.Psg(register) == expected;
        }

        Check(cleared && bench.Psg.PortA == 0xFF && bench.Psg.PortB == 0xFF,
            "the reset clears the register file except `R14` = `$FF` (no drive selected, side 0) — so `R7` = 0 returns both ports to inputs reading `$FF`",
            $"registers at reset values {cleared}, R14 ${bench.Psg.Psg(0x0E):X2}, port A ${bench.Psg.PortA:X2}, port B ${bench.Psg.PortB:X2}");

        Check(bench.Psg.ToneToggles(0) == 0 && bench.Psg.ToneToggles(1) == 0 && bench.Psg.ToneToggles(2) == 0
              && bench.Psg.EnvelopeSteps == 0 && bench.Psg.EnvelopePosition == 0 && bench.Psg.NoiseShifts == 0
              && bench.Psg.TonePeriod(0) == 0 && bench.Psg.EnvelopePeriod == 0,
            "and the counters start at zero, with the periods back to zero",
            $"toggles 0/0/0, envelope steps {bench.Psg.EnvelopeSteps}, noise shifts {bench.Psg.NoiseShifts}, " +
            $"TP {bench.Psg.TonePeriod(0)}, EP {bench.Psg.EnvelopePeriod}");

        bench.Sample(2_048 + Sound.StepTicks);

        Check(bench.Psg.ToneToggles(0) == 1 && bench.Psg.EnvelopePosition == 1,
            "one step after the reset the counters have moved once — a zero period behaves as one",
            $"one grid step ({Sound.StepTicks} ticks): {bench.Psg.ToneToggles(0)} toggle, envelope position " +
            $"{bench.Psg.EnvelopePosition}");
        Console.WriteLine();
    }

    // ---- the datasheet's figures, as the check's own literals ----------------------------------

    /// <summary>One 32-step block: the value at each step, from <paramref name="first"/> by <paramref name="step"/>.</summary>
    static int[] Segment(int first, int step)
    {
        var values = new int[32];

        for (int index = 0; index < values.Length; index++)
        {
            values[index] = first + (step * index);
        }

        return values;
    }

    /// <summary>A held block: the same value, <paramref name="count"/> times.</summary>
    static int[] Flat(int value, int count) => [.. Enumerable.Repeat(value, count)];

    // ---- the bench ----------------------------------------------------------------------------

    /// <summary>
    /// The check's own LFSR — the same rule as the part's, worked here so the row cannot pass by
    /// agreeing with the thing it is testing: bit 0 is the output the previous state carried, and the
    /// register shifts right with stages 17 and 14 exclusive-ored back in (`$12000`).
    /// </summary>
    static int Next(int register, bool high) => high ? (register >> 1) ^ 0x12000 : register >> 1;

    /// <summary>
    /// The two successive toggles a channel's square makes at or after <paramref name="from"/> — found on
    /// the 250 kHz grid, so the distance between them is the period and not an assumed phase. The bus
    /// write's own instant is the counter's phase, which the harness cannot know and does not need.
    /// </summary>
    static (long First, long Second) Edges(Bench bench, int channel, long from, int period)
    {
        // The first sample carries the counters a long way, and several toggles with it; take the
        // reference **after** it, so every later step is one grid step and one toggle at most.
        bench.Sample(from);

        long seen = bench.Psg.ToneToggles(channel);
        long first = -1;
        long second = -1;

        for (long instant = from + Sound.StepTicks; second < 0 && instant < from + ((3L * period) * Sound.StepTicks);
             instant += Sound.StepTicks)
        {
            bench.Sample(instant);
            long now = bench.Psg.ToneToggles(channel);

            if (now == seen)
            {
                continue;
            }

            if (first < 0)
            {
                first = instant;
            }
            else
            {
                second = instant;
            }

            seen = now;
        }

        return (first, second);
    }

    /// <summary>
    /// Samples 96 successive envelope steps and holds each one against the figure at the position the
    /// counter reports — so the row does not care where in the shape the window starts, and the position
    /// cycle is checked beside the values.
    /// </summary>
    static (int Matched, int Sampled, bool Walking) Walk(Bench bench, int[] values)
    {
        int matched = 0;
        int sampled = 0;
        bool walking = true;
        int previous = -1;
        long instant = 4_096;

        while (sampled < 96 && instant < 4_096 + (120 * Sound.StepTicks))
        {
            bench.Sample(instant);

            int position = bench.Psg.EnvelopePosition;

            if (sampled > 0)
            {
                walking &= position == (previous == 95 ? 32 : previous + 1);
            }

            if (position < values.Length && bench.Psg.EnvelopeLevel == values[position])
            {
                matched++;
            }

            previous = position;
            sampled++;
            instant += Sound.StepTicks;
        }

        return (matched, sampled, walking);
    }

    /// <summary>One machine with the System Control Unit launched, the PSG in it, and a scripted bus.</summary>
    sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal Bench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
            Machine.SystemControlUnit.Launch();
        }

        internal MachineModel Machine { get; }

        internal Sound Psg => Machine.Sound;

        /// <summary>One read; the answers come back in script order, so ordinal 0 is the first one.</summary>
        internal void Read(long at, uint address) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0, Byte: true));

        /// <summary>One data write to a named register — the select, then the data one tick later. Both are byte stores.</summary>
        internal void Register(long at, int register, int value)
        {
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, Select, (ushort)register, Byte: true));
            _steps.Add(new WorkloadDriver.Step(at + 1, WorkloadDriver.StepKind.Write, Data, (ushort)value, Byte: true));
        }

        /// <summary>A select write alone, with no data write after it.</summary>
        internal void SelectOnly(long at, int register) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, Select, (ushort)register, Byte: true));

        /// <summary>A raw byte write to an address — the odd alias or a data write past a bad select.</summary>
        internal void WriteByte(long at, uint address, int value) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, (ushort)value, Byte: true));

        /// <summary>The byte a read answered — the low lane, which is where the PSG's data rides.</summary>
        internal ushort Answer(int ordinal) =>
            _driver.Answers.Count > ordinal ? (ushort)(_driver.Answers[ordinal] & 0xFF) : (ushort)0;

        /// <summary>Runs the machine to an instant and lets the PSG catch up to it — the seam #160 uses (#158 renamed it `AdvanceTo`).</summary>
        internal void Sample(long instant)
        {
            RunTo(instant);
            Machine.Sound.AdvanceTo(instant);
        }

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }
    }

    /// <summary>Builds a bench whose only programming is EP and a shape — the shape write restarts the envelope.</summary>
    static Bench EnvelopeBench(long at, int shape)
    {
        var bench = new Bench();
        bench.Register(at, 0x0B, 0x01);        // EP = 1
        bench.Register(at + 10, 0x0C, 0x00);
        bench.Register(at + 20, 0x0D, shape);
        return bench;
    }

    // ---- the verdict --------------------------------------------------------------------------

    static void Check(bool condition, string what, string detail)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what} — {detail}");
    }
}
#endif
