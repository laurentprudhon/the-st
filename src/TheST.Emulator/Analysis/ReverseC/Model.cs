using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>A named error from the reversible-C layer: parse, layout, lowering or manifest.</summary>
public sealed class ReverseCException : Exception
{
    public ReverseCException(string kind, string file, int line, string message)
        : base(message)
    {
        Kind = kind;
        File = file;
        Line = line;
    }

    public string Kind { get; }
    public string File { get; }
    public int Line { get; }

    public string Locate() => Line > 0 ? $"{File}:{Line}: {Message}" : $"{File}: {Message}";
}

/// <summary>The language's fixed-width types, pointers and packed structs.</summary>
public enum ReverseCTypeKind
{
    U8,
    U16,
    U32,
    S8,
    S16,
    S32,
    Bool,
    Void,
    Pointer,
    Struct
}

/// <summary>One type of the notation: a fixed-width integer, bool, void, a pointer, or a named struct.</summary>
public sealed record ReverseCType(ReverseCTypeKind Kind, ReverseCType? Pointee = null, string? StructName = null)
{
    public static readonly ReverseCType U8 = new(ReverseCTypeKind.U8);
    public static readonly ReverseCType U16 = new(ReverseCTypeKind.U16);
    public static readonly ReverseCType U32 = new(ReverseCTypeKind.U32);
    public static readonly ReverseCType S8 = new(ReverseCTypeKind.S8);
    public static readonly ReverseCType S16 = new(ReverseCTypeKind.S16);
    public static readonly ReverseCType S32 = new(ReverseCTypeKind.S32);
    public static readonly ReverseCType Bool = new(ReverseCTypeKind.Bool);
    public static readonly ReverseCType Void = new(ReverseCTypeKind.Void);

    public static ReverseCType Pointer(ReverseCType pointee) => new(ReverseCTypeKind.Pointer, Pointee: pointee);
    public static ReverseCType StructOf(string name) => new(ReverseCTypeKind.Struct, StructName: name);

    /// <summary>The size in bytes; a struct is resolved through the unit's struct table.</summary>
    public int Size => Kind switch
    {
        ReverseCTypeKind.U8 or ReverseCTypeKind.S8 or ReverseCTypeKind.Bool => 1,
        ReverseCTypeKind.U16 or ReverseCTypeKind.S16 => 2,
        ReverseCTypeKind.U32 or ReverseCTypeKind.S32 or ReverseCTypeKind.Pointer => 4,
        _ => 0
    };

    public bool Signed => Kind is ReverseCTypeKind.S8 or ReverseCTypeKind.S16 or ReverseCTypeKind.S32;

    public string Render() => Kind switch
    {
        ReverseCTypeKind.Pointer => RenderInner(Pointee!) + "*",
        ReverseCTypeKind.Struct => "struct " + StructName,
        _ => Kind.ToString().ToLowerInvariant()
    };

    static string RenderInner(ReverseCType type) => type.Kind switch
    {
        ReverseCTypeKind.Pointer => RenderInner(type.Pointee!) + "*",
        ReverseCTypeKind.Struct => "struct " + type.StructName,
        _ => type.Kind.ToString().ToLowerInvariant()
    };

    public static bool TryParseName(string text, out ReverseCType type)
    {
        type = text switch
        {
            "u8" => U8,
            "u16" => U16,
            "u32" => U32,
            "s8" => S8,
            "s16" => S16,
            "s32" => S32,
            "bool" => Bool,
            "void" => Void,
            _ => null!
        };
        return type is not null;
    }
}

// ---- expressions ------------------------------------------------------------------------------

public abstract record RExpr;

public sealed record RNumber(long Value) : RExpr;

public sealed record RIdent(string Name) : RExpr;

public sealed record RUnary(char Op, RExpr Operand) : RExpr;

public sealed record RBinary(char Op, RExpr Left, RExpr Right) : RExpr;

public sealed record RCall(string Name, ImmutableArray<RExpr> Args) : RExpr;

public sealed record RDeref(ReverseCType Type, RExpr Address) : RExpr;

/// <summary>Postfix <c>++</c>/<c>--</c> on a register alias (an effective-address post-increment, or an inc/dec statement).</summary>
public sealed record RPostOp(RExpr Target, int Delta) : RExpr;

public sealed record RPreDec(RExpr Target) : RExpr;

// ---- statements -------------------------------------------------------------------------------

public abstract record RStmt
{
    public int Line { get; init; }
}

public sealed record RAssign(RExpr Target, RExpr Value) : RStmt;

public sealed record ROpAssign(string Op, RExpr Target, RExpr Value) : RStmt;

public sealed record RIncDec(RExpr Target, int Delta) : RStmt;

public sealed record RCallStmt(string Name, ImmutableArray<RExpr> Args) : RStmt;

public sealed record RLabel(string Name) : RStmt;

public sealed record RGoto(string Label) : RStmt;

public sealed record RIf(RExpr Condition, RStmt Then, RStmt? Else = null) : RStmt;

public sealed record RWhile(RExpr Condition, RBlock Body) : RStmt;

public sealed record RDoWhile(RBlock Body, RExpr Condition) : RStmt;

public sealed record RFor(RStmt? Init, RExpr Condition, RStmt? Step, RBlock Body) : RStmt;

public sealed record RBlock(ImmutableArray<RStmt> Statements) : RStmt;

// ---- declarations -----------------------------------------------------------------------------

public abstract record RInit;

public sealed record RInitExpr(RExpr Value) : RInit;

public sealed record RInitList(ImmutableArray<RInit> Items) : RInit;

public sealed record RField(string Name, ReverseCType Type, int ArrayLength);

public sealed record RStruct(string Name, ImmutableArray<RField> Fields);

public sealed record RConst(string Name, ReverseCType Type, long Value);

public sealed record RDataDecl(string Name, ReverseCType Type, int ArrayLength, uint? Address, RInit? Init,
                               bool Extern, int Line)
{
    /// <summary>A machine object's declaration in the generated block (declared, never stored).</summary>
    public bool IsMachineObject { get; init; }
}

public sealed record RFunction(string Name, uint Address, ImmutableArray<RStmt> Body, int Line);

/// <summary>The parsed project: structs, constants, placed data, functions and the machine block.</summary>
public sealed class RTranslationUnit
{
    public ImmutableArray<RStruct> Structs { get; init; } = ImmutableArray<RStruct>.Empty;
    public ImmutableArray<RConst> Consts { get; init; } = ImmutableArray<RConst>.Empty;
    public ImmutableArray<RDataDecl> Data { get; init; } = ImmutableArray<RDataDecl>.Empty;
    public ImmutableArray<RFunction> Functions { get; init; } = ImmutableArray<RFunction>.Empty;
}

/// <summary>The machine's own register aliases, status pseudo-registers and flags (declared, never stored).</summary>
public static class MachineObjects
{
    public const string RegisterNames =
        "d0l d1l d2l d3l d4l d5l d6l d7l d0w d1w d2w d3w d4w d5w d6w d7w d0b d1b d2b d3b d4b d5b d6b d7b " +
        "a0 a1 a2 a3 a4 a5 a6 a7 sp sr ccr n z v c x";

    /// <summary>A register alias or pseudo-register: its operand kind, register number and size code.</summary>
    public static bool TryParseRegister(string name, out OperandKind kind, out int register, out int sizeCode,
                                        out ReverseCType type)
    {
        kind = OperandKind.DataRegister;
        register = 0;
        sizeCode = -1;
        type = ReverseCType.U32;

        if (name.Length >= 2 && name[0] == 'd' && name[1] >= '0' && name[1] <= '7')
        {
            register = name[1] - '0';
            if (name.Length != 3)
            {
                return false;
            }

            kind = OperandKind.DataRegister;
            switch (name[2])
            {
                case 'b': sizeCode = 0; type = ReverseCType.U8; return true;
                case 'w': sizeCode = 1; type = ReverseCType.U16; return true;
                case 'l': sizeCode = 2; type = ReverseCType.U32; return true;
                default: return false;
            }
        }

        if (name == "sp")
        {
            kind = OperandKind.AddressRegister;
            register = 7;
            type = ReverseCType.U32;
            return true;
        }

        if (name == "a7")
        {
            kind = OperandKind.AddressRegister;
            register = 7;
            type = ReverseCType.U32;
            return true;
        }

        if (name.Length == 2 && name[0] == 'a' && name[1] >= '0' && name[1] <= '6')
        {
            kind = OperandKind.AddressRegister;
            register = name[1] - '0';
            type = ReverseCType.U32;
            return true;
        }

        if (name == "sr")
        {
            kind = OperandKind.StatusRegister;
            type = ReverseCType.U16;
            return true;
        }

        if (name == "ccr")
        {
            kind = OperandKind.ConditionCodeRegister;
            type = ReverseCType.U16;
            return true;
        }

        if (name is "n" or "z" or "v" or "c" or "x")
        {
            kind = OperandKind.DataRegister;
            register = -1;
            sizeCode = 0;
            type = ReverseCType.U8;
            return true;
        }

        return false;
    }

    public static bool IsFlag(string name) => name is "n" or "z" or "v" or "c" or "x";

    /// <summary>An index token: d0w/d0l/a0w/a0l … (a7 is the stack register as an index).</summary>
    public static bool TryParseIndex(string name, out int register, out bool address, out bool isLong)
    {
        register = 0;
        address = false;
        isLong = false;
        if (name.Length != 3)
        {
            return false;
        }

        char family = name[0];
        char width = name[2];
        if ((family != 'd' && family != 'a') || name[1] < '0' || name[1] > '7' || (width != 'w' && width != 'l'))
        {
            return false;
        }

        register = name[1] - '0';
        address = family == 'a';
        isLong = width == 'l';
        return true;
    }

    public static string RegisterName(OperandKind kind, int register, int sizeCode) => kind switch
    {
        OperandKind.DataRegister => register < 0 ? "?" : "d" + register.ToString(CultureInfo.InvariantCulture) +
            (sizeCode == 0 ? "b" : sizeCode == 1 ? "w" : "l"),
        OperandKind.AddressRegister => register == 7 ? "sp" : "a" + register.ToString(CultureInfo.InvariantCulture),
        _ => "?"
    };

    /// <summary>The generated machine block the declarations text opens with.</summary>
    public static string Header()
    {
        var builder = new System.Text.StringBuilder();
        builder.Append("// the machine's own objects — declared by the notation, never stored\n");
        builder.Append("u32 d0l; u32 d1l; u32 d2l; u32 d3l; u32 d4l; u32 d5l; u32 d6l; u32 d7l;\n");
        builder.Append("u16 d0w; u16 d1w; u16 d2w; u16 d3w; u16 d4w; u16 d5w; u16 d6w; u16 d7w;\n");
        builder.Append("u8 d0b; u8 d1b; u8 d2b; u8 d3b; u8 d4b; u8 d5b; u8 d6b; u8 d7b;\n");
        builder.Append("u32 a0; u32 a1; u32 a2; u32 a3; u32 a4; u32 a5; u32 a6; u32 sp;\n");
        builder.Append("u16 sr; u16 ccr;\n");
        builder.Append("u8 n; u8 z; u8 v; u8 c; u8 x;\n");
        return builder.ToString();
    }
}

/// <summary>The condition-code names the branch intrinsics and sugars use.</summary>
public static class Conditions
{
    public static readonly string[] Names =
        ["t", "f", "hi", "ls", "cc", "cs", "ne", "eq", "vc", "vs", "pl", "mi", "ge", "lt", "gt", "le"];

    public static bool TryParse(string name, out int condition)
    {
        condition = Array.IndexOf(Names, name);
        return condition >= 0;
    }

    public static int Invert(int condition) => condition ^ 1;

    public static string Name(int condition) => Names[condition & 15];
}
