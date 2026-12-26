// ============================================================================================
// check-lowering-table — #550: the reverse C instruction equivalence table, graded.
//
// The table is derived (EquivalenceTable): every 65 536 first word, read under a small set of
// extension-word probes, rendered as the reversible C statement, lowered back to words and encoded
// through InstructionEncoder. This check grades the derived rows and the generated document:
//   1. the addressing-mode vocabulary is the decoder's own OperandKind, total and all used;
//   2. the derivation is total over the decoder's families and every sample round-trips (no sample
//      dropped, no spelling refused, no different words);
//   3. every row's witness decodes to the row's family/size/modes, re-encodes through
//      InstructionEncoder to the same words, and its C spelling lowers to those words; a tier-1
//      row's intrinsic fallback lowers to the same words too;
//   4. the tier census agrees with LoweringTable (Operator families have an operator row, Intrinsic
//      and Sugar families only tier-2 rows, Illegal none);
//   5. the zero-extension sweep of all 65 536 first words lands on a row (coverage);
//   6. the document's generated block parses back to the same keys and every documented row
//      re-encodes and re-lowers (a hand-edited row fails here), and the block is byte-identical
//      to the generator's own output.
//
// `--write [DOC]` rewrites the block between the markers (the generator the document names);
// the default run grades the document as committed.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Machine.Cpu;

namespace TheST.Harness;

internal static class LoweringTableChecks
{
    const string DefaultDocument = "design/reverse-c-notation.md";
    const uint Address = EquivalenceTable.SampleAddress;

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        bool write = false;
        string documentPath = DefaultDocument;
        foreach (string arg in args)
        {
            if (arg == "--write")
            {
                write = true;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                return Program.Unknown(arg);
            }
            else
            {
                documentPath = arg;
            }
        }

        Console.WriteLine("check-lowering-table — #550: the reverse C instruction equivalence table");
        Console.WriteLine();

        if (write)
        {
            if (!File.Exists(documentPath))
            {
                Console.Error.WriteLine($"check-lowering-table: {documentPath} does not exist — create it with the two markers first");
                return 1;
            }

            string original = File.ReadAllText(documentPath);
            string rewritten = EquivalenceTable.ReplaceBlock(original, out bool replaced);
            if (!replaced)
            {
                Console.Error.WriteLine($"check-lowering-table: {documentPath} carries no generated block markers");
                return 1;
            }

            File.WriteAllText(documentPath, rewritten);
            Console.WriteLine($"wrote {documentPath}: rows {EquivalenceTable.Rows.Length}, families {EquivalenceTable.Rows.Select(row => row.Family).Distinct().Count()}");
            Console.WriteLine();
        }

        ImmutableArray<EquivalenceRow> rows = EquivalenceTable.Rows;

        VocabularySection();
        Console.WriteLine();
        DerivationSection(rows);
        Console.WriteLine();
        RowSection(rows);
        Console.WriteLine();
        CensusSection(rows);
        Console.WriteLine();
        CoverageSection(rows);
        Console.WriteLine();
        DocumentSection(rows, documentPath);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "check-lowering-table PASS" : $"check-lowering-table FAIL ({_failures} failing)");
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

    static string Hex(ushort word) => word.ToString("X4", CultureInfo.InvariantCulture);

    static string Words(ImmutableArray<ushort> words) => string.Join(" ", words.Select(Hex));

    // =============================================================================================
    // 1. the vocabulary
    // =============================================================================================

    static void VocabularySection()
    {
        Console.WriteLine("1. vocabulary — the addressing modes are the decoder's own OperandKind");
        ImmutableArray<OperandKind> all = AddressingModes.All;
        var names = all.Select(AddressingModes.Name).ToArray();
        Check(names.Distinct(StringComparer.Ordinal).Count() == all.Length &&
              names.All(name => !string.IsNullOrWhiteSpace(name)),
            "every operand kind has one distinct 68000 mode name",
            $"kinds {all.Length}: {string.Join(", ", names)}");

        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquivalenceRow row in EquivalenceTable.Rows)
        {
            if (row.Modes == "—")
            {
                continue;
            }

            foreach (string mode in row.Modes.Split(", ", StringSplitOptions.RemoveEmptyEntries))
            {
                used.Add(mode);
            }
        }

        Check(used.SetEquals(names),
            "every mode of the vocabulary is the mode of at least one row, and no row names a mode outside it",
            $"used {used.Count} of {names.Length}");
    }

    // =============================================================================================
    // 2. the derivation
    // =============================================================================================

    static void DerivationSection(ImmutableArray<EquivalenceRow> rows)
    {
        Console.WriteLine("2. derivation — decode × extension probes → spelling → lower → encode");
        ImmutableArray<string> unresolved = EquivalenceTable.Unresolved;
        Check(EquivalenceTable.UnresolvedCount == 0,
            "every sampled instruction round-trips: the reader's words are the encoder's, and the spelling lowers to them",
            $"sampled {EquivalenceTable.Sampled}, unresolved {EquivalenceTable.UnresolvedCount}, " +
            $"non-code (don't-care probe bits) {EquivalenceTable.NonCanonicalCount}" +
            (unresolved.Length == 0 ? string.Empty : Environment.NewLine + "         " + string.Join(Environment.NewLine + "         ", unresolved)));

        M68000.Family[] families = Enum.GetValues<M68000.Family>();
        int decodable = families.Count(family => family != M68000.Family.Illegal);
        var covered = new HashSet<M68000.Family>(rows.Select(row => row.Family));
        Check(covered.Count == decodable && !covered.Contains(M68000.Family.Illegal),
            "every family the decoder names has rows, and Illegal (no spelling) has none",
            $"rows {rows.Length}, families {covered.Count} of {decodable} decodable (of {families.Length})");

        bool ordered = true;
        for (int i = 1; i < rows.Length; i++)
        {
            if ((int)rows[i].Family < (int)rows[i - 1].Family)
            {
                ordered = false;
            }
        }

        Check(ordered, "the rows are ordered by the decoder's family enum");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        bool distinct = rows.All(row => keys.Add(EquivalenceTable.Key(row)));
        Check(distinct, "no two rows share a key (family, size, modes, spelling template)",
            $"keys {keys.Count} of {rows.Length}");
        Check(rows.All(row => row.Tier is 1 or 2 && row.Witness.Length > 0 && row.Spelling.Length > 0),
            "every row carries a tier (1 operator, 2 intrinsic), a spelling and a bytes witness");
    }

    // =============================================================================================
    // 3. every row, re-derived from its own witness
    // =============================================================================================

    static void RowSection(ImmutableArray<EquivalenceRow> rows)
    {
        Console.WriteLine("3. rows — each row's witness, encoder, spelling and intrinsic fallback agree");
        var witnessDecodeFailures = new List<string>();
        var witnessMismatch = new List<string>();
        var spellingFailures = new List<string>();
        var fallbackFailures = new List<string>();

        foreach (EquivalenceRow row in rows)
        {
            Instruction? instruction = DecodeWitness(row.Witness);
            if (instruction is null || instruction.Family != row.Family ||
                EquivalenceTable.SizeToken(instruction.Text) != row.Size ||
                EquivalenceTable.Modes(instruction) != row.Modes)
            {
                Note(witnessDecodeFailures, $"{row.Family} {row.Size} {row.Modes}: witness {Words(row.Witness)} decodes to " +
                    (instruction is null ? "nothing" : $"{instruction.Family} {instruction.Text}"));
                continue;
            }

            EncodeResult encoded = InstructionEncoder.Encode(instruction);
            if (!encoded.Encoded || !encoded.Words.SequenceEqual(row.Witness))
            {
                Note(witnessMismatch, $"{row.Family} {row.Size} {row.Modes}: {Words(encoded.Words)} vs {Words(row.Witness)}" +
                    (encoded.Refusal is null ? string.Empty : $" ({encoded.Refusal})"));
            }

            string spelling;
            int tier;
            try
            {
                (spelling, tier) = Decompiler.RenderStatement(instruction);
            }
            catch (ReverseCException exception)
            {
                Note(spellingFailures, $"{row.Family} {row.Size} {row.Modes}: {exception.Message}");
                continue;
            }

            SingleLowerResult lowered = Lowerer.LowerStatementText(row.Spelling, Address, EquivalenceTable.Labels(row.Spelling));
            if (spelling != row.Spelling || tier != row.Tier || !lowered.Lowered ||
                !lowered.Words.SequenceEqual(row.Witness))
            {
                Note(spellingFailures, $"{row.Family} {row.Size} {row.Modes}: '{row.Spelling}' tier {row.Tier} lowers to " +
                    $"{(lowered.Lowered ? Words(lowered.Words) : lowered.Error)}; the decompiler emits '{spelling}' tier {tier} " +
                    $"for the witness's {Words(instruction.Words)}");
            }

            if (row.Tier == 1)
            {
                string fallback;
                try
                {
                    fallback = Decompiler.RenderIntrinsic(instruction);
                }
                catch (ReverseCException exception)
                {
                    Note(fallbackFailures, $"{row.Family} {row.Size} {row.Modes}: {exception.Message}");
                    continue;
                }

                SingleLowerResult loweredFallback = Lowerer.LowerStatementText(fallback, Address, EquivalenceTable.Labels(fallback));
                if (fallback != row.Fallback || !loweredFallback.Lowered || !loweredFallback.Words.SequenceEqual(row.Witness))
                {
                    Note(fallbackFailures, $"{row.Family} {row.Size} {row.Modes}: '{fallback}' lowers to " +
                        $"{(loweredFallback.Lowered ? Words(loweredFallback.Words) : loweredFallback.Error)}; row says '{row.Fallback}'");
                }
            }
            else if (row.Fallback != "—")
            {
                Note(fallbackFailures, $"{row.Family} {row.Size} {row.Modes}: a tier-2 row carries fallback '{row.Fallback}'");
            }
        }

        Check(witnessDecodeFailures.Count == 0, "every row's witness decodes to the row's family, size and modes", First(witnessDecodeFailures));
        Check(witnessMismatch.Count == 0, "every row's witness is InstructionEncoder's own encode of the decoded instruction", First(witnessMismatch));
        Check(spellingFailures.Count == 0, "every row's C spelling is the decompiler's canonical statement and lowers to the row's words", First(spellingFailures));
        Check(fallbackFailures.Count == 0, "every tier-1 row's intrinsic fallback lowers to the same words; a tier-2 row has none (its spelling is the intrinsic)", First(fallbackFailures));
    }

    static Instruction? DecodeWitness(ImmutableArray<ushort> witness)
    {
        byte[] buffer = new byte[24];
        for (int i = 0; i < witness.Length && (i * 2) + 1 < buffer.Length; i++)
        {
            buffer[i * 2] = (byte)(witness[i] >> 8);
            buffer[i * 2 + 1] = (byte)witness[i];
        }

        return InstructionReader.Read(buffer, Address, Address);
    }

    static void Note(List<string> failures, string message)
    {
        if (failures.Count < 8)
        {
            failures.Add(message);
        }
    }

    static string First(List<string> failures) => failures.Count == 0
        ? string.Empty
        : failures.Count + " failing: " + string.Join(Environment.NewLine + "         ", failures);

    // =============================================================================================
    // 4. the census against LoweringTable
    // =============================================================================================

    static void CensusSection(ImmutableArray<EquivalenceRow> rows)
    {
        Console.WriteLine("4. census — the rows agree with LoweringTable's declared tiers");
        var failures = new List<string>();
        int operatorFamilies = 0, intrinsicFamilies = 0, sugarFamilies = 0, refusedFamilies = 0;
        foreach (M68000.Family family in Enum.GetValues<M68000.Family>())
        {
            LoweringRow? declared = LoweringTable.Row(family);
            if (declared is null)
            {
                Note(failures, $"{family} has no LoweringTable row");
                continue;
            }

            int tier1 = rows.Count(row => row.Family == family && row.Tier == 1);
            int tier2 = rows.Count(row => row.Family == family && row.Tier == 2);
            switch (declared.Tier)
            {
                case LoweringTier.Operator:
                    operatorFamilies++;
                    if (tier1 == 0)
                    {
                        Note(failures, $"{family}: LoweringTable says Operator but no row is tier 1 ({tier2} tier 2)");
                    }

                    break;
                case LoweringTier.Intrinsic:
                    intrinsicFamilies++;
                    if (tier1 != 0 || tier2 == 0)
                    {
                        Note(failures, $"{family}: LoweringTable says Intrinsic but rows are {tier1} tier 1, {tier2} tier 2");
                    }

                    break;
                case LoweringTier.Sugar:
                    sugarFamilies++;
                    if (tier1 != 0 || tier2 == 0 || declared.SugarForms == "—")
                    {
                        Note(failures, $"{family}: LoweringTable says Sugar but rows are {tier1} tier 1, {tier2} tier 2");
                    }

                    break;
                case LoweringTier.Refused:
                    refusedFamilies++;
                    if (tier1 != 0 || tier2 != 0)
                    {
                        Note(failures, $"{family}: LoweringTable says Refused but rows exist ({tier1}/{tier2})");
                    }

                    break;
            }

            if (declared.IntrinsicForm == "—" && declared.Tier != LoweringTier.Refused)
            {
                Note(failures, $"{family}: LoweringTable carries no intrinsic form");
            }
        }

        Check(failures.Count == 0,
            "Operator families have an operator row, Intrinsic and Sugar families only tier-2 rows, Illegal none",
            $"families: operator {operatorFamilies}, intrinsic {intrinsicFamilies}, sugar {sugarFamilies}, refused {refusedFamilies}; " +
            $"rows: tier 1 {rows.Count(row => row.Tier == 1)}, tier 2 {rows.Count(row => row.Tier == 2)}" +
            (failures.Count == 0 ? string.Empty : Environment.NewLine + "         " + string.Join(Environment.NewLine + "         ", failures)));
    }

    // =============================================================================================
    // 5. the zero-extension sweep lands on a row
    // =============================================================================================

    static void CoverageSection(ImmutableArray<EquivalenceRow> rows)
    {
        Console.WriteLine("5. coverage — every non-illegal first word (extension words zero) lands on a row");
        var keys = new HashSet<string>(rows.Select(EquivalenceTable.Key), StringComparer.Ordinal);
        byte[] buffer = new byte[24];
        int swept = 0, illegal = 0, missing = 0;
        var uncovered = new List<string>();
        for (int opcode = 0; opcode <= 0xFFFF; opcode++)
        {
            M68000.Decode.TryDecode((ushort)opcode, out M68000.Decoded decoded);
            if (decoded.Family == M68000.Family.Illegal)
            {
                illegal++;
                continue;
            }

            Array.Clear(buffer);
            buffer[0] = (byte)(opcode >> 8);
            buffer[1] = (byte)opcode;
            Instruction? instruction = InstructionReader.Read(buffer, Address, Address);
            if (instruction is null)
            {
                missing++;
                Note(uncovered, $"{opcode:X4}: the reader returned nothing");
                continue;
            }

            string text;
            try
            {
                (text, _) = Decompiler.RenderStatement(instruction);
            }
            catch (ReverseCException exception)
            {
                missing++;
                Note(uncovered, $"{opcode:X4}: {exception.Message}");
                continue;
            }

            swept++;
            string key = $"{instruction.Family}|{EquivalenceTable.SizeToken(instruction.Text)}|" +
                         $"{EquivalenceTable.Modes(instruction)}|{EquivalenceTable.Template(text)}";
            if (!keys.Contains(key))
            {
                missing++;
                Note(uncovered, $"{opcode:X4} {instruction.Family} '{text}': no row for {key}");
            }
        }

        Check(missing == 0 && illegal + swept == 65536,
            "every one of the 65 536 first words is either illegal (refused) or lands on a row",
            $"swept {swept}, illegal {illegal}, uncovered {missing}" +
            (uncovered.Count == 0 ? string.Empty : Environment.NewLine + "         " + string.Join(Environment.NewLine + "         ", uncovered)));
    }

    // =============================================================================================
    // 6. the document — parsed back, re-encoded, and byte-identical to the generator
    // =============================================================================================

    sealed record DocumentRow(M68000.Family Family, string Size, string Modes, string Spelling, int Tier,
                              string Lowered, ImmutableArray<ushort> Witness, string Fallback, int Line);

    static void DocumentSection(ImmutableArray<EquivalenceRow> rows, string documentPath)
    {
        Console.WriteLine($"6. document — {documentPath}: the generated block parses back and equals the generator");
        if (!File.Exists(documentPath))
        {
            Check(false, "the document exists", $"{documentPath} not found (run from the repository root)");
            return;
        }

        string document = File.ReadAllText(documentPath);
        int begin = document.IndexOf(EquivalenceTable.BeginMarker, StringComparison.Ordinal);
        int end = document.IndexOf(EquivalenceTable.EndMarker, StringComparison.Ordinal);
        if (begin < 0 || end < 0 || end < begin ||
            document.IndexOf(EquivalenceTable.BeginMarker, begin + 1, StringComparison.Ordinal) >= 0)
        {
            Check(false, "the document carries exactly one generated block between its markers");
            return;
        }

        string block = document[begin..(end + EquivalenceTable.EndMarker.Length)];
        string generated = EquivalenceTable.DocumentBlock();
        int firstDifference = -1;
        int limit = Math.Min(block.Length, generated.Length);
        for (int i = 0; i < limit; i++)
        {
            if (block[i] != generated[i])
            {
                firstDifference = i;
                break;
            }
        }

        bool identical = firstDifference < 0 && block.Length == generated.Length;
        int difference = firstDifference < 0 ? limit : firstDifference;
        Check(identical, "the document's generated block is byte-identical to the generator's output",
            identical
                ? $"block {block.Length} bytes, sha256 {Hash(block)[..16]}"
                : $"first difference at byte {difference}: document '{Excerpt(block, difference)}' vs generator " +
                  $"'{ExcerptOrEnd(generated, difference)}'");

        List<DocumentRow> parsed = ParseDocumentRows(block, out List<string> parseErrors);
        Check(parseErrors.Count == 0 && parsed.Count == rows.Length,
            "the document's block parses to one row per generated row",
            $"parsed {parsed.Count}, generated {rows.Length}" +
            (parseErrors.Count == 0 ? string.Empty : Environment.NewLine + "         " + string.Join(Environment.NewLine + "         ", parseErrors)));

        var documented = parsed.Select(KeyOf).ToList();
        var expected = rows.Select(EquivalenceTable.Key).ToHashSet(StringComparer.Ordinal);
        var present = documented.ToHashSet(StringComparer.Ordinal);
        var missingKeys = expected.Where(key => !present.Contains(key)).Take(8).ToList();
        var extraKeys = present.Where(key => !expected.Contains(key)).Take(8).ToList();
        Check(missingKeys.Count == 0 && extraKeys.Count == 0 && parsed.Count == rows.Length,
            "the documented rows are the derived keys: no decodable family or mode is missing and no row is surplus",
            $"documented {present.Count}, derived {expected.Count}" +
            (missingKeys.Count == 0 && extraKeys.Count == 0
                ? string.Empty
                : $"; missing [{string.Join("; ", missingKeys)}], extra [{string.Join("; ", extraKeys)}]"));

        var failures = new List<string>();
        foreach (DocumentRow row in parsed)
        {
            Instruction? instruction = DecodeWitness(row.Witness);
            if (instruction is null || instruction.Family != row.Family ||
                EquivalenceTable.SizeToken(instruction.Text) != row.Size ||
                EquivalenceTable.Modes(instruction) != row.Modes)
            {
                Note(failures, $"line {row.Line} {row.Family} {row.Size} {row.Modes}: witness {Words(row.Witness)} decodes to " +
                    (instruction is null ? "nothing" : $"{instruction.Family} {instruction.Text}"));
                continue;
            }

            EncodeResult encoded = InstructionEncoder.Encode(instruction);
            if (!encoded.Encoded || !encoded.Words.SequenceEqual(row.Witness))
            {
                Note(failures, $"line {row.Line} {row.Family} {row.Size} {row.Modes}: InstructionEncoder answers {Words(encoded.Words)}, the row says {Words(row.Witness)}");
            }

            SingleLowerResult lowered = Lowerer.LowerStatementText(row.Spelling, Address, EquivalenceTable.Labels(row.Spelling));
            if (!lowered.Lowered || !lowered.Words.SequenceEqual(row.Witness))
            {
                Note(failures, $"line {row.Line} '{row.Spelling}' lowers to {(lowered.Lowered ? Words(lowered.Words) : lowered.Error)}, the row's witness is {Words(row.Witness)}");
            }

            string spelling;
            int tier;
            try
            {
                (spelling, tier) = Decompiler.RenderStatement(instruction);
            }
            catch (ReverseCException exception)
            {
                Note(failures, $"line {row.Line}: {exception.Message}");
                continue;
            }

            if (spelling != row.Spelling || tier != row.Tier || row.Lowered != instruction.Text)
            {
                Note(failures, $"line {row.Line} {row.Family} {row.Size} {row.Modes}: the tree spells the witness '{spelling}' tier {tier} as '{instruction.Text}'; the row says '{row.Spelling}' tier {row.Tier} as '{row.Lowered}'");
            }

            if (row.Tier == 1)
            {
                string fallback;
                try
                {
                    fallback = Decompiler.RenderIntrinsic(instruction);
                }
                catch (ReverseCException exception)
                {
                    Note(failures, $"line {row.Line}: {exception.Message}");
                    continue;
                }

                SingleLowerResult loweredFallback = Lowerer.LowerStatementText(fallback, Address, EquivalenceTable.Labels(fallback));
                if (row.Fallback != fallback || !loweredFallback.Lowered || !loweredFallback.Words.SequenceEqual(row.Witness))
                {
                    Note(failures, $"line {row.Line} {row.Family} {row.Size} {row.Modes}: fallback '{row.Fallback}' vs the tree's '{fallback}'" +
                        $" (lowers to {(loweredFallback.Lowered ? Words(loweredFallback.Words) : loweredFallback.Error)})");
                }
            }
            else if (row.Fallback != "—")
            {
                Note(failures, $"line {row.Line}: a tier-2 row carries fallback '{row.Fallback}'");
            }
        }

        Check(failures.Count == 0,
            "every documented row's spelling re-encodes to its witness through InstructionEncoder and Lowerer, and names the tree's canonical spelling and fallback",
            failures.Count == 0 ? $"rows verified {parsed.Count}" : First(failures));
    }

    static string Hash(string text)
    {
        byte[] bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    static string Excerpt(string text, int at)
    {
        int start = Math.Max(0, at - 12);
        int length = Math.Min(36, text.Length - start);
        return text.Substring(start, length).Replace("\n", "\\n", StringComparison.Ordinal);
    }

    static string ExcerptOrEnd(string text, int at) => at < text.Length ? Excerpt(text, at) : "<end>";

    static string KeyOf(DocumentRow row) =>
        $"{row.Family}|{row.Size}|{row.Modes}|{EquivalenceTable.Template(row.Spelling)}";

    static List<DocumentRow> ParseDocumentRows(string block, out List<string> errors)
    {
        var rows = new List<DocumentRow>();
        errors = [];
        M68000.Family? family = null;
        int lines = 0;
        foreach (string raw in block.Split('\n'))
        {
            lines++;
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                int dash = line.IndexOf(" — ", StringComparison.Ordinal);
                string name = dash < 0 ? line[4..] : line[4..dash];
                if (!Enum.TryParse(name, out M68000.Family parsedFamily) || !Enum.IsDefined(parsedFamily))
                {
                    errors.Add($"line {lines}: unknown family heading '{line}'");
                    family = null;
                    continue;
                }

                family = parsedFamily;
                continue;
            }

            if (!line.StartsWith('|'))
            {
                continue;
            }

            List<string> cells = SplitCells(line);
            if (cells.Count != 7 || cells[0] == "size" || cells[0].StartsWith("---", StringComparison.Ordinal))
            {
                continue;
            }

            if (family is null)
            {
                errors.Add($"line {lines}: row outside a family heading");
                continue;
            }

            if (!int.TryParse(cells[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tier))
            {
                errors.Add($"line {lines}: tier '{cells[3]}' is not an integer");
                continue;
            }

            var words = new List<ushort>();
            bool witnessOk = cells[5].Length > 0;
            foreach (string token in cells[5].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!ushort.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort word))
                {
                    witnessOk = false;
                    break;
                }

                words.Add(word);
            }

            if (!witnessOk || words.Count == 0)
            {
                errors.Add($"line {lines}: the witness '{cells[5]}' is not hex words");
                continue;
            }

            string fallback = cells[6] == "—" ? "—" : Uncode(cells[6]);
            rows.Add(new DocumentRow(family.Value, cells[0], cells[1], Uncode(cells[2]), tier,
                Uncode(cells[4]), words.ToImmutableArray(), fallback, lines));
        }

        return rows;
    }

    /// <summary>Split a markdown table line on unescaped pipes; unescape <c>\|</c> in the cells.</summary>
    static List<string> SplitCells(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        string inner = line.Trim();
        if (inner.StartsWith('|'))
        {
            inner = inner[1..];
        }

        if (inner.EndsWith('|'))
        {
            inner = inner[..^1];
        }

        for (int i = 0; i < inner.Length; i++)
        {
            char c = inner[i];
            if (c == '\\' && i + 1 < inner.Length && inner[i + 1] == '|')
            {
                cell.Append('|');
                i++;
                continue;
            }

            if (c == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                continue;
            }

            cell.Append(c);
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    static string Uncode(string cell)
    {
        string text = cell.Trim();
        if (text.Length >= 2 && text[0] == '`' && text[^1] == '`')
        {
            text = text[1..^1];
        }

        return text.Replace("\\|", "|", StringComparison.Ordinal);
    }
}
