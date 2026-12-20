using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Annotations;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>
/// The annotator: it reads each site's own shape and attaches names from the tables and symbols.
/// Priority is concrete label/symbol, then trap site, then hardware register, then vector/sysvar;
/// every anchor comes from the tables or the symbol file, never from a hand-written switch.
/// The detail of a trap annotation carries the row's C signature, argument locations and result;
/// a hardware write with a constant operand carries the field meaning of the value written and,
/// for an MFP enable or a vector install, the sentence that names the subscription.
/// </summary>
public static class Annotator
{
    public static void Annotate(IReadOnlyList<Instruction> instructions, SymbolTable? symbols,
                                IDictionary<Instruction, Instruction?>? previousMap = null)
    {
        for (int index = 0; index < instructions.Count; index++)
        {
            Instruction instruction = instructions[index];
            Instruction? previous = previousMap is not null && previousMap.TryGetValue(instruction, out Instruction? mapped)
                ? mapped
                : index > 0 && instructions[index - 1].EndAddress == instruction.Address
                    ? instructions[index - 1]
                    : null;
            Annotate(instruction, previous, symbols);
        }
    }

    public static void Annotate(Instruction instruction, Instruction? previous, SymbolTable? symbols)
    {
        var annotations = new List<ListingAnnotation>();

        void Add(AnnotationKind kind, string name, string? detail = null)
        {
            foreach (ListingAnnotation existing in annotations)
            {
                if (existing.Kind == kind && existing.Name == name)
                {
                    return;
                }
            }

            annotations.Add(new ListingAnnotation(kind, name, detail));
        }

        // ---- trap sites: each family's selector lives in its own place --------------------------
        if (instruction.Family == M68000.Family.Trap)
        {
            int trap = instruction.TrapVector;
            int? selector = SelectorFor(instruction, previous, trap);
            string familyName = TrapTable.FamilyName(trap);
            if (selector is { } value)
            {
                // Trap #2's d0.w is the entry opcode (200/201 AES, 115 VDI), not a function code:
                // the AES/VDI rows are keyed on control[0] and a d0 value outside the three entry
                // opcodes is not a row lookup at all.
                bool trap2Entry = trap != 2 || value is 115 or 200 or 201;
                TrapRow? row = trap2Entry ? TrapTable.Find(trap, value) : null;
                if (row is not null)
                {
                    Add(AnnotationKind.Trap, $"{familyName} {row.Name}", DescribeTrap(row));
                }
                else if (trap is 1 or 2 or 13 or 14)
                {
                    string rendered = trap == 14
                        ? value.ToString(CultureInfo.InvariantCulture)
                        : value.ToString("X4", CultureInfo.InvariantCulture);
                    string? detail = trap == 2
                        ? "trap #2 entry opcode must be 200/201 (AES) or 115 (VDI); the function code is control[0] of the parameter block"
                        : null;
                    Add(AnnotationKind.Trap, $"{familyName} selector {rendered}", detail);
                }
            }
            else if (trap is 1 or 2 or 13 or 14)
            {
                Add(AnnotationKind.Trap, $"{familyName} trap");
            }
        }

        // ---- operand addresses: symbol first, then hardware, then vector/sysvar ---------------- //
        for (int index = 0; index < instruction.Operands.Length; index++)
        {
            Operand operand = instruction.Operands[index];
            if (operand.Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong
                or OperandKind.PcDisplacement or OperandKind.PcIndexed)
            {
                AnnotateAddress(instruction, index, operand.EffectiveAddress, Add, symbols);
            }
        }

        // ---- a branch/jump/call target is an anchor too (symbols only) -------------------------
        if (instruction.Target is { } target)
        {
            bool already = false;
            foreach (Operand operand in instruction.Operands)
            {
                if (operand.Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong
                    or OperandKind.PcDisplacement or OperandKind.PcIndexed &&
                    operand.EffectiveAddress == target)
                {
                    already = true;
                }
            }

            if (!already && symbols is not null)
            {
                foreach (SymbolEntry entry in symbols.FindByAddress(target))
                {
                    Add(AnnotationKind.Symbol, entry.Name, entry.SourceFileLine is { Length: > 0 } file
                        ? $"{file} {entry.SourceText}".TrimEnd() : entry.Type);
                }
            }
        }

        instruction.Annotations = annotations.ToImmutableArray();
    }

    /// <summary>The trap annotation's detail: notes, C signature, argument locations and result.</summary>
    public static string DescribeTrap(TrapRow row)
    {
        var parts = new List<string>();
        if (row.Notes.Length > 0)
        {
            parts.Add(row.Notes);
        }

        if (row.Signature.Length > 0)
        {
            parts.Add(row.Signature);
        }

        if (row.Arguments.Length > 0)
        {
            parts.Add("args: " + row.Arguments);
        }

        if (row.Result.Length > 0)
        {
            parts.Add("-> " + row.Result);
        }

        return string.Join("; ", parts);
    }

    public static int? SelectorFor(Instruction instruction, Instruction? previous, int trap)
    {
        switch (trap)
        {
            case 1:
            case 13:
            case 14:
            {
                if (instruction.InlineSelector is { } inline)
                {
                    return inline & 0xFFFF;
                }

                if (previous is not null && InstructionReader.PushesWordSelector(previous))
                {
                    return (int)(previous.Operands[0].Value & 0xFFFF);
                }

                return null;
            }

            case 2:
            {
                if (previous is null)
                {
                    return null;
                }

                if (previous.Family == M68000.Family.Moveq &&
                    previous.Operands.Length == 2 &&
                    previous.Operands[1].Kind == OperandKind.DataRegister &&
                    previous.Operands[1].Register == 0)
                {
                    return (int)(previous.Operands[0].Value & 0xFF);
                }

                if (previous.Family is M68000.Family.Move or M68000.Family.Movea &&
                    previous.Operands.Length == 2 &&
                    previous.Operands[0].Kind == OperandKind.Immediate &&
                    previous.Operands[1].Kind == OperandKind.DataRegister &&
                    previous.Operands[1].Register == 0)
                {
                    return (int)(previous.Operands[0].Value & 0xFFFF);
                }

                return null;
            }
        }

        return null;
    }

    /// <summary>The constant written to this operand, when the instruction is a move of an immediate into it.</summary>
    static uint? WrittenConstant(Instruction instruction, int operandIndex)
    {
        if (instruction.Family is not (M68000.Family.Move or M68000.Family.Movea))
        {
            return null;
        }

        if (operandIndex != instruction.Operands.Length - 1 || instruction.Operands.Length < 2)
        {
            return null;
        }

        Operand source = instruction.Operands[0];
        return source.Kind == OperandKind.Immediate ? source.Value : null;
    }

    static void AnnotateAddress(Instruction instruction, int operandIndex, uint address,
                                Action<AnnotationKind, string, string?> add, SymbolTable? symbols)
    {
        if (symbols is not null)
        {
            ImmutableArray<SymbolEntry> entries = symbols.FindByAddress(address);
            if (!entries.IsDefaultOrEmpty)
            {
                foreach (SymbolEntry entry in entries)
                {
                    add(AnnotationKind.Symbol, entry.Name,
                        entry.SourceFileLine is { Length: > 0 } file ? $"{file} {entry.SourceText}".TrimEnd() : entry.Type);
                }

                return;
            }
        }

        uint? constant = WrittenConstant(instruction, operandIndex);
        HardwareRegisterRow? hardware = HardwareRegisters.Find(address);
        if (hardware is not null)
        {
            var detail = new List<string>();
            if (hardware.Fields.Length > 0)
            {
                detail.Add(hardware.Fields);
            }
            else if (hardware.Notes.Length > 0)
            {
                detail.Add(hardware.Notes);
            }

            if (constant is { } value)
            {
                string? decoded = HardwareRegisters.DecodeValue(address, value);
                if (decoded is not null)
                {
                    detail.Add(decoded);
                }

                // An MFP enable write subscribes each bit it sets to that source's vector slot.
                foreach (MfpSourceRow source in HardwareRegisters.MfpSourcesEnabled(address, value))
                {
                    detail.Add($"subscribes handler at ${HardwareRegisters.VectorSlot(source.Source).ToString("X6", CultureInfo.InvariantCulture)} to source {source.Name}");
                }

                // An ISR write's zero bits acknowledge (the write rule is value = old AND written).
                foreach (MfpSourceRow source in HardwareRegisters.MfpSourcesCleared(address, value))
                {
                    if (HardwareRegisters.MfpRegister((int)((address - 0xFFFA00) & 0x3F)) is { Name: "ISRA" or "ISRB" })
                    {
                        detail.Add($"acknowledges source {source.Source} ({source.Name})");
                    }
                }
            }

            add(AnnotationKind.Hardware, hardware.Name, detail.Count > 0 ? string.Join(" ; ", detail) : null);
            return;
        }

        ImmutableArray<LowMemoryRow> low = LowMemoryMap.Rows;
        bool added = false;
        foreach (LowMemoryRow row in low)
        {
            if (row.Address == (address & 0x00FF_FFFF))
            {
                var detail = new List<string>();
                if (row.Notes.Length > 0)
                {
                    detail.Add(row.Notes);
                }

                // A constant written into a vector slot installs that handler for the row's source.
                if (row.IsVector && constant is { } handler)
                {
                    string sourceName = row.Source.Length > 0 ? row.Source : row.Name;
                    detail.Add($"subscribes handler at ${handler.ToString("X6", CultureInfo.InvariantCulture)} to source {sourceName}");
                }

                add(row.IsVector ? AnnotationKind.Vector : AnnotationKind.Sysvar, row.Name,
                    detail.Count > 0 ? string.Join(" ; ", detail) : null);
                added = true;
            }
        }

        if (added)
        {
            return;
        }
    }
}
