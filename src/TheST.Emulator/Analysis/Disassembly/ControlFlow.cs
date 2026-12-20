using System.Collections.Immutable;
using System.Text;
using TheST.Emulator.Analysis.Annotations;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

public enum CfgEdgeKind
{
    Fallthrough,
    BranchTaken,
    BranchNotTaken,
    Call,
    Return,
    JumpTable
}

public sealed record CfgEdge(uint From, CfgEdgeKind Kind, uint? To);

public sealed record BasicBlock(uint Address, uint EndAddress, int InstructionCount, string Terminator);

public sealed record JumpTable(uint Address, int EntryWidth, int EntryCount, ImmutableArray<uint> Targets);

public sealed record StringReference(uint Address, string Text);

public sealed record CfgFunction(
    uint Entry,
    ImmutableArray<uint> Blocks,
    ImmutableArray<ListingAnnotation> Annotations,
    ImmutableArray<StringReference> Strings,
    ImmutableArray<uint> Callees);

public sealed record CfgCoverage(int TotalBytes, int CodeBytes, int DataBytes, int UnknownBytes);

/// <summary>One maximal run of unknown bytes (neither code nor data), with the reason it stayed unknown.</summary>
public sealed record CfgUnknownRange(uint Address, int Bytes, string Reason);

/// <summary>The recovered graph: functions, blocks, edges, jump tables, strings and byte coverage.</summary>
public sealed class Cfg
{
    public ImmutableArray<Instruction> Instructions { get; init; } = ImmutableArray<Instruction>.Empty;
    public ImmutableArray<BasicBlock> Blocks { get; init; } = ImmutableArray<BasicBlock>.Empty;
    public ImmutableArray<CfgEdge> Edges { get; init; } = ImmutableArray<CfgEdge>.Empty;
    public ImmutableArray<CfgFunction> Functions { get; init; } = ImmutableArray<CfgFunction>.Empty;
    public ImmutableArray<JumpTable> JumpTables { get; init; } = ImmutableArray<JumpTable>.Empty;
    public CfgCoverage Coverage { get; init; } = new(0, 0, 0, 0);

    /// <summary>Every run of unknown bytes, in address order, with the reason it is unknown.</summary>
    public ImmutableArray<CfgUnknownRange> UnknownRanges { get; init; } = ImmutableArray<CfgUnknownRange>.Empty;
}

/// <summary>
/// Recursive traversal and CFG recovery from the entry point. Two phases: first the reachable
/// instructions are decoded from the entry, calls, branch targets and jump-table targets (never a
/// linear sweep), collecting leaders; then blocks are the maximal straight-line runs between
/// leaders and terminators, and edges are read off each block's own last instruction.
/// </summary>
public static class ControlFlow
{
    public static Cfg Build(byte[] image, uint baseAddress, uint entryAddress, SymbolTable? symbols = null,
                            IEnumerable<uint>? seeds = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!IsInImage(entryAddress, baseAddress, image.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(entryAddress),
                $"entry address ${entryAddress:X8} is outside the image ${baseAddress:X8}..${baseAddress + (uint)image.Length:X8}");
        }

        return BuildCore(image, baseAddress, entryAddress, symbols, seeds);
    }

    /// <summary>Build a CFG over a parsed PRG relocated at <paramref name="loadBase"/>.</summary>
    public static Cfg Build(PrgFile prg, uint loadBase, SymbolTable? symbols = null, IEnumerable<uint>? extraSeeds = null)
    {
        ArgumentNullException.ThrowIfNull(prg);
        if (prg.Verdict != PrgVerdict.Prg)
        {
            throw new InvalidOperationException("the file is not a GEMDOS program");
        }

        PrgRelocatedImage relocated = prg.ApplyRelocations(loadBase);
        // Only the pointers the code/data gate accepts are code seeds: the CFG's function list and
        // the decompiler's placed statements read the one gate's verdict (a relocated pointer into
        // a data blob is not a function).
        (List<uint> codeSeeds, _) = RelocatedPointerTargets(prg, relocated, loadBase);
        List<uint> seeds = [.. codeSeeds];
        if (extraSeeds is not null)
        {
            seeds.AddRange(extraSeeds);
        }

        return BuildCore(relocated.Bytes, loadBase, prg.EntryAddress(loadBase), symbols, seeds);
    }

    /// <summary>
    /// The relocated pointers of a PRG split by the code/data gate: a pointer names code only when
    /// a bounded trial decode from it ends at a terminator (<c>rts</c>, <c>rte</c>, <c>rtr</c>,
    /// <c>jmp</c>, <c>bra</c>, every word canonical) and no other pointer lies strictly inside one
    /// of the trial's instructions. That misalignment test is what rejects a data blob whose bytes
    /// trial-decode through the first word of the routine after it. <paramref name="DataTargets"/>
    /// is the complement: the pointers the gate rejects as code. This is the single authority for
    /// which relocated pointer is code — the CFG's function list (<see cref="Build(PrgFile,uint,SymbolTable?,IEnumerable{uint}?)"/>)
    /// and the decompiler's placed functions and data both read it.
    /// </summary>
    internal static (List<uint> CodeSeeds, HashSet<uint> DataTargets) RelocatedPointerTargets(
        PrgFile prg, PrgRelocatedImage relocated, uint loadBase)
    {
        List<uint> seeds = RelocatedSeeds(prg, relocated, loadBase);
        // The trial decode sees the executable image alone (TEXT + DATA), at its loaded address —
        // never the header, the symbols or the relocation stream the file carries after it.
        uint execStart = unchecked(loadBase + PrgFile.HeaderLength);
        byte[] image = new byte[prg.ExecutableLength];
        Array.Copy(relocated.Bytes, PrgFile.HeaderLength, image, 0, image.Length);
        return GatePointerSeeds(seeds, image, execStart);
    }

    /// <summary>
    /// Apply the code/data gate to a set of pointer targets in an image based at
    /// <paramref name="baseAddress"/>: code iff a bounded trial decode from the target ends at a
    /// terminator without swallowing another target.
    /// </summary>
    internal static (List<uint> CodeSeeds, HashSet<uint> DataTargets) GatePointerSeeds(
        IEnumerable<uint> seeds, byte[] image, uint baseAddress)
    {
        List<uint> seedList = seeds.Distinct().ToList();
        HashSet<uint> seedSet = seedList.ToHashSet();
        var code = new List<uint>();
        foreach (uint seed in seedList)
        {
            if (TrialDecodesToTerminator(image, baseAddress, seed, seedSet))
            {
                code.Add(seed);
            }
        }

        var data = seedSet.Where(seed => !code.Contains(seed)).ToHashSet();
        return (code, data);
    }

    /// <summary>
    /// A bounded linear trial decode from <paramref name="start"/>: code only if it ends at a
    /// terminator and stays aligned with every other seed (no seed strictly inside one of its
    /// instructions). Shared by the CFG and the decompiler through <see cref="RelocatedPointerTargets"/>.
    /// </summary>
    static bool TrialDecodesToTerminator(byte[] image, uint baseAddress, uint start, IReadOnlySet<uint> seeds)
    {
        uint end = unchecked(baseAddress + (uint)image.Length);
        uint address = start;
        Instruction? previous = null;
        for (int step = 0; step < 1024; step++)
        {
            Instruction? instruction = InstructionReader.Read(image, baseAddress, address, previous);
            if (instruction is null || instruction.Family == M68000.Family.Illegal ||
                !InstructionReader.EncodesExactly(instruction, image, baseAddress))
            {
                return false;
            }

            foreach (uint seed in seeds)
            {
                if (seed > instruction.Address && seed < instruction.EndAddress)
                {
                    return false;
                }
            }

            switch (instruction.Family)
            {
                case M68000.Family.Rts:
                case M68000.Family.Rte:
                case M68000.Family.Rtr:
                case M68000.Family.Jmp:
                case M68000.Family.Bra:
                    return true;
            }

            previous = instruction;
            if (instruction.EndAddress <= address || instruction.EndAddress >= end)
            {
                return false;
            }

            address = instruction.EndAddress;
        }

        return false;
    }

    internal static List<uint> RelocatedSeeds(PrgFile prg, PrgRelocatedImage relocated, uint loadBase)
    {
        uint codeStart = loadBase + 28;
        uint codeEnd = codeStart + (uint)prg.ExecutableLength;
        var seeds = new List<uint>();
        foreach (uint fixup in relocated.Fixups)
        {
            // A relocation offset counts from the start of TEXT (GEMDOS's rule); the longword sits at
            // HeaderLength + offset in the image.
            long at = (long)fixup + PrgFile.HeaderLength;
            if (at + 4 > relocated.Bytes.Length)
            {
                continue;
            }

            int index = (int)at;
            uint value = ((uint)relocated.Bytes[index] << 24) | ((uint)relocated.Bytes[index + 1] << 16) |
                         ((uint)relocated.Bytes[index + 2] << 8) | relocated.Bytes[index + 3];
            if (value >= codeStart && value + 2 <= codeEnd && ((value - loadBase) % 2) == 0)
            {
                seeds.Add(value);
            }
        }

        return seeds;
    }

    static Cfg BuildCore(byte[] image, uint baseAddress, uint entryAddress, SymbolTable? symbols,
                         IEnumerable<uint>? seeds)
    {
        var decoded = new Dictionary<uint, Instruction?>();
        var previousSeen = new Dictionary<Instruction, Instruction?>();
        var queued = new HashSet<uint>();
        var work = new Queue<(uint Address, Instruction? Previous)>();
        var leaders = new HashSet<uint> { entryAddress };
        var functionEntries = new SortedSet<uint> { entryAddress };
        var trialSeeds = new HashSet<uint>();
        var jumpTables = new Dictionary<Instruction, JumpTable>();

        void Enqueue(uint address, Instruction? previous)
        {
            if (!IsInImage(address, baseAddress, image.Length))
            {
                return;
            }

            if (queued.Add(address))
            {
                work.Enqueue((address, previous));
            }
        }

        Enqueue(entryAddress, null);
        if (seeds is not null)
        {
            foreach (uint seed in seeds)
            {
                if (IsInImage(seed, baseAddress, image.Length))
                {
                    trialSeeds.Add(seed);
                    leaders.Add(seed);
                    Enqueue(seed, null);
                }
            }
        }

        // ---- phase 1: decode reachable instructions, collect leaders and jump tables ----------
        while (work.Count > 0)
        {
            (uint address, Instruction? hint) = work.Dequeue();
            if (decoded.TryGetValue(address, out Instruction? existing))
            {
                continue;
            }

            Instruction? previous = hint;
            Instruction? instruction = InstructionReader.Read(image, baseAddress, address, previous);
            if (instruction is null || instruction.Family == M68000.Family.Illegal ||
                !InstructionReader.EncodesExactly(instruction, image, baseAddress))
            {
                // Not a decodable instruction, or a decode whose canonical encoding is not the file's
                // words: the bytes are data, and a straight-line walk stops here.
                decoded[address] = null;
                continue;
            }

            decoded[address] = instruction;
            previousSeen[instruction] = previous;
            M68000.Family family = instruction.Family;
            uint next = instruction.EndAddress;

            // A long immediate written into a low-memory vector slot (the 68000 vector table,
            // $000000–$0003FF) names a handler: when the value lies in the image, it is a code seed
            // and a function entry (EmuTOS's start-up stub installs its bus- and address-error
            // handlers this way, and neither has a symbol).
            if (family == M68000.Family.Move && instruction.Size == 2 && instruction.Operands.Length == 2 &&
                instruction.Operands[0].Kind == OperandKind.Immediate &&
                instruction.Operands[1].Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong &&
                instruction.Operands[1].EffectiveAddress < 0x400)
            {
                uint handler = instruction.Operands[0].Value;
                if (IsInImage(handler, baseAddress, image.Length))
                {
                    leaders.Add(handler);
                    functionEntries.Add(handler);
                    Enqueue(handler, null);
                }
            }

            switch (family)
            {
                case M68000.Family.Bra:
                    if (instruction.Target is { } braTarget)
                    {
                        leaders.Add(braTarget);
                        Enqueue(braTarget, null);
                    }

                    break;

                case M68000.Family.Bcc:
                case M68000.Family.Dbcc:
                    if (instruction.Target is { } branchTarget)
                    {
                        leaders.Add(branchTarget);
                        Enqueue(branchTarget, null);
                    }

                    leaders.Add(next);
                    Enqueue(next, instruction);
                    break;

                case M68000.Family.Bsr:
                case M68000.Family.Jsr:
                    if (instruction.Target is { } callTarget && IsInImage(callTarget, baseAddress, image.Length))
                    {
                        leaders.Add(callTarget);
                        Enqueue(callTarget, null);
                        functionEntries.Add(callTarget);
                    }

                    leaders.Add(next);
                    Enqueue(next, instruction);
                    break;

                case M68000.Family.Jmp:
                    if (TryJumpTable(instruction, image, baseAddress, out JumpTable? table))
                    {
                        jumpTables[instruction] = table!;
                        foreach (uint target in table!.Targets)
                        {
                            leaders.Add(target);
                            Enqueue(target, null);
                            functionEntries.Add(target);
                        }
                    }
                    else if (instruction.Target is { } jumpTarget)
                    {
                        leaders.Add(jumpTarget);
                        Enqueue(jumpTarget, null);
                    }

                    break;

                case M68000.Family.Rts:
                case M68000.Family.Rte:
                case M68000.Family.Rtr:
                    break;

                default:
                    Enqueue(next, instruction);
                    break;
            }
        }

        // ---- phase 2: blocks are maximal straight-line runs between leaders/terminators -------
        var blocks = new List<BasicBlock>();
        var blockInstructions = new Dictionary<uint, List<Instruction>>();
        var blockForInstruction = new Dictionary<uint, uint>();
        Instruction[] instructions = decoded.Values
            .Where(instruction => instruction is not null)
            .Select(instruction => instruction!)
            .OrderBy(instruction => instruction.Address)
            .ToArray();

        uint? currentStart = null;
        var current = new List<Instruction>();
        Instruction? last = null;

        void FlushBlock()
        {
            if (currentStart is null || current.Count == 0)
            {
                return;
            }

            uint startAddress = currentStart.Value;
            blocks.Add(new BasicBlock(startAddress, current[^1].EndAddress, current.Count,
                current[^1].Family.ToString().ToLowerInvariant()));
            blockInstructions[startAddress] = new List<Instruction>(current);
            foreach (Instruction item in current)
            {
                blockForInstruction[item.Address] = startAddress;
            }

            currentStart = null;
            current = [];
            last = null;
        }

        foreach (Instruction instruction in instructions)
        {
            bool startsNew = current.Count == 0 ||
                             last is null ||
                             instruction.Address != last.EndAddress ||
                             leaders.Contains(instruction.Address) ||
                             IsTerminator(last.Family);
            if (startsNew)
            {
                FlushBlock();
                currentStart = instruction.Address;
            }

            current.Add(instruction);
            last = instruction;
        }

        FlushBlock();

        // ---- edges from each block's own last instruction --------------------------------------
        var edges = new List<CfgEdge>();

        void AddEdge(uint from, CfgEdgeKind kind, uint? to)
        {
            var edge = new CfgEdge(from, kind, to);
            if (!edges.Contains(edge))
            {
                edges.Add(edge);
            }
        }

        foreach (BasicBlock block in blocks)
        {
            List<Instruction> blockBody = blockInstructions[block.Address];
            Instruction terminator = blockBody[^1];
            uint fallthrough = block.EndAddress;

            switch (terminator.Family)
            {
                case M68000.Family.Bra:
                    if (terminator.Target is { } braTarget)
                    {
                        AddEdge(block.Address, CfgEdgeKind.BranchTaken, braTarget);
                    }

                    break;

                case M68000.Family.Bcc:
                case M68000.Family.Dbcc:
                    if (terminator.Target is { } branchTarget)
                    {
                        AddEdge(block.Address, CfgEdgeKind.BranchTaken, branchTarget);
                    }

                    if (blockForInstruction.ContainsKey(fallthrough))
                    {
                        AddEdge(block.Address, CfgEdgeKind.BranchNotTaken, fallthrough);
                    }

                    break;

                case M68000.Family.Bsr:
                case M68000.Family.Jsr:
                    if (terminator.Target is { } callTarget &&
                        IsInImage(callTarget, baseAddress, image.Length))
                    {
                        AddEdge(block.Address, CfgEdgeKind.Call, callTarget);
                    }

                    if (blockForInstruction.ContainsKey(fallthrough))
                    {
                        AddEdge(block.Address, CfgEdgeKind.Fallthrough, fallthrough);
                    }

                    break;

                case M68000.Family.Jmp:
                    if (jumpTables.TryGetValue(terminator, out JumpTable? table))
                    {
                        foreach (uint target in table.Targets)
                        {
                            AddEdge(block.Address, CfgEdgeKind.JumpTable, target);
                        }
                    }
                    else if (terminator.Target is { } jumpTarget)
                    {
                        AddEdge(block.Address, CfgEdgeKind.BranchTaken, jumpTarget);
                    }

                    break;

                case M68000.Family.Rts:
                case M68000.Family.Rte:
                case M68000.Family.Rtr:
                    AddEdge(block.Address, CfgEdgeKind.Return, null);
                    break;

                default:
                    if (blockForInstruction.ContainsKey(fallthrough))
                    {
                        AddEdge(block.Address, CfgEdgeKind.Fallthrough, fallthrough);
                    }

                    break;
            }
        }

        // ---- annotate every decoded instruction in address order --------------------------------
        Annotator.Annotate(instructions, symbols, previousSeen);

        // ---- strings referenced by operands, and byte masks -------------------------------------
        var codeMask = new bool[image.Length];
        foreach (Instruction instruction in instructions)
        {
            long offset = (long)instruction.Address - baseAddress;
            for (int i = 0; i < instruction.Length; i++)
            {
                long at = offset + i;
                if (at >= 0 && at < codeMask.Length)
                {
                    codeMask[at] = true;
                }
            }
        }

        JumpTable[] tables = jumpTables.Values.OrderBy(table => table.Address).ToArray();
        var dataMask = new bool[image.Length];
        foreach (JumpTable table in tables)
        {
            long offset = (long)table.Address - baseAddress;
            for (int i = 0; i < table.EntryWidth * table.EntryCount; i++)
            {
                long at = offset + i;
                if (at >= 0 && at < dataMask.Length)
                {
                    dataMask[at] = true;
                }
            }
        }

        var instructionStrings = new Dictionary<Instruction, List<StringReference>>();
        foreach (Instruction instruction in instructions)
        {
            foreach (Operand operand in instruction.Operands)
            {
                if (operand.Kind is not (OperandKind.AbsoluteShort or OperandKind.AbsoluteLong
                    or OperandKind.PcDisplacement or OperandKind.PcIndexed))
                {
                    continue;
                }

                uint target = operand.EffectiveAddress;
                if (!IsInImage(target, baseAddress, image.Length))
                {
                    continue;
                }

                int offset = (int)(target - baseAddress);
                if (codeMask[offset])
                {
                    continue;
                }

                string text = ReadPrintable(image, offset);
                if (text.Length < 4)
                {
                    continue;
                }

                if (!instructionStrings.TryGetValue(instruction, out List<StringReference>? list))
                {
                    list = [];
                    instructionStrings[instruction] = list;
                }

                var reference = new StringReference(target, text);
                if (!list.Contains(reference))
                {
                    list.Add(reference);
                }

                for (int i = 0; i < text.Length && offset + i < dataMask.Length; i++)
                {
                    dataMask[offset + i] = true;
                }
            }
        }

        // ---- functions -------------------------------------------------------------------------
        foreach (uint seed in trialSeeds)
        {
            if (blockForInstruction.ContainsKey(seed))
            {
                functionEntries.Add(seed);
            }
        }

        var functions = new List<CfgFunction>();
        foreach (uint entry in functionEntries.OrderBy(value => value))
        {
            if (!blockForInstruction.TryGetValue(entry, out uint firstBlock))
            {
                continue;
            }

            var functionBlocks = new HashSet<uint>();
            var queue = new Queue<uint>();
            if (functionBlocks.Add(firstBlock))
            {
                queue.Enqueue(firstBlock);
            }

            while (queue.Count > 0)
            {
                uint block = queue.Dequeue();
                foreach (CfgEdge edge in edges)
                {
                    if (edge.From != block || edge.To is null)
                    {
                        continue;
                    }

                    if (edge.Kind is CfgEdgeKind.Call or CfgEdgeKind.Return)
                    {
                        continue;
                    }

                    if (blockForInstruction.TryGetValue(edge.To.Value, out uint nextBlock) &&
                        functionBlocks.Add(nextBlock))
                    {
                        queue.Enqueue(nextBlock);
                    }
                }
            }

            var sortedBlocks = functionBlocks.OrderBy(value => value).ToImmutableArray();
            var annotations = new List<ListingAnnotation>();
            var strings = new List<StringReference>();
            var callees = new SortedSet<uint>();

            foreach (uint blockAddress in sortedBlocks)
            {
                foreach (Instruction instruction in blockInstructions[blockAddress])
                {
                    foreach (ListingAnnotation annotation in instruction.Annotations)
                    {
                        if (!annotations.Contains(annotation))
                        {
                            annotations.Add(annotation);
                        }
                    }

                    if (instructionStrings.TryGetValue(instruction, out List<StringReference>? refs))
                    {
                        foreach (StringReference reference in refs)
                        {
                            if (!strings.Contains(reference))
                            {
                                strings.Add(reference);
                            }
                        }
                    }
                }

                foreach (CfgEdge edge in edges)
                {
                    if (edge.From == blockAddress && edge.Kind == CfgEdgeKind.Call && edge.To is { } callee)
                    {
                        callees.Add(callee);
                    }
                }
            }

            annotations.Sort((a, b) =>
            {
                int kind = a.Kind.CompareTo(b.Kind);
                return kind != 0 ? kind : string.CompareOrdinal(a.Name, b.Name);
            });
            strings.Sort((a, b) => a.Address.CompareTo(b.Address));
            functions.Add(new CfgFunction(entry, sortedBlocks,
                annotations.ToImmutableArray(), strings.ToImmutableArray(), callees.ToImmutableArray()));
        }

        // ---- coverage: code + data + unknown == image bytes -------------------------------------
        int codeBytes = 0, dataBytes = 0;
        for (int i = 0; i < image.Length; i++)
        {
            if (codeMask[i])
            {
                codeBytes++;
            }
            else if (dataMask[i])
            {
                dataBytes++;
            }
        }

        int unknownBytes = image.Length - codeBytes - dataBytes;
        var coverage = new CfgCoverage(image.Length, codeBytes, dataBytes, unknownBytes);

        // ---- the unknown bytes, listed with the reason they stayed unknown ----------------------
        var unknownRanges = new List<CfgUnknownRange>();
        for (int at = 0; at < image.Length;)
        {
            if (codeMask[at] || dataMask[at])
            {
                at++;
                continue;
            }

            int start = at;
            while (at < image.Length && !codeMask[at] && !dataMask[at])
            {
                at++;
            }

            uint address = unchecked(baseAddress + (uint)start);
            string reason;
            if (((address - baseAddress) & 1) != 0 || (long)address + 2 > (long)baseAddress + image.Length)
            {
                reason = "not an aligned instruction";
            }
            else
            {
                Instruction? trial = InstructionReader.Read(image, baseAddress, address, null);
                reason = trial is null || trial.Family == M68000.Family.Illegal ||
                         !InstructionReader.EncodesExactly(trial, image, baseAddress)
                    ? "not a 68000 instruction"
                    : "decodes but is not reached from the entry or a seed";
            }

            unknownRanges.Add(new CfgUnknownRange(address, at - start, reason));
        }

        ImmutableArray<CfgEdge> sortedEdges = edges
            .OrderBy(edge => edge.From)
            .ThenBy(edge => edge.Kind)
            .ThenBy(edge => edge.To ?? 0)
            .ToImmutableArray();

        return new Cfg
        {
            Instructions = instructions.ToImmutableArray(),
            Blocks = blocks.OrderBy(block => block.Address).ToImmutableArray(),
            Edges = sortedEdges,
            Functions = functions.OrderBy(function => function.Entry).ToImmutableArray(),
            JumpTables = tables.ToImmutableArray(),
            Coverage = coverage,
            UnknownRanges = unknownRanges.ToImmutableArray()
        };
    }

    static bool IsTerminator(M68000.Family family) => family is M68000.Family.Bra or M68000.Family.Bcc
        or M68000.Family.Dbcc or M68000.Family.Bsr or M68000.Family.Jsr or M68000.Family.Jmp
        or M68000.Family.Rts or M68000.Family.Rte or M68000.Family.Rtr;

    static bool IsInImage(uint address, uint baseAddress, int length) =>
        address >= baseAddress && (long)address + 2 <= (long)baseAddress + length &&
        ((address - baseAddress) % 2) == 0;

    static bool TryJumpTable(Instruction instruction, byte[] image, uint baseAddress, out JumpTable? table)
    {
        table = null;
        if (instruction.Operands.Length != 1)
        {
            return false;
        }

        Operand operand = instruction.Operands[0];
        if (operand.Kind != OperandKind.PcIndexed || operand.IndexRegister != 0 ||
            operand.IndexAddress || operand.IndexLong)
        {
            return false;
        }

        uint tableBase = operand.EffectiveAddress;
        if (!IsInImage(tableBase, baseAddress, image.Length))
        {
            return false;
        }

        // Shape 1: a table of bra.s words (the 2-byte entry width).
        var targets = new List<uint>();
        uint position = tableBase;
        while (targets.Count < 256 && IsInImage(position, baseAddress, image.Length))
        {
            ushort word = ReadWord(image, (int)(position - baseAddress));
            if ((word & 0xFF00) != 0x6000 || (word & 0xFF) == 0)
            {
                break;
            }

            int displacement = (sbyte)(word & 0xFF);
            uint target = unchecked((uint)(position + 2 + displacement));
            if (!IsInImage(target, baseAddress, image.Length))
            {
                break;
            }

            targets.Add(target);
            position += 2;
        }

        if (targets.Count > 0)
        {
            table = new JumpTable(tableBase, 2, targets.Count, targets.ToImmutableArray());
            return true;
        }

        // Shape 2: a table of 32-bit addresses (long-pointer table).
        position = tableBase;
        while (targets.Count < 256 && (long)position + 4 <= (long)baseAddress + image.Length && position >= baseAddress)
        {
            int offset = (int)(position - baseAddress);
            uint value = ((uint)image[offset] << 24) | ((uint)image[offset + 1] << 16) |
                         ((uint)image[offset + 2] << 8) | image[offset + 3];
            if (!IsInImage(value, baseAddress, image.Length))
            {
                break;
            }

            targets.Add(value);
            position += 4;
        }

        if (targets.Count > 0)
        {
            table = new JumpTable(tableBase, 4, targets.Count, targets.ToImmutableArray());
            return true;
        }

        return false;
    }

    static ushort ReadWord(byte[] image, int offset) => (ushort)((image[offset] << 8) | image[offset + 1]);

    static string ReadPrintable(byte[] image, int offset)
    {
        var builder = new StringBuilder();
        for (int i = offset; i < image.Length && builder.Length < 200; i++)
        {
            byte value = image[i];
            if (value >= 0x20 && value <= 0x7E)
            {
                builder.Append((char)value);
            }
            else
            {
                break;
            }
        }

        return builder.ToString();
    }
}
