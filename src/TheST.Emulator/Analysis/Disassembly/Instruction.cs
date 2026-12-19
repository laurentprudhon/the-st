using System.Collections.Immutable;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>The operand shapes the 68000's effective-address field names.</summary>
public enum OperandKind
{
    DataRegister,
    AddressRegister,
    AddressIndirect,
    PostIncrement,
    PreDecrement,
    Displacement,
    Indexed,
    AbsoluteShort,
    AbsoluteLong,
    PcDisplacement,
    PcIndexed,
    Immediate,
    StatusRegister,
    ConditionCodeRegister,
    UserStackPointer
}

/// <summary>
/// One operand with every fact needed to print it and to re-encode it: its effective-address
/// shape, register, raw displacement (as the extension word holds it), index facts, value and the
/// concrete effective address when the operand names one.
/// </summary>
public sealed record Operand(
    OperandKind Kind,
    int Register = 0,
    short Displacement = 0,
    int IndexRegister = 0,
    bool IndexAddress = false,
    bool IndexLong = false,
    uint Value = 0,
    uint EffectiveAddress = 0,
    int Size = 0);

/// <summary>What an annotation is: a symbol/label, a trap call, a hardware register, or a vector/sysvar.</summary>
public enum AnnotationKind
{
    Symbol,
    Trap,
    Hardware,
    Vector,
    Sysvar,
    String
}

/// <summary>One annotation attached to an instruction (or a function, by collection).</summary>
public sealed record ListingAnnotation(AnnotationKind Kind, string Name, string? Detail = null);

/// <summary>
/// One decoded instruction: address, its actual words (opcode + extension words), family, size,
/// concrete text, structured operands and annotations. No placeholder ever appears in <see cref="Text"/>.
/// </summary>
public sealed class Instruction
{
    public uint Address { get; init; }
    public ImmutableArray<ushort> Words { get; init; } = ImmutableArray<ushort>.Empty;
    public M68000.Family Family { get; init; }
    public int Size { get; init; }
    public ImmutableArray<Operand> Operands { get; init; } = ImmutableArray<Operand>.Empty;
    public string Text { get; init; } = string.Empty;
    public int Condition { get; init; }
    public int TrapVector { get; init; }
    public int? InlineSelector { get; init; }
    public bool BranchWord { get; init; }
    public uint? Target { get; init; }
    public ushort RegisterMask { get; init; }
    public bool MovemToRegs { get; init; }
    public ImmutableArray<ListingAnnotation> Annotations { get; set; } = ImmutableArray<ListingAnnotation>.Empty;

    public int Length => Words.Length * 2;
    public uint EndAddress => Address + (uint)Length;

    public Instruction WithAnnotations(ImmutableArray<ListingAnnotation> annotations)
    {
        Annotations = annotations;
        return this;
    }
}

/// <summary>The annotated listing: structured rows and the rendered text form.</summary>
public sealed class Listing
{
    public Listing(ImmutableArray<Instruction> rows, string? text = null)
    {
        Rows = rows;
        Text = text ?? Render(rows);
    }

    public ImmutableArray<Instruction> Rows { get; }
    public string Text { get; }

    public static string Render(ImmutableArray<Instruction> rows)
    {
        var builder = new System.Text.StringBuilder();
        foreach (Instruction row in rows)
        {
            string words = string.Join(" ", row.Words.Select(word => word.ToString("X4")));
            builder.Append(row.Address.ToString("X8")).Append(": ");
            builder.Append(words.PadRight(18));
            builder.Append(row.Text);
            foreach (ListingAnnotation annotation in row.Annotations)
            {
                builder.Append(" ; ").Append(annotation.Kind == AnnotationKind.String ? "string " : string.Empty)
                    .Append(annotation.Name);
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
