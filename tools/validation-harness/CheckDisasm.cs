// ============================================================================================
// check-disasm — #428 S3: the annotated disassembly, the encoder and the CFG witness.
//
// Literal sample bytes built in C# (no committed game):
//   1. a PRG/TEXT sample with move.l #imm,d0, lea abs.l, move.b to $FFFF8800, GEMDOS pushed
//      selector, BIOS/XBIOS pushed selectors, short/word branches, bsr/jsr/rts, $FFFF8240 and
//      $44E ($_v_bas_ad) — every row's address, words and text is the expected literal;
//   2. re-encode: every sample row re-encodes to its exact words, refused == 0, census printed,
//      and a deliberately unknown opcode/operand is refused with its reason;
//   3. annotation rows: trap families, PSG/palette hardware, _v_bas_ad, .src file:line/source,
//      duplicate names at one address, and the listing contains no <label>;
//   4. real .sym/.src files from roms/emutos-1.4 (missing files fail by name, never skip);
//   5. CFG: functions/blocks/edges, bra with no fallthrough, data word not a block, jump table,
//      string/trap/hardware function reached from the entry alone, coverage sum, no $4E4F trap;
//   6. CLI disasm/cfg byte-stable across two runs and naming no absolute host path.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Harness;

internal static class DisasmChecks
{
    const uint Base = 0x0001_0000;
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-disasm — #428 S3: the annotated disassembly, encoder and CFG");
        Console.WriteLine();

        (byte[] prg, byte[] text) = BuildSamplePrg();
        ListingSection(prg, text);
        AnnotationSection(prg, text);
        CfgSection();
        CliSection(prg);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "check-disasm PASS" : $"check-disasm FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1-2. listing and re-encode
    // =========================================================================================

    static void ListingSection(byte[] prg, byte[] text)
    {
        Console.WriteLine("1. disasm — the sample listing: addresses, words and text");

        Listing listing = TheST.Emulator.Analysis.Disassembly.Disassembly.List(prg, Base, Base + 28);
        string[] expectedText =
        [
            "move.l #$00123456,d0",
            "lea $00012340,a0",
            "move.b d0,$FFFF8800",
            "move.w #$003F,-(sp)",
            "trap #1",
            "addq.l #8,sp",
            "move.w #$0002,-(sp)",
            "trap #13",
            "move.w #$0014,-(sp)",
            "trap #14",
            "bra.s $00010048",
            "beq.w $00010050",
            "bsr.w $00010058",
            "jsr $00010060",
            "rts",
            "move.w d0,$FFFF8240",
            "rts",
            "movea.l $0000044E,a0",
            "rts"
        ];
        uint[] expectedAddresses =
        [
            0x0001001C, 0x00010022, 0x00010028, 0x0001002E, 0x00010032, 0x00010034,
            0x00010036, 0x0001003A, 0x0001003C, 0x00010040, 0x00010042, 0x00010048,
            0x0001004C, 0x00010050, 0x00010056, 0x00010058, 0x0001005E, 0x00010060,
            0x00010064
        ];
        Check(listing.Rows.Length == expectedText.Length,
            "the sample listing has 19 reachable instructions", listing.Rows.Length.ToString(CultureInfo.InvariantCulture));
        bool addressesOk = listing.Rows.Length == expectedAddresses.Length;
        bool textOk = addressesOk;
        for (int i = 0; addressesOk && i < expectedAddresses.Length; i++)
        {
            if (listing.Rows[i].Address != expectedAddresses[i] || listing.Rows[i].Text != expectedText[i])
            {
                addressesOk = false;
                textOk = false;
                Console.WriteLine($"         row {i}: expected {expectedAddresses[i]:X8} '{expectedText[i]}', got {listing.Rows[i].Address:X8} '{listing.Rows[i].Text}'");
            }
        }

        Check(addressesOk && textOk, "every row's address and text are the expected literals");
        Check(listing.Rows.Length > 0 &&
              listing.Rows[0].Words.SequenceEqual(new ushort[] { 0x203C, 0x0012, 0x3456 }),
            "move.l #$00123456,d0 carries its two long immediate extension words",
            string.Join(" ", listing.Rows[0].Words.Select(w => w.ToString("X4"))));
        Check(listing.Rows.Length > 10 && listing.Rows[10].Family == M68000.Family.Bra &&
              !listing.Rows[10].BranchWord && listing.Rows[10].Target == 0x00010048,
            "the short branch's concrete target is $00010048");
        Check(listing.Rows.Length > 11 && listing.Rows[11].Family == M68000.Family.Bcc &&
              listing.Rows[11].BranchWord && listing.Rows[11].Target == 0x00010050,
            "the word branch is marked BranchWord and its target is $00010050");
        Check(listing.Rows.Length > 2 && listing.Rows[2].Words.SequenceEqual(new ushort[] { 0x13C0, 0x00FF, 0x8800 }),
            "move.b d0,$FFFF8800 carries its abs.l extension words");
        Check(!listing.Text.Contains("<label>", StringComparison.Ordinal),
            "the listing contains no <label> placeholder");

        Console.WriteLine();
        Console.WriteLine("2. disasm — re-encode the listing, with a refused census");

        int encoded = 0;
        int refused = 0;
        var failureReasons = new List<string>();
        foreach (Instruction row in listing.Rows)
        {
            EncodeResult result = InstructionEncoder.Encode(row);
            if (result.Encoded && result.Words.SequenceEqual(row.Words))
            {
                encoded++;
            }
            else
            {
                refused++;
                failureReasons.Add($"{row.Address:X8} {row.Text}: {result.Refusal ?? "words differ"}");
            }
        }

        Console.WriteLine($"         encoded {encoded}, refused {refused} of {listing.Rows.Length}");
        Check(refused == 0 && encoded == listing.Rows.Length,
            "every sample row re-encodes to its exact original words (refused == 0)",
            failureReasons.Count == 0 ? string.Empty : string.Join("; ", failureReasons));

        var unknownOpcode = new Instruction { Address = 0x10000, Family = M68000.Family.Illegal, Size = 0 };
        EncodeResult unknownResult = InstructionEncoder.Encode(unknownOpcode);
        Check(!unknownResult.Encoded && unknownResult.Refusal is { Length: > 0 } &&
              unknownResult.Refusal.Contains("Illegal", StringComparison.Ordinal),
            "a deliberately unknown opcode is refused with its reason", unknownResult.Refusal ?? "none");

        var badOperands = new Instruction
        {
            Address = 0x10000,
            Family = M68000.Family.Move,
            Size = 2,
            Operands =
            [
                new Operand(OperandKind.Immediate, Value: 1, Size: 2),
                new Operand(OperandKind.Immediate, Value: 2, Size: 2)
            ]
        };
        EncodeResult badResult = InstructionEncoder.Encode(badOperands);
        Check(!badResult.Encoded && badResult.Refusal is { Length: > 0 } &&
              badResult.Refusal.Contains("destination", StringComparison.OrdinalIgnoreCase),
            "a deliberately invalid operand is refused with its reason", badResult.Refusal ?? "none");
    }

    // =========================================================================================
    // 3-4. annotations and symbols
    // =========================================================================================

    static void AnnotationSection(byte[] prg, byte[] text)
    {
        Console.WriteLine();
        Console.WriteLine("3. disasm — annotation rows");

        Listing listing = TheST.Emulator.Analysis.Disassembly.Disassembly.List(prg, Base, Base + 28);
        bool HasTrap(Instruction row, string family, string name) =>
            row.Annotations.Any(a => a.Kind == AnnotationKind.Trap &&
                                     a.Name.Contains(family, StringComparison.Ordinal) &&
                                     a.Name.Contains(name, StringComparison.Ordinal));

        Instruction trap1 = listing.Rows.First(r => r.Family == M68000.Family.Trap && r.TrapVector == 1);
        Check(HasTrap(trap1, "GEMDOS", "Fread"),
            "trap #1 with the pushed word $003F names GEMDOS Fread",
            string.Join(", ", trap1.Annotations.Select(a => a.Name)));
        Instruction trap13 = listing.Rows.First(r => r.Family == M68000.Family.Trap && r.TrapVector == 13);
        Check(HasTrap(trap13, "BIOS", "Bconin"),
            "the pushed selector $0002 before trap #13 names BIOS Bconin",
            string.Join(", ", trap13.Annotations.Select(a => a.Name)));
        Instruction trap14 = listing.Rows.First(r => r.Family == M68000.Family.Trap && r.TrapVector == 14);
        Check(HasTrap(trap14, "XBIOS", "Scrdmp"),
            "the pushed selector $0014 (decimal 20) before trap #14 names XBIOS Scrdmp (decimal in the table)",
            string.Join(", ", trap14.Annotations.Select(a => a.Name)));

        Instruction psg = listing.Rows.First(r => r.Address == 0x00010028);
        Check(psg.Annotations.Any(a => a.Kind == AnnotationKind.Hardware && a.Name.Contains("PSG", StringComparison.Ordinal)),
            "$FFFF8800 names the PSG register select", string.Join(", ", psg.Annotations.Select(a => a.Name)));
        Check(psg.Annotations.Any(a => a.Kind == AnnotationKind.Hardware &&
                                       a.Name.Contains("PSG", StringComparison.Ordinal)) &&
              true,
            "$FFFF8800 is the PSG select row");

        byte[] psgData = [0x13, 0xC0, 0x00, 0xFF, 0x88, 0x02];
        Instruction? psgDataInstruction = InstructionReader.Read(psgData, 0x1000, 0x1000);
        if (psgDataInstruction is not null)
        {
            Annotator.Annotate(psgDataInstruction, null, null);
        }

        Check(psgDataInstruction is not null &&
              psgDataInstruction.Annotations.Any(a => a.Kind == AnnotationKind.Hardware &&
                                                      a.Name.Contains("PSG", StringComparison.Ordinal)) &&
              psgDataInstruction.Annotations.Any(a => a.Name.Contains("PSG data", StringComparison.Ordinal)),
            "$FFFF8802 names the PSG data register",
            psgDataInstruction is null ? "decode failed" : string.Join(", ", psgDataInstruction.Annotations.Select(a => a.Name)));

        Instruction palette = listing.Rows.First(r => r.Address == 0x00010058);
        Check(palette.Annotations.Any(a => a.Kind == AnnotationKind.Hardware &&
                                           a.Name.Contains("Palette", StringComparison.OrdinalIgnoreCase)),
            "$FFFF8240 names the palette", string.Join(", ", palette.Annotations.Select(a => a.Name)));
        Instruction vbase = listing.Rows.First(r => r.Address == 0x00010060);
        Check(vbase.Annotations.Any(a => a.Name == "_v_bas_ad"),
            "$44E names _v_bas_ad", string.Join(", ", vbase.Annotations.Select(a => a.Name)));

        const string symText = """
            # literal symbol table
            0x00000420 D _memvalid
            0x00000420 D memvalid
            0x0000044e D _v_bas_ad
            0x00000400 D _etv_timer
            """;
        const string srcText = """
            # literal source map
            0x00000420   D _memvalid                              ~a.c:1  int _memvalid;   /* spaces kept */
            0x00000420   D memvalid                               ~a.c:2  int memvalid;
            0x0000044e   D _v_bas_ad                              ~tosvars.ld:55  _v_bas_ad   = 0x44e;   /* screen base address */
            0x00000400   D _etv_timer                             ~b.c:3  void _etv_timer(void);
            """;
        SymbolTable table = SymbolTable.Load(symText, srcText);
        ImmutableArray<SymbolEntry> duplicates = table.FindByAddress(0x420);
        Check(duplicates.Length == 2 &&
              duplicates.Any(e => e.Name == "_memvalid") && duplicates.Any(e => e.Name == "memvalid"),
            "duplicate names at one address are both kept (_memvalid and memvalid at $420)",
            string.Join(", ", duplicates.Select(e => e.Name)));
        SymbolEntry? vbaseEntry = table.FindByAddress(0x44E).FirstOrDefault(e => e.Name == "_v_bas_ad");
        Check(vbaseEntry is { SourceFileLine: "~tosvars.ld:55" } &&
              vbaseEntry.SourceText is not null &&
              vbaseEntry.SourceText.Contains("_v_bas_ad   = 0x44e;   /* screen base address */", StringComparison.Ordinal),
            "the .src literal carries its file:line and source text intact (spaces preserved)",
            vbaseEntry?.SourceText ?? "missing");
        Check(table.FindAddress("_v_bas_ad") == 0x44E,
            "lookup by name returns the address $44E");

        Listing withSymbols = TheST.Emulator.Analysis.Disassembly.Disassembly.List(prg, Base, Base + 28, table);
        Instruction vbaseSymbol = withSymbols.Rows.First(r => r.Address == 0x00010060);
        Check(vbaseSymbol.Annotations.Any(a => a.Kind == AnnotationKind.Symbol && a.Name == "_v_bas_ad"),
            "a literal .sym lookup names _v_bas_ad on the $44E row",
            string.Join(", ", vbaseSymbol.Annotations.Select(a => $"{a.Kind}:{a.Name}")));

        Console.WriteLine();
        Console.WriteLine("4. disasm — the real EmuTOS .sym and .src files");

        const string symPath = "roms/emutos-1.4/etos256uk.sym";
        const string srcPath = "roms/emutos-1.4/etos256uk.src";
        if (!File.Exists(symPath) || !File.Exists(srcPath))
        {
            Check(false, $"the real-file row requires {symPath} and {srcPath} (a fresh worktree must copy roms/)");
        }
        else
        {
            string[] symLines = File.ReadAllLines(symPath);
            string[] srcLines = File.ReadAllLines(srcPath);
            SymbolTable real = SymbolTable.LoadFile(symPath, srcPath);
            Check(symLines.Length == 1695 && srcLines.Length == 1705,
                "the real .sym has 1695 lines and the .src 1705 lines",
                $".sym {symLines.Length}, .src {srcLines.Length}");
            Check(real.Entries.Length == 1695,
                "the .sym parser keeps 1695 symbol rows", real.Entries.Length.ToString(CultureInfo.InvariantCulture));
            SymbolEntry? realBase = real.FindByAddress(0x44E).FirstOrDefault(e => e.Name == "_v_bas_ad");
            Check(realBase is not null && realBase.SourceFileLine is not null &&
                  realBase.SourceFileLine.Contains("tosvars.ld", StringComparison.Ordinal) &&
                  realBase.SourceText is not null &&
                  realBase.SourceText.Contains("screen base address", StringComparison.Ordinal),
                "_v_bas_ad is at $44E with its source file:line and source text",
                realBase is null ? "missing" : $"{realBase.Address:X}: {realBase.SourceFileLine} {realBase.SourceText}");
            ImmutableArray<SymbolEntry> realDuplicates = real.FindByAddress(0x420);
            Check(realDuplicates.Length >= 2 &&
                  realDuplicates.Any(e => e.Name == "_memvalid") && realDuplicates.Any(e => e.Name == "memvalid"),
                "the real .sym keeps both _memvalid and memvalid at $420");
        }
    }

    // =========================================================================================
    // 5. CFG witness
    // =========================================================================================

    static void CfgSection()
    {
        Console.WriteLine();
        Console.WriteLine("5. disasm — CFG: functions, blocks, edges, jump table, strings, coverage");

        byte[] fixture = BuildCfgFixture();
        Cfg cfg = ControlFlow.Build(fixture, Base, Base);
        uint[] expectedFunctions = [0x00010000, 0x00010010, 0x00010016];
        Check(cfg.Functions.Length == 3 && cfg.Functions.Select(f => f.Entry).SequenceEqual(expectedFunctions),
            "three functions at $10000, $10010 and $10016",
            string.Join(", ", cfg.Functions.Select(f => $"{f.Entry:X8}")));
        uint[] expectedBlocks =
        [
            0x00010000, 0x00010004, 0x00010008, 0x0001000A,
            0x0001000C, 0x0001000E, 0x00010010, 0x00010016
        ];
        Check(cfg.Blocks.Length == 8 && cfg.Blocks.Select(b => b.Address).SequenceEqual(expectedBlocks),
            "eight blocks at the exact expected addresses",
            string.Join(", ", cfg.Blocks.Select(b => $"{b.Address:X8}")));
        Check(cfg.Edges.Length == 11,
            "eleven edges: calls, fallthroughs, both conditional successors, bra and returns",
            $"{cfg.Edges.Length} edges: {string.Join(", ", cfg.Edges.Select(e => $"{e.From:X8}-{e.Kind}->{(e.To.HasValue ? e.To.Value.ToString("X8") : "null")}"))}");
        Check(cfg.Blocks.All(b => b.Address != 0x00010014) &&
              !cfg.Instructions.Any(i => i.Address == 0x00010014),
            "the data word at $10014 is not a block and is not an instruction");
        Check(cfg.Blocks.First(b => b.Address == 0x00010010).InstructionCount == 2 &&
              cfg.Blocks.First(b => b.Address == 0x00010010).Terminator == "rts",
            "the function at $10010 is one maximal straight-line block ending at rts");
        CfgEdge? branch = cfg.Edges.FirstOrDefault(e => e.From == 0x00010008 && e.Kind == CfgEdgeKind.BranchNotTaken);
        CfgEdge? taken = cfg.Edges.FirstOrDefault(e => e.From == 0x00010008 && e.Kind == CfgEdgeKind.BranchTaken);
        Check(branch is { To: 0x0001000A } && taken is { To: 0x0001000C },
            "the conditional branch has both successors ($1000A fallthrough and $1000C taken)");
        Check(cfg.Edges.Any(e => e.From == 0x0001000A && e.Kind == CfgEdgeKind.BranchTaken && e.To == 0x0001000E) &&
              !cfg.Edges.Any(e => e.From == 0x0001000A && e.Kind == CfgEdgeKind.Fallthrough),
            "the unconditional bra has no fallthrough edge");
        Check(cfg.Coverage.TotalBytes == fixture.Length &&
              cfg.Coverage.CodeBytes + cfg.Coverage.DataBytes + cfg.Coverage.UnknownBytes == fixture.Length &&
              cfg.Coverage.UnknownBytes == 2,
            "coverage: code 24 + data 0 + unknown 2 equals the 26-byte image",
            $"code {cfg.Coverage.CodeBytes}, data {cfg.Coverage.DataBytes}, unknown {cfg.Coverage.UnknownBytes}");

        // ---- jump table ---------------------------------------------------------------------
        byte[] tableFixture = BuildJumpTableFixture();
        Cfg tableCfg = ControlFlow.Build(tableFixture, Base, Base);
        Check(tableCfg.JumpTables.Length == 1 &&
              tableCfg.JumpTables[0].Address == 0x0001000A &&
              tableCfg.JumpTables[0].EntryWidth == 2 &&
              tableCfg.JumpTables[0].EntryCount == 3,
            "the jump table is recorded at $1000A with width 2 and three entries",
            tableCfg.JumpTables.Length == 0 ? "none" : $"{tableCfg.JumpTables[0].Address:X8} w{tableCfg.JumpTables[0].EntryWidth} n{tableCfg.JumpTables[0].EntryCount}");
        Check(tableCfg.Edges.Count(e => e.Kind == CfgEdgeKind.JumpTable) == 3 &&
              tableCfg.Edges.Where(e => e.Kind == CfgEdgeKind.JumpTable).Select(e => e.To).SequenceEqual(
                  new uint?[] { 0x00010010, 0x00010012, 0x00010014 }),
            "the jump table recovers three JumpTable target edges",
            string.Join(", ", tableCfg.Edges.Where(e => e.Kind == CfgEdgeKind.JumpTable).Select(e => e.To?.ToString("X8"))));
        Check(tableCfg.Functions.Length == 4 &&
              tableCfg.Functions.Select(f => f.Entry).SequenceEqual(
                  new uint[] { 0x00010000, 0x00010010, 0x00010012, 0x00010014 }),
            "the table's three targets join the entry as functions");

        // ---- string/trap/hardware function and the $4E4F trap --------------------------------
        byte[] stringFixture = BuildStringFixture();
        Cfg stringCfg = ControlFlow.Build(stringFixture, Base, Base);
        CfgFunction? stringFunction = stringCfg.Functions.FirstOrDefault(f => f.Entry == 0x00010010);
        Check(stringFunction is not null,
            "a function known only from its body is found from the entry alone (call target at $10010)");
        Check(stringFunction is not null &&
              stringFunction.Annotations.Any(a => a.Kind == AnnotationKind.Trap &&
                                                   a.Name.Contains("GEMDOS Fread", StringComparison.Ordinal)) &&
              stringFunction.Annotations.Any(a => a.Kind == AnnotationKind.Hardware &&
                                                   a.Name.Contains("PSG", StringComparison.Ordinal)),
            "the recovered function carries its trap and hardware annotations",
            stringFunction is null ? "missing" : string.Join(", ", stringFunction.Annotations.Select(a => $"{a.Kind}:{a.Name}")));
        Check(stringFunction is not null &&
              stringFunction.Strings.Any(s => s.Address == 0x00010024 && s.Text == "NO WAY"),
            "the recovered function carries its string reference 'NO WAY' at $10024",
            stringFunction is null ? "missing" : string.Join(", ", stringFunction.Strings.Select(s => $"{s.Address:X8} {s.Text}")));
        Check(!stringCfg.Instructions.Any(i => i.Address >= 0x00010024 && i.Address < 0x0001002B) &&
              !stringCfg.Instructions.Any(i => i.Family == M68000.Family.Trap && i.TrapVector == 15),
            "the literal $4E4F inside the data string is not decoded as a trap");
        Check(stringCfg.Coverage.TotalBytes == stringFixture.Length &&
              stringCfg.Coverage.CodeBytes + stringCfg.Coverage.DataBytes + stringCfg.Coverage.UnknownBytes ==
              stringFixture.Length &&
              stringCfg.Coverage.DataBytes >= 6,
            "coverage: code + data + unknown bytes equals the sample image length",
            $"code {stringCfg.Coverage.CodeBytes}, data {stringCfg.Coverage.DataBytes}, unknown {stringCfg.Coverage.UnknownBytes} of {stringFixture.Length}");

        // The table fixture's table words are data; its coverage also sums to the image.
        Check(tableCfg.Coverage.CodeBytes + tableCfg.Coverage.DataBytes + tableCfg.Coverage.UnknownBytes ==
              tableFixture.Length,
            "the jump-table fixture's coverage also sums to its image length");
    }

    // =========================================================================================
    // 6. CLI disasm / cfg
    // =========================================================================================

    static void CliSection(byte[] prgBytes)
    {
        Console.WriteLine();
        Console.WriteLine("6. disasm — CLI disasm/cfg envelopes are stable and path-free");

        string prgPath = WriteTemporary(prgBytes, ".prg");
        try
        {
            string first = RunCli("disasm", prgPath, "--base", "0x10000", "--json");
            string second = RunCli("disasm", prgPath, "--base", "0x10000", "--json");
            Check(first == second, "CLI disasm is byte-identical across two runs");
            Check(!first.Contains(prgPath, StringComparison.Ordinal) &&
                  !first.Contains(Path.GetTempPath(), StringComparison.Ordinal),
                "CLI disasm names no absolute host path");
            using JsonDocument document = JsonDocument.Parse(first);
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("verb").GetString() == "disasm" &&
                  root.GetProperty("rows").GetArrayLength() == 19 &&
                  root.GetProperty("rows")[0].GetProperty("text").GetString() == "move.l #$00123456,d0" &&
                  !root.GetProperty("text").GetString()!.Contains("<label>", StringComparison.Ordinal),
                "CLI disasm returns the structured rows and the text listing");
            string textMode = RunCli("disasm", prgPath, "--base", "0x10000", "--text");
            using JsonDocument textDocument = JsonDocument.Parse(textMode);
            Check(textDocument.RootElement.GetProperty("format").GetString() == "text" &&
                  textMode.Contains("move.l #$00123456,d0", StringComparison.Ordinal),
                "CLI disasm --text carries the rendered text in the same envelope");
        }
        finally
        {
            TryDelete(prgPath);
        }

        byte[] cfgBytes = BuildCfgFixture();
        string cfgPath = WriteTemporary(cfgBytes, ".bin");
        try
        {
            string first = RunCli("cfg", cfgPath, "--base", "0x10000", "--entry", "0x10000");
            string second = RunCli("cfg", cfgPath, "--base", "0x10000", "--entry", "0x10000");
            Check(first == second, "CLI cfg is byte-identical across two runs");
            Check(!first.Contains(cfgPath, StringComparison.Ordinal) &&
                  !first.Contains(Path.GetTempPath(), StringComparison.Ordinal),
                "CLI cfg names no absolute host path");
            using JsonDocument document = JsonDocument.Parse(first);
            JsonElement root = document.RootElement;
            Check(root.GetProperty("functions").GetArrayLength() == 3 &&
                  root.GetProperty("blocks").GetArrayLength() == 8 &&
                  root.GetProperty("edges").GetArrayLength() == 11 &&
                  root.GetProperty("coverage").GetProperty("totalBytes").GetInt32() == cfgBytes.Length,
                "CLI cfg returns 3 functions, 8 blocks, 11 edges and the coverage");
        }
        finally
        {
            TryDelete(cfgPath);
        }
    }

    static string RunCli(params string[] args)
    {
        using var writer = new StringWriter();
        int exit = TheST.Emulator.Analysis.Cli.Run(args, writer);
        if (exit != 0)
        {
            throw new InvalidOperationException($"CLI '{string.Join(" ", args)}' exited {exit}: {writer}");
        }

        return writer.ToString().TrimEnd('\r', '\n');
    }

    // =========================================================================================
    // Fixtures
    // =========================================================================================

    static (byte[] Prg, byte[] Text) BuildSamplePrg()
    {
        var text = new byte[76];
        int at = 0;
        void Emit(params ushort[] words)
        {
            foreach (ushort word in words)
            {
                text[at++] = (byte)(word >> 8);
                text[at++] = (byte)word;
            }
        }

        Emit(0x203C, 0x0012, 0x3456);             // offset 0:  move.l #$00123456,d0
        Emit(0x41F9, 0x0001, 0x2340);             // offset 6:  lea $00012340,a0
        Emit(0x13C0, 0x00FF, 0x8800);             // offset 12: move.b d0,$FFFF8800
        Emit(0x3F3C, 0x003F);                     // offset 18: move.w #$003F,-(sp)
        Emit(0x4E41);                             // offset 22: trap #1
        Emit(0x508F);                             // offset 24: addq.l #8,sp
        Emit(0x3F3C, 0x0002);                     // offset 26: move.w #$0002,-(sp)  (BIOS selector 2)
        Emit(0x4E4D);                             // offset 30: trap #13
        Emit(0x3F3C, 0x0014);                     // offset 32: move.w #$0014,-(sp)  (XBIOS selector 20)
        Emit(0x4E4E);                             // offset 36: trap #14
        Emit(0x6004);                             // offset 38: bra.s +4 -> offset 44
        Emit(0x4E4F, 0x0000);                     // offset 40: data word "NO" (not executed)
        Emit(0x6700, 0x0006);                     // offset 44: beq.w +6 -> offset 52
        Emit(0x6100, 0x000A);                     // offset 48: bsr.w +10 -> offset 60
        Emit(0x4EB9, 0x0001, 0x0060);             // offset 52: jsr $00010060
        Emit(0x4E75);                             // offset 58: rts
        Emit(0x33C0, 0x00FF, 0x8240);             // offset 60: move.w d0,$FFFF8240
        Emit(0x4E75);                             // offset 66: rts
        Emit(0x2078, 0x044E);                     // offset 68: movea.l $00044E,a0
        Emit(0x4E75);                             // offset 72: rts
        text[74] = 0;
        text[75] = 0;

        const int headerSize = 28;
        const int tsize = 76;
        var prg = new byte[headerSize + tsize + 4];
        WriteU16(prg, 0, 0x601A);
        WriteU32(prg, 2, tsize);
        WriteU32(prg, 6, 0);
        WriteU32(prg, 10, 0);
        WriteU32(prg, 14, 0);
        WriteU32(prg, 18, 0);
        WriteU32(prg, 22, 0);
        WriteU16(prg, 26, 1);                     // absflag: no relocation stream
        Array.Copy(text, 0, prg, headerSize, text.Length);
        return (prg, text);
    }

    static byte[] BuildCfgFixture() =>
    [
        0x61, 0x00, 0x00, 0x0E,   // 0x10000: bsr.w +$0E -> 0x10010
        0x61, 0x00, 0x00, 0x10,   // 0x10004: bsr.w +$10 -> 0x10016
        0x67, 0x02,               // 0x10008: beq.s +2 -> 0x1000C
        0x60, 0x02,               // 0x1000A: bra.s +2 -> 0x1000E
        0x70, 0x00,               // 0x1000C: moveq #0,d0
        0x4E, 0x75,               // 0x1000E: rts
        0x70, 0x01,               // 0x10010: moveq #1,d0 (funcA)
        0x4E, 0x75,               // 0x10012: rts
        0xDE, 0xAD,               // 0x10014: data word (between functions)
        0x70, 0x02,               // 0x10016: moveq #2,d0 (funcB)
        0x4E, 0x75                // 0x10018: rts
    ];

    static byte[] BuildJumpTableFixture() =>
    [
        0x4E, 0xFB, 0x00, 0x08,   // 0x10000: jmp 8(pc,d0.w) -> table base 0x1000A
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x60, 0x04,               // 0x1000A: bra.s +4 -> 0x10010
        0x60, 0x04,               // 0x1000C: bra.s +4 -> 0x10012
        0x60, 0x04,               // 0x1000E: bra.s +4 -> 0x10014
        0x4E, 0x75,               // 0x10010: rts
        0x4E, 0x75,               // 0x10012: rts
        0x4E, 0x75                // 0x10014: rts
    ];

    static byte[] BuildStringFixture()
    {
        var bytes = new byte[44];
        // entry at 0x10000: bsr.w +$0E -> 0x10010; rts at 0x10004
        bytes[0] = 0x61;
        bytes[1] = 0x00;
        bytes[2] = 0x00;
        bytes[3] = 0x0E;
        bytes[4] = 0x4E;
        bytes[5] = 0x75;

        // function at 0x10010 (offset 16):
        WriteBytes(bytes, 16, 0x3F, 0x3C, 0x00, 0x3F);          // move.w #$003F,-(sp)
        WriteBytes(bytes, 20, 0x4E, 0x41);                      // trap #1
        WriteBytes(bytes, 22, 0x13, 0xC0, 0x00, 0xFF, 0x88, 0x00); // move.b d0,$FFFF8800
        WriteBytes(bytes, 28, 0x41, 0xF9, 0x00, 0x01, 0x00, 0x24); // lea $00010024,a0
        WriteBytes(bytes, 34, 0x4E, 0x75);                      // rts
        Encoding.ASCII.GetBytes("NO WAY").CopyTo(bytes, 36);       // 0x10024: string
        bytes[42] = 0;
        bytes[43] = 0;
        return bytes;
    }

    static void WriteBytes(byte[] target, int offset, params byte[] values)
    {
        Array.Copy(values, 0, target, offset, values.Length);
    }

    static void WriteU16(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    static void WriteU32(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    static string WriteTemporary(byte[] bytes, string extension)
    {
        string path = Path.Combine(Path.GetTempPath(),
            $"the-st-disasm-{Environment.ProcessId}-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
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
}
