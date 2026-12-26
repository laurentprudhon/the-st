using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The addressing-mode vocabulary of the reversible C: one name per <see cref="OperandKind"/>, in the
/// 68000 manual's own syntax. It is the decoder's model written for a reader — never a second
/// taxonomy. The check grades totality over the enum (every kind has a name, every name is used).
/// </summary>
public static class AddressingModes
{
    public static string Name(OperandKind kind) => kind switch
    {
        OperandKind.DataRegister => "Dn",
        OperandKind.AddressRegister => "An",
        OperandKind.AddressIndirect => "(An)",
        OperandKind.PostIncrement => "(An)+",
        OperandKind.PreDecrement => "-(An)",
        OperandKind.Displacement => "(d16,An)",
        OperandKind.Indexed => "(d8,An,Xn)",
        OperandKind.AbsoluteShort => "(xxx).w",
        OperandKind.AbsoluteLong => "(xxx).l",
        OperandKind.PcDisplacement => "(d16,PC)",
        OperandKind.PcIndexed => "(d8,PC,Xn)",
        OperandKind.Immediate => "#imm",
        OperandKind.StatusRegister => "SR",
        OperandKind.ConditionCodeRegister => "CCR",
        OperandKind.UserStackPointer => "USP",
        _ => kind.ToString()
    };

    public static ImmutableArray<OperandKind> All { get; } = Enum.GetValues<OperandKind>().ToImmutableArray();
}

/// <summary>
/// One row of the equivalence table: one <see cref="M68000.Family"/>, one size token, one operand-mode
/// shape and one spelling rule. The spelling is the statement text the tree's own decompiler emits for
/// the witness instruction; <see cref="Witness"/> is <see cref="InstructionEncoder"/>'s words for it;
/// <see cref="Lowered"/> is the listing text the reader produced; <see cref="Fallback"/> is the tier-2
/// mnemonic intrinsic that spells the same bytes when a tier-1 row has an operator spelling.
/// </summary>
public sealed record EquivalenceRow(
    M68000.Family Family,
    string Size,
    string Modes,
    string Spelling,
    int Tier,
    string Lowered,
    ImmutableArray<ushort> Witness,
    string Fallback,
    string Template);

/// <summary>
/// The instruction equivalence table (#550): every instruction family, operand size and addressing
/// mode the decoder can produce, with the reversible C spelling that lowers back to the exact words.
///
/// The table is derived, never typed: the 65 536 first words are decoded and read, the extension words
/// are filled with a small set of probe values (zero, one, 8, 9, 127, 128, 256, the four index classes,
/// a negative displacement and a sign-extending long address) so that every value class the lowering
/// rules branch on is sampled, each instruction is rendered by <see cref="Decompiler.RenderStatement"/>,
/// lowered back through <see cref="Lowerer.LowerStatementText"/> and encoded through
/// <see cref="InstructionEncoder"/>, and the samples are grouped by (family, size token, operand modes,
/// spelling template). A sample that does not round-trip is recorded in <see cref="Unresolved"/>, never
/// dropped silently. The document design/reverse-c-notation.md carries the generated table; the
/// check-lowering-table row grades every row and the document against this derivation.
/// </summary>
public static class EquivalenceTable
{
    public const uint SampleAddress = 0x0001_0000;

    public const string BeginMarker = "<!-- BEGIN GENERATED TABLE — check-lowering-table --write -->";
    public const string EndMarker = "<!-- END GENERATED TABLE -->";

    /// <summary>
    /// The extension-word probes, applied cyclically over the instruction's extension words. Each one
    /// exists for a value class the lowering rules branch on: 1 (a constant that fits s8), 0, 8 and 9
    /// (the addq/addi 1..8 boundary), 127/128 (the moveq s8 boundary), 256 (a word constant), 0x0800 /
    /// 0x8000 / 0x8800 (the index register's four classes: Dn.w, An.w, An.l; 0x0001 is Dn.w), 0xFF80
    /// (a negative displacement, -128), 0xFFFF8800 (the sign-extending absolute long of the hardware
    /// registers) and 0xFFFF (-1).
    /// </summary>
    static readonly ushort[][] Fills =
    [
        [0x0001], [0x0009], [0x0080], [0xFFFF, 0x8800], [0x0000], [0x0008], [0x007F],
        [0x0800], [0x8000], [0x8800], [0xFF80], [0xFFFF]
    ];

    static readonly Regex LabelPattern = new(@"\bL_[0-9A-F]{8}\b", RegexOptions.Compiled);

    /// <summary>The rows, in decoder enum order, then size, modes and spelling template.</summary>
    public static ImmutableArray<EquivalenceRow> Rows { get; }

    /// <summary>Samples that did not round-trip through the decoder, the encoder and the lowerer (first 24).</summary>
    public static ImmutableArray<string> Unresolved { get; }

    /// <summary>How many samples did not round-trip (the list above is capped at 24).</summary>
    public static int UnresolvedCount { get; }

    /// <summary>
    /// Samples whose bytes are not code: a byte immediate's extension word carries an ignored high byte
    /// (the reader takes the low byte, the encoder writes the canonical zero high byte), so the word's
    /// canonical re-encoding is not the sample's bytes — the reader's own <c>EncodesExactly</c> rule.
    /// </summary>
    public static int NonCanonicalCount { get; }

    /// <summary>Samples visited (every non-illegal first word under every fill).</summary>
    public static int Sampled { get; }

    static EquivalenceTable()
    {
        (Rows, Unresolved, UnresolvedCount, NonCanonicalCount, Sampled) = Build();
    }

    // =============================================================================================
    // the derivation
    // =============================================================================================

    static (ImmutableArray<EquivalenceRow>, ImmutableArray<string>, int, int, int) Build()
    {
        var rows = new List<EquivalenceRow>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var unresolved = new List<string>();
        int unresolvedCount = 0;
        int nonCanonical = 0;
        int sampled = 0;
        byte[] buffer = new byte[24];

        foreach (ushort[] fill in Fills)
        {
            for (int opcode = 0; opcode <= 0xFFFF; opcode++)
            {
                M68000.Decode.TryDecode((ushort)opcode, out M68000.Decoded decoded);
                if (decoded.Family == M68000.Family.Illegal)
                {
                    continue;
                }

                sampled++;
                Array.Clear(buffer);
                buffer[0] = (byte)(opcode >> 8);
                buffer[1] = (byte)opcode;
                for (int word = 1; word < buffer.Length / 2; word++)
                {
                    ushort value = fill[(word - 1) % fill.Length];
                    buffer[word * 2] = (byte)(value >> 8);
                    buffer[word * 2 + 1] = (byte)value;
                }

                Instruction? instruction = InstructionReader.Read(buffer, SampleAddress, SampleAddress);
                if (instruction is null || instruction.Words.Length == 0)
                {
                    Note(unresolved, ref unresolvedCount, $"{opcode:X4} fill {FillText(fill)}: the reader returned nothing");
                    continue;
                }

                EncodeResult encoded = InstructionEncoder.Encode(instruction);
                if (!encoded.Encoded || !encoded.Words.SequenceEqual(instruction.Words))
                {
                    if (IsDontCare(instruction, encoded))
                    {
                        nonCanonical++;
                        continue;
                    }

                    Note(unresolved, ref unresolvedCount,
                        $"{opcode:X4} fill {FillText(fill)}: the encoder answered {Words(encoded.Words)}" +
                        (encoded.Refusal is null ? string.Empty : $" ({encoded.Refusal})") +
                        $" for the reader's {Words(instruction.Words)}");
                    continue;
                }

                string spelling;
                int tier;
                try
                {
                    (spelling, tier) = Decompiler.RenderStatement(instruction);
                }
                catch (ReverseCException exception)
                {
                    Note(unresolved, ref unresolvedCount, $"{opcode:X4} fill {FillText(fill)}: {exception.Message}");
                    continue;
                }

                SingleLowerResult lowered = Lowerer.LowerStatementText(spelling, SampleAddress, Labels(spelling));
                if (!lowered.Lowered || !lowered.Words.SequenceEqual(instruction.Words))
                {
                    Note(unresolved, ref unresolvedCount,
                        $"{opcode:X4} fill {FillText(fill)} '{spelling}': lower {(lowered.Lowered ? Words(lowered.Words) : lowered.Error)}" +
                        $" for {Words(instruction.Words)}");
                    continue;
                }

                string size = SizeToken(instruction.Text);
                string modes = Modes(instruction);
                string template = Template(spelling);
                string key = $"{instruction.Family}|{size}|{modes}|{template}";
                if (!keys.Add(key))
                {
                    continue;
                }

                string fallback = "—";
                if (tier == 1)
                {
                    try
                    {
                        fallback = Decompiler.RenderIntrinsic(instruction);
                    }
                    catch (ReverseCException exception)
                    {
                        Note(unresolved, ref unresolvedCount,
                            $"{opcode:X4} fill {FillText(fill)} '{spelling}': the intrinsic fallback: {exception.Message}");
                        continue;
                    }
                }

                rows.Add(new EquivalenceRow(instruction.Family, size, modes, spelling, tier,
                    instruction.Text, encoded.Words, fallback, template));
            }
        }

        ImmutableArray<EquivalenceRow> ordered = rows
            .OrderBy(row => (int)row.Family)
            .ThenBy(row => SizeRank(row.Size))
            .ThenBy(row => row.Modes, StringComparer.Ordinal)
            .ThenBy(row => row.Template, StringComparer.Ordinal)
            .ToImmutableArray();
        return (ordered, unresolved.ToImmutableArray(), unresolvedCount, nonCanonical, sampled);
    }

    /// <summary>
    /// Whether a sample's bytes are not code by the reader's own <c>EncodesExactly</c> rule: the reader
    /// and the encoder agree except on bits the 68000 does not decode — a byte immediate's ignored high
    /// byte, or the index extension word's unused bits 10-8 — which the probes set because the fill is
    /// applied to every extension word of the instruction.
    /// </summary>
    static bool IsDontCare(Instruction instruction, EncodeResult encoded)
    {
        if (!encoded.Encoded || encoded.Words.Length != instruction.Words.Length)
        {
            return false;
        }

        int differences = 0;
        for (int i = 0; i < instruction.Words.Length; i++)
        {
            if (encoded.Words[i] == instruction.Words[i])
            {
                continue;
            }

            differences++;
            bool byteImmediate = encoded.Words[i] == (instruction.Words[i] & 0x00FF);
            bool indexUnusedBits = encoded.Words[i] == (instruction.Words[i] & 0xF8FF);
            if (!byteImmediate && !indexUnusedBits)
            {
                return false;
            }
        }

        return differences > 0;
    }

    static void Note(List<string> unresolved, ref int count, string message)
    {
        count++;
        if (unresolved.Count < 24)
        {
            unresolved.Add(message);
        }
    }

    static string FillText(ushort[] fill) =>
        string.Join(" ", fill.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)));

    static string Words(ImmutableArray<ushort> words) =>
        string.Join(" ", words.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)));

    static int SizeRank(string size) => size switch { "b" => 0, "w" => 1, "l" => 2, "s" => 3, _ => 4 };

    /// <summary>The labels a rendered spelling names (<c>L_xxxxxxxx</c>), resolved as the sweep resolves them.</summary>
    public static Dictionary<string, uint> Labels(string text)
    {
        var labels = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (Match match in LabelPattern.Matches(text))
        {
            uint? address = Decompiler.AddressFromLabelName(match.Value);
            if (address is { } value)
            {
                labels[match.Value] = value;
            }
        }

        return labels;
    }

    /// <summary>The size/form token the listing writes after the mnemonic (b/w/l, s for a short branch, — when none).</summary>
    public static string SizeToken(string listingText)
    {
        int space = listingText.IndexOf(' ');
        string head = space < 0 ? listingText : listingText[..space];
        int dot = head.IndexOf('.');
        return dot >= 0 && dot + 1 < head.Length ? head[(dot + 1)..] : "—";
    }

    /// <summary>The operand modes in the decoder's operand order, named by <see cref="AddressingModes"/>.</summary>
    public static string Modes(Instruction instruction) => instruction.Operands.Length == 0
        ? "—"
        : string.Join(", ", instruction.Operands.Select(operand => AddressingModes.Name(operand.Kind)));

    /// <summary>
    /// The spelling with its register numbers, labels, numbers and the sign of a displacement abstracted:
    /// the class key. A spelling is the same rule as another iff their templates agree — the index token
    /// after a <c>+</c> is <c>Xn</c> (all four index classes one rule), a signed displacement's sign is
    /// folded into its number (<c>aN + N</c>).
    /// </summary>
    public static string Template(string spelling)
    {
        string text = LabelPattern.Replace(spelling, "L");
        text = Regex.Replace(text, @"(?<=\+\s)[da][0-7][wl]\b", "Xn");
        text = Regex.Replace(text, @"\bd([0-7])([bwl])\b", "dN$2");
        text = Regex.Replace(text, @"\ba([0-7])([wl])\b", "aN$2");
        text = Regex.Replace(text, @"\ba([0-6])\b", "aN");
        text = Regex.Replace(text, @"\bsp\b", "aN");
        text = Regex.Replace(text, @"\s-\s+(?=(?:0x[0-9A-F]+|\d))", " + ");
        text = Regex.Replace(text, @"-(?=0x[0-9A-F]+\b|\d+\b)", string.Empty);
        text = Regex.Replace(text, @"\b0x[0-9A-F]+\b", "N");
        text = Regex.Replace(text, @"\b\d+\b", "N");
        text = Regex.Replace(text, @"\bd([0-7])\b", "dN");
        text = Regex.Replace(text, @"(?<![A-Za-z0-9_])(0x[0-9A-Fa-f]+|\d+)([bwl])\b", "N$2");
        return Regex.Replace(text, @"(\+\sXn)\s+\+\sN\b", "$1");
    }

    /// <summary>The row key the document's rows are compared on.</summary>
    public static string Key(EquivalenceRow row) => $"{row.Family}|{row.Size}|{row.Modes}|{row.Template}";

    // =============================================================================================
    // the generated document block
    // =============================================================================================

    /// <summary>The generated markdown: a per-family census and one table per family.</summary>
    public static string Markdown()
    {
        var builder = new StringBuilder();
        int operatorRows = Rows.Count(row => row.Tier == 1);
        int intrinsicRows = Rows.Length - operatorRows;
        int families = Rows.Select(row => row.Family).Distinct().Count();
        builder.Append("rows ").Append(Rows.Length.ToString("N0", CultureInfo.InvariantCulture))
            .Append(" — operator ").Append(operatorRows.ToString("N0", CultureInfo.InvariantCulture))
            .Append(", intrinsic ").Append(intrinsicRows.ToString("N0", CultureInfo.InvariantCulture))
            .Append("; families ").Append(families.ToString(CultureInfo.InvariantCulture))
            .Append(" of ").Append(Enum.GetValues<M68000.Family>().Length.ToString(CultureInfo.InvariantCulture))
            .Append(" (Illegal refused)\n\n");

        builder.Append("| operand kind (`OperandKind`) | mode |\n");
        builder.Append("|---|---|\n");
        foreach (OperandKind kind in AddressingModes.All)
        {
            builder.Append("| ").Append(kind).Append(" | ").Append(AddressingModes.Name(kind)).Append(" |\n");
        }

        builder.Append('\n');
        builder.Append("| family | rows | operator | intrinsic | sizes | modes |\n");
        builder.Append("|---|---:|---:|---:|---|---|\n");
        foreach (IGrouping<M68000.Family, EquivalenceRow> group in Rows.GroupBy(row => row.Family))
        {
            int operators = group.Count(row => row.Tier == 1);
            string sizes = string.Join(", ", group.Select(row => row.Size).Distinct().OrderBy(SizeRank));
            string modes = string.Join(", ", group.SelectMany(row => row.Modes == "—" ? [] : row.Modes.Split(", "))
                .Distinct().OrderBy(name => name, StringComparer.Ordinal));
            builder.Append("| ").Append(group.Key)
                .Append(" | ").Append(group.Count().ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append(operators.ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append((group.Count() - operators).ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append(sizes.Length == 0 ? "—" : sizes)
                .Append(" | ").Append(modes.Length == 0 ? "—" : modes)
                .Append(" |\n");
        }

        foreach (IGrouping<M68000.Family, EquivalenceRow> group in Rows.GroupBy(row => row.Family))
        {
            builder.Append('\n').Append("### ").Append(group.Key).Append(" — ")
                .Append(group.Count().ToString(CultureInfo.InvariantCulture)).Append(" rows\n\n");
            builder.Append("| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |\n");
            builder.Append("|---|---|---|---:|---|---|---|\n");
            foreach (EquivalenceRow row in group)
            {
                string fallback = row.Tier == 1 ? Code(row.Fallback) : "—";
                builder.Append("| ").Append(row.Size)
                    .Append(" | ").Append(row.Modes)
                    .Append(" | ").Append(Code(row.Spelling))
                    .Append(" | ").Append(row.Tier.ToString(CultureInfo.InvariantCulture))
                    .Append(" | ").Append(Code(row.Lowered))
                    .Append(" | ").Append(Words(row.Witness))
                    .Append(" | ").Append(fallback)
                    .Append(" |\n");
            }
        }

        return builder.ToString();
    }

    static string Code(string text) => "`" + text.Replace("|", "\\|", StringComparison.Ordinal) + "`";

    /// <summary>The generated block as it sits between the markers: the markers are the document's, the body is this.</summary>
    public static string DocumentBlock() => BeginMarker + "\n" + Markdown() + EndMarker;

    /// <summary>Replace the block between the markers in <paramref name="document"/>; refuses a document without them.</summary>
    public static string ReplaceBlock(string document, out bool replaced)
    {
        int begin = document.IndexOf(BeginMarker, StringComparison.Ordinal);
        int end = document.IndexOf(EndMarker, StringComparison.Ordinal);
        if (begin < 0 || end < 0 || end < begin)
        {
            replaced = false;
            return document;
        }

        int after = end + EndMarker.Length;
        replaced = true;
        return document[..begin] + DocumentBlock() + document[after..];
    }
}
