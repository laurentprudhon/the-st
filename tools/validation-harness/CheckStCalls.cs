// ============================================================================================
// check-st-calls — #442 S7: the Atari ST standard library, part 1 — the call and register
// catalogue, the annotator's sites and the library CLI verb.
//
// Literal fixture sites built in C# (no committed game):
//   1. the three trap shapes: pushed selector before trap #1 (GEMDOS Fread), pushed selector
//      before trap #13/#14 (BIOS Bconin, XBIOS decimal 20 Scrdmp), d0.w before trap #2 (200 AES,
//      115 VDI) — each resolves to its row and its detail carries signature, argument locations
//      and result;
//   2. hardware writes with a constant operand: PSG select (a valid register and the out-of-range
//      $12 reported unknown), a palette word, a shifter mode write, an MFP IERB enable, an ISRB
//      acknowledge and a VBL vector install — row by name AND the field meanings / subscription
//      sentence; an address outside the catalogue stays unknown;
//   3. a census: the rows each family carries and how many fixture sites resolved or stayed
//      unknown;
//   4. the CLI library verb (calls / registers / vectors, --family): envelope, counts, stable
//      key order, byte-identical across two runs, no host paths; existing verbs unchanged.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;

namespace TheST.Harness;

internal static class StCallsChecks
{
    const uint Base = 0x0001_0000;
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-st-calls — #442 S7: the Atari ST standard library (calls, registers, vectors)");
        Console.WriteLine();

        TrapSection();
        HardwareSection();
        CensusSection();
        CliSection();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "check-st-calls PASS" : $"check-st-calls FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. trap sites
    // =========================================================================================

    static void TrapSection()
    {
        Console.WriteLine("1. calls — the three trap shapes resolve to their rows with contract details");

        Instruction? gemdos = Sequence([0x3F3C, 0x003F], [0x4E41]);
        Check(gemdos is not null, "the GEMDOS fixture decodes (move.w #$003F,-(sp); trap #1)", "");
        if (gemdos is not null)
        {
            ListingAnnotation? trap = Find(gemdos, AnnotationKind.Trap, "GEMDOS Fread");
            Check(trap is not null, "pushed selector $003F before trap #1 names GEMDOS Fread", Names(gemdos));
            Check(trap is { Detail: not null } &&
                  trap.Detail.Contains("long Fread(short handle, long count, void *buf)", StringComparison.Ordinal),
                "the GEMDOS Fread row carries its C signature in the detail", trap?.Detail ?? "missing");
            Check(trap is { Detail: not null } &&
                  trap.Detail.Contains("sp+0: selector.w, sp+2: handle.w, sp+4: count.l, sp+8: buf.l", StringComparison.Ordinal),
                "the GEMDOS Fread row carries its stack argument locations (selector at sp+0, args after it)", trap?.Detail ?? "missing");
            Check(trap is { Detail: not null } && trap.Detail.Contains("-> d0.l", StringComparison.Ordinal),
                "the GEMDOS Fread row carries its result location (d0.l)", trap?.Detail ?? "missing");
        }

        Instruction? cconos = Sequence([0x3F3C, 0x0010], [0x4E41]);
        ListingAnnotation? cconosTrap = cconos is null ? null : Find(cconos, AnnotationKind.Trap, "GEMDOS Cconos");
        Check(cconosTrap is not null && cconosTrap.Detail is not null &&
              cconosTrap.Detail.Contains("long Cconos(void)", StringComparison.Ordinal) &&
              cconosTrap.Detail.Contains("sp+0: selector.w (no arguments)", StringComparison.Ordinal) &&
              TrapTable.Find(1, "GEMDOS", 0x10)?.Provenance.Contains("bdos/console.c xconostat", StringComparison.Ordinal) == true,
            "pushed selector $0010 before trap #1 names GEMDOS Cconos with its signature, no arguments and its EmuTOS provenance",
            cconos is null ? "decode failed" : Names(cconos));

        Instruction? superCall = Sequence([0x2F3C, 0x0000, 0x0000], [0x3F3C, 0x0020], [0x4E41]);
        ListingAnnotation? superTrap = superCall is null ? null : Find(superCall, AnnotationKind.Trap, "GEMDOS Super");
        Check(superTrap is not null && superTrap.Detail is not null &&
              superTrap.Detail.Contains("long Super(long ptr)", StringComparison.Ordinal) &&
              superTrap.Detail.Contains("sp+2: ptr.l", StringComparison.Ordinal) &&
              TrapTable.Find(1, "GEMDOS", 0x20)?.Provenance.Contains("bdos/rwa.S", StringComparison.Ordinal) == true,
            "pushed selector $0020 before trap #1 names GEMDOS Super with ptr.l at sp+2 and its EmuTOS provenance",
            superCall is null ? "decode failed" : Names(superCall));

        Instruction? bios = Sequence([0x3F3C, 0x0002], [0x4E4D]);
        ListingAnnotation? biosTrap = bios is null ? null : Find(bios, AnnotationKind.Trap, "BIOS Bconin");
        Check(biosTrap is not null && biosTrap.Detail is not null &&
              biosTrap.Detail.Contains("long Bconin(short dev)", StringComparison.Ordinal) &&
              biosTrap.Detail.Contains("sp+2: dev.w", StringComparison.Ordinal),
            "pushed selector $0002 before trap #13 names BIOS Bconin with its signature and argument",
            bios is null ? "decode failed" : Names(bios));

        Instruction? xbios = Sequence([0x3F3C, 0x0014], [0x4E4E]);
        ListingAnnotation? xbiosTrap = xbios is null ? null : Find(xbios, AnnotationKind.Trap, "XBIOS Scrdmp");
        Check(xbiosTrap is not null && xbiosTrap.Detail is not null &&
              xbiosTrap.Detail.Contains("void Scrdmp(void)", StringComparison.Ordinal),
            "pushed selector $0014 (decimal 20) before trap #14 names XBIOS Scrdmp with its signature",
            xbios is null ? "decode failed" : Names(xbios));

        Instruction? aes = Sequence([0x70C8], [0x4E42]);
        ListingAnnotation? aesTrap = aes is null ? null : Find(aes, AnnotationKind.Trap, "GEM/AES/VDI aes_call");
        Check(aesTrap is not null && aesTrap.Detail is not null &&
              aesTrap.Detail.Contains("d0.w=200", StringComparison.Ordinal) &&
              aesTrap.Detail.Contains("d1.l=&AESPB", StringComparison.Ordinal),
            "d0.w=200 before trap #2 resolves to the AES entry row (opcode in control[0], block in d1.l)",
            aes is null ? "decode failed" : Names(aes));

        Instruction? vdi = Sequence([0x303C, 0x0073], [0x4E42]);
        ListingAnnotation? vdiTrap = vdi is null ? null : Find(vdi, AnnotationKind.Trap, "GEM/AES/VDI vdi_call");
        Check(vdiTrap is not null && vdiTrap.Detail is not null &&
              vdiTrap.Detail.Contains("d0.w=115", StringComparison.Ordinal) &&
              vdiTrap.Detail.Contains("d1.l=&VDIPB", StringComparison.Ordinal),
            "d0.w=115 before trap #2 resolves to the VDI entry row (function code in contrl[0], block in d1.l)",
            vdi is null ? "decode failed" : Names(vdi));

        Instruction? notEntry = Sequence([0x700A], [0x4E42]);
        Check(notEntry is not null &&
              !notEntry.Annotations.Any(a => a.Kind == AnnotationKind.Trap && a.Name.Contains("appl_init", StringComparison.Ordinal)) &&
              notEntry.Annotations.Any(a => a.Kind == AnnotationKind.Trap && a.Name.Contains("selector 000A", StringComparison.Ordinal)),
            "a d0.w=10 before trap #2 (a function code, not an entry opcode) stays unknown, never appl_init",
            notEntry is null ? "decode failed" : Names(notEntry));

        Check(TrapTable.Rows.Count(r => r.Trap == 1 && r.Family == "GEMDOS") == 47 &&
              TrapTable.Rows.Count(r => r.Trap == 13 && r.Family == "BIOS") == 12 &&
              TrapTable.Rows.Count(r => r.Trap == 14 && r.Family == "XBIOS") == 47 &&
              TrapTable.Rows.Count(r => r.Family == "AES") == 54 &&
              TrapTable.Rows.Count(r => r.Family == "VDI") == 18 &&
              TrapTable.Rows.Length == 178,
            "the trap catalogue holds 178 rows: GEMDOS 47, BIOS 12, XBIOS 47, AES 54 (52 calls + 2 entry rows), VDI 18 (17 calls + 1 entry row)",
            $"total {TrapTable.Rows.Length}, GEMDOS {TrapCount("GEMDOS")}, AES {TrapCount("AES")}, VDI {TrapCount("VDI")}");

        Check(TrapTable.Find(1, "GEMDOS", 0x16) is null && TrapTable.Find(14, "XBIOS", 11) is null &&
              TrapTable.Find(14, "XBIOS", 255) is null,
            "selectors the vendored EmuTOS has no contract for stay unrowed: GEMDOS 0x16 (NI), XBIOS 11 Dbmsg (not implemented), XBIOS 255 (HatariOption)",
            "TrapTable.Find returns null for GEMDOS 0x16, XBIOS 11, XBIOS 255");

        Check(TrapTable.Rows.All(r => r.Signature.Length > 0 && r.Arguments.Length > 0 && r.Result.Length > 0 && r.Provenance.Length > 0),
            "every trap row carries a signature, argument locations, a result and provenance",
            $"{TrapTable.Rows.Count(r => r.Signature.Length == 0)} without signature");

        Check(TrapTable.Conventions.Length == 4 &&
              TrapTable.Convention(1) is { Family: "GEMDOS" } &&
              TrapTable.Convention(2) is { Family: "AES/VDI" } &&
              TrapTable.Convention(13) is { Family: "BIOS" } &&
              TrapTable.Convention(14) is { Family: "XBIOS" },
            "the four trap-family conventions are data (selector location, argument order, result, clobbers)",
            $"{TrapTable.Conventions.Length} conventions");

        Check(TrapTable.Find(2, "VDI", 17) is { Name: "vsl_color" } && TrapTable.Find(2, "VDI", 18) is { Name: "vsm_type" } &&
              TrapTable.Find(2, "VDI", 33) is { Name: "vsin_mode" },
            "the VDI selectors corrected from EmuTOS: 17 = vsl_color, 18 = vsm_type, 33 = vsin_mode",
            $"{TrapTable.Find(2, "VDI", 17)?.Name}, {TrapTable.Find(2, "VDI", 18)?.Name}, {TrapTable.Find(2, "VDI", 33)?.Name}");
    }

    // =========================================================================================
    // 2. hardware writes with a constant operand
    // =========================================================================================

    static void HardwareSection()
    {
        Console.WriteLine();
        Console.WriteLine("2. registers — constant writes resolve to the register row AND the field meanings");

        // move.b #$12,$FF8800 — the brief's own fixture value: outside the PSG's 16 registers.
        Instruction? psgOut = Sequence([0x13FC, 0x0012, 0x00FF, 0x8800]);
        ListingAnnotation? psgOutA = psgOut is null ? null : Find(psgOut, AnnotationKind.Hardware, "PSG register select");
        Check(psgOutA is not null && psgOutA.Detail is not null &&
              psgOutA.Detail.Contains("PSG select $12 is outside the YM2149 register set ($00-$0F)", StringComparison.Ordinal),
            "move.b #$12,$FF8800 resolves to PSG register select and reports $12 unknown (registers are $00-$0F)",
            psgOutA?.Detail ?? "missing");

        Instruction? psgValid = Sequence([0x13FC, 0x000E, 0x00FF, 0x8800]);
        ListingAnnotation? psgValidA = psgValid is null ? null : Find(psgValid, AnnotationKind.Hardware, "PSG register select");
        Check(psgValidA is not null && psgValidA.Detail is not null &&
              psgValidA.Detail.Contains("PSG register $0E = R14 port A data", StringComparison.Ordinal),
            "move.b #$0E,$FF8800 decodes to PSG register $0E = R14 port A data",
            psgValidA?.Detail ?? "missing");

        Instruction? palette = Sequence([0x33FC, 0x0777, 0x00FF, 0x8240]);
        ListingAnnotation? paletteA = palette is null ? null : Find(palette, AnnotationKind.Hardware, "Palette registers (16 words)");
        Check(paletteA is not null && paletteA.Detail is not null &&
              paletteA.Detail.Contains("palette 0: $0777 ST $0RGB = R7 G7 B7", StringComparison.Ordinal) &&
              paletteA.Detail.Contains("paints $0EEE", StringComparison.Ordinal),
            "move.w #$0777,$FF8240 decodes the palette word (ST $0RGB, the rotated STE word painted)",
            paletteA?.Detail ?? "missing");

        Instruction? mode = Sequence([0x13FC, 0x0002, 0x00FF, 0x8260]);
        ListingAnnotation? modeA = mode is null ? null : Find(mode, AnnotationKind.Hardware, "Video resolution mode");
        Check(modeA is not null && modeA.Detail is not null &&
              modeA.Detail.Contains("shifter mode 10 = 640x400, 2 colours (1 plane, mono)", StringComparison.Ordinal),
            "move.b #$02,$FF8260 decodes the shifter mode field (640x400 mono, 1 plane)",
            modeA?.Detail ?? "missing");

        Instruction? ier = Sequence([0x13FC, 0x0040, 0x00FF, 0xFA09]);
        ListingAnnotation? ierA = ier is null ? null : Find(ier, AnnotationKind.Hardware, "MFP IERB");
        Check(ierA is not null && ierA.Detail is not null &&
              ierA.Detail.Contains("IERB $40: enables 6 keyboard/MIDI ACIA -> vector $118", StringComparison.Ordinal),
            "move.b #$40,$FFFA09 decodes IERB bit 6 = keyboard/MIDI ACIA (source 6, vector $118)",
            ierA?.Detail ?? "missing");
        Check(ierA is not null && ierA.Detail is not null &&
              ierA.Detail.Contains("subscribes handler at $000118 to source keyboard/MIDI ACIA", StringComparison.Ordinal),
            "the IERB enable write carries the subscription sentence 'subscribes handler at $000118 to source ...'",
            ierA?.Detail ?? "missing");

        Instruction? isr = Sequence([0x13FC, 0x00BF, 0x00FF, 0xFA11]);
        ListingAnnotation? isrA = isr is null ? null : Find(isr, AnnotationKind.Hardware, "MFP ISRB");
        Check(isrA is not null && isrA.Detail is not null &&
              isrA.Detail.Contains("acknowledges source 6 (keyboard/MIDI ACIA)", StringComparison.Ordinal),
            "move.b #$BF,$FFFA11 acknowledges MFP source 6 (ISRB write clears the bits written 0)",
            isrA?.Detail ?? "missing");

        Instruction? install = Sequence([0x21FC, 0x0001, 0x2340, 0x0070]);
        ListingAnnotation? installA = install is null ? null : Find(install, AnnotationKind.Vector, "VBL interrupt vector");
        Check(installA is not null && installA.Detail is not null &&
              installA.Detail.Contains("subscribes handler at $012340 to source GLUE/SCU vertical blank", StringComparison.Ordinal),
            "move.l #$00012340,$70 installs the VBL handler and names the subscription",
            installA?.Detail ?? "missing");

        Instruction? unknown = Sequence([0x13FC, 0x0001, 0x00FF, 0x9000]);
        Check(unknown is not null && unknown.Annotations.Count(a => a.Kind == AnnotationKind.Hardware) == 0,
            "a write to $FF9000 (no row in the catalogue) stays unknown, with no hardware annotation",
            unknown is null ? "decode failed" : Names(unknown));

        int incomplete = 0;
        foreach (HardwareRegisterRow hardwareRow in HardwareRegisters.Rows)
        {
            if (hardwareRow.Family.Length == 0 || hardwareRow.Direction.Length == 0 || hardwareRow.Fields.Length == 0 || hardwareRow.Provenance.Length == 0)
            {
                incomplete++;
            }
        }

        Check(HardwareRegisters.Rows.Length == 89,
            "the hardware catalogue holds 89 rows (shifter, PSG, FDC/DMA, MFP per register, blitter, DMA sound, ACIAs, port block, RTC)",
            HardwareRegisters.Rows.Length.ToString(CultureInfo.InvariantCulture));
        Check(incomplete == 0,
            "every hardware row carries a family, a direction, value fields and provenance",
            $"{incomplete} incomplete");
        Check(HardwareRegisters.PsgRegisters.Length == 16 && HardwareRegisters.MfpSources.Length == 16 && HardwareRegisters.MfpRegisters.Length == 24,
            "the PSG register table has 16 rows, the MFP source table 16 rows and the MFP register table 24 rows",
            $"{HardwareRegisters.PsgRegisters.Length}/{HardwareRegisters.MfpSources.Length}/{HardwareRegisters.MfpRegisters.Length}");

        Check(LowMemoryMap.Rows.Any(r => r.Address == 0x120 && r.Name.Contains("Timer B", StringComparison.Ordinal)) &&
              LowMemoryMap.Rows.Any(r => r.Address == 0x118 && r.Name.Contains("keyboard/MIDI ACIA", StringComparison.Ordinal)) &&
              LowMemoryMap.Rows.Any(r => r.Address == 0x134 && r.Name.Contains("Timer A", StringComparison.Ordinal)) &&
              LowMemoryMap.Rows.Any(r => r.Address == 0x070 && r.Family == "SCU" && r.Source.Contains("vertical blank", StringComparison.Ordinal)),
            "the vector table carries the MFP source map (source 8 Timer B at $120, source 6 ACIA at $118, source 13 Timer A at $134) and the VBL subscription",
            $"{LowMemoryMap.Rows.Count(r => r.Family == "MFP")} MFP vector rows");
        Check(LowMemoryMap.Rows.Any(r => r.Address == 0x454 && r.Name == "_nvbls" && r.Notes.Contains("8", StringComparison.Ordinal)) &&
              LowMemoryMap.Rows.Any(r => r.Address == 0x456 && r.Name == "_vblqueue" && r.Handler.Contains("rte", StringComparison.Ordinal)),
            "_nvbls (8 slots) and _vblqueue (pointer to the handler array, supervisor mode, rte) carry their semantics",
            LowMemoryMap.Rows.FirstOrDefault(r => r.Address == 0x456)?.Notes ?? "missing");
        Check(LowMemoryMap.HandlerConvention.Contains("rte", StringComparison.Ordinal) &&
              LowMemoryMap.HandlerConvention.Contains("supervisor", StringComparison.Ordinal),
            "the handler convention is data: rte, supervisor mode, group-1/2 frame, scratch registers");
    }

    // =========================================================================================
    // 3. census
    // =========================================================================================

    static void CensusSection()
    {
        Console.WriteLine();
        Console.WriteLine("3. census — the rows each family carries and the sites that stayed unknown");

        int sites = 0;
        int resolved = 0;
        int unknowns = 0;
        foreach ((int[] words, AnnotationKind kind, string expected) in FixtureSites())
        {
            sites++;
            Instruction? instruction = SequenceFlat(words.Select(w => (ushort)w).ToArray());
            bool hit = instruction is not null && instruction.Annotations.Any(a => a.Kind == kind && a.Name == expected);
            if (hit)
            {
                resolved++;
            }
            else
            {
                unknowns++;
                string wordsText = string.Join(" ", words.Select(w => ((ushort)w).ToString("X4", CultureInfo.InvariantCulture)));
                string got = instruction is null ? "decode failed" : Names(instruction);
                Console.WriteLine($"         unknown site {wordsText}: expected {expected} ({kind}), got {got}");
            }
        }

        Console.WriteLine($"         sites {sites}: resolved {resolved}, unknown {unknowns}");
        Check(resolved == 16 && unknowns == 1,
            "the fixture census: 16 named sites resolved, 1 site stays unknown",
            $"resolved {resolved}, unknown {unknowns} of {sites}");

        var families = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (HardwareRegisterRow row in HardwareRegisters.Rows)
        {
            families[row.Family] = families.TryGetValue(row.Family, out int n) ? n + 1 : 1;
        }

        Console.WriteLine($"         registers by family: {string.Join(", ", families.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}"))}");
        Console.WriteLine($"         calls by family: {string.Join(", ", TrapTable.Rows.GroupBy(r => r.Family).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"))}");
        Console.WriteLine($"         vectors: {LowMemoryMap.Rows.Length} rows ({LowMemoryMap.Rows.Count(r => r.IsVector)} vectors, {LowMemoryMap.Rows.Count(r => !r.IsVector)} sysvars)");
        families.TryGetValue("MFP", out int mfpRows);
        families.TryGetValue("blitter", out int blitterRows);
        families.TryGetValue("DMA sound", out int soundRows);
        families.TryGetValue("ACIA", out int aciaRows);
        Check(mfpRows == 25 && blitterRows == 17 && soundRows == 15 && aciaRows == 4,
            "the register census: MFP 25 (family + 24 registers), blitter 17, DMA sound 15, ACIA 4",
            $"MFP {mfpRows}, blitter {blitterRows}, sound {soundRows}, ACIA {aciaRows}");
    }

    static IEnumerable<(int[] Words, AnnotationKind Kind, string Expected)> FixtureSites()
    {
        yield return ([0x3F3C, 0x003F, 0x4E41], AnnotationKind.Trap, "GEMDOS Fread");
        yield return ([0x3F3C, 0x0002, 0x4E4D], AnnotationKind.Trap, "BIOS Bconin");
        yield return ([0x3F3C, 0x0010, 0x4E41], AnnotationKind.Trap, "GEMDOS Cconos");
        yield return ([0x3F3C, 0x0011, 0x4E41], AnnotationKind.Trap, "GEMDOS Cprnos");
        yield return ([0x3F3C, 0x0013, 0x4E41], AnnotationKind.Trap, "GEMDOS Cauxos");
        yield return ([0x2F3C, 0x0000, 0x0000, 0x3F3C, 0x0020, 0x4E41], AnnotationKind.Trap, "GEMDOS Super");
        yield return ([0x3F3C, 0x0014, 0x4E4E], AnnotationKind.Trap, "XBIOS Scrdmp");
        yield return ([0x70C8, 0x4E42], AnnotationKind.Trap, "GEM/AES/VDI aes_call");
        yield return ([0x303C, 0x0073, 0x4E42], AnnotationKind.Trap, "GEM/AES/VDI vdi_call");
        yield return ([0x13FC, 0x0012, 0x00FF, 0x8800], AnnotationKind.Hardware, "PSG register select");
        yield return ([0x13FC, 0x000E, 0x00FF, 0x8800], AnnotationKind.Hardware, "PSG register select");
        yield return ([0x33FC, 0x0777, 0x00FF, 0x8240], AnnotationKind.Hardware, "Palette registers (16 words)");
        yield return ([0x13FC, 0x0002, 0x00FF, 0x8260], AnnotationKind.Hardware, "Video resolution mode");
        yield return ([0x13FC, 0x0040, 0x00FF, 0xFA09], AnnotationKind.Hardware, "MFP IERB");
        yield return ([0x13FC, 0x00BF, 0x00FF, 0xFA11], AnnotationKind.Hardware, "MFP ISRB");
        yield return ([0x21FC, 0x0001, 0x2340, 0x0070], AnnotationKind.Vector, "VBL interrupt vector");
        yield return ([0x13FC, 0x0001, 0x00FF, 0x9000], AnnotationKind.Hardware, "none");
    }

    // =========================================================================================
    // 4. the CLI library verb
    // =========================================================================================

    static void CliSection()
    {
        Console.WriteLine();
        Console.WriteLine("4. CLI — the library verb (calls / registers / vectors, --family)");

        string calls = RunCli("library", "calls");
        string calls2 = RunCli("library", "calls");
        Check(calls == calls2, "CLI library calls is byte-identical across two runs");
        Check(!calls.Contains("/opt/", StringComparison.Ordinal) && !calls.Contains(":\\", StringComparison.Ordinal),
            "CLI library calls names no absolute host path");

        using (JsonDocument document = JsonDocument.Parse(calls))
        {
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() && root.GetProperty("verb").GetString() == "library" &&
                  root.GetProperty("section").GetString() == "calls" &&
                  root.GetProperty("count").GetInt32() == 178 &&
                  root.GetProperty("rows").GetArrayLength() == 178 &&
                  root.GetProperty("conventions").GetArrayLength() == 4,
                "CLI library calls returns 178 rows and 4 conventions in the envelope",
                root.GetProperty("count").ToString());
            JsonElement fread = root.GetProperty("rows").EnumerateArray().FirstOrDefault(r =>
                r.GetProperty("family").GetString() == "GEMDOS" && r.GetProperty("selector").GetInt32() == 0x3F);
            Check(fread.ValueKind == JsonValueKind.Object &&
                  fread.GetProperty("name").GetString() == "Fread" &&
                  fread.GetProperty("selectorText").GetString() == "0x3F" &&
                  fread.GetProperty("signature").GetString()!.Contains("long Fread(", StringComparison.Ordinal) &&
                  fread.GetProperty("arguments").GetString()!.Contains("sp+2: handle.w", StringComparison.Ordinal) &&
                  fread.GetProperty("result").GetString() == "d0.l (bytes read)" &&
                  fread.GetProperty("provenance").GetString()!.Contains("bdosbind.h", StringComparison.Ordinal),
                "CLI library calls names Fread's signature, argument locations, result and provenance");
        }

        string xbios = RunCli("library", "calls", "--family", "XBIOS");
        using (JsonDocument document = JsonDocument.Parse(xbios))
        {
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() && root.GetProperty("count").GetInt32() == 47 &&
                  root.GetProperty("family").GetString() == "XBIOS",
                "CLI library calls --family XBIOS returns the 47 XBIOS rows");
            JsonElement scrdmp = root.GetProperty("rows").EnumerateArray().FirstOrDefault(r => r.GetProperty("name").GetString() == "Scrdmp");
            Check(scrdmp.ValueKind == JsonValueKind.Object && scrdmp.GetProperty("selectorText").GetString() == "20" &&
                  scrdmp.GetProperty("signature").GetString() == "void Scrdmp(void)",
                "CLI library calls --family XBIOS keeps the decimal selector text 20 for Scrdmp");
        }

        string registers = RunCli("library", "registers", "--family", "MFP");
        using (JsonDocument document = JsonDocument.Parse(registers))
        {
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() && root.GetProperty("section").GetString() == "registers" &&
                  root.GetProperty("count").GetInt32() == 25,
                "CLI library registers --family MFP returns the 25 MFP rows (family + 24 registers)");
            JsonElement ierb = root.GetProperty("rows").EnumerateArray().FirstOrDefault(r => r.GetProperty("start").GetString() == "FFFA09");
            Check(ierb.ValueKind == JsonValueKind.Object && ierb.GetProperty("name").GetString() == "MFP IERB" &&
                  ierb.GetProperty("direction").GetString() == "read/write" &&
                  ierb.GetProperty("fields").GetString()!.Contains("sources 0-7", StringComparison.Ordinal) &&
                  ierb.GetProperty("provenance").GetString()!.Contains("TimersAndEvents.cs", StringComparison.Ordinal),
                "CLI library registers names IERB's direction, fields and provenance");
            JsonElement psg = root.GetProperty("psgRegisters");
            JsonElement sources = root.GetProperty("mfpSources");
            Check(psg.GetArrayLength() == 16 && sources.GetArrayLength() == 16,
                "CLI library registers carries the 16 PSG registers and the 16 MFP sources");
        }

        string vectors = RunCli("library", "vectors", "--family", "MFP");
        using (JsonDocument document = JsonDocument.Parse(vectors))
        {
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() && root.GetProperty("count").GetInt32() == 16,
                "CLI library vectors --family MFP returns the 16 MFP source vectors");
            JsonElement acia = root.GetProperty("rows").EnumerateArray().FirstOrDefault(r => r.GetProperty("address").GetString() == "000118");
            Check(acia.ValueKind == JsonValueKind.Object &&
                  acia.GetProperty("name").GetString()!.Contains("keyboard/MIDI ACIA", StringComparison.Ordinal) &&
                  acia.GetProperty("enable").GetString()!.Contains("IERB bit 6", StringComparison.Ordinal) &&
                  acia.GetProperty("ack").GetString()!.Contains("ISRB bit 6", StringComparison.Ordinal) &&
                  acia.GetProperty("source").GetString()!.Contains("GPIP4", StringComparison.Ordinal),
                "CLI library vectors names source 6's line, enable and ack path (vector 70 at $118)",
                acia.ValueKind == JsonValueKind.Object ? acia.GetProperty("name").GetString() ?? "" : "missing");
            Check(root.GetProperty("handlerConvention").GetString()!.Contains("rte", StringComparison.Ordinal),
                "CLI library vectors carries the handler convention");
        }

        Check(RunCliExit("library", "bogus") == 1, "an unknown library section exits 1 with an error envelope");
        Check(RunCliExit("library", "calls", "--family", "NOPE") == 0, "a family with no rows is an empty envelope, not an error");
    }

    static int RunCliExit(params string[] args)
    {
        using var writer = new StringWriter();
        return TheST.Emulator.Analysis.Cli.Run(args, writer);
    }

    static string RunCli(params string[] args)
    {
        using var writer = new StringWriter();
        int exit = TheST.Emulator.Analysis.Cli.Run(args, writer);
        if (exit != 0)
        {
            throw new InvalidOperationException($"CLI '{string.Join(" ", args)}' exited {exit}: {writer}");
        }

        return writer.ToString().TrimEnd('\r', '\n');
    }

    // =========================================================================================
    // helpers
    // =========================================================================================

    /// <summary>Decode a flat fixture word stream instruction by instruction, annotating each with its predecessor.</summary>
    static Instruction? SequenceFlat(ushort[] words)
    {
        var image = new byte[words.Length * 2];
        for (int i = 0; i < words.Length; i++)
        {
            image[i * 2] = (byte)(words[i] >> 8);
            image[i * 2 + 1] = (byte)words[i];
        }

        Instruction? previous = null;
        Instruction? last = null;
        uint address = Base;
        uint end = Base + (uint)image.Length;
        while (address < end)
        {
            Instruction? current = InstructionReader.Read(image, Base, address, previous);
            if (current is null)
            {
                return null;
            }

            Annotator.Annotate(current, previous, null);
            previous = current;
            last = current;
            address += (uint)current.Length;
        }

        return last;
    }

    /// <summary>Decode a fixture sequence into bytes and annotate the last instruction with the one before it.</summary>
    static Instruction? Sequence(params ushort[][] instructions)
    {
        int total = 0;
        foreach (ushort[] words in instructions)
        {
            total += words.Length * 2;
        }

        var image = new byte[total];
        int at = 0;
        foreach (ushort[] words in instructions)
        {
            foreach (ushort word in words)
            {
                image[at++] = (byte)(word >> 8);
                image[at++] = (byte)word;
            }
        }

        Instruction? previous = null;
        uint address = Base;
        Instruction? last = null;
        foreach (ushort[] _ in instructions)
        {
            Instruction? current = InstructionReader.Read(image, Base, address, previous);
            if (current is null)
            {
                return null;
            }

            Annotator.Annotate(current, previous, null);
            previous = current;
            last = current;
            address += (uint)current.Length;
        }

        return last;
    }

    static int TrapCount(string family)
    {
        int count = 0;
        foreach (TrapRow row in TrapTable.Rows)
        {
            if (row.Family == family)
            {
                count++;
            }
        }

        return count;
    }

    static ListingAnnotation? Find(Instruction instruction, AnnotationKind kind, string name) =>
        instruction.Annotations.FirstOrDefault(a => a.Kind == kind && a.Name == name);

    static string Names(Instruction instruction) =>
        string.Join(", ", instruction.Annotations.Select(a => $"{a.Kind}:{a.Name}"));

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
}
