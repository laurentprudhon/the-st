using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>The output of a decompilation: the manifest, the two C texts and the tier census.</summary>
public sealed class DecompiledProject
{
    public Manifest Manifest { get; init; } = null!;
    public string Declarations { get; init; } = string.Empty;
    public string Statements { get; init; } = string.Empty;
    public Census Census { get; init; } = Census.Empty;
}

/// <summary>Names bound to addresses (address names, labels, function entries and data declarations).</summary>
public sealed class NameTable
{
    readonly Dictionary<uint, string> _byAddress = new();
    readonly Dictionary<string, uint> _byName = new(StringComparer.Ordinal);

    /// <summary>Whether a hardware-register address is spelled by the machine vocabulary's enumerator (v2 only).</summary>
    public bool HardwareNames { get; init; }

    public string? Name(uint address) => _byAddress.TryGetValue(address, out string? name) ? name : null;

    public uint? Address(string name) => _byName.TryGetValue(name, out uint address) ? address : null;

    public bool ContainsAddress(uint address) => _byAddress.ContainsKey(address);

    public void Add(uint address, string name)
    {
        if (_byAddress.ContainsKey(address))
        {
            return;
        }

        _byAddress[address] = name;
        _byName[name] = address;
    }
}

/// <summary>
/// The decompiler: bytes → C. One statement per instruction, from <see cref="ControlFlow"/>'s
/// recovered code: a tier-1 operator statement when the compiler's deterministic lowering of it is
/// the exact bytes, otherwise the tier-2 mnemonic intrinsic; labels at branch targets and recovered
/// function entries; functions at their addresses (a contiguous run of decoded code is one placed
/// body); data blobs for every byte of TEXT and DATA the code does not cover, split at relocation
/// sites so the typed longwords carry the references the compiler turns back into relocations.
/// Nothing is dropped and nothing is a placeholder.
/// </summary>
public static partial class Decompiler
{
    /// <summary>
    /// Decompile a PRG. <paramref name="emitSugars"/> is the sugar-emission switch: the default
    /// (true) emits a tier-3 catalogue sugar wherever the bytes match one of its fixed lowerings
    /// (the owner's ruling, 2026-12-20), leaving every other site raw and annotated; false keeps
    /// every statement raw at tier 1/tier 2.
    /// </summary>
    public static DecompiledProject Decompile(byte[] prgBytes, uint loadBase, bool emitSugars = true,
        Notation notation = Notation.V2)
    {
        PrgFile prg = PrgFile.Parse(prgBytes);
        if (prg.Verdict != PrgVerdict.Prg || prg.Header is not { } header)
        {
            throw new ReverseCException("decompile", "prg", 0, "the file is not a GEMDOS program ($601A header expected)");
        }

        Manifest manifest = Manifest.FromPrg(prg, loadBase);
        PrgRelocatedImage relocated = prg.ApplyRelocations(loadBase);
        uint execStart = unchecked(loadBase + PrgFile.HeaderLength);
        int execLength = prg.ExecutableLength;
        byte[] image = new byte[execLength];
        Array.Copy(relocated.Bytes, PrgFile.HeaderLength, image, 0, execLength);

        // ---- the code/data gate over the relocated pointers (ControlFlow's one authority): a
        // seed is code only when a bounded trial decode from it ends at a terminator without a
        // misaligned crossing of another seed; every other seed is a data target until proven
        // otherwise. The CFG is built from the accepted code seeds alone, so cfg and decompile
        // present the same function list (a data pointer is never a function) -------------------
        (List<uint> codeSeedList, HashSet<uint> dataTargets) =
            ControlFlow.RelocatedPointerTargets(prg, relocated, loadBase);
        HashSet<uint> codeSeeds = codeSeedList.ToHashSet();
        Cfg cfg = ControlFlow.Build(image, execStart, execStart, null, codeSeedList);

        // ---- the instructions: the closure reachable from the entry and the code seeds over the
        // CFG's decodes (fall-through, branch, call and jump-table edges), never entering a data
        // target, never starting inside a relocation slot (a slot holds a relocated longword — an
        // operand field of an instruction that began before it, or a pointer — and a decode that
        // starts inside it is the low word of a pointer read as code) and never overlapping an
        // instruction already placed. A decode that is only reachable through a seed the gate
        // rejected was a data table's bytes read as code --------------------------------------
        var relocationSlots = new bool[execLength];
        foreach (uint fixup in prg.Fixups)
        {
            for (int i = 0; i < 4 && fixup + (uint)i < (uint)execLength; i++)
            {
                relocationSlots[fixup + (uint)i] = true;
            }
        }

        Instruction[] instructions = Reachable(cfg, execStart, unchecked(execStart + (uint)execLength),
            codeSeeds, dataTargets, relocationSlots);

        var fixupAddresses = new HashSet<uint>();
        foreach (uint fixup in prg.Fixups)
        {
            // Relocation offsets count from the start of TEXT (GEMDOS's rule).
            fixupAddresses.Add(unchecked(execStart + fixup));
        }

        return BuildProject(manifest, cfg, image, execStart, instructions, fixupAddresses, null, emitSugars, notation);
    }

    /// <summary>
    /// Decompile a ROM image: no PRG header, no relocation stream, no DATA segment — the image's own
    /// bytes from <paramref name="loadBase"/> are the whole program (its first 28 bytes are the
    /// image's own start-up code and vectors, decompiled like any other byte). The symbol table's
    /// <c>T</c> entries inside the image are code seeds (RAM sysvars below the base never seed or
    /// name anything); the CFG also discovers the vector handlers a decoded
    /// <c>move.l #handler,vector</c> installs. A symbol at a recovered function entry names the
    /// function; a <c>D</c> symbol names the data piece at its address.
    /// </summary>
    public static DecompiledProject DecompileRom(byte[] image, uint loadBase, SymbolTable? symbols = null, bool emitSugars = true,
        Notation notation = Notation.V2)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Length == 0 || (image.Length & 1) != 0)
        {
            throw new ReverseCException("decompile", "rom", 0, "a ROM image must be a non-empty, even-length byte array");
        }

        Manifest manifest = Manifest.FromRom(image, loadBase);
        uint execStart = loadBase;
        uint execEnd = unchecked(loadBase + (uint)image.Length);
        // The v2 emitter knows the EmuTOS ROM's data symbols the linker spells T (font headers,
        // version string): they do not seed code. The legacy notation keeps its frozen census.
        bool romData = notation == Notation.V2 && EmutosRomData.Matches(image, loadBase);
        var seeds = new List<uint>();
        if (symbols is not null)
        {
            foreach (SymbolEntry entry in symbols.Entries)
            {
                if (romData && EmutosRomData.IsDataSymbol(entry.Address))
                {
                    continue;
                }

                if (entry.Type == "T" && entry.Address >= loadBase && (long)entry.Address + 2 <= execEnd &&
                    ((entry.Address - loadBase) & 1) == 0)
                {
                    seeds.Add(entry.Address);
                }
            }
        }

        seeds = seeds.Distinct().OrderBy(address => address).ToList();
        Cfg cfg = ControlFlow.Build(image, loadBase, loadBase, symbols, seeds);

        // Symbol text addresses are evidence, not guesses: every CFG function entry is a code seed
        // as it stands — the relocation gate's terminator trial is for pointers, and a real routine
        // can contain a non-68000 word (the start-up stub's movec), which a linear trial would drop.
        // No data targets and no relocation slots: a ROM has no relocation stream.
        HashSet<uint> codeSeeds = cfg.Functions
            .Select(function => function.Entry)
            .Where(address => address != execStart)
            .ToHashSet();
        Instruction[] instructions = Reachable(cfg, execStart, execEnd, codeSeeds, new HashSet<uint>(),
            new bool[image.Length]);

        return BuildProject(manifest, cfg, image, execStart, instructions, new HashSet<uint>(), symbols, emitSugars, notation);
    }

    static bool IsCandidateName(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        char first = name[0];
        if (!(char.IsAsciiLetter(first) || first == '_'))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            char c = name[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                return false;
            }
        }

        return name is not ("if" or "while" or "do" or "for" or "else" or "goto" or "struct" or "const" or "void");
    }

    static DecompiledProject BuildProject(Manifest manifest, Cfg cfg, byte[] image, uint execStart,
        Instruction[] instructions, HashSet<uint> fixupAddresses, SymbolTable? symbols, bool emitSugars, Notation notation)
    {
        return notation == Notation.Old
            ? BuildProjectOld(manifest, cfg, image, execStart, instructions, fixupAddresses, symbols, emitSugars)
            : BuildProjectV2(manifest, cfg, image, execStart, instructions, fixupAddresses, symbols, emitSugars);
    }

    static DecompiledProject BuildProjectOld(Manifest manifest, Cfg cfg, byte[] image, uint execStart,
        Instruction[] instructions, HashSet<uint> fixupAddresses, SymbolTable? symbols, bool emitSugars)
    {
        int execLength = image.Length;
        uint execEnd = unchecked(execStart + (uint)execLength);
        var instructionByAddress = new Dictionary<uint, Instruction>();
        foreach (Instruction instruction in instructions)
        {
            instructionByAddress[instruction.Address] = instruction;
        }

        var functionEntries = new HashSet<uint>(
            cfg.Functions.Select(function => function.Entry).Where(instructionByAddress.ContainsKey));
        foreach (JumpTable table in cfg.JumpTables)
        {
            foreach (uint target in table.Targets)
            {
                if (instructionByAddress.ContainsKey(target))
                {
                    functionEntries.Add(target);
                }
            }
        }

        // ---- runs: maximal contiguous sequences of the decoded instructions --------------------
        var runs = new List<List<Instruction>>();
        foreach (Instruction instruction in instructions)
        {
            // A ROM is a collection of functions packed back to back: every recovered function entry
            // starts its own placed function (so the debugger's view names the TOS function, not the
            // long contiguous run the bytes happen to form). A PRG keeps the run-based placement.
            bool startsFunction = manifest.IsRom && functionEntries.Contains(instruction.Address);
            if (!startsFunction && runs.Count > 0 && runs[^1][^1].EndAddress == instruction.Address)
            {
                runs[^1].Add(instruction);
            }
            else
            {
                runs.Add([instruction]);
            }
        }

        // ---- names --------------------------------------------------------------------------
        var symbolFunctionNames = new Dictionary<uint, string>();
        var symbolDataNames = new Dictionary<uint, string>();
        int symbolsInImage = 0;
        if (symbols is not null)
        {
            foreach (SymbolEntry entry in symbols.Entries)
            {
                if (entry.Address < execStart || (long)entry.Address + 2 > (long)execEnd)
                {
                    continue;
                }

                symbolsInImage++;
                if (!IsCandidateName(entry.Name))
                {
                    continue;
                }

                if (entry.Type == "T" && !symbolFunctionNames.ContainsKey(entry.Address))
                {
                    symbolFunctionNames[entry.Address] = entry.Name;
                }

                if (entry.Type == "D" && !symbolDataNames.ContainsKey(entry.Address))
                {
                    symbolDataNames[entry.Address] = entry.Name;
                }
            }
        }

        var names = new NameTable();
        var usedNames = new HashSet<string>(StringComparer.Ordinal);

        string DeclareName(uint address, string desired)
        {
            if (names.Name(address) is { } existing)
            {
                return existing;
            }

            string candidate = desired;
            int suffix = 2;
            while (!usedNames.Add(candidate))
            {
                candidate = desired + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            names.Add(address, candidate);
            return candidate;
        }

        foreach (List<Instruction> run in runs)
        {
            uint head = run[0].Address;
            bool isFunction = functionEntries.Contains(head);
            string desired = isFunction && symbolFunctionNames.TryGetValue(head, out string? symbolName)
                ? symbolName
                : (isFunction ? "sub_" : "L_") + Hex8(head);
            DeclareName(head, desired);
        }

        foreach (uint entry in functionEntries.OrderBy(value => value))
        {
            if (instructionByAddress.ContainsKey(entry))
            {
                DeclareName(entry, symbolFunctionNames.TryGetValue(entry, out string? symbolName)
                    ? symbolName
                    : "sub_" + Hex8(entry));
            }
        }

        foreach (Instruction instruction in instructions)
        {
            if (instruction.Target is { } target && instructionByAddress.ContainsKey(target))
            {
                DeclareName(target, "L_" + Hex8(target));
            }
        }

        // ---- data: the complement of the instruction bytes, split at relocation sites and (for a
        // symbol-named ROM) at the data symbols' own addresses -------------------------------
        bool[] isCode = new bool[execLength];
        foreach (Instruction instruction in instructions)
        {
            for (int i = 0; i < instruction.Length; i++)
            {
                long at = (long)instruction.Address - execStart + i;
                if (at >= 0 && at < execLength)
                {
                    isCode[at] = true;
                }
            }
        }

        var dataBoundaries = new SortedSet<uint>(fixupAddresses);
        foreach (uint address in symbolDataNames.Keys)
        {
            dataBoundaries.Add(address);
        }

        var dataDecls = new List<(uint Address, string Text, int Length)>();
        int index = 0;
        while (index < execLength)
        {
            if (isCode[index])
            {
                index++;
                continue;
            }

            int start = index;
            while (index < execLength && !isCode[index])
            {
                index++;
            }

            int end = index;
            int cursor = start;
            while (cursor < end)
            {
                uint address = unchecked(execStart + (uint)cursor);
                if (fixupAddresses.Contains(address) && cursor + 4 <= end)
                {
                    uint value = ReadLong(image, cursor);
                    string name = DeclareName(address, symbolDataNames.TryGetValue(address, out string? symbolName)
                        ? symbolName
                        : "d_" + Hex8(address));
                    dataDecls.Add((address, $"u32 {name} @ 0x{Hex8(address)} = 0x{Hex8(value)};\n", 4));
                    cursor += 4;
                    continue;
                }

                int pieceStart = cursor;
                int next = end;
                foreach (uint boundary in dataBoundaries)
                {
                    if (boundary <= address)
                    {
                        continue;
                    }

                    int offset = (int)(boundary - execStart);
                    if (offset >= end)
                    {
                        break;
                    }

                    if (fixupAddresses.Contains(boundary) && offset + 4 > end)
                    {
                        continue;
                    }

                    next = offset;
                    break;
                }

                int length = next - pieceStart;
                uint pieceAddress = unchecked(execStart + (uint)pieceStart);
                string pieceName = DeclareName(pieceAddress, symbolDataNames.TryGetValue(pieceAddress, out string? dataSymbol)
                    ? dataSymbol
                    : "d_" + Hex8(pieceAddress));
                dataDecls.Add((pieceAddress, RenderByteArray(pieceName, pieceAddress, image, pieceStart, length), length));
                cursor = next;
            }
        }

        dataDecls.Sort((a, b) => a.Address.CompareTo(b.Address));

        // ---- render the statements ------------------------------------------------------------
        var statementsText = new StringBuilder();
        statementsText.Append("// the reversible C of the program at base 0x").Append(Hex8(manifest.LoadBase))
            .Append(" — one statement per instruction; renames and types are free, the round trip decides.\n");
        statementsText.Append("// The machine's objects are declared in declarations.c. Tier 1 is the operator form (the\n");
        statementsText.Append("// compiler's lowering of it is the exact bytes); tier 2 is the mnemonic intrinsic; tier 3 is a\n");
        statementsText.Append("// catalogue sugar (an OS call or a machine idiom) the bytes match exactly.\n");

        var familyCounts = new Dictionary<M68000.Family, (int Total, int Tier1, int Tier2, int Tier3)>();
        var sugarStatements = new Dictionary<SugarClass, int>();
        var sugarInstructions = new Dictionary<SugarClass, int>();
        int totalInstructions = 0, tier1 = 0, tier2 = 0, tier3 = 0, statementCount = 0;

        foreach (List<Instruction> run in runs)
        {
            uint head = run[0].Address;
            string functionName = names.Name(head)!;
            statementsText.Append('\n');
            statementsText.Append("void ").Append(functionName).Append("(void) @ 0x").Append(Hex8(head)).Append(" {\n");
            for (int position = 0; position < run.Count; )
            {
                Instruction instruction = run[position];
                string? label = instruction.Address == head ? null : names.Name(instruction.Address);
                if (label is not null)
                {
                    statementsText.Append(label).Append(":\n");
                }

                int covered = 1;
                int tier;
                string text;
                SugarEntry? sugarEntry = null;
                if (emitSugars && TryMatchSugar(run, position, names, out RStmt sugar, out SugarEntry matched, out int span))
                {
                    text = Renderer.Render(sugar);
                    tier = 3;
                    covered = span;
                    sugarEntry = matched;
                }
                else
                {
                    (text, tier) = RenderStatement(instruction, names, Notation.Old);
                }

                statementsText.Append("  ").Append(text).Append("  // 0x").Append(Hex8(instruction.Address))
                    .Append("  ").Append(instruction.Text);
                for (int k = 0; k < covered; k++)
                {
                    AppendAnnotations(statementsText, run[position + k]);
                }

                statementsText.Append('\n');
                statementCount++;
                if (tier == 3 && sugarEntry is not null)
                {
                    sugarStatements[sugarEntry.Class] = sugarStatements.TryGetValue(sugarEntry.Class, out int statements)
                        ? statements + 1
                        : 1;
                    sugarInstructions[sugarEntry.Class] = sugarInstructions.TryGetValue(sugarEntry.Class, out int coveredCount)
                        ? coveredCount + covered
                        : covered;
                }

                for (int k = 0; k < covered; k++)
                {
                    Instruction coveredInstruction = run[position + k];
                    totalInstructions++;
                    if (tier == 1)
                    {
                        tier1++;
                    }
                    else if (tier == 2)
                    {
                        tier2++;
                    }
                    else
                    {
                        tier3++;
                    }

                    familyCounts.TryGetValue(coveredInstruction.Family, out (int Total, int Tier1, int Tier2, int Tier3) counts);
                    counts.Total++;
                    if (tier == 1)
                    {
                        counts.Tier1++;
                    }
                    else if (tier == 2)
                    {
                        counts.Tier2++;
                    }
                    else
                    {
                        counts.Tier3++;
                    }

                    familyCounts[coveredInstruction.Family] = counts;
                }

                position += covered;
            }

            statementsText.Append("}\n");
        }

        // ---- declarations text ------------------------------------------------------------------
        var declarationsText = new StringBuilder();
        declarationsText.Append(MachineObjects.Header());
        declarationsText.Append("// placed data — every byte of TEXT and DATA the code does not cover; a relocated longword (an\n");
        declarationsText.Append("// original relocation slot) is a u32 whose value is the address the code runs with.\n");
        foreach ((uint _, string text, int _) in dataDecls)
        {
            declarationsText.Append(text);
        }

        var families = familyCounts
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new FamilyCensus(pair.Key, pair.Value.Total, pair.Value.Tier1, pair.Value.Tier2, pair.Value.Tier3))
            .ToImmutableArray();
        var sugarClasses = sugarStatements
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new SugarClassCensus(pair.Key, pair.Value, sugarInstructions[pair.Key]))
            .ToImmutableArray();

        int symbolsResolved = 0;
        if (symbols is not null)
        {
            var dataAddresses = new HashSet<uint>(dataDecls.Select(declaration => declaration.Address));
            foreach (SymbolEntry entry in symbols.Entries)
            {
                if (entry.Address < execStart || (long)entry.Address + 2 > (long)execEnd ||
                    !IsCandidateName(entry.Name))
                {
                    continue;
                }

                if ((functionEntries.Contains(entry.Address) || dataAddresses.Contains(entry.Address)) &&
                    names.Name(entry.Address) == entry.Name)
                {
                    symbolsResolved++;
                }
            }
        }

        int dataBytes = dataDecls.Sum(declaration => declaration.Length);
        var census = new Census(totalInstructions, tier1, tier2, tier3, families)
        {
            SugarClasses = sugarClasses,
            Statements = statementCount,
            Functions = functionEntries.Count,
            DataBytes = dataBytes,
            SymbolsResolved = symbolsResolved,
            SymbolsInImage = symbolsInImage,
            UnknownBytes = cfg.Coverage.UnknownBytes,
            CodeBytes = execLength - dataBytes
        };

        return new DecompiledProject
        {
            Manifest = manifest,
            Declarations = declarationsText.ToString(),
            Statements = statementsText.ToString(),
            Census = census
        };
    }

    // ---- tier-3 catalogue sugars: the matcher the decompiler alone uses ------------------------
    //
    // A sugar is emitted only when the bytes are exactly the sugar's fixed lowering: the candidate
    // call statement is lowered through the compiler's own Lowerer and must reproduce the consumed
    // instructions word for word. Anything else stays raw. A label or function entry inside the
    // span refuses the match (a name in the middle would be dropped).

    static bool TryMatchSugar(List<Instruction> run, int index, NameTable? names,
                              out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        bool matched = TryMatchOsCall(run, index, names, out statement, out entry, out consumed) ||
                       TryMatchPackedOsCall(run, index, names, out statement, out entry, out consumed) ||
                       TryMatchPsgWrite(run, index, names, out statement, out entry, out consumed) ||
                       TryMatchSingleIdiom(run, index, names, out statement, out entry, out consumed);
        if (!matched)
        {
            statement = null!;
            entry = null!;
            consumed = 0;
            return false;
        }

        if (names is not null)
        {
            for (int k = 1; k < consumed; k++)
            {
                if (names.ContainsAddress(run[index + k].Address))
                {
                    statement = null!;
                    entry = null!;
                    consumed = 0;
                    return false;
                }
            }
        }

        return true;
    }

    static bool MatchesSequence(RStmt statement, List<Instruction> run, int index, int count, NameTable? names)
    {
        try
        {
            uint address = run[index].Address;
            var env = new LowerEnv
            {
                Address = address,
                Symbols = name => names?.Address(name) ?? AddressFromLabelName(name)
            };
            if (names?.HardwareNames == true)
            {
                MachineVocabulary.ApplyConstants(env);
            }

            var outcome = new LowerOutcome();
            Lowerer.LowerInto(statement, env, outcome);
            int wordCount = 0;
            for (int k = 0; k < count; k++)
            {
                wordCount += run[index + k].Words.Length;
            }

            if (outcome.Words.Count != wordCount)
            {
                return false;
            }

            int at = 0;
            for (int k = 0; k < count; k++)
            {
                foreach (ushort word in run[index + k].Words)
                {
                    if (outcome.Words[at] != word)
                    {
                        return false;
                    }

                    at++;
                }
            }

            return true;
        }
        catch (ReverseCException)
        {
            return false;
        }
    }

    static uint? AbsoluteAddress(Operand operand)
    {
        if (operand.Kind == OperandKind.AbsoluteLong)
        {
            return operand.Value & 0x00FF_FFFF;
        }

        if (operand.Kind == OperandKind.AbsoluteShort)
        {
            return AbsShortValue(operand) & 0x00FF_FFFF;
        }

        return null;
    }

    static bool IsPushToSp(Instruction instruction)
    {
        if (instruction.Family == M68000.Family.Pea)
        {
            return true;
        }

        if (instruction.Family == M68000.Family.Clr)
        {
            return instruction.Operands.Length == 1 && instruction.Operands[0].Kind == OperandKind.PreDecrement &&
                   instruction.Operands[0].Register == 7 && instruction.Size is 1 or 2;
        }

        return instruction.Family == M68000.Family.Move && instruction.Operands.Length == 2 &&
               instruction.Operands[1].Kind == OperandKind.PreDecrement && instruction.Operands[1].Register == 7 &&
               instruction.Size is 1 or 2;
    }

    static int PushWidth(Instruction instruction)
    {
        if (instruction.Family == M68000.Family.Pea)
        {
            return 4;
        }

        if (instruction.Family == M68000.Family.Clr)
        {
            return instruction.Size == 1 ? 2 : instruction.Size == 2 ? 4 : -1;
        }

        if (instruction.Family == M68000.Family.Move)
        {
            return instruction.Size == 1 ? 2 : instruction.Size == 2 ? 4 : -1;
        }

        return -1;
    }

    static RExpr? PushArgument(Instruction push, int sizeCode, NameTable? names)
    {
        if (push.Family == M68000.Family.Pea)
        {
            if (sizeCode != 2)
            {
                return null;
            }

            try
            {
                return new RCall("pea", ImmutableArray.Create(AddrExpr(push.Operands[0], names)));
            }
            catch (ReverseCException)
            {
                return null;
            }
        }

        if (push.Family == M68000.Family.Clr)
        {
            return new RCall("clr", ImmutableArray<RExpr>.Empty);
        }

        try
        {
            return OperandExpression(push.Operands[0], sizeCode, names);
        }
        catch (ReverseCException)
        {
            return null;
        }
    }

    static RExpr? OperandExpressionOrNull(Operand operand, int aliasSize, NameTable? names)
    {
        try
        {
            return OperandExpression(operand, aliasSize, names);
        }
        catch (ReverseCException)
        {
            return null;
        }
    }

    static bool ByteImmediate(Instruction instruction, out uint value)
    {
        value = instruction.Operands.Length > 0 ? instruction.Operands[0].Value & 0xFF : 0;
        return instruction.Family == M68000.Family.Move && instruction.Size == 0 &&
               instruction.Operands.Length == 2 && instruction.Operands[0].Kind == OperandKind.Immediate;
    }

    static bool IsConstantByteWrite(Instruction instruction, uint address, out uint value)
    {
        value = 0;
        if (!ByteImmediate(instruction, out uint immediate) ||
            AbsoluteAddress(instruction.Operands[1]) != (address & 0x00FF_FFFF))
        {
            return false;
        }

        value = immediate;
        return true;
    }

    static bool MatchVariants(string[] sugarNames, RExpr[] args, List<Instruction> run, int index, int span,
                              NameTable? names, out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        if (index + span > run.Count)
        {
            return false;
        }

        foreach (string sugarName in sugarNames)
        {
            if (!SugarRegistry.TryFind(sugarName, out SugarEntry candidate) || !candidate.Fixed)
            {
                continue;
            }

            var call = new RCallStmt(sugarName, args.ToImmutableArray());
            if (!MatchesSequence(call, run, index, span, names))
            {
                continue;
            }

            statement = call;
            entry = candidate;
            consumed = span;
            return true;
        }

        return false;
    }

    static bool TryMatchOsCall(List<Instruction> run, int index, NameTable? names,
                               out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        int at = index;
        var pushes = new List<Instruction>();
        while (at < run.Count && IsPushToSp(run[at]))
        {
            pushes.Add(run[at]);
            at++;
        }

        if (pushes.Count == 0 || at >= run.Count)
        {
            return false;
        }

        Instruction trap = run[at];
        if (trap.Family != M68000.Family.Trap)
        {
            return false;
        }

        string? family = trap.TrapVector switch { 1 => "GEMDOS", 13 => "BIOS", 14 => "XBIOS", _ => null };
        if (family is null)
        {
            return false;
        }

        Instruction selectorPush = pushes[^1];
        if (selectorPush.Family != M68000.Family.Move || selectorPush.Size != 1 || selectorPush.Words.Length != 2 ||
            selectorPush.Operands[0].Kind != OperandKind.Immediate)
        {
            return false;
        }

        int selector = (int)(selectorPush.Operands[0].Value & 0xFFFF);
        TrapRow? row = TrapTable.Find(trap.TrapVector, family, selector);
        if (row is null || row.StackArguments.Length != pushes.Count - 1)
        {
            return false;
        }

        ImmutableArray<SugarEntry> variants = SugarRegistry.OsCallVariants(SugarRegistry.OsCallName(row));
        if (variants.IsDefaultOrEmpty)
        {
            return false;
        }

        var args = new List<RExpr>();
        int count = row.StackArguments.Length;
        for (int argumentIndex = 0; argumentIndex < count; argumentIndex++)
        {
            Instruction push = pushes[count - 1 - argumentIndex];
            TrapArgument argument = row.StackArguments[argumentIndex];
            int sizeCode = argument.Size == 4 ? 2 : 1;
            if (PushWidth(push) != argument.Size)
            {
                return false;
            }

            RExpr? expression = PushArgument(push, sizeCode, names);
            if (expression is null)
            {
                return false;
            }

            args.Add(expression);
        }

        foreach (SugarEntry variant in variants)
        {
            if (!variant.Fixed)
            {
                continue;
            }

            int span = variant.Cleanup == OsCleanupStyle.NoAdjust ? at + 1 - index : at + 2 - index;
            if (index + span > run.Count)
            {
                continue;
            }

            var call = new RCallStmt(variant.Name, args.ToImmutableArray());
            if (!MatchesSequence(call, run, index, span, names))
            {
                continue;
            }

            statement = call;
            entry = variant;
            consumed = span;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The packed-Pea BIOS/XBIOS call forms: a compiler packs two word slots into one
    /// <c>pea $XXXXXXXX</c> long. Two shapes, each with one fixed lowering:
    ///   selpack: pea((selector &lt;&lt; 16) | arg0) [remaining args pushed before it] ; trap — the Pea
    ///            carries the selector word (high) and the first word argument (low); no selector push;
    ///   pack:    [remaining args] ; pea((arg0 &lt;&lt; 16) | arg1) ; move.w #selector,-(sp) ; trap — the
    ///            Pea carries the first two word arguments, the selector is pushed separately.
    /// The candidate statement is lowered through the same compiler and must reproduce the exact words.
    /// </summary>
    static bool TryMatchPackedOsCall(List<Instruction> run, int index, NameTable? names,
                                     out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        int at = index;
        var pushes = new List<Instruction>();
        while (at < run.Count && IsPushToSp(run[at]))
        {
            pushes.Add(run[at]);
            at++;
        }

        if (pushes.Count == 0 || at >= run.Count)
        {
            return false;
        }

        Instruction trap = run[at];
        if (trap.Family != M68000.Family.Trap || trap.TrapVector is not (13 or 14))
        {
            return false;
        }

        string family = trap.TrapVector == 13 ? "BIOS" : "XBIOS";

        // ---- shape pack: [prefix args] pea(arg0|arg1) move.w #selector,-(sp) trap --------------
        Instruction lastPush = pushes[^1];
        if (pushes.Count >= 2 && lastPush.Family == M68000.Family.Move && lastPush.Size == 1 &&
            lastPush.Words.Length == 2 && lastPush.Operands.Length == 2 &&
            lastPush.Operands[0].Kind == OperandKind.Immediate &&
            lastPush.Operands[1].Kind == OperandKind.PreDecrement && lastPush.Operands[1].Register == 7 &&
            TryDecodePackedPea(pushes[^2], out uint packHigh, out uint packLow))
        {
            int selector = (int)(lastPush.Operands[0].Value & 0xFFFF);
            TrapRow? row = TrapTable.Find(trap.TrapVector, family, selector);
            if (row is not null && SugarRegistry.HasPackedArgumentsVariant(row))
            {
                int argumentCount = row.StackArguments.Length;
                int prefixCount = pushes.Count - 2;
                if (prefixCount == argumentCount - 2)
                {
                    RExpr?[] args = new RExpr?[argumentCount];
                    args[0] = Number((int)packHigh);
                    args[1] = Number((int)packLow);
                    bool ok = true;
                    for (int k = 0; k < prefixCount && ok; k++)
                    {
                        int argumentIndex = argumentCount - 1 - k;
                        TrapArgument argument = row.StackArguments[argumentIndex];
                        Instruction push = pushes[k];
                        int sizeCode = argument.Size == 4 ? 2 : 1;
                        RExpr? expression = PushWidth(push) == argument.Size ? PushArgument(push, sizeCode, names) : null;
                        if (expression is null)
                        {
                            ok = false;
                            break;
                        }

                        args[argumentIndex] = expression;
                    }

                    if (ok && TryMatchPackedVariant(row, args, SugarIdiom.PackedArgumentsPea, run, index, at, names,
                            out statement, out entry, out consumed))
                    {
                        return true;
                    }
                }
            }
        }

        // ---- shape selpack: [prefix args] pea(selector|arg0) trap ------------------------------
        if (TryDecodePackedPea(pushes[^1], out uint selpackHigh, out uint selpackLow))
        {
            int selector = (int)selpackHigh;
            TrapRow? row = TrapTable.Find(trap.TrapVector, family, selector);
            if (row is not null && SugarRegistry.HasPackedSelectorVariant(row))
            {
                int argumentCount = row.StackArguments.Length;
                int prefixCount = pushes.Count - 1;
                if (prefixCount == argumentCount - 1)
                {
                    RExpr?[] args = new RExpr?[argumentCount];
                    args[0] = Number((int)selpackLow);
                    bool ok = true;
                    for (int k = 0; k < prefixCount && ok; k++)
                    {
                        int argumentIndex = argumentCount - 1 - k;
                        TrapArgument argument = row.StackArguments[argumentIndex];
                        Instruction push = pushes[k];
                        int sizeCode = argument.Size == 4 ? 2 : 1;
                        RExpr? expression = PushWidth(push) == argument.Size ? PushArgument(push, sizeCode, names) : null;
                        if (expression is null)
                        {
                            ok = false;
                            break;
                        }

                        args[argumentIndex] = expression;
                    }

                    if (ok && TryMatchPackedVariant(row, args, SugarIdiom.PackedSelectorPea, run, index, at, names,
                            out statement, out entry, out consumed))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    static bool TryDecodePackedPea(Instruction instruction, out uint high, out uint low)
    {
        high = 0;
        low = 0;
        if (instruction.Family != M68000.Family.Pea || instruction.Operands.Length != 1 ||
            instruction.Operands[0].Kind != OperandKind.AbsoluteLong)
        {
            return false;
        }

        uint value = instruction.Operands[0].Value;
        high = (value >> 16) & 0xFFFF;
        low = value & 0xFFFF;
        return true;
    }

    static bool TryMatchPackedVariant(TrapRow row, RExpr?[] args, SugarIdiom idiom, List<Instruction> run,
                                      int index, int trapAt, NameTable? names,
                                      out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        ImmutableArray<SugarEntry> variants = SugarRegistry.PackedOsCallVariants(SugarRegistry.OsCallName(row));
        if (variants.IsDefaultOrEmpty || args.Any(argument => argument is null))
        {
            return false;
        }

        var arguments = args.Select(argument => argument!).ToImmutableArray();
        foreach (SugarEntry variant in variants)
        {
            if (!variant.Fixed || variant.Idiom != idiom)
            {
                continue;
            }

            int span = variant.Cleanup == OsCleanupStyle.NoAdjust ? trapAt + 1 - index : trapAt + 2 - index;
            if (index + span > run.Count)
            {
                continue;
            }

            var call = new RCallStmt(variant.Name, arguments);
            if (!MatchesSequence(call, run, index, span, names))
            {
                continue;
            }

            statement = call;
            entry = variant;
            consumed = span;
            return true;
        }

        return false;
    }

    static bool TryMatchPsgWrite(List<Instruction> run, int index, NameTable? names,
                                 out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        if (index + 1 >= run.Count)
        {
            return false;
        }

        if (!IsConstantByteWrite(run[index], 0xFF8800, out uint reg) || reg > 15)
        {
            return false;
        }

        Instruction data = run[index + 1];
        if (data.Family != M68000.Family.Move || data.Size != 0 || data.Operands.Length != 2 ||
            data.Operands[0].Kind == OperandKind.AddressRegister ||
            AbsoluteAddress(data.Operands[1]) != 0xFF8802)
        {
            return false;
        }

        RExpr? value = OperandExpressionOrNull(data.Operands[0], 0, names);
        if (value is null)
        {
            return false;
        }

        return MatchVariants(new[] { "psg_write", "psg_write_l", "psg_write_l28", "psg_write_l32" }, new RExpr[] { Number(reg), value },
            run, index, 2, names, out statement, out entry, out consumed);
    }

    static bool TryMatchSingleIdiom(List<Instruction> run, int index, NameTable? names,
                                    out RStmt statement, out SugarEntry entry, out int consumed)
    {
        statement = null!;
        entry = null!;
        consumed = 0;
        Instruction instruction = run[index];

        if (instruction.Family == M68000.Family.Move && instruction.Operands.Length == 2)
        {
            uint? address = AbsoluteAddress(instruction.Operands[1]);
            if (address is null)
            {
                return false;
            }

            uint target = address.Value;

            // PSG select: move.b #reg,$FF8800
            if (IsConstantByteWrite(instruction, 0xFF8800, out uint reg) && reg <= 15)
            {
                return MatchVariants(new[] { "psg_select", "psg_select_l", "psg_select_l28", "psg_select_l32" }, new RExpr[] { Number(reg) },
                    run, index, 1, names, out statement, out entry, out consumed);
            }

            // Palette write: move.w word,$FF8240 + 2*index
            if (instruction.Size == 1 && target >= 0xFF8240 && target <= 0xFF825E && ((target - 0xFF8240) & 1) == 0)
            {
                RExpr? word = OperandExpressionOrNull(instruction.Operands[0], 1, names);
                if (word is null)
                {
                    return false;
                }

                int paletteIndex = (int)((target - 0xFF8240) / 2);
                return MatchVariants(new[] { "palette_set", "palette_set_l", "palette_set_l28", "palette_set_l32" }, new RExpr[] { Number(paletteIndex), word },
                    run, index, 1, names, out statement, out entry, out consumed);
            }

            // Shifter mode: move.b #mode,$FF8260
            if (IsConstantByteWrite(instruction, 0xFF8260, out uint mode) && mode <= 3)
            {
                return MatchVariants(new[] { "shifter_mode", "shifter_mode_l", "shifter_mode_l28", "shifter_mode_l32" }, new RExpr[] { Number(mode) },
                    run, index, 1, names, out statement, out entry, out consumed);
            }

            // MFP enable / ack: move.b #mask,$FFFA09/$FFFA07 or $FFFA11/$FFFA0F, exactly one bit moved
            if (ByteImmediate(instruction, out uint mask) && target is 0xFFFA09 or 0xFFFA07 or 0xFFFA11 or 0xFFFA0F)
            {
                bool enable = target is 0xFFFA09 or 0xFFFA07;
                uint moved = enable ? mask : (~mask) & 0xFF;
                if (moved == 0 || (moved & (moved - 1)) != 0)
                {
                    return false;
                }

                int bit = 0;
                while ((moved >> bit) > 1)
                {
                    bit++;
                }

                int source = bit + (target is 0xFFFA07 or 0xFFFA0F ? 8 : 0);
                return MatchVariants(enable ? new[] { "mfp_enable", "mfp_enable_l", "mfp_enable_l28", "mfp_enable_l32" } : new[] { "mfp_ack", "mfp_ack_l", "mfp_ack_l28", "mfp_ack_l32" },
                    new RExpr[] { Number(source) }, run, index, 1, names, out statement, out entry, out consumed);
            }

            // Vector install: move.l handler,vectorSlot (a catalogue LowMemoryMap vector row)
            if (instruction.Size == 2 && LowMemoryMap.Rows.Any(row => row.IsVector && row.Address == target))
            {
                RExpr? handler = OperandExpressionOrNull(instruction.Operands[0], 2, names);
                if (handler is null)
                {
                    return false;
                }

                RExpr slotExpr = names?.HardwareNames == true && MachineVocabulary.TryVectorName(target, out string? vectorName)
                    ? new RIdent(vectorName)
                    : Number(target);
                return MatchVariants(new[] { "vector_install", "vector_install_l", "vector_install_l28", "vector_install_l32" },
                    new RExpr[] { slotExpr, handler }, run, index, 1, names, out statement, out entry, out consumed);
            }

            return false;
        }

        // Shifter mode clear: clr.b $FF8260
        if (instruction.Family == M68000.Family.Clr && instruction.Size == 0 && instruction.Operands.Length == 1 &&
            AbsoluteAddress(instruction.Operands[0]) == 0xFF8260)
        {
            return MatchVariants(new[] { "shifter_mode_clr", "shifter_mode_clr_l", "shifter_mode_clr_l28", "shifter_mode_clr_l32" }, Array.Empty<RExpr>(),
                run, index, 1, names, out statement, out entry, out consumed);
        }

        // Palette add: addi.w #word,$FF8240 + 2*index
        if (instruction.Family == M68000.Family.Addi && instruction.Size == 1 && instruction.Operands.Length == 2 &&
            instruction.Operands[0].Kind == OperandKind.Immediate && AbsoluteAddress(instruction.Operands[1]) is { } addTarget &&
            addTarget >= 0xFF8240 && addTarget <= 0xFF825E && ((addTarget - 0xFF8240) & 1) == 0)
        {
            int paletteIndex = (int)((addTarget - 0xFF8240) / 2);
            uint word = instruction.Operands[0].Value & 0xFFFF;
            return MatchVariants(new[] { "palette_add", "palette_add_l", "palette_add_l28", "palette_add_l32" },
                new RExpr[] { Number(paletteIndex), Number(word) }, run, index, 1, names, out statement, out entry, out consumed);
        }

        // MFP enable read-modify-write: bset.b #bit,$FFFA09/$FFFA07
        if (instruction.Family == M68000.Family.Bset && instruction.Operands.Length == 2 &&
            instruction.Operands[0].Kind == OperandKind.Immediate && AbsoluteAddress(instruction.Operands[1]) is { } setTarget &&
            setTarget is 0xFFFA09 or 0xFFFA07)
        {
            int bit = (int)(instruction.Operands[0].Value & 7);
            int source = bit + (setTarget == 0xFFFA07 ? 8 : 0);
            return MatchVariants(new[] { "mfp_enable_bset", "mfp_enable_bset_l", "mfp_enable_bset_l28", "mfp_enable_bset_l32" }, new RExpr[] { Number(source) },
                run, index, 1, names, out statement, out entry, out consumed);
        }

        // MFP ack read-modify-write: bclr.b #bit,$FFFA11/$FFFA0F
        if (instruction.Family == M68000.Family.Bclr && instruction.Operands.Length == 2 &&
            instruction.Operands[0].Kind == OperandKind.Immediate && AbsoluteAddress(instruction.Operands[1]) is { } clrTarget &&
            clrTarget is 0xFFFA11 or 0xFFFA0F)
        {
            int bit = (int)(instruction.Operands[0].Value & 7);
            int source = bit + (clrTarget == 0xFFFA0F ? 8 : 0);
            return MatchVariants(new[] { "mfp_ack_bclr", "mfp_ack_bclr_l", "mfp_ack_bclr_l28", "mfp_ack_bclr_l32" }, new RExpr[] { Number(source) },
                run, index, 1, names, out statement, out entry, out consumed);
        }

        return false;
    }

    /// <summary>
    /// The instructions the decompiler keeps: the closure of the entry and the code seeds over the
    /// CFG's decodes, following each instruction's own edges (fall-through, branch target, call
    /// target, jump-table targets). A data target is never entered — the bytes are data and the
    /// walk stops there — a relocation slot is never an instruction's start (its longword is an
    /// operand or a pointer), and an instruction overlapping one already placed is dropped, so
    /// every byte of the result belongs to at most one statement.
    /// </summary>
    static Instruction[] Reachable(Cfg cfg, uint execStart, uint execEnd, HashSet<uint> codeSeeds,
        HashSet<uint> dataTargets, bool[] relocationSlots)
    {
        var byAddress = new Dictionary<uint, Instruction>();
        foreach (Instruction instruction in cfg.Instructions)
        {
            byAddress[instruction.Address] = instruction;
        }

        var jumpTables = new Dictionary<uint, JumpTable>();
        foreach (JumpTable table in cfg.JumpTables)
        {
            jumpTables[table.Address] = table;
        }

        var kept = new Dictionary<uint, Instruction>();
        var covered = new bool[execEnd - execStart];
        var work = new Queue<uint>();

        void Push(uint address)
        {
            if (address < execStart || address + 2 > execEnd || ((address - execStart) & 1) != 0 ||
                dataTargets.Contains(address) || kept.ContainsKey(address))
            {
                return;
            }

            if (relocationSlots[address - execStart])
            {
                return;
            }

            work.Enqueue(address);
        }

        Push(execStart);
        foreach (uint seed in codeSeeds.Order())
        {
            Push(seed);
        }

        while (work.Count > 0)
        {
            uint address = work.Dequeue();
            if (kept.ContainsKey(address) || !byAddress.TryGetValue(address, out Instruction? instruction))
            {
                continue;
            }

            int at = (int)(address - execStart);
            if (at + instruction.Length > covered.Length || Overlaps(covered, at, instruction.Length))
            {
                continue;
            }

            for (int i = 0; i < instruction.Length; i++)
            {
                covered[at + i] = true;
            }

            kept[address] = instruction;
            uint next = instruction.EndAddress;
            switch (instruction.Family)
            {
                case M68000.Family.Bra:
                    if (instruction.Target is { } braTarget)
                    {
                        Push(braTarget);
                    }

                    break;

                case M68000.Family.Bcc:
                case M68000.Family.Dbcc:
                    if (instruction.Target is { } branchTarget)
                    {
                        Push(branchTarget);
                    }

                    Push(next);
                    break;

                case M68000.Family.Bsr:
                case M68000.Family.Jsr:
                    if (instruction.Target is { } callTarget)
                    {
                        Push(callTarget);
                    }

                    Push(next);
                    break;

                case M68000.Family.Jmp:
                    if (jumpTables.TryGetValue(address, out JumpTable? table))
                    {
                        foreach (uint target in table.Targets)
                        {
                            Push(target);
                        }
                    }
                    else if (instruction.Target is { } jumpTarget)
                    {
                        Push(jumpTarget);
                    }

                    break;

                case M68000.Family.Rts:
                case M68000.Family.Rte:
                case M68000.Family.Rtr:
                    break;

                default:
                    Push(next);
                    break;
            }
        }

        return kept.Values.OrderBy(instruction => instruction.Address).ToArray();
    }

    static bool Overlaps(bool[] covered, int at, int length)
    {
        for (int i = 0; i < length; i++)
        {
            if (covered[at + i])
            {
                return true;
            }
        }

        return false;
    }

    static string RenderByteArray(string name, uint address, byte[] image, int start, int length)
    {
        var builder = new StringBuilder();
        builder.Append("u8 ").Append(name).Append('[').Append(length.ToString(CultureInfo.InvariantCulture)).Append("] @ 0x")
            .Append(Hex8(address)).Append(" = {");
        for (int i = 0; i < length; i++)
        {
            if (i % 12 == 0)
            {
                builder.Append("\n  ");
            }
            else
            {
                builder.Append(' ');
            }

            builder.Append("0x").Append(image[start + i].ToString("X2", CultureInfo.InvariantCulture)).Append(',');
        }

        builder.Append("\n};\n");
        return builder.ToString();
    }

    static uint ReadLong(byte[] image, int offset) =>
        ((uint)image[offset] << 24) | ((uint)image[offset + 1] << 16) | ((uint)image[offset + 2] << 8) | image[offset + 3];

    // =========================================================================================
    // rendering one instruction to its statement
    // =========================================================================================

    /// <summary>
    /// Append one instruction's catalogue annotations (the trap contract, the hardware value decode,
    /// the subscription sentence) to the statement comment: the raw statements stay annotated by the
    /// listing facts, never rewritten.
    /// </summary>
    static void AppendAnnotations(StringBuilder builder, Instruction instruction)
    {
        foreach (ListingAnnotation annotation in instruction.Annotations)
        {
            builder.Append("  ; ").Append(annotation.Kind == AnnotationKind.String ? "string " + annotation.Name : annotation.Name);
            if (!string.IsNullOrEmpty(annotation.Detail))
            {
                builder.Append(" (").Append(annotation.Detail).Append(')');
            }
        }
    }

    /// <summary>Render one instruction as its canonical statement and say which tier it is (1 operator, 2 intrinsic).</summary>
    public static (string Text, int Tier) RenderStatement(Instruction instruction, NameTable? names = null,
        Notation notation = Notation.V2)
    {
        if (instruction.Family == M68000.Family.Illegal)
        {
            throw new ReverseCException("reversec", "decompile", 0, "illegal has no spelling: the encoding is not an instruction");
        }

        if (notation == Notation.V2)
        {
            return RenderStatementV2(instruction, names);
        }

        if (TryOperator(instruction, names, out RStmt operatorStatement))
        {
            return (Renderer.Render(operatorStatement), 1);
        }

        RStmt intrinsic = BuildIntrinsic(instruction, names);
        if (!Matches(intrinsic, instruction, names))
        {
            throw new ReverseCException("reversec", "decompile", 0,
                $"no spelling of family {instruction.Family} reproduces the bytes at 0x{Hex8(instruction.Address)}: '{Renderer.Render(intrinsic)}'");
        }

        return (Renderer.Render(intrinsic), 2);
    }

    /// <summary>
    /// Render one instruction as its tier-2 mnemonic intrinsic, whether or not a tier-1 operator form also
    /// matches — the equivalence table's fallback column and the notation's guarantee that every family
    /// the decoder produces has a named intrinsic.
    /// </summary>
    public static string RenderIntrinsic(Instruction instruction, NameTable? names = null)
    {
        if (instruction.Family == M68000.Family.Illegal)
        {
            throw new ReverseCException("reversec", "decompile", 0, "illegal has no spelling: the encoding is not an instruction");
        }

        RStmt intrinsic = BuildIntrinsic(instruction, names);
        if (!Matches(intrinsic, instruction, names))
        {
            throw new ReverseCException("reversec", "decompile", 0,
                $"the intrinsic spelling of family {instruction.Family} does not reproduce the bytes at 0x{Hex8(instruction.Address)}: '{Renderer.Render(intrinsic)}'");
        }

        return Renderer.Render(intrinsic);
    }

    /// <summary>The address a rendered <c>L_xxxxxxxx</c> label name stands for (the sweep's convention).</summary>
    public static uint? AddressFromLabelName(string name)
    {
        if (name.StartsWith("L_", StringComparison.Ordinal) && name.Length == 10 &&
            uint.TryParse(name.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address))
        {
            return address;
        }

        return null;
    }

    static string Hex8(uint value) => value.ToString("X8", CultureInfo.InvariantCulture);

    static string SizeToken(int sizeCode) => sizeCode switch { 0 => "b", 1 => "w", 2 => "l", _ => "b" };

    static string Alias(int register, int sizeCode) =>
        "d" + register.ToString(CultureInfo.InvariantCulture) + SizeToken(sizeCode);

    static string AddrName(int register) => register == 7 ? "sp" : "a" + register.ToString(CultureInfo.InvariantCulture);

    static string IndexToken(int register, bool address, bool isLong) =>
        (address ? "a" : "d") + register.ToString(CultureInfo.InvariantCulture) + (isLong ? "l" : "w");

    static bool SignExtends16(uint value) => value <= 0x0000_7FFF || value >= 0xFFFF_8000;

    static uint AbsShortValue(Operand operand) => unchecked((uint)(int)(short)operand.Value);

    static RNumber Number(long value) => new(value);

    static RNumber SignedByte(uint raw) => new(unchecked((sbyte)(raw & 0xFF)));

    // ---- building RExpr for operands and addresses -------------------------------------------

    static RExpr Sum(RExpr left, RExpr right) => new RBinary('+', left, right);

    static RExpr AddDisplacement(RExpr baseExpr, int displacement)
    {
        if (displacement == 0)
        {
            return baseExpr;
        }

        return displacement < 0
            ? new RBinary('-', baseExpr, Number(-displacement))
            : new RBinary('+', baseExpr, Number(displacement));
    }

    static RExpr TargetValue(uint target, NameTable? names)
    {
        string? name = names?.Name(target);
        return name is not null ? new RIdent(name) : Number(target);
    }

    static RExpr LongAddress(uint value, NameTable? names)
    {
        string? name = names?.Name(value);
        if (name is not null)
        {
            return SignExtends16(value) ? new RCall("abs_l", ImmutableArray.Create<RExpr>(new RIdent(name))) : new RIdent(name);
        }

        return SignExtends16(value)
            ? new RCall("abs_l", ImmutableArray.Create<RExpr>(Number(value)))
            : Number(value);
    }

    static RExpr AddrExpr(Operand operand, NameTable? names, V2Builder? registerNames = null)
    {
        RExpr IndexExpr(Operand indexed) =>
            registerNames is not null && !indexed.IndexAddress &&
            registerNames.TryRegisterName(indexed.IndexRegister, indexed.IndexLong ? 4 : 2, out string indexName)
                ? new RIdent(indexName)
                : new RIdent(IndexToken(indexed.IndexRegister, indexed.IndexAddress, indexed.IndexLong));

        switch (operand.Kind)
        {
            case OperandKind.PostIncrement:
                return new RPostOp(new RIdent(AddrName(operand.Register)), 1);
            case OperandKind.PreDecrement:
                return new RPreDec(new RIdent(AddrName(operand.Register)));
            case OperandKind.AddressIndirect:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.Displacement:
            {
                // The zero displacement is still the displacement mode: "a0 + 0", never the bare "(a0)".
                RExpr baseRegister = new RIdent(AddrName(operand.Register));
                if (operand.Displacement < 0)
                {
                    return new RBinary('-', baseRegister, Number(-operand.Displacement));
                }

                return new RBinary('+', baseRegister, Number(operand.Displacement));
            }
            case OperandKind.Indexed:
            {
                RExpr expr = Sum(new RIdent(AddrName(operand.Register)), IndexExpr(operand));
                return AddDisplacement(expr, operand.Displacement);
            }
            case OperandKind.AbsoluteShort:
            {
                uint address = AbsShortValue(operand);
                return names?.HardwareNames == true && MachineVocabulary.TryRegisterName(address, out string? registerName)
                    ? new RIdent(registerName)
                    : Number(address);
            }
            case OperandKind.AbsoluteLong:
                return LongAddress(operand.Value, names);
            case OperandKind.PcDisplacement:
                return Sum(new RIdent("pc"), TargetValue(operand.EffectiveAddress, names));
            case OperandKind.PcIndexed:
            {
                RExpr expr = Sum(new RIdent("pc"), IndexExpr(operand));
                return Sum(expr, TargetValue(operand.EffectiveAddress, names));
            }
            default:
                throw new ReverseCException("reversec", "decompile", 0,
                    $"operand kind {operand.Kind} is not an address expression");
        }
    }

    static bool IsMemory(OperandKind kind) => kind is OperandKind.AddressIndirect or OperandKind.PostIncrement
        or OperandKind.PreDecrement or OperandKind.Displacement or OperandKind.Indexed or OperandKind.AbsoluteShort
        or OperandKind.AbsoluteLong or OperandKind.PcDisplacement or OperandKind.PcIndexed;

    static ReverseCType CastType(int sizeCode) => sizeCode switch
    {
        0 => ReverseCType.U8,
        1 => ReverseCType.U16,
        _ => ReverseCType.U32
    };

    static RExpr MemoryExpr(Operand operand, int sizeCode, NameTable? names, V2Builder? registerNames = null) =>
        new RDeref(ReverseCType.Pointer(CastType(sizeCode)), AddrExpr(operand, names, registerNames));

    /// <summary>The operand as the expression an intrinsic argument or an operator's side reads.</summary>
    static RExpr OperandExpression(Operand operand, int aliasSize, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, aliasSize));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.StatusRegister:
                return new RIdent("sr");
            case OperandKind.ConditionCodeRegister:
                return new RIdent("ccr");
            case OperandKind.Immediate:
                return Number(operand.Value & (operand.Size == 0 ? 0xFFL : operand.Size == 1 ? 0xFFFFL : 0xFFFF_FFFFL));
            default:
                if (IsMemory(operand.Kind))
                {
                    return MemoryExpr(operand, aliasSize, names);
                }

                throw new ReverseCException("reversec", "decompile", 0, $"operand kind {operand.Kind} has no expression form");
        }
    }

    static RExpr? TargetExpression(Operand operand, int sizeCode, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, sizeCode));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            default:
                return IsMemory(operand.Kind) ? MemoryExpr(operand, sizeCode, names) : null;
        }
    }

    static RExpr? ValueExpression(Operand operand, int sizeCode, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, sizeCode));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.Immediate:
                return Number(operand.Value & (operand.Size == 0 ? 0xFFL : operand.Size == 1 ? 0xFFFFL : 0xFFFF_FFFFL));
            default:
                return IsMemory(operand.Kind) ? MemoryExpr(operand, sizeCode, names) : null;
        }
    }

    // ---- the operator (tier-1) candidates -----------------------------------------------------

    static bool TryOperator(Instruction instruction, NameTable? names, out RStmt statement)
    {
        statement = null!;
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        RStmt? candidate = null;

        switch (instruction.Family)
        {
            case M68000.Family.Move when ops.Length == 2:
            {
                RExpr? dst = TargetExpression(ops[1], s, names);
                RExpr? src = ValueExpression(ops[0], s, names);
                if (dst is not null && src is not null)
                {
                    candidate = new RAssign(dst, src);
                }

                break;
            }
            case M68000.Family.Movea when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            {
                RExpr? src = ValueExpression(ops[0], s, names);
                if (src is not null)
                {
                    candidate = new RAssign(new RIdent(AddrName(ops[1].Register)), src);
                }

                break;
            }
            case M68000.Family.Moveq when ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister:
                candidate = new RAssign(new RIdent(Alias(ops[1].Register, 2)), SignedByte(ops[0].Value));
                break;

            case M68000.Family.Add when ops.Length == 2:
            case M68000.Family.Sub when ops.Length == 2:
            case M68000.Family.And when ops.Length == 2:
            case M68000.Family.Or when ops.Length == 2:
            case M68000.Family.Eor when ops.Length == 2:
            {
                string op = instruction.Family switch
                {
                    M68000.Family.Add => "+=",
                    M68000.Family.Sub => "-=",
                    M68000.Family.And => "&=",
                    M68000.Family.Or => "|=",
                    _ => "^="
                };
                RExpr? dst = TargetExpression(ops[1], s, names);
                RExpr? src = rvalue(ops[0], names);
                if (dst is not null && src is not null)
                {
                    candidate = new ROpAssign(op, dst, src);
                }

                break;
            }
            case M68000.Family.Adda when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister && s == 2:
            case M68000.Family.Suba when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister && s == 2:
            {
                RExpr? src = rvalue(ops[0], names);
                if (src is not null)
                {
                    candidate = new ROpAssign(instruction.Family == M68000.Family.Adda ? "+=" : "-=",
                        new RIdent(AddrName(ops[1].Register)), src);
                }

                break;
            }
            case M68000.Family.Addi when ops.Length == 2:
            case M68000.Family.Subi when ops.Length == 2:
            case M68000.Family.Andi when ops.Length == 2:
            case M68000.Family.Ori when ops.Length == 2:
            case M68000.Family.Eori when ops.Length == 2:
            {
                if (ops[0].Kind != OperandKind.Immediate)
                {
                    break;
                }

                string op = instruction.Family switch
                {
                    M68000.Family.Addi => "+=",
                    M68000.Family.Subi => "-=",
                    M68000.Family.Andi => "&=",
                    M68000.Family.Ori => "|=",
                    _ => "^="
                };
                RExpr? dst = TargetExpression(ops[1], s, names);
                if (dst is not null)
                {
                    candidate = new ROpAssign(op, dst, Number(ops[0].Value));
                }

                break;
            }
            case M68000.Family.Addq when ops.Length == 2:
            case M68000.Family.Subq when ops.Length == 2:
            {
                if (ops[0].Kind != OperandKind.Immediate)
                {
                    break;
                }

                RExpr? dst = TargetExpression(ops[1], s, names);
                if (dst is null)
                {
                    break;
                }

                int delta = instruction.Family == M68000.Family.Addq ? 1 : -1;
                candidate = ops[0].Value == 1
                    ? new RIncDec(dst, delta)
                    : new ROpAssign(delta > 0 ? "+=" : "-=", dst, Number(ops[0].Value));
                break;
            }
            case M68000.Family.Lsl when s >= 0:
            case M68000.Family.Lsr when s >= 0:
            case M68000.Family.Asl when s >= 0:
            case M68000.Family.Asr when s >= 0:
            {
                bool left = instruction.Family is M68000.Family.Lsl or M68000.Family.Asl;
                string op = left ? "<<=" : ">>=";
                if (ops.Length == 1 && IsMemory(ops[0].Kind))
                {
                    ReverseCType cast = instruction.Family is M68000.Family.Asl or M68000.Family.Asr
                        ? ReverseCType.S16 : ReverseCType.U16;
                    candidate = new ROpAssign(op, new RDeref(ReverseCType.Pointer(cast), AddrExpr(ops[0], names)), Number(1));
                }
                else if (ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister)
                {
                    RExpr count = ops[0].Kind == OperandKind.Immediate
                        ? Number(ops[0].Value)
                        : new RIdent(Alias(ops[0].Register, 2));
                    candidate = new ROpAssign(op, new RIdent(Alias(ops[1].Register, s)), count);
                }

                break;
            }
        }

        if (candidate is null || !Matches(candidate, instruction, names))
        {
            return false;
        }

        statement = candidate;
        return true;

        RExpr? rvalue(Operand operand, NameTable? resolver) => operand.Kind switch
        {
            OperandKind.DataRegister or OperandKind.AddressRegister or OperandKind.Immediate => ValueExpression(operand, s, resolver),
            _ => IsMemory(operand.Kind) ? MemoryExpr(operand, s, resolver) : null
        };
    }

    static bool Matches(RStmt statement, Instruction instruction, NameTable? names)
    {
        try
        {
            var env = new LowerEnv
            {
                Address = instruction.Address,
                Symbols = name => names?.Address(name) ?? AddressFromLabelName(name)
            };
            var outcome = new LowerOutcome();
            Lowerer.LowerInto(statement, env, outcome);
            if (outcome.Words.Count != instruction.Words.Length)
            {
                return false;
            }

            for (int i = 0; i < outcome.Words.Count; i++)
            {
                if (outcome.Words[i] != instruction.Words[i])
                {
                    return false;
                }
            }

            return true;
        }
        catch (ReverseCException)
        {
            return false;
        }
    }

    // ---- the tier-2 intrinsic spelling ---------------------------------------------------------

    static RStmt Call(string name, params RExpr[] args) => new RCallStmt(name, args.ToImmutableArray());

    static RExpr Arg(Operand operand, int aliasSize, NameTable? names) => OperandExpression(operand, aliasSize, names);

    static RExpr RegisterArg(Operand operand, int aliasSize) => operand.Kind == OperandKind.AddressRegister
        ? new RIdent(AddrName(operand.Register))
        : new RIdent(Alias(operand.Register, aliasSize));

    static RStmt BuildIntrinsic(Instruction instruction, NameTable? names)
    {
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        string t = SizeToken(s);

        switch (instruction.Family)
        {
            case M68000.Family.Move:
                return Call("move_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Movea:
                return Call("movea_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Moveq:
                return Call("moveq", SignedByte(ops[0].Value), RegisterArg(ops[1], 2));
            case M68000.Family.Movem:
            {
                string name = "movem_" + (s == 2 ? "l" : "w") + (instruction.MovemToRegs ? "_to" : "_from");
                return Call(name, Number(instruction.RegisterMask), Arg(ops[0], s, names));
            }
            case M68000.Family.Movep:
                return Call("movep_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Lea:
                return Call("lea", AddrExpr(ops[0], names), new RIdent(AddrName(ops[1].Register)));
            case M68000.Family.Pea:
                return Call("pea", AddrExpr(ops[0], names));
            case M68000.Family.Exg:
                return Call("exg", RegisterArg(ops[0], 2), RegisterArg(ops[1], 2));
            case M68000.Family.Swap:
                return Call("swap", RegisterArg(ops[0], 2));
            case M68000.Family.Link:
                return Call("link", new RIdent(AddrName(ops[0].Register)), Number(ops[0].Displacement));
            case M68000.Family.Unlk:
                return Call("unlk", new RIdent(AddrName(ops[0].Register)));
            case M68000.Family.MoveFromSr:
                return Call("move_from_sr", Arg(ops[1], 1, names));
            case M68000.Family.MoveToSr:
                return Call("move_to_sr", Arg(ops[0], 1, names));
            case M68000.Family.MoveToCcr:
                return Call("move_to_ccr", Arg(ops[0], 1, names));
            case M68000.Family.MoveUsp:
            {
                bool toUsp = ops[1].Kind == OperandKind.UserStackPointer;
                Operand areg = toUsp ? ops[0] : ops[1];
                return Call(toUsp ? "move_to_usp" : "move_from_usp", new RIdent(AddrName(areg.Register)));
            }
            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Cmpi:
            {
                string name = instruction.Family.ToString().ToLowerInvariant() + "_" + t;
                RExpr imm = Arg(ops[0], s, names);
                RExpr dst = ops[1].Kind switch
                {
                    OperandKind.StatusRegister => new RIdent("sr"),
                    OperandKind.ConditionCodeRegister => new RIdent("ccr"),
                    _ => Arg(ops[1], s, names)
                };
                return Call(name, imm, dst);
            }
            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Cmp:
            case M68000.Family.Eor:
            case M68000.Family.Addx:
            case M68000.Family.Subx:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Adda:
            case M68000.Family.Suba:
            case M68000.Family.Cmpa:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Addq:
            case M68000.Family.Subq:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t,
                    Number(ops[0].Value), Arg(ops[1], s, names));
            case M68000.Family.Cmpm:
                return Call("cmpm_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names));
            case M68000.Family.Ext:
                return Call("ext_" + (s == 2 ? "l" : "w"), RegisterArg(ops[0], s));
            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            case M68000.Family.Chk:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_w", Arg(ops[0], 1, names), RegisterArg(ops[1], 1));
            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0, names), Arg(ops[1], 0, names));
            case M68000.Family.Nbcd:
            case M68000.Family.Tas:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0, names));
            case M68000.Family.Asl:
            case M68000.Family.Asr:
            case M68000.Family.Lsl:
            case M68000.Family.Lsr:
            case M68000.Family.Rol:
            case M68000.Family.Ror:
            case M68000.Family.Roxl:
            case M68000.Family.Roxr:
            {
                string name = instruction.Family.ToString().ToLowerInvariant() + "_" + t;
                if (ops.Length == 1)
                {
                    return Call(name, Arg(ops[0], 1, names));
                }

                RExpr count = ops[0].Kind == OperandKind.Immediate
                    ? Number(ops[0].Value)
                    : RegisterArg(ops[0], 2);
                return Call(name, count, RegisterArg(ops[1], s));
            }
            case M68000.Family.Btst:
            case M68000.Family.Bchg:
            case M68000.Family.Bclr:
            case M68000.Family.Bset:
            {
                RExpr bit = ops[0].Kind == OperandKind.Immediate ? Number(ops[0].Value) : RegisterArg(ops[0], 2);
                RExpr ea = ops[1].Kind == OperandKind.DataRegister ? RegisterArg(ops[1], 2) : Arg(ops[1], 0, names);
                return Call(instruction.Family.ToString().ToLowerInvariant(), bit, ea);
            }
            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Bsr:
            {
                string mnemonic = instruction.Family switch
                {
                    M68000.Family.Bra => "bra",
                    M68000.Family.Bsr => "bsr",
                    _ => "b" + Conditions.Name(instruction.Condition)
                };
                string suffix = instruction.BranchWord ? "_w" : "_s";
                return Call(mnemonic + suffix, BranchTarget(instruction.Target ?? 0, names));
            }
            case M68000.Family.Dbcc:
                return Call("db" + Conditions.Name(instruction.Condition), new RIdent(Alias(ops[0].Register, 1)),
                    BranchTarget(instruction.Target ?? 0, names));
            case M68000.Family.Scc:
                return Call("s" + Conditions.Name(instruction.Condition), Arg(ops[0], 0, names));
            case M68000.Family.Jmp:
                return Call("jmp", AddrExpr(ops[0], names));
            case M68000.Family.Jsr:
                return Call("jsr", AddrExpr(ops[0], names));
            case M68000.Family.Rts:
                return Call("rts");
            case M68000.Family.Rtr:
                return Call("rtr");
            case M68000.Family.Rte:
                return Call("rte");
            case M68000.Family.Nop:
                return Call("nop");
            case M68000.Family.Reset:
                return Call("reset");
            case M68000.Family.Trapv:
                return Call("trapv");
            case M68000.Family.Trap:
                return Call("trap", Number(instruction.TrapVector));
            case M68000.Family.Stop:
                return Call("stop", Number(ops[0].Value & 0xFFFF));
        }

        throw new ReverseCException("reversec", "decompile", 0, $"family {instruction.Family} has no intrinsic spelling");
    }

    static RExpr BranchTarget(uint target, NameTable? names)
    {
        if (names is not null)
        {
            string? name = names.Name(target);
            return name is not null ? new RIdent(name) : Number(target);
        }

        return new RIdent("L_" + Hex8(target));
    }
}

/// <summary>The one renderer of the notation's AST back to its text.</summary>
public static class Renderer
{
    public static string Render(RStmt statement) => statement switch
    {
        RAssign assign => $"{Expr(assign.Target)} = {Expr(assign.Value)};",
        ROpAssign op => $"{Expr(op.Target)} {op.Op} {Expr(op.Value)};",
        RIncDec inc => $"{(inc.Target is RIdent ? Expr(inc.Target) : "(" + Expr(inc.Target) + ")")}{(inc.Delta > 0 ? "++" : "--")};",
        RCallStmt call => $"{call.Name}({string.Join(", ", call.Args.Select(Expr))});",
        RLabel label => $"{label.Name}:",
        RGoto go => go.Short ? $"goto.s {go.Label};" : $"goto {go.Label};",
        RIf ifs => $"if ({Expr(ifs.Condition)}) {Render(ifs.Then)}" + (ifs.Else is null ? string.Empty : $" else {Render(ifs.Else)}"),
        RWhile whiles => $"while ({Expr(whiles.Condition)}) {Render(whiles.Body)}",
        RDoWhile doWhile => $"do {Render(doWhile.Body)} while ({Expr(doWhile.Condition)});",
        RFor forLoop => $"for ({forLoop.Init}) ({Expr(forLoop.Condition)}) {forLoop.Step} {Render(forLoop.Body)}",
        RBlock block => "{ " + string.Join(" ", block.Statements.Select(Render)) + " }",
        RLocalDecl local => $"{local.Declaration.Type.Render()} {local.Declaration.Name};",
        _ => "/* unknown statement */"
    };

    public static string Expr(RExpr expr) => expr switch
    {
        RNumber number => Number(number.Value, number.Width),
        RIdent ident => ident.Name,
        RUnary unary => unary.Op == '-' ? "-" + Expr(unary.Operand) : unary.Op + Expr(unary.Operand),
        RBinary binary => $"{Expr(binary.Left)} {Operator(binary.Op)} {Atom(binary.Right)}",
        RRelation relation => $"{Expr(relation.Left)} {relation.Op} {Atom(relation.Right)}",
        RCall call => $"{call.Name}({string.Join(", ", call.Args.Select(Expr))})",
        RDeref deref => $"*({deref.Type.Render()}){Atom(deref.Address)}",
        RCast cast => $"({cast.Type.Render()}){Atom(cast.Value)}",
        RMember member => $"{Expr(member.Base)}.{member.Field}",
        RArrow arrow => $"{Expr(arrow.Base)}->{arrow.Field}",
        RIndex index => $"{Expr(index.Base)}[{Expr(index.Index)}]",
        RPostOp post => $"{Expr(post.Target)}{(post.Delta > 0 ? "++" : "--")}",
        RPreDec pre => "--" + Expr(pre.Target),
        _ => throw new InvalidOperationException("unknown expression")
    };

    static string Atom(RExpr expr) => expr switch
    {
        RBinary or RUnary or RPostOp or RPreDec or RRelation => "(" + Expr(expr) + ")",
        _ => Expr(expr)
    };

    public static string Number(long value, int width = 0)
    {
        string suffix = width switch { 1 => "b", 2 => "w", 4 => "l", _ => string.Empty };
        if (width > 0)
        {
            uint masked = width == 1 ? (uint)(value & 0xFF) : width == 2 ? (uint)(value & 0xFFFF) : unchecked((uint)value);
            if (masked < 10)
            {
                return masked.ToString(CultureInfo.InvariantCulture) + suffix;
            }

            string format = width == 1 ? "X2" : width == 2 ? "X4" : "X8";
            return "0x" + masked.ToString(format, CultureInfo.InvariantCulture) + suffix;
        }

        if (value >= 0 && value < 10)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        if (value >= 0)
        {
            uint v = unchecked((uint)value);
            string format = v <= 0xFF ? "X2" : v <= 0xFFFF ? "X4" : "X8";
            return "0x" + v.ToString(format, CultureInfo.InvariantCulture);
        }

        return "-" + Number(-value);
    }

    static string Operator(char op) => op switch
    {
        'L' => "<<",
        'R' => ">>",
        _ => op.ToString()
    };
}
