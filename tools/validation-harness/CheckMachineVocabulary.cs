// ============================================================================================
using System.Collections.Immutable;
// check-machine-vocabulary — the machine's hardware names as the reversible-C notation's own
// enums: every catalogue hardware register row (used or not), every vector row and every
// documented value set is declared once, with unique names, and the shipped EmuTOS project
// carries the block and uses it in its statements.
// ============================================================================================

using System.Globalization;
using System.Text.Json;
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
        string declarationsText = string.Empty;
        string statementsText = string.Empty;
        if (projectText.Length > 0)
        {
            using JsonDocument project = JsonDocument.Parse(projectText);
            declarationsText = project.RootElement.GetProperty("declarations").GetString() ?? string.Empty;
            statementsText = project.RootElement.GetProperty("statements").GetString() ?? string.Empty;
        }

        int declaredEnums = Regex.Matches(declarationsText, "^enum Machine(?:Register|Vector|PsgRegister|MfpSource|MfpRegister|ShifterMode|VideoSync|MfpTimer|DmaRate|AciaControl|MfpGpip|BlitterControl|MfpVr|TrapNumber) :", RegexOptions.Multiline).Count;
        int emutosEnums = Regex.Matches(declarationsText, "^enum (CookieTag|MachineId|VideoId|MemoryValidityMagic|Trap2Opcode|TosSysvar|LineAVar) :", RegexOptions.Multiline).Count;
        int enumerators = Regex.Matches(declarationsText, "^  [A-Z][A-Z0-9_]+ = 0x", RegexOptions.Multiline).Count;
        int usedRegisters = Regex.Matches(statementsText, @"\bHW_[A-Z0-9_]+").Count;
        int usedVectors = Regex.Matches(statementsText, @"\bVEC_[A-Z0-9_]+").Count;
        bool structPresent = declarationsText.Contains("struct FontHead {", StringComparison.Ordinal) &&
                             declarationsText.Contains("struct FontHead _fnt_st_6x6 @ 0x00E149C0;", StringComparison.Ordinal) &&
                             declarationsText.Contains("u16 _off_6x6_table[258] @ 0x00E145B8;", StringComparison.Ordinal) &&
                             declarationsText.Contains("u8 _version[4] @ 0x00E16754;", StringComparison.Ordinal);
        Check(declaredEnums == 14 && emutosEnums == 7 && enumerators == 505 && usedRegisters >= 189 && usedVectors >= 41 && structPresent,
            "the shipped EmuTOS project carries the 14 machine enums and the 7 EmuTOS domain enums (505 enumerators), names hardware and vector operands in its statements and declares the ROM's FontHead struct and typed tables",
            $"machine enums {declaredEnums}, EmuTOS enums {emutosEnums}, enumerators {enumerators}, HW_ refs {usedRegisters}, VEC_ refs {usedVectors}, FontHead/tables {structPresent}");

        bool sourceTypes = declarationsText.Contains("struct KeyTbl {", StringComparison.Ordinal) &&
                           declarationsText.Contains("struct KeyTbl _keytbl_uk @ 0x00E03F2E;", StringComparison.Ordinal) &&
                           declarationsText.Contains("u8 _keytbl_uk_norm[128] @ 0x00E03F4C;", StringComparison.Ordinal) &&
                           declarationsText.Contains("u32 bios_vecs[12] @ 0x00E01740;", StringComparison.Ordinal) &&
                           declarationsText.Contains("u16 bios_ent @ 0x00E0173E;", StringComparison.Ordinal) &&
                           declarationsText.Contains("u32 xbios_vecs[142] @ 0x00E0183C;", StringComparison.Ordinal) &&
                           declarationsText.Contains("u16 xbios_ent @ 0x00E0183A;", StringComparison.Ordinal);
        MatchCollection slotMatches = Regex.Matches(statementsText, @"(?:out |inout )?(?:u8|u16|u32|s8|s16|s32) ([A-Za-z_]\w*) @ (?:sp|a6) \+ (?:0x[0-9A-F]+|\d+);");
        int namedSlots = slotMatches.Count(match => !match.Groups[1].Value.StartsWith("arg_", StringComparison.Ordinal));
        int argSlots = slotMatches.Count(match => match.Groups[1].Value.StartsWith("arg_", StringComparison.Ordinal));
        bool sourceNames = statementsText.Contains("void _mfpint(inout u16 num @ sp + 4)", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 vector @ sp + 6;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 amount @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("void _aestrap()", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 cx @ a6 + 8;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pcrys_blk @ a6 + 10;", StringComparison.Ordinal) &&
                           statementsText.Contains("d2 = num;", StringComparison.Ordinal) &&
                           Regex.Matches(statementsText, @"\bCOOKIE_[A-Z0-9_]+\b").Count >= 15 &&
                           statementsText.Contains("MEMVALID_MAGIC", StringComparison.Ordinal) &&
                           statementsText.Contains("TRAP2_AES_OPCODE", StringComparison.Ordinal) &&
                           statementsText.Contains("VDO_STE", StringComparison.Ordinal) &&
                           statementsText.Contains("MCH_STE", StringComparison.Ordinal) &&
                           namedSlots == 1788 && argSlots == 115 && namedSlots + argSlots == 1903;
        Check(sourceTypes && sourceNames,
            "the shipped EmuTOS project uses the source-derived names: bios/xbios vector tables and counts, the UK KeyTbl and its six tables, 1 788 source-named body stack slots (115 arg_XX left), _aestrap, and the cookie/magic/TRAP #2 enum names in statements",
            $"types {sourceTypes}, names {sourceNames}, named stack slots {namedSlots}, arg_ slots {argSlots}");

        int subHeads = Regex.Matches(statementsText, @"^(?:void |u8 |u16 |u32 |s8 |s16 |s32 )?sub_[0-9A-F]{8}\([^)]*\)[^\n]*@ 0x[0-9A-F]{8} \{", RegexOptions.Multiline).Count;
        int runHeads = Regex.Matches(statementsText, @"^(?:void |u8 |u16 |u32 |s8 |s16 |s32 )?run_[0-9A-F]{8}\([^)]*\)[^\n]*@ 0x[0-9A-F]{8} \{", RegexOptions.Multiline).Count;
        int mchRefs = Regex.Matches(statementsText, @"\b(?:MCH|VDO)_[A-Z]+\b").Count;
        int outInout = Regex.Matches(statementsText, @"\b(?:out|inout) (?:u8|u16|u32|s8|s16|s32) \w+ @ (?:sp|a6) \+").Count;
        bool residue = subHeads == 0 && runHeads == 2 && mchRefs >= 20 && outInout == 140 &&
                       statementsText.Contains("u16 _just_draw()", StringComparison.Ordinal) &&
                       statementsText.Contains("void _menu_select()", StringComparison.Ordinal) &&
                       statementsText.Contains("u32 _execute()", StringComparison.Ordinal) &&
                       statementsText.Contains("u32 _disk_rw(inout u16 unit @ sp + 4, inout u16 rw @ sp + 6, inout u16 count @ sp + 12)", StringComparison.Ordinal) &&
                       EmutosSourceNames.TryFunctionName(0x00E259BA, out string justDraw) && justDraw == "_just_draw" &&
                       EmutosSourceNames.TryFunctionName(0x00E05952, out string flopCmd) && flopCmd == "_flopcmd" &&
                       EmutosSourceNames.TryParameter(0x00E259BA, 4, 4, out string treeName) && treeName == "tree" &&
                       EmutosSourceNames.Parameters.Length >= 1978;
        Check(residue,
            "the #618 pass: 25 static C functions carry their source names (no sub_ names left after #690's fourth sitting, 2 run_ shared tails), _disk_rw names unit/rw/count with the tail-call stores raw, 20 MCH_/VDO_ references, 140 out/inout parameters (#729), 1 978 parameter rows",
            $"sub {subHeads}, run {runHeads}, MCH/VDO refs {mchRefs}, out/inout {outInout}, rows {EmutosSourceNames.Parameters.Length}");

        string sourceXbios = File.Exists("roms/emutos-1.4/src/bios/xbios.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/xbios.c") : string.Empty;
        string sourceStringH = File.Exists("roms/emutos-1.4/src/include/string.h") ? File.ReadAllText("roms/emutos-1.4/src/include/string.h") : string.Empty;
        string flopio = string.Empty;
        string strcpyCopy = string.Empty;
        bool matcher = subHeads == 0 && runHeads == 2 &&
                       statementsText.Contains("u32 _flopio()", StringComparison.Ordinal) &&
                       statementsText.Contains("u32 _strcpy() @ 0x00E0F4A6", StringComparison.Ordinal) &&
                       statementsText.Contains("void _conout()", StringComparison.Ordinal) &&
                       EmutosSourceNames.TryFunctionName(0x00E05C44, out flopio) && flopio == "_flopio" &&
                       EmutosSourceNames.TryFunctionName(0x00E27368, out strcpyCopy) && strcpyCopy == "_strcpy" &&
                       EmutosSourceNames.TryFunctionName(0x00E0EACE, out string conout) && conout == "_conout" &&
                       EmutosSourceNames.TryFunctionName(0x00E04200, out string okId) && okId == "_OK_id" &&
                       EmutosSourceNames.TryParameter(0x00E05C44, 4, 4, out string userbuf) && userbuf == "userbuf" &&
                       EmutosSourceNames.TryParameter(0x00E27368, 4, 4, out string destName) && destName == "dest" &&
                       EmutosSourceNames.TryParameter(0x00E0EACE, 4, 2, out string conH) && conH == "h" &&
                       sourceXbios.Contains("static LONG iorec(WORD devno)", StringComparison.Ordinal) &&
                       sourceStringH.Contains("static __inline__ char *strcpy", StringComparison.Ordinal) &&
                       (File.Exists("roms/emutos-1.4/src/bios/floppy.c") && File.ReadAllText("roms/emutos-1.4/src/bios/floppy.c").Contains("flopio(UBYTE *userbuf, WORD rw, WORD dev", StringComparison.Ordinal));
        Check(matcher,
            "the #623 pass: 79 more sub_ heads take their source names (62 tree-unique static C functions, 3 resolved through a matched caller's callees, 14 static-inline strcpy copies), leaving no sub_ names after #690's fourth sitting (2 run_ shared tails); the source tree still carries flopio/iorec/strcpy",
            $"sub {subHeads}, run {runHeads}, rows {EmutosSourceNames.Parameters.Length}, flopio {flopio}, strcpy {strcpyCopy}");

        string clockSource = File.Exists("roms/emutos-1.4/src/bios/clock.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/clock.c") : string.Empty;
        string floppySource = File.Exists("roms/emutos-1.4/src/bios/floppy.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/floppy.c") : string.Empty;
        string int2bcd = string.Empty;
        string fdcWrite = string.Empty;
        string getKey = string.Empty;
        string decodeError = string.Empty;
        string getFdcReg = string.Empty;
        string acsiDev = string.Empty;
        string bcdA = string.Empty;
        bool residue690 = subHeads == 0 && runHeads == 2 &&
                          statementsText.Contains("u8 _int2bcd()", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 _bcd2int(in u8 a @ sp + 4)", StringComparison.Ordinal) &&
                          statementsText.Contains("void _monstersetdt() uses(_extract_time, _int2bcd)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _convert_drive_and_side() uses(_convert_drive_and_side_cont)", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 _decode_error() uses(_get_fdc_reg)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _dummy_seek() uses(_flopcmd, _get_fdc_reg, _set_fdc_reg)", StringComparison.Ordinal) &&
                          statementsText.Contains("void _nop() @ 0x00E0BC58", StringComparison.Ordinal) &&
                          statementsText.Contains("void _invert_cell(inout u16 x @ sp + 4) uses(_cell_addr, _neg_cell)", StringComparison.Ordinal) &&
                          statementsText.Contains("u8 _fdc_start_dma_write() @ 0x00E05916", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _ata_identify() uses(_ide_device_type, _ide_read)", StringComparison.Ordinal) &&
                          statementsText.Contains("u8 _ata_request_sense() uses(_ata_request_sense_cont, _bzero_nobuiltin)", StringComparison.Ordinal) &&
                          statementsText.Contains("void _select_drive(inout u32 treeaddr @ sp + 4, inout u16 drive @ sp + 8, inout u16 redraw @ sp + 10)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _get_key() uses(_bios_conis)", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 _path_changed() uses(_strncmp, d_00E2A75C)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _build_vwk_chain() @ 0x00E16D8C", StringComparison.Ordinal) &&
                          statementsText.Contains("void _gr_setup() uses(_gsx_attr, _gsx_sclip)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _menu_fixup() uses(_ob_add)", StringComparison.Ordinal) &&
                          statementsText.Contains("void _fl_free() uses(_dos_free)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _build_selected_path() uses(_add_fname, _strcpy_10)", StringComparison.Ordinal) &&
                          EmutosSourceNames.TryFunctionName(0x00E02CF0, out int2bcd) && int2bcd == "_int2bcd" &&
                          EmutosSourceNames.TryFunctionName(0x00E05916, out fdcWrite) && fdcWrite == "_fdc_start_dma_write" &&
                          EmutosSourceNames.TryFunctionName(0x00E34FF2, out getKey) && getKey == "_get_key" &&
                          EmutosSourceNames.TryFunctionName(0x00E05BFE, out decodeError) && decodeError == "_decode_error" &&
                          EmutosSourceNames.TryFunctionName(0x00E059FA, out getFdcReg) && getFdcReg == "_get_fdc_reg" &&
                          EmutosSourceNames.TryParameter(0x00E01D86, 4, 2, out acsiDev) && acsiDev == "dev" &&
                          EmutosSourceNames.TryParameter(0x00E02D1C, 4, 1, out bcdA) && bcdA == "a" &&
                          EmutosSourceNames.Parameters.Length >= 1978 &&
                          clockSource.Contains("static UBYTE int2bcd(UWORD a)", StringComparison.Ordinal) &&
                          floppySource.Contains("static WORD decode_error(WORD writeflag)", StringComparison.Ordinal);
        Check(residue690,
            "the #690 pass: 29 more sub_ heads take their source names (the deeper matcher: complete bodies, macro-expanded calls and data, OS-call sugars, constants and instruction shape; the compiler's constant-propagation clones of get_fdc_reg/fdc_start_dma_read included), leaving no sub_ names after #690's fourth sitting (2 run_ shared tails); 1 978 parameter rows",
            $"sub {subHeads}, run {runHeads}, rows {EmutosSourceNames.Parameters.Length}, int2bcd {int2bcd}, decode_error {decodeError}");

        string startupSource = File.Exists("roms/emutos-1.4/src/bios/startup.S") ? File.ReadAllText("roms/emutos-1.4/src/bios/startup.S") : string.Empty;
        string vectorsSource = File.Exists("roms/emutos-1.4/src/bios/vectors.S") ? File.ReadAllText("roms/emutos-1.4/src/bios/vectors.S") : string.Empty;
        string gemwmlibSource = File.Exists("roms/emutos-1.4/src/aes/gemwmlib.c") ? File.ReadAllText("roms/emutos-1.4/src/aes/gemwmlib.c") : string.Empty;
        string ideSource = File.Exists("roms/emutos-1.4/src/bios/ide.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/ide.c") : string.Empty;
        string vbrOk = string.Empty;
        string failNatfeat = string.Empty;
        string appRevit = string.Empty;
        string getCiconblkptr = string.Empty;
        string ideIfnum = string.Empty;
        bool residue690b = subHeads == 0 && runHeads == 2 &&
                           statementsText.Contains("void _vbr_ok() @ 0x00E00074", StringComparison.Ordinal) &&
                           statementsText.Contains("void _call_err() @ 0x00E1EC32", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _w_getxptr() uses(_w_getxptr_cont)", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _ide_read(in u8 cmd @ sp + 4)", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _get_ciconblkptr() @ 0x00E26A26", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _app_revit() @ 0x00E2E45A", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _detect_cpu() @ 0x00E00364", StringComparison.Ordinal) &&
                           statementsText.Contains("void _pair_start(inout u32 left @ sp + 4)", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _gem_if() uses(_gem_if0)", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pf @ a6 + 8;", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _Isin() uses(d_00E18980)", StringComparison.Ordinal) &&
                           statementsText.Contains("u8 _act_siz() @ 0x00E1BDD6", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _scaleup() @ 0x00E1CF04", StringComparison.Ordinal) &&
                           statementsText.Contains("void _gsx_setmb() uses(_gsx_0code)", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _namlen() @ 0x00E0F458", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 _contains_wildcard_characters() @ 0x00E0F484", StringComparison.Ordinal) &&
                           EmutosSourceNames.TryFunctionName(0x00E00074, out vbrOk) && vbrOk == "_vbr_ok" &&
                           EmutosSourceNames.TryFunctionName(0x00E0A53E, out failNatfeat) && failNatfeat == "_fail_natfeat" &&
                           EmutosSourceNames.TryFunctionName(0x00E2E45A, out appRevit) && appRevit == "_app_revit" &&
                           EmutosSourceNames.TryFunctionName(0x00E26A26, out getCiconblkptr) && getCiconblkptr == "_get_ciconblkptr" &&
                           EmutosSourceNames.TryFunctionName(0x00E345BA, out string installIcon) && installIcon == "_install_window_icon" &&
                           EmutosSourceNames.TryParameter(0x00E06FCA, 6, 2, out ideIfnum) && ideIfnum == "ifnum" &&
                           EmutosSourceNames.Parameters.Length >= 1978 &&
                           startupSource.Contains("vbr_ok:", StringComparison.Ordinal) &&
                           startupSource.Contains("not_falcon:", StringComparison.Ordinal) &&
                           vectorsSource.Contains("movep_check_prot:", StringComparison.Ordinal) &&
                           gemwmlibSource.Contains("static void w_setup(AESPD *ppd, WORD w_handle, WORD kind)", StringComparison.Ordinal) &&
                           ideSource.Contains("static UWORD ide_device_type(WORD dev)", StringComparison.Ordinal);
        Check(residue690b,
            "the #690 residue pass, third sitting: 61 more heads named — 26 assembly .S local labels matched by source order between the globals and the instruction shape (startup, memory, processor, vectors, natfeat, rwa, vdi_asm, vdi_blit, vdi_tblit, gemdosif) and 35 static C functions read body by body (the gemwmlib 7, ide 8, initinfo 4, fsdir 2, gemrslib/desktop/bdosmain/gembind twins, dmasound, deskapp, deskins, gemshlib, vdi_gdp/vdi_text/vdi_textblit, gemgsxif) — leaving no sub_ names after #690's fourth sitting (2 run_ shared tails); 1 978 parameter rows",
            $"sub {subHeads}, run {runHeads}, rows {EmutosSourceNames.Parameters.Length}, vbr_ok {vbrOk}, fail_natfeat {failNatfeat}, app_revit {appRevit}, get_ciconblkptr {getCiconblkptr}, ide ifnum {ideIfnum}");

        // #714: the T rows that sit on data stop seeding code (the string literal, the NatFeat
        // name table, the icon text word, the GEM_MUPB record, the image's zero tail)
        string initinfoSource = File.Exists("roms/emutos-1.4/src/bios/initinfo.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/initinfo.c") : string.Empty;
        string natfeatsSource = File.Exists("roms/emutos-1.4/src/bios/natfeats.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/natfeats.c") : string.Empty;
        string endromSource = File.Exists("roms/emutos-1.4/src/bios/endrom.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/endrom.c") : string.Empty;
        string biosdefsSource = File.Exists("roms/emutos-1.4/src/include/biosdefs.h") ? File.ReadAllText("roms/emutos-1.4/src/include/biosdefs.h") : string.Empty;
        string[] seededHeads = ["sub_00E08C98(", "sub_00E0A580(", "sub_00E3AC28(", "sub_00E3E540(", "@ 0x00E3EC2C {", "@ 0x00E3EC38 {"];
        bool residue714 = subHeads == 0 && runHeads == 2 &&
                          seededHeads.All(token => !statementsText.Contains(token, StringComparison.Ordinal)) &&
                          statementsText.Contains("pea(pc + 0x00E08C98)", StringComparison.Ordinal) &&
                          statementsText.Contains("pea(pc + d_00E0A580)", StringComparison.Ordinal) &&
                          statementsText.Contains("pea(pc + 0x00E3E540)", StringComparison.Ordinal) &&
                          declarationsText.Contains("u8 d_00E3E53E[78] @ 0x00E3E53E;", StringComparison.Ordinal) &&
                          declarationsText.Contains("struct GemMupb {", StringComparison.Ordinal) &&
                          declarationsText.Contains("struct GemMupb _ui_mupb @ 0x00E3EC2C;", StringComparison.Ordinal) &&
                          declarationsText.Contains("u8 __data[5064] @ 0x00E3EC38;", StringComparison.Ordinal) &&
                          declarationsText.Contains("u8 d_00E0A580[56] @ 0x00E0A580;", StringComparison.Ordinal) &&
                          initinfoSource.Contains("cprintf(\" \")", StringComparison.Ordinal) &&
                          natfeatsSource.Contains("NFID(\"NF_NAME\")", StringComparison.Ordinal) &&
                          endromSource.Contains("const GEM_MUPB ui_mupb", StringComparison.Ordinal) &&
                          biosdefsSource.Contains("GEM_MUPB_MAGIC 0x87654321", StringComparison.Ordinal);
        Check(residue714,
            "the #714/#690 seed filter: the T rows on data seed no function (the string literal at 0x00E08C98, the NatFeat name table at 0x00E0A580, the empty icon text word at 0x00E3AC28, the cli/cmdparse.c message literals at 0x00E3E540 behind the cmdparse.o marker, the GEM_MUPB record at 0x00E3EC2C as struct GemMupb _ui_mupb, the zero tail at 0x00E3EC38 as u8 __data[5064]); leaving no sub_ names + 2 run_ shared tails",
            $"sub {subHeads}, run {runHeads}, gem_mupb {declarationsText.Contains("struct GemMupb _ui_mupb @ 0x00E3EC2C;", StringComparison.Ordinal)}, heads at the six addresses {seededHeads.Count(token => statementsText.Contains(token, StringComparison.Ordinal))}");

        // #690 fourth sitting: the last 55 C-object heads take their source names and the
        // cmdparse.o T marker on cli/cmdparse.c's message literals stops seeding code
        string gemobjopSource = File.Exists("roms/emutos-1.4/src/aes/gemobjop.c") ? File.ReadAllText("roms/emutos-1.4/src/aes/gemobjop.c") : string.Empty;
        string fsInputSource = File.Exists("roms/emutos-1.4/src/aes/gemfslib.c") ? File.ReadAllText("roms/emutos-1.4/src/aes/gemfslib.c") : string.Empty;
        string geminputSource = File.Exists("roms/emutos-1.4/src/aes/geminput.c") ? File.ReadAllText("roms/emutos-1.4/src/aes/geminput.c") : string.Empty;
        string miscutilSource = File.Exists("roms/emutos-1.4/src/util/miscutil.c") ? File.ReadAllText("roms/emutos-1.4/src/util/miscutil.c") : string.Empty;
        string cmdparseSource = File.Exists("roms/emutos-1.4/src/cli/cmdparse.c") ? File.ReadAllText("roms/emutos-1.4/src/cli/cmdparse.c") : string.Empty;
        string gemdosHeader = File.Exists("roms/emutos-1.4/src/include/gemdos.h") ? File.ReadAllText("roms/emutos-1.4/src/include/gemdos.h") : string.Empty;
        string validPartition = string.Empty, dosSdtaName = string.Empty, conws2 = string.Empty, isFolder = string.Empty;
        bool residue690c = subHeads == 0 && runHeads == 2 &&
                           statementsText.Contains("u32 _ata_identify() uses(_ide_device_type, _ide_read)", StringComparison.Ordinal) &&
                           statementsText.Contains("u8 _ata_request_sense() uses(_ata_request_sense_cont, _bzero_nobuiltin)", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _VALID_PARTITION() @ 0x00E040D0", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _find_pos() @ 0x00E25088", StringComparison.Ordinal) &&
                           statementsText.Contains("void _sh_draw() uses(", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 _do_viewmenu() uses(_do_viewmenu_cont) @ 0x00E2B3E2", StringComparison.Ordinal) &&
                           statementsText.Contains("u8 _bios_conws() @ 0x00E1745C", StringComparison.Ordinal) &&
                           statementsText.Contains("u8 _bios_conws_2() @ 0x00E34F7C", StringComparison.Ordinal) &&
                           statementsText.Contains("void _dos_sdta() uses(_trap1) @ 0x00E2FC30", StringComparison.Ordinal) &&
                           statementsText.Contains("void _handle_atapi_device() uses(_handle_atapi_device_cont, _ide_select_device, _set_cylinder)", StringComparison.Ordinal) &&
                           declarationsText.Contains("u8 d_00E3E53E[78] @ 0x00E3E53E;", StringComparison.Ordinal) &&
                           !statementsText.Contains("sub_00E3E540(", StringComparison.Ordinal) &&
                           EmutosSourceNames.TryFunctionName(0x00E040D0, out validPartition) && validPartition == "_VALID_PARTITION" &&
                           EmutosSourceNames.TryFunctionName(0x00E2FC30, out dosSdtaName) && dosSdtaName == "_dos_sdta" &&
                           EmutosSourceNames.TryFunctionName(0x00E34F7C, out conws2) && conws2 == "_bios_conws" &&
                           EmutosSourceNames.TryParameter(0x00E2FC48, 8, 2, out isFolder) && isFolder == "is_folder" &&
                           EmutosSourceNames.Parameters.Length >= 1978 &&
                           cmdparseSource.Contains("more than one redirection", StringComparison.Ordinal) &&
                           gemdosHeader.Contains("static __inline__ void dos_sdta(void *ldta)", StringComparison.Ordinal);
        Check(residue690c,
            "the #690 residue pass, fourth sitting: the last 55 C-object heads take their source names (clock, ide 5, ikbd 2, screen, serport 3, console 2, fsdir 2, fsio, kpgmld, osmem, doprintf, string, vdi_col, vdi_esc, vdi_fill 2, vdi_input, vdi_mouse 2, vdi_raster, gemfslib, gemgsxif, geminit, gemobed, gemshlib, deskmain, deskact, deskapp, deskdir 6, deskins 2, desksupp 5, cli 3; the include/gemdos.h dos_sdta copy and the constant-propagation clones find_pos/set_mouse_form included) and the cmdparse.o T marker on the cli/cmdparse.c message literals stops seeding code (a string-literal site added to DataOnlyAddresses); no sub_ head remains, 2 run_ shared tails, 1 978 parameter rows",
            $"sub {subHeads}, run {runHeads}, rows {EmutosSourceNames.Parameters.Length}, ata_identify {statementsText.Contains("u32 _ata_identify()", StringComparison.Ordinal)}, dos_sdta {dosSdtaName}, conws2 {conws2}, cmdparse seed {statementsText.Contains("sub_00E3E540(", StringComparison.Ordinal)}");

        string contTrack = string.Empty, contBuflen = string.Empty, contCount = string.Empty;
        string contPisel = string.Empty, contPth = string.Empty, ctrlPt = string.Empty, allFilesTarget = string.Empty;
        bool residue690d = namedSlots == 1788 && argSlots == 115 &&
                           statementsText.Contains("u16 buflen @ sp + 10;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 buffer @ sp + 12;", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 track @ sp + 76;", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 side @ sp + 78;", StringComparison.Ordinal) &&
                           statementsText.Contains("inout u16 count @ sp + 82", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pth @ sp + 38;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pisel @ sp + 260;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pbutton @ sp + 264;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 pt @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 target @ sp + 4;", StringComparison.Ordinal) &&
                           EmutosSourceNames.TryParameter(0x00E065CA, 76, 2, out contTrack) && contTrack == "track" &&
                           EmutosSourceNames.TryParameter(0x00E06D58, 10, 2, out contBuflen) && contBuflen == "buflen" &&
                           EmutosSourceNames.TryParameter(0x00E07B8E, 82, 2, out contCount) && contCount == "count" &&
                           EmutosSourceNames.TryParameter(0x00E215DE, 260, 4, out contPisel) && contPisel == "pisel" &&
                           EmutosSourceNames.TryParameter(0x00E25732, 38, 4, out contPth) && contPth == "pth" &&
                           EmutosSourceNames.TryParameter(0x00E242F0, 4, 4, out ctrlPt) && ctrlPt == "pt" &&
                           EmutosSourceNames.TryParameter(0x00E13F62, 4, 4, out allFilesTarget) && allFilesTarget == "target" &&
                           EmutosSourceNames.Parameters.Length == 1996 &&
                           floppySource.Contains("LONG flopfmt(UBYTE *buf, WORD *skew, WORD dev, WORD spt,", StringComparison.Ordinal) &&
                           ideSource.Contains("static LONG ata_request_sense(WORD dev, WORD buflen, UBYTE *buffer)", StringComparison.Ordinal) &&
                           ideSource.Contains("LONG ide_rw(WORD rw,ULONG sector,UWORD count,UBYTE *buf,WORD dev,BOOL need_byteswap)", StringComparison.Ordinal) &&
                           gemobjopSource.Contains("char ob_sst(OBJECT *tree, WORD obj, LONG *pspec, WORD *pstate, WORD *ptype,", StringComparison.Ordinal) &&
                           fsInputSource.Contains("WORD fs_input(char *pipath, char *pisel, WORD *pbutton, char *pilabel)", StringComparison.Ordinal) &&
                           geminputSource.Contains("void set_ctrl(GRECT *pt)", StringComparison.Ordinal) &&
                           geminputSource.Contains("void get_ctrl(GRECT *pt)", StringComparison.Ordinal) &&
                           miscutilSource.Contains("void set_all_files(char *target)", StringComparison.Ordinal);
        Check(residue690d,
            "the #690 residue pass, fifth sitting: 8 continuation slots take the owner's source parameter name (the continuation is entered by a branch at a fixed stack delta; _ata_request_sense_cont buflen/buffer, _flopfmt_cont track/side, _ide_rw_cont count, _fs_input_cont pisel/pbutton, _ob_sst_cont pth) and 3 T rows read their signature from the object's own .c definition where the line info pointed at an inlined header (set_ctrl/get_ctrl pt, set_all_files target): 1 788 named body stack slots (115 arg_XX left after the sixth sitting), 1 996 parameter rows (1 981 C signature rows + 8 continuation rows + 7 assembly-prototype and clone rows)",
            $"named {namedSlots}, arg {argSlots}, rows {EmutosSourceNames.Parameters.Length}, track {contTrack}, buflen {contBuflen}, count {contCount}, pisel {contPisel}, pth {contPth}, pt {ctrlPt}, target {allFilesTarget}");

        string pnewObj = string.Empty;
        bool residue724 = namedSlots == 1788 && argSlots == 115 && outInout == 140 &&
                          Regex.Matches(statementsText, @"\(sp \+ 0x[0-9A-F]+\)").Count == 557 &&
                          statementsText.Contains("u32 pnew_obj @ sp + 14;", StringComparison.Ordinal) &&
                          !statementsText.Contains("arg_16 @ sp + 22", StringComparison.Ordinal) &&
                          EmutosSourceNames.TryParameter(0x00E2070E, 14, 4, out pnewObj) && pnewObj == "pnew_obj" &&
                          statementsText.Contains("u16 _disk_inquire(inout u16 unit @ sp + 4, inout u32 blocksize @ sp + 6, inout u32 deviceflags @ sp + 10, inout u32 productname @ sp + 14, inout u16 stringlen @ sp + 18)", StringComparison.Ordinal) &&
                          !statementsText.Contains("arg_14 @ sp + 20", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 _linea_blit(inout u32 info @ sp + 4)", StringComparison.Ordinal) &&
                          statementsText.Contains("void _gsx_graphic(inout u16 tographic @ sp + 4)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 _abutton(inout u32 e @ sp + 4, inout u32 p @ sp + 8) uses(", StringComparison.Ordinal);
        Check(residue724,
            "the #724 stack-delta pass: the emitter carries the stack-pointer offset along each run's own edges (branch target and fall-through) and the compiler lowers a declared slot by the same table: _fm_keybd's pnew_obj @ sp + 14 (was arg_16 @ sp + 22), _disk_inquire's five inout parameters at 4/6/10/14/18 (was out arg_14..arg_22 at 20..34), _linea_blit's info and _gsx_graphic's tographic as inout at sp + 4, _abutton's two parameters without the duplicate out pair; counts re-taken after #729 and #690's sixth sitting: 1 903 body slots = 1 788 named + 115 arg_XX, 140 out/inout head parameters, 557 raw (sp + 0x..) accesses; the blocks entered from another run are #729's row",
            $"named {namedSlots}, arg {argSlots}, out/inout {outInout}, raw {Regex.Matches(statementsText, @"\(sp \+ 0x[0-9A-F]+\)").Count}, pnew_obj {pnewObj}");

        bool residue729 = namedSlots == 1788 && argSlots == 115 && outInout == 140 &&
                          Regex.Matches(statementsText, @"\(sp \+ 0x[0-9A-F]+\)").Count == 557 &&
                          statementsText.Contains("u16 count @ sp + 10;", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 need_byteswap @ sp + 18;", StringComparison.Ordinal) &&
                          statementsText.Contains("d3 = count;  // 0x00E079A2  move.w 82(sp),d3", StringComparison.Ordinal) &&
                          statementsText.Contains("push(need_byteswap);  // 0x00E079EE  move.w 90(sp),-(sp)", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 ptscount @ sp + 4;", StringComparison.Ordinal) &&
                          statementsText.Contains("reg_d3 = ptscount;  // 0x00E21964  move.w 32(sp),d3", StringComparison.Ordinal) &&
                          statementsText.Contains("u16 dev @ sp + 4;", StringComparison.Ordinal) &&
                          statementsText.Contains("d2 = dev;  // 0x00E071B6  move.w 12(sp),d2", StringComparison.Ordinal) &&
                          statementsText.Contains("void _ide_rw_cont(inout u16 arg_32 @ sp + 50, inout u32 arg_3e @ sp + 62, out u16 arg_42 @ sp + 66, inout u16 count @ sp + 82)", StringComparison.Ordinal) &&
                          statementsText.Contains("arg_32 = a4;  // 0x00E07BF0  move.w a4,50(sp)", StringComparison.Ordinal) &&
                          statementsText.Contains("arg_3e = a0;  // 0x00E07BE8  move.l a0,62(sp)", StringComparison.Ordinal) &&
                          statementsText.Contains("arg_42 = reg_d4;  // 0x00E07BEC  move.w d4,66(sp)", StringComparison.Ordinal) &&
                          statementsText.Contains("u32 arg_08 @ sp + 8;", StringComparison.Ordinal);
        Check(residue729,
            "the #729 cross-run stack-delta pass: the offset is carried across a run's boundary (a shared tail's interior block and a continuation's base), so the blocks entered from another run name their slots: _ide_rw's count @ sp + 10 and need_byteswap @ sp + 18 (was raw 82(sp)/90(sp) at 0x00E079A2 and 0x00E079EE), _gsx_xline's ptscount @ sp + 4 (was arg_04; the long access at the same slot stays raw), _ata_identify's dev @ sp + 4, _termuser's arg_08 @ sp + 8, and _ide_rw_cont's three positional head parameters arg_32/arg_3e/arg_42; counts re-taken after #690's sixth sitting: 1 788 named body stack slots (115 arg_XX), 140 out/inout head parameters, 557 raw (sp + 0x..) accesses",
            $"named {namedSlots}, arg {argSlots}, out/inout {outInout}, raw {Regex.Matches(statementsText, @"\(sp \+ 0x[0-9A-F]+\)").Count}, count {statementsText.Contains("u16 count @ sp + 10;", StringComparison.Ordinal)}, ptscount {statementsText.Contains("u16 ptscount @ sp + 4;", StringComparison.Ordinal)}");

        string loopcount = string.Empty, blitSrc = string.Empty, codevalue = string.Empty, findPos = string.Empty;
        bool residue690e = namedSlots == 1788 && argSlots == 115 &&
                           statementsText.Contains("u32 loopcount @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 p @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 codevalue @ sp + 8;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 vars @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 src @ sp + 8;", StringComparison.Ordinal) &&
                           statementsText.Contains("u32 dst @ sp + 12;", StringComparison.Ordinal) &&
                           statementsText.Contains("u16 pos @ sp + 4;", StringComparison.Ordinal) &&
                           statementsText.Contains("reg_d0 = pos;  // 0x00E2508C  move.w 12(sp),d0", StringComparison.Ordinal) &&
                           EmutosSourceNames.TryParameter(0x00E0CD80, 4, 4, out loopcount) && loopcount == "loopcount" &&
                           EmutosSourceNames.TryParameter(0x00E1E234, 8, 4, out blitSrc) && blitSrc == "src" &&
                           EmutosSourceNames.TryParameter(0x00E1E9E4, 8, 4, out codevalue) && codevalue == "codevalue" &&
                           EmutosSourceNames.TryParameter(0x00E25088, 4, 2, out findPos) && findPos == "pos" &&
                           EmutosSourceNames.Parameters.Length == 1996;
        Check(residue690e,
            "the #690 residue pass, sixth sitting: the positional slots the Parameters table could not reach take their source names — an assembly (.S) entry whose C prototype names its parameters (_run_calibration's loopcount, _psetup's p and codevalue, _normal_blit's vars/src/dst, each verified against the .S body's own sp offsets) and the constant-propagation clone _find_pos, whose folded str leaves pos alone at entry offset 4; 1 788 named body stack slots (115 arg_XX left), 1 996 parameter rows",
            $"named {namedSlots}, arg {argSlots}, rows {EmutosSourceNames.Parameters.Length}, loopcount {loopcount}, src {blitSrc}, codevalue {codevalue}, pos {findPos}");

        bool notation = statementsText.Contains("void _set_dma_addr(in u32 addr @ sp + 4)", StringComparison.Ordinal) &&
                        statementsText.Contains("u8 addr_b1 @ sp + 5;", StringComparison.Ordinal) &&
                        statementsText.Contains("u8 addr_b2 @ sp + 6;", StringComparison.Ordinal) &&
                        statementsText.Contains("u8 addr_b3 @ sp + 7;", StringComparison.Ordinal) &&
                        statementsText.Contains("u16 x @ sp + 4;", StringComparison.Ordinal) &&
                        statementsText.Contains("u16 c @ sp + 6;", StringComparison.Ordinal) &&
                        statementsText.Contains("inout u16 x @ sp + 4", StringComparison.Ordinal) &&
                        !declarationsText.Contains("u8 n; u8 z; u8 v; u8 c; u8 x;", StringComparison.Ordinal);
        Check(notation,
            "the #624 notation: _set_dma_addr declares its parameter in the head and its three bytes addr_b1..b3, the flag-named slots take their source names (x, c), and the flag letters are no longer declared as machine variables",
            $"set_dma_addr parameter {statementsText.Contains("void _set_dma_addr(in u32 addr @ sp + 4)", StringComparison.Ordinal)}, flag declarations absent {!declarationsText.Contains("u8 n; u8 z; u8 v; u8 c; u8 x;", StringComparison.Ordinal)}");

        int contHeads = Regex.Matches(statementsText, @"^(?:void |u8 |u16 |u32 |s8 |s16 |s32 )?\w+_cont(?:_\d+)?\([^)]*\)[^\n]*@ 0x[0-9A-F]{8} \{", RegexOptions.Multiline).Count;
        bool continuations = contHeads == 142 &&
                             statementsText.Contains("void _main() uses(_main_cont)", StringComparison.Ordinal) &&
                             statementsText.Contains("u32 _main_cont() @ 0x00E0004E", StringComparison.Ordinal) &&
                             statementsText.Contains("u8 run_00E0BEFE()", StringComparison.Ordinal) &&
                             statementsText.Contains("void run_00E1B476()", StringComparison.Ordinal) &&
                             statementsText.Contains("u16 argc @ sp + 4;", StringComparison.Ordinal) &&
                             statementsText.Contains("u32 argv @ sp + 6;", StringComparison.Ordinal);
        Check(continuations,
            "the #622 pass: 142 run_ heads carry their owner's name (<owner>_cont, a second continuation <owner>_cont_2), leaving 2 run_ heads (shared tails reached from more than one function); _lookup_builtin's function-pointer signature names argc/argv",
            $"continuations {contHeads}, run {runHeads}");

        string tosvarsPath = Path.Combine("roms", "emutos-1.4", "src", "tosvars.ld");
        string tosvarsText = File.Exists(tosvarsPath) ? File.ReadAllText(tosvarsPath) : string.Empty;
        string tosvarsStripped = Regex.Replace(tosvarsText, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        var expectedSysvars = new SortedDictionary<uint, (string Name, string Symbol)>();
        foreach (Match match in Regex.Matches(tosvarsStripped, @"^[ \t]*([A-Za-z_]\w*)[ \t]*=[ \t]*(0x[0-9A-Fa-f]+)[ \t]*;", RegexOptions.Multiline))
        {
            string symbol = match.Groups[1].Value;
            uint address = uint.Parse(match.Groups[2].Value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            string name = symbol.TrimStart('_').ToUpperInvariant();
            if (!Regex.IsMatch(name, @"^[A-Z][A-Z0-9_]*$"))
            {
                continue;
            }

            if (!expectedSysvars.TryGetValue(address, out (string Name, string Symbol) previous) ||
                (symbol.StartsWith('_') && !previous.Symbol.StartsWith('_')))
            {
                expectedSysvars[address] = (name, symbol);
            }
        }

        bool sysvarTableAgrees = expectedSysvars.Count == 83 &&
                                 EmutosSourceNames.Sysvars.Length == 82 &&
                                 EmutosSourceNames.Sysvars.All(row =>
                                     expectedSysvars.TryGetValue(row.Address, out (string Name, string Symbol) expected) &&
                                     expected.Name == row.Name);
        var vocabularyNames = new HashSet<string>(entries.Select(entry => entry.Name), StringComparer.Ordinal);
        int sysvarCollisions = EmutosSourceNames.Sysvars.Count(row => vocabularyNames.Contains(row.Name));
        bool trySysvar = EmutosSourceNames.TrySysvar(0x00000426, out string resvalidName) && resvalidName == "RESVALID" &&
                         EmutosSourceNames.TrySysvar(0x0000042A, out string resvectorName) && resvectorName == "RESVECTOR" &&
                         !EmutosSourceNames.TrySysvar(0x00000400, out _) &&
                         !EmutosSourceNames.TrySysvar(0x00000421, out _);
        Check(tosvarsStripped.Length > 0 && sysvarTableAgrees && sysvarCollisions == 0 && trySysvar,
            "the TOS low-memory sysvars are tosvars.ld's 83 addresses minus the ambiguous 0x400 (82 names, underscore dropped, upper-cased, collision-free with the machine vocabulary)",
            $"tosvars.ld {expectedSysvars.Count} addresses, table {EmutosSourceNames.Sysvars.Length} rows, collisions {sysvarCollisions}, lookups {trySysvar}");

        int sysvarEnum = Regex.Matches(declarationsText, @"^enum TosSysvar : u32 \{$", RegexOptions.Multiline).Count;
        int sysvarEnumerators = Regex.Matches(declarationsText, @"^  [A-Z][A-Z0-9_]+ = 0x00000[0-9A-F]{3},  // tosvars\.ld:\d+", RegexOptions.Multiline).Count;
        var sysvarNames = new HashSet<string>(EmutosSourceNames.Sysvars.Select(row => row.Name), StringComparer.Ordinal);
        string statementsCode = string.Join("\n", statementsText.Split('\n').Select(line =>
        {
            int cut = line.IndexOf("  // ", StringComparison.Ordinal);
            return cut < 0 ? line : line[..cut];
        }));
        int sysvarsUsed = Regex.Matches(statementsCode, @"\b[A-Z][A-Z0-9_]+\b")
            .Select(match => match.Value)
            .Where(sysvarNames.Contains)
            .Distinct(StringComparer.Ordinal)
            .Count();
        bool sysvarSpelling = sysvarEnum == 1 && sysvarEnumerators == 82 && sysvarsUsed >= 69 &&
                              statementsText.Contains("d0 = *(u32*)RESVECTOR;", StringComparison.Ordinal) &&
                              statementsText.Contains("sr = *(u32*)RESVALID != RESVALID_MAGIC;", StringComparison.Ordinal) &&
                              statementsText.Contains("d4 = *(u32*)abs_l(DSKBUFP);", StringComparison.Ordinal) &&
                              statementsText.Contains("pea(PROC_LIVES);", StringComparison.Ordinal) &&
                              statementsText.Contains("pea(0x0400);", StringComparison.Ordinal);
        Check(sysvarSpelling,
            "the shipped EmuTOS project declares enum TosSysvar (82 names from tosvars.ld; 0x400 stays raw) and spells the sysvar addresses by name in its statements (RESVECTOR, RESVALID, DSKBUFP, PROC_LIVES)",
            $"enum {sysvarEnum}, enumerators {sysvarEnumerators}, names used {sysvarsUsed} of {EmutosSourceNames.Sysvars.Length}");

        // The Line-A block (#636): bios/lineavars.S fixes no address — each label is attached to a .ds
        // row, a label standing alone sits at the next row's address, and the sizes accumulate from the
        // base _v_planes (0x20C6, the .sym's own B row). Read back from the file and the .sym here.
        string lineavarsPath = Path.Combine("roms", "emutos-1.4", "src", "bios", "lineavars.S");
        string lineavarsRaw = File.Exists(lineavarsPath) ? File.ReadAllText(lineavarsPath) : string.Empty;
        string symText = File.Exists("roms/emutos-1.4/etos256uk.sym") ? File.ReadAllText("roms/emutos-1.4/etos256uk.sym") : string.Empty;
        uint lineavarBase = 0;
        var symInRange = new List<(uint Address, string Symbol)>();
        foreach (Match match in Regex.Matches(symText, @"^0x([0-9A-Fa-f]+)[ \t]+B[ \t]+(\S+)", RegexOptions.Multiline))
        {
            uint symAddress = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            string symSymbol = match.Groups[2].Value;
            if (symSymbol == "_v_planes")
            {
                lineavarBase = symAddress;
            }

            if (symAddress >= 0x00001D3C && symAddress <= 0x0000213C)
            {
                symInRange.Add((symAddress, symSymbol));
            }
        }

        static int DsSize(string row)
        {
            Match size = Regex.Match(row, @"\.ds\.([bwl])\s+(\d+)");
            if (!size.Success)
            {
                return 0;
            }

            return (size.Groups[1].Value switch { "b" => 1, "w" => 2, _ => 4 }) * int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture);
        }

        string lineavarsText = Regex.Replace(lineavarsRaw, @"/\*.*?\*/", comment => new string('\n', comment.Value.Count(ch => ch == '\n')), RegexOptions.Singleline);
        lineavarsText = Regex.Replace(lineavarsText, @"//[^\n]*", string.Empty);
        var lineavarEntries = new List<(string? Label, int Size)>();
        var pendingLabels = new List<string>();
        int extendedPalette = 0;
        foreach (string rawLine in lineavarsText.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("#if", StringComparison.Ordinal))
            {
                if (extendedPalette > 0)
                {
                    extendedPalette++;
                }
                else if (line.Contains("EXTENDED_PALETTE", StringComparison.Ordinal))
                {
                    extendedPalette = 1;
                }

                continue;
            }

            if (line.StartsWith("#endif", StringComparison.Ordinal))
            {
                if (extendedPalette > 0)
                {
                    extendedPalette--;
                }

                continue;
            }

            if (extendedPalette > 0 || line.Length == 0)
            {
                continue;
            }

            Match label = Regex.Match(line, @"^([A-Za-z_]\w*):\s*(.*)$");
            if (label.Success)
            {
                string rest = label.Groups[2].Value.Trim();
                if (rest.StartsWith(".ds.", StringComparison.Ordinal))
                {
                    foreach (string pending in pendingLabels)
                    {
                        lineavarEntries.Add((pending, 0));
                    }

                    pendingLabels.Clear();
                    lineavarEntries.Add((label.Groups[1].Value, DsSize(rest)));
                }
                else
                {
                    pendingLabels.Add(label.Groups[1].Value);
                }

                continue;
            }

            if (line.StartsWith(".ds.", StringComparison.Ordinal))
            {
                int dsSize = DsSize(line);
                if (pendingLabels.Count > 0)
                {
                    lineavarEntries.Add((pendingLabels[0], dsSize));
                    for (int i = 1; i < pendingLabels.Count; i++)
                    {
                        lineavarEntries.Add((pendingLabels[i], 0));
                    }

                    pendingLabels.Clear();
                }
                else
                {
                    lineavarEntries.Add((null, dsSize));
                }
            }
        }

        var lineavarByAddress = new Dictionary<uint, List<string>>();
        int baseIndex = lineavarEntries.FindIndex(entry => entry.Label == "_v_planes");
        uint lineavarCursor = baseIndex < 0 ? 0 : lineavarBase - (uint)lineavarEntries.Take(baseIndex).Sum(entry => entry.Size);
        for (int i = 0; baseIndex >= 0 && i < lineavarEntries.Count; i++)
        {
            if (lineavarEntries[i].Label is string entryLabel)
            {
                if (!lineavarByAddress.TryGetValue(lineavarCursor, out List<string>? labelsAt))
                {
                    labelsAt = new List<string>();
                    lineavarByAddress[lineavarCursor] = labelsAt;
                }

                labelsAt.Add(entryLabel);
            }

            lineavarCursor += (uint)lineavarEntries[i].Size;
        }

        int lineavarLabels = lineavarByAddress.Values.Sum(labelsAt => labelsAt.Count);
        int lineavarLabelled = lineavarByAddress.Values.Count(labelsAt => labelsAt.Count > 0);
        int lineavarNamed = lineavarByAddress.Values.Count(labelsAt => labelsAt.Distinct(StringComparer.Ordinal).Count() == 1);
        int lineavarAmbiguous = lineavarLabelled - lineavarNamed;
        int symAddressCount = symInRange.Select(row => row.Address).Distinct().Count();
        bool lineavarSymAgrees = lineavarBase == 0x000020C6 && symInRange.Count == 116 && symAddressCount == 112 &&
                                 lineavarCursor == 0x00002140 &&
                                 symInRange.All(row => lineavarByAddress.TryGetValue(row.Address, out List<string>? labelsAt) &&
                                                       labelsAt.Contains(row.Symbol, StringComparer.Ordinal));
        var lineavarSysvarNames = new HashSet<string>(EmutosSourceNames.Sysvars.Select(row => row.Name), StringComparer.Ordinal);
        int lineavarCollisions = EmutosSourceNames.LineAVars.Count(row => vocabularyNames.Contains(row.Name) || lineavarSysvarNames.Contains(row.Name));
        bool lineavarTable = lineavarLabelled == 117 && lineavarLabels == 122 && lineavarNamed == 112 && lineavarAmbiguous == 5 &&
                             EmutosSourceNames.LineAVars.Length == 112 &&
                             EmutosSourceNames.LineAVars.All(row =>
                                 lineavarByAddress.TryGetValue(row.Address, out List<string>? labelsAt) &&
                                 labelsAt.Count == 1 && labelsAt[0].TrimStart('_').ToUpperInvariant() == row.Name);
        bool lineavarLookups = EmutosSourceNames.TryLineAVar(0x000020BA, out string vrezHz) && vrezHz == "V_REZ_HZ" &&
                               EmutosSourceNames.TryLineAVar(0x000020C2, out string vrezVt) && vrezVt == "V_REZ_VT" &&
                               EmutosSourceNames.TryLineAVar(0x0000213C, out string seedAbort) && seedAbort == "SEEDABORT" &&
                               !EmutosSourceNames.TryLineAVar(0x000020C6, out _) && !EmutosSourceNames.TryLineAVar(0x000020CA, out _) &&
                               !EmutosSourceNames.TryLineAVar(0x00001E6C, out _) && !EmutosSourceNames.TryLineAVar(0x00001D6E, out _) &&
                               !EmutosSourceNames.TryLineAVar(0x00001F7C, out _);
        Check(lineavarsText.Length > 0 && lineavarTable && lineavarSymAgrees && lineavarCollisions == 0 && lineavarLookups,
            "the Line-A block is bios/lineavars.S's labels accumulated from the base _v_planes (0x20C6): 117 labelled addresses / 122 labels, 112 names (5 ambiguous addresses, the 4 used ones refused), the .sym's 116 B symbols / 112 addresses agreeing at the accumulated address, collision-free with the machine vocabulary and the sysvars",
            $"lineavars.S {lineavarLabelled} addresses, {lineavarLabels} labels, {lineavarNamed} named, {lineavarAmbiguous} ambiguous, table {EmutosSourceNames.LineAVars.Length}, sym {symInRange.Count}/{symAddressCount} agree {lineavarSymAgrees}, collisions {lineavarCollisions}, lookups {lineavarLookups}");

        int lineavarEnum = Regex.Matches(declarationsText, @"^enum LineAVar : u32 \{$", RegexOptions.Multiline).Count;
        int lineavarEnumerators = Regex.Matches(declarationsText, @"^  [A-Z][A-Z0-9_]+ = 0x0000[0-9A-F]{4},  // bios/lineavars\.S:\d+", RegexOptions.Multiline).Count;
        var lineavarNames = new HashSet<string>(EmutosSourceNames.LineAVars.Select(row => row.Name), StringComparer.Ordinal);
        int lineavarsUsed = Regex.Matches(statementsCode, @"\b[A-Z][A-Z0-9_]+\b")
            .Select(match => match.Value)
            .Where(lineavarNames.Contains)
            .Distinct(StringComparer.Ordinal)
            .Count();
        bool lineavarSpelling = lineavarEnum == 1 && lineavarEnumerators == 112 && lineavarsUsed == 104 &&
                                statementsText.Contains("reg_d4 = *(u16*)abs_l(V_REZ_HZ);", StringComparison.Ordinal) &&
                                statementsText.Contains("a1 = *(u32*)abs_l(INTIN);", StringComparison.Ordinal) &&
                                statementsText.Contains("a0 = *(u32*)abs_l(SEEDABORT);", StringComparison.Ordinal) &&
                                statementsText.Contains("move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(V_CUR_AD));", StringComparison.Ordinal) &&
                                statementsText.Contains("d2 = *(u16*)abs_l(0x20C6);", StringComparison.Ordinal) &&
                                statementsText.Contains("a0 = *(u32*)abs_l(0x20CA);", StringComparison.Ordinal) &&
                                statementsText.Contains("d0 = *(u16*)abs_l(0x1E6C);", StringComparison.Ordinal) &&
                                statementsText.Contains("*(u16*)abs_l(0x1D6E) = reg_d0;", StringComparison.Ordinal);
        Check(lineavarSpelling,
            "the shipped EmuTOS project declares enum LineAVar (112 names from bios/lineavars.S; the 4 used ambiguous addresses stay raw) and spells the Line-A addresses by name in its statements (V_REZ_HZ, INTIN, SEEDABORT, V_CUR_AD)",
            $"enum {lineavarEnum}, enumerators {lineavarEnumerators}, names used {lineavarsUsed} of {EmutosSourceNames.LineAVars.Length}");

        string sourceMfp = File.Exists("roms/emutos-1.4/src/bios/mfp.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/mfp.c") : string.Empty;
        string sourceUmem = File.Exists("roms/emutos-1.4/src/bdos/umem.c") ? File.ReadAllText("roms/emutos-1.4/src/bdos/umem.c") : string.Empty;
        string sourceSuper = File.Exists("roms/emutos-1.4/src/aes/gemsuper.c") ? File.ReadAllText("roms/emutos-1.4/src/aes/gemsuper.c") : string.Empty;
        string sourceCookie = File.Exists("roms/emutos-1.4/src/include/cookie.h") ? File.ReadAllText("roms/emutos-1.4/src/include/cookie.h") : string.Empty;
        string sourceIkbd = File.Exists("roms/emutos-1.4/src/bios/ikbd.h") ? File.ReadAllText("roms/emutos-1.4/src/bios/ikbd.h") : string.Empty;
        bool sourceAgrees = sourceMfp.Contains("void mfpint(WORD num, LONG vector)", StringComparison.Ordinal) &&
                            sourceUmem.Contains("void *xmalloc(long amount)", StringComparison.Ordinal) &&
                            sourceSuper.Contains("LONG super(WORD cx, AESPB *pcrys_blk)", StringComparison.Ordinal) &&
                            sourceCookie.Contains("COOKIE_CPU", StringComparison.Ordinal) &&
                            sourceCookie.Contains("0x5f435055L", StringComparison.Ordinal) &&
                            sourceIkbd.Contains("struct keytbl {", StringComparison.Ordinal) &&
                            (File.Exists("roms/emutos-1.4/src/bios/floppy.c") && File.ReadAllText("roms/emutos-1.4/src/bios/floppy.c").Contains("flopcmd(WORD cmd)", StringComparison.Ordinal)) &&
                            (File.Exists("roms/emutos-1.4/src/aes/gemoblib.c") && File.ReadAllText("roms/emutos-1.4/src/aes/gemoblib.c").Contains("just_draw(OBJECT *tree, WORD obj, WORD sx, WORD sy)", StringComparison.Ordinal)) &&
                            EmutosSourceNames.TryParameter(0x00E0A19E, 4, 2, out string mfpNum) && mfpNum == "num" &&
                            EmutosSourceNames.TryParameter(0x00E0A19E, 6, 4, out string mfpVector) && mfpVector == "vector" &&
                            EmutosSourceNames.TryParameter(0x00E1325C, 4, 4, out string mallocAmount) && mallocAmount == "amount" &&
                            EmutosSourceNames.TryParameter(0x00E27C30, 4, 2, out string superCx) && superCx == "cx" &&
                            EmutosSourceNames.TryFunctionName(0x00E1ECF8, out string aestrap) && aestrap == "_aestrap" &&
                            EmutosSourceNames.Parameters.Length >= 1300;
        Check(sourceAgrees,
            "the source-derived table agrees with the EmuTOS 1.4 source tree (mfp.c mfpint(WORD num, LONG vector), umem.c xmalloc(long amount), gemsuper.c super(WORD cx, AESPB *pcrys_blk), cookie.h COOKIE_CPU, ikbd.h struct keytbl)",
            $"mfp {sourceMfp.Length} B, umem {sourceUmem.Length} B, gemsuper {sourceSuper.Length} B, cookie {sourceCookie.Length} B, ikbd {sourceIkbd.Length} B, parameter rows {EmutosSourceNames.Parameters.Length}");

        // #622 item 5: the source-named data pieces the symbol table does not carry (the sixth pass)
        var dataSizes = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["u8"] = 1, ["s8"] = 1, ["u16"] = 2, ["s16"] = 2, ["u32"] = 4, ["s32"] = 4,
            ["FontHead"] = 90, ["KeyTbl"] = 30, ["Command"] = 20, ["NatFeatCookie"] = 12, ["GemMupb"] = 12,
        };
        int pieceCount = 0, namedPieceCount = 0, namedPieceBytes = 0, viewPieceCount = 0, viewPieceBytes = 0;
        foreach (Match pieceMatch in Regex.Matches(declarationsText,
                     @"^(?:struct (?<struct>\w+)|(?<plain>\w+))\s+(?<name>\w+)(?:\[(?<count>\d+)\])?\s*@\s*0x(?<address>[0-9A-F]{8});",
                     RegexOptions.Multiline))
        {
            string typeName = pieceMatch.Groups["struct"].Success
                ? pieceMatch.Groups["struct"].Value
                : pieceMatch.Groups["plain"].Value;
            if (!dataSizes.TryGetValue(typeName, out int elementSize))
            {
                continue;
            }
            uint address = uint.Parse(pieceMatch.Groups["address"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (address < 0x00E00000 || address >= 0x00E40000)
            {
                continue;
            }
            int count = pieceMatch.Groups["count"].Success
                ? int.Parse(pieceMatch.Groups["count"].Value, CultureInfo.InvariantCulture)
                : 1;
            int extent = elementSize * count;
            pieceCount++;
            string pieceName = pieceMatch.Groups["name"].Value;
            if (pieceName.StartsWith("d_", StringComparison.Ordinal) && pieceName.Length == 10)
            {
                viewPieceCount++;
                viewPieceBytes += extent;
            }
            else
            {
                namedPieceCount++;
                namedPieceBytes += extent;
            }
        }

        string sourceCmdint = File.Exists("roms/emutos-1.4/src/cli/cmdint.c") ? File.ReadAllText("roms/emutos-1.4/src/cli/cmdint.c") : string.Empty;
        string sourceChardev = File.Exists("roms/emutos-1.4/src/bios/chardev.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/chardev.c") : string.Empty;
        string sourceBlit = File.Exists("roms/emutos-1.4/src/vdi/vdi_blit.S") ? File.ReadAllText("roms/emutos-1.4/src/vdi/vdi_blit.S") : string.Empty;
        string sourceFont = File.Exists("roms/emutos-1.4/src/bios/fnt_st_6x6.c") ? File.ReadAllText("roms/emutos-1.4/src/bios/fnt_st_6x6.c") : string.Empty;
        bool namedData = pieceCount == 483 && namedPieceCount == 55 && namedPieceBytes == 15839 &&
                         viewPieceCount == 428 && viewPieceBytes == 73533 &&
                         declarationsText.Contains("struct Command {", StringComparison.Ordinal) &&
                         declarationsText.Contains("struct NatFeatCookie {", StringComparison.Ordinal) &&
                         declarationsText.Contains("struct NatFeatCookie _natfeat_cookie @ 0x00E0A552;", StringComparison.Ordinal) &&
                         declarationsText.Contains("struct GemMupb _ui_mupb @ 0x00E3EC2C;", StringComparison.Ordinal) &&
                         !declarationsText.Contains("natfeat_cookie_nfID", StringComparison.Ordinal) &&
                         !statementsText.Contains("u8 _natfeat_cookie()", StringComparison.Ordinal) &&
                         statementsText.Contains("pea(_natfeat_cookie)", StringComparison.Ordinal) &&
                         declarationsText.Contains("u16 fnt_st_6x6_dat_table[576] @ 0x00E14A1A;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u16 fnt_st_8x8_dat_table[1024] @ 0x00E14EF6;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u16 fnt_st_8x16_dat_table[2048] @ 0x00E15752;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 bconstat_init[8] @ 0x00E02C70;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 bconout_init[8] @ 0x00E02CD0;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 solo_tab[4] @ 0x00E1DF7C;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 frag_tab[32] @ 0x00E1DF8C;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 log_op[16] @ 0x00E1E09A;", StringComparison.Ordinal) &&
                         declarationsText.Contains("struct Command cmdtable[22] @ 0x00E3DC1A;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 help_cat[3] @ 0x00E3DEA0;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 help_wrap[3] @ 0x00E3E532;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 reseth @ 0x00E00004;", StringComparison.Ordinal) &&
                         declarationsText.Contains("u32 os_magic @ 0x00E00014;", StringComparison.Ordinal) &&
                         sourceFont.Contains("static const UWORD dat_table[576]", StringComparison.Ordinal) &&
                         sourceChardev.Contains("static LONG (* const bconstat_init[NUM_CHAR_VECS])(void)", StringComparison.Ordinal) &&
                         sourceBlit.Contains("solo_tab:", StringComparison.Ordinal) &&
                         sourceCmdint.Contains("LOCAL const COMMAND cmdtable[] = {", StringComparison.Ordinal);
        Check(namedData,
            "the #622 sixth pass + #654 + #714: the source-named data pieces the symbol table does not carry replace their d_ views (3 font glyph tables, 4 chardev dispatch tables, 3 VDI blit tables, the OS header words, the NatFeat cookie record, the GEM_MUPB record, EmuCON2's cmdtable and 22 help arrays); 55 named pieces / 15 839 bytes, 428 d_ views / 73 533 bytes",
            $"pieces {pieceCount}, named {namedPieceCount} / {namedPieceBytes} B, d_ views {viewPieceCount} / {viewPieceBytes} B");

        string guideDirectory = Path.Combine("roms", "emutos-1.4", "etos256uk-reversec", "guide");
        CitationReport guide = Directory.Exists(guideDirectory)
            ? GuideCitations.Check(guideDirectory, new[] { projectPath }, null, Array.Empty<string>())
            : new CitationReport(0, 0, 0, 0, ImmutableArray<CitationGap>.Empty, ImmutableArray<CitationProject>.Empty, 0, 0, 0, 0, 0);
        Check(guide.Clean && guide.GuideFiles >= 13 && guide.AddressTokens >= 90 &&
              guide.CodeBlocks >= 12 && guide.CodeFragments >= 3,
            "the EmuTOS guide's citations resolve against the shipped project (the book quotes only names and addresses the project carries); its 12 whole-function fences and 3 fragments match the statements in the book form",
            $"{guide.GuideFiles} guide files, {guide.AddressTokens} address tokens, {guide.Mentions} mentions, {guide.CodeBlocks} code blocks, {guide.CodeFragments} code fragments, {guide.Unresolved} unresolved");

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
