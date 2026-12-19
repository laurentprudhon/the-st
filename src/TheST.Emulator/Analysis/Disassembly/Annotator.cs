using System.Collections.Immutable;
using TheST.Emulator.Analysis.Annotations;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>
/// The annotator: it reads each site's own shape and attaches names from the tables and symbols.
/// Priority is concrete label/symbol, then trap site, then hardware register, then vector/sysvar;
/// every anchor comes from the tables or the symbol file, never from a hand-written switch.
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
                TrapRow? row = TrapTable.Find(trap, value);
                if (row is not null)
                {
                    Add(AnnotationKind.Trap, $"{familyName} {row.Name}", row.Notes);
                }
                else if (trap is 1 or 2 or 13 or 14)
                {
                    string rendered = trap == 14
                        ? value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : value.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
                    Add(AnnotationKind.Trap, $"{familyName} selector {rendered}");
                }
            }
            else if (trap is 1 or 2 or 13 or 14)
            {
                Add(AnnotationKind.Trap, $"{familyName} trap");
            }
        }

        // ---- operand addresses: symbol first, then hardware, then vector/sysvar ----------------
        foreach (Operand operand in instruction.Operands)
        {
            if (operand.Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong
                or OperandKind.PcDisplacement or OperandKind.PcIndexed)
            {
                AnnotateAddress(operand.EffectiveAddress, Add, symbols);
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

    static void AnnotateAddress(uint address, Action<AnnotationKind, string, string?> add, SymbolTable? symbols)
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

        HardwareRegisterRow? hardware = HardwareRegisters.Find(address);
        if (hardware is not null)
        {
            add(AnnotationKind.Hardware, hardware.Name, hardware.Notes);
            return;
        }

        ImmutableArray<LowMemoryRow> low = LowMemoryMap.Rows;
        bool added = false;
        foreach (LowMemoryRow row in low)
        {
            if (row.Address == (address & 0x00FF_FFFF))
            {
                add(row.IsVector ? AnnotationKind.Vector : AnnotationKind.Sysvar, row.Name, row.Notes);
                added = true;
            }
        }

        if (added)
        {
            return;
        }
    }
}
