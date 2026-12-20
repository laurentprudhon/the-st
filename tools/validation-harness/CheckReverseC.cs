// ============================================================================================
// check-reversec — #429 S4: the reversible C (language, decompiler, compiler, round-trip gate).
//
// Literal fixture PRG built in C# (no committed game): 376 bytes of TEXT with 45 instructions in two
// runs (a function, a hole of data, a relocated pointer's code), a 20-byte DATA segment with a
// relocated pointer, two DRI symbols and a 5-fixup relocation stream that carries the 1-byte skip.
//   1. bytes -> C -> bytes equal per segment (header, TEXT, DATA, relocations) and per function;
//   2. renaming/typing declarations (functions, labels, data names, a packed struct with a pointer
//      field and an array field) and adding comments recompiles to the same bytes;
//   3. a deliberately wrong statement is reported at its address with its line and expected/actual
//      words; a wrong data byte is reported in DATA; a type contradiction is a named compile error;
//   4. the census of the tiers over the sample (every family has a lowering-table row);
//   5. the totality sweep: every one of the 65 536 first words the decoder names round-trips;
//   6. tier-3 sugars lower to their fixed word-form patterns;
//   7. CLI decompile / compile --verify: stable across two runs, envelope, no absolute host path.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Machine.Cpu;

namespace TheST.Harness;

internal static class ReverseCChecks
{
    const uint Base = 0x0001_0000;
    const int TextSize = 376;
    const int DataSize = 20;
    const int SymbolSize = 28;

    static readonly int[] ExpectedFixups = [38, 68, 86, 366, 380];
    static readonly byte[] ExpectedRelocationStream = [0x00, 0x00, 0x00, 0x26, 0x1E, 0x12, 0x01, 0x1A, 0x0E, 0x00];

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-reversec — #429 S4: the reversible C");
        Console.WriteLine();

        (byte[] prg, byte[] text, byte[] data) = BuildFixture();
        FixtureSection(prg, text, data);
        Console.WriteLine();
        SweepSection();
        Console.WriteLine();
        DecompileSection(prg, text, data);
        Console.WriteLine();

        Console.WriteLine(_failures == 0 ? "check-reversec PASS" : $"check-reversec FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }

    // =========================================================================================
    // the literal fixture PRG
    // =========================================================================================

    static (byte[] Prg, byte[] Text, byte[] Data) BuildFixture()
    {
        var words = new List<ushort>();
        var fixups = new List<(int WordIndex, string Target)>();

        void At(int offset)
        {
            if (words.Count * 2 != offset)
            {
                throw new InvalidOperationException($"fixture builder desync: at {words.Count * 2}, expected {offset}");
            }
        }

        void W(params ushort[] w) => words.AddRange(w);

        void WLong(string target)
        {
            fixups.Add((words.Count, target));
            words.Add(0);
            words.Add(0);
        }

        // ---- entry (sub_0001001C) --------------------------------------------------------------
        At(0); W(0x7005);                         // moveq #5,d0
        At(2); W(0x2001);                         // move.l d1,d0
        At(4); W(0x3140, 0x0004);                 // move.w d0,4(a0)
        At(8); W(0x3218);                         // move.w (a0)+,d1
        At(10); W(0x3421);                        // move.w -(a1),d2
        At(12); W(0xD041);                        // add.w d1,d0
        At(14); W(0x508F);                        // addq.l #8,sp
        At(16); W(0x0640, 0x0100);                // addi.w #$0100,d0
        At(20); W(0x5840);                        // addq.w #4,d0
        At(22); W(0x0240, 0x000F);                // andi.w #$000F,d0
        At(26); W(0xE788);                        // lsl.l #3,d0
        At(28); W(0xE3A8);                        // lsl.l d1,d0
        At(30); W(0xB181);                        // eor.l d0,d1
        At(32); W(0xB240);                        // cmp.w d0,d1
        At(34); W(0x4A50);                        // tst.w (a0)
        At(36); W(0x41F9); WLong("data");         // lea abs.l(data),a0
        At(42); W(0x4869, 0x0004);                // pea 4(a1)
        At(46); W(0x45E9, 0x0004);                // lea 4(a1),a2
        At(50); W(0x5240);                        // addq.w #1,d0
        At(52); W(0x5340);                        // subq.w #1,d0
        At(54); W(0xD1C1);                        // adda.l d1,a0
        At(56); W(0x2250);                        // move.l (a0),a1
        At(58); W(0x3089);                        // move.w a1,(a0)
        At(60); W(0x203C, 0x1234, 0x5678);        // move.l #$12345678,d0
        At(66); W(0x203C); WLong("entry");        // move.l #entry,d0
        At(72); W(0x13C0, 0xFFFF, 0x8800);        // move.b d0,$FFFF8800
        At(78); W(0x0800, 0x0003);                // btst #3,d0
        At(82); W(0x0310);                        // btst d1,(a0)
        At(84); W(0x4EB9); WLong("leaf");         // jsr abs.l(leaf)
        At(90); W(0x6100, 0x0014);                // bsr.w leaf (base 92, target 112)
        At(94); W(0x6704);                        // beq.s L_00010080 (base 96, target 100)
        At(96); W(0x4E41);                        // trap #1
        At(98); W(0x508F);                        // addq.l #8,sp
        At(100); W(0x51C8, 0xFFFE);               // dbf d0,L_00010080 (base 102, target 100)
        At(104); W(0x3F3C, 0x003F);               // move.w #$3F,-(sp)
        At(108); W(0x4E41);                       // trap #1
        At(110); W(0x4E75);                       // rts

        // ---- leaf (sub_0001008C) ---------------------------------------------------------------
        At(112); W(0x4840);                       // swap d0
        At(114); W(0xC141);                       // exg d0,d1
        At(116); W(0x4E56, 0xFFF8);               // link a6,#-8
        At(120); W(0x4E5E);                       // unlk a6
        At(122); W(0xC0D0);                       // mulu.w (a0),d0
        At(124); W(0x48E7, 0xC000);               // movem.l d0-d1,-(sp)
        At(128); W(0x4CDF, 0x0003);               // movem.l (sp)+,d0-d1
        At(132); W(0x57C0);                       // seq d0
        At(134); W(0x4AD0);                       // tas (a0)
        At(136); W(0x4440);                       // neg.w d0
        At(138); W(0x4600);                       // not.b d0
        At(140); W(0x4280);                       // clr.l d0
        At(142); W(0x4881);                       // ext.w d1
        At(144); W(0xE341);                       // asl.w #1,d1
        At(146); W(0xE0D0);                       // asr.w (a0)
        At(148); W(0x4E75);                       // rts

        // ---- data blob in TEXT: 216 filler bytes then a relocated pointer to the second run ----
        At(150);
        for (int i = 0; i < 108; i++)
        {
            byte firstByte = (byte)(((i * 2) * 7 + 3) & 0xFF);
            byte secondByte = (byte)(((i * 2 + 1) * 7 + 3) & 0xFF);
            W((ushort)((firstByte << 8) | secondByte));
        }

        At(366); WLong("run2");                   // pointer to sub_0001018E (target 370)
        At(370); W(0x7607);                       // moveq #7,d3
        At(372); W(0x5243);                       // addq.w #1,d3
        At(374); W(0x4E75);                       // rts
        At(376);

        uint execStart = Base + PrgFile.HeaderLength;
        uint AddressOf(int textOffset) => unchecked(execStart + (uint)textOffset);

        var textBytes = new byte[TextSize];
        for (int i = 0; i < words.Count; i++)
        {
            textBytes[i * 2] = (byte)(words[i] >> 8);
            textBytes[i * 2 + 1] = (byte)(words[i] & 0xFF);
        }

        uint dataAddress = AddressOf(TextSize);
        var producedFixups = new List<int>();
        foreach ((int wordIndex, string target) in fixups)
        {
            uint targetAddress = target switch
            {
                "data" => dataAddress,
                "entry" => AddressOf(0),
                "leaf" => AddressOf(112),
                "run2" => AddressOf(370),
                _ => throw new InvalidOperationException("unknown fixture target")
            };
            uint stored = unchecked(targetAddress - execStart);
            int at = wordIndex * 2;
            textBytes[at] = (byte)(stored >> 24);
            textBytes[at + 1] = (byte)(stored >> 16);
            textBytes[at + 2] = (byte)(stored >> 8);
            textBytes[at + 3] = (byte)stored;
            producedFixups.Add(at);
        }

        // The DATA pointer at data offset 4 is the fifth fixup (text offset tsize + 4 = 380).
        producedFixups.Add(TextSize + 4);

        if (!producedFixups.SequenceEqual(ExpectedFixups))
        {
            throw new InvalidOperationException($"fixture fixups {string.Join(",", producedFixups)} != expected");
        }

        // DATA: FFFF ABCD, a relocated pointer to the leaf, eight raw bytes, a plain constant.
        var data = new List<byte>();
        data.AddRange([0xFF, 0xFF, 0xAB, 0xCD]);
        data.AddRange([0x00, 0x00, 0x00, 0x70]); // 0x0001008C - textBase
        data.AddRange([0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88]);
        data.AddRange([0xDE, 0xAD, 0xBE, 0xEF]);
        if (data.Count != DataSize)
        {
            throw new InvalidOperationException("fixture data size");
        }

        // Two DRI symbols (8-byte name, type word, value long).
        var symbols = new List<byte>();
        symbols.AddRange(Encoding.ASCII.GetBytes("entry\0\0\0"));
        symbols.AddRange([0x02, 0x00, 0x00, 0x00, 0x00, 0x1C]);
        symbols.AddRange(Encoding.ASCII.GetBytes("leaf\0\0\0\0"));
        symbols.AddRange([0x02, 0x00, 0x00, 0x00, 0x00, 0x8C]);
        if (symbols.Count != SymbolSize)
        {
            throw new InvalidOperationException("fixture symbols size");
        }

        var prg = new List<byte>();
        prg.AddRange(Header(TextSize, DataSize, 0x0100, SymbolSize, 0, 0, 0));
        prg.AddRange(textBytes);
        prg.AddRange(data);
        prg.AddRange(symbols);
        prg.AddRange(ExpectedRelocationStream);
        return (prg.ToArray(), textBytes, data.ToArray());
    }

    static byte[] Header(int tsize, int dsize, int bsize, int ssize, uint reserved, uint flags, int absFlag)
    {
        byte[] header = new byte[28];
        WriteU16(header, 0, 0x601A);
        WriteU32(header, 2, (uint)tsize);
        WriteU32(header, 6, (uint)dsize);
        WriteU32(header, 10, (uint)bsize);
        WriteU32(header, 14, (uint)ssize);
        WriteU32(header, 18, reserved);
        WriteU32(header, 22, flags);
        WriteU16(header, 26, (ushort)absFlag);
        return header;
    }

    static void WriteU16(byte[] buffer, int at, ushort value)
    {
        buffer[at] = (byte)(value >> 8);
        buffer[at + 1] = (byte)value;
    }

    static void WriteU32(byte[] buffer, int at, uint value)
    {
        buffer[at] = (byte)(value >> 24);
        buffer[at + 1] = (byte)(value >> 16);
        buffer[at + 2] = (byte)(value >> 8);
        buffer[at + 3] = (byte)value;
    }

    static void FixtureSection(byte[] prg, byte[] text, byte[] data)
    {
        Console.WriteLine("0. fixture — the literal PRG: header, slices, fixups, the 1-byte relocation skip");
        PrgFile parsed = PrgFile.Parse(prg);
        Check(parsed.Verdict == PrgVerdict.Prg && parsed.Header is not null,
            "the fixture parses as a GEMDOS program ($601A)");
        Check(parsed.Header is { Tsize: TextSize, Dsize: DataSize, Bsize: 0x0100, Ssize: SymbolSize, Flags: 0, AbsFlag: 0 },
            "header fields read back: tsize 376, dsize 20, bsize 256, ssize 28, flags 0, absflag 0");
        Check(parsed.Text.SequenceEqual(text) && parsed.Data.SequenceEqual(data) && parsed.Symbols.Length == 2,
            "TEXT and DATA slices match the literal bytes and the two DRI symbols parse");
        Check(parsed.Fixups.Select(value => (int)value).SequenceEqual(ExpectedFixups),
            "the five fixup offsets are the literal ones (no fixup invented after the 1-byte skip)",
            $"fixups {string.Join(",", parsed.Fixups)}");
    }

    // =========================================================================================
    // 5. the totality sweep: all 65 536 first words
    // =========================================================================================

    static void SweepSection()
    {
        Console.WriteLine("5. sweep — every first word the decoder names: statement text -> parse -> same words");

        const uint Address = 0x0001_0000;
        byte[] buffer = new byte[24];
        int illegal = 0, swept = 0, identical = 0, refused = 0, nullRead = 0, wrong = 0;
        var samples = new List<string>();

        for (int opcode = 0; opcode <= 0xFFFF; opcode++)
        {
            M68000.Decode.TryDecode((ushort)opcode, out M68000.Decoded decoded);
            if (decoded.Family == M68000.Family.Illegal)
            {
                illegal++;
                continue;
            }

            swept++;
            Array.Clear(buffer);
            buffer[0] = (byte)(opcode >> 8);
            buffer[1] = (byte)opcode;
            Instruction? instruction = InstructionReader.Read(buffer, Address, Address);
            if (instruction is null || instruction.Words.Length == 0)
            {
                nullRead++;
                if (samples.Count < 12)
                {
                    samples.Add($"{opcode:X4} ({decoded.Family}): the reader returned nothing");
                }

                continue;
            }

            string text;
            try
            {
                text = Decompiler.RenderStatement(instruction).Text;
            }
            catch (ReverseCException exception)
            {
                refused++;
                if (samples.Count < 12)
                {
                    samples.Add($"{opcode:X4} ({decoded.Family}): {exception.Message}");
                }

                continue;
            }

            var labels = new Dictionary<string, uint>(StringComparer.Ordinal);
            foreach (Match match in Regex.Matches(text, @"(?<![A-Za-z0-9_])L_[0-9A-F]{8}(?![A-Za-z0-9_])"))
            {
                labels[match.Value] = Decompiler.AddressFromLabelName(match.Value)!.Value;
            }

            SingleLowerResult result = Lowerer.LowerStatementText(text, Address, labels);
            if (!result.Lowered)
            {
                refused++;
                if (samples.Count < 12)
                {
                    samples.Add($"{opcode:X4} ({decoded.Family}) '{text}': {result.Error}");
                }

                continue;
            }

            if (result.Words.Length == instruction.Words.Length &&
                result.Words.SequenceEqual(instruction.Words))
            {
                identical++;
            }
            else
            {
                wrong++;
                if (samples.Count < 12)
                {
                    samples.Add($"{opcode:X4} ({decoded.Family}) '{text}': expected {Words(instruction.Words)}, got {Words(result.Words)}");
                }
            }
        }

        Console.WriteLine($"         opcodes 65536: swept {swept}, identical {identical}, illegal refused {illegal}," +
                          $" reader-null {nullRead}, spelling-refused {refused}, different words {wrong}");
        foreach (string sample in samples)
        {
            Console.WriteLine($"         {sample}");
        }

        Check(illegal > 0 && illegal + swept == 65536, "the sweep visits every one of the 65 536 first words");
        Check(nullRead == 0, "the reader decodes every non-illegal first word", $"reader-null {nullRead}");
        Check(refused == 0 && wrong == 0 && identical == swept,
            "every decoded first word round-trips: bytes -> statement text -> parse -> the same words",
            $"identical {identical} of {swept}; refused {refused}, different {wrong}");
        Check(LoweringTable.Count == Enum.GetValues<M68000.Family>().Length,
            "the lowering table has one row per decoder family",
            $"rows {LoweringTable.Count}, families {Enum.GetValues<M68000.Family>().Length}");
        bool rowsOrdered = true;
        for (int i = 0; i < LoweringTable.Count; i++)
        {
            if ((int)LoweringTable.Rows[i].Family != i)
            {
                rowsOrdered = false;
            }
        }

        Check(rowsOrdered, "the lowering table is one row per family in the decoder's own enum order");
    }

    static string Words(ImmutableArray<ushort> words) =>
        string.Join(" ", words.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)));

    // =========================================================================================
    // 1-4. the fixture: decompile, round trip, census, retype, mutations, sugars, CLI
    // =========================================================================================

    static void DecompileSection(byte[] prg, byte[] text, byte[] data)
    {
        Console.WriteLine("1. decompile — the fixture to C, then compile back to the same bytes");
        DecompiledProject decompiled = Decompiler.Decompile(prg, Base);
        Manifest manifest = decompiled.Manifest;

        Check(manifest.Relocations.Select(value => (int)value).SequenceEqual(ExpectedFixups) &&
              manifest.OriginalText.SequenceEqual(text) && manifest.OriginalData.SequenceEqual(data) &&
              manifest.LoadBase == Base && manifest.Entry == Base + 28,
            "the manifest carries base, entry, the header fields, the fixup set and the original segments");

        string statements = decompiled.Statements;
        string declarations = decompiled.Declarations;

        bool noPlaceholder = !statements.Contains("???", StringComparison.Ordinal) &&
                             !statements.Contains("dc.w", StringComparison.Ordinal) &&
                             !statements.Contains("<label>", StringComparison.Ordinal) &&
                             !declarations.Contains("???", StringComparison.Ordinal);
        int statementLines = statements.Split('\n').Count(line => line.Contains("  // 0x", StringComparison.Ordinal));
        Census census = decompiled.Census;
        Check(noPlaceholder, "no statement is a placeholder (no '???', no 'dc.w', no '<label>')");
        Check(statementLines == census.Instructions && census.Instructions > 40,
            "one statement per decoded instruction: nothing dropped, nothing added",
            $"statement lines {statementLines}, census instructions {census.Instructions}");

        // The operator forms the decompiler must choose where their lowering is the exact bytes.
        (string fragment, string why)[] expected =
        [
            ("d0l = 5;", "moveq #5,d0 -> operator (moveq)"),
            ("d0l = d1l;", "move.l d1,d0 -> operator"),
            ("*(u16*)(a0 + 4) = d0w;", "move.w d0,4(a0) -> operator"),
            ("d1w = *(u16*)(a0++);", "move.w (a0)+,d1 -> operator"),
            ("d2w = *(u16*)(--a1);", "move.w -(a1),d2 -> operator"),
            ("d0w += d1w;", "add.w d1,d0 -> operator"),
            ("sp += 8;", "addq.l #8,sp -> operator"),
            ("d0w += 0x0100;", "addi.w #$100,d0 -> operator (constant outside 1..8 lowers to addi)"),
            ("d0w += 4;", "addq.w #4,d0 -> operator"),
            ("d0w &= 0x0F;", "andi.w #$F,d0 -> operator"),
            ("d0l <<= 3;", "lsl.l #3,d0 -> operator"),
            ("d0l <<= d1l;", "lsl.l d1,d0 -> operator"),
            ("d1l ^= d0l;", "eor.l d0,d1 -> operator"),
            ("cmp_w(d0w, d1w);", "cmp.w d0,d1 -> intrinsic"),
            ("tst_w(*(u16*)a0);", "tst.w (a0) -> intrinsic"),
            ("lea(d_00010194, a0);", "lea abs.l(data),a0 -> intrinsic naming the placed data"),
            ("pea(a1 + 4);", "pea 4(a1) -> intrinsic"),
            ("lea(a1 + 4, a2);", "lea 4(a1),a2 -> intrinsic"),
            ("d0w++;", "addq.w #1,d0 -> operator"),
            ("d0w--;", "subq.w #1,d0 -> operator"),
            ("a0 += d1l;", "adda.l d1,a0 -> operator"),
            ("a1 = *(u32*)a0;", "movea.l (a0),a1 -> operator"),
            ("*(u16*)a0 = a1;", "move.w a1,(a0) -> operator"),
            ("d0l = 0x12345678;", "move.l #$12345678,d0 -> operator"),
            ("d0l = 0x0001001C;", "move.l #entry,d0 -> operator, the relocation derived from the value"),
            ("*(u8*)abs_l(0xFFFF8800) = d0b;", "move.b d0,$FFFF8800 -> operator with an explicit abs.l"),
            ("btst(3, d0l);", "btst #3,d0 -> intrinsic"),
            ("btst(d1l, *(u8*)a0);", "btst d1,(a0) -> intrinsic"),
            ("jsr(sub_0001008C);", "jsr abs.l leaf -> intrinsic naming the label"),
            ("bsr_w(sub_0001008C);", "bsr.w leaf -> intrinsic short/long form"),
            ("beq_s(L_00010080);", "beq.s L -> intrinsic short form"),
            ("trap(1);", "trap #1 -> intrinsic"),
            ("dbf(d0w, L_00010080);", "dbra d0,L -> intrinsic"),
            ("*(u16*)(--sp) = 0x3F;", "move.w #$3F,-(sp) -> operator"),
            ("rts();", "rts -> intrinsic"),
            ("swap(d0l);", "swap d0 -> intrinsic"),
            ("exg(d0l, d1l);", "exg d0,d1 -> intrinsic"),
            ("link(a6, -8);", "link a6,#-8 -> intrinsic"),
            ("unlk(a6);", "unlk a6 -> intrinsic"),
            ("mulu_w(*(u16*)a0, d0w);", "mulu.w (a0),d0 -> intrinsic"),
            ("movem_l_from(3, *(u32*)(--sp));", "movem.l d0-d1,-(sp) -> intrinsic with the logical mask"),
            ("movem_l_to(3, *(u32*)(sp++));", "movem.l (sp)+,d0-d1 -> intrinsic with the logical mask"),
            ("seq(d0b);", "seq d0 -> intrinsic"),
            ("tas(*(u8*)a0);", "tas (a0) -> intrinsic"),
            ("neg_w(d0w);", "neg.w d0 -> intrinsic"),
            ("not_b(d0b);", "not.b d0 -> intrinsic"),
            ("clr_l(d0l);", "clr.l d0 -> intrinsic"),
            ("ext_w(d1w);", "ext.w d1 -> intrinsic"),
            ("asl_w(1, d1w);", "asl.w #1,d1 -> intrinsic"),
            ("*(s16*)a0 >>= 1;", "asr.w (a0) -> operator (typed signed cast pins asr)"),
            ("d3l = 7;", "moveq #7,d3 -> operator in the second run")
        ];
        var missing = new List<string>();
        foreach ((string fragment, string why) in expected)
        {
            if (!statements.Contains(fragment, StringComparison.Ordinal))
            {
                missing.Add($"{fragment} ({why})");
            }
        }

        Check(missing.Count == 0, "the sample's statements are the canonical forms: operators where exact, intrinsics else",
            missing.Count == 0 ? string.Empty : string.Join(" | ", missing));

        // ---- the round trip -------------------------------------------------------------------
        RoundTripReport report = RoundTrip.Verify(prg, Base);
        Check(report.Equal, "compile(decompile(bytes)) == bytes: the round-trip verdict is equal",
            report.First is null ? string.Empty : $"{report.First.Segment} at {report.First.Address:X8}: expected {report.First.Expected}, actual {report.First.Actual}");
        Check(report.Segments.Length == 4 && report.Segments.All(segment => segment.Equal),
            "all four segments equal: header fields, TEXT, DATA and the relocation stream",
            string.Join(" ", report.Segments.Select(segment => $"{segment.Segment} {(segment.Equal ? "=" : "!=")} {segment.OriginalLength}/{segment.RebuiltLength}")));
        Check(report.Functions.Length == 2 && report.Functions.All(function => function.Equal),
            "the report is function by function: two placed bodies, both equal",
            string.Join(" ", report.Functions.Select(function => $"{function.Name}@{function.Entry:X8} ({function.Statements} stmts)")));
        CompileResult compiled = report.Compiled!;
        Check(compiled.Prg.SequenceEqual(prg),
            "the rebuilt PRG file is byte-identical to the fixture (header + TEXT + DATA + symbols + relocations)",
            $"rebuilt {compiled.Prg.Length} bytes, fixture {prg.Length} bytes");
        Check(compiled.RelocationStream.SequenceEqual(ExpectedRelocationStream) &&
              (compiled.RelocationStream.Contains((byte)1)),
            "the derived relocation stream carries the 1-byte skip and equals the literal stream",
            $"stream {Convert.ToHexString(compiled.RelocationStream)}");

        // ---- the census ------------------------------------------------------------------------
        Console.WriteLine($"         census: {census.Instructions} instructions — tier 1: {census.Tier1}, tier 2: {census.Tier2}, tier 3: {census.Tier3}; families {census.Families.Length}");
        foreach (FamilyCensus family in census.Families)
        {
            Console.WriteLine($"         {family.Family,-10} total {family.Total,2}  tier1 {family.Tier1,2}  tier2 {family.Tier2,2}");
        }

        bool censusComplete = census.Tier1 > 0 && census.Tier2 > 0 && census.Tier3 == 0 &&
                              census.Tier1 + census.Tier2 + census.Tier3 == census.Instructions &&
                              census.Families.Sum(family => family.Total) == census.Instructions &&
                              census.Families.Sum(family => family.Tier1) == census.Tier1 &&
                              census.Families.Sum(family => family.Tier2) == census.Tier2;
        Check(censusComplete, "the tier census sums to the instruction count (tier 1 and tier 2 both present, tier 3 zero from the decompiler)");
        bool everyFamilyCovered = census.Families.All(family =>
            family.Tier1 + family.Tier2 == family.Total &&
            LoweringTable.Row(family.Family) is { Tier: not LoweringTier.Refused });
        Check(everyFamilyCovered, "every instruction family of the sample is covered by an operator form or an intrinsic (a table row each)");
        Check(LoweringTable.Row(M68000.Family.Bsr)!.Tier == LoweringTier.Intrinsic &&
              LoweringTable.Row(M68000.Family.Bcc)!.Tier == LoweringTier.Sugar &&
              LoweringTable.Row(M68000.Family.Bra)!.Tier == LoweringTier.Sugar &&
              LoweringTable.Row(M68000.Family.Illegal)!.Tier == LoweringTier.Refused,
            "the table's tier column: Bcc and Bra are sugar families, Illegal is refused");

        // ---- 2. rename / retype / comments -------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("2. renames and types — the same bytes after the declarations are rewritten");
        string renamedStatements = statements
            .Replace("sub_0001001C", "entry_point", StringComparison.Ordinal)
            .Replace("sub_0001008C", "read_loop", StringComparison.Ordinal)
            .Replace("L_00010080", "loop_top", StringComparison.Ordinal)
            .Replace("d_00010194", "payload", StringComparison.Ordinal);
        string renamedDeclarations = Regex.Replace(declarations,
            @"u8 d_00010194\[4\] @ 0x00010194 = \{[^}]*\};\s*u32 d_00010198 @ 0x00010198 = 0x[0-9A-F]+;\s*u8 d_0001019C\[12\] @ 0x0001019C = \{[^}]*\};",
            "struct Payload {\n  u16 magic;\n  u16 tag;\n  u32 next;\n  u8 raw[8];\n  u32 tail;\n};\n" +
            "struct Payload payload @ 0x00010194 = { 0xFFFF, 0xABCD, read_loop, { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88 }, 0xDEADBEEF };\n",
            RegexOptions.Singleline);
        renamedDeclarations = renamedDeclarations
            .Replace("d_000100B2", "blob_bytes", StringComparison.Ordinal)
            .Replace("d_0001018A", "run2_pointer", StringComparison.Ordinal);
        string commentedStatements = renamedStatements.Replace("// 0x00010028  add.w d1,d0", "// 0x00010028  add.w d1,d0  // the accumulator step");
        string commentedDeclarations = "/* retyped: the DATA segment's payload as a packed struct with a pointer field */\n" + renamedDeclarations;

        Check(renamedStatements != statements && commentedDeclarations != declarations &&
              commentedDeclarations.Contains("struct Payload payload @ 0x00010194", StringComparison.Ordinal),
            "the rewrite landed: functions, labels, data names and a packed struct replace the address names");
        var renamed = new ProjectDocument(manifest, commentedDeclarations, commentedStatements, null);
        RoundTripReport renamedReport = RoundTrip.Verify(renamed);
        string renamedDetail = string.Empty;
        if (renamedReport.CompileError is { } renameError)
        {
            renamedDetail = renameError.Locate();
        }
        else if (renamedReport.First is { } renameFirst)
        {
            renamedDetail = $"{renameFirst.Segment} at 0x{renameFirst.Address:X8} line {renameFirst.Line}: expected {renameFirst.Expected}, actual {renameFirst.Actual}";
        }

        Check(renamedReport.Equal && renamedReport.Compiled is not null && renamedReport.Compiled.Prg.SequenceEqual(prg),
            "a renamed, retyped (struct fields, pointer field, array field) and commented project recompiles to the same bytes",
            renamedDetail);

        // ---- 3. deliberate mutations ---------------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("3. mutations — the gate names the first mismatch and the compiler names its refusals");
        string[] statementLinesArray = statements.Split('\n');
        int addLine = Array.FindIndex(statementLinesArray, line => line.Contains("d0w += d1w;", StringComparison.Ordinal)) + 1;
        string wrongStatements = ReplaceFirst(statements, "d0w += d1w;", "d0w += d2w;");
        RoundTripReport wrongReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, wrongStatements, null));
        MismatchInfo? wrongFirst = wrongReport.First;
        Check(!wrongReport.Equal && wrongReport.Compiled is not null && wrongReport.Compiled.Ok,
            "a wrong statement is a compilable project whose round trip differs");
        Check(wrongFirst is { Segment: "text", Function: "sub_0001001C", Expected: "D041", Actual: "D042", Line: var wrongLine } &&
              wrongFirst.Address == Base + 28 + 12 && wrongLine == addLine,
            "the report names the statement: address 0x00010028, its source line, expected D041, actual D042",
            wrongFirst is null ? "no mismatch reported"
                : $"{wrongFirst.Segment} at {wrongFirst.Address?.ToString("X8")} line {wrongFirst.Line} ({wrongFirst.Function}) '{wrongFirst.Statement}': expected {wrongFirst.Expected}, actual {wrongFirst.Actual}");

        string wrongDataDeclarations = ReplaceFirst(declarations, "0xDE, 0xAD, 0xBE, 0xEF,", "0xDE, 0xAD, 0xBE, 0xEE,");
        RoundTripReport wrongDataReport = RoundTrip.Verify(new ProjectDocument(manifest, wrongDataDeclarations, statements, null));
        MismatchInfo? dataFirst = wrongDataReport.First;
        Check(!wrongDataReport.Equal && dataFirst is { Segment: "data" } &&
              dataFirst.Address == Base + 28 + TextSize + 19 && dataFirst.Expected == "BEEF" && dataFirst.Actual == "BEEE",
            "a wrong data byte is reported in DATA at its address with the expected and actual words",
            dataFirst is null ? "no mismatch reported"
                : $"{dataFirst.Segment} at {dataFirst.Address?.ToString("X8")} line {dataFirst.Line} '{dataFirst.Statement}': expected {dataFirst.Expected}, actual {dataFirst.Actual}");

        string typeErrorStatements = ReplaceFirst(statements, "d0w += d1w;", "d0w += d1l;");
        RoundTripReport typeErrorReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, typeErrorStatements, null));
        Check(!typeErrorReport.Equal && typeErrorReport.CompileError is { File: Parser.StatementsFile, Line: var typeLine } typeError &&
              typeLine == addLine && typeError.Message.Contains("d1l", StringComparison.Ordinal),
            "a type/size contradiction is a named compile error at its statement's line",
            typeErrorReport.CompileError?.Locate() ?? "no compile error");

        string unknownStatements = ReplaceFirst(statements, "d0w += d1w;", "frobnicate(d0l);");
        RoundTripReport unknownReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, unknownStatements, null));
        Check(!unknownReport.Equal && unknownReport.CompileError is { Line: var unknownLine } unknown &&
              unknownLine == addLine && unknown.Message.Contains("unknown intrinsic 'frobnicate'", StringComparison.Ordinal),
            "an unknown intrinsic is a named compile error at its line",
            unknownReport.CompileError?.Locate() ?? "no compile error");

        string syntaxStatements = ReplaceFirst(statements, "d0w += d1w;", "d0w += ;");
        RoundTripReport syntaxReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, syntaxStatements, null));
        Check(!syntaxReport.Equal && syntaxReport.CompileError is { Kind: "parse", Line: var syntaxLine } &&
              syntaxLine == addLine,
            "a parse error names the file and line",
            syntaxReport.CompileError?.Locate() ?? "no compile error");

        // ---- 6. the sugars ----------------------------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("6. sugars — tier 3 lowers to its fixed word-form patterns");
        SugarSection();

        // ---- 7. the CLI --------------------------------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("7. CLI — decompile and compile --verify: the envelope, stability, no host path");
        CliSection(prg);
    }

    static string ReplaceFirst(string text, string search, string replacement)
    {
        int at = text.IndexOf(search, StringComparison.Ordinal);
        if (at < 0)
        {
            throw new InvalidOperationException($"'{search}' not found in the text");
        }

        return text[..at] + replacement + text[(at + search.Length)..];
    }

    // =========================================================================================
    // 6. tier-3 sugars
    // =========================================================================================

    static void SugarSection()
    {
        string statements =
            "void sugar1(void) @ 0x0001001C {\n" +
            "  if (eq) goto done;\n" +
            "  d0l = 1;\n" +
            "  while (ne) { d0l = 2; }\n" +
            "  do { d0w++; } while (cs);\n" +
            "done:\n" +
            "  rts();\n" +
            "}\n" +
            "void sugar2(void) @ 0x00010034 {\n" +
            "  if (ne) { d0l = 1; } else { d0l = 2; }\n" +
            "  for (d1l = 0; ne; d1l++) { d0l += d1l; }\n" +
            "  goto finish;\n" +
            "finish:\n" +
            "  rts();\n" +
            "}\n";

        ushort[] expected =
        [
            0x6700, 0x0014, 0x7001, 0x6700, 0x0008, 0x7002, 0x6000, 0xFFF8, 0x5240, 0x6500, 0xFFFC, 0x4E75,
            0x6700, 0x0008, 0x7001, 0x6000, 0x0004, 0x7002, 0x7200, 0x6700, 0x000A, 0xD081, 0x5281, 0x6000, 0xFFF6, 0x6000, 0x0002, 0x4E75
        ];
        byte[] original = new byte[expected.Length * 2];
        for (int i = 0; i < expected.Length; i++)
        {
            original[i * 2] = (byte)(expected[i] >> 8);
            original[i * 2 + 1] = (byte)expected[i];
        }

        var manifest = new Manifest(Base, Base + 28, original.Length, 0, 0, 0, 0, 0, 0, ImmutableArray<uint>.Empty,
            Header(original.Length, 0, 0, 0, 0, 0, 0), original, [], [], [0, 0, 0, 0]);
        CompileResult compiled = Compiler.Compile(new ProjectDocument(manifest, string.Empty, statements, null));
        Check(compiled.Ok, "the sugar sample compiles", compiled.Error?.Locate() ?? string.Empty);
        if (compiled.Ok)
        {
            ushort[] actual = compiled.Text.Chunk(2).Select(pair => (ushort)((pair[0] << 8) | pair[1])).ToArray();
            Check(actual.SequenceEqual(expected),
                "if/else, while, do/while, for and goto lower to the fixed word-form patterns (bcc.w/bra.w, 4 bytes each)",
                $"expected {string.Join(" ", expected.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}; got {string.Join(" ", actual.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}");
        }
    }

    // =========================================================================================
    // 7. the CLI verbs
    // =========================================================================================

    static void CliSection(byte[] prg)
    {
        string directory = Path.Combine(Path.GetTempPath(), "reversec-429-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        string fixturePath = Path.Combine(directory, "fixture.prg");
        File.WriteAllBytes(fixturePath, prg);

        string first = RunCli($"decompile {fixturePath} --base 0x00010000", out int firstExit);
        string second = RunCli($"decompile {fixturePath} --base 0x00010000", out int secondExit);
        Check(firstExit == 0 && secondExit == 0 && first == second,
            "CLI decompile: exit 0 and the payload is byte-stable across two runs");
        Check(!first.Contains(directory, StringComparison.Ordinal) && !first.Contains("/tmp", StringComparison.Ordinal) &&
              !first.Contains("/opt/", StringComparison.Ordinal),
            "CLI decompile payload: no absolute host path");
        using (JsonDocument document = JsonDocument.Parse(first))
        {
            JsonElement root = document.RootElement;
            bool envelope = root.GetProperty("ok").GetBoolean() && root.GetProperty("verb").GetString() == "decompile";
            bool parts = root.TryGetProperty("manifest", out _) && root.TryGetProperty("declarations", out _) &&
                         root.TryGetProperty("statements", out _) && root.TryGetProperty("census", out _);
            Check(envelope && parts, "CLI decompile envelope: ok, verb, manifest, declarations, statements, census");
        }

        string projectPath = Path.Combine(directory, "project.json");
        File.WriteAllText(projectPath, first + "\n");
        string compile1 = RunCli($"compile --verify {projectPath}", out int compileExit1);
        string compile2 = RunCli($"compile --verify {projectPath}", out int compileExit2);
        Check(compileExit1 == 0 && compileExit2 == 0 && compile1 == compile2,
            "CLI compile --verify: exit 0 on the decompiled project and byte-stable across two runs");
        using (JsonDocument document = JsonDocument.Parse(compile1))
        {
            JsonElement root = document.RootElement;
            bool ok = root.GetProperty("ok").GetBoolean() && root.GetProperty("equal").GetBoolean() &&
                      root.GetProperty("firstMismatch").ValueKind == JsonValueKind.Null &&
                      root.GetProperty("segments").GetArrayLength() == 4 &&
                      root.GetProperty("functions").GetArrayLength() == 2;
            bool hashes = root.GetProperty("rebuilt").GetProperty("prgSha256").GetString()!.Length == 64;
            Check(ok && hashes, "CLI compile --verify envelope: ok, equal, four segments equal, the rebuilt hashes");
        }

        Check(!compile1.Contains(directory, StringComparison.Ordinal) && !compile1.Contains("/tmp", StringComparison.Ordinal),
            "CLI compile --verify payload: no absolute host path");

        string tamperedPath = Path.Combine(directory, "tampered.json");
        string tampered = ReplaceFirst(first, "d0w += d1w;", "d0w += d2w;");
        File.WriteAllText(tamperedPath, tampered + "\n");
        string tamperedOut = RunCli($"compile --verify {tamperedPath}", out int tamperedExit);
        using (JsonDocument document = JsonDocument.Parse(tamperedOut))
        {
            JsonElement root = document.RootElement;
            JsonElement mismatch = root.GetProperty("firstMismatch");
            bool verdict = tamperedExit == 1 && !root.GetProperty("ok").GetBoolean() && !root.GetProperty("equal").GetBoolean() &&
                           mismatch.GetProperty("address").GetString() == "0x00010028" &&
                           mismatch.GetProperty("expected").GetString() == "D041" &&
                           mismatch.GetProperty("actual").GetString() == "D042";
            Check(verdict, "CLI compile --verify on a wrong statement: exit 1, ok false, the first mismatch at 0x00010028",
                root.GetProperty("error").GetString() ?? string.Empty);
        }

        string noVerify = RunCli($"compile {projectPath}", out int noVerifyExit);
        using (JsonDocument document = JsonDocument.Parse(noVerify))
        {
            JsonElement root = document.RootElement;
            Check(noVerifyExit == 1 && !root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("error").GetString()!.Contains("--verify", StringComparison.Ordinal),
                "CLI compile without --verify is refused with the envelope error and exit 1");
        }

        // --out on decompile writes the payload file and prints the small envelope.
        string outPath = Path.Combine(directory, "out-project.json");
        string outRun = RunCli($"decompile {fixturePath} --base 0x00010000 --out {outPath}", out int outExit);
        using (JsonDocument document = JsonDocument.Parse(outRun))
        {
            JsonElement root = document.RootElement;
            bool envelope = outExit == 0 && root.GetProperty("ok").GetBoolean() && root.GetProperty("outBytes").GetInt32() > 1000;
            Check(envelope && File.Exists(outPath) && File.ReadAllText(outPath).TrimEnd('\n') == first,
                "CLI decompile --out: the payload file equals the stdout payload and the envelope is the small one");
        }

        // ---- init: the decompiled project's shape (§7.3) and verify over the directory -------------
        string projectDir = Path.Combine(directory, "project");
        string init = RunCli($"init {projectDir} --prg {fixturePath} --base 0x00010000", out int initExit);
        bool shape = File.Exists(Path.Combine(projectDir, "decl", "machine.h")) &&
                     File.Exists(Path.Combine(projectDir, "decl", "declarations.c")) &&
                     File.Exists(Path.Combine(projectDir, "src", "statements.c")) &&
                     File.Exists(Path.Combine(projectDir, "project.json")) &&
                     File.Exists(Path.Combine(projectDir, "verify")) &&
                     File.Exists(Path.Combine(projectDir, "skills", "the-st-disk-analysis", "SKILL.md")) &&
                     File.Exists(Path.Combine(projectDir, "skills", "the-st-disk-analysis", "references", "pitfalls.md")) &&
                     Directory.Exists(Path.Combine(projectDir, "assets")) &&
                     Directory.Exists(Path.Combine(projectDir, "analysis")) &&
                     Directory.Exists(Path.Combine(projectDir, "disks"));
        using (JsonDocument document = JsonDocument.Parse(init))
        {
            JsonElement root = document.RootElement;
            Check(initExit == 0 && root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("verify").GetProperty("equal").GetBoolean() && shape,
                "CLI init: the decompiled project's shape (disks, decl, src, assets, analysis, skills, project.json, verify) and verify equal",
                root.GetProperty("verify").GetRawText());
            Check(!init.Contains(projectDir, StringComparison.Ordinal) && !init.Contains("/tmp", StringComparison.Ordinal),
                "CLI init payload: no absolute host path");
        }

        string dirVerify = RunCli($"compile --verify {projectDir}", out int dirVerifyExit);
        using (JsonDocument document = JsonDocument.Parse(dirVerify))
        {
            Check(dirVerifyExit == 0 && document.RootElement.GetProperty("equal").GetBoolean(),
                "CLI compile --verify over the init directory reads decl/declarations.c and src/statements.c and equals",
                document.RootElement.GetProperty("equal").ToString());
        }

        string initAgain = RunCli($"init {projectDir} --prg {fixturePath} --base 0x00010000", out int initAgainExit);
        Check(initAgainExit == 1 && initAgain.Contains("already holds a project", StringComparison.Ordinal),
            "CLI init refuses a directory that already holds a project",
            initAgain);

        // ---- session: the store's shape, the evidence lint (design §5.6) and the merge -------------
        string diskPath = Path.Combine(directory, "disk.st");
        File.WriteAllBytes(diskPath, new byte[80 * 2 * 9 * 512]);
        string store = Path.Combine(directory, "store");
        string shown = RunCli($"session {diskPath} --store {store}", out int shownExit);
        string imageId;
        using (JsonDocument document = JsonDocument.Parse(shown))
        {
            JsonElement root = document.RootElement;
            imageId = root.GetProperty("image").GetProperty("id").GetString() ?? "";
            Check(shownExit == 0 && root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("action").GetString() == "show" &&
                  !root.GetProperty("present").GetBoolean() && imageId.Length == 16,
                "CLI session show: an empty store answers present false and the image's content id (16 hex digits)",
                imageId);
        }

        string analyses = Path.Combine(store, "analyses");
        Directory.CreateDirectory(analyses);
        string documentPath = Path.Combine(analyses, imageId + ".json");
        File.WriteAllText(documentPath,
            "{\"schema\":\"the-st/analysis/1\",\"image\":{\"id\":\"" + imageId + "\",\"sha256\":\"x\",\"format\":\"st\"}," +
            "\"names\":[{\"address\":\"00010000\",\"name\":\"entry_fn\",\"kind\":\"function\",\"evidence\":\"called from base page at 0x00010000\"}," +
            "{\"address\":\"00010040\",\"name\":\"mystery\",\"kind\":\"data\",\"evidence\":\"\"}]," +
            "\"comments\":[],\"labels\":[],\"findings\":[],\"notes\":[],\"phases\":[]}\n");
        string lintFlagged = RunCli($"session {diskPath} --store {store} --lint", out int lintFlaggedExit);
        using (JsonDocument document = JsonDocument.Parse(lintFlagged))
        {
            JsonElement root = document.RootElement;
            JsonElement flagged = root.GetProperty("flagged");
            Check(lintFlaggedExit == 1 && !root.GetProperty("clean").GetBoolean() &&
                  root.GetProperty("names").GetInt32() == 2 && root.GetProperty("accepted").GetInt32() == 1 &&
                  flagged.GetArrayLength() == 1 && flagged[0].GetProperty("name").GetString() == "mystery" &&
                  flagged[0].GetProperty("reason").GetString()!.Contains("no evidence", StringComparison.Ordinal),
                "CLI session --lint: a name with no evidence is flagged by name with its reason and exits 1",
                flagged[0].ToString());
        }

        File.WriteAllText(documentPath,
            "{\"schema\":\"the-st/analysis/1\",\"image\":{\"id\":\"" + imageId + "\",\"sha256\":\"x\",\"format\":\"st\"}," +
            "\"names\":[{\"address\":\"00010000\",\"name\":\"entry_fn\",\"kind\":\"function\",\"evidence\":\"called from base page at 0x00010000\"}]," +
            "\"comments\":[],\"labels\":[],\"findings\":[],\"notes\":[],\"phases\":[]}\n");
        string lintClean = RunCli($"session {diskPath} --store {store} --lint", out int lintCleanExit);
        Check(lintCleanExit == 0 && lintClean.Contains("\"clean\":true", StringComparison.Ordinal),
            "CLI session --lint: the evidence-bearing name is accepted and the lint exits 0",
            lintClean);

        string otherPath = Path.Combine(directory, "other.json");
        File.WriteAllText(otherPath,
            "{\"schema\":\"the-st/analysis/1\",\"image\":{\"id\":\"" + imageId + "\",\"sha256\":\"x\",\"format\":\"st\"}," +
            "\"names\":[{\"address\":\"00010008\",\"name\":\"loop_head\",\"kind\":\"label\",\"evidence\":\"branch target of 0x00010000\"}," +
            "{\"address\":\"00010000\",\"name\":\"other_name\",\"kind\":\"function\",\"evidence\":\"proposed elsewhere\"}]," +
            "\"comments\":[],\"labels\":[],\"findings\":[],\"notes\":[],\"phases\":[]}\n");
        string merged = RunCli($"session {diskPath} --store {store} --merge {otherPath}", out int mergeExit);
        using (JsonDocument document = JsonDocument.Parse(merged))
        {
            JsonElement root = document.RootElement;
            Check(mergeExit == 0 && root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("added").GetInt32() == 1 && root.GetProperty("conflicts").GetInt32() == 1 &&
                  root.GetProperty("names").GetInt32() == 2 &&
                  root.GetProperty("conflicting")[0].GetProperty("existing").GetString() == "entry_fn" &&
                  root.GetProperty("conflicting")[0].GetProperty("proposed").GetString() == "other_name",
                "CLI session --merge: a new name is added, a same-address different name is a conflict, the existing name kept",
                merged);
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // a leftover temp directory is harmless
        }
    }

    static string RunCli(string arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), writer);
        return writer.ToString().TrimEnd('\n');
    }
}
