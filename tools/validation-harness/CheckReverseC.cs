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
//   7. CLI decompile / compile --verify: stable across two runs, envelope, no absolute host path;
//   8. the real-world shapes the sweep found (#460): a block-start trap #14 reads the next word as
//      an instruction, packed-Pea call shapes, a misaligned relocated pointer, a numeric-target
//      branch overlapping a statement, a data seed's branch chain, a relocation slot, an absflag
//      PRG and both falsifications of the relocation value-range rule.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Analysis.Session;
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
        CatalogueSugarsSection();
        Console.WriteLine();
        RealWorldShapesSection();
        Console.WriteLine();
        RomSection();
        Console.WriteLine();
        PackedPeaSugarsSection();

        Console.WriteLine();
        ReverseCV2Section();

        Console.WriteLine();
        SpRelativeSection();

        Console.WriteLine();
        SysvarNamesSection();

        Console.WriteLine();
        RegisterAliasSection();

        Console.WriteLine();
        ContractionSection();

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
        DecompiledProject decompiled = Decompiler.Decompile(prg, Base, emitSugars: false);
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

        // The v2 operator forms the decompiler must choose where their lowering is the exact bytes.
        (string fragment, string why)[] expected =
        [
            ("d0 = 5;", "moveq #5,d0 -> v2 operator (moveq on a bare register)"),
            ("d0 = d1l;", "move.l d1,d0 -> v2 operator (bare destination)"),
            ("*(u16*)(a0 + 4) = d0;", "move.w d0,4(a0) -> v2 operator (bare source)"),
            ("d1 = *(u16*)(a0++);", "move.w (a0)+,d1 -> v2 operator (cast deref carries the width)"),
            ("d2 = *(u16*)(--a1);", "move.w -(a1),d2 -> v2 operator"),
            ("d0 += d1w;", "add.w d1,d0 -> v2 operator"),
            ("sp += 8;", "addq.l #8,sp -> operator"),
            ("d0w += 0x0100;", "addi.w #$100,d0 -> operator (constant outside 1..8 lowers to addi)"),
            ("d0w += 4;", "addq.w #4,d0 -> operator"),
            ("d0w &= 0x0F;", "andi.w #$F,d0 -> operator"),
            ("d0l <<= 3;", "lsl.l #3,d0 -> operator"),
            ("d0l <<= d1l;", "lsl.l d1,d0 -> operator"),
            ("d1 ^= d0l;", "eor.l d0,d1 -> operator"),
            ("sr = d1w == d0w;", "cmp.w d0,d1 -> v2 comparison statement (sr = a op b)"),
            ("sr = test(*(u16*)a0);", "tst.w (a0) -> v2 comparison statement (sr = test(a))"),
            ("lea(d_00010194, a0);", "lea abs.l(data),a0 -> intrinsic naming the placed data view"),
            ("pea(a1 + 4);", "pea 4(a1) -> intrinsic"),
            ("lea(a1 + 4, a2);", "lea 4(a1),a2 -> intrinsic"),
            ("d0w++;", "addq.w #1,d0 -> operator"),
            ("d0w--;", "subq.w #1,d0 -> operator"),
            ("a0 += d1l;", "adda.l d1,a0 -> operator"),
            ("a1 = *(u32*)a0;", "movea.l (a0),a1 -> operator"),
            ("*(u16*)a0 = a1;", "move.w a1,(a0) -> operator"),
            ("d0 = 0x12345678l;", "move.l #$12345678,d0 -> v2 operator with a typed literal"),
            ("d0 = 0x0001001Cl;", "move.l #entry,d0 -> v2 operator, the long sits at an original relocation slot"),
            ("*(u8*)abs_l(0xFFFF8800) = d0;", "move.b d0,$FFFF8800 -> operator with an explicit abs.l"),
            ("btst(3, d0l);", "btst #3,d0 -> intrinsic"),
            ("btst(d1l, *(u8*)a0);", "btst d1,(a0) -> intrinsic"),
            ("jsr(sub_0001008C);", "jsr abs.l leaf -> intrinsic naming the label"),
            ("bsr_w(sub_0001008C);", "bsr.w leaf -> intrinsic short/long form"),
            ("if (sr.eq) goto.s L_00010080;", "beq.s L -> v2 conditional branch statement"),
            ("trap(1);", "trap #1 -> intrinsic"),
            ("dbranch(d0w, sr.f, L_00010080);", "dbra d0,L -> v2 counted-branch statement"),
            ("*(u16*)(--sp) = 0x003Fw;", "move.w #$3F,-(sp) -> v2 operator with a typed literal"),
            ("rts();", "rts -> intrinsic"),
            ("swap(d0l);", "swap d0 -> intrinsic"),
            ("exg(d0l, d1l);", "exg d0,d1 -> intrinsic"),
            ("enter_frame(a6, -8);", "link a6,#-8 -> v2 frame statement"),
            ("leave_frame(a6);", "unlk a6 -> v2 frame statement"),
            ("mulu_w(*(u16*)a0, d0w);", "mulu.w (a0),d0 -> intrinsic"),
            ("movem_l_from(3, *(u32*)(--sp));", "movem.l d0-d1,-(sp) -> intrinsic with the logical mask"),
            ("movem_l_to(3, *(u32*)(sp++));", "movem.l (sp)+,d0-d1 -> intrinsic with the logical mask"),
            ("d0b = sr.eq;", "seq d0 -> v2 set-on-condition statement"),
            ("tas(*(u8*)a0);", "tas (a0) -> intrinsic"),
            ("neg_w(d0w);", "neg.w d0 -> intrinsic"),
            ("not_b(d0b);", "not.b d0 -> intrinsic"),
            ("clr_l(d0l);", "clr.l d0 -> intrinsic"),
            ("ext_w(d1w);", "ext.w d1 -> intrinsic"),
            ("asl_w(1, d1w);", "asl.w #1,d1 -> intrinsic"),
            ("*(s16*)a0 >>= 1;", "asr.w (a0) -> operator (typed signed cast pins asr)"),
            ("d3 = 7;", "moveq #7,d3 -> v2 operator in the second run")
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
        RoundTripReport report = RoundTrip.Verify(prg, Base, emitSugars: false);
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
        Check(censusComplete, "the tier census sums to the instruction count with sugars disabled (emitSugars: false): tier 1 and tier 2 both present, tier 3 zero");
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
            @"u8 d_00010194\[4\] @ 0x00010194;\s*u32 d_00010198 @ 0x00010198 = [0-9A-Za-z_]+;\s*u8 d_0001019C\[12\] @ 0x0001019C;",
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
        int addLine = Array.FindIndex(statementLinesArray, line => line.Contains("d0 += d1w;", StringComparison.Ordinal)) + 1;
        string wrongStatements = ReplaceFirst(statements, "d0 += d1w;", "d0 += d2w;");
        RoundTripReport wrongReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, wrongStatements, null));
        MismatchInfo? wrongFirst = wrongReport.First;
        Check(!wrongReport.Equal && wrongReport.Compiled is not null && wrongReport.Compiled.Ok,
            "a wrong statement is a compilable project whose round trip differs");
        Check(wrongFirst is { Segment: "text", Function: "sub_0001001C", Expected: "D041", Actual: "D042", Line: var wrongLine } &&
              wrongFirst.Address == Base + 28 + 12 && wrongLine == addLine,
            "the report names the statement: address 0x00010028, its source line, expected D041, actual D042",
            wrongFirst is null ? "no mismatch reported"
                : $"{wrongFirst.Segment} at {wrongFirst.Address?.ToString("X8")} line {wrongFirst.Line} ({wrongFirst.Function}) '{wrongFirst.Statement}': expected {wrongFirst.Expected}, actual {wrongFirst.Actual}");

        string wrongDataDeclarations = ReplaceFirst(declarations,
            "u8 d_0001019C[12] @ 0x0001019C;",
            "u8 d_0001019C[12] @ 0x0001019C = { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0xDE, 0xAD, 0xBE, 0xEE };");
        RoundTripReport wrongDataReport = RoundTrip.Verify(new ProjectDocument(manifest, wrongDataDeclarations, statements, null));
        MismatchInfo? dataFirst = wrongDataReport.First;
        Check(!wrongDataReport.Equal && dataFirst is { Segment: "data" } &&
              dataFirst.Address == Base + 28 + TextSize + 19 && dataFirst.Expected == "BEEF" && dataFirst.Actual == "BEEE",
            "a wrong data byte is reported in DATA at its address with the expected and actual words",
            dataFirst is null ? "no mismatch reported"
                : $"{dataFirst.Segment} at {dataFirst.Address?.ToString("X8")} line {dataFirst.Line} '{dataFirst.Statement}': expected {dataFirst.Expected}, actual {dataFirst.Actual}");

        string typeErrorStatements = ReplaceFirst(statements, "d0 += d1w;", "sr = d0w == d1l;");
        RoundTripReport typeErrorReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, typeErrorStatements, null));
        Check(!typeErrorReport.Equal && typeErrorReport.CompileError is { File: Parser.StatementsFile, Line: var typeLine } typeError &&
              typeLine == addLine && typeError.Message.Contains("d1l", StringComparison.Ordinal),
            "a type/size contradiction is a named compile error at its statement's line",
            typeErrorReport.CompileError?.Locate() ?? "no compile error");

        string unknownStatements = ReplaceFirst(statements, "d0 += d1w;", "frobnicate(d0l);");
        RoundTripReport unknownReport = RoundTrip.Verify(new ProjectDocument(manifest, declarations, unknownStatements, null));
        Check(!unknownReport.Equal && unknownReport.CompileError is { Line: var unknownLine } unknown &&
              unknownLine == addLine && unknown.Message.Contains("unknown intrinsic 'frobnicate'", StringComparison.Ordinal),
            "an unknown intrinsic is a named compile error at its line",
            unknownReport.CompileError?.Locate() ?? "no compile error");

        string syntaxStatements = ReplaceFirst(statements, "d0 += d1w;", "d0 += ;");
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
            "void sugar1() @ 0x0001001C {\n" +
            "  if (eq) goto done;\n" +
            "  d0 = 1;\n" +
            "  while (ne) { d0 = 2; }\n" +
            "  do { d0w++; } while (cs);\n" +
            "done:\n" +
            "  rts();\n" +
            "}\n" +
            "void sugar2() @ 0x00010034 {\n" +
            "  if (ne) { d0 = 1; } else { d0 = 2; }\n" +
            "  for (d1 = 0; ne; d1l++) { d0 += d1l; }\n" +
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
    // 8. catalogue sugars — tier 3, keyed by the catalogue rows, one fixed lowering each
    // =========================================================================================

    static void CatalogueSugarsSection()
    {
        Console.WriteLine("8. catalogue sugars — the registry keyed by catalogue rows, the compiler, the decompiler matcher");

        // ---- the registry --------------------------------------------------------------------------
        int osEntries = SugarRegistry.Entries.Count(entry => entry.Class == SugarClass.OsCall);
        int idiomEntries = SugarRegistry.Entries.Count(entry => entry.Class == SugarClass.MachineIdiom);
        int fixedCalls = SugarRegistry.Entries.Count(entry => entry.Class == SugarClass.OsCall && entry.Fixed);
        int refusedCalls = SugarRegistry.Entries.Count(entry => entry.Class == SugarClass.OsCall && !entry.Fixed);
        Check(SugarRegistry.Count == 856 && osEntries == 812 && idiomEntries == 44 && fixedCalls == 740 && refusedCalls == 72,
            "the sugar registry holds 856 entries: 106 pushed-selector rows x 5 stack-adjust variants (530), 42 packed-Pea BIOS/XBIOS forms x 5 (210), 72 refused AES/VDI, and 11 machine idioms x 4 address encodings (44)",
            $"entries {SugarRegistry.Count}, OS calls {osEntries} (fixed {fixedCalls}, refused {refusedCalls}), idioms {idiomEntries}");

        var rowErrors = new List<string>();
        foreach (TrapRow row in TrapTable.Rows)
        {
            string baseName = row.Family.ToLowerInvariant() + "_" + row.Name.ToLowerInvariant();
            bool pushed = row.Trap is 1 or 13 or 14;
            if (!pushed)
            {
                SugarEntry? refused = SugarRegistry.Find(baseName);
                if (refused is null || refused.Class != SugarClass.OsCall || refused.Fixed || refused.Refusal.Length == 0 ||
                    refused.Catalogue.IndexOf(row.Name, StringComparison.Ordinal) < 0)
                {
                    rowErrors.Add(baseName);
                }

                continue;
            }

            ImmutableArray<SugarEntry> variants = SugarRegistry.OsCallVariants(baseName);
            if (variants.Length != 5 || variants.Select(entry => entry.Cleanup).Distinct().Count() != 5)
            {
                rowErrors.Add(baseName);
                continue;
            }

            foreach (SugarEntry variant in variants)
            {
                if (!variant.Fixed || variant.Signature != row.Signature || variant.Trap != row.Trap ||
                    variant.Selector != row.Selector || variant.Args.Length != row.StackArguments.Length ||
                    variant.Catalogue.IndexOf(row.Name, StringComparison.Ordinal) < 0)
                {
                    rowErrors.Add(variant.Name);
                }
            }
        }

        Check(rowErrors.Count == 0,
            "every one of the 174 catalogue trap rows is keyed by the row: the 102 pushed-selector rows carry five stack-adjust variants (default, addaw, addal, addqw, noadj), the 72 AES/VDI rows are refused",
            string.Join(", ", rowErrors.Take(6)));

        Check(TrapTable.Rows.Where(row => row.Trap is 1 or 13 or 14).All(row =>
                row.StackArguments.Length > 0 || row.Arguments.Contains("(no arguments)", StringComparison.Ordinal)) &&
              TrapTable.Rows.Where(row => row.Family is "AES" or "VDI").All(row => row.StackArguments.Length == 0),
            "the catalogue's structured stack arguments come from the Stack helper for the pushed-selector rows; AES/VDI rows stay empty");

        SugarEntry? fread = SugarRegistry.Find("gemdos_fread");
        SugarEntry? freadAddaw = SugarRegistry.Find("gemdos_fread_addaw");
        SugarEntry? freadAddal = SugarRegistry.Find("gemdos_fread_addal");
        SugarEntry? freadAddqw = SugarRegistry.Find("gemdos_fread_addqw");
        SugarEntry? freadNoadj = SugarRegistry.Find("gemdos_fread_noadj");
        Check(fread is { Fixed: true, Trap: 1, Selector: 0x3F, Cleanup: OsCleanupStyle.Default } &&
              freadAddaw is { Fixed: true, Cleanup: OsCleanupStyle.AddaW } &&
              freadAddal is { Fixed: true, Cleanup: OsCleanupStyle.AddaL } &&
              freadAddqw is { Fixed: true, Cleanup: OsCleanupStyle.AddqW } &&
              freadNoadj is { Fixed: true, Cleanup: OsCleanupStyle.NoAdjust } &&
              fread.Args.Length == 3 && fread.Args[0] == new SugarArgument("handle", 2) &&
              fread.Args[1] == new SugarArgument("count", 4) && fread.Args[2] == new SugarArgument("buf", 4) &&
              fread.Signature == "long Fread(short handle, long count, void *buf)" &&
              fread.Catalogue.Contains("TrapTable trap #1 GEMDOS selector 0x3F (Fread)", StringComparison.Ordinal),
            "gemdos_fread and its _addaw/_addal/_addqw/_noadj variants are keyed by the GEMDOS Fread row: signature, and handle.w/count.l/buf.l from the row's structured arguments",
            fread?.Catalogue ?? "missing");

        SugarEntry? aesEntry = SugarRegistry.Find("aes_appl_init");
        Check(aesEntry is { Fixed: false, Refusal: var aesRefusal } &&
              aesRefusal.Contains("AESPB/VDIPB", StringComparison.Ordinal) &&
              aesEntry.Lowering == "none",
            "aes_appl_init is a named refusal: the AES/VDI arguments live in the AESPB/VDIPB block and vary per call",
            aesEntry?.Refusal ?? "missing");

        var idioms = new (string Name, string RowFragment, SugarIdiom Idiom)[]
        {
            ("psg_select", "PSG register select", SugarIdiom.PsgSelect),
            ("psg_write", "PSG data", SugarIdiom.PsgWrite),
            ("palette_set", "Palette registers (16 words)", SugarIdiom.PaletteSet),
            ("palette_add", "Palette registers (16 words)", SugarIdiom.PaletteAdd),
            ("shifter_mode", "Video resolution mode", SugarIdiom.ShifterMode),
            ("shifter_mode_clr", "Video resolution mode", SugarIdiom.ShifterModeClr),
            ("mfp_enable", "MFP IERB", SugarIdiom.MfpEnable),
            ("mfp_enable_bset", "MFP IERB", SugarIdiom.MfpEnableBset),
            ("mfp_ack", "MFP ISRB", SugarIdiom.MfpAck),
            ("mfp_ack_bclr", "MFP ISRB", SugarIdiom.MfpAckBclr),
            ("vector_install", "VBL interrupt vector", SugarIdiom.VectorInstall)
        };
        var idiomErrors = new List<string>();
        foreach ((string name, string rowFragment, SugarIdiom idiom) in idioms)
        {
            var encodings = new (string Suffix, AddressEncoding Encoding)[]
            {
                (string.Empty, AddressEncoding.Word), ("_l", AddressEncoding.Long), ("_l28", AddressEncoding.Long28), ("_l32", AddressEncoding.Long32)
            };
            bool ok = true;
            SugarEntry? first = SugarRegistry.Find(name);
            foreach ((string suffix, AddressEncoding encoding) in encodings)
            {
                SugarEntry? entry = SugarRegistry.Find(name + suffix);
                if (entry is null || entry.Class != SugarClass.MachineIdiom || entry.Idiom != idiom || !entry.Fixed ||
                    entry.Encoding != encoding || first is null || entry.Args.Length != first.Args.Length ||
                    entry.Signature.Length == 0 ||
                    entry.Catalogue.IndexOf(rowFragment, StringComparison.Ordinal) < 0)
                {
                    ok = false;
                }
            }

            if (!ok)
            {
                idiomErrors.Add(name);
            }
        }

        Check(idiomErrors.Count == 0,
            "the eleven machine idioms are keyed by their catalogue rows and each registered in four address encodings: base abs.w, _l 24-bit abs.l ($00FFxxxx), _l28 28-bit abs.l ($0FFFxxxx) and _l32 32-bit abs.l ($FFFFxxxx): psg_select, psg_write, palette_set, palette_add, shifter_mode, shifter_mode_clr, mfp_enable, mfp_enable_bset, mfp_ack, mfp_ack_bclr, vector_install",
            string.Join(", ", idiomErrors));

        // ---- the compiler: each sugar variant lowers to its fixed words (hand-written from the 68000 encoding) ----
        string sugarText =
            "void sugars() @ 0x0001001C {\n" +
            "  gemdos_fread(clr(), 0x100, pea(0x00012000));\n" +
            "  bios_bconin(0x01);\n" +
            "  xbios_scrdmp();\n" +
            "  gemdos_cconws(pea(0x00010200));\n" +
            "  gemdos_fwrite_addaw(0x3E, 0x100, pea(0x00012000));\n" +
            "  gemdos_fread_addal(d0w, 0x100, pea(0x00012000));\n" +
            "  gemdos_fclose_addqw(0x3E);\n" +
            "  xbios_vsync_noadj();\n" +
            "  psg_select(0x0E);\n" +
            "  psg_select_l(0x0E);\n" +
            "  psg_write(0, 0x40);\n" +
            "  psg_write_l(0, 0x40);\n" +
            "  palette_set(0, 0x0777);\n" +
            "  palette_set_l(0, 0x0777);\n" +
            "  palette_add(0, 0x0123);\n" +
            "  palette_add_l(0, 0x0123);\n" +
            "  shifter_mode(2);\n" +
            "  shifter_mode_l(2);\n" +
            "  shifter_mode_clr();\n" +
            "  shifter_mode_clr_l();\n" +
            "  mfp_enable(6);\n" +
            "  mfp_enable_l(6);\n" +
            "  mfp_enable_bset(6);\n" +
            "  mfp_enable_bset_l(6);\n" +
            "  mfp_ack(6);\n" +
            "  mfp_ack_l(6);\n" +
            "  mfp_ack_bclr(6);\n" +
            "  mfp_ack_bclr_l(6);\n" +
            "  vector_install(0x70, 0x00012340);\n" +
            "  vector_install_l(0x70, 0x00012340);\n" +
            "  mfp_ack_bclr_l32(6);\n" +
            "  shifter_mode_clr_l32();\n" +
            "  palette_add_l32(0, 0x0123);\n" +
            "  palette_add_l28(0, 0x0123);\n" +
            "  psg_select_l32(0x0E);\n" +
            "  *(u16*)(--sp) = 0x003Fw;\n" +
            "  trap(1);\n" +
            "  sp += 8;\n" +
            "  *(u8*)0x00FF8800 = 0x12b;\n" +
            "  *(u8*)0x00FFFA09 = 0x42b;\n" +
            "  rts();\n" +
            "}\n";

        ushort[] expectedWords =
        [
            0x4879, 0x0001, 0x2000,                   // gemdos_fread: pea $00012000 (buf)
            0x2F3C, 0x0000, 0x0100,                   // gemdos_fread: move.l #$00000100,-(sp) (count)
            0x4267,                                   // gemdos_fread: clr.w -(sp) (handle 0)
            0x3F3C, 0x003F,                           // gemdos_fread: move.w #$003F,-(sp)
            0x4E41,                                   // gemdos_fread: trap #1
            0x4FEF, 0x000C,                           // gemdos_fread: lea 12(sp),sp
            0x3F3C, 0x0001,                           // bios_bconin: move.w #$0001,-(sp)
            0x3F3C, 0x0002,                           // bios_bconin: move.w #$0002,-(sp)
            0x4E4D,                                   // bios_bconin: trap #13
            0x588F,                                   // bios_bconin: addq.l #4,sp
            0x3F3C, 0x0014,                           // xbios_scrdmp: move.w #$0014,-(sp)
            0x4E4E,                                   // xbios_scrdmp: trap #14
            0x548F,                                   // xbios_scrdmp: addq.l #2,sp
            0x4879, 0x0001, 0x0200,                   // gemdos_cconws: pea $00010200
            0x3F3C, 0x0009,                           // gemdos_cconws: move.w #$0009,-(sp)
            0x4E41,                                   // gemdos_cconws: trap #1
            0x5C8F,                                   // gemdos_cconws: addq.l #6,sp
            0x4879, 0x0001, 0x2000,                   // gemdos_fwrite_addaw: pea $00012000
            0x2F3C, 0x0000, 0x0100,                   // gemdos_fwrite_addaw: move.l #$00000100,-(sp)
            0x3F3C, 0x003E,                           // gemdos_fwrite_addaw: move.w #$003E,-(sp)
            0x3F3C, 0x0040,                           // gemdos_fwrite_addaw: move.w #$0040,-(sp)
            0x4E41,                                   // gemdos_fwrite_addaw: trap #1
            0xDEFC, 0x000C,                           // gemdos_fwrite_addaw: adda.w #12,sp
            0x4879, 0x0001, 0x2000,                   // gemdos_fread_addal: pea $00012000
            0x2F3C, 0x0000, 0x0100,                   // gemdos_fread_addal: move.l #$00000100,-(sp)
            0x3F00,                                   // gemdos_fread_addal: move.w d0,-(sp)
            0x3F3C, 0x003F,                           // gemdos_fread_addal: move.w #$003F,-(sp)
            0x4E41,                                   // gemdos_fread_addal: trap #1
            0xDFFC, 0x0000, 0x000C,                   // gemdos_fread_addal: adda.l #12,sp
            0x3F3C, 0x003E,                           // gemdos_fclose_addqw: move.w #$003E,-(sp)
            0x3F3C, 0x003E,                           // gemdos_fclose_addqw: move.w #$003E,-(sp)
            0x4E41,                                   // gemdos_fclose_addqw: trap #1
            0x584F,                                   // gemdos_fclose_addqw: addq.w #4,sp
            0x3F3C, 0x0025,                           // xbios_vsync_noadj: move.w #$0025,-(sp)
            0x4E4E,                                   // xbios_vsync_noadj: trap #14
            0x11FC, 0x000E, 0x8800,                   // psg_select(0x0E) abs.w
            0x13FC, 0x000E, 0x00FF, 0x8800,           // psg_select_l(0x0E) abs.l
            0x11FC, 0x0000, 0x8800,                   // psg_write: select 0 abs.w
            0x11FC, 0x0040, 0x8802,                   // psg_write: data $40 abs.w
            0x13FC, 0x0000, 0x00FF, 0x8800,           // psg_write_l: select 0 abs.l
            0x13FC, 0x0040, 0x00FF, 0x8802,           // psg_write_l: data $40 abs.l
            0x31FC, 0x0777, 0x8240,                   // palette_set(0, 0x0777) abs.w
            0x33FC, 0x0777, 0x00FF, 0x8240,           // palette_set_l(0, 0x0777) abs.l
            0x0678, 0x0123, 0x8240,                   // palette_add(0, 0x0123) abs.w
            0x0679, 0x0123, 0x00FF, 0x8240,           // palette_add_l(0, 0x0123) abs.l
            0x11FC, 0x0002, 0x8260,                   // shifter_mode(2) abs.w
            0x13FC, 0x0002, 0x00FF, 0x8260,           // shifter_mode_l(2) abs.l
            0x4238, 0x8260,                           // shifter_mode_clr() abs.w
            0x4239, 0x00FF, 0x8260,                   // shifter_mode_clr_l() abs.l
            0x11FC, 0x0040, 0xFA09,                   // mfp_enable(6) abs.w
            0x13FC, 0x0040, 0x00FF, 0xFA09,           // mfp_enable_l(6) abs.l
            0x08F8, 0x0006, 0xFA09,                   // mfp_enable_bset(6) abs.w
            0x08F9, 0x0006, 0x00FF, 0xFA09,           // mfp_enable_bset_l(6) abs.l
            0x11FC, 0x00BF, 0xFA11,                   // mfp_ack(6) abs.w
            0x13FC, 0x00BF, 0x00FF, 0xFA11,           // mfp_ack_l(6) abs.l
            0x08B8, 0x0006, 0xFA11,                   // mfp_ack_bclr(6) abs.w
            0x08B9, 0x0006, 0x00FF, 0xFA11,           // mfp_ack_bclr_l(6) abs.l
            0x21FC, 0x0001, 0x2340, 0x0070,           // vector_install(0x70, 0x00012340) abs.w
            0x23FC, 0x0001, 0x2340, 0x0000, 0x0070,   // vector_install_l(0x70, 0x00012340) abs.l
            0x08B9, 0x0006, 0xFFFF, 0xFA11,           // mfp_ack_bclr_l32(6) sign-extended abs.l
            0x4239, 0xFFFF, 0x8260,                   // shifter_mode_clr_l32() sign-extended abs.l
            0x0679, 0x0123, 0xFFFF, 0x8240,           // palette_add_l32(0, 0x0123) sign-extended abs.l
            0x0679, 0x0123, 0x0FFF, 0x8240,           // palette_add_l28(0, 0x0123) 28-bit abs.l
            0x13FC, 0x000E, 0xFFFF, 0x8800,           // psg_select_l32(0x0E) sign-extended abs.l
            0x3F3C, 0x003F, 0x4E41, 0x508F,           // raw: move.w #$3F,-(sp); trap #1; addq.l #8,sp (wrong stack adjust)
            0x13FC, 0x0012, 0x00FF, 0x8800,           // raw: move.b #$12,$FF8800 (outside $00..$0F)
            0x13FC, 0x0042, 0x00FF, 0xFA09,           // raw: move.b #$42,$FFFA09 (two IERB bits)
            0x4E75                                    // rts
        ];

        byte[] textBytes = WordsToBytes(expectedWords);
        var manifest = new Manifest(Base, Base + 28, textBytes.Length, 0, 0, 0, 0, 0, 0,
            ImmutableArray<uint>.Empty, Header(textBytes.Length, 0, 0, 0, 0, 0, 0), textBytes, [], [], [0, 0, 0, 0]);
        CompileResult compiled = Compiler.Compile(new ProjectDocument(manifest, string.Empty, sugarText, null));
        Check(compiled.Ok, "the sugar sample compiles", compiled.Error?.Locate() ?? string.Empty);
        if (compiled.Ok)
        {
            ushort[] actual = compiled.Text.Chunk(2).Select(pair => (ushort)((pair[0] << 8) | pair[1])).ToArray();
            Check(actual.SequenceEqual(expectedWords),
                "every sugar variant lowers to its fixed pattern: push-selector trap sequences (pea/clr pushes and the five stack adjusts) and the chip idioms in both address encodings; the raw sites stay as written",
                $"got {string.Join(" ", actual.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}");
        }

        // ---- the decompiler: emission is the default; disabling it with emitSugars: false keeps raw statements ----
        byte[] sugarPrg = PrgFromWords(expectedWords);
        DecompiledProject rawProject = Decompiler.Decompile(sugarPrg, Base, emitSugars: false);
        DecompiledProject sugarProject = Decompiler.Decompile(sugarPrg, Base);
        RoundTripReport rawReport = RoundTrip.Verify(sugarPrg, Base, emitSugars: false);
        RoundTripReport sugarReport = RoundTrip.Verify(sugarProject);

        Check(rawProject.Census.Tier3 == 0 && rawProject.Census.SugarClasses.Length == 0 &&
              !rawProject.Statements.Contains("gemdos_fread(", StringComparison.Ordinal) &&
              !rawProject.Statements.Contains("psg_select(", StringComparison.Ordinal) &&
              !rawProject.Statements.Contains("vector_install(", StringComparison.Ordinal),
            "with emission disabled (emitSugars: false) the decompiler keeps the raw tier-1/tier-2 statements and reports tier 3 = 0",
            $"tier3 {rawProject.Census.Tier3}, classes {rawProject.Census.SugarClasses.Length}");
        Check(sugarProject.Statements == Decompiler.Decompile(sugarPrg, Base, emitSugars: true).Statements,
            "the decompiler's default is emission on: Decompile(bytes, base) equals Decompile(bytes, base, emitSugars: true)");
        Check(rawProject.Statements.Contains("; GEMDOS Fread (", StringComparison.Ordinal) &&
              rawProject.Statements.Contains("; PSG register select (", StringComparison.Ordinal) &&
              rawProject.Statements.Contains("; VBL interrupt vector (", StringComparison.Ordinal),
            "the raw statements are annotated by the listing facts: the trap contract, the register value decode and the subscription sentence ride in the statement comment",
            rawProject.Statements.Split('\n').FirstOrDefault(line => line.Contains("trap(1);", StringComparison.Ordinal)) ?? string.Empty);
        Check(rawReport.Equal, "the raw decompilation round-trips byte for byte (compile(decompile(bytes)) == bytes)");

        string[] expectedSugarLines =
        [
            "gemdos_fread(clr(), 0x0100, pea(0x00012000));",
            "bios_bconin(1);",
            "xbios_scrdmp();",
            "gemdos_cconws(pea(0x00010200));",
            "gemdos_fwrite_addaw(0x3E, 0x0100, pea(0x00012000));",
            "gemdos_fread_addal(reg_d0, 0x0100, pea(0x00012000));",
            "gemdos_fclose_addqw(0x3E);",
            "xbios_vsync_noadj();",
            "psg_select(0x0E);",
            "psg_select_l(0x0E);",
            "psg_write(0, 0x40);",
            "psg_write_l(0, 0x40);",
            "palette_set(0, 0x0777);",
            "palette_set_l(0, 0x0777);",
            "palette_add(0, 0x0123);",
            "palette_add_l(0, 0x0123);",
            "shifter_mode(2);",
            "shifter_mode_l(2);",
            "shifter_mode_clr();",
            "shifter_mode_clr_l();",
            "mfp_enable(6);",
            "mfp_enable_l(6);",
            "mfp_enable_bset(6);",
            "mfp_enable_bset_l(6);",
            "mfp_ack(6);",
            "mfp_ack_l(6);",
            "mfp_ack_bclr(6);",
            "mfp_ack_bclr_l(6);",
            "vector_install(VEC_VBL_INTERRUPT_VECTOR, 0x00012340);",
            "vector_install_l(VEC_VBL_INTERRUPT_VECTOR, 0x00012340);",
            "mfp_ack_bclr_l32(6);",
            "shifter_mode_clr_l32();",
            "palette_add_l32(0, 0x0123);",
            "palette_add_l28(0, 0x0123);",
            "psg_select_l32(0x0E);"
        ];
        var missingLines = expectedSugarLines.Where(line => !sugarProject.Statements.Contains("  " + line, StringComparison.Ordinal)).ToList();
        int statementLines = sugarProject.Statements.Split('\n').Count(line => line.Contains("  // 0x", StringComparison.Ordinal));
        Check(statementLines == 41,
            "with emission on the decompiler emits one tier-3 statement per matched site (41 statements: the 35 sugar variants and 6 raw instructions)",
            $"statement lines {statementLines}");
        Check(missingLines.Count == 0,
            "all thirty-five sugar variants are emitted as statements: eight OS calls (with pea/clr pushes and the five stack adjusts) and twenty-seven chip idioms (eleven idioms across four address encodings, five long-form examples exercised)",
            string.Join(" | ", missingLines));
        Check(sugarProject.Statements.Contains("  u16 reg_d0 @ d0;\n  gemdos_fread_addal(reg_d0, 0x0100, pea(0x00012000));", StringComparison.Ordinal),
            "a sugar statement's register argument is spelled by the function's register-alias local (gemdos_fread_addal(reg_d0, …) with u16 reg_d0 @ d0)",
            sugarProject.Statements.Split('\n').FirstOrDefault(line => line.Contains("gemdos_fread_addal", StringComparison.Ordinal)) ?? string.Empty);
        int freadLines = sugarProject.Statements.Split('\n').Count(line => line.Contains("gemdos_fread(", StringComparison.Ordinal));
        Check(freadLines == 1 &&
              sugarProject.Statements.Contains("*(u16*)(--sp) = 0x003Fw;", StringComparison.Ordinal) &&
              sugarProject.Statements.Contains("trap(1);", StringComparison.Ordinal) &&
              sugarProject.Statements.Contains("*(u8*)0x00FF8800 = 0x12b;", StringComparison.Ordinal) &&
              sugarProject.Statements.Contains("*(u8*)0x00FFFA09 = 0x42b;", StringComparison.Ordinal),
            "a site whose bytes are not a fixed lowering stays raw: the Fread selector with no arguments, register $12 and a two-bit IERB write",
            $"gemdos_fread lines {freadLines}");
        Check(sugarReport.Equal,
            "the catalogue sugar decompilation round-trips byte for byte (compile(decompile(bytes)) == bytes)",
            sugarReport.First is null ? string.Empty : $"{sugarReport.First.Segment} at {sugarReport.First.Address:X8}: expected {sugarReport.First.Expected}, actual {sugarReport.First.Actual}");

        // ---- the CLI parameter: decompile defaults to sugars, --no-sugars turns them off ----
        string cliDirectory = Path.Combine(Path.GetTempPath(), "reversec-743-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(cliDirectory);
        string cliPrgPath = Path.Combine(cliDirectory, "sugars.prg");
        File.WriteAllBytes(cliPrgPath, sugarPrg);
        string defaultRun = RunCli($"decompile {cliPrgPath} --base 0x00010000", out int defaultExit);
        string noSugarRun = RunCli($"decompile {cliPrgPath} --base 0x00010000 --no-sugars", out int noSugarExit);
        using (JsonDocument defaultJson = JsonDocument.Parse(defaultRun))
        using (JsonDocument noSugarJson = JsonDocument.Parse(noSugarRun))
        {
            JsonElement defaultRoot = defaultJson.RootElement;
            JsonElement noSugarRoot = noSugarJson.RootElement;
            bool defaultOn = defaultExit == 0 && defaultRoot.GetProperty("census").GetProperty("tier3").GetInt32() == 64 &&
                             defaultRoot.GetProperty("statements").GetString()!.Contains("gemdos_fread(clr()", StringComparison.Ordinal);
            bool switchOff = noSugarExit == 0 && noSugarRoot.GetProperty("census").GetProperty("tier3").GetInt32() == 0 &&
                             !noSugarRoot.GetProperty("statements").GetString()!.Contains("gemdos_fread(", StringComparison.Ordinal);
            Check(defaultOn && switchOff,
                "CLI decompile: sugars are on by default (tier 3 = 64) and --no-sugars turns them off (tier 3 = 0)",
                $"default tier3 {defaultRoot.GetProperty("census").GetProperty("tier3").GetInt32()}, --no-sugars tier3 {noSugarRoot.GetProperty("census").GetProperty("tier3").GetInt32()}");
        }

        Census census = sugarProject.Census;
        Console.WriteLine($"         census (emission on): {census.Instructions} instructions — tier 1: {census.Tier1}, tier 2: {census.Tier2}, tier 3: {census.Tier3}; classes {census.SugarClasses.Length}");
        foreach (SugarClassCensus sugarClass in census.SugarClasses)
        {
            Console.WriteLine($"         {sugarClass.Class,-14} statements {sugarClass.Statements,2}  instructions {sugarClass.Instructions,2}");
        }

        SugarClassCensus? osCensus = census.SugarClasses.FirstOrDefault(item => item.Class == SugarClass.OsCall);
        SugarClassCensus? idiomCensus = census.SugarClasses.FirstOrDefault(item => item.Class == SugarClass.MachineIdiom);
        bool censusSums = census.Tier1 + census.Tier2 + census.Tier3 == census.Instructions &&
                          census.Families.Sum(family => family.Total) == census.Instructions &&
                          census.Families.Sum(family => family.Tier1) == census.Tier1 &&
                          census.Families.Sum(family => family.Tier2) == census.Tier2 &&
                          census.Families.Sum(family => family.Tier3) == census.Tier3;
        Check(census.Instructions == 70 && census.Tier1 == 4 && census.Tier2 == 2 && census.Tier3 == 64 && censusSums,
            "the census counts the tier-3 instructions and partitions the totals: 70 instructions — tier 1: 4, tier 2: 2, tier 3: 64",
            $"{census.Instructions}/{census.Tier1}/{census.Tier2}/{census.Tier3} sums {censusSums}");
        Check(osCensus == new SugarClassCensus(SugarClass.OsCall, 8, 35) &&
              idiomCensus == new SugarClassCensus(SugarClass.MachineIdiom, 27, 29),
            "the census reports which sugar classes were emitted: OS calls 8 statements / 35 instructions, machine idioms 27 / 29",
            $"os {osCensus?.Statements}/{osCensus?.Instructions}, idioms {idiomCensus?.Statements}/{idiomCensus?.Instructions}");

        // ---- named compile errors at the statement's line ---------------------------------------------
        var refusals = new (string Statements, string Fragment)[]
        {
            ("void f() @ 0x0001001C {\n  gemdos_fread(d0w);\n  rts();\n}\n", "gemdos_fread takes 3 argument(s), got 1"),
            ("void f() @ 0x0001001C {\n  gemdos_fread(d0l, 0x100, 0x00012000);\n  rts();\n}\n", "register 'd0l' is long, the statement is word"),
            ("void f() @ 0x0001001C {\n  psg_select(0x10);\n  rts();\n}\n", "PSG register index 16 is outside 0..15"),
            ("void f() @ 0x0001001C {\n  palette_set(16, 0x0777);\n  rts();\n}\n", "palette index 16 is outside 0..15"),
            ("void f() @ 0x0001001C {\n  shifter_mode(4);\n  rts();\n}\n", "shifter mode 4 is outside 0..3"),
            ("void f() @ 0x0001001C {\n  mfp_enable(16);\n  rts();\n}\n", "MFP source 16 is outside 0..15"),
            ("void f() @ 0x0001001C {\n  psg_write(0, d0w);\n  rts();\n}\n", "register 'd0w' is word, the statement is byte"),
            ("void f() @ 0x0001001C {\n  palette_set(d0w, 0x0777);\n  rts();\n}\n", "palette_set needs a constant here"),
            ("void f() @ 0x0001001C {\n  aes_appl_init();\n  rts();\n}\n", "has no fixed lowering"),
            ("void f() @ 0x0001001C {\n  vector_install(0x1234, 0x2000);\n  rts();\n}\n", "not a catalogue vector row"),
            ("void f() @ 0x0001001C {\n  gemdos_frobnicate();\n  rts();\n}\n", "unknown intrinsic 'gemdos_frobnicate'"),
            ("void f() @ 0x0001001C {\n  gemdos_cconws(pea());\n  rts();\n}\n", "pea(...) wraps one long address argument"),
            ("void f() @ 0x0001001C {\n  gemdos_fclose(clr(1));\n  rts();\n}\n", "clr() takes no argument")
        };
        var refusalFailures = new List<string>();
        var emptyManifest = new Manifest(Base, Base + 28, 0, 0, 0, 0, 0, 0, 0, ImmutableArray<uint>.Empty,
            Header(0, 0, 0, 0, 0, 0, 0), [], [], [], [0, 0, 0, 0]);
        foreach ((string refusalStatements, string fragment) in refusals)
        {
            CompileResult refusal = Compiler.Compile(new ProjectDocument(emptyManifest, string.Empty, refusalStatements, null));
            if (refusal.Ok || refusal.Error is not { Line: 2 } error ||
                error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0)
            {
                refusalFailures.Add(fragment + " -> " + (refusal.Error?.Locate() ?? "compiled ok"));
            }
        }

        Check(refusalFailures.Count == 0,
            "thirteen sugar refusals are named compile errors at the statement's line: missing or mistyped arguments, out-of-range constants, malformed pea()/clr() wrappers, a sugar with no fixed lowering, a non-vector slot and an unknown name",
            string.Join(" | ", refusalFailures));
    }

    // =========================================================================================
    // 9. real-world shapes — the failure classes of the 33-PRG sweep (#460), literal fixtures
    // =========================================================================================

    static string Mismatch(RoundTripReport report) => report.CompileError is { } error
        ? "compile " + error.Locate() + " " + error.Message
        : report.First is null
            ? string.Empty
            : $"{report.First.Segment} at {report.First.Address?.ToString("X8") ?? report.First.FileOffset.ToString("X8")}: expected {report.First.Expected}, actual {report.First.Actual}";

    static bool Disjoint(CompileResult? compiled)
    {
        if (compiled is null)
        {
            return false;
        }

        var layouts = compiled.Statements.OrderBy(statement => statement.Address).ToList();
        for (int i = 0; i + 1 < layouts.Count; i++)
        {
            if (layouts[i].Address + (uint)(layouts[i].Words.Length * 2) > layouts[i + 1].Address)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A literal PRG: TEXT, DATA, relocation offsets from TEXT's start, the absflag word.</summary>
    static byte[] FixturePrg(byte[] text, byte[] data, int[] fixupOffsets, int absFlag = 0)
    {
        byte[] stream = RelocationStream.Encode(fixupOffsets.Select(offset => (uint)offset), out string? error);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }

        var prg = new List<byte>();
        prg.AddRange(Header(text.Length, data.Length, 0, 0, 0, 0, absFlag));
        prg.AddRange(text);
        prg.AddRange(data);
        prg.AddRange(stream);
        return prg.ToArray();
    }

    static byte[] Longs(params uint[] values) => values.SelectMany(value => new[]
    {
        (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value
    }).ToArray();

    static void RealWorldShapesSection()
    {
        Console.WriteLine("9. real-world shapes — the sweep's failure classes as literal PRGs");

        // ---- A1: a block-start trap #13/#14 never eats the following word ------------------------
        // The selector is a pushed word (EmuTOS bios/vectors.S biosxbios pops it: move.w (sp)+,d0);
        // the word after the trap opcode is the next instruction, at a block start as anywhere else.
        byte[] trap14 = FixturePrg(WordsToBytes([0x4E4E, 0x4E5E, 0x4E75]), [], []);
        RoundTripReport trap14Report = RoundTrip.Verify(trap14, Base);
        Check(trap14Report.Equal,
            "a block that starts at trap #14 (4E4E 4E5E 4E75) round-trips: the word after the trap is the unlk a6, never an inline selector",
            Mismatch(trap14Report));
        string trap14Statements = Decompiler.Decompile(trap14, Base).Statements;
        Check(trap14Statements.Contains("  trap(0x0E);", StringComparison.Ordinal) &&
              trap14Statements.Contains("  leave_frame(a6);", StringComparison.Ordinal) &&
              !trap14Statements.Contains("0x4E5E", StringComparison.Ordinal),
            "the block-start trap #14 decodes as trap(0x0E) then leave_frame(a6), not trap(0x0E, 0x4E5E)",
            trap14Statements.Split('\n').FirstOrDefault(line => line.Contains("trap(", StringComparison.Ordinal)) ?? string.Empty);

        byte[] packedPea = FixturePrg(WordsToBytes([0x4879, 0x0001, 0x0002, 0x4E4D]), [], []);
        RoundTripReport packedPeaReport = RoundTrip.Verify(packedPea, Base);
        string packedPeaStatements = Decompiler.Decompile(packedPea, Base).Statements;
        Check(packedPeaReport.Equal && packedPeaStatements.Contains("BIOS Bconstat", StringComparison.Ordinal),
            "the packed-Pea form pea $00010002; trap #13 round-trips and the pushed long's high word names BIOS Bconstat",
            packedPeaReport.Equal ? packedPeaStatements.Split('\n').LastOrDefault(line => line.Contains("trap(13)", StringComparison.Ordinal)) ?? string.Empty
                : Mismatch(packedPeaReport));

        byte[] packedPeaArgs = FixturePrg(WordsToBytes([0x4879, 0x0002, 0x0007, 0x3F3C, 0x0003, 0x4E4D]), [], []);
        RoundTripReport packedPeaArgsReport = RoundTrip.Verify(packedPeaArgs, Base);
        string packedPeaArgsStatements = Decompiler.Decompile(packedPeaArgs, Base).Statements;
        Check(packedPeaArgsReport.Equal && packedPeaArgsStatements.Contains("BIOS Bconout", StringComparison.Ordinal),
            "the packed-Pea form pea $00020007; move.w #3,-(sp); trap #13 round-trips and the selector word names BIOS Bconout",
            packedPeaArgsReport.Equal ? packedPeaArgsStatements.Split('\n').LastOrDefault(line => line.Contains("trap(13)", StringComparison.Ordinal)) ?? string.Empty
                : Mismatch(packedPeaArgsReport));

        // ---- A2a: a misaligned relocated pointer (the string swallows the next routine) ---------
        // The table points at the string "nop+asr+add\0" and at the routine after it. The string's
        // bytes decode into a bcc.w that swallows the routine's first word (0x7002); the pointer to
        // the routine is strictly inside that instruction, so the string is data, not code.
        byte[] misalignedText = new byte[24];
        misalignedText[0] = 0x4E;
        misalignedText[1] = 0x75;                                          // 0x1001C: rts (entry)
        Array.Copy(Encoding.ASCII.GetBytes("nop+asr+add\0"), 0, misalignedText, 2, 12);   // 0x1001E: the string
        Array.Copy(WordsToBytes([0x7002, 0x4E71, 0xE061, 0xD260, 0x4E75]), 0, misalignedText, 14, 10); // 0x102A: the routine
        byte[] misalignedData = Longs(2, 14);                              // pointers to 0x101E and 0x102A
        byte[] misaligned = FixturePrg(misalignedText, misalignedData, [24, 28]);
        RoundTripReport misalignedReport = RoundTrip.Verify(misaligned, Base);
        Check(misalignedReport.Equal && Disjoint(misalignedReport.Compiled),
            "a relocated pointer to a string that trial-decodes through the next routine's first word round-trips, its statements covering distinct addresses",
            Mismatch(misalignedReport));
        string misalignedDeclarations = Decompiler.Decompile(misaligned, Base).Declarations;
        Check(misalignedDeclarations.Contains("u8 d_0001001E[12]", StringComparison.Ordinal),
            "the misaligned string is a data blob (u8 d_0001001E[12]); the routine at 0x102A is the code",
            misalignedDeclarations.Split('\n').FirstOrDefault(line => line.Contains("d_0001001E", StringComparison.Ordinal)) ?? string.Empty);

        // ---- A2b: a numeric-target bcc.w whose extension word is branch target -------------------
        // 6002 bra.s to the bcc.w; its extension word 0x7002 is the target of a bne.w inside the
        // fall-through: one instruction's bytes are the other's branch destination.
        byte[] overlapBcc = FixturePrg(WordsToBytes([0x6002, 0x0000, 0x6400, 0x7002, 0x6600, 0xFFFC, 0x4E75]), [], []);
        RoundTripReport overlapBccReport = RoundTrip.Verify(overlapBcc, Base);
        Check(overlapBccReport.Equal && Disjoint(overlapBccReport.Compiled),
            "a numeric-target bcc.w overlapping the next statement round-trips: the overlap is resolved to one statement per byte",
            Mismatch(overlapBccReport));
        string overlapBccStatements = Decompiler.Decompile(overlapBcc, Base).Statements;
        Check(overlapBccStatements.Contains("  if (sr.cc) goto L_00017024;", StringComparison.Ordinal) &&
              overlapBccStatements.Contains("  if (sr.ne) goto L_00010022;", StringComparison.Ordinal),
            "the kept statement is the numeric-target if (sr.cc) goto L_00017024, its extension word 0x7002 left as data",
            overlapBccStatements.Split('\n').FirstOrDefault(line => line.Contains("bcc_w", StringComparison.Ordinal)) ?? string.Empty);

        // ---- A2c: a data seed's branch chain -----------------------------------------------------
        // The pointer names 0x10020, whose bytes decode as bne.s +8; the trial decode dies on an
        // illegal word, so the seed is data and its branch target 0x1002A (inside the real routine's
        // immediate) is never decoded.
        byte[] chainText = WordsToBytes([0x4E71, 0x4E75, 0x6608, 0x4E71, 0xFFFF, 0x0000, 0x2F3C, 0x0000, 0x0001, 0x4E75]);
        byte[] chain = FixturePrg(chainText, Longs(4, 12), [20, 24]);
        RoundTripReport chainReport = RoundTrip.Verify(chain, Base);
        Check(chainReport.Equal && Disjoint(chainReport.Compiled),
            "a rejected data seed's branch chain (bne.s into a real immediate) round-trips: the target inside the instruction is never decoded",
            Mismatch(chainReport));
        string chainStatements = Decompiler.Decompile(chain, Base).Statements;
        Check(!chainStatements.Contains("0x0001002A", StringComparison.Ordinal) &&
              chainStatements.Contains("  *(u32*)(--sp) = 1l;", StringComparison.Ordinal),
            "nothing is placed at 0x1002A; the routine at 0x10028 keeps its move.l #1,-(sp)",
            chainStatements.Split('\n').FirstOrDefault(line => line.Contains("0x00010028", StringComparison.Ordinal)) ?? string.Empty);

        // ---- A2d: a relocation slot is never an instruction's start ------------------------------
        // The bne.s targets the low word of a relocated pointer (0x00004E75) and its fall-through
        // reaches the slot: both are refused, so the pointer stays one u32 declaration.
        byte[] slotText = WordsToBytes([0x4E71, 0x6602, 0x0000, 0x4E75, 0x4E75]);
        byte[] slotPrg = FixturePrg(slotText, [], [4]);
        RoundTripReport slotReport = RoundTrip.Verify(slotPrg, Base);
        Check(slotReport.Equal && Disjoint(slotReport.Compiled),
            "a branch into the low word of a relocated pointer (and a fall-through onto the slot) round-trips with the slot left as one u32",
            Mismatch(slotReport));
        string slotDeclarations = Decompiler.Decompile(slotPrg, Base).Declarations;
        Check(slotDeclarations.Contains("u32 d_00010020 @ 0x00010020 = 0x00014E91;", StringComparison.Ordinal),
            "the slot is u32 d_00010020 = 0x00014E91 (the loaded value), relocated back to 0x4E75 by the manifest's slot set",
            slotDeclarations.Split('\n').FirstOrDefault(line => line.Contains("d_00010020", StringComparison.Ordinal)) ?? string.Empty);

        // ---- A3: an absflag PRG — stored absolute values, no relocation stream -------------------
        byte[] absFlagPrg = FixturePrg(WordsToBytes([0x41F9, 0x0001, 0x0020, 0x4E75]), [], [], absFlag: 0xFFFF);
        RoundTripReport absFlagReport = RoundTrip.Verify(absFlagPrg, Base);
        Check(absFlagReport.Equal,
            "an absflag PRG (0xFFFF) with a lea into the image round-trips: the in-image long stays the stored absolute value",
            Mismatch(absFlagReport));
        Check(absFlagReport.Compiled is { Fixups.Length: 0 } absCompiled &&
              absCompiled.RelocationStream.SequenceEqual(new byte[] { 0, 0, 0, 0 }),
            "the absflag PRG derives no fixups and rebuilds the 4-byte empty relocation stream (the RICK.DAT shape)",
            absFlagReport.Compiled is null ? string.Empty
                : $"fixups {absFlagReport.Compiled.Fixups.Length}, stream {Convert.ToHexString(absFlagReport.Compiled.RelocationStream)}");

        // ---- A4a: a fixup whose loaded value is past the loaded image (CUBE3D's direction) --------
        byte[] pastText = WordsToBytes([0x41F9, 0x0001, 0x0000, 0x4E75]);       // lea $0002001C,a0 (loaded); stored 0x00010000
        byte[] pastPrg = FixturePrg(pastText, [], [2]);
        RoundTripReport pastReport = RoundTrip.Verify(pastPrg, Base);
        Check(pastReport.Equal && pastReport.Compiled is { } pastCompiled && pastCompiled.Fixups.SequenceEqual(new uint[] { 2 }),
            "a relocated long whose loaded value lies past execStart+Tsize+Dsize+Bsize round-trips: the slot set, not the value range, relocates it",
            Mismatch(pastReport));

        // ---- A4b: an empty relocation stream with an in-image absolute constant (CURLY's) --------
        byte[] constText = WordsToBytes([0x20BC, 0x0001, 0x0020, 0x4E75]);      // move.l #$00010020,(a0); rts
        byte[] constPrg = FixturePrg(constText, [], []);
        RoundTripReport constReport = RoundTrip.Verify(constPrg, Base);
        Check(constReport.Equal && constReport.Compiled is { Fixups.Length: 0 },
            "an in-image absolute constant in a PRG whose relocation stream is empty round-trips: no slot, no relocation",
            Mismatch(constReport));
    }

    // =========================================================================================
    // 11. #461 — packed-Pea BIOS/XBIOS calls and the catalogue gaps (Cconos, Cprnos, Cauxos, Super)
    // =========================================================================================

    static void PackedPeaSugarsSection()
    {
        Console.WriteLine("11. catalogue gaps — the packed-Pea BIOS/XBIOS calls and the GEMDOS rows real code uses");

        // The catalogue rows verified from the vendored EmuTOS 1.4 tree: Cconos/Cprnos/Cauxos
        // (bdos/console.c, bdosmain.c funcs[0x10/0x11/0x13]) and Super (bios/super.h, bdos/rwa.S).
        TrapRow? superRow = TrapTable.Find(1, "GEMDOS", 0x20);
        Check(TrapTable.Find(1, "GEMDOS", 0x10) is { Name: "Cconos", Signature: "long Cconos(void)" } &&
              TrapTable.Find(1, "GEMDOS", 0x11) is { Name: "Cprnos", Signature: "long Cprnos(void)" } &&
              TrapTable.Find(1, "GEMDOS", 0x13) is { Name: "Cauxos", Signature: "long Cauxos(void)" } &&
              superRow is { Name: "Super", Signature: "long Super(long ptr)" } &&
              superRow.StackArguments.Length == 1 && superRow.StackArguments[0] == new TrapArgument("ptr", 4),
            "the catalogue adds Cconos (0x10), Cprnos (0x11), Cauxos (0x13) and Super (0x20, ptr.l at sp+2) from the EmuTOS source",
            TrapTable.Find(1, "GEMDOS", 0x20)?.Provenance ?? "missing Super row");

        Check(TrapTable.Find(1, "GEMDOS", 0x16) is null && TrapTable.Find(14, "XBIOS", 11) is null &&
              TrapTable.Find(14, "XBIOS", 255) is null,
            "no guessed rows: GEMDOS 0x16 is NI in bdosmain.c funcs[] (shared-library magic), XBIOS 11 (Dbmsg) is not implemented in EmuTOS, XBIOS 255 is Hatari's extension — they stay named refusals",
            "TrapTable.Find returns null for the three selectors");

        Check(SugarRegistry.Find("bios_bconstat_selpack") is { Idiom: SugarIdiom.PackedSelectorPea } &&
              SugarRegistry.Find("bios_bconout_pack") is { Idiom: SugarIdiom.PackedArgumentsPea } &&
              SugarRegistry.Find("bios_bconout_pack_addaw") is { Idiom: SugarIdiom.PackedArgumentsPea, Cleanup: OsCleanupStyle.AddaW } &&
              SugarRegistry.Find("xbios_setcolor_pack_noadj") is { Idiom: SugarIdiom.PackedArgumentsPea, Cleanup: OsCleanupStyle.NoAdjust },
            "the registry carries the packed-Pea variants (_selpack and _pack) with the five stack-adjust styles, keyed by their BIOS/XBIOS rows",
            string.Join(", ", SugarRegistry.PackedOsCallVariants("bios_bconout").Select(entry => entry.Name)));

        ushort[] expectedWords =
        [
            0x3F3C, 0x0010, 0x4E41, 0x548F,                   // gemdos_cconos()
            0x3F3C, 0x0011, 0x4E41, 0x548F,                   // gemdos_cprnos()
            0x3F3C, 0x0013, 0x4E41, 0x548F,                   // gemdos_cauxos()
            0x2F3C, 0x0000, 0x0000, 0x3F3C, 0x0020, 0x4E41, 0x5C8F, // gemdos_super(0)
            0x4879, 0x0001, 0x0002, 0x4E4D, 0x588F,           // bios_bconstat_selpack(2)
            0x4879, 0x0002, 0x0001, 0x4E4D, 0x588F,           // bios_bconin_selpack(1)
            0x4879, 0x0002, 0x0007, 0x3F3C, 0x0003, 0x4E4D, 0x5C8F, // bios_bconout_pack(2, 7)
            0x3F3C, 0x0007, 0x4879, 0x0003, 0x0002, 0x4E4D, 0x5C8F, // bios_bconout_selpack(2, 7)
            0x4879, 0x0040, 0x0002, 0x4E4E, 0x588F,           // xbios_blitmode_selpack(2)
            0x4879, 0x0001, 0x0005, 0x3F3C, 0x0007, 0x4E4E, 0x5C8F, // xbios_setcolor_pack(1, 5)
            0x4879, 0x0001, 0x0002, 0x4E4D, 0x584F,           // bios_bconstat_selpack_addqw(2)
            0x4879, 0x0002, 0x0007, 0x3F3C, 0x0003, 0x4E4D,   // bios_bconout_pack_noadj(2, 7)
            0x4E75                                            // rts
        ];
        byte[] textBytes = WordsToBytes(expectedWords);
        string sugarText =
            "void packedCalls() @ 0x0001001C {\n" +
            "  gemdos_cconos();\n" +
            "  gemdos_cprnos();\n" +
            "  gemdos_cauxos();\n" +
            "  gemdos_super(0);\n" +
            "  bios_bconstat_selpack(2);\n" +
            "  bios_bconin_selpack(1);\n" +
            "  bios_bconout_pack(2, 7);\n" +
            "  bios_bconout_selpack(2, 7);\n" +
            "  xbios_blitmode_selpack(2);\n" +
            "  xbios_setcolor_pack(1, 5);\n" +
            "  bios_bconstat_selpack_addqw(2);\n" +
            "  bios_bconout_pack_noadj(2, 7);\n" +
            "  rts();\n" +
            "}\n";
        var manifest = new Manifest(Base, Base + 28, textBytes.Length, 0, 0, 0, 0, 0, 0,
            ImmutableArray<uint>.Empty, Header(textBytes.Length, 0, 0, 0, 0, 0, 0), textBytes, [], [], [0, 0, 0, 0]);
        CompileResult compiled = Compiler.Compile(new ProjectDocument(manifest, string.Empty, sugarText, null));
        Check(compiled.Ok, "the packed-Pea / catalogue-gap statements compile", compiled.Error?.Locate() ?? string.Empty);
        if (compiled.Ok)
        {
            ushort[] actual = compiled.Text.Chunk(2).Select(pair => (ushort)((pair[0] << 8) | pair[1])).ToArray();
            Check(actual.SequenceEqual(expectedWords),
                "one statement lowers to the exact bytes: the _selpack pea(selector|arg0), the _pack pea(arg0|arg1)+selector push, the prefix-pushed selpack, and the four new GEMDOS calls",
                $"got {string.Join(" ", actual.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}");
        }

        byte[] prg = PrgFromWords(expectedWords);
        DecompiledProject decompiled = Decompiler.Decompile(prg, Base);
        string[] expectedLines =
        [
            "gemdos_cconos();",
            "gemdos_cprnos();",
            "gemdos_cauxos();",
            "gemdos_super(0);",
            "bios_bconstat_selpack(2);",
            "bios_bconin_selpack(1);",
            "bios_bconout_pack(2, 7);",
            "bios_bconout_selpack(2, 7);",
            "xbios_blitmode_selpack(2);",
            "xbios_setcolor_pack(1, 5);",
            "bios_bconstat_selpack_addqw(2);",
            "bios_bconout_pack_noadj(2, 7);"
        ];
        string[] missing = expectedLines.Where(line => !decompiled.Statements.Contains("  " + line, StringComparison.Ordinal)).ToArray();
        Check(missing.Length == 0,
            "the decompiler matches every packed-Pea call to one statement (selpack, pack, prefix-push selpack, the five stack adjusts and both BIOS and XBIOS rows)",
            string.Join(" | ", missing));
        RoundTripReport report = RoundTrip.Verify(prg, Base);
        Check(report.Equal && decompiled.Census.Tier1 == 0 && decompiled.Census.Tier2 == 1 &&
              decompiled.Census.Tier3 == decompiled.Census.Instructions - 1 &&
              decompiled.Census.Statements == expectedLines.Length + 1,
            "the packed-Pea decompilation round-trips byte for byte: every instruction except rts is covered by a tier-3 sugar (tier 1 = 0, tier 2 = 1)",
            Mismatch(report) + $" tier3 {decompiled.Census.Tier3} of {decompiled.Census.Instructions} instructions, statements {decompiled.Census.Statements}");
        DecompiledProject raw = Decompiler.Decompile(prg, Base, emitSugars: false);
        Check(raw.Census.Tier3 == 0 && !raw.Statements.Contains("_selpack", StringComparison.Ordinal) &&
              !raw.Statements.Contains("_pack", StringComparison.Ordinal),
            "with emission disabled the packed-Pea sites stay raw tier-1/tier-2 statements (no _selpack/_pack names)",
            $"tier3 {raw.Census.Tier3}");
    }

    static byte[] WordsToBytes(ushort[] words)
    {
        byte[] bytes = new byte[words.Length * 2];
        for (int i = 0; i < words.Length; i++)
        {
            bytes[i * 2] = (byte)(words[i] >> 8);
            bytes[i * 2 + 1] = (byte)words[i];
        }

        return bytes;
    }

    static byte[] PrgFromWords(ushort[] words)
    {
        byte[] text = WordsToBytes(words);
        var prg = new List<byte>();
        prg.AddRange(Header(text.Length, 0, 0, 0, 0, 0, 0));
        prg.AddRange(text);
        prg.AddRange([0, 0, 0, 0]);
        return prg.ToArray();
    }

    // =========================================================================================
    // 7. the CLI verbs
    // =========================================================================================

    // =========================================================================================
    // 10. S9 (#447): a literal ROM — a whole image, a vector-installed handler, symbol naming
    // =========================================================================================

    const uint RomBase = 0x00E00000;

    static byte[] BuildRomFixture()
    {
        ushort[] words =
        [
            0x21FC, 0x00E0, 0x0010, 0x0010,   // 0x00: move.l #$00E00010,$0010  (installs the handler)
            0x4E75,                            // 0x08: rts
            0x4E71, 0x4E71, 0x4E71,            // 0x0A: nops the entry walk does not reach
            0x4E75,                            // 0x10: rts  (the installed handler)
        ];
        var rom = new byte[24];
        for (int index = 0; index < words.Length; index++)
        {
            rom[index * 2] = (byte)(words[index] >> 8);
            rom[index * 2 + 1] = (byte)words[index];
        }

        byte[] table = [0x41, 0x42, 0x43, 0x44, 0x45, 0x46];
        table.CopyTo(rom, 0x12);
        return rom;
    }

    static SymbolTable BuildRomSymbols() => SymbolTable.Load(
        """
        0x00e00000 T _start
        0x00e00010 T _handler
        0x00e00012 D _table
        0x00000010 D _vec_slot
        0x00000400 T _ram_code
        0x0000044e D _v_bas_ad
        """);

    static void RomSection()
    {
        Console.WriteLine("10. the ROM — an image with no PRG header: vector-installed handler, symbol naming, the image round trip");
        byte[] rom = BuildRomFixture();
        SymbolTable symbols = BuildRomSymbols();

        // The CFG alone (no symbol seeds): the installed vector handler is discovered from the decoded
        // move.l #handler,vector($0010) instruction and becomes a function of its own.
        Cfg cfg = ControlFlow.Build(rom, RomBase, RomBase, symbols);
        Check(cfg.Functions.Select(function => function.Entry).SequenceEqual(new[] { RomBase, RomBase + 0x10 }) &&
              cfg.Coverage.UnknownBytes == 12 && cfg.UnknownRanges.Length == 2 &&
              cfg.UnknownRanges.All(range => range.Reason.Length > 0) &&
              cfg.UnknownRanges.Sum(range => range.Bytes) == cfg.Coverage.UnknownBytes,
            "a decoded move.l #handler,vector seeds the CFG; the unknown bytes are listed with their reasons",
            $"functions {string.Join(", ", cfg.Functions.Select(function => $"{function.Entry:X8}"))}, unknown {cfg.Coverage.UnknownBytes} in {cfg.UnknownRanges.Length} ranges: {string.Join(" | ", cfg.UnknownRanges.Select(range => $"{range.Address:X8}/{range.Bytes} {range.Reason}"))}");

        DecompiledProject decompiled = Decompiler.DecompileRom(rom, RomBase, symbols);
        Manifest manifest = decompiled.Manifest;
        Check(manifest.IsRom && manifest.Kind == "rom" && manifest.LoadBase == RomBase && manifest.Entry == RomBase &&
              manifest.OriginalText.SequenceEqual(rom) && manifest.OriginalData.Length == 0 &&
              manifest.HeaderBytes.Length == 0 && manifest.Relocations.Length == 0,
            "the ROM manifest carries the whole image as TEXT, no header, no DATA and no relocation stream",
            $"kind {manifest.Kind}, base {manifest.LoadBase:X8}, bytes {manifest.OriginalText.Length}");

        RoundTripReport report = RoundTrip.Verify(decompiled);
        Check(report.Equal && report.Compiled is not null && report.Compiled.Prg.SequenceEqual(rom) &&
              report.Segments.Length == 1 && report.Segments[0].Segment == "image",
            "compile(decompile(ROM)) equals the image byte for byte (one image segment, 24 bytes)",
            Mismatch(report));

        Check(decompiled.Statements.Contains("void _start() @ 0x00E00000", StringComparison.Ordinal) &&
              decompiled.Statements.Contains("void _handler() @ 0x00E00010", StringComparison.Ordinal) &&
              decompiled.Declarations.Contains("u8 _table[6] @ 0x00E00012", StringComparison.Ordinal) &&
              !decompiled.Declarations.Contains("u8 _vec_slot", StringComparison.Ordinal) &&
              !decompiled.Declarations.Contains("u8 _v_bas_ad", StringComparison.Ordinal) &&
              !decompiled.Statements.Contains("void _ram_code", StringComparison.Ordinal) &&
              !decompiled.Statements.Contains("void _vec_slot", StringComparison.Ordinal) &&
              decompiled.Census.Functions == 2 && decompiled.Census.SymbolsResolved == 3 &&
              decompiled.Census.SymbolsInImage == 3 && decompiled.Census.CodeBytes + decompiled.Census.DataBytes == rom.Length,
            "a symbol names a recovered function entry or the data piece at its address; RAM sysvars below the base seed and name nothing",
            $"functions {decompiled.Census.Functions}, symbols {decompiled.Census.SymbolsResolved}/{decompiled.Census.SymbolsInImage}, data {decompiled.Census.DataBytes}, code {decompiled.Census.CodeBytes}");

        DecompiledProject again = Decompiler.DecompileRom(rom, RomBase, symbols);
        Check(decompiled.Statements == again.Statements && decompiled.Declarations == again.Declarations,
            "two decompiles of the same ROM produce the same statements and declarations");

        var json = new JsonOut();
        json.BeginObject();
        new ProjectDocument(decompiled.Manifest, decompiled.Declarations, decompiled.Statements, decompiled.Census).Write(json);
        json.EndObject();
        ProjectDocument reopened = ProjectDocument.FromJson(json.ToString());
        Check(reopened.Manifest.IsRom && reopened.Manifest.OriginalText.SequenceEqual(rom) &&
              RoundTrip.Verify(reopened).Equal,
            "the ROM manifest round-trips through the project JSON and re-verifies equal");

        string tampered = ReplaceFirst(decompiled.Statements, "rts();", "nop();");
        RoundTripReport wrong = RoundTrip.Verify(new ProjectDocument(manifest, decompiled.Declarations, tampered, null));
        Check(!wrong.Equal && wrong.First is { Segment: "image", Address: 0x00E00008 } first &&
              first.Expected == "4E75" && first.Actual == "4E71",
            "a wrong statement in the ROM project is reported in the image segment at its address with its words",
            wrong.First is null ? "no mismatch" : $"0x{wrong.First.Address:X8}: expected {wrong.First.Expected}, actual {wrong.First.Actual}");

        string directory = Path.Combine(Path.GetTempPath(), "reversec-447-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            string romPath = Path.Combine(directory, "fixture.img");
            string symPath = Path.Combine(directory, "fixture.sym");
            string projectPath = Path.Combine(directory, "project.json");
            File.WriteAllBytes(romPath, rom);
            File.WriteAllText(symPath, "0x00e00000 T _start\n0x00e00010 T _handler\n0x00e00012 D _table\n0x0000044e D _v_bas_ad\n");
            string decompileOut = RunCli($"decompile {romPath} --base 0x00e00000 --symbols {symPath} --out {projectPath}", out int decompileExit);
            Check(decompileExit == 0 && decompileOut.Contains("\"ok\":true", StringComparison.Ordinal) && File.Exists(projectPath),
                "CLI decompile of a ROM with --base and --symbols writes the project document", decompileOut);

            string verifyJson = RunCli($"compile --verify {projectPath}", out int verifyJsonExit);
            using (JsonDocument document = JsonDocument.Parse(verifyJson))
            {
                Check(verifyJsonExit == 0 && document.RootElement.GetProperty("equal").GetBoolean() &&
                      document.RootElement.GetProperty("rebuilt").GetProperty("romSha256").GetString()!.Length == 64 &&
                      !verifyJson.Contains(directory, StringComparison.Ordinal),
                    "CLI compile --verify of the ROM project JSON exits 0 and the rebuilt romSha256 equals the image's",
                    document.RootElement.GetProperty("rebuilt").GetRawText());
            }

            string projectDir = Path.Combine(directory, "rom-project");
            string initOut = RunCli($"init {projectDir} --rom {romPath} --base 0x00e00000 --symbols {symPath} --skill-source .hermes/skills/the-st-disk-analysis", out int initExit);
            string initVerify = RunCli($"compile --verify {projectDir}", out int initVerifyExit);
            Check(initExit == 0 && initOut.Contains("\"equal\":true", StringComparison.Ordinal) && initVerifyExit == 0 &&
                  initVerify.Contains("\"equal\":true", StringComparison.Ordinal) &&
                  File.Exists(Path.Combine(projectDir, "decl", "declarations.c")) &&
                  File.Exists(Path.Combine(projectDir, "src", "statements.c")),
                "CLI init --rom writes the project directory and compile --verify over it exits 0",
                $"{initVerifyExit}");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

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
        string tampered = ReplaceFirst(first, "d0 += d1w;", "d0 += d2w;");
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

        string oldDecompile = RunCli($"decompile {fixturePath} --base 0x00010000 --notation old", out int oldDecompileExit);
        Check(oldDecompileExit == 1 && oldDecompile.Contains("unknown option '--notation'", StringComparison.Ordinal),
            "CLI decompile refuses --notation old: the legacy emitter is retired (#669)",
            oldDecompile);
        string oldInitDir = Path.Combine(directory, "old-init");
        string oldInit = RunCli($"init {oldInitDir} --prg {fixturePath} --base 0x00010000 --notation old", out int oldInitExit);
        Check(oldInitExit == 1 && oldInit.Contains("unknown init option '--notation'", StringComparison.Ordinal),
            "CLI init refuses --notation old: the legacy emitter is retired (#669)",
            oldInit);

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

    // =========================================================================================
    // 12. the v2 declaration and function syntax (design §5.5, #552)
    // =========================================================================================

    static void ReverseCV2Section()
    {
        Console.WriteLine("12. the v2 syntax — typed declarations, placement, comparisons, branches, views, until, enums, structs");

        const uint V2Base = 0x00020000;
        uint execStart = V2Base + PrgFile.HeaderLength;
        static string Hex8(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);

        var entry = new List<ushort>
        {
            0x4E56, 0xFFFC,             // enter_frame(a6, -4)
            0x2F0A,                     // push(a2)
            0x2F02,                     // push(d2l)
            0x302E, 0x0008,             // d0 = command
            0x1D40, 0xFFFE,             // info[0] = d0b
            0x422E, 0xFFFF,             // clr_b(info[1])
            0x383C, 0x0005,             // frame = 5
            0x3801,                     // frame = d1
            0xD841,                     // frame += d1
            0x5644,                     // frame += 3
            0x0644, 0x0009,             // frame += 9
            0x5244,                     // frame++
            0x383C, 0x0080,             // frame = 0x80
            0x3004,                     // d0 = frame
            0x323C, 0x0080,             // d1 = 0x80w
            0x123C, 0x0005,             // d1 = 5b
            0x323C, 0x0005,             // d1 = 5w
            0x223C, 0x0000, 0x0005,     // d1 = 5l
            0x203C, 0x1234, 0x5678,     // d0 = 0x12345678
            0x7005,                     // d0 = 5
            0x3045,                     // entity = word_var (movea.w d5,a0)
            0xD1C1,                     // entity += d1 (adda.l d1,a0)
            0x5088,                     // entity += 8 (addq.l #8,a0)
            0xD0C5,                     // entity += word_var (adda.w d5,a0)
            0x3141, 0x0004,             // entity->x = d1 (move.w d1,4(a0))
            0x3228, 0x0004,             // d1 = entity->x (move.w 4(a0),d1)
            0x0C68, 0x0080, 0x0004,     // sr = entity->x >= 0x80w (cmpi.w #$0080,4(a0))
            0x0C42, 0x00E8,             // sr = d2w >= 0xE8 (cmpi.w #$00E8,d2)
            0xB845,                     // sr = frame > word_var (cmp.w d5,d4)
            0xB1C9,                     // sr = entity >= a1 (cmpa.l a1,a0)
            0x4A68, 0x0004,             // sr = test(entity->x) (tst.w 4(a0))
            0x0C68, 0x0003, 0x0004,     // sr = entity->x > 3 (cmpi.w #3,4(a0))
            0x1C3C, 0x00FF,             // done_flag = 0xFFb (move.b #$FF,d6)
            0x4A06,                     // sr = test(done_flag) (tst.b d6)
            0x55C6,                     // d6b = sr.cs (scs.b d6)
            0x57C0,                     // d0b = sr.eq (seq.b d0)
            0x003C, 0x0001,             // sr.c = 1 (ori.w #$0001,ccr)
            0x023C, 0x00FB,             // sr.z = 0 (andi.w #$00FB,ccr)
            0x003C, 0x0010              // sr.x = 1 (ori.w #$0010,ccr)
        };
        int modeAddressIndex = entry.Count + 2;
        entry.AddRange([0x13FC, 0x0001, 0, 0]);   // sound_engine_mode = ENGINE_MUSIC (move.b #$01,abs.l)
        int bookingAddressIndex = entry.Count + 1;
        entry.AddRange([0x3239, 0, 0]);           // d1 = booking.param (move.w abs.l,d1)
        entry.AddRange([
            0x3E3C, 0x00FF,             // big = (u16)ENGINE_MUTED (move.w #$00FF,d7)
            0x2F2E, 0x000C,             // push(buffer) (move.l 12(a6),-(sp))
            0x3F00,                     // push(d0w) (move.w d0,-(sp))
            0x3D5F, 0x000E,             // pop(popped) (move.w (sp)+,14(a6))
            0x245F,                     // pop(a2) (movea.l (sp)+,a2)
            0x301F,                     // pop(d0w) (move.w (sp)+,d0)
            0x4E5E,                     // leave_frame(a6)
            0x4E75                      // rts()
        ]);

        var branch = new List<ushort>
        {
            0x0C40, 0x0005,             // sr = d0w >= 5 (cmpi.w #5,d0)
            0x6C04,                     // if (sr.ge) goto.s px_on (bge.s +4)
            0x6000, 0x0012,             // goto skip (bra.w +18)
            0x51C8, 0x0004,             // dbranch(d0w, sr.f, loop_top) (dbf d0,+4)
            0x600C,                     // goto.s done (bra.s +12)
            0x4A40,                     // sr = test(d0w) (tst.w d0)
            0x6600, 0xFFFC,             // if (sr.ne) goto loop_top (bne.w -4)
            0x6000, 0x0004,             // goto done (bra.w +4)
            0x4E75,                     // rts() at skip
            0x4E75                      // rts() at done
        };
        var target = new List<ushort> { 0x4E75 };
        var global = new List<ushort> { 0x6000, 0xFFFC, 0x4E75 };
        var tbd = new List<ushort> { 0x4E75 };
        var flagFunction = new List<ushort> { 0x003C, 0x0001, 0x4E75 };

        int entryBytes = entry.Count * 2;
        int branchBytes = branch.Count * 2;
        int targetOffset = entryBytes + branchBytes;
        uint entryAddress = execStart;
        uint branchAddress = execStart + (uint)entryBytes;
        uint targetAddress = execStart + (uint)targetOffset;
        uint globalAddress = targetAddress + 2;
        uint tbdAddress = globalAddress + 6;
        uint flagAddress = tbdAddress + 2;
        int textSize = entryBytes + branchBytes + 2 + 6 + 2 + 6;
        uint dataAddress = execStart + (uint)textSize;

        entry[modeAddressIndex] = (ushort)((dataAddress + 50) >> 16);
        entry[modeAddressIndex + 1] = (ushort)(dataAddress + 50);
        entry[bookingAddressIndex] = (ushort)((dataAddress + 54) >> 16);
        entry[bookingAddressIndex + 1] = (ushort)(dataAddress + 54);

        var words = new List<ushort>();
        words.AddRange(entry);
        words.AddRange(branch);
        words.AddRange(target);
        words.AddRange(global);
        words.AddRange(tbd);
        words.AddRange(flagFunction);
        var text = new byte[textSize];
        for (int i = 0; i < words.Count; i++)
        {
            text[i * 2] = (byte)(words[i] >> 8);
            text[i * 2 + 1] = (byte)(words[i] & 0xFF);
        }

        uint relativeTarget = (uint)targetOffset;
        var data = new byte[64];
        WriteU32(data, 0, relativeTarget);
        WriteU32(data, 4, 0x00000010);
        WriteU32(data, 8, 0xFFFFFFFF);
        data[12] = 0x41;
        data[13] = 0x42;
        data[14] = 0xFF;
        data[15] = 0x00; data[16] = 0x01; data[17] = 0x00; data[18] = 0x02;
        data[19] = 0x00; data[20] = 0x03; data[21] = 0x00; data[22] = 0x04;
        data[23] = 0x00; data[24] = 0xFF;
        data[25] = 0xAA; data[26] = 0x55;
        data[27] = 0x12; data[28] = 0x34;
        data[29] = 0x00; data[30] = 0x01; data[31] = 0x00; data[32] = 0x02;
        data[33] = 0x00; data[34] = 0x03; data[35] = 0x00; data[36] = 0x04;
        data[37] = 0x00; data[38] = 0x00; data[39] = 0x07; data[40] = 0x77;
        data[41] = 0x07; data[42] = 0x00; data[43] = 0x12; data[44] = 0x34;
        data[45] = 0x77;
        WriteU32(data, 46, relativeTarget);
        data[50] = 0x00;
        data[51] = 0x88;
        data[52] = 0x00; data[53] = 0x00;
        data[54] = 0x00; data[55] = 0x07;
        WriteU32(data, 56, relativeTarget);
        data[60] = 1; data[61] = 2; data[62] = 3; data[63] = 4;

        int[] relocationOffsets = [textSize + 0, textSize + 46, textSize + 56];
        byte[] stream = RelocationStream.Encode(relocationOffsets.Select(value => (uint)value), out string? streamError);
        if (streamError is not null)
        {
            throw new InvalidOperationException(streamError);
        }

        var prg = new List<byte>();
        prg.AddRange(Header(textSize, data.Length, 0, 0, 0, 0, 0));
        prg.AddRange(text);
        prg.AddRange(data);
        prg.AddRange(stream);
        Manifest manifest = Manifest.FromPrg(PrgFile.Parse(prg.ToArray()), V2Base);

        string declarations =
            "enum SoundCommand : u16 {\n  MUSIC = 0,\n  EFFECT = 1,\n  TIMER_EFFECT = 2,\n};\n" +
            "enum SoundEngineMode : u8 {\n  ENGINE_STOPPED = 0,\n  ENGINE_MUSIC = 1,\n  ENGINE_TIMER_EFFECT = 2,\n  ENGINE_MUTED = 0xFF,\n};\n" +
            "struct Entity {\n  u16 type;\n  u16 state;\n  u16 x;\n  u16 y;\n  u8 pad_08[8];\n  Entity* next;\n};\n" +
            "struct Exit {\n  u16 side;\n  u16 x;\n};\n" +
            "struct Pair {\n  u16 a;\n  u16 b;\n};\n" +
            "struct SoundBooking {\n  SoundCommand command;\n  u16 param;\n  u8* stream;\n};\n" +
            "const u16 MAGIC = 0x1234;\n" +
            $"label dispatch_target @ {Hex8(targetAddress)};\n" +
            $"u32 pointer_cell @ {Hex8(dataAddress + 0)};\n" +
            $"u32 anim_frames[until 0xFFFFFFFFl] @ {Hex8(dataAddress + 4)};\n" +
            $"u8 level_name[until 0xFFb] @ {Hex8(dataAddress + 12)};\n" +
            $"struct Exit exits[until 0x00FFw] @ {Hex8(dataAddress + 15)};\n" +
            $"u8 residue[2] @ {Hex8(dataAddress + 25)};\n" +
            $"u16 magic_word @ {Hex8(dataAddress + 27)} = MAGIC;\n" +
            $"struct Pair pairs[2] @ {Hex8(dataAddress + 29)} = {{ {{ 1w, 2 }}, {{ 3, 4 }} }};\n" +
            $"u16 palette_default[4] @ {Hex8(dataAddress + 37)} = {{ 0x0000, 0x0777, 0x0700, 0x1234 }};\n" +
            $"u8 pad_one @ {Hex8(dataAddress + 45)};\n" +
            $"u32 ptr2 @ {Hex8(dataAddress + 46)} = v2_target;\n" +
            $"SoundEngineMode sound_engine_mode @ {Hex8(dataAddress + 50)};\n" +
            $"u8 pad_two @ {Hex8(dataAddress + 51)};\n" +
            $"struct SoundBooking booking @ {Hex8(dataAddress + 52)} = {{ MUSIC, 7, v2_target }};\n" +
            $"u8 tail_residue[4] @ {Hex8(dataAddress + 60)};\n";

        string statements =
            $"u16 v2_entry(u16 command @ a6 + 8, inout u32 buffer @ a6 + 12) uses(pointer_cell, magic_word, v2_target, sound_engine_mode) @ {Hex8(entryAddress)} {{\n" +
            "  enter_frame(a6, -4);\n" +
            "  push(a2);\n" +
            "  push(d2l);\n" +
            "  u8 info[2] @ a6 - 2;\n" +
            "  s16 frame @ d4;\n" +
            "  struct Entity* entity @ a0;\n" +
            "  u16 word_var @ d5;\n" +
            "  u8 done_flag @ d6b;\n" +
            "  u16 big @ d7;\n" +
            "  u16 popped @ a6 + 14;\n" +
            "  d0 = command;\n" +
            "  info[0] = d0b;\n" +
            "  clr_b(info[1]);\n" +
            "  frame = 5;\n" +
            "  frame = d1;\n" +
            "  frame += d1;\n" +
            "  frame += 3;\n" +
            "  frame += 9;\n" +
            "  frame++;\n" +
            "  frame = 0x80;\n" +
            "  d0 = frame;\n" +
            "  d1 = 0x80w;\n" +
            "  d1 = 5b;\n" +
            "  d1 = 5w;\n" +
            "  d1 = 5l;\n" +
            "  d0 = 0x12345678;\n" +
            "  d0 = 5;\n" +
            "  entity = word_var;\n" +
            "  entity += d1;\n" +
            "  entity += 8;\n" +
            "  entity += word_var;\n" +
            "  entity->x = d1;\n" +
            "  d1 = entity->x;\n" +
            "  sr = entity->x >= 0x80w;\n" +
            "  sr = d2w >= 0xE8;\n" +
            "  sr = frame > word_var;\n" +
            "  sr = entity >= a1;\n" +
            "  sr = test(entity->x);\n" +
            "  sr = entity->x > 3;\n" +
            "  done_flag = 0xFFb;\n" +
            "  sr = test(done_flag);\n" +
            "  d6b = sr.cs;\n" +
            "  d0b = sr.eq;\n" +
            "  sr.c = 1;\n" +
            "  sr.z = 0;\n" +
            "  sr.x = 1;\n" +
            "  sound_engine_mode = ENGINE_MUSIC;\n" +
            "  d1 = booking.param;\n" +
            "  big = (u16)ENGINE_MUTED;\n" +
            "  push(buffer);\n" +
            "  push(d0w);\n" +
            "  pop(popped);\n" +
            "  pop(a2);\n" +
            "  pop(d0w);\n" +
            "  leave_frame(a6);\n" +
            "  rts();\n" +
            "}\n" +
            $"\nvoid v2_branch() @ {Hex8(branchAddress)} {{\n" +
            "  sr = d0w >= 5;\n" +
            "  if (sr.ge) goto.s px_on;\n" +
            "  goto skip;\n" +
            "px_on:\n" +
            "  dbranch(d0w, sr.f, loop_top);\n" +
            "  goto.s done;\n" +
            "loop_top:\n" +
            "  sr = test(d0w);\n" +
            "  if (sr.ne) goto loop_top;\n" +
            "  goto done;\n" +
            "skip:\n" +
            "  rts();\n" +
            "done:\n" +
            "  rts();\n" +
            "}\n" +
            $"\nvoid v2_target() @ {Hex8(targetAddress)} {{\n  rts();\n}}\n" +
            $"\nvoid v2_global() @ {Hex8(globalAddress)} {{\n  goto dispatch_target;\n  rts();\n}}\n" +
            $"\nvoid v2_tbd(TBD) @ {Hex8(tbdAddress)} {{\n  rts();\n}}\n" +
            $"\nvoid v2_flag(out bool inside @ sr.c) @ {Hex8(flagAddress)} {{\n  sr.c = 1;\n  rts();\n}}\n";

        RoundTripReport report = RoundTrip.Verify(new ProjectDocument(manifest, declarations, statements, null));
        Check(report.Equal, "the v2 fixture compiles and round-trips byte for byte (typed literals, placement, movea/ada/addq inference, pointer fields, enums, conditions, branches, push/pop, frame)",
            Mismatch(report));

        CompileResult? compiled = report.Compiled;
        Check(compiled is not null && compiled.Ok && compiled.Statements.Length == 65,
            "the v2 fixture lowers 65 statements (49 entry + 10 branch + 1 target + 2 global + 1 TBD + 2 flag)",
            compiled is null ? "no compiled result" : $"statements {compiled.Statements.Length}");
        Check(compiled is not null && compiled.Fixups.SequenceEqual(new uint[] { (uint)(textSize + 0), (uint)(textSize + 46), (uint)(textSize + 56) }),
            "the view's relocated slot and the two spelled pointer initializers report the three fixups",
            compiled is null ? string.Empty : $"fixups {string.Join(",", compiled.Fixups)}");
        var regions = compiled?.DataRegions ?? ImmutableArray<DataRegion>.Empty;
        Check(regions.Length == 14 &&
              regions.Any(region => region.Name == "anim_frames" && region.Length == 8) &&
              regions.Any(region => region.Name == "level_name" && region.Length == 3) &&
              regions.Any(region => region.Name == "exits" && region.Length == 10) &&
              regions.Any(region => region.Name == "residue" && region.Length == 2) &&
              regions.Any(region => region.Name == "pairs" && region.Length == 8) &&
              regions.Any(region => region.Name == "booking" && region.Length == 8) &&
              regions.Any(region => region.Name == "pointer_cell" && region.Length == 4),
            "the data regions carry views and spelled pieces: [until] extents 8 and 10, the string view 3, the residue 2, the struct array 8, the booking 8",
            string.Join(" ", regions.Select(region => $"{region.Name}:{region.Length}")));

        // ---- a re-declared register alias replaces the previous alias for the following lines ----
        byte[] aliasText = [0x30, 0x00, 0x30, 0x00, 0x4E, 0x75]; // move.w d0,d0 ; move.w d0,d0 ; rts
        var aliasPrg = new List<byte>();
        aliasPrg.AddRange(Header(6, 0, 0, 0, 0, 0, 0));
        aliasPrg.AddRange(aliasText);
        aliasPrg.AddRange([0, 0, 0, 0]);
        Manifest aliasManifest = Manifest.FromPrg(PrgFile.Parse(aliasPrg.ToArray()), V2Base);
        string aliasStatements =
            $"void f() @ {Hex8(V2Base + 28)} {{\n" +
            "  u16 a @ d0;\n" +
            "  d0 = a;\n" +
            "  u16 b @ d0;\n" +
            "  d0 = b;\n" +
            "  rts();\n" +
            "}\n";
        RoundTripReport aliasReport = RoundTrip.Verify(new ProjectDocument(aliasManifest, string.Empty, aliasStatements, null));
        Check(aliasReport.Equal,
            "a declared register alias replaces the previous alias for the following lines (a then b at d0; move.w d0,d0; rts)",
            Mismatch(aliasReport));

        // ---- small literal-image fixtures: typed literal spellings, struct-array indexing, a register
        //      index on a byte pointer, a spelled [until] initializer, a signed memory shift ----
        RoundTripReport Mini(ushort[] miniWords, byte[] miniData, int[] miniRelocs, string miniDecls,
            string miniStatements, out Manifest miniManifest)
        {
            var miniText = new byte[miniWords.Length * 2];
            for (int i = 0; i < miniWords.Length; i++)
            {
                miniText[i * 2] = (byte)(miniWords[i] >> 8);
                miniText[i * 2 + 1] = (byte)(miniWords[i] & 0xFF);
            }

            byte[] miniStream = RelocationStream.Encode(miniRelocs.Select(value => (uint)value), out string? miniError);
            if (miniError is not null)
            {
                throw new InvalidOperationException(miniError);
            }

            var miniPrg = new List<byte>();
            miniPrg.AddRange(Header(miniText.Length, miniData.Length, 0, 0, 0, 0, 0));
            miniPrg.AddRange(miniText);
            miniPrg.AddRange(miniData);
            miniPrg.AddRange(miniStream);
            miniManifest = Manifest.FromPrg(PrgFile.Parse(miniPrg.ToArray()), V2Base);
            return RoundTrip.Verify(new ProjectDocument(miniManifest, miniDecls, miniStatements, null));
        }

        string miniStart = Hex8(V2Base + 28);
        RoundTripReport literalReport = Mini(
            [0x103C, 0x0080, 0x303C, 0x1234, 0x303C, 0xFFFF, 0x4E75], [], [], string.Empty,
            "void f() @ " + miniStart + " {\n  d0 = 0x80b;\n  d0 = $1234w;\n  d0 = -1w;\n  rts();\n}\n",
            out _);
        Check(literalReport.Equal,
            "typed literals: 0x80b is move.b #$80, $1234w is move.w #$1234 and -1w is move.w #$FFFF (the suffix states the width, unary minus the sign)",
            Mismatch(literalReport));

        // the typed-literal suffix collision (#597): a hex literal ending in a lowercase b is a
        // typed byte literal (0x6b is value 0x06, width 1, §5.5.1); an uppercase B is the plain
        // untyped value (0x6B on a bare d0 is moveq #$6B); the $ form is the same rule and decimal
        // 5b is untouched.
        RoundTripReport suffixReport = Mini(
            [0x103C, 0x0006,   // d0 = 0x6b -> move.b #$06,d0 (typed byte literal, value 6)
             0x706B,           // d0 = 0x6B -> moveq #$6B,d0 (plain untyped 0x6B, fits a signed byte)
             0x103C, 0x0001,   // d0 = 0x1b -> move.b #$01,d0 (typed byte literal, value 1)
             0x103C, 0x0006,   // d0 = $6b  -> move.b #$06,d0 (the $ form, same rule)
             0x103C, 0x0005,   // d0 = 5b   -> move.b #$05,d0 (decimal typed literal, untouched)
             0x4E75],          // rts()
            [], [], string.Empty,
            "void f() @ " + miniStart + " {\n" +
            "  d0 = 0x6b;\n" +
            "  d0 = 0x6B;\n" +
            "  d0 = 0x1b;\n" +
            "  d0 = $6b;\n" +
            "  d0 = 5b;\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(suffixReport.Equal,
            "the typed-literal suffix collision (#597): 0x6b, 0x1b and $6b round-trip as byte-typed literals, 0x6B as the plain untyped 0x6B and decimal 5b untouched",
            Mismatch(suffixReport));
        StatementLayout[] suffixLayouts = suffixReport.Compiled?.Statements
            .Where(item => item.Function == "f").OrderBy(item => item.Address).ToArray() ?? [];
        static bool WordsAre(StatementLayout[] laid, int index, params ushort[] words) =>
            index < laid.Length && laid[index].Words.SequenceEqual(words);
        static string LayoutWords(StatementLayout[] laid, int index) =>
            index < laid.Length ? Words(laid[index].Words) : "missing";
        Check(WordsAre(suffixLayouts, 0, 0x103C, 0x0006),
            "0x6b is the typed byte literal value 0x06, width 1: d0 = 0x6b lowers to move.b #$06,d0 (103C 0006)",
            LayoutWords(suffixLayouts, 0));
        Check(WordsAre(suffixLayouts, 1, 0x706B),
            "0x6B (uppercase) is the plain untyped value 0x6B: d0 = 0x6B lowers to moveq #$6B,d0 (706B), not a byte move",
            LayoutWords(suffixLayouts, 1));
        Check(WordsAre(suffixLayouts, 2, 0x103C, 0x0001),
            "0x1b is the typed byte literal value 0x01, width 1: d0 = 0x1b lowers to move.b #$01,d0 (103C 0001)",
            LayoutWords(suffixLayouts, 2));
        Check(WordsAre(suffixLayouts, 3, 0x103C, 0x0006),
            "the $ form is the same rule: d0 = $6b lowers to move.b #$06,d0 (103C 0006)",
            LayoutWords(suffixLayouts, 3));
        Check(WordsAre(suffixLayouts, 4, 0x103C, 0x0005),
            "decimal 5b is unambiguous and untouched: d0 = 5b lowers to move.b #$05,d0 (103C 0005)",
            LayoutWords(suffixLayouts, 4));

        // the witness row (#597): an old-notation data initialiser holding 0x6b and 0x4b
        // compiles to the typed bytes 0x06 and 0x04, with the plain 0x6B/0x4B beside it.
        uint suffixDataAddress = V2Base + 28 + 2;
        RoundTripReport suffixDataReport = Mini(
            [0x4E75],
            [0x06, 0x04, 0x6B, 0x4B],
            [],
            $"u8 typed_bytes[2] @ {Hex8(suffixDataAddress)} = {{ 0x6b, 0x4b }};\n" +
            $"u8 plain_bytes[2] @ {Hex8(suffixDataAddress + 2)} = {{ 0x6B, 0x4B }};\n",
            "void f() @ " + miniStart + " {\n  rts();\n}\n",
            out _);
        byte[] suffixData = suffixDataReport.Compiled?.Data ?? [];
        Check(suffixDataReport.Equal && suffixData.Length == 4 && suffixData[0] == 0x06 && suffixData[1] == 0x04,
            "the witness row (#597): an old-notation data initialiser holding 0x6b and 0x4b compiles to the typed bytes 0x06, 0x04",
            suffixDataReport.Equal ? string.Join(" ", suffixData.Select(value => value.ToString("X2", CultureInfo.InvariantCulture))) : Mismatch(suffixDataReport));
        Check(suffixDataReport.Equal && suffixData.Length == 4 && suffixData[2] == 0x6B && suffixData[3] == 0x4B,
            "the plain spellings 0x6B and 0x4B beside it compile to the bytes 0x6B, 0x4B (uppercase hex is the untyped value)",
            suffixDataReport.Equal ? string.Join(" ", suffixData.Select(value => value.ToString("X2", CultureInfo.InvariantCulture))) : Mismatch(suffixDataReport));

        uint exitArrayAddress = V2Base + 28 + 8;
        RoundTripReport structArrayReport = Mini(
            [0x3039, (ushort)(exitArrayAddress >> 16), (ushort)exitArrayAddress, 0x4E75],
            [0x00, 0x01, 0x00, 0x02], [],
            "struct Exit {\n  u16 side;\n  u16 x;\n};\n" +
            $"struct Exit exits[1] @ {Hex8(exitArrayAddress)};\n",
            "void f() @ " + miniStart + " {\n  d0 = exits[0].side;\n  rts();\n}\n",
            out _);
        Check(structArrayReport.Equal,
            "a packed struct array indexed by a constant folds into the absolute address: exits[0].side is move.w abs.l,d0",
            Mismatch(structArrayReport));

        // a placed struct array whose element is larger than a scalar: the element's constant index
        // folds into the absolute address (element base), and a struct field or array element is an
        // address expression of its own (`*(u8*)s.f`, `lea(s.f, a0)`).
        uint thingArrayAddress = V2Base + 28 + 38;
        RoundTripReport structBaseReport = Mini(
            [0x3039, (ushort)((thingArrayAddress + 12) >> 16), (ushort)(thingArrayAddress + 12),   // d0 = things[1].c
             0x1039, (ushort)((thingArrayAddress + 2) >> 16), (ushort)(thingArrayAddress + 2),      // d0 = *(u8*)things[0].b
             0x41F9, (ushort)((thingArrayAddress + 8) >> 16), (ushort)(thingArrayAddress + 8),      // lea(things[1].a, a0)
             0x3028, 0x0002,                                                                        // d0 = p->b
             0x3010,                                                                                // d0 = p->a
             0x3028, 0x0000,                                                                        // d0 = *(u16*)(p + 0)
             0x1028, 0x0004,                                                                        // d0 = *(u8*)p->c
             0x41E8, 0x0002,                                                                        // lea(p->b, a0)
             0x4E75],                                                                               // rts()
            new byte[16], [],
            "struct Thing {\n  u16 a;\n  u16 b;\n  u16 c;\n  u16 d;\n};\n" +
            $"struct Thing things[2] @ {Hex8(thingArrayAddress)};\n",
            "void f() @ " + miniStart + " {\n" +
            "  struct Thing* p @ a0;\n" +
            "  d0 = things[1].c;\n" +
            "  d0 = *(u8*)things[0].b;\n" +
            "  lea(things[1].a, a0);\n" +
            "  d0 = p->b;\n" +
            "  d0 = p->a;\n" +
            "  d0 = *(u16*)(p + 0);\n" +
            "  d0 = *(u8*)p->c;\n" +
            "  lea(p->b, a0);\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(structBaseReport.Equal,
            "a placed struct array element is a field base (things[1].c, *(u8*)things[0].b, lea(things[1].a, a0)), a member is an address expression, p->a is (An) and *(u16*)(p + 0) keeps 0(An)",
            Mismatch(structBaseReport));

        // a field or array element plus a constant displacement is an address term of its own
        // (#620): the term resolves through the same field/element resolver as the bare form and
        // the displacement folds into the operand it produces — abs.l for a placed struct, d16(An)
        // for a pointer in an address register, and a negative displacement is the same arithmetic.
        uint fieldOffsetArrayAddress = V2Base + 28 + 34;
        uint fieldOffsetBytesAddress = fieldOffsetArrayAddress + 16;
        RoundTripReport fieldOffsetReport = Mini(
            [0x1039, (ushort)((fieldOffsetArrayAddress + 11) >> 16), (ushort)(fieldOffsetArrayAddress + 11),  // d0 = *(u8*)(things[1].b + 1)
             0x1039, (ushort)((fieldOffsetArrayAddress + 11) >> 16), (ushort)(fieldOffsetArrayAddress + 11),  // d0 = *(u8*)(things[1].c - 1)
             0x13C0, (ushort)((fieldOffsetArrayAddress + 11) >> 16), (ushort)(fieldOffsetArrayAddress + 11),  // *(u8*)(things[1].b + 1) = d0
             0x1028, 0x0003,                                                                                 // d0 = *(u8*)(p->b + 1)
             0x1140, 0x0003,                                                                                 // *(u8*)(p->b + 1) = d0
             0x1039, (ushort)((fieldOffsetBytesAddress + 2) >> 16), (ushort)(fieldOffsetBytesAddress + 2),   // d0 = *(u8*)(bytes[1] + 1)
             0x4E75],                                                                                        // rts()
            new byte[20], [],
            "struct Thing {\n  u16 a;\n  u16 b;\n  u16 c;\n  u16 d;\n};\n" +
            $"struct Thing things[2] @ {Hex8(fieldOffsetArrayAddress)};\n" +
            $"u8 bytes[4] @ {Hex8(fieldOffsetBytesAddress)};\n",
            "void f(struct Thing* p @ a0) @ " + miniStart + " {\n" +
            "  d0 = *(u8*)(things[1].b + 1);\n" +
            "  d0 = *(u8*)(things[1].c - 1);\n" +
            "  *(u8*)(things[1].b + 1) = d0;\n" +
            "  d0 = *(u8*)(p->b + 1);\n" +
            "  *(u8*)(p->b + 1) = d0;\n" +
            "  d0 = *(u8*)(bytes[1] + 1);\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(fieldOffsetReport.Equal,
            "a field or element plus a constant is an address term (#620): things[1].b + 1 and things[1].c - 1 both fold to abs.l 0x3C341-style (1839 hi lo read, 13C0 hi lo write), p->b + 1 is d16(a0) 3(a0) (1028 0003 / 1140 0003), bytes[1] + 1 is abs.l",
            Mismatch(fieldOffsetReport));

        // a declared object's address as a value (#612): an array or struct that is not a scalar
        // operand names its own address as a long immediate — a pointer store `move.l #imm,abs.l`
        // (23FC), also spelled through a (u32) cast; the manifest's relocation slots are empty so
        // the longword is stored absolute.
        uint objectCellAddress = V2Base + 28 + 22;
        uint objectTilesAddress = objectCellAddress + 4;
        RoundTripReport objectAddressReport = Mini(
            [0x23FC, (ushort)(objectTilesAddress >> 16), (ushort)objectTilesAddress,     // map_tiles_ptr = tiles_level_a (move.l #$0000EC0A,$0003B1BC)
             (ushort)(objectCellAddress >> 16), (ushort)objectCellAddress,
             0x23FC, (ushort)(objectTilesAddress >> 16), (ushort)objectTilesAddress,     // map_tiles_ptr = (u32)tiles_level_a (same words)
             (ushort)(objectCellAddress >> 16), (ushort)objectCellAddress,
             0x4E75],                                                                   // rts()
            new byte[] { 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }, [],
            "struct Tile {\n  u8 row[4];\n  u8 pad[4];\n};\n" +
            $"u32 map_tiles_ptr @ {Hex8(objectCellAddress)};\n" +
            $"struct Tile tiles_level_a[2] @ {Hex8(objectTilesAddress)};\n",
            "void f() @ " + miniStart + " {\n  map_tiles_ptr = tiles_level_a;\n  map_tiles_ptr = (u32)tiles_level_a;\n  rts();\n}\n",
            out _);
        Check(objectAddressReport.Equal,
            "a declared object's address is a value (#612): map_tiles_ptr = tiles_level_a (and the (u32) cast) lower to move.l #$imm,$abs.l (23FC + imm.l + abs.l), stored absolute with no relocation slot",
            Mismatch(objectAddressReport));

        // a symbol in a cmpa bound (#612): an address comparison's bound is an address — a placed
        // struct array member or element folds to an abs.l and lowers to cmpa.l #imm,aN (B3FC),
        // never to the memory compare B2F9; a data-register compare of the same member still reads
        // memory (cmp.w abs.l,d0 = B079).
        uint boundArrayAddress = V2Base + 28 + 26;
        uint boundMemberAddress = boundArrayAddress + 12;
        uint boundElementAddress = boundArrayAddress + 16;
        RoundTripReport namedBoundReport = Mini(
            [0x43F9, (ushort)(boundMemberAddress >> 16), (ushort)boundMemberAddress,    // lea(entity_array[3], a1)
             0xB3FC, (ushort)(boundMemberAddress >> 16), (ushort)boundMemberAddress,    // sr = a1 >= entity_array[3].type (cmpa.l #$0003C59A,a1)
             0xB3FC, (ushort)(boundElementAddress >> 16), (ushort)boundElementAddress,  // sr = a1 == entity_array[4] (cmpa.l #$0003C67E-style)
             0xB079, (ushort)(boundMemberAddress >> 16), (ushort)boundMemberAddress,    // sr = d0w >= entity_array[3].type (cmp.w abs.l,d0)
             0x4E75],                                                                  // rts()
            new byte[] { 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6, 0, 7, 0, 8, 0, 9, 0, 10, 0 }, [],
            "struct Entity {\n  u16 type;\n  u16 x;\n};\n" +
            $"struct Entity entity_array[5] @ {Hex8(boundArrayAddress)};\n",
            "void f() @ " + miniStart + " {\n" +
            "  lea(entity_array[3], a1);\n" +
            "  sr = a1 >= entity_array[3].type;\n" +
            "  sr = a1 == entity_array[4];\n" +
            "  sr = d0w >= entity_array[3].type;\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(namedBoundReport.Equal,
            "a named address in a cmpa bound is the long immediate (#612): entity_array[3].type and entity_array[4] lower to cmpa.l #$addr,a1 (B3FC + imm.l), not the word memory compare B2F9; a data-register compare of the field still reads memory (cmp.w abs.l,d0 = B079)",
            Mismatch(namedBoundReport));

        // a bound pointer as a lea destination (#612): the address-register binding names its
        // register, the same one the address term uses — lea(screen_row + 0x500, screen_row) is
        // lea 1280(a1),a1 (43E9 0500).
        RoundTripReport leaDestinationReport = Mini(
            [0x43E9, 0x0500, 0x4E75], [], [], string.Empty,
            "void f(u8* screen_row @ a1) @ " + miniStart + " {\n  lea(screen_row + 0x500, screen_row);\n  rts();\n}\n",
            out _);
        Check(leaDestinationReport.Equal,
            "a bound pointer as lea's destination names its address register (#612): lea(screen_row + 0x500, screen_row) lowers to lea 1280(a1),a1 (43E9 0500)",
            Mismatch(leaDestinationReport));

        RoundTripReport indexRegisterReport = Mini(
            [0x1030, 0x1000, 0x4E75], [], [], string.Empty,
            "void f(u8* p @ a0, u16 i @ d1) @ " + miniStart + " {\n  d0 = p[i];\n  rts();\n}\n",
            out _);
        Check(indexRegisterReport.Equal,
            "a byte pointer indexed by a declared word register is the indexed mode (d8,An,Xn): p[i] is move.b (a0,d1.w),d0b",
            Mismatch(indexRegisterReport));

        uint untilDataAddress = V2Base + 28 + 2;
        RoundTripReport spelledUntilReport = Mini(
            [0x4E75], [0x00, 0x01, 0x00, 0x02, 0xFF, 0xFF], [],
            $"u16 word_list[until 0xFFFFw] @ {Hex8(untilDataAddress)} = {{ 1, 2, 0xFFFF }};\n",
            "void f() @ " + miniStart + " {\n  rts();\n}\n",
            out _);
        Check(spelledUntilReport.Equal && spelledUntilReport.Compiled is { } spelledCompiled &&
              spelledCompiled.DataRegions.Any(region => region.Name == "word_list" && region.Length == 6),
            "a spelled [until S] initializer ends after the matching terminator field (3 words = 6 bytes)",
            Mismatch(spelledUntilReport));

        uint shiftAddress = V2Base + 28 + 8;
        RoundTripReport signedShiftReport = Mini(
            [0xE0F9, (ushort)(shiftAddress >> 16), (ushort)shiftAddress, 0x4E75], [0x00, 0x01], [],
            $"s16 player_x @ {Hex8(shiftAddress)};\n",
            "void f() @ " + miniStart + " {\n  player_x >>= 1;\n  rts();\n}\n",
            out _);
        Check(signedShiftReport.Equal,
            "a declared s16 at memory shifted by 1 is the signed memory shift: player_x >>= 1 is asr.w abs.l",
            Mismatch(signedShiftReport));

        RoundTripReport byteViewReport = Mini(
            [0x102F, 0x0005, 0x122F, 0x0007, 0x4E75], [], [],
            string.Empty,
            "void f(u32 addr @ sp + 4) @ " + miniStart + " {\n" +
            "  u8 addr_b1 @ sp + 5;\n" +
            "  u8 addr_b3 @ sp + 7;\n" +
            "  d0 = addr_b1;\n" +
            "  d1 = addr_b3;\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(byteViewReport.Equal,
            "a byte view inside a parameter is bound at its own offset: addr_b1 @ sp + 5 is move.b 5(sp),d0 and addr_b3 @ sp + 7 is move.b 7(sp),d1",
            Mismatch(byteViewReport));

        RoundTripReport promotedViewReport = Mini(
            [0x102F, 0x0005, 0x4E75], [], [],
            string.Empty,
            "void f(u8 b @ sp + 4) @ " + miniStart + " {\n" +
            "  u8 b_b1 @ sp + 5;\n" +
            "  d0 = b_b1;\n" +
            "  rts();\n" +
            "}\n",
            out _);
        Check(promotedViewReport.Equal,
            "a 1-byte parameter is passed in a 2-byte promoted slot: b @ sp + 4 views its high byte as b_b1 @ sp + 5 (move.b 5(sp),d0)",
            Mismatch(promotedViewReport));

        // ---- the named errors of design §5.5.12, at the statement's (or declaration's) line ----
        string errorBase = Hex8(V2Base + 28);
        var refusals = new (string Declarations, string Statements, string Fragment, string? Kind)[]
        {
            (string.Empty,
             "void f() @ " + errorBase + " {\n  u16 player_x @ d0;\n  sr = d0l == player_x;\n  rts();\n}\n",
             "width mismatch: 'player_x' is 2 bytes (u16), 'd0' is written long (d0l)",
             "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0) @ " + errorBase + " {\n  e->foo = d0w;\n  rts();\n}\n",
             "field 'foo' is not in 'struct Entity'", "compile"),
            ("u16 index @ " + errorBase + ";\n",
             "void f() @ " + errorBase + " {\n  sr = 3 < index;\n  rts();\n}\n",
             "compare a constant on the right: write 'index > 3', not '3 < index'", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  if (sr.zz) goto done;\ndone:\n  rts();\n}\n",
             "unknown condition 'sr.zz'", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  if (sr.x) goto done;\ndone:\n  rts();\n}\n",
             "'sr.x' has no branch condition", "compile"),
            (string.Empty,
             "void f(u16 a @ d0, u16 b @ d0) @ " + errorBase + " {\n  rts();\n}\n",
             "two bindings of one location", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  u16 a @ d0;\n  d0 = a;\n  u16 b @ d0;\n  d0 = a;\n  rts();\n}\n",
             "'d0' has no width: declare it or write d0w", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  u16 bad @ a0;\n  rts();\n}\n",
             "an address register holds an address; declare a pointer or u32", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  enter_frame(a6, -4);\n  u16 big_local @ a6 - 6;\n  leave_frame(a6);\n  rts();\n}\n",
             "is outside the frame", "compile"),
            (string.Empty,
             "void f() uses(nope) @ " + errorBase + " {\n  rts();\n}\n",
             "uses names unknown symbol 'nope'", "compile"),
            (string.Empty,
             "void f(out bool inside @ sr.q) @ " + errorBase + " {\n  rts();\n}\n",
             "flag 'q' does not exist", "compile"),
            (string.Empty,
             "void f(out bool inside @ c) @ " + errorBase + " {\n  rts();\n}\n",
             "'c' is a bare flag letter; a flag placement is written '@ sr.c'", "parse"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  *(u8*)a0 = x;\n  rts();\n}\n",
             "'x' is a flag, not an operand", "compile"),
            (string.Empty,
             "void f(u32 addr @ sp + 4) @ " + errorBase + " {\n  u8 addr_b1 @ sp + 6;\n  rts();\n}\n",
             "'addr_b1' is a byte view of parameter 'addr' but does not fit its bytes", "compile"),
            (string.Empty,
             "void f(u32 addr @ sp + 4) @ " + errorBase + " {\n  u8 addr_b2 @ sp + 9;\n  rts();\n}\n",
             "'addr_b2' is a byte view of parameter 'addr' but does not fit its bytes", "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0) @ " + errorBase + " {\n  e->x = d0l;\n  rts();\n}\n",
             "width mismatch: field 'x' of 'struct Entity' is 2 bytes, the statement is long", "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0) @ " + errorBase + " {\n  d0 = *(u16*)(e + 0x50);\n  rts();\n}\n",
             "offset +0x50 of 'struct Entity' is outside the struct (4 bytes)", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  d0 = 0x1FFb;\n  rts();\n}\n",
             "0x1FFb does not fit 8 bits", "parse"),
            (string.Empty,
             "void f(u16* p @ a0, u16 i @ d1) @ " + errorBase + " {\n  d0 = p[i];\n  rts();\n}\n",
             "the 68000 has no scaled index; write *(u16*)(p + byte_index)", "compile"),
            ("struct Exit {\n  u16 side;\n  u16 x;\n};\nstruct SubScreen {\n  Exit* exits;\n};\n",
             "void f(struct SubScreen* e @ a0) @ " + errorBase + " {\n  d0 = e->exits[0].side;\n  rts();\n}\n",
             "chained pointer access is two instructions", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  d0w = sr.eq;\n  rts();\n}\n",
             "scc's target is a byte", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  d0 = d1;\n  rts();\n}\n",
             "'d0' has no width: declare it or write d0w", "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0) @ " + errorBase + " {\n  d0 = *(u8*)(e->y + 40000);\n  rts();\n}\n",
             "the displacement 40002 is outside -32768..32767", "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0) @ " + errorBase + " {\n  d0 = *(u8*)(e->y + a0 + 1);\n  rts();\n}\n",
             "a field or element address term takes only a constant displacement (no base register, index or pc)", "compile"),
            ("struct Entity {\n  u16 x;\n  u16 y;\n};\n",
             "void f(struct Entity* e @ a0, u16 i @ d1) @ " + errorBase + " {\n  d0 = *(u8*)(e->y + i + 1);\n  rts();\n}\n",
             "a field or element address term takes only a constant displacement (no base register, index or pc)", "compile"),
            ("struct Buf {\n  u8 data[4];\n};\n",
             "void f(struct Buf* p @ a0, u16 i @ d1) @ " + errorBase + " {\n  d0 = *(u8*)(p->data[i] + 200);\n  rts();\n}\n",
             "the indexed displacement 200 is outside -128..127", "compile"),
            (string.Empty,
             "void f() @ " + errorBase + " {\n  d0 = *(u8*)(d0w.y + 1);\n  rts();\n}\n",
             "a field access needs a struct, found 'u16'", "compile"),
            ("u32 map_tiles_ptr @ " + errorBase + ";\n",
             "void f() @ " + errorBase + " {\n  u8 buf[2] @ a6 + 8;\n  map_tiles_ptr = buf;\n  rts();\n}\n",
             "'buf' has no address value: it lives at a6 + 8, not at an absolute address", "compile"),
            ("u32 map_tiles_ptr @ " + errorBase + ";\n",
             "void f(u8* screen_row @ a1) @ " + errorBase + " {\n  lea(screen_row + 0x500, map_tiles_ptr);\n  rts();\n}\n",
             "lea needs an address register (a0..a6 or sp)", "compile"),
            ("struct Empty {\n};\nstruct Empty e @ " + errorBase + ";\n",
             "void f() @ " + errorBase + " {\n  rts();\n}\n",
             "struct 'Empty' has no fields", "parse")
        };
        var refusalFailures = new List<string>();
        var zeroText = new Manifest(V2Base, V2Base + 28, 0, 0, 0, 0, 0, 0, 0, ImmutableArray<uint>.Empty,
            Header(0, 0, 0, 0, 0, 0, 0), [], [], [], [0, 0, 0, 0]);
        foreach ((string refusalDeclarations, string refusalStatements, string fragment, string? kind) in refusals)
        {
            CompileResult refusal = Compiler.Compile(new ProjectDocument(zeroText, refusalDeclarations, refusalStatements, null));
            if (refusal.Ok || refusal.Error is not { } error ||
                error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0 ||
                (kind is not null && error.Kind != kind))
            {
                refusalFailures.Add(fragment + " -> " + (refusal.Error?.Locate() ?? "compiled ok"));
            }
        }

        Check(refusalFailures.Count == 0,
            "the v2 refusals are named errors at their line: width mismatch, unknown field, constant on the left, unknown condition, sr.x, two bindings, alias scope, address-register type, stack slot, uses, flag, bare flag placement and operand, byte view inside/outside a parameter, field width, literal fit, scaled index, chained pointer, scc target, no width",
            string.Join(" | ", refusalFailures));

        // ---- overlap, gap and [until] not found over a literal image -----------------------------
        byte[] imageText = new byte[32];
        var imagePrg = new List<byte>();
        imagePrg.AddRange(Header(8, 0, 0, 0, 0, 0, 0));
        imagePrg.AddRange(imageText[..8]);
        imagePrg.AddRange([0, 0, 0, 0]);
        Manifest imageManifest = Manifest.FromPrg(PrgFile.Parse(imagePrg.ToArray()), V2Base);
        string overlapDeclarations =
            "u8 a_view[4] @ " + errorBase + ";\n" +
            "u8 b_view[4] @ " + Hex8(V2Base + 28 + 2) + ";\n";
        CompileResult overlap = Compiler.Compile(new ProjectDocument(imageManifest, overlapDeclarations,
            "void f() @ " + Hex8(V2Base + 28 + 24) + " {\n  rts();\n}\n", null));
        Check(!overlap.Ok && overlap.Error is { } overlapError &&
              overlapError.Message.Contains("overlaps", StringComparison.Ordinal) &&
              overlapError.Message.Contains("a_view", StringComparison.Ordinal) &&
              overlapError.Message.Contains("b_view", StringComparison.Ordinal) &&
              overlapError.Message.Contains(Hex8(V2Base + 28 + 2), StringComparison.Ordinal),
            "two declarations over one address are an overlap error naming both owners and the address",
            overlap.Error?.Locate() ?? "compiled ok");

        CompileResult gap = Compiler.Compile(new ProjectDocument(imageManifest,
            "u8 a_view[2] @ " + errorBase + ";\n",
            "void f() @ " + Hex8(V2Base + 28 + 4) + " {\n  rts();\n}\n", null));
        Check(!gap.Ok && gap.Error is { } gapError &&
              gapError.Message.Contains("no statement or data declaration covers address " + Hex8(V2Base + 28 + 2), StringComparison.Ordinal),
            "an uncovered byte is the existing gap error naming its address",
            gap.Error?.Locate() ?? "compiled ok");

        CompileResult untilMissing = Compiler.Compile(new ProjectDocument(imageManifest,
            "u8 level_name[until 0xFFb] @ " + errorBase + ";\n",
            "void f() @ " + Hex8(V2Base + 28 + 4) + " {\n  rts();\n}\n", null));
        Check(!untilMissing.Ok && untilMissing.Error is { } untilError &&
              untilError.Message.Contains("the terminator 0xFFb is not in the data at " + errorBase, StringComparison.Ordinal),
            "a [until S] with no terminator before the image end names the address and the terminator",
            untilMissing.Error?.Locate() ?? "compiled ok");
        // ---- rename and retype: every kind, scope-aware, refused by name, store rows lint-clean ----
        Console.WriteLine("12b. rename and retype — parameters, locals, fields, structs, enums, data, labels; store rows");
        var renameDoc = new ProjectDocument(manifest, declarations, statements, null);

        RenameOutcome paramRename = RenamePass.Rename(renameDoc, "command", "sound_command", "v2_entry");
        Check(paramRename.Kind == "parameter" && paramRename.Location == "a6 + 8" && paramRename.Scope == "v2_entry" &&
              paramRename.Project.Statements.Contains("u16 sound_command @ a6 + 8", StringComparison.Ordinal) &&
              paramRename.Project.Statements.Contains("d0 = sound_command;", StringComparison.Ordinal) &&
              RoundTrip.Verify(paramRename.Project).Equal,
            "rename parameter command -> sound_command (scope v2_entry): head, body and equal round trip; store row location a6 + 8",
            paramRename.Location + " scope " + paramRename.Scope);

        RenameOutcome localRename = RenamePass.Rename(paramRename.Project, "frame", "scan_line", "v2_entry");
        Check(localRename.Kind == "variable" && localRename.Location == "d4" && localRename.Scope == "v2_entry" &&
              localRename.Project.Statements.Contains("s16 scan_line @ d4;", StringComparison.Ordinal) &&
              !localRename.Project.Statements.Contains("s16 frame @ d4;", StringComparison.Ordinal) &&
              localRename.Project.Statements.Contains("scan_line += 9;", StringComparison.Ordinal) &&
              RoundTrip.Verify(localRename.Project).Equal,
            "rename local frame -> scan_line (scope v2_entry): a register alias, d4, equal round trip");

        RenameOutcome stackRename = RenamePass.Rename(localRename.Project, "info", "info_bytes", "v2_entry");
        Check(stackRename.Kind == "variable" && stackRename.Location == "a6 - 2" &&
              stackRename.Project.Statements.Contains("u8 info_bytes[2] @ a6 - 2;", StringComparison.Ordinal) &&
              stackRename.Project.Statements.Contains("clr_b(info_bytes[1]);", StringComparison.Ordinal) &&
              RoundTrip.Verify(stackRename.Project).Equal,
            "rename local info -> info_bytes (scope v2_entry): a stack slot a6 - 2, equal round trip");

        RenameOutcome labelRename = RenamePass.Rename(stackRename.Project, "loop_top", "scan_loop", "v2_branch");
        Check(labelRename.Kind == "label" && labelRename.Scope == "v2_branch" &&
              labelRename.Project.Statements.Contains("scan_loop:\n", StringComparison.Ordinal) &&
              labelRename.Project.Statements.Contains("dbranch(d0w, sr.f, scan_loop);", StringComparison.Ordinal) &&
              labelRename.Project.Statements.Contains("if (sr.ne) goto scan_loop;", StringComparison.Ordinal) &&
              RoundTrip.Verify(labelRename.Project).Equal,
            "rename local label loop_top -> scan_loop (scope v2_branch): definition, dbranch and if goto rewritten, equal");

        RenameOutcome fieldRename = RenamePass.Rename(labelRename.Project, "x", "pos_x", "Entity");
        Check(fieldRename.Kind == "field" && fieldRename.Scope == "Entity" && fieldRename.Offset == "0x04" &&
              fieldRename.Location == "field" &&
              fieldRename.Project.Declarations.Contains("struct Entity {\n  u16 type;\n  u16 state;\n  u16 pos_x;", StringComparison.Ordinal) &&
              fieldRename.Project.Declarations.Contains("struct Exit {\n  u16 side;\n  u16 x;", StringComparison.Ordinal) &&
              fieldRename.Project.Statements.Contains("entity->pos_x = d1;", StringComparison.Ordinal) &&
              fieldRename.Project.Statements.Contains("sr = test(entity->pos_x);", StringComparison.Ordinal) &&
              RoundTrip.Verify(fieldRename.Project).Equal,
            "rename field Entity.x -> pos_x (scope Entity, offset 0x04): struct body and every ->use rewritten, struct Exit.x untouched, equal");

        RenameOutcome structRename = RenamePass.Rename(fieldRename.Project, "Entity", "Actor", null);
        Check(structRename.Kind == "struct" &&
              structRename.Project.Declarations.Contains("struct Actor {", StringComparison.Ordinal) &&
              structRename.Project.Declarations.Contains("Actor* next;", StringComparison.Ordinal) &&
              structRename.Project.Statements.Contains("struct Actor* entity @ a0;", StringComparison.Ordinal) &&
              RoundTrip.Verify(structRename.Project).Equal,
            "rename struct Entity -> Actor (no scope): definition, pointer field type and the statement's local type rewritten, equal");

        RenameOutcome dataRename = RenamePass.Rename(structRename.Project, "booking", "sound_request", null);
        Check(dataRename.Kind == "struct" &&
              dataRename.Project.Declarations.Contains("struct SoundBooking sound_request @", StringComparison.Ordinal) &&
              dataRename.Project.Statements.Contains("d1 = sound_request.param;", StringComparison.Ordinal) &&
              RoundTrip.Verify(dataRename.Project).Equal,
            "rename placed struct booking -> sound_request: declaration and member accesses rewritten, equal");

        RenameOutcome constantRename = RenamePass.Rename(dataRename.Project, "ENGINE_MUTED", "ENGINE_SILENT", null);
        Check(constantRename.Kind == "constant" &&
              constantRename.Project.Statements.Contains("big = (u16)ENGINE_SILENT;", StringComparison.Ordinal) &&
              constantRename.Project.Statements.Contains("sound_engine_mode = ENGINE_MUSIC;", StringComparison.Ordinal) &&
              constantRename.Project.Declarations.Contains("ENGINE_SILENT = 0xFF,", StringComparison.Ordinal) &&
              RoundTrip.Verify(constantRename.Project).Equal,
            "rename enum constant ENGINE_MUTED -> ENGINE_SILENT: the cast use and the enum member rewritten, ENGINE_MUSIC untouched, equal");

        RenameOutcome globalLabelRename = RenamePass.Rename(constantRename.Project, "dispatch_target", "dispatch_entry", null);
        Check(globalLabelRename.Kind == "label" &&
              globalLabelRename.Project.Declarations.Contains("label dispatch_entry @", StringComparison.Ordinal) &&
              globalLabelRename.Project.Statements.Contains("goto dispatch_entry;", StringComparison.Ordinal) &&
              RoundTrip.Verify(globalLabelRename.Project).Equal,
            "rename global label dispatch_target -> dispatch_entry: declaration and goto rewritten, equal");

        // ---- #616: a function's second label is a second place — a label row anchors at the label's
        // own address (the compiler's binding, read here from the layout's statement lines), never at
        // the function's entry; the function stays the row's scope.
        static uint LabelPlaceFromLayout(CompileResult compiledResult, string source, string function, string label)
        {
            string[] sourceLines = source.Split('\n');
            int line = 0;
            for (int index = 0; index < sourceLines.Length; index++)
            {
                if (sourceLines[index].TrimEnd('\r') == label + ":")
                {
                    line = index + 1;
                }
            }

            if (line == 0)
            {
                throw new InvalidOperationException($"label '{label}' is not in the fixture source");
            }

            StatementLayout[] laid = compiledResult.Statements.Where(item => item.Function == function)
                .OrderBy(item => item.Address).ToArray();
            StatementLayout? next = laid.FirstOrDefault(item => item.Line > line);
            return next?.Address ?? unchecked(laid[^1].Address + (uint)(laid[^1].Words.Length * 2));
        }

        uint loopTopAddress = LabelPlaceFromLayout(compiled!, statements, "v2_branch", "loop_top");
        uint pxOnAddress = LabelPlaceFromLayout(compiled!, statements, "v2_branch", "px_on");
        uint skipAddress = LabelPlaceFromLayout(compiled!, statements, "v2_branch", "skip");
        RenameOutcome secondLabelRename = RenamePass.Rename(globalLabelRename.Project, "px_on", "px_loop", "v2_branch");
        Check(labelRename.Kind == "label" && labelRename.AnchorAddress == loopTopAddress && labelRename.Scope == "v2_branch" &&
              secondLabelRename.Kind == "label" && secondLabelRename.AnchorAddress == pxOnAddress && secondLabelRename.Scope == "v2_branch" &&
              loopTopAddress != pxOnAddress && loopTopAddress != branchAddress && pxOnAddress != branchAddress &&
              secondLabelRename.Project.Statements.Contains("px_loop:", StringComparison.Ordinal) &&
              RoundTrip.Verify(secondLabelRename.Project).Equal,
            "a local label's row anchors at the label's own address, not the function's (#616): loop_top and px_on of v2_branch are two places, both scope v2_branch",
            $"loop_top {Hex8(labelRename.AnchorAddress)} px_on {Hex8(secondLabelRename.AnchorAddress)} branch {Hex8(branchAddress)}");

        var labelRows = new List<SessionName>
        {
            new(labelRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), labelRename.NewName, labelRename.Kind, "the loop label at its own address", labelRename.Location, labelRename.Scope, labelRename.Offset),
            new(secondLabelRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), secondLabelRename.NewName, secondLabelRename.Kind, "the second label of the same function", secondLabelRename.Location, secondLabelRename.Scope, secondLabelRename.Offset)
        };
        var labelStore = SessionDocument.Empty(SessionStore.IdOf(prg.ToArray()), SessionStore.Sha256Of(prg.ToArray()), "prg") with
        {
            Names = labelRows.ToImmutableArray()
        };
        SessionLint labelLint = SessionStore.Lint(labelStore);
        Check(labelLint.Clean && labelRows.All(row => row.Kind == "label" && row.Scope == "v2_branch" && row.Location.Length == 0) &&
              labelRows[0].Address != labelRows[1].Address,
            "two label rows of one function (scan_loop and px_loop at their own addresses, scope v2_branch) lint clean",
            string.Join(" | ", labelLint.Flagged.Select(flag => flag.Name + ": " + flag.Reason)));

        var labelClashStore = labelStore with
        {
            Names = [.. labelStore.Names,
                new SessionName(labelRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "scan_loop_alias", "label", "a second name for the same label place", "", "v2_branch")]
        };
        SessionLint labelClashLint = SessionStore.Lint(labelClashStore);
        Check(!labelClashLint.Clean && labelClashLint.Flagged.Any(flag => flag.Reason.Contains("address already named 'scan_loop'", StringComparison.Ordinal)),
            "a second label name at the same label place is still flagged against the first: the place key is not widened",
            string.Join(" | ", labelClashLint.Flagged.Select(flag => flag.Name + ": " + flag.Reason)));

        var renameFailures = new List<string>();
        foreach ((string old, string fresh, string? renameScope, string fragment) in new (string, string, string?, string)[]
                 {
                     ("no_such_name", "whatever", null, "no function, data declaration, struct"),
                     ("x", "pos_z", null, "more than one struct"),
                     ("command", "if", "v2_entry", "not a usable identifier"),
                     ("command", "booking", "v2_entry", "already a global symbol"),
                     ("command", "frame", "v2_entry", "already a local")
                 })
        {
            try
            {
                RenamePass.Rename(renameDoc, old, fresh, renameScope);
                renameFailures.Add($"{old}->{fresh}: accepted");
            }
            catch (ReverseCException error)
            {
                if (error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0)
                {
                    renameFailures.Add($"{old}->{fresh}: {error.Message}");
                }
            }
        }

        Check(renameFailures.Count == 0,
            "rename refusals are named: unknown name, ambiguous field across structs, reserved new name, new name taken globally or locally",
            string.Join(" | ", renameFailures));

        // the store rows the outcomes produce pass the lint, and a second name at one place is flagged
        var renameRows = new List<SessionName>
        {
            new(paramRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "sound_command", paramRename.Kind, "call site passes a command word", paramRename.Location, paramRename.Scope, paramRename.Offset),
            new(localRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "scan_line", localRename.Kind, "the line accumulator", localRename.Location, localRename.Scope, localRename.Offset),
            new(fieldRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "pos_x", fieldRename.Kind, "field at offset 0x04", fieldRename.Location, fieldRename.Scope, fieldRename.Offset),
            new(structRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "Actor", structRename.Kind, "the struct definition", structRename.Location, structRename.Scope, structRename.Offset),
            new(globalLabelRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "dispatch_entry", globalLabelRename.Kind, "the label declared here", globalLabelRename.Location, globalLabelRename.Scope, globalLabelRename.Offset)
        };
        var renameStore = SessionDocument.Empty(
            SessionStore.IdOf(prg.ToArray()), SessionStore.Sha256Of(prg.ToArray()), "prg") with
        {
            Names = renameRows.ToImmutableArray()
        };
        SessionLint renameLint = SessionStore.Lint(renameStore);
        Check(renameLint.Clean && renameRows.All(row => row.Kind is "parameter" or "variable" or "field" or "struct" or "label"),
            "the store rows for variables and parameters at register/stack placements, struct fields (scope + hex offset), structs and labels lint clean",
            string.Join(" | ", renameLint.Flagged.Select(flag => flag.Name + ": " + flag.Reason)));

        var clashStore = renameStore with
        {
            Names = [.. renameStore.Names,
                new SessionName(paramRename.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), "other_command", "parameter", "another name for the same slot", "a6 + 8", "v2_entry")]
        };
        SessionLint clashLint = SessionStore.Lint(clashStore);
        Check(!clashLint.Clean && clashLint.Flagged.Any(flag => flag.Reason.Contains("location 'a6 + 8' already named 'sound_command'", StringComparison.Ordinal)),
            "a second parameter at the same stack placement is flagged against the first name",
            string.Join(" | ", clashLint.Flagged.Select(flag => flag.Reason)));

        var badLocationStore = renameStore with
        {
            Names = [.. renameStore.Names, new SessionName("00020000", "odd_name", "variable", "fact", "q9", "f")]
        };
        Check(!SessionStore.Lint(badLocationStore).Clean,
            "a location that is neither register, stack slot nor field is flagged");

        // ---- retype: scalar, split view, struct view, spelled-byte refusal, cast rewrites ----------------
        Console.WriteLine("12c. retype — typed scalars and structs, view splitting, cast rewrites, equal round trip");

        string residueAddress = Hex8(dataAddress + 25);
        RetypeOutcome residueRetype = RenamePass.Retype(renameDoc, dataAddress + 25, "residue_word", ReverseCType.U16, null, 1, 0, 0);
        Check(residueRetype.Kind == "variable" && residueRetype.Extent == 2 &&
              residueRetype.Project.Declarations.Contains("u16 residue_word @ " + residueAddress + ";", StringComparison.Ordinal) &&
              !residueRetype.Project.Declarations.Contains("u8 residue[2]", StringComparison.Ordinal) &&
              RoundTrip.Verify(residueRetype.Project).Equal,
            "retype a u8 view's bytes to a u16 scalar (residue -> residue_word): declaration replaced, equal round trip");

        string titleAddress = Hex8(dataAddress + 13);
        RetypeOutcome splitRetype = RenamePass.Retype(renameDoc, dataAddress + 13, "title_word", ReverseCType.U16, null, 1, 0, 0);
        Check(splitRetype.Kind == "variable" && splitRetype.Extent == 2 &&
              splitRetype.Project.Declarations.Contains("u8 level_name[1] @ " + Hex8(dataAddress + 12) + ";", StringComparison.Ordinal) &&
              splitRetype.Project.Declarations.Contains("u16 title_word @ " + titleAddress + ";", StringComparison.Ordinal) &&
              RoundTrip.Verify(splitRetype.Project).Equal,
            "retype inside a [until S] view splits it: the leading byte stays u8 level_name[1], the word becomes title_word, equal");

        RetypeOutcome structRetype = RenamePass.Retype(renameDoc, dataAddress + 15, "first_exit", null, "Exit", 1, 0, 0);
        Check(structRetype.Kind == "struct" && structRetype.Extent == 4 &&
              structRetype.Project.Declarations.Contains("struct Exit first_exit @ " + Hex8(dataAddress + 15) + ";", StringComparison.Ordinal) &&
              structRetype.Project.Declarations.Contains("u8 d_" + (dataAddress + 19).ToString("X8", CultureInfo.InvariantCulture) + "[6] @ " + Hex8(dataAddress + 19) + ";", StringComparison.Ordinal) &&
              RoundTrip.Verify(structRetype.Project).Equal,
            "retype a struct array's first element to struct Exit first_exit: the view splits around it, equal");

        var retypeFailures = new List<string>();
        foreach ((uint retypeAddress, string retypeName, string fragment) in new (uint, string, string)[]
                 {
                     (dataAddress + 37, "palette_one", "spells its bytes"),
                     (dataAddress + 63, "past_end_word", "outside the declaration"),
                     (dataAddress + 300, "nowhere_word", "no placed data declaration"),
                     (dataAddress + 25, "residue", "already exists")
                 })
        {
            try
            {
                RenamePass.Retype(renameDoc, retypeAddress, retypeName, ReverseCType.U16, null, 1, 0, 0);
                retypeFailures.Add($"{retypeName}: accepted");
            }
            catch (ReverseCException error)
            {
                if (error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0)
                {
                    retypeFailures.Add($"{retypeName}: {error.Message}");
                }
            }
        }

        Check(retypeFailures.Count == 0,
            "retype refusals are named: spelled initializer, region larger than the covering view, address outside every declaration, existing name",
            string.Join(" | ", retypeFailures));

        // a struct retype rewrites the casts at its exact field offsets (player.x / player.y)
        uint structDataAddress = V2Base + 28 + 14;
        var structWords = new List<ushort>
        {
            0x3039, (ushort)(structDataAddress >> 16), (ushort)structDataAddress,
            0x33C1, (ushort)(structDataAddress >> 16), (ushort)structDataAddress,
            0x4E75
        };
        var structText = new byte[structWords.Count * 2];
        for (int i = 0; i < structWords.Count; i++)
        {
            structText[i * 2] = (byte)(structWords[i] >> 8);
            structText[i * 2 + 1] = (byte)(structWords[i] & 0xFF);
        }

        var structPrg = new List<byte>();
        structPrg.AddRange(Header(structText.Length, 8, 0, 0, 0, 0, 0));
        structPrg.AddRange(structText);
        structPrg.AddRange(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        structPrg.AddRange([0, 0, 0, 0]);
        Manifest structManifest = Manifest.FromPrg(PrgFile.Parse(structPrg.ToArray()), V2Base);
        string structDeclarations =
            "struct Actor {\n  u16 x;\n  u16 y;\n};\n" +
            "u8 actor_bytes[8] @ " + Hex8(structDataAddress) + ";\n";
        string structStatements =
            "void f() @ " + miniStart + " {\n" +
            "  d0 = *(u16*)actor_bytes;\n" +
            "  *(u16*)actor_bytes = d1;\n" +
            "  rts();\n}\n";
        var structDoc = new ProjectDocument(structManifest, structDeclarations, structStatements, null);
        Check(RoundTrip.Verify(structDoc).Equal, "the struct-retype fixture round-trips before the retype", Mismatch(RoundTrip.Verify(structDoc)));
        RetypeOutcome actorRetype = RenamePass.Retype(structDoc, structDataAddress, "player", null, "Actor", 1, 0, 0);
        Check(actorRetype.Kind == "struct" && actorRetype.Extent == 4 &&
              actorRetype.Project.Statements.Contains("d0 = player.x;", StringComparison.Ordinal) &&
              actorRetype.Project.Statements.Contains("player.x = d1;", StringComparison.Ordinal) &&
              RoundTrip.Verify(actorRetype.Project).Equal,
            "retype bytes to struct Actor player rewrites the casts at its field offsets: *(u16*)actor_bytes -> player.x, equal",
            actorRetype.Project.Statements);

        // ---- the CLI verbs: rename, retype, compile --verify, store --lint ---------------------------
        string projectDirectory = Path.Combine(Path.GetTempPath(), "reverse-c-rename-fixture");
        if (Directory.Exists(projectDirectory))
        {
            Directory.Delete(projectDirectory, recursive: true);
        }

        Directory.CreateDirectory(Path.Combine(projectDirectory, "decl"));
        Directory.CreateDirectory(Path.Combine(projectDirectory, "src"));
        var manifestJson = new JsonOut();
        manifestJson.BeginObject();
        manifest.Write(manifestJson);
        manifestJson.EndObject();
        File.WriteAllText(Path.Combine(projectDirectory, "project.json"), manifestJson.ToString());
        File.WriteAllText(Path.Combine(projectDirectory, "decl", "declarations.c"), declarations);
        File.WriteAllText(Path.Combine(projectDirectory, "src", "statements.c"), statements);
        string storePath = Path.Combine(Path.GetTempPath(), "reverse-c-store-fixture");
        if (Directory.Exists(storePath))
        {
            Directory.Delete(storePath, recursive: true);
        }

        string renameOutput = RunCli($"rename {projectDirectory} v2_tbd v2_unknown", out int renameExit);
        string retypeOutput = RunCli($"retype {projectDirectory} --address {Hex8(dataAddress + 25)} --name residue_word --type u16 --store {storePath} --evidence fixture", out int retypeExit);
        string verifyOutput = RunCli($"compile --verify {projectDirectory}", out int verifyExit);
        string lintOutput = RunCli($"session --store {storePath} --lint", out int lintExit);
        Check(renameExit == 0 && renameOutput.Contains("\"verb\":\"rename\"", StringComparison.Ordinal) &&
              renameOutput.Contains("\"equal\":true", StringComparison.Ordinal) &&
              retypeExit == 0 && retypeOutput.Contains("\"verb\":\"retype\"", StringComparison.Ordinal) &&
              retypeOutput.Contains("\"equal\":true", StringComparison.Ordinal) &&
              verifyExit == 0 && verifyOutput.Contains("\"equal\":true", StringComparison.Ordinal) &&
              lintExit == 0 && lintOutput.Contains("\"clean\":true", StringComparison.Ordinal) &&
              File.ReadAllText(Path.Combine(projectDirectory, "src", "statements.c")).Contains("void v2_unknown(TBD)", StringComparison.Ordinal),
            "CLI rename then retype in a project directory keep compile --verify equal true, and session --store --lint is clean (exit 0)",
            $"rename {renameExit}: {renameOutput} | retype {retypeExit}: {retypeOutput} | verify {verifyExit}: {verifyOutput[..Math.Min(120, verifyOutput.Length)]} | lint {lintExit}: {lintOutput}");

        // ---- #616: the CLI's second --store rename of one function records its own row at the label's address,
        // and a refused store (or a missing --evidence) leaves the project byte-identical ----
        byte[] cliStoreBytes = [.. manifest.HeaderBytes, .. manifest.OriginalText, .. manifest.OriginalData, .. manifest.OriginalSymbols, .. manifest.OriginalRelocations];
        string cliStoreDocumentPath = SessionStore.PathOf(storePath, SessionStore.IdOf(cliStoreBytes));
        string loopKey = loopTopAddress.ToString("X8", CultureInfo.InvariantCulture);
        string pxKey = pxOnAddress.ToString("X8", CultureInfo.InvariantCulture);
        string loopLabelOutput = RunCli($"rename {projectDirectory} loop_top scan_loop --scope v2_branch --store {storePath} --evidence loop-label", out int loopLabelExit);
        string pxLabelOutput = RunCli($"rename {projectDirectory} px_on px_loop --scope v2_branch --store {storePath} --evidence branch-label", out int pxLabelExit);
        string labelStoreLintOutput = RunCli($"session --store {storePath} --lint", out int labelStoreLintExit);
        string cliDocumentText = File.ReadAllText(cliStoreDocumentPath);
        Check(loopLabelExit == 0 && pxLabelExit == 0 && labelStoreLintExit == 0 &&
              loopLabelOutput.Contains("\"store\":\"saved\"", StringComparison.Ordinal) &&
              pxLabelOutput.Contains("\"store\":\"saved\"", StringComparison.Ordinal) &&
              loopLabelOutput.Contains("\"address\":\"" + Hex8(loopTopAddress) + "\"", StringComparison.Ordinal) &&
              pxLabelOutput.Contains("\"address\":\"" + Hex8(pxOnAddress) + "\"", StringComparison.Ordinal) &&
              cliDocumentText.Contains("\"address\":\"" + loopKey + "\",\"name\":\"scan_loop\"", StringComparison.Ordinal) &&
              cliDocumentText.Contains("\"address\":\"" + pxKey + "\",\"name\":\"px_loop\"", StringComparison.Ordinal) &&
              labelStoreLintOutput.Contains("\"clean\":true", StringComparison.Ordinal),
            "CLI rename --store records a function's second label row at its own address and prints store saved; the store lints clean with both label rows",
            $"loop {loopLabelExit}: {loopLabelOutput} | px {pxLabelExit}: {pxLabelOutput} | lint {labelStoreLintExit}: {labelStoreLintOutput}");

        SessionDocument cliDocument = SessionStore.Parse(cliDocumentText);
        SessionStore.Save(storePath, cliDocument with
        {
            Names = [.. cliDocument.Names,
                new SessionName(skipAddress.ToString("X8", CultureInfo.InvariantCulture), "skip_placeholder", "label", "a name that already holds this label place", "", "v2_branch")]
        });
        string beforeRefusal = File.ReadAllText(Path.Combine(projectDirectory, "src", "statements.c"));
        string refusedStore = RunCli($"rename {projectDirectory} skip skip_again --scope v2_branch --store {storePath} --evidence clash", out int refusedStoreExit);
        string afterRefusal = File.ReadAllText(Path.Combine(projectDirectory, "src", "statements.c"));
        Check(refusedStoreExit == 1 && refusedStore.Contains("\"ok\":false", StringComparison.Ordinal) &&
              refusedStore.Contains("the store already names " + skipAddress.ToString("X8", CultureInfo.InvariantCulture) + " 'skip_placeholder'", StringComparison.Ordinal) &&
              beforeRefusal == afterRefusal && beforeRefusal.Contains("skip:", StringComparison.Ordinal) &&
              !afterRefusal.Contains("skip_again", StringComparison.Ordinal),
            "a CLI rename whose --store refuses exits 1 and leaves the project byte-identical: the row is recorded before the project is written (#616)",
            refusedStore + " | changed=" + (beforeRefusal != afterRefusal));

        string refusedEvidence = RunCli($"rename {projectDirectory} skip skip_again --scope v2_branch --store {storePath}", out int refusedEvidenceExit);
        string afterEvidence = File.ReadAllText(Path.Combine(projectDirectory, "src", "statements.c"));
        Check(refusedEvidenceExit == 1 && refusedEvidence.Contains("needs its evidence", StringComparison.Ordinal) && afterEvidence == beforeRefusal,
            "a CLI rename --store without --evidence exits 1 and leaves the project byte-identical",
            refusedEvidence + " | changed=" + (afterEvidence != beforeRefusal));

        string unknownRename = RunCli($"rename {projectDirectory} no_such_name whatever", out int unknownExit);
        string ambiguousRename = RunCli($"rename {projectDirectory} x pos_z", out int ambiguousExit);
        Check(unknownExit == 1 && unknownRename.Contains("\"ok\":false", StringComparison.Ordinal) &&
              unknownRename.Contains("no function, data declaration", StringComparison.Ordinal) &&
              ambiguousExit == 1 && ambiguousRename.Contains("more than one struct", StringComparison.Ordinal),
            "CLI rename refuses an unknown name and an ambiguous field with ok:false and exit 1",
            unknownRename + " | " + ambiguousRename);

        // ---- #606: the document a project's names land in — the image's own or the one it was derived from --
        Console.WriteLine("12d. the store document a project's names land in (#606): --derive, the derived claim, the ambiguity");

        byte[] projectBytes = [.. manifest.HeaderBytes, .. manifest.OriginalText, .. manifest.OriginalData, .. manifest.OriginalSymbols, .. manifest.OriginalRelocations];
        string projectImageId = SessionStore.IdOf(projectBytes);
        string projectImageSha = SessionStore.Sha256Of(projectBytes);
        string derivedStore = Path.Combine(Path.GetTempPath(), "reverse-c-derive-store-fixture");
        if (Directory.Exists(derivedStore))
        {
            Directory.Delete(derivedStore, recursive: true);
        }

        string derivedDiskPath = Path.Combine(Path.GetTempPath(), "reverse-c-derive-disk.st");
        File.WriteAllBytes(derivedDiskPath, new byte[80 * 2 * 9 * 512]);
        string derivedFilePath = Path.Combine(Path.GetTempPath(), "reverse-c-derive-project.prg");
        File.WriteAllBytes(derivedFilePath, projectBytes);
        string derivedDiskId = SessionStore.IdOf(File.ReadAllBytes(derivedDiskPath));

        string deriveOutput = RunCli($"session {derivedDiskPath} --store {derivedStore} --derive {derivedFilePath}", out int deriveExit);
        string deriveAgain = RunCli($"session {derivedDiskPath} --store {derivedStore} --derive {derivedFilePath}", out int deriveAgainExit);
        string derivedDocumentPath = SessionStore.PathOf(derivedStore, derivedDiskId);
        using (JsonDocument document = JsonDocument.Parse(deriveOutput))
        {
            JsonElement root = document.RootElement;
            JsonElement row = root.GetProperty("derived")[0];
            Check(deriveExit == 0 && root.GetProperty("ok").GetBoolean() && root.GetProperty("action").GetString() == "derive" &&
                  root.GetProperty("added").GetInt32() == 1 && row.GetProperty("id").GetString() == projectImageId &&
                  row.GetProperty("sha256").GetString() == projectImageSha && row.GetProperty("bytes").GetInt32() == projectBytes.Length &&
                  deriveAgainExit == 0 && deriveAgain.Contains("\"added\":0", StringComparison.Ordinal) &&
                  File.Exists(derivedDocumentPath),
                "CLI session --derive records the derived image's id, sha256 and byte count in the image's document; a second run adds nothing",
                deriveOutput);
        }

        string derivedRename = RunCli($"rename {projectDirectory} v2_unknown v2_renamed --store {derivedStore} --evidence derived-image-row", out int derivedRenameExit);
        Check(derivedRenameExit == 0 && derivedRename.Contains("\"store\":\"saved\"", StringComparison.Ordinal) &&
              File.ReadAllText(derivedDocumentPath).Contains("\"name\":\"v2_renamed\"", StringComparison.Ordinal) &&
              !File.Exists(SessionStore.PathOf(derivedStore, projectImageId)),
            "CLI rename --store lands the row in the document that claims the project's bytes as a derived image, not in a document keyed by the project's bytes",
            derivedRename + " | " + derivedStore);

        string secondDocumentPath = SessionStore.PathOf(derivedStore, "cafebabe12345678");
        string secondDocument =
            "{\"schema\":\"the-st/analysis/1\",\"image\":{\"id\":\"cafebabe12345678\",\"sha256\":\"" + new string('a', 64) + "\",\"format\":\"st\"}," +
            "\"derived\":[{\"id\":\"" + projectImageId + "\",\"sha256\":\"" + projectImageSha + "\",\"bytes\":" + projectBytes.Length.ToString(CultureInfo.InvariantCulture) + "}]," +
            "\"names\":[],\"comments\":[],\"labels\":[],\"findings\":[],\"notes\":[],\"phases\":[]}\n";
        File.WriteAllText(secondDocumentPath, secondDocument);
        string claimedTwice = RunCli($"rename {projectDirectory} v2_renamed v2_twice --store {derivedStore} --evidence second-claim", out int claimedTwiceExit);
        Check(claimedTwiceExit == 1 && claimedTwice.Contains("\"ok\":false", StringComparison.Ordinal) &&
              claimedTwice.Contains("more than one document", StringComparison.Ordinal) &&
              claimedTwice.Contains(derivedDiskId, StringComparison.Ordinal) && claimedTwice.Contains("cafebabe12345678", StringComparison.Ordinal),
            "CLI rename refuses a project whose bytes two documents claim, naming both documents",
            claimedTwice);
        File.Delete(secondDocumentPath);

        var derivedBadStore = SessionDocument.Empty(derivedDiskId, "", "st") with
        {
            Derived = [new SessionDerived("short", new string('b', 64), 10)]
        };
        var derivedTwiceStore = SessionDocument.Empty(derivedDiskId, "", "st") with
        {
            Derived = [new SessionDerived(projectImageId, projectImageSha, 10), new SessionDerived(projectImageId, projectImageSha, 10)]
        };
        SessionLint derivedBadLint = SessionStore.Lint(derivedBadStore);
        SessionLint derivedTwiceLint = SessionStore.Lint(derivedTwiceStore);
        Check(!derivedBadLint.Clean && derivedBadLint.Flagged.Any(flag => flag.Reason.Contains("16-hex id and its 64-hex sha256", StringComparison.Ordinal)) &&
              !derivedTwiceLint.Clean && derivedTwiceLint.Flagged.Any(flag => flag.Reason.Contains("listed twice", StringComparison.Ordinal)),
            "the lint flags a derived row without its 16-hex id and 64-hex sha256, and the same derived image twice",
            string.Join(" | ", derivedBadLint.Flagged.Concat(derivedTwiceLint.Flagged).Select(flag => flag.Name + ": " + flag.Reason)));
    }

    // =========================================================================================
    // 11. the frameless function (#604): sp-relative parameters at their entry slot
    // =========================================================================================
    static void SpRelativeSection()
    {
        Console.WriteLine("11. the frameless function (#604) — sp-relative parameters named at their entry slot and rebased as sp moves");

        static int? Delta(params ushort[] words)
        {
            byte[] bytes = WordsToBytes(words);
            Instruction? instruction = InstructionReader.Read(bytes, 0, 0);
            return instruction is null ? int.MinValue : Lowerer.StackDeltaChange(instruction);
        }

        Check(Delta(0x2F03) == -4 && Delta(0x261F) == 4 && Delta(0x548F) == 2 && Delta(0x4FEF, 0xFFFC) == -4 &&
              Delta(0x48E7, 0x7FFF) == -60 && Delta(0x4EB9, 0x0001, 0x0000) == 0 && Delta(0x4E75) == 0 &&
              Delta(0x4E5E) is null,
            "the sp rule: push -4, pop +4, addq.l #2,sp +2, lea -4(sp),sp -4, movem.l d0-d7/a0-a6,-(sp) -60, jsr and rts 0; unlk a6 unknown (null)",
            $"push {Delta(0x2F03)}, pop {Delta(0x261F)}, addq {Delta(0x548F)}, lea {Delta(0x4FEF, 0xFFFC)}, movem {Delta(0x48E7, 0x7FFF)}, jsr {Delta(0x4EB9, 0x0001, 0x0000)}, rts {Delta(0x4E75)}, unlk {Delta(0x4E5E)?.ToString() ?? "null"}");

        ushort[] spWords = [0x2F03, 0x302F, 0x0008, 0x3F40, 0x000C, 0x261F, 0x4E75];
        byte[] spText = WordsToBytes(spWords);
        var spManifest = new Manifest(Base, Base + 28, spText.Length, 0, 0, 0, 0, 0, 0,
            ImmutableArray<uint>.Empty, Header(spText.Length, 0, 0, 0, 0, 0, 0), spText, [], [], [0, 0, 0, 0]);
        string spStatements =
            "u16 f_sp(u16 arg_04 @ sp + 4, out u16 arg_08 @ sp + 8) @ 0x0001001C {\n" +
            "  push(d3l);\n" +
            "  d0 = arg_04;\n" +
            "  arg_08 = d0w;\n" +
            "  pop(d3l);\n" +
            "  rts();\n" +
            "}\n";
        CompileResult spCompiled = Compiler.Compile(new ProjectDocument(spManifest, string.Empty, spStatements, null));
        ushort[] spActual = spCompiled.Ok ? spCompiled.Text.Chunk(2).Select(pair => (ushort)((pair[0] << 8) | pair[1])).ToArray() : [];
        Check(spCompiled.Ok && spActual.SequenceEqual(spWords),
            "a frameless function's sp-relative parameters lower to (entry offset - current sp delta): after push(d3l) the slot at sp + 4 is 8(sp) and sp + 8 is 12(sp) — 2F03 302F 0008 3F40 000C 261F 4E75",
            spCompiled.Ok ? string.Join(" ", spActual.Select(word => word.ToString("X4", CultureInfo.InvariantCulture))) : spCompiled.Error?.Locate() ?? string.Empty);

        var spRefusals = new (string Statements, string Fragment)[]
        {
            ("void f_bad(u16 bad @ sp + 2) @ 0x0001001C {\n  rts();\n}\n", "overlaps the return address frame"),
            ("void f_unk(u16 arg_04 @ sp + 4) @ 0x0001001C {\n  enter_frame(a6, -4);\n  leave_frame(a6);\n  d0 = arg_04;\n  rts();\n}\n", "not known at this line")
        };
        var spRefusalErrors = new List<string>();
        var spEmpty = new Manifest(Base, Base + 28, 0x40, 0, 0, 0, 0, 0, 0, ImmutableArray<uint>.Empty,
            Header(0, 0, 0, 0, 0, 0, 0), [], [], [], [0, 0, 0, 0]);
        foreach ((string statements, string fragment) in spRefusals)
        {
            CompileResult refusal = Compiler.Compile(new ProjectDocument(spEmpty, string.Empty, statements, null));
            if (refusal.Ok || refusal.Error is null || refusal.Error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0)
            {
                spRefusalErrors.Add(fragment + " -> " + (refusal.Ok ? "compiled ok" : refusal.Error?.Locate() ?? string.Empty));
            }
        }

        Check(spRefusalErrors.Count == 0,
            "an sp slot overlapping the return address frame (sp + 2) is refused, and an sp-relative parameter used after an unknown sp adjustment (unlk) is refused at its line",
            string.Join(" | ", spRefusalErrors));

        ushort[] spRunWords = [0x2F03, 0x2F02, 0x262F, 0x000E, 0x342F, 0x000C, 0x3F02, 0x548F, 0x3F42, 0x000C, 0x241F, 0x261F, 0x4E75];
        byte[] spRom = WordsToBytes(spRunWords);
        SymbolTable spSymbols = SymbolTable.Load("0x00010000 T sp_frameless\n");
        DecompiledProject spDecompiled = Decompiler.DecompileRom(spRom, 0x00010000, spSymbols);
        string spBody = spDecompiled.Statements;
        bool spNamed = spBody.Contains("inout u16 arg_04 @ sp + 4", StringComparison.Ordinal) &&
                       spBody.Contains("u32 arg_06 @ sp + 6;", StringComparison.Ordinal) &&
                       spBody.Contains("d3 = arg_06;", StringComparison.Ordinal) &&
                       spBody.Contains("d2 = arg_04;", StringComparison.Ordinal) &&
                       spBody.Contains("arg_04 = d2;", StringComparison.Ordinal) &&
                       spBody.Contains("sp += 2;", StringComparison.Ordinal);
        RoundTripReport spReport = RoundTrip.Verify(spDecompiled);
        Check(spNamed && spReport.Equal,
            "the emitter names a frameless function's arguments at their entry slot (inout u16 arg_04 @ sp + 4 in the head, the read-only u32 arg_06 @ sp + 6 local, d2 = arg_04, arg_04 = d2 after sp += 2) and the ROM round-trips equal",
            string.Join(" | ", spBody.Split('\n').Where(line => line.Contains("arg_", StringComparison.Ordinal)).Select(line => line.Trim())));

        ushort[] spUnknownWords = [0x2F03, 0x302F, 0x000A, 0x4E5E, 0x302F, 0x000A, 0x251F, 0x4E75];
        byte[] spUnknownRom = WordsToBytes(spUnknownWords);
        DecompiledProject spUnknown = Decompiler.DecompileRom(spUnknownRom, 0x00010000, SymbolTable.Load("0x00010000 T sp_unknown\n"));
        RoundTripReport spUnknownReport = RoundTrip.Verify(spUnknown);
        string[] spUnknownLines = spUnknown.Statements.Split('\n');
        int namedBefore = Array.FindIndex(spUnknownLines, line => line.Contains("d0 = arg_06;", StringComparison.Ordinal));
        int rawAfter = Array.FindIndex(spUnknownLines, line => line.Contains("d0 = *(u16*)(sp + 0x0A);", StringComparison.Ordinal));
        Check(namedBefore >= 0 && rawAfter > namedBefore && spUnknownReport.Equal,
            "after an unlk a6 the stack offset is unknown: the same 10(sp) access is named before it (d0 = arg_06) and stays raw after it — and the ROM still round-trips equal",
            string.Join(" | ", spUnknownLines.Where(line => line.Contains("sp +", StringComparison.Ordinal) || line.Contains("arg_", StringComparison.Ordinal)).Select(line => line.Trim())));

        // #724: the block after an rts is entered by a branch at its own delta, not the delta the
        // listing walk carries through the pops and the rts into it: the emitter names the slot at
        // the path offset (4) and the compiler lowers it back to 12(sp), so the ROM round-trips equal.
        ushort[] spAfterRtsWords = [0x2F02, 0x2F03, 0x302F, 0x000C, 0x4A00, 0x6706, 0x261F, 0x241F, 0x4E75, 0x302F, 0x000C, 0x241F, 0x261F, 0x4E75];
        byte[] spAfterRtsRom = WordsToBytes(spAfterRtsWords);
        DecompiledProject spAfterRts = Decompiler.DecompileRom(spAfterRtsRom, 0x00010000, SymbolTable.Load("0x00010000 T sp_after_rts\n"));
        RoundTripReport spAfterRtsReport = RoundTrip.Verify(spAfterRts);
        string[] spAfterRtsLines = spAfterRts.Statements.Split('\n');
        bool afterRtsNamed = spAfterRtsLines.Any(line => line.Contains("u16 arg_04 @ sp + 4;", StringComparison.Ordinal)) &&
                             spAfterRtsLines.Any(line => line.Contains("d0 = arg_04;  // 0x00010012  move.w 12(sp),d0", StringComparison.Ordinal)) &&
                             !spAfterRtsLines.Any(line => line.Contains("arg_0c", StringComparison.Ordinal)) &&
                             spAfterRtsReport.Equal;
        Check(afterRtsNamed,
            "after an rts the branch's own delta decides (#724): the block reached by beq.s at -8 names the slot at 12(sp) as u16 arg_04 @ sp + 4 (the listing walk carries 0 through the two pops and the rts and would say arg_0c), and the ROM round-trips equal",
            string.Join(" | ", spAfterRtsLines.Where(line => line.Contains("sp +", StringComparison.Ordinal) || line.Contains("arg_", StringComparison.Ordinal)).Select(line => line.Trim())));

        // #729: a block inside a run whose only entry comes from another run takes the caller's
        // offset. A shared tail: function A pushes and branches at -4 into function B's interior
        // label; B's own head is its own frame (base 0), so the access at 8(sp) is entry offset 4.
        ushort[] spSharedWords =
        [
            0x2F02, 0x6004,                       // 0x10000  move.l d2,-(sp); bra.s $10008
            0x4A00, 0x4E75,                       // 0x10004  tst.b d0; rts    (tail_b's own head and body)
            0x302F, 0x0008, 0x4E75                // 0x10008  move.w 8(sp),d0; rts   (the block after the rts)
        ];
        byte[] spSharedRom = WordsToBytes(spSharedWords);
        DecompiledProject spShared = Decompiler.DecompileRom(spSharedRom, 0x00010000,
            SymbolTable.Load("0x00010000 T tail_a\n0x00010004 T tail_b\n"));
        RoundTripReport spSharedReport = RoundTrip.Verify(spShared);
        string[] spSharedLines = spShared.Statements.Split('\n');
        bool sharedNamed = spSharedLines.Any(line => line.Contains("u16 arg_04 @ sp + 4;", StringComparison.Ordinal)) &&
                           spSharedLines.Any(line => line.Contains("d0 = arg_04;  // 0x00010008  move.w 8(sp),d0", StringComparison.Ordinal)) &&
                           spSharedReport.Equal;
        Check(sharedNamed,
            "a shared tail's interior block takes the caller's offset (#729): tail_a branches at -4 into tail_b's label and the access at 8(sp) there is named u16 arg_04 @ sp + 4, and the ROM round-trips equal",
            string.Join(" | ", spSharedLines.Where(line => line.Contains("sp +", StringComparison.Ordinal) || line.Contains("arg_", StringComparison.Ordinal) || line.Contains("goto", StringComparison.Ordinal)).Select(line => line.Trim())));

        // #729: a continuation. cont_a pushes (-4) and branches to the head of the run past the
        // gap (0x10012, so cont_a_cont with base -4); on the other path it pushes again (-8) and
        // branches into that run's interior after its rts. The interior access at 10(sp) is
        // head-relative: value -8 minus base -4 is -4, so the slot is 10 - 4 = 6, not 2.
        ushort[] spContinuationWords =
        [
            0x2F02, 0x302F, 0x0008, 0x4A00, 0x6608,  // 0x10000  move.l d2,-(sp); move.w 8(sp),d0; tst.b d0; bne.s $10012
            0x2F03, 0x600A,                           // 0x1000A  move.l d3,-(sp); bra.s $10018
            0x103C, 0xAA01,                           // 0x1000E  not canonical code: the gap that splits the runs
            0x302F, 0x0008, 0x4E75,                   // 0x10012  move.w 8(sp),d0; rts        (cont_a_cont's head)
            0x302F, 0x000A, 0x4E75                    // 0x10018  move.w 10(sp),d0; rts       (the block after that rts)
        ];
        byte[] spContinuationRom = WordsToBytes(spContinuationWords);
        DecompiledProject spContinuation = Decompiler.DecompileRom(spContinuationRom, 0x00010000,
            SymbolTable.Load("0x00010000 T cont_a\n"));
        RoundTripReport spContinuationReport = RoundTrip.Verify(spContinuation);
        string[] spContinuationLines = spContinuation.Statements.Split('\n');
        bool continuationNamed = spContinuationLines.Any(line => line.Contains("cont_a_cont", StringComparison.Ordinal)) &&
                                 spContinuationLines.Any(line => line.Contains("u16 arg_08 @ sp + 8;", StringComparison.Ordinal)) &&
                                 spContinuationLines.Any(line => line.Contains("u16 arg_06 @ sp + 6;", StringComparison.Ordinal)) &&
                                 spContinuationLines.Any(line => line.Contains("d0 = arg_06;  // 0x00010018  move.w 10(sp),d0", StringComparison.Ordinal)) &&
                                 spContinuationReport.Equal;
        Check(continuationNamed,
            "a continuation's head sets its base and an interior block reached from the owner is head-relative (#729): cont_a_cont names arg_08 (its head) and arg_06 (value -8 minus base -4 at 10(sp)), and the ROM round-trips equal",
            string.Join(" | ", spContinuationLines.Where(line => line.Contains("sp +", StringComparison.Ordinal) || line.Contains("arg_", StringComparison.Ordinal) || line.Contains("cont_a", StringComparison.Ordinal)).Select(line => line.Trim())));
    }

    // =========================================================================================
    // 13. the TOS low-memory sysvars (#625): tosvars.ld addresses spelled by name, with the proof
    // =========================================================================================

    static void SysvarNamesSection()
    {
        Console.WriteLine("13. the TOS low-memory sysvars (#625) and the Line-A block (#636) — source names in address positions, values untouched");

        bool lookups = EmutosSourceNames.Sysvars.Length == 82 &&
                       EmutosSourceNames.TrySysvar(0x00000426, out string resvalid) && resvalid == "RESVALID" &&
                       EmutosSourceNames.TrySysvar(0x0000042A, out string resvector) && resvector == "RESVECTOR" &&
                       !EmutosSourceNames.TrySysvar(0x00000400, out _) &&
                       !EmutosSourceNames.TrySysvar(0x00000421, out _);
        Check(lookups, "the generated sysvar table carries tosvars.ld's 83 addresses minus the ambiguous 0x400 (82 rows): RESVALID 0x0426, RESVECTOR 0x042A, PROC_LIVES 0x0380, and no name for 0x0400", EmutosSourceNames.Sysvars.Length.ToString(CultureInfo.InvariantCulture));

        var rewrites = new (string Input, string Expected)[]
        {
            ("d0 = *(u32*)0x042A;", "d0 = *(u32*)RESVECTOR;"),
            ("sr = test(*(u16*)abs_l(0x059E));", "sr = test(*(u16*)abs_l(LONGFRAME));"),
            ("pea(0x0380);", "pea(PROC_LIVES);"),
            ("lea(0x048E, a1);", "lea(THEMD, a1);")
        };
        var rewriteErrors = new List<string>();
        foreach ((string input, string expected) in rewrites)
        {
            if (!Decompiler.TryRewriteSysvarAddresses(input, out string actual) || actual != expected)
            {
                rewriteErrors.Add(input + " -> " + actual);
            }
        }

        Check(rewriteErrors.Count == 0,
            "an absolute low address in a cast, abs_l(...), pea(...) or lea(...) is spelled by its sysvar name (0x042A -> RESVECTOR, abs_l(0x059E) -> abs_l(LONGFRAME), pea(0x0380) -> pea(PROC_LIVES), lea(0x048E) -> lea(THEMD))",
            string.Join(" | ", rewriteErrors));

        var untouched = new (string Input, string Expected)[]
        {
            ("movem_l_from(0x040C, *(u32*)(--sp));", "movem_l_from(0x040C, *(u32*)(--sp));"),
            ("pea(0x0400);", "pea(0x0400);"),
            ("d0 = *(u32*)abs_l(0x0400);", "d0 = *(u32*)abs_l(0x0400);"),
            ("d0l += 0x0466;", "d0l += 0x0466;"),
            ("d0 = *(u32*)0x0842;", "d0 = *(u32*)0x0842;")
        };
        var untouchedErrors = new List<string>();
        foreach ((string input, string expected) in untouched)
        {
            bool changed = Decompiler.TryRewriteSysvarAddresses(input, out string actual);
            if (changed || actual != expected)
            {
                untouchedErrors.Add(input + " -> " + actual);
            }
        }

        Check(untouchedErrors.Count == 0,
            "a hex number equal to a sysvar address in a value position is left alone: a movem mask (0x040C), a comparison constant (0x0466), the ambiguous address 0x0400 and an address the table does not carry (0x0842)",
            string.Join(" | ", untouchedErrors));

        ImmutableArray<ushort> LowerWithSysvars(string text)
        {
            var env = new LowerEnv { Address = 0x00E000FC, File = Parser.StatementsFile, Line = 1 };
            EmutosSourceNames.ApplyConstants(env);
            RStmt statement = Parser.ParseSingleStatement(text);
            var outcome = new LowerOutcome();
            Lowerer.LowerInto(statement, env, outcome);
            return outcome.Words.ToImmutableArray();
        }

        ushort[] resvectorExpected = [0x2038, 0x042A];
        ushort[] dskbufpExpected = [0x2839, 0x0000, 0x04C6];
        ushort[] procLivesExpected = [0x4878, 0x0380];
        ImmutableArray<ushort> resvectorWords = LowerWithSysvars("d0 = *(u32*)RESVECTOR;");
        ImmutableArray<ushort> dskbufpWords = LowerWithSysvars("d4 = *(u32*)abs_l(DSKBUFP);");
        ImmutableArray<ushort> procLivesWords = LowerWithSysvars("pea(PROC_LIVES);");
        Check(resvectorWords.SequenceEqual(resvectorExpected) && dskbufpWords.SequenceEqual(dskbufpExpected) &&
              procLivesWords.SequenceEqual(procLivesExpected),
            "the compiler lowers the named spellings to the original words: d0 = *(u32*)RESVECTOR -> 2038 042A (abs.w), d4 = *(u32*)abs_l(DSKBUFP) -> 2839 0000 04C6 (abs.l), pea(PROC_LIVES) -> 4878 0380",
            $"RESVECTOR {string.Join(" ", resvectorWords.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))} | DSKBUFP {string.Join(" ", dskbufpWords.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))} | ETV_TIMER {string.Join(" ", procLivesWords.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}");

        ImmutableArray<ushort> bareWords = LowerWithSysvars("d4 = *(u32*)DSKBUFP;");
        Check(!bareWords.SequenceEqual(dskbufpExpected) && bareWords.SequenceEqual(new ushort[] { 0x2838, 0x04C6 }),
            "the proof refuses the wrong width: a bare name where the instruction is abs.l lowers shorter (2838 04C6, abs.w) and the word comparison rejects it — no special case",
            string.Join(" ", bareWords.Select(word => word.ToString("X4", CultureInfo.InvariantCulture))));

        bool lineavarLookups = EmutosSourceNames.LineAVars.Length == 112 &&
                               EmutosSourceNames.TryLineAVar(0x000020BA, out string vrezHz) && vrezHz == "V_REZ_HZ" &&
                               EmutosSourceNames.TryLineAVar(0x0000213C, out string seedAbort) && seedAbort == "SEEDABORT" &&
                               !EmutosSourceNames.TryLineAVar(0x000020C6, out _) &&
                               !EmutosSourceNames.TryLineAVar(0x000020CA, out _);
        bool lineavarRewrites = Decompiler.TryRewriteSysvarAddresses("d4 = *(u16*)abs_l(0x20BA);", out string vrezRewrite) &&
                                vrezRewrite == "d4 = *(u16*)abs_l(V_REZ_HZ);" &&
                                Decompiler.TryRewriteSysvarAddresses("move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(0x20A4));", out string bothRewrite) &&
                                bothRewrite == "move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(V_CUR_AD));" &&
                                !Decompiler.TryRewriteSysvarAddresses("d2 = *(u16*)abs_l(0x20C6);", out string ambiguousRewrite) &&
                                ambiguousRewrite == "d2 = *(u16*)abs_l(0x20C6);" &&
                                !Decompiler.TryRewriteSysvarAddresses("a0 = *(u32*)abs_l(0x20CA);", out _);
        ushort[] vrezExpected = [0x3839, 0x0000, 0x20BA];
        ImmutableArray<ushort> vrezWords = LowerWithSysvars("d4 = *(u16*)abs_l(V_REZ_HZ);");
        Check(lineavarLookups && lineavarRewrites && vrezWords.SequenceEqual(vrezExpected),
            "the Line-A block (#636): the generated table carries bios/lineavars.S's 112 single-label addresses (V_REZ_HZ 0x20BA, SEEDABORT 0x213C) and refuses the ambiguous ones (0x20C6, 0x20CA); the rewrite spells abs_l(0x20BA) as abs_l(V_REZ_HZ), names the Line-A half of the both-table statement (V_BAS_AD untouched, abs_l(0x20A4) -> abs_l(V_CUR_AD)), leaves 0x20C6 raw, and d4 = *(u16*)abs_l(V_REZ_HZ) lowers to the original words 3839 0000 20BA of move.w $000020BA,d4",
            $"table {EmutosSourceNames.LineAVars.Length}, lookups {lineavarLookups}, rewrites {lineavarRewrites}, words {string.Join(" ", vrezWords.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)))}");
    }

    // =========================================================================================
    // 14. register-alias locals (#595): one-width data registers gain a @ dN local
    // =========================================================================================

    static void RegisterAliasSection()
    {
        Console.WriteLine("14. register-alias locals — a single-width data register gets a named @ dN local, mixed stays raw");

        (DecompiledProject Project, RoundTripReport Report, string Code) Fixture(ushort[] words)
        {
            byte[] prg = PrgFromWords(words);
            DecompiledProject project = Decompiler.Decompile(prg, Base);
            string code = string.Join("\n", project.Statements.Split('\n').Select(line => line.Split("  // 0x")[0]));
            return (project, RoundTrip.Verify(project), code);
        }

        (DecompiledProject word, RoundTripReport wordReport, string wordCode) = Fixture([0x3200, 0xD041, 0x4E75]);
        Check(wordReport.Equal &&
              word.Statements.Contains("  u16 reg_d0 @ d0;\n  u16 reg_d1 @ d1;\n  reg_d1 = reg_d0;", StringComparison.Ordinal) &&
              word.Statements.Contains("  reg_d0 += reg_d1;", StringComparison.Ordinal) &&
              !wordCode.Contains("d0w", StringComparison.Ordinal) && !wordCode.Contains("d1w", StringComparison.Ordinal),
            "a word-only register pair gets u16 reg_d0 @ d0; u16 reg_d1 @ d1; before the first statement and its statements spell the names (move.w d0,d1 -> reg_d1 = reg_d0; add.w d1,d0 -> reg_d0 += reg_d1)",
            word.Statements.Split('\n').FirstOrDefault(line => line.Contains("reg_d1 =", StringComparison.Ordinal)) ?? string.Empty);

        (DecompiledProject mixed, RoundTripReport mixedReport, string mixedCode) = Fixture([0x3200, 0x7001, 0x3400, 0x4E75]);
        Check(mixedReport.Equal &&
              mixed.Statements.Contains("  u16 reg_d1 @ d1;\n  reg_d1 = d0w;", StringComparison.Ordinal) &&
              mixed.Statements.Contains("  d0 = 1;  //", StringComparison.Ordinal) &&
              mixed.Statements.Contains("  u16 reg_d2 @ d2;\n  reg_d2 = d0w;", StringComparison.Ordinal) &&
              !mixed.Statements.Contains("@ d0;", StringComparison.Ordinal) &&
              mixedCode.Contains("d0w", StringComparison.Ordinal),
            "a register used at two widths gains no declaration and stays raw (d0 word + moveq long: reg_d1 = d0w; d0 = 1; and no @ d0;), while its word-only neighbours are named",
            mixed.Statements.Split('\n').FirstOrDefault(line => line.Contains("d0w", StringComparison.Ordinal)) ?? string.Empty);

        (DecompiledProject moveq, RoundTripReport moveqReport, _) = Fixture([0x7405, 0x4E75]);
        Check(moveqReport.Equal &&
              moveq.Statements.Contains("  u32 reg_d2 @ d2;\n  reg_d2 = 5;", StringComparison.Ordinal),
            "a moveq-only register is long (the listing's size is the authority): u32 reg_d2 @ d2; and reg_d2 = 5;",
            moveq.Statements.Split('\n').FirstOrDefault(line => line.Contains("reg_d2 =", StringComparison.Ordinal)) ?? string.Empty);

        (DecompiledProject index, RoundTripReport indexReport, _) = Fixture([0x43F1, 0x0000, 0x4E75]);
        Check(indexReport.Equal &&
              index.Statements.Contains("  u16 reg_d0 @ d0;\n  lea(a1 + reg_d0, a1);", StringComparison.Ordinal),
            "an index mention is renamed through the alias name when its lowering is the same words (lea 0(a1,d0.w),a1 -> lea(a1 + reg_d0, a1) with u16 reg_d0 @ d0)",
            index.Statements.Split('\n').FirstOrDefault(line => line.Contains("lea(", StringComparison.Ordinal)) ?? string.Empty);

        (DecompiledProject save, RoundTripReport saveReport, _) = Fixture([0x2F02, 0x241F, 0x4E75]);
        Check(saveReport.Equal &&
              save.Statements.Contains("  u32 reg_d2 @ d2;\n  push(reg_d2);  //", StringComparison.Ordinal) &&
              save.Statements.Contains("  pop(reg_d2);  //", StringComparison.Ordinal),
            "a save/restore mention counts as a long use: a push/pop-only register is declared u32 and spelled by the name (push(reg_d2); pop(reg_d2);)",
            save.Statements.Split('\n').FirstOrDefault(line => line.Contains("push(", StringComparison.Ordinal)) ?? string.Empty);

        (DecompiledProject bit, RoundTripReport bitReport, string bitCode) = Fixture([0x0101, 0x4E75]);
        Check(bitReport.Equal &&
              bit.Statements.Contains("  u32 reg_d1 @ d1;\n  btst(d0l, reg_d1);", StringComparison.Ordinal) &&
              !bit.Statements.Contains("@ d0;", StringComparison.Ordinal) &&
              bitCode.Contains("d0l", StringComparison.Ordinal),
            "a mention whose named lowering is refused leaves the whole register raw: the dynamic bit register of btst cannot be a variable (btst needs a constant here), so btst(d0l, reg_d1); keeps d0l while d1 is named",
            bit.Statements.Split('\n').FirstOrDefault(line => line.Contains("btst(", StringComparison.Ordinal)) ?? string.Empty);

        const string shippedPath = "roms/emutos-1.4/etos256uk-reversec/project.json";
        string shippedStatements = File.Exists(shippedPath)
            ? JsonDocument.Parse(File.ReadAllText(shippedPath)).RootElement.GetProperty("statements").GetString() ?? string.Empty
            : string.Empty;
        bool worked = shippedStatements.Contains(
                          "u16 meminit_cont() @ 0x00E00226 {\n  u32 reg_d1 @ d1;\n  a0 += reg_d1;", StringComparison.Ordinal) &&
                      shippedStatements.Contains("  d0 = 0;  // 0x00E00228  moveq #$00,d0", StringComparison.Ordinal) &&
                      !shippedStatements.Contains("u16 meminit_cont() @ 0x00E00226 {\n  u32 reg_d0", StringComparison.Ordinal);
        Check(worked,
            "the EmuTOS worked example: meminit_cont's long-only d1 is named (u32 reg_d1 @ d1; a0 += reg_d1;) while its moveq+word d0 stays raw (d0 = 0;)",
            shippedStatements.Length == 0 ? "shipped project missing" : "meminit_cont @ 0x00E00226");
    }

    // =========================================================================================
    // 15. the contraction (#669) — the old spellings refused with named errors
    // =========================================================================================

    static void ContractionSection()
    {
        Console.WriteLine("15. the contraction (#669) — the old spellings refused with named errors at their line");

        const uint contractionBase = 0x00020000;
        string address = "0x" + (contractionBase + 28).ToString("X8", CultureInfo.InvariantCulture);
        var zeroText = new Manifest(contractionBase, contractionBase + 28, 0, 0, 0, 0, 0, 0, 0,
            ImmutableArray<uint>.Empty, Header(0, 0, 0, 0, 0, 0, 0), [], [], [], [0, 0, 0, 0]);
        var refusals = new (string Body, string Fragment, string? Kind)[]
        {
            ("void f(void) @ " + address + " {\n  rts();\n}\n",
                "(void) parameter list is the old notation (#669)", "parse"),
            ("void f() @ " + address + " {\n  d0l = 1;\n  rts();\n}\n",
                "old spelling 'd0l = …' (#669)", "compile"),
            ("void f() @ " + address + " {\n  d0b += d1b;\n  rts();\n}\n",
                "old spelling 'd0b += …' (#669)", "compile"),
            ("void f() @ " + address + " {\n  *(u16*)a0 = d0w;\n  rts();\n}\n",
                "old spelling 'd0w' as the source of a raw cast lvalue (#669)", "compile"),
            ("void f() @ " + address + " {\n  *(u16*)a0 = 5;\n  rts();\n}\n",
                "old spelling: a raw cast lvalue takes a typed literal (#669)", "compile"),
            ("void f() @ " + address + " {\n  a0 = a1;\n  rts();\n}\n",
                "movea_l(a1, a0)", "compile"),
            ("void f() @ " + address + " {\n  a0 += a1;\n  rts();\n}\n",
                "adda_l(a1, a0)", "compile"),
            ("void f() @ " + address + " {\n  a1 -= a0;\n  rts();\n}\n",
                "suba_l(a0, a1)", "compile"),
            ("void f() @ " + address + " {\n  d0w += a0;\n  rts();\n}\n",
                "the v2 spelling for an address-register source is the add_w/add_l intrinsic", "compile"),
            ("void f() @ " + address + " {\n  link(a6, -4);\n  unlk(a6);\n  rts();\n}\n",
                "enter_frame(An, disp)", "compile"),
            ("void f() @ " + address + " {\n  unlk(a6);\n  rts();\n}\n",
                "leave_frame(An)", "compile"),
            ("void f() @ " + address + " {\n  cmpi_w(5, d0w);\n  rts();\n}\n",
                "old spelling 'cmpi_w' (#669)", "compile"),
            ("void f() @ " + address + " {\n  tst_w(d0w);\n  rts();\n}\n",
                "old spelling 'tst_w' (#669)", "compile"),
            ("void f() @ " + address + " {\n  cmp_w(d0w, d1w);\n  rts();\n}\n",
                "old spelling 'cmp_w' (#669)", "compile"),
            ("void f() @ " + address + " {\n  cmpa_l(a0, a1);\n  rts();\n}\n",
                "old spelling 'cmpa_l' (#669)", "compile"),
            ("void f() @ " + address + " {\n  done:\n  bra_s(done);\n  rts();\n}\n",
                "old spelling 'bra_s' (#669): the v2 notation writes goto.s target", "compile"),
            ("void f() @ " + address + " {\n  done:\n  bge_s(done);\n  rts();\n}\n",
                "old spelling 'bge_s' (#669): the v2 notation writes if (sr.ge) goto.s target", "compile"),
            ("void f() @ " + address + " {\n  done:\n  dbf(d0w, done);\n  rts();\n}\n",
                "old spelling 'dbf' (#669): the v2 notation writes dbranch(d0w, sr.f, target)", "compile"),
            ("void f() @ " + address + " {\n  seq(d0b);\n  rts();\n}\n",
                "old spelling 'seq' (#669): the v2 notation writes target = sr.eq", "compile")
        };
        var failures = new List<string>();
        foreach ((string body, string fragment, string? kind) in refusals)
        {
            CompileResult compiled = Compiler.Compile(new ProjectDocument(zeroText, string.Empty, body, null));
            if (compiled.Ok || compiled.Error is not { } error ||
                error.Message.IndexOf(fragment, StringComparison.Ordinal) < 0 ||
                (kind is not null && error.Kind != kind))
            {
                failures.Add(fragment + " -> " + (compiled.Error?.Locate() ?? "compiled ok"));
            }
        }

        Check(failures.Count == 0,
            "the contraction refuses the old spellings with named errors at their line: the (void) head, the alias targets, the raw-cast untyped/alias moves, the address-register moves/adds, link/unlk, cmpi/tst/cmp, cmpa_l, bra/bcc-s, dbcc and scc",
            string.Join(" | ", failures));

        CompileResult externAttempt = Compiler.Compile(new ProjectDocument(zeroText,
            "extern u8 overlay[2] @ " + address + ";\n",
            "void f() @ " + address + " {\n  rts();\n}\n", null));
        Check(!externAttempt.Ok && externAttempt.Error is { } externError &&
              externError.Message.Contains("old spelling 'extern' (#669)", StringComparison.Ordinal),
            "the contraction refuses an extern overlay with a named error (#669)",
            externAttempt.Error?.Locate() ?? "compiled ok");
    }

    static string RunCli(string arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), writer);
        return writer.ToString().TrimEnd('\n');
    }
}
