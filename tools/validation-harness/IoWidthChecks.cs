#if DEBUG
// ============================================================================================
// check-io-widths — #340: the oracle sweep, every IO register's width and byte lane.
//
// **The table is transcribed from the two vendored oracles, never from our code**:
// `tools/validation-harness/io-widths-oracles.tsv` carries one row per Hatari table entry
// (`ioMemTabST.c` 140 rows, `ioMemTabSTE.c` 193 rows) and per Steem `device_map.h` row (130),
// with `file:line` provenance. The row counts and the canonical widths are asserted here so a
// silent edit to the table is a failure, not a smaller table.
//
// **The rows that drive the bus are the part that can fail**: a chip's `Register(...)` contract
// cannot see the lane (the blitter's two green rows passed while `tas $FF8A3C` read the SKEW
// byte), so every assertion below is a `Machine` exchange through the CPU's bus, or a program's
// equivalent. The blitter pair is the known-correct example that proves the table's encoding;
// the MFP word lane, the video counter's read-only pair, the SCU byte-register block's word
// lanes and the Shifter/PSG/ACIA byte pairs are the rows the sweep found wanting (they were red
// on `origin/main` before the fix commit; see the record).
//
// **Where the oracles disagree with our die study**, the assert holds our law and the row's
// comment names the disagreement; `TheNamedDivergences()` prints the table's residual
// disagreements so the next owner reads them as decisions, not omissions.
// ============================================================================================

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class IoWidthChecks
{
    static int _failures;
    static int _notes;

    internal static int Run()
    {
        _failures = 0;
        _notes = 0;

        Console.WriteLine("check-io-widths — #340: the oracle table's widths and the byte lanes through the bus");
        Console.WriteLine();

        TheOracleTable();
        TheBlitterByteFields();
        TheMfpWordLane();
        TheVideoCounterPair();
        TheScuBlockWordLanes();
        TheShifterBytePairs();
        ThePsgPair();
        TheAciaPair();
        TheU300Width();
        ThePaletteWidth();
        TheNamedDivergences();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"io-widths PASS — {_notes} named divergence(s), the table and the bus rows agree with the oracles"
            : $"io-widths FAIL — {_failures} assertion(s), {_notes} named divergence(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the transcribed table ------------------------------------------------------------

    /// <summary>One row of the oracle table, with the file:line it was transcribed from.</summary>
    readonly record struct OracleRow(string Source, uint Address, string Width, string Span,
        string ReadHandler, string WriteHandler, int Line);

    static void TheOracleTable()
    {
        Console.WriteLine("1. the transcribed table — io-widths-oracles.tsv, parsed as provenance");

        string path = LocateTable();
        var rows = new List<OracleRow>();

        foreach (string line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("source\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            rows.Add(new OracleRow(fields[0], uint.Parse(fields[1][2..], NumberStyles.HexNumber),
                fields[2], fields[3], fields[4], fields[5], int.Parse(fields[6], CultureInfo.InvariantCulture)));
        }

        int st = rows.Count(row => row.Source == "hatari-st");
        int ste = rows.Count(row => row.Source == "hatari-ste");
        int steem = rows.Count(row => row.Source == "steem");

        Check(st == 140 && ste == 193 && steem == 130,
            "the table is the three oracle files' own rows — 140 ST, 193 STE, 130 Steem",
            $"{st} hatari-st rows, {ste} hatari-ste rows, {steem} steem rows");

        int bytes = rows.Count(row => row.Source.StartsWith("hatari", StringComparison.Ordinal) && row.Width == "SIZE_BYTE");
        int words = rows.Count(row => row.Source.StartsWith("hatari", StringComparison.Ordinal) && row.Width == "SIZE_WORD");
        int longs = rows.Count(row => row.Source.StartsWith("hatari", StringComparison.Ordinal) && row.Width == "SIZE_LONG");
        int voids = rows.Count(row => row.Source.StartsWith("hatari", StringComparison.Ordinal) && row.Width == "void");

        Check(bytes == 224 && words == 95 && longs == 4 && voids == 10,
            "the width histogram is the one read off the two Hatari tables",
            $"{bytes} SIZE_BYTE, {words} SIZE_WORD, {longs} SIZE_LONG, {voids} void spans");

        // The canonical rows that carry the ticket's own facts, with their provenance lines.
        OracleRow blitterControl = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8A3C);
        OracleRow blitterSkew = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8A3D);
        OracleRow fdc = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8604);
        OracleRow sound = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8900);
        OracleRow res0 = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8260);
        OracleRow res1 = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8261);
        OracleRow scroll0 = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8264);
        OracleRow scroll1 = rows.First(row => row.Source == "hatari-ste" && row.Address == 0xFF8265);
        OracleRow steemLine = rows.First(row => row.Source == "steem" && row.Address == 0xFF8A3C);

        Check(blitterControl.Width == "SIZE_BYTE" && blitterControl.ReadHandler == "Blitter_Control_ReadByte"
              && blitterControl.WriteHandler == "Blitter_Control_WriteByte"
              && blitterSkew.Width == "SIZE_BYTE" && blitterSkew.ReadHandler == "Blitter_Skew_ReadByte"
              && blitterControl.Line == 197 && blitterSkew.Line == 198,
            "the blitter's four byte fields are four SIZE_BYTE rows in both Hatari tables (STE 195–198)",
            $"$FF8A3C {blitterControl.Width} {blitterControl.ReadHandler} at ioMemTabSTE.c:{blitterControl.Line}; " +
            $"$FF8A3D {blitterSkew.ReadHandler} at :{blitterSkew.Line}");

        Check(fdc.Width == "SIZE_WORD" && fdc.ReadHandler == "FDC_DiskControllerStatus_ReadWord"
              && sound.Width == "SIZE_WORD" && sound.ReadHandler == "DmaSnd_SoundControl_ReadWord",
            "the DMA/FDC window is SIZE_WORD and SCNTL is the SIZE_WORD row with the byte at $FF8901",
            $"$FF8604 {fdc.Width} {fdc.ReadHandler} (ioMemTabSTE.c:{fdc.Line}); " +
            $"$FF8900 {sound.Width} {sound.ReadHandler} (ioMemTabSTE.c:{sound.Line})");

        Check(res0.Width == "SIZE_BYTE" && res1.Width == "SIZE_BYTE"
              && scroll0.Width == "SIZE_BYTE" && scroll1.Width == "SIZE_BYTE",
            "the Shifter's two pairs are two SIZE_BYTE rows each — $FF8260/61 and $FF8264/65",
            $"60/61 {res0.Width}/{res1.Width} at ioMemTabSTE.c:{res0.Line}/{res1.Line}; " +
            $"64/65 {scroll0.Width}/{scroll1.Width} at :{scroll0.Line}/{scroll1.Line}");

        Check(steemLine.Width == "byte" && steemLine.ReadHandler.Contains("Line Number", StringComparison.Ordinal),
            "Steem's device_map.h names $FF8A3C as the byte Line Number register — its cleanest width statement",
            $"device_map.h:{steemLine.Line}: `{steemLine.ReadHandler}` ({steemLine.Width})");
        Console.WriteLine();
    }

    static string LocateTable()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "tools", "validation-harness", "io-widths-oracles.tsv");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        string relative = Path.Combine(Directory.GetCurrentDirectory(), "tools", "validation-harness", "io-widths-oracles.tsv");
        if (File.Exists(relative))
        {
            return relative;
        }

        throw new FileNotFoundException("io-widths-oracles.tsv not found beside the harness or at the repo root");
    }

    // ---- 2. the blitter pair — the known-correct example ------------------------------------

    static void TheBlitterByteFields()
    {
        Console.WriteLine("2. the blitter's byte fields — the known-correct example the table's encoding is proved on");

        var bench = new BusBench();
        bench.Write(1_000, 0xFF8A3A, 0x02, bytes: true);   // HOP (even field)
        bench.Write(1_400, 0xFF8A3B, 0x05, bytes: true);   // LOP (odd field)
        bench.Read(1_800, 0xFF8A3A, bytes: true);
        bench.Read(2_100, 0xFF8A3B, bytes: true);
        bench.Read(2_400, 0xFF8A3A);
        bench.Write(2_700, 0xFF8A28, 0x1234);              // a word register
        bench.Write(3_000, 0xFF8A28, 0xFF, bytes: true);   // its byte write is dropped
        bench.Read(3_300, 0xFF8A28);
        bench.Write(3_600, 0xFF8A3C, 0x2385);              // word across control | skew
        bench.Read(3_900, 0xFF8A3C, bytes: true);
        bench.Read(4_200, 0xFF8A3D, bytes: true);
        bench.Read(4_500, 0xFF8A3C);
        bench.Read(4_800, 0xFF8A3E);
        bench.RunTo(5_400);

        var answers = bench.Driver.Answers;
        Check(answers.Count == 8 && answers[0] == 0x0002 && answers[1] == 0x0005 && answers[2] == 0x0205,
            "writes of both byte fields read back in their own lanes and as one word",
            $"byte $FF8A3A=${answers[0]:X4}, byte $FF8A3B=${answers[1]:X4}, word=${answers[2]:X4} (wanted 02/05/0205)");
        Check(answers[3] == 0x1234,
            "a byte write to a word register is dropped — the die's word select needs both strobes",
            $"end mask 1 stayed ${answers[3]:X4} after a byte write of $FF");
        Check(answers[4] == 0x0023 && answers[5] == 0x0085 && answers[6] == 0x2385 && answers[7] == 0x0000,
            "a word write to $FF8A3C lands both halves, and $FF8A3E is inside the window answering zero",
            $"$FF8A3C=${answers[4]:X4}, $FF8A3D=${answers[5]:X4}, word=${answers[6]:X4}, $FF8A3E=${answers[7]:X4}");
        Check(bench.Machine.SystemControlUnit.BusFaults == 0,
            "no bus fault in the blitter window",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s)");
        Console.WriteLine();
    }

    // ---- 3. the MFP word lane ----------------------------------------------------------------

    static void TheMfpWordLane()
    {
        Console.WriteLine("3. the MFP — a byte at the even lane faults, a word reaches the odd register through LDS");

        var bench = new BusBench();
        bench.Read(1_000, 0xFFFA00, bytes: true);     // even byte: no register, BERR
        bench.Read(1_400, 0xFFFA00);                  // word: GPIP in the low lane, high floats $FF
        bench.Write(1_800, 0xFFFA02, 0xFFA5);         // word: AER is at $FFFA03, low byte ← $A5
        bench.Read(2_200, 0xFFFA03, bytes: true);
        bench.Read(2_600, 0xFFFA02);
        bench.RunTo(3_200);

        var answers = bench.Driver.Answers;
        Check(bench.Machine.SystemControlUnit.BusFaults == 1 && answers[0] == 0x0000,
            "a byte read at $FFFA00 faults — DC0 is not decoded and DS is tied to LDS",
            $"answered ${answers[0]:X4}, {bench.Machine.SystemControlUnit.BusFaults} fault(s)");
        Check(answers[1] == 0xFFFB,
            "a word read at $FFFA00 answers GPIP on the low lane with the floating high lane — both oracles agree",
            $"word answered ${answers[1]:X4} (wanted $FFFB: hatari ioMem.c wget decomposes, Steem ior.cpp:855 checks lds)");
        Check(answers[2] == 0x00A5 && answers[3] == 0xFFA5,
            "a word write at $FFFA02 lands its low byte in AER ($FFFA03) — the 68000's word asserts both strobes",
            $"AER byte=${answers[2]:X4}, word=${answers[3]:X4} after `move.w #$FFA5,$FFFA02` (wanted $A5 / $FFA5)");
        Console.WriteLine();
    }

    // ---- 4. the video counter's read-only pair through the bus -------------------------------

    static void TheVideoCounterPair()
    {
        Console.WriteLine("4. the video counter — $FF8207/$FF8209 are read nets through the bus, not just the chip API");

        var bench = new BusBench();
        bench.Write(1_000, 0xFF8201, 0x02, bytes: true);   // base = $023400 (three distinct bytes)
        bench.Write(1_400, 0xFF8203, 0x34, bytes: true);
        bench.Write(1_800, 0xFF8205, 0x00, bytes: true);

        // Line 39, 980 ticks in: 15 groups delivered (each 4 words = 8 bytes) → $023400 + $78.
        bench.Read(80_852, 0xFF8207, bytes: true);
        // Line 39, 1 280 ticks in: 20 groups → $023400 + $A0.
        bench.Read(81_152, 0xFF8209, bytes: true);
        bench.RunTo(82_000);

        var answers = bench.Driver.Answers;
        var scu = bench.Machine.SystemControlUnit;
        Check(answers.Count == 2 && answers[0] == 0x0034 && answers[1] == 0x00A0,
            "the guest reads the running video counter's middle and low bytes — not the idle image $FF",
            $"$FF8207=${answers[0]:X4} (wanted $34), $FF8209=${answers[1]:X4} (wanted $A0); " +
            $"scu.VideoAddress=${scu.VideoAddress:X6} (design: base + (line−39)×160 + groups×8)");
        Check(bench.Machine.SystemControlUnit.BusFaults == 0,
            "the counter pair answers with no bus fault",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s)");
        Console.WriteLine();
    }

    // ---- 5. the SCU register block's word lanes ----------------------------------------------

    static void TheScuBlockWordLanes()
    {
        Console.WriteLine("5. the SCU block — a word at an even base reaches both byte lanes ($FF8000–$FF823F)");

        var bench = new BusBench();
        bench.Write(1_000, 0xFF8200, 0xFF02);        // high: $FF8200 hole; low: $FF8201 VIDBH ← $02
        bench.Read(1_400, 0xFF8201, bytes: true);
        bench.Read(1_800, 0xFF8200);                 // word = $FF in the high hole, $02 base
        bench.Write(2_200, 0xFF820A, 0xA55A);        // high: SYNCSEL ← $A5; low: $FF820B hole
        bench.Read(2_600, 0xFF820A, bytes: true);
        bench.Read(3_000, 0xFF820A);                 // high $A5, low is the idle image $FF in this model
        bench.RunTo(3_600);

        var answers = bench.Driver.Answers;
        Check(answers.Count == 4 && answers[0] == 0x0002 && answers[1] == 0xFF02,
            "a word write at $FF8200 lands its low byte in $FF8201 (VIDBH) — the odd register sees LDS",
            $"byte $FF8201=${answers[0]:X4} (wanted $02), word $FF8200=${answers[1]:X4} (wanted $FF02)");
        Check(answers[2] == 0x00A5 && answers[3] == 0xA5FF,
            "a word write at $FF820A takes the high byte for SYNCSEL — the 8-bit register on D15–D8",
            $"byte $FF820A=${answers[2]:X4} (wanted $A5), word=${answers[3]:X4} (wanted $A5FF; " +
            "Hatari STE's $FF820B VoidRead_00 would make the low byte $00 — named divergence)");
        Console.WriteLine();
    }

    // ---- 6. the Shifter's two byte pairs -----------------------------------------------------

    static void TheShifterBytePairs()
    {
        Console.WriteLine("6. the Shifter pairs — word cycles land both bytes ($FF8260/61, $FF8264/65)");

        var mode = new BusBench();
        mode.Write(1_000, 0xFF8260, 0x0101);         // mode pair: 8260 ← $01 (medium), 8261 ← $01
        mode.Read(1_400, 0xFF8260, bytes: true);
        mode.Read(1_800, 0xFF8261, bytes: true);
        mode.Read(2_200, 0xFF8260);
        mode.RunTo(2_800);

        var modeAnswers = mode.Driver.Answers;
        Check(modeAnswers.Count == 3 && modeAnswers[0] == 0x0001 && modeAnswers[1] == 0x0001
              && modeAnswers[2] == 0x0101,
            "a word write at $FF8260 lands the GLUE mode above and the Shifter-only mode below",
            $"8260=${modeAnswers[0]:X4} (wanted 01), 8261=${modeAnswers[1]:X4} (wanted 01), " +
            $"word=${modeAnswers[2]:X4} (wanted 0101)");

        // #350 decision 4: the pair stores the full byte, but a read-back masks to bits 0–1
        // (Hatari STE Video_Res_ReadByte, video.c:5310–5327). A word read composes both masks.
        var masked = new BusBench();
        masked.Write(1_000, 0xFF8260, 0xFF, bytes: true);
        masked.Read(1_400, 0xFF8260, bytes: true);   // $FF & $03 = $03
        masked.Write(1_800, 0xFF8261, 0xFE, bytes: true);
        masked.Read(2_200, 0xFF8261, bytes: true);   // $FE & $03 = $02
        masked.Read(2_600, 0xFF8260);                // word = $0302
        masked.RunTo(3_200);

        var maskedAnswers = masked.Driver.Answers;
        Check(maskedAnswers.Count == 3 && maskedAnswers[0] == 0x0003 && maskedAnswers[1] == 0x0002
              && maskedAnswers[2] == 0x0302,
            "the mode pair reads back masked to bits 0–1, and a word composes both masked lanes (#350 decision 4)",
            $"8260=${maskedAnswers[0]:X4} (wanted 03 from FF), 8261=${maskedAnswers[1]:X4} (wanted 02 from FE), " +
            $"word=${maskedAnswers[2]:X4} (wanted 0302; storage keeps the full byte, read-back masks)");

        var scroll = new BusBench();
        scroll.Write(1_000, 0xFF8264, 0x0507);       // scroll pair: 8264 ← $05, 8265 ← $07 (prefetch)
        scroll.Read(1_400, 0xFF8264, bytes: true);
        scroll.Read(1_800, 0xFF8265, bytes: true);
        scroll.Read(2_200, 0xFF8264);
        scroll.RunTo(2_800);

        var scrollAnswers = scroll.Driver.Answers;
        Check(scrollAnswers.Count == 3 && scrollAnswers[0] == 0x0005 && scrollAnswers[1] == 0x0007
              && scrollAnswers[2] == 0x0507,
            "a word write at $FF8264 lands the no-prefetch scroll above and the prefetch scroll below",
            $"8264=${scrollAnswers[0]:X4} (wanted 05), 8265=${scrollAnswers[1]:X4} (wanted 07), " +
            $"word=${scrollAnswers[2]:X4} (wanted 0507)");
        Console.WriteLine();
    }

    // ---- 7. the PSG port pair ----------------------------------------------------------------

    static void ThePsgPair()
    {
        Console.WriteLine("7. the PSG — a word at $FF8800/02 takes the high byte, the odd shadow is byte-only");

        var bench = new BusBench();
        bench.Write(1_000, 0xFF8800, 0x00, bytes: true);   // select R0
        bench.Write(1_400, 0xFF8802, 0x11, bytes: true);   // R0 ← $11
        bench.Write(1_800, 0xFF8800, 0x07, bytes: true);   // select R7
        bench.Write(2_200, 0xFF8802, 0x22, bytes: true);   // R7 ← $22
        bench.Write(2_600, 0xFF8800, 0x00, bytes: true);   // select R0 again
        bench.Write(3_000, 0xFF8800, 0x0700);              // word: high byte $07 selects R7
        bench.Read(3_400, 0xFF8800, bytes: true);          // selected register R7 = $22
        bench.Read(3_800, 0xFF8800);                       // word: R7 above, floating $FF below
        bench.Write(4_200, 0xFF8802, 0x3400);              // word data: high $34 to the selected R7
        bench.Read(4_600, 0xFF8802, bytes: true);          // #350 decision 3: data-port read floats $FF
        bench.Read(5_000, 0xFF8802);                       // word: both lanes float $FFFF
        bench.Read(5_400, 0xFF8800, bytes: true);          // selected-register read-back stays at $FF8800
        bench.RunTo(6_000);

        var answers = bench.Driver.Answers;
        Check(answers.Count == 5 && answers[0] == 0x0022 && answers[1] == 0x22FF,
            "a word write at $FF8800 selects with its high byte — R7 ($22), not R0 ($11); word read hosts it",
            $"byte $FF8800=${answers[0]:X4} (wanted $22), word=${answers[1]:X4} (wanted $22FF)");
        Check(answers[2] == 0x00FF && answers[3] == 0xFFFF,
            "a data-port read at $FF8802 floats $FF on a byte and $FFFF on a word (#350 decision 3; both oracles agree)",
            $"byte $FF8802=${answers[2]:X4} (wanted $00FF), word=${answers[3]:X4} (wanted $FFFF; Hatari psg.c:531–535, Steem ior.cpp:437–467)");
        Check(answers[4] == 0x0034,
            "a word write at $FF8802 wrote the selected R7 ($34), and $FF8800 still answers it — the ROM-backed read-back",
            $"selected register read at $FF8800=${answers[4]:X4} (wanted $34)");
        Check(bench.Machine.SystemControlUnit.BusFaults == 0,
            "the PSG pair answers with no bus fault",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s)");
        Console.WriteLine();
    }

    // ---- 8. the ACIA pair --------------------------------------------------------------------

    static void TheAciaPair()
    {
        Console.WriteLine("8. the ACIAs — a word at $FFFC00/04 takes the high byte for the even registers");

        var bench = new BusBench();
        bench.Write(1_000, 0xFFFC00, 0x9600);         // keyboard control ← $96 (÷64, RIE, 8N1)
        bench.Read(1_400, 0xFFFC00);                  // word: status $02 above, floating $FF below
        bench.Write(1_800, 0xFFFC04, 0x1500);         // MIDI control ← $15 (÷16, 8N1)
        bench.Read(2_200, 0xFFFC04);
        bench.RunTo(2_800);

        var answers = bench.Driver.Answers;
        var controllers = bench.Machine.Controllers;
        Check(controllers.Keyboard.Divisor == 64 && controllers.Midi.Divisor == 16
              && controllers.Keyboard.Programmed && controllers.Midi.Programmed,
            "a word write at $FFFC00/$FFFC04 programs each ACIA from its high byte ($96 → ÷64, $15 → ÷16)",
            $"keyboard divisor {controllers.Keyboard.Divisor}, MIDI divisor {controllers.Midi.Divisor} " +
            "(the low byte $00 would have left both at ÷1)");
        Check(answers.Count == 2 && answers[0] == 0x02FF && answers[1] == 0x02FF,
            "word reads answer the status byte above and the floating low lane $FF",
            $"$FFFC00=${answers[0]:X4}, $FFFC04=${answers[1]:X4} (wanted $02FF: status $02, low lane $FF)");
        Console.WriteLine();
    }

    // ---- 9. U300's word-only width (#350 decision 1) -----------------------------------------

    static void TheU300Width()
    {
        Console.WriteLine("9. U300 — byte accesses to $FF8604/06 and A1 aliases fault; word accesses answer (#350 decision 1)");

        var bench = new BusBench();
        uint[] wordOnly = [0xFF8604, 0xFF8606, 0xFF8608, 0xFF860A, 0xFF860C, 0xFF860E];
        long at = 1_000;
        foreach (uint address in wordOnly)
        {
            bench.Write(at, address, 0x0005, bytes: true);   // byte write: BERR, no store
            at += 400;
        }

        bench.Write(at, 0xFF8606, 0x0002);                   // word write: mode reaches FDC track register (CA1)
        at += 400;
        bench.Write(at, 0xFF8604, 0x0005);                   // word write: accepted, track ← 5
        at += 2_000;                                         // past the FDC's 32 µs re-access guard
        bench.Read(at, 0xFF8604);                            // word read: accepted, answers the track register
        at += 400;
        bench.RunTo(at + 600);

        var answers = bench.Driver.Answers;
        Check(bench.Machine.SystemControlUnit.BusFaults == 6,
            "a byte write at each U300 register/alias faults — the word-only decode (#350 decision 1)",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s) for 6 byte writes; " +
            "Hatari SIZE_WORD + FDC_Dma/FDC_DiskController handlers, Steem ior.cpp:286–288; " +
            "die study: U300 has D0–D15/A1 only, no strobes/BERR pin, so U400 is assumed to fault");
        Check(answers.Count == 1 && answers[0] == 0x0005 && bench.Machine.Disk.LastWindow == 0x0005,
            "the same registers answer a word cycle — one word write/read at $FF8604 lands and returns $0005",
            $"word read=${(answers.Count == 1 ? answers[0] : 0):X4} (wanted $0005), " +
            $"window=${bench.Machine.Disk.LastWindow:X4}");
        Console.WriteLine();
    }

    // ---- 10. the palette's 12-bit latch (#350 decision 5) ------------------------------------

    static void ThePaletteWidth()
    {
        Console.WriteLine("10. Palette — 12-bit STE latch: storage and read-back mask to $0FFF (#350 decision 5)");

        var bench = new BusBench();
        bench.Write(1_000, 0xFF8240, 0xA5A5);          // high nibble dropped -> $05A5
        bench.Read(1_400, 0xFF8240);
        bench.Write(1_800, 0xFF8240, 0xFF, bytes: true); // byte duplicates to $FFFF -> $0FFF
        bench.Read(2_200, 0xFF8240);
        bench.Write(2_600, 0xFF8242, 0x0123);          // a 12-bit value stays untouched
        bench.Read(3_000, 0xFF8242);
        bench.RunTo(3_600);

        var answers = bench.Driver.Answers;
        Check(answers.Count == 3 && answers[0] == 0x05A5 && answers[1] == 0x0FFF && answers[2] == 0x0123,
            "palette writes mask to 12 bits and read back masked — $A5A5 -> $05A5, byte $FF -> $0FFF",
            $"$FF8240=${answers[0]:X4} (wanted $05A5), byte $FF -> $FF8240=${answers[1]:X4} (wanted $0FFF), " +
            $"$FF8242=${answers[2]:X4} (wanted $0123); Hatari video.c:5402–5426 masks STE writes, paint used 12 bits");
        Check(bench.Machine.Video.RegisterPalette(bench.Machine.Video.Clock, 0, 0, false) == 0x0FFF,
            "the chip's own palette latch holds the masked value, not the full 16-bit word",
            $"palette[0] = ${bench.Machine.Video.RegisterPalette(bench.Machine.Video.Clock, 0, 0, false):X4}");
        Console.WriteLine();
    }

    // ---- 11. the residual disagreements, named ----------------------------------------------

    static void TheNamedDivergences()
    {
        Console.WriteLine("11. the table diff's residual disagreements — our ruled law stands, the oracles are named");

        Note("$FF820A read: our stored byte reads back as written; Hatari/Steem OR bits 2–7 to 1 (the unused bits read high). " +
             "#350 decision 4 masked $FF8260/61 only; the sync byte remains a named divergence. The model stores the sync bit " +
             "and ignores interlace by ruling (design/video.md, 2026-11-21).");
        Note("$FF820B/$FF8266–7F idle image: #350 decision 2 kept the single global $FF no-read-net law (#133); Hatari STE's " +
             "IoMem_VoidRead_00 answers $00 there and at $FF8262–63. The oracles disagree (Hatari general void is $FF, Steem " +
             "defaults $FFFF/STE unused mix $00/$FE) and the drawings give these addresses no read net. $FF8262/63 are " +
             "modelled Shifter latches where Hatari voids them — still named, not ruled.");
        Note("$FF8801/03 and $FFFC01/03/05/07: the model mirrors the port/ACIA one byte above (design/input-path.md §2, " +
             "check-acia's alias), while both oracles treat the odd byte as void. #350 decision 3 fixed the $FF8802 READ " +
             "to $FF; the odd-alias mirror remains a named divergence. $FF8900's byte-as-SCNTL convenience is the same family.");
        Note("$FF9000 (word void), $FF9204–$FF9210 gaps, $FFFA30–3F mirror and $FFFC21–3F RTC: our decode answers the " +
             "port block's whole window with idle, mirrors the MFP block at $FFFA30, and faults the machine's absent RTC; " +
             "Hatari STE voids $FF9000/RTC and lists only the port addresses (Steem joy.c returns Illegal for gaps). " +
             "Each is a model choice recorded in design; none is in the corpus's boot path.");
        Console.WriteLine();
    }

    static void Note(string text)
    {
        _notes++;
        Console.WriteLine($"   note  {text}");
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
