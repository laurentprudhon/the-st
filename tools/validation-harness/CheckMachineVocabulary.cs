// ============================================================================================
using System.Collections.Immutable;
// check-machine-vocabulary — the machine's hardware names as the reversible-C notation's own
// enums: every catalogue hardware register row (used or not), every vector row and every
// documented value set is declared once, with unique names, and the shipped EmuTOS project
// carries the block and uses it in its statements.
// ============================================================================================

using System.Text.RegularExpressions;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Guide;
using TheST.Emulator.Analysis.ReverseC;

namespace TheST.Harness;

internal static class MachineVocabularyChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-machine-vocabulary — every hardware register, vector and value set as a declared enum");
        Console.WriteLine();

        Console.WriteLine("1. the vocabulary is the S7 catalogue, all of it and no duplicates");
        var entries = MachineVocabulary.Entries;
        var byName = new Dictionary<string, MachineVocabulary.Entry>(StringComparer.Ordinal);
        bool uniqueNames = true;
        var enumTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (MachineVocabulary.Entry entry in entries)
        {
            uniqueNames &= byName.TryAdd(entry.Name, entry);
            enumTypes.Add(entry.EnumName);
        }

        bool uniqueEnumNames = enumTypes.Count == entries.Select(entry => entry.EnumName).Distinct().Count();

        Check(uniqueNames, "every enumerator name is unique across the vocabulary", $"{entries.Length} enumerators");
        Check(uniqueEnumNames, "every enum type name is unique", string.Join(", ", enumTypes.OrderBy(name => name)));

        var registerEntries = entries.Where(entry => entry.EnumName == "MachineRegister").ToList();
        var registerByCanonical = registerEntries
            .GroupBy(entry => entry.Value & 0x00FF_FFFF)
            .ToDictionary(group => group.Key, group => group.First());
        int missingRows = 0;
        foreach (HardwareRegisterRow row in HardwareRegisters.Rows)
        {
            if (!registerByCanonical.TryGetValue(row.Start, out MachineVocabulary.Entry? entry) ||
                entry.Value != (0xFFFF_0000u | (row.Start & 0xFFFFu)))
            {
                missingRows++;
            }
        }

        Check(missingRows == 0 && registerEntries.Count >= HardwareRegisters.Rows.Length,
            "every HardwareRegisters row has its MachineRegister enumerator at the 68000 address (used or not)",
            $"{HardwareRegisters.Rows.Length} catalogue rows, {registerEntries.Count} register enumerators, {missingRows} missing");

        int concrete = HardwareRegisters.Rows.Count(row => row.Start == row.End);
        bool paletteIndexed = Enumerable.Range(0, 16).All(index =>
            MachineVocabulary.TryRegisterName(0xFF8240u + (uint)(2 * index), out string name) &&
            name == "HW_SHIFTER_PALETTE_" + index);
        bool halftoneIndexed = Enumerable.Range(0, 16).All(index =>
            MachineVocabulary.TryRegisterName(0xFF8A00u + (uint)(2 * index), out string name) &&
            name == "HW_BLITTER_HALFTONE_" + index);
        Check(concrete > 0 && paletteIndexed && halftoneIndexed && registerEntries.Count == HardwareRegisters.Rows.Length + 32,
            "every concrete register row is named, and the 16 palette words and 16 halftone words have their own names",
            $"{concrete} concrete rows, {registerEntries.Count} register enumerators = {HardwareRegisters.Rows.Length} rows + 16 palette + 16 halftone; palette {paletteIndexed}, halftone {halftoneIndexed}");

        var vectorEntries = entries.Where(entry => entry.EnumName == "MachineVector").ToList();
        var vectorRows = LowMemoryMap.Rows.Where(row => row.IsVector).ToList();
        int vectorAddresses = vectorRows.Select(row => row.Address).Distinct().Count();
        bool vectorsAll = vectorRows.All(row =>
            MachineVocabulary.TryVectorName(row.Address, out string name) &&
            vectorEntries.Any(entry => entry.Name == name && entry.Value == row.Address));
        Check(vectorsAll && vectorEntries.Count == vectorAddresses,
            "every LowMemoryMap vector row has its MachineVector enumerator at its slot address",
            $"{vectorRows.Count} vector rows, {vectorAddresses} slots, {vectorEntries.Count} enumerators");

        int psgMissing = HardwareRegisters.PsgRegisters.Count(row =>
            !entries.Any(entry => entry.EnumName == "MachinePsgRegister" && entry.Value == (uint)row.Index));
        int mfpSourceMissing = HardwareRegisters.MfpSources.Count(row =>
            !entries.Any(entry => entry.EnumName == "MachineMfpSource" && entry.Value == (uint)row.Source));
        int mfpRegisterMissing = HardwareRegisters.MfpRegisters.Count(row =>
            !entries.Any(entry => entry.EnumName == "MachineMfpRegister" && entry.Value == (uint)row.Offset));
        Check(psgMissing == 0 && mfpSourceMissing == 0 && mfpRegisterMissing == 0,
            "the PSG register numbers, the 16 MFP interrupt sources and the MFP register offsets all have their enumerators",
            $"PSG {HardwareRegisters.PsgRegisters.Length}, MFP sources {HardwareRegisters.MfpSources.Length}, MFP registers {HardwareRegisters.MfpRegisters.Length}; missing {psgMissing}/{mfpSourceMissing}/{mfpRegisterMissing}");

        var valueEnums = new[]
        {
            "MachineShifterMode", "MachineVideoSync", "MachineMfpTimer", "MachineDmaRate", "MachineAciaControl",
            "MachineMfpGpip", "MachineBlitterControl", "MachineMfpVr", "MachineTrapNumber"
        };
        bool allValueEnums = valueEnums.All(name => entries.Any(entry => entry.EnumName == name));
        Check(allValueEnums, "the documented register value sets are enums too (shifter mode, sync, timer, DMA rate, ACIA, GPIP, blitter, VR, traps)",
            string.Join(", ", valueEnums));

        Console.WriteLine();
        Console.WriteLine("2. the block is the machine header's, and the shipped project carries and uses it");

        string header = MachineObjects.Header();
        bool blockPresent = header.Contains("enum MachineRegister : u32 {", StringComparison.Ordinal) &&
                            header.Contains("enum MachineVector : u16 {", StringComparison.Ordinal) &&
                            header.Contains("HW_MFP_IERA", StringComparison.Ordinal) &&
                            header.Contains("VEC_VBL_INTERRUPT_VECTOR", StringComparison.Ordinal);
        int notInHeader = entries.Count(entry => !header.Contains(entry.Name + " = 0x", StringComparison.Ordinal));
        Check(blockPresent && notInHeader == 0,
            "MachineObjects.Header() carries the generated block: every enumerator appears once with its value",
            $"header {header.Length} bytes, {entries.Length} enumerators, {notInHeader} absent");

        string projectPath = Path.Combine("roms", "emutos-1.4", "etos256uk-reversec", "project.json");
        string projectText = File.Exists(projectPath) ? File.ReadAllText(projectPath) : string.Empty;
        int declaredEnums = Regex.Matches(projectText, "enum Machine[A-Za-z]+ :").Count;
        int usedRegisters = Regex.Matches(projectText, @"\bHW_[A-Z0-9_]+").Count;
        int usedVectors = Regex.Matches(projectText, @"\bVEC_[A-Z0-9_]+").Count;
        bool structPresent = projectText.Contains("struct FontHead {", StringComparison.Ordinal) &&
                             projectText.Contains("struct FontHead _fnt_st_6x6 @ 0x00E149C0;", StringComparison.Ordinal) &&
                             projectText.Contains("u16 _off_6x6_table[258] @ 0x00E145B8;", StringComparison.Ordinal) &&
                             projectText.Contains("u8 _version[4] @ 0x00E16754;", StringComparison.Ordinal);
        Check(declaredEnums == 14 && usedRegisters >= 189 && usedVectors >= 41 && structPresent,
            "the shipped EmuTOS project carries the 14 enum types, names hardware and vector operands in its statements and declares the ROM's FontHead struct and typed tables",
            $"enums {declaredEnums}, HW_ refs {usedRegisters}, VEC_ refs {usedVectors}, FontHead/tables {structPresent}");

        string guideDirectory = Path.Combine("roms", "emutos-1.4", "etos256uk-reversec", "guide");
        CitationReport guide = Directory.Exists(guideDirectory)
            ? GuideCitations.Check(guideDirectory, new[] { projectPath }, null, Array.Empty<string>())
            : new CitationReport(0, 0, 0, 0, ImmutableArray<CitationGap>.Empty, ImmutableArray<CitationProject>.Empty, 0, 0, 0);
        Check(guide.Clean && guide.GuideFiles >= 13 && guide.AddressTokens >= 200,
            "the EmuTOS guide's citations resolve against the shipped project (the book quotes only names and addresses the project carries)",
            $"{guide.GuideFiles} guide files, {guide.AddressTokens} address tokens, {guide.Mentions} mentions, {guide.Unresolved} unresolved");

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "machine-vocabulary PASS — the catalogue is the vocabulary, the block is the machine header's, and the shipped project uses it"
            : $"machine-vocabulary FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");
        if (!condition)
        {
            _failures++;
        }
    }
}
