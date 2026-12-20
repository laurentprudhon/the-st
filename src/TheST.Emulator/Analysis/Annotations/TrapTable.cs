using System.Collections.Immutable;
using System.Text;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One TOS trap selector row: the trap number, selector, family name, notes and the call contract.</summary>
/// <remarks>
/// The selector is stored as the number the TOS references write: GEMDOS's pushed word is
/// hexadecimal ($3F Fread), BIOS's small function number is hexadecimal, XBIOS's function number is
/// decimal (20 = Scrdmp), and AES/VDI's function code is <c>control[0]</c> of the parameter block
/// (the VDI function codes are the low numbers: 1 v_opnwk, 6 v_pline). The trap #2 entry opcode in
/// <c>d0.w</c> is 200 or 201 for AES and 115 ($73) for VDI (aes/gemdosif.S <c>_aestrap</c>,
/// aes/gsx2.c <c>gsx2()</c>), so trap #2 call sites resolve to those three entry rows and the
/// function code stays in the block. Formatting to hex happens only at output. Every contract field
/// is sourced from the vendored EmuTOS 1.4 tree (include/bdosbind.h, biosbind.h, xbiosbind.h,
/// aesdefs.h, aes/gemsuper.c, vdi/vdi_*.c); a row whose contract is not in the source leaves the
/// field empty rather than guessing it.
/// </remarks>
public sealed record TrapRow(
    int Trap,
    int Selector,
    string Family,
    string Name,
    string Notes,
    string Signature = "",
    string Arguments = "",
    string Result = "",
    string Clobbers = "",
    string Provenance = "")
{
    /// <summary>
    /// The pushed-selector stack arguments in declaration order (word 2, long/pointer 4), built by
    /// the <c>Stack</c> helper from the same facts as <see cref="Arguments"/> — the structured
    /// binding the sugar registry reads; empty for the block-based AES/VDI rows.
    /// </summary>
    public ImmutableArray<TrapArgument> StackArguments { get; init; } = ImmutableArray<TrapArgument>.Empty;
}

/// <summary>One structured stack argument of a pushed-selector TOS call: its name and width in bytes (2 word, 4 long).</summary>
public sealed record TrapArgument(string Name, int Size);

/// <summary>The human stack-layout text of a call and its structured argument list, from the one <c>Stack</c> helper.</summary>
public sealed record TrapArguments(string Text, ImmutableArray<TrapArgument> Arguments)
{
    public static implicit operator TrapArguments(string text) => new(text, ImmutableArray<TrapArgument>.Empty);

    public static implicit operator string(TrapArguments arguments) => arguments.Text;
}

/// <summary>The shared register convention of one trap family: where the selector lives, how arguments are passed, where the result lands, what is clobbered.</summary>
public sealed record TrapConvention(
    int Trap,
    string Family,
    string Selector,
    string Arguments,
    string Result,
    string Clobbers,
    string Provenance);

/// <summary>The immutable trap-selector vocabulary: pure data and lookup, no logic.</summary>
public static class TrapTable
{
    public static readonly ImmutableArray<TrapRow> Rows = Build();

    public static readonly ImmutableArray<TrapConvention> Conventions = BuildConventions();

    public static TrapRow? Find(int trap, int selector) => Find(trap, null, selector);

    /// <summary>Look up a row; when the family is given (AES and VDI share the trap #2 selector space), match it too.</summary>
    public static TrapRow? Find(int trap, string? family, int selector)
    {
        foreach (TrapRow row in Rows)
        {
            if (row.Trap == trap && row.Selector == selector &&
                (family is null || string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase)))
            {
                return row;
            }
        }

        return null;
    }

    public static TrapConvention? Convention(int trap)
    {
        foreach (TrapConvention convention in Conventions)
        {
            if (convention.Trap == trap)
            {
                return convention;
            }
        }

        return null;
    }

    public static string FamilyName(int trap) => trap switch
    {
        1 => "GEMDOS",
        2 => "GEM/AES/VDI",
        13 => "BIOS",
        14 => "XBIOS",
        _ => $"TRAP #{trap}"
    };

    /// <summary>The stack layout of a pushed-selector trap: selector at sp+0, arguments in declaration order after it.</summary>
    static TrapArguments Stack(params string[] arguments)
    {
        var text = new StringBuilder("sp+0: selector.w");
        var structured = ImmutableArray.CreateBuilder<TrapArgument>();
        if (arguments.Length == 0)
        {
            return new TrapArguments(text.Append(" (no arguments)").ToString(), structured.ToImmutable());
        }

        int offset = 2;
        foreach (string argument in arguments)
        {
            int width = argument.EndsWith(".l", StringComparison.Ordinal) ? 4 : 2;
            structured.Add(new TrapArgument(argument[..^2], width));
            text.Append(", sp+").Append(offset).Append(": ").Append(argument);
            offset += width;
        }

        return new TrapArguments(text.ToString(), structured.ToImmutable());
    }

    static ImmutableArray<TrapConvention> BuildConventions()
    {
        var rows = ImmutableArray.CreateBuilder<TrapConvention>();
        rows.Add(new TrapConvention(1, "GEMDOS",
            "pushed word at sp+0 (the caller pushes arguments right-to-left, then the selector last)",
            "stack words at sp+2.. in declaration order (word = 2 bytes, long/pointer = 4 bytes)",
            "d0.l (return code or data; negative GEMDOS error codes); cc set",
            "d0, d1, a0, a1 (util/miscasm.S _trap1 preserves d2/a2); a6 frame pointer preserved",
            "include/bdosbind.h trap1; bdos/bdosmain.c osif (pw[0]=selector, pw[1..]=arguments); bdos/bdosmain.c funcs[] wparms"));
        rows.Add(new TrapConvention(2, "AES/VDI",
            "d0.w = entry opcode: 200 or 201 = AES, 115 ($73) = VDI; the function code is control[0] of the block",
            "d1.l = pointer to the parameter block: AESPB {control, global, intin, intout, addrin, addrout} or VDIPB {contrl, intin, ptsin, intout, ptsout}; arguments in the block's arrays, never on the stack",
            "AES: int_out[0] (RET_CODE) plus global/int_out/addr_out arrays; VDI: intout/ptsout arrays, contrl[6]=handle; d0.w is not the result channel",
            "AES: d2, a0, a1, a2, cc (gembind gem()); VDI: d0, d1, d2, a0, a1, a2, cc (gsx2()); d1 is the block pointer",
            "aes/gemdosif.S _aestrap/trapaes; aes/gemsuper.c super()/crysbind(); aes/gsx2.c gsx2(); include/aesdefs.h; vdi/vdi_defs.h; vdi/vdi_asm.S _GSX_ENTRY"));
        rows.Add(new TrapConvention(13, "BIOS",
            "pushed word at sp+0 (biosbind.h inline: arguments pushed right-to-left, selector last)",
            "stack words at sp+2.. in declaration order (word = 2 bytes, long/pointer = 4 bytes)",
            "d0.l or d0.w per the row (the binding's return type)",
            "d0, d1, d2, a0, a1, a2, cc (include/biosbind.h inline asm clobbers)",
            "include/biosbind.h; bios/bios.c"));
        rows.Add(new TrapConvention(14, "XBIOS",
            "pushed word at sp+0; selectors are the DECIMAL numbers TOS references write (trap #14 $0014 = 20)",
            "stack words at sp+2.. in declaration order (word = 2 bytes, long/pointer = 4 bytes)",
            "d0.w or d0.l per the row (the binding's return type)",
            "d0, d1, d2, a0, a1, a2, cc (include/xbiosbind.h inline asm clobbers)",
            "include/xbiosbind.h; bios/xbios.c"));
        return rows.ToImmutable();
    }

    static ImmutableArray<TrapRow> Build()
    {
        var rows = ImmutableArray.CreateBuilder<TrapRow>();

        // ---- GEMDOS (trap #1): selector pushed as a word before the trap; arguments at sp+2.. ----
        void Gemdos(int selector, string name, string notes, string signature, TrapArguments arguments, string result, string provenance) =>
            rows.Add(new TrapRow(1, selector, "GEMDOS", name, notes, signature, arguments.Text, result, "d0, d1, a0, a1 (trap1 preserves d2/a2: util/miscasm.S _trap1); cc", provenance)
                { StackArguments = arguments.Arguments });

        // ---- BIOS (trap #13): selector word pushed before the trap, at sp+0; arguments at sp+2.. ----
        void Bios(int selector, string name, string notes, string signature, TrapArguments arguments, string result, string provenance) =>
            rows.Add(new TrapRow(13, selector, "BIOS", name, notes, signature, arguments.Text, result, "d0, d1, d2, a0, a1, a2, cc (include/biosbind.h inline asm clobbers)", provenance)
                { StackArguments = arguments.Arguments });

        // ---- XBIOS (trap #14): selectors are the DECIMAL numbers TOS references write --------------
        void Xbios(int selector, string name, string notes, string signature, TrapArguments arguments, string result, string provenance) =>
            rows.Add(new TrapRow(14, selector, "XBIOS", name, notes, signature, arguments.Text, result, "d0, d1, d2, a0, a1, a2, cc (include/xbiosbind.h inline asm clobbers)", provenance)
                { StackArguments = arguments.Arguments });

        // ---- AES (trap #2, d0.w=200/201): opcode in control[0] of the AESPB block ------------------
        void Aes(int selector, string name, string notes, string signature, string arguments, string result, string provenance) =>
            rows.Add(new TrapRow(2, selector, "AES", name, notes, signature, arguments, result, "d2, a0, a1, a2, cc (desk/gembind.c gem() clobbers); d0/d1 are opcode and block pointer", provenance));

        // ---- VDI (trap #2, d0.w=115): function code in contrl[0] of the VDIPB block ----------------
        void Vdi(int selector, string name, string notes, string signature, string arguments, string result, string provenance) =>
            rows.Add(new TrapRow(2, selector, "VDI", name, notes, signature, arguments, result, "d0, d1, d2, a0, a1, a2, cc (aes/gsx2.c gsx2() clobbers)", provenance));

        Aes(200, "aes_call", "AES trap #2 entry (d0.w=200): says opcode in control[0]", "LONG super(WORD cx, AESPB *blkcrys)", "d0.w=200; d1.l=&AESPB {control, global, intin, intout, addrin, addrout}; AES opcode in control[0]", "results through the AESPB arrays; int_out[0]=RET_CODE", "aes/gemdosif.S _aestrap/trapaes; aes/gemsuper.c super() case 200, xif()/crysbind()");
        Aes(201, "aes_call_201", "AES trap #2 entry (d0.w=201, undocumented TOS feature: skips xif)", "LONG super(WORD cx, AESPB *blkcrys)", "d0.w=201; d1.l=&AESPB {control, global, intin, intout, addrin, addrout}; AES opcode in control[0]", "results through the AESPB arrays; int_out[0]=RET_CODE", "aes/gemdosif.S _aestrap compares d0 to #0xC8/#0xC9; aes/gemsuper.c super() case 201");
        Vdi(115, "vdi_call", "VDI trap #2 entry (d0.w=115=$73): function code in contrl[0]", "void vdi_call(VDIPB *pb) /* d0.w=115 */", "d0.w=115; d1.l=&VDIPB {contrl, intin, ptsin, intout, ptsout}; VDI opcode in contrl[0]", "results in intout[]/ptsout[] via VDIPB; contrl[6]=handle", "aes/gsx2.c gsx2(); vdi/vdi_asm.S _GSX_ENTRY; vdi/vdi_main.c screen()");

        Gemdos(0x00, "Pterm0", "terminate process", "void Pterm0(void)", Stack(), "none (terminates the process)", "bdos/proc.h x0term; bdos/bdosmain.c funcs[0x00] (0 param words)");
        Gemdos(0x01, "Cconin", "console input, echo", "long Cconin(void)", Stack(), "d0.l (character)", "bdos/console.h xconin; bdos/bdosmain.c funcs[0x01] (0 param words)");
        Gemdos(0x02, "Cconout", "console output", "long Cconout(short ch)", Stack("ch.w"), "d0.l", "bdos/console.h xconout; bdos/bdosmain.c funcs[0x02] (1 param word)");
        Gemdos(0x03, "Cauxin", "aux input", "long Cauxin(void)", Stack(), "d0.l", "bdos/console.h xauxin; bdos/bdosmain.c funcs[0x03] (0 param words)");
        Gemdos(0x04, "Cauxout", "aux output", "long Cauxout(short ch)", Stack("ch.w"), "d0.l", "bdos/console.h xauxout; bdos/bdosmain.c funcs[0x04] (1 param word)");
        Gemdos(0x05, "Cprnout", "printer output", "long Cprnout(short ch)", Stack("ch.w"), "d0.l", "bdos/console.h xprtout; bdos/bdosmain.c funcs[0x05] (1 param word)");
        Gemdos(0x06, "Crawio", "raw console I/O", "long Crawio(short parm)", Stack("parm.w"), "d0.l", "bdos/console.h xrawio; bdos/bdosmain.c funcs[0x06] (1 param word)");
        Gemdos(0x07, "Crawcin", "raw console input", "long Crawcin(void)", Stack(), "d0.l", "bdos/console.h xrawcin; bdos/bdosmain.c funcs[0x07] (0 param words)");
        Gemdos(0x08, "Cnecin", "console input, no echo", "long Cnecin(void)", Stack(), "d0.l", "bdos/console.h xnecin; bdos/bdosmain.c funcs[0x08] (0 param words)");
        Gemdos(0x09, "Cconws", "console output string", "void Cconws(const char *str)", Stack("str.l"), "none (void; d0 not a result)", "bdos/console.h xconws; bdos/bdosmain.c funcs[0x09] (2 param words)");
        Gemdos(0x0A, "Cconrs", "console input line into buffer", "void Cconrs(char *buf)", Stack("buf.l"), "none (void; d0 not a result)", "bdos/console.h xconrs; bdos/bdosmain.c funcs[0x0A] (2 param words)");
        Gemdos(0x0B, "Cconis", "console input status", "long Cconis(void)", Stack(), "d0.l", "bdos/console.h xconstat; bdos/bdosmain.c funcs[0x0B] (0 param words)");
        Gemdos(0x0E, "Dsetdrv", "select current drive", "long Dsetdrv(short drv)", Stack("drv.w"), "d0.l", "include/bdosbind.h Dsetdrv; bdos/bdosmain.c funcs[0x0E] (1 param word)");
        Gemdos(0x10, "Cconos", "console output status", "long Cconos(void)", Stack(), "d0.l (output ready status)", "bdos/console.c xconostat (Bcostat of the std console handle); bdos/bdosmain.c funcs[0x10] (0 param words, std output 0x81); doc/status.txt 0x10 Cconos");
        Gemdos(0x11, "Cprnos", "printer output status", "long Cprnos(void)", Stack(), "d0.l (printer ready status)", "bdos/console.c xprtostat (Bcostat of the std printer handle); bdos/bdosmain.c funcs[0x11] (0 param words, std printer 0x83); doc/status.txt 0x11 Cprnos");
        Gemdos(0x13, "Cauxos", "aux output status", "long Cauxos(void)", Stack(), "d0.l (aux output ready status)", "bdos/console.c xauxostat (Bcostat of the std aux handle); bdos/bdosmain.c funcs[0x13] (0 param words, std aux 0x82); doc/status.txt 0x13 Cauxos");
        Gemdos(0x15, "Srealloc", "reallocate stack", "long Srealloc(long amount)", Stack("amount.l"), "d0.l", "include/bdosbind.h Srealloc; bdos/bdosmain.c funcs[0x15] (2 param words)");
        Gemdos(0x19, "Dgetdrv", "current drive", "long Dgetdrv(void)", Stack(), "d0.l", "include/bdosbind.h Dgetdrv; bdos/bdosmain.c funcs[0x19] (0 param words)");
        Gemdos(0x1A, "Fsetdta", "set disk transfer address", "long Fsetdta(void *dta)", Stack("dta.l"), "d0.l", "include/bdosbind.h Fsetdta; bdos/bdosmain.c funcs[0x1A] (2 param words)");
        Gemdos(0x20, "Super", "switch user/supervisor status", "long Super(long ptr)", Stack("ptr.l"), "d0.l (old supervisor stack pointer; the inquiry (ptr=1) returns 0 in user mode, -1 in supervisor mode)", "bios/super.h Super macro (move.l ptr,-(sp); move.w #0x20,-(sp); trap #1; addq.l #6,sp); bdos/rwa.S _enter / x20_usr / x20_sup / x20_inq; doc/status.txt 0x20 Super");
        Gemdos(0x2F, "Fgetdta", "get disk transfer address", "long Fgetdta(void)", Stack(), "d0.l (DTA pointer)", "include/bdosbind.h Fgetdta; bdos/bdosmain.c funcs[0x2F] (0 param words)");
        Gemdos(0x30, "Sversion", "TOS version and date", "long Sversion(void)", Stack(), "d0.l", "bdos/bdosmain.c xgetver / funcs[0x30] (0 param words)");
        Gemdos(0x31, "Ptermres", "terminate and stay resident", "long Ptermres(long keeplen, short rc)", Stack("keeplen.l", "rc.w"), "none (does not return)", "bdos/proc.h xtermres; bdos/bdosmain.c funcs[0x31] (3 param words)");
        Gemdos(0x36, "Dfree", "free space on a drive", "long Dfree(long *buf, short drv)", Stack("buf.l", "drv.w"), "d0.l", "include/bdosbind.h Dfree; bdos/bdosmain.c funcs[0x36] (3 param words)");
        Gemdos(0x39, "Dcreate", "create directory", "long Dcreate(const char *path)", Stack("path.l"), "d0.l", "include/bdosbind.h Dcreate; bdos/bdosmain.c funcs[0x39] (2 param words)");
        Gemdos(0x3A, "Ddelete", "delete directory", "long Ddelete(const char *path)", Stack("path.l"), "d0.l", "include/bdosbind.h Ddelete; bdos/bdosmain.c funcs[0x3A] (2 param words)");
        Gemdos(0x3B, "Dsetpath", "set current directory", "long Dsetpath(const char *path)", Stack("path.l"), "d0.l", "include/bdosbind.h Dsetpath; bdos/bdosmain.c funcs[0x3B] (2 param words)");
        Gemdos(0x3C, "Fcreate", "create file", "long Fcreate(const char *fname, short attr)", Stack("fname.l", "attr.w"), "d0.l (handle)", "include/bdosbind.h Fcreate; bdos/bdosmain.c funcs[0x3C] (3 param words)");
        Gemdos(0x3D, "Fopen", "open file", "long Fopen(const char *fname, short mode)", Stack("fname.l", "mode.w"), "d0.l (handle)", "include/bdosbind.h Fopen; bdos/bdosmain.c funcs[0x3D] (3 param words)");
        Gemdos(0x3E, "Fclose", "close file", "long Fclose(short handle)", Stack("handle.w"), "d0.l", "include/bdosbind.h Fclose; bdos/bdosmain.c funcs[0x3E] (1 param word)");
        Gemdos(0x3F, "Fread", "read file", "long Fread(short handle, long count, void *buf)", Stack("handle.w", "count.l", "buf.l"), "d0.l (bytes read)", "include/bdosbind.h Fread; bdos/bdosmain.c funcs[0x3F] (5 param words)");
        Gemdos(0x40, "Fwrite", "write file", "long Fwrite(short handle, long count, const void *buf)", Stack("handle.w", "count.l", "buf.l"), "d0.l (bytes written)", "include/bdosbind.h Fwrite; bdos/bdosmain.c funcs[0x40] (5 param words)");
        Gemdos(0x41, "Fdelete", "delete file", "long Fdelete(const char *fname)", Stack("fname.l"), "d0.l", "include/bdosbind.h Fdelete; bdos/bdosmain.c funcs[0x41] (2 param words)");
        Gemdos(0x42, "Fseek", "seek in file", "long Fseek(long offset, short handle, short seekmode)", Stack("offset.l", "handle.w", "seekmode.w"), "d0.l (new position)", "include/bdosbind.h Fseek; bdos/bdosmain.c funcs[0x42] (4 param words)");
        Gemdos(0x43, "Fattrib", "get/set file attributes", "long Fattrib(const char *filename, short wflag, short attrib)", Stack("filename.l", "wflag.w", "attrib.w"), "d0.l", "include/bdosbind.h Fattrib; bdos/bdosmain.c funcs[0x43] (4 param words)");
        Gemdos(0x44, "Mxalloc", "allocate memory (alt)", "long Mxalloc(long amount, short mode)", Stack("amount.l", "mode.w"), "d0.l (block pointer)", "include/bdosbind.h Mxalloc; bdos/bdosmain.c funcs[0x44] (3 param words)");
        Gemdos(0x45, "Fdup", "duplicate file handle", "long Fdup(short handle)", Stack("handle.w"), "d0.l (new handle)", "bdos/bdosmain.c funcs[0x45] (1 param word, xdup)");
        Gemdos(0x47, "Dgetpath", "get current directory", "long Dgetpath(char *path, short drv)", Stack("path.l", "drv.w"), "d0.l", "include/bdosbind.h Dgetpath; bdos/bdosmain.c funcs[0x47] (3 param words)");
        Gemdos(0x48, "Malloc", "allocate memory", "long Malloc(long number)", Stack("number.l"), "d0.l (block pointer)", "include/bdosbind.h Malloc; bdos/bdosmain.c funcs[0x48] (2 param words)");
        Gemdos(0x49, "Mfree", "free memory", "long Mfree(void *block)", Stack("block.l"), "d0.l", "include/bdosbind.h Mfree; bdos/bdosmain.c funcs[0x49] (2 param words)");
        Gemdos(0x4A, "Mshrink", "shrink memory block", "long Mshrink(void *block, long newsiz)", Stack("0.w", "block.l", "newsiz.l"), "d0.l", "include/bdosbind.h Mshrink (trap1(0x4a, 0, block, newsiz)); bdos/bdosmain.c funcs[0x4A] (5 param words)");
        Gemdos(0x4B, "Pexec", "load and execute program", "long Pexec(short mode, const char *name, const char *cmdline, const char *env)", Stack("mode.w", "name.l", "cmdline.l", "env.l"), "d0.l", "include/bdosbind.h Pexec / trap1_pexec; bdos/bdosmain.c funcs[0x4B] (7 param words)");
        Gemdos(0x4C, "Pterm", "terminate with return code", "void Pterm(short rc)", Stack("rc.w"), "none (does not return)", "bdos/proc.h xterm; bdos/bdosmain.c funcs[0x4C] (1 param word)");
        Gemdos(0x4E, "Fsfirst", "find first matching file", "long Fsfirst(const char *filename, short attr)", Stack("filename.l", "attr.w"), "d0.l", "include/bdosbind.h Fsfirst; bdos/bdosmain.c funcs[0x4E] (3 param words)");
        Gemdos(0x4F, "Fsnext", "find next matching file", "long Fsnext(void)", Stack(), "d0.l", "include/bdosbind.h Fsnext; bdos/bdosmain.c funcs[0x4F] (0 param words)");
        Gemdos(0x56, "Frename", "rename file", "long Frename(const char *oldname, const char *newname)", Stack("0.w", "oldname.l", "newname.l"), "d0.l", "include/bdosbind.h Frename (trap1(0x56, 0, oldname, newname)); bdos/bdosmain.c funcs[0x56] (5 param words)");
        Gemdos(0x57, "Fdatime", "get/set timestamp", "long Fdatime(unsigned short *timeptr, short handle, short wflag)", Stack("timeptr.l", "handle.w", "wflag.w"), "d0.l", "include/bdosbind.h Fdatime; bdos/bdosmain.c funcs[0x57] (4 param words)");

        Bios(0, "Getmpb", "get memory parameter block", "void Getmpb(void *mpb)", Stack("mpb.l"), "none (void; binding return type)", "include/biosbind.h Getmpb; bios/xbios? bios/bios.c");
        Bios(1, "Bconstat", "BIOS console status", "short Bconstat(short dev)", Stack("dev.w"), "d0.w", "include/biosbind.h Bconstat");
        Bios(2, "Bconin", "BIOS console input", "long Bconin(short dev)", Stack("dev.w"), "d0.l", "include/biosbind.h Bconin");
        Bios(3, "Bconout", "BIOS console output", "long Bconout(short dev, short ch)", Stack("dev.w", "ch.w"), "d0.l", "include/biosbind.h Bconout");
        Bios(4, "Rwabs", "read/write disk sectors", "long Rwabs(short rwflag, void *buf, short dev, short recno, short recs, long lrec)", Stack("rwflag.w", "buf.l", "dev.w", "recno.w", "recs.w", "lrec.l"), "d0.l", "include/biosbind.h Rwabs");
        Bios(5, "Setexc", "set exception vector", "long Setexc(short vecnum, long handler)", Stack("vecnum.w", "handler.l"), "d0.l (old handler)", "include/biosbind.h Setexc");
        Bios(6, "Tickcal", "calendar time in ticks", "long Tickcal(void)", Stack(), "d0.l", "include/biosbind.h Tickcal");
        Bios(7, "Getbpb", "get BIOS parameter block", "long Getbpb(short dev)", Stack("dev.w"), "d0.l", "include/biosbind.h Getbpb");
        Bios(8, "Bcostat", "output device status", "long Bcostat(short dev)", Stack("dev.w"), "d0.l", "include/biosbind.h Bcostat");
        Bios(9, "Mediach", "media change status", "long Mediach(short dev)", Stack("dev.w"), "d0.l", "include/biosbind.h Mediach");
        Bios(10, "Drvmap", "drive bitmap", "long Drvmap(void)", Stack(), "d0.l", "include/biosbind.h Drvmap");
        Bios(11, "Kbshift", "keyboard shift state", "long Kbshift(short mode)", Stack("mode.w"), "d0.l", "include/biosbind.h Kbshift");

        Xbios(0, "Initmous", "initialize mouse", "void Initmous(short type, void *param, void (*vec)(void))", Stack("type.w", "param.l", "vec.l"), "none (void; binding return type)", "include/xbiosbind.h Initmous; bios/mouse.h Initmous");
        Xbios(1, "Ssbrk", "set stack/break", "long Ssbrk(short amount)", Stack("amount.w"), "d0.l", "include/xbiosbind.h Ssbrk (EmuTOS marks xbios_1 unimplemented)");
        Xbios(2, "Physbase", "physical screen base", "long Physbase(void)", Stack(), "d0.l (address)", "include/xbiosbind.h Physbase; bios/screen.h");
        Xbios(3, "Logbase", "logical screen base", "long Logbase(void)", Stack(), "d0.l (address)", "include/xbiosbind.h Logbase; bios/screen.h");
        Xbios(4, "Getrez", "screen resolution", "short Getrez(void)", Stack(), "d0.w", "include/xbiosbind.h Getrez; bios/screen.h");
        Xbios(5, "Setscreen", "set screen", "void Setscreen(long logloc, long physloc, short rez, short mode)", Stack("logloc.l", "physloc.l", "rez.w", "mode.w"), "none (void; binding return type)", "include/xbiosbind.h Setscreen; bios/screen.c setscreen()");
        Xbios(6, "Setpalette", "set palette", "void Setpalette(long palette)", Stack("palette.l"), "none (void; binding return type)", "include/xbiosbind.h Setpalette");
        Xbios(7, "Setcolor", "set colour", "short Setcolor(short index, short color)", Stack("index.w", "color.w"), "d0.w", "include/xbiosbind.h Setcolor");
        Xbios(8, "Floprd", "floppy read", "short Floprd(void *buf, long filler, short devno, short sectno, short trackno, short sideno, short count)", Stack("buf.l", "filler.l", "devno.w", "sectno.w", "trackno.w", "sideno.w", "count.w"), "d0.w", "include/xbiosbind.h Floprd; bios/xbios.c xbios_8");
        Xbios(9, "Flopwr", "floppy write", "short Flopwr(void *buf, long filler, short devno, short sectno, short trackno, short sideno, short count)", Stack("buf.l", "filler.l", "devno.w", "sectno.w", "trackno.w", "sideno.w", "count.w"), "d0.w", "include/xbiosbind.h Flopwr; bios/xbios.c xbios_9");
        Xbios(10, "Flopfmt", "floppy format", "short Flopfmt(void *buf, long filler, short devno, short sectno, short trackno, short sideno, short count, long interlv, short skew)", Stack("buf.l", "filler.l", "devno.w", "sectno.w", "trackno.w", "sideno.w", "count.w", "interlv.l", "skew.w"), "d0.w", "include/xbiosbind.h Flopfmt; bios/xbios.c xbios_a");
        Xbios(12, "Midiws", "MIDI write string", "void Midiws(short count, const void *data)", Stack("count.w", "data.l"), "none (void; binding return type)", "include/xbiosbind.h Midiws");
        Xbios(13, "Mfpint", "set MFP interrupt", "void Mfpint(short num, long vector)", Stack("num.w", "vector.l"), "none (void; binding return type)", "include/xbiosbind.h Mfpint; bios/mfp.c mfpint()");
        Xbios(14, "Iorec", "I/O record", "long Iorec(short dev)", Stack("dev.w"), "d0.l (pointer to I/O record)", "include/xbiosbind.h Iorec");
        Xbios(15, "Rsconf", "RS232 configuration", "void Rsconf(short baud, short ctrl, short ucr, short rsr, short tsr, short scr)", Stack("baud.w", "ctrl.w", "ucr.w", "rsr.w", "tsr.w", "scr.w"), "none (void; binding return type)", "include/xbiosbind.h Rsconf; bios/xbios.c rsconf()");
        Xbios(16, "Keytbl", "keyboard translation table", "long Keytbl(long unshift, long shift, long capslock)", Stack("unshift.l", "shift.l", "capslock.l"), "d0.l (keytab pointer)", "include/xbiosbind.h Keytbl");
        Xbios(17, "Random", "random number", "long Random(void)", Stack(), "d0.l", "include/xbiosbind.h Random; bios/xbios.c random()");
        Xbios(18, "Protobt", "prototype boot sector", "void Protobt(void *buf, long serialno, short disktype, short execflag)", Stack("buf.l", "serialno.l", "disktype.w", "execflag.w"), "none (void; binding return type)", "include/xbiosbind.h Protobt; bios/xbios.c xbios_12");
        Xbios(19, "Flopver", "floppy verify", "short Flopver(void *buf, long filler, short devno, short sectno, short trackno, short sideno, short count)", Stack("buf.l", "filler.l", "devno.w", "sectno.w", "trackno.w", "sideno.w", "count.w"), "d0.w", "include/xbiosbind.h Flopver; bios/xbios.c xbios_13");
        Xbios(20, "Scrdmp", "screen dump", "void Scrdmp(void)", Stack(), "none (void; binding return type)", "include/xbiosbind.h Scrdmp");
        Xbios(21, "Cursconf", "cursor configuration", "short Cursconf(short func, short rate)", Stack("func.w", "rate.w"), "d0.w", "include/xbiosbind.h Cursconf");
        Xbios(22, "Settime", "set time", "void Settime(long time)", Stack("time.l"), "none (void; binding return type)", "include/xbiosbind.h Settime");
        Xbios(23, "Gettime", "get time", "long Gettime(void)", Stack(), "d0.l", "include/xbiosbind.h Gettime");
        Xbios(24, "Bioskeys", "reset keyboard tables", "void Bioskeys(void)", Stack(), "none (void; binding return type)", "include/xbiosbind.h Bioskeys");
        Xbios(25, "Ikbdws", "send bytes to IKBD", "void Ikbdws(short count, const void *data)", Stack("count.w", "data.l"), "none (void; binding return type)", "include/xbiosbind.h Ikbdws");
        Xbios(26, "Jdisint", "disable MFP interrupt", "void Jdisint(short num)", Stack("num.w"), "none (void; binding return type)", "include/xbiosbind.h Jdisint");
        Xbios(27, "Jenabint", "enable MFP interrupt", "void Jenabint(short num)", Stack("num.w"), "none (void; binding return type)", "include/xbiosbind.h Jenabint");
        Xbios(28, "Giaccess", "read/write YM2149 register", "short Giaccess(short val, short reg)", Stack("val.w", "reg.w"), "d0.w", "include/xbiosbind.h Giaccess");
        Xbios(29, "Offgibit", "clear GPIP bit", "void Offgibit(short bit)", Stack("bit.w"), "none (void; binding return type)", "include/xbiosbind.h Offgibit");
        Xbios(30, "Ongibit", "set GPIP bit", "void Ongibit(short bit)", Stack("bit.w"), "none (void; binding return type)", "include/xbiosbind.h Ongibit");
        Xbios(31, "Xbtimer", "start MFP timer", "void Xbtimer(short timer, short control, short data, long vector)", Stack("timer.w", "control.w", "data.w", "vector.l"), "none (void; binding return type)", "include/xbiosbind.h Xbtimer; bios/mfp.c xbtimer()");
        Xbios(32, "Dosound", "start YM sound string", "void Dosound(long table)", Stack("table.l"), "none (void; binding return type)", "include/xbiosbind.h Dosound");
        Xbios(33, "Setprt", "set printer", "short Setprt(short prt)", Stack("prt.w"), "d0.w", "include/xbiosbind.h Setprt");
        Xbios(34, "Kbdvbase", "keyboard vector base", "long Kbdvbase(void)", Stack(), "d0.l (address)", "include/xbiosbind.h Kbdvbase");
        Xbios(35, "Kbrate", "key repeat rate", "short Kbrate(short initial, short repeat)", Stack("initial.w", "repeat.w"), "d0.w", "include/xbiosbind.h Kbrate");
        Xbios(36, "Prtblk", "print block", "void Prtblk(void)", Stack(), "none (void; binding return type)", "include/xbiosbind.h Prtblk");
        Xbios(37, "Vsync", "wait for vertical sync", "void Vsync(void)", Stack(), "none (void; binding return type)", "include/xbiosbind.h Vsync");
        Xbios(38, "Supexec", "supervisor execute", "long Supexec(long func)", Stack("func.l"), "d0.l", "include/xbiosbind.h Supexec");
        Xbios(39, "Puntaes", "reset AES", "void Puntaes(void)", Stack(), "none (void; binding return type)", "include/xbiosbind.h Puntaes");
        Xbios(64, "Blitmode", "blitter mode (STE)", "short Blitmode(short mode)", Stack("mode.w"), "d0.w (old mode)", "include/xbiosbind.h Blitmode");
        Xbios(81, "EgetShift", "get shift state (STE)", "short EgetShift(void)", Stack(), "d0.w", "include/xbiosbind.h EgetShift");
        Xbios(83, "EsetColor", "set STE colour", "short EsetColor(short index, short colour)", Stack("index.w", "colour.w"), "d0.w", "include/xbiosbind.h EsetColor");
        Xbios(88, "VsetMode", "set video mode (STE)", "short VsetMode(short mode)", Stack("mode.w"), "d0.w", "include/xbiosbind.h VsetMode");
        Xbios(89, "VgetMonitor", "video monitor (STE)", "short VgetMonitor(void)", Stack(), "d0.w", "include/xbiosbind.h VgetMonitor");
        Xbios(91, "VgetSize", "screen size (STE)", "long VgetSize(short rez)", Stack("rez.w"), "d0.l", "include/xbiosbind.h VgetSize");
        Xbios(93, "VsetRGB", "set STE RGB", "void VsetRGB(short index, short count, const long *rgb)", Stack("index.w", "count.w", "rgb.l"), "none (void; binding return type)", "include/xbiosbind.h VsetRGB");
        Xbios(94, "VgetRGB", "get STE RGB", "void VgetRGB(short index, short count, long *rgb)", Stack("index.w", "count.w", "rgb.l"), "none (void; binding return type)", "include/xbiosbind.h VgetRGB");

        Aes(10, "appl_init", "AES application init", "short appl_init(void)", "control[0]=10 (APPL_INIT); no int_in or addr_in", "int_out[0] (RET_CODE); global[] set: AP_VERSION, AP_COUNT, AP_ID, AP_PRIVATE, AP_PTREE; int_out[1]=AP_GLSIZE", "include/aesdefs.h APPL_INIT; aes/gemsuper.c crysbind case APPL_INIT");
        Aes(11, "appl_read", "AES read", "short appl_read(short rwid, short length, void *pbuff)", "control[0]=11; int_in[0]=AP_RWID, int_in[1]=AP_LENGTH; addr_in[0]=AP_PBUFF", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h APPL_READ; aes/gemsuper.c crysbind case APPL_READ");
        Aes(12, "appl_write", "AES write", "short appl_write(short rwid, short length, const void *pbuff)", "control[0]=12; int_in[0]=AP_RWID, int_in[1]=AP_LENGTH; addr_in[0]=AP_PBUFF", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h APPL_WRITE; aes/gemsuper.c crysbind case APPL_WRITE");
        Aes(13, "appl_find", "AES find application", "short appl_find(const char *pname)", "control[0]=13; addr_in[0]=AP_PNAME", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h APPL_FIND; aes/gemsuper.c crysbind case APPL_FIND");
        Aes(14, "appl_tplay", "AES play input", "void appl_tplay(const void *tbuffer, short tlength, short tscale)", "control[0]=14; addr_in[0]=AP_TBUFFER; int_in[0]=AP_TLENGTH, int_in[1]=AP_TSCALE", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h APPL_TPLAY; aes/gemsuper.c crysbind case APPL_TPLAY");
        Aes(15, "appl_trecord", "AES record input", "short appl_trecord(void *tbuffer, short tlength)", "control[0]=15; addr_in[0]=AP_TBUFFER; int_in[0]=AP_TLENGTH", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h APPL_TRECORD; aes/gemsuper.c crysbind case APPL_TRECORD");
        Aes(17, "appl_yield", "AES yield", "void appl_yield(void)", "control[0]=17; no arguments", "none (calls dsptch())", "include/aesdefs.h APPL_YIELD; aes/gemsuper.c crysbind case APPL_YIELD");
        Aes(19, "appl_exit", "AES application exit", "void appl_exit(void)", "control[0]=19; no arguments", "none (void)", "include/aesdefs.h APPL_EXIT; aes/gemsuper.c crysbind case APPL_EXIT");
        Aes(20, "evnt_keybd", "AES keyboard event", "short evnt_keybd(void)", "control[0]=20; no arguments", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h EVNT_KEYBD; aes/gemsuper.c crysbind case EVNT_KEYBD");
        Aes(21, "evnt_button", "AES button event", "short evnt_button(short clicks, short mask, short state, short *mx, short *my, short *mb, short *ks)", "control[0]=21; int_in[0]=B_CLICKS, int_in[1]=B_MASK, int_in[2]=B_STATE", "int_out[0]=RET_CODE; int_out[1..4]=EV_MX, EV_MY, EV_MB, EV_KS", "include/aesdefs.h EVNT_BUTTON; aes/gemsuper.c crysbind case EVNT_BUTTON");
        Aes(22, "evnt_mouse", "AES mouse event", "short evnt_mouse(short flags, short x, short y, short width, short height, short *mx, short *my, short *mb, short *ks)", "control[0]=22; int_in[0]=MO_FLAGS, int_in[1..4]=MO_X, MO_Y, MO_WIDTH, MO_HEIGHT", "int_out[0]=RET_CODE; int_out[1..4]=EV_MX, EV_MY, EV_MB, EV_KS", "include/aesdefs.h EVNT_MOUSE; aes/gemsuper.c crysbind case EVNT_MOUSE");
        Aes(23, "evnt_mesag", "AES message event", "short evnt_mesag(short *pbuff)", "control[0]=23; addr_in[0]=ME_PBUFF", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h EVNT_MESAG; aes/gemsuper.c crysbind case EVNT_MESAG");
        Aes(24, "evnt_timer", "AES timer event", "short evnt_timer(short locount, short hicut)", "control[0]=24; int_in[0]=T_LOCOUNT, int_in[1]=T_HICOUNT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h EVNT_TIMER; aes/gemsuper.c crysbind case EVNT_TIMER");
        Aes(25, "evnt_multi", "AES multi event wait", "short evnt_multi(short flags, short clicks, short mask, short state, short m1flags, short m1x, short m1y, short m1w, short m1h, short m2flags, short m2x, short m2y, short m2w, short m2h, short locount, short hicut, short *pbuff)", "control[0]=25; int_in[0]=MU_FLAGS, int_in[1..3]=MB_CLICKS, MB_MASK, MB_STATE, int_in[4..8]=MMO1_FLAGS, MMO1_X, MMO1_Y, MMO1_WIDTH, MMO1_HEIGHT, int_in[9..13]=MMO2_FLAGS..MMO2_HEIGHT, int_in[14]=MT_LOCOUNT, int_in[15]=MT_HICOUNT; addr_in[0]=MME_PBUFF", "int_out[0]=event flags; int_out[1..6]=EV_MX, EV_MY, EV_MB, EV_KS, EV_KRET, EV_BRET", "include/aesdefs.h EVNT_MULTI; aes/gemsuper.c crysbind case EVNT_MULTI");
        Aes(26, "evnt_dclick", "AES double-click rate", "short evnt_dclick(short rate, short setit)", "control[0]=26; int_in[0]=EV_DCRATE, int_in[1]=EV_DCSETIT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h EVNT_DCLICK; aes/gemsuper.c crysbind case EVNT_DCLICK");
        Aes(30, "menu_bar", "AES menu bar", "void menu_bar(short show)", "control[0]=30; int_in[0]=SHOW_IT; addr_in[0]=MM_ITREE", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_BAR; aes/gemsuper.c crysbind case MENU_BAR");
        Aes(31, "menu_icheck", "AES menu check", "short menu_icheck(void *tree, short itemnum, short checkit)", "control[0]=31; addr_in[0]=MM_ITREE; int_in[0]=ITEM_NUM, int_in[1]=CHECK_IT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_ICHECK; aes/gemsuper.c crysbind case MENU_ICHECK");
        Aes(32, "menu_ienable", "AES menu enable", "short menu_ienable(void *tree, short itemnum, short enableit)", "control[0]=32; addr_in[0]=MM_ITREE; int_in[0]=ITEM_NUM, int_in[1]=ENABLE_IT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_IENABLE; aes/gemsuper.c crysbind case MENU_IENABLE");
        Aes(33, "menu_tnormal", "AES menu normal", "short menu_tnormal(void *tree, short titlenum, short normalit)", "control[0]=33; addr_in[0]=MM_ITREE; int_in[0]=TITLE_NUM, int_in[1]=NORMAL_IT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_TNORMAL; aes/gemsuper.c crysbind case MENU_TNORMAL");
        Aes(34, "menu_text", "AES menu text", "void menu_text(void *tree, short itemnum, const char *text)", "control[0]=34; addr_in[0]=MM_ITREE, addr_in[1]=MM_PTEXT; int_in[0]=ITEM_NUM", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_TEXT; aes/gemsuper.c crysbind case MENU_TEXT");
        Aes(35, "menu_register", "AES menu register", "short menu_register(short pid, const char *pstr)", "control[0]=35; int_in[0]=MM_PID; addr_in[0]=MM_PSTR", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h MENU_REGISTER; aes/gemsuper.c crysbind case MENU_REGISTER");
        Aes(40, "objc_add", "AES add object", "void objc_add(void *tree, short parent, short child)", "control[0]=40; addr_in[0]=OB_TREE; int_in[0]=OB_PARENT, int_in[1]=OB_CHILD", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_ADD; aes/gemsuper.c crysbind case OBJC_ADD");
        Aes(41, "objc_delete", "AES delete object", "short objc_delete(void *tree, short delob)", "control[0]=41; addr_in[0]=OB_TREE; int_in[0]=OB_DELOB", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_DELETE; aes/gemsuper.c crysbind case OBJC_DELETE");
        Aes(42, "objc_draw", "AES draw object", "void objc_draw(void *tree, short drawob, short depth, short xclip, short yclip, short wclip, short hclip)", "control[0]=42; addr_in[0]=OB_TREE; int_in[0]=OB_DRAWOB, int_in[1]=OB_DEPTH, int_in[2..5]=OB_XCLIP, OB_YCLIP, OB_WCLIP, OB_HCLIP", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_DRAW; aes/gemsuper.c crysbind case OBJC_DRAW");
        Aes(43, "objc_find", "AES find object", "short objc_find(void *tree, short startob, short depth, short mx, short my)", "control[0]=43; addr_in[0]=OB_TREE; int_in[0]=OB_STARTOB, int_in[1]=OB_DEPTH, int_in[2]=OB_MX, int_in[3]=OB_MY", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_FIND; aes/gemsuper.c crysbind case OBJC_FIND");
        Aes(44, "objc_offset", "AES object offset", "void objc_offset(void *tree, short obj, short *xoff, short *yoff)", "control[0]=44; addr_in[0]=OB_TREE; int_in[0]=OB_OBJ", "int_out[1]=OB_XOFF, int_out[2]=OB_YOFF", "include/aesdefs.h OBJC_OFFSET; aes/gemsuper.c crysbind case OBJC_OFFSET");
        Aes(45, "objc_order", "AES object order", "short objc_order(void *tree, short obj, short newpos)", "control[0]=45; addr_in[0]=OB_TREE; int_in[0]=OB_OBJ, int_in[1]=OB_NEWPOS", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_ORDER; aes/gemsuper.c crysbind case OBJC_ORDER");
        Aes(46, "objc_edit", "AES edit object", "short objc_edit(void *tree, short obj, short char, short idx, short kind, short *odx)", "control[0]=46; addr_in[0]=OB_TREE; int_in[0]=OB_OBJ, int_in[1]=OB_CHAR, int_in[2]=OB_IDX, int_in[3]=OB_KIND", "int_out[0]=RET_CODE; int_out[1]=OB_ODX", "include/aesdefs.h OBJC_EDIT; aes/gemsuper.c crysbind case OBJC_EDIT");
        Aes(47, "objc_change", "AES change object", "short objc_change(void *tree, short drawob, short depth, short xclip, short yclip, short wclip, short hclip, short newstate, short redraw)", "control[0]=47; addr_in[0]=OB_TREE; int_in[0]=OB_DRAWOB, int_in[1]=OB_DEPTH, int_in[2..5]=OB_XCLIP..OB_HCLIP, int_in[6]=OB_NEWSTATE, int_in[7]=OB_REDRAW", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h OBJC_CHANGE; aes/gemsuper.c crysbind case OBJC_CHANGE");
        Aes(50, "form_do", "AES form dialog", "short form_do(void *form, short start)", "control[0]=50; addr_in[0]=FM_FORM; int_in[0]=FM_START", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h FORM_DO; aes/gemsuper.c crysbind case FORM_DO");
        Aes(51, "form_dial", "AES form dialog box", "void form_dial(short type, short ix, short iy, short iw, short ih, short x, short y, short w, short h)", "control[0]=51; int_in[0]=FM_TYPE, int_in[1..4]=FM_IX, FM_IY, FM_IW, FM_IH, int_in[5..8]=FM_X, FM_Y, FM_W, FM_H", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h FORM_DIAL; aes/gemsuper.c crysbind case FORM_DIAL");
        Aes(52, "form_alert", "AES alert box", "short form_alert(short defbut, const char *astring)", "control[0]=52; int_in[0]=FM_DEFBUT; addr_in[0]=FM_ASTRING", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h FORM_ALERT; aes/gemsuper.c crysbind case FORM_ALERT");
        Aes(70, "graf_rubberbox", "AES rubber box", "void graf_rubberbox(short x, short y, short w, short h, short *wout, short *hout)", "control[0]=70; int_in[0..3]=GR_I1, GR_I2, GR_I3, GR_I4", "int_out[1]=GR_O1, int_out[2]=GR_O2", "include/aesdefs.h GRAF_RUBBOX; aes/gemsuper.c crysbind case GRAF_RUBBOX");
        Aes(71, "graf_dragbox", "AES drag box", "void graf_dragbox(short x, short y, short w, short h, const short *src, short *xout, short *yout)", "control[0]=71; int_in[0..3]=GR_I1..GR_I4; int_in[4..7]=GRECT GR_I5 (x, y, w, h)", "int_out[1]=GR_O1, int_out[2]=GR_O2", "include/aesdefs.h GRAF_DRAGBOX; aes/gemsuper.c crysbind case GRAF_DRAGBOX");
        Aes(72, "graf_movebox", "AES move box", "void graf_movebox(short x, short y, short w, short h, short dx, short dy)", "control[0]=72; int_in[0..5]=GR_I1..GR_I6", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_MBOX; aes/gemsuper.c crysbind case GRAF_MBOX");
        Aes(73, "graf_growbox", "AES grow box", "void graf_growbox(const short *start, const short *end)", "control[0]=73; int_in[0..3]=GRECT GR_I1 (x, y, w, h); int_in[4..7]=GRECT GR_I5 (x, y, w, h)", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_GROWBOX; aes/gemsuper.c crysbind case GRAF_GROWBOX");
        Aes(74, "graf_shrinkbox", "AES shrink box", "void graf_shrinkbox(const short *start, const short *end)", "control[0]=74; int_in[0..3]=GRECT GR_I1 (x, y, w, h); int_in[4..7]=GRECT GR_I5 (x, y, w, h)", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_SHRINKBOX; aes/gemsuper.c crysbind case GRAF_SHRINKBOX");
        Aes(75, "graf_watchbox", "AES watch box", "short graf_watchbox(void *tree, short obj, short instate, short outstate)", "control[0]=75; addr_in[0]=GR_TREE; int_in[0]=GR_OBJ, int_in[1]=GR_INSTATE, int_in[2]=GR_OUTSTATE", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_WATCHBOX; aes/gemsuper.c crysbind case GRAF_WATCHBOX");
        Aes(76, "graf_slidebox", "AES slide box", "short graf_slidebox(void *tree, short parent, short obj, short isvert)", "control[0]=76; addr_in[0]=GR_TREE; int_in[0]=GR_PARENT, int_in[1]=GR_OBJ, int_in[2]=GR_ISVERT", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_SLIDEBOX; aes/gemsuper.c crysbind case GRAF_SLIDEBOX");
        Aes(77, "graf_handle", "AES handle", "void graf_handle(short *wchar, short *hchar, short *wbox, short *hbox)", "control[0]=77; no inputs", "int_out[1..4]=GR_WCHAR, GR_HCHAR, GR_WBOX, GR_HBOX", "include/aesdefs.h GRAF_HANDLE; aes/gemsuper.c crysbind case GRAF_HANDLE");
        Aes(78, "graf_mouse", "AES mouse form", "void graf_mouse(short number, const void *form)", "control[0]=78; int_in[0]=GR_MNUMBER; addr_in[0]=GR_MADDR", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h GRAF_MOUSE; aes/gemsuper.c crysbind case GRAF_MOUSE");
        Aes(79, "graf_mkstate", "AES mouse/key state", "void graf_mkstate(short *mx, short *my, short *mstate, short *kstate)", "control[0]=79; no inputs", "int_out[1..4]=GR_MX, GR_MY, GR_MSTATE, GR_KSTATE", "include/aesdefs.h GRAF_MKSTATE; aes/gemsuper.c crysbind case GRAF_MKSTATE");
        Aes(100, "wind_create", "AES create window", "short wind_create(short kind, short x, short y, short w, short h)", "control[0]=100; int_in[0]=WM_KIND, int_in[1..4]=WM_WX, WM_WY, WM_WW, WM_WH", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h WIND_CREATE; aes/gemsuper.c crysbind case WIND_CREATE");
        Aes(101, "wind_open", "AES open window", "short wind_open(short handle, short x, short y, short w, short h)", "control[0]=101; int_in[0]=WM_HANDLE, int_in[1..4]=WM_WX, WM_WY, WM_WW, WM_WH", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h WIND_OPEN; aes/gemsuper.c crysbind case WIND_OPEN");
        Aes(102, "wind_close", "AES close window", "short wind_close(short handle)", "control[0]=102; int_in[0]=WM_HANDLE", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h WIND_CLOSE; aes/gemsuper.c crysbind case WIND_CLOSE");
        Aes(103, "wind_delete", "AES delete window", "short wind_delete(short handle)", "control[0]=103; int_in[0]=WM_HANDLE", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h WIND_DELETE; aes/gemsuper.c crysbind case WIND_DELETE");
        Aes(104, "wind_get", "AES get window", "short wind_get(short handle, short field, short *ox, short *oy, short *ow, short *oh)", "control[0]=104; int_in[0]=WM_HANDLE, int_in[1]=WM_WFIELD", "int_out[0]=RET_CODE; int_out[1..4]=WM_OX, WM_OY, WM_OW, WM_OH", "include/aesdefs.h WIND_GET; aes/gemsuper.c crysbind case WIND_GET");
        Aes(105, "wind_set", "AES set window", "short wind_set(short handle, short field, short ix, short iy, short iw, short ih)", "control[0]=105; int_in[0]=WM_HANDLE, int_in[1]=WM_WFIELD, int_in[2..5]=WM_IX, WM_IY, WM_IW, WM_IH (or addr_in[0]=WM_IOTITLE for WF_NAME/WF_INFO)", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h WIND_SET; aes/gemsuper.c crysbind case WIND_SET");
        Aes(110, "rsrc_load", "AES load resource", "short rsrc_load(const char *fname)", "control[0]=110; addr_in[0]=RS_PFNAME", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h RSRC_LOAD; aes/gemsuper.c crysbind case RSRC_LOAD");
        Aes(111, "rsrc_free", "AES free resource", "short rsrc_free(void)", "control[0]=111; no arguments", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h RSRC_FREE; aes/gemsuper.c crysbind case RSRC_FREE");
        Aes(112, "rsrc_gaddr", "AES resource address", "short rsrc_gaddr(short type, short index)", "control[0]=112; int_in[0]=RS_TYPE, int_in[1]=RS_INDEX", "int_out[0]=RET_CODE; addr_out[0]=RS_OUTADDR (ad_rso)", "include/aesdefs.h RSRC_GADDR; aes/gemsuper.c crysbind case RSRC_GADDR");
        Aes(113, "rsrc_saddr", "AES set resource address", "short rsrc_saddr(short type, short index, const void *addr)", "control[0]=113; int_in[0]=RS_TYPE, int_in[1]=RS_INDEX; addr_in[0]=RS_INADDR", "int_out[0] (RET_CODE) via GEMBLK", "include/aesdefs.h RSRC_SADDR; aes/gemsuper.c crysbind case RSRC_SADDR");

        Vdi(1, "v_opnwk", "VDI open workstation", "void v_opnwk(short devid, short *handle)", "contrl[0]=1; int_in[0]=device id (mode+2 selects a resolution); out: contrl[6]=handle, intout/ptsout = work_out parameters", "contrl[6]=handle; intout[]/ptsout[] = workstation parameters", "vdi/vdi_defs.h opcode 1; vdi/vdi_control.c vdi_v_opnwk");
        Vdi(2, "v_clswk", "VDI close workstation", "void v_clswk(void)", "contrl[0]=2; no arguments", "no return value", "vdi/vdi_defs.h opcode 2; vdi/vdi_control.c vdi_v_clswk");
        Vdi(3, "v_clrwk", "VDI clear workstation", "void v_clrwk(void)", "contrl[0]=3; no arguments", "no return value", "vdi/vdi_defs.h opcode 3; vdi/vdi_control.c vdi_v_clrwk");
        Vdi(5, "v_escape", "VDI escape", "void v_escape(short code, ...)", "contrl[0]=5; contrl[5]=escape sub-function; intin/intout per sub-function", "per sub-function (vdi/vdi_esc.c esctbl)", "vdi/vdi_defs.h opcode 5; vdi/vdi_esc.c vdi_v_escape");
        Vdi(6, "v_pline", "VDI polyline", "void v_pline(short n, const short *xy)", "contrl[0]=6; contrl[1]=n (number of ptsin pairs = vertices); ptsin[0..2n-1]=x,y", "no return value", "vdi/vdi_defs.h opcode 6; vdi/vdi_line.c vdi_v_pline (count = CONTRL[1])");
        Vdi(7, "v_pmarker", "VDI polymarker", "void v_pmarker(short n, const short *xy)", "contrl[0]=7; contrl[1]=n (number of ptsin pairs); ptsin[0..2n-1]=x,y", "no return value", "vdi/vdi_defs.h opcode 7; vdi/vdi_marker.c vdi_v_pmarker");
        Vdi(8, "v_gtext", "VDI graphic text", "void v_gtext(short x, short y, const char *str)", "contrl[0]=8; contrl[3]=N_INTIN (string length in words); ptsin[0..1]=x,y; intin[]=packed string", "no return value", "vdi/vdi_defs.h opcode 8; vdi/vdi_text.c vdi_v_gtext (output_text(CONTRL[3], INTIN))");
        Vdi(9, "v_fillarea", "VDI filled area", "void v_fillarea(short n, const short *xy)", "contrl[0]=9; contrl[1]=n (number of ptsin pairs); ptsin[0..2n-1]=x,y", "no return value", "vdi/vdi_defs.h opcode 9; vdi/vdi_fill.c vdi_v_fillarea (count = CONTRL[1])");
        Vdi(11, "v_gdp", "VDI generalised drawing", "void v_gdp(short sub, ...)", "contrl[0]=11; contrl[5]=sub-function (1 bar, 2 arc, 3 pie, 4 circle, 5 ellipse, 6 elliptical arc, 7 rounded box, 8 filled rounded box, 9 justify); ptsin/intin per sub-function", "per sub-function", "vdi/vdi_defs.h opcode 11; vdi/vdi_gdp.c vdi_v_gdp");
        Vdi(12, "vst_height", "VDI text height", "void vst_height(short height, short *charw, short *charh, short *cellw, short *cellh)", "contrl[0]=12; requested height read at ptsin[1]; out: ptsout = char/cell metrics", "ptsout[] = character/cell metrics; contrl[2]=2 ptsout", "vdi/vdi_defs.h opcode 12; vdi/vdi_text.c vdi_vst_height (test_height = PTSIN[1])");
        Vdi(13, "vst_rotation", "VDI text rotation", "void vst_rotation(short angle)", "contrl[0]=13; intin[0]=angle in tenths of a degree (0..3599)", "intout[0]=clamped rotation 0/900/1800/2700/3600", "vdi/vdi_defs.h opcode 13; vdi/vdi_text.c vdi_vst_rotation");
        Vdi(14, "vs_color", "VDI set colour", "void vs_color(short index, short r, short g, short b)", "contrl[0]=14; intin[0]=colour index, intin[1..3]=red, green, blue (0..1000)", "no return value", "vdi/vdi_defs.h opcode 14; vdi/vdi_col.c vdi_vs_color");
        Vdi(15, "vsl_type", "VDI line type", "void vsl_type(short style)", "contrl[0]=15; intin[0]=line style 1..7", "intout[0]=accepted style", "vdi/vdi_defs.h opcode 15; vdi/vdi_line.c vdi_vsl_type");
        Vdi(16, "vsl_width", "VDI line width", "void vsl_width(short width)", "contrl[0]=16; width read at ptsin[0]", "ptsout[0]=accepted width (odd, clamped), ptsout[1]=0", "vdi/vdi_defs.h opcode 16; vdi/vdi_line.c vdi_vsl_width (w = PTSIN[0])");
        Vdi(17, "vsl_color", "VDI line colour", "void vsl_color(short index)", "contrl[0]=17; intin[0]=colour index", "intout[0]=validated colour index", "vdi/vdi_defs.h opcode 17 (was misnamed vsl_height); vdi/vdi_line.c vdi_vsl_color");
        Vdi(18, "vsm_type", "VDI marker type", "void vsm_type(short style)", "contrl[0]=18; intin[0]=marker type 1..6", "intout[0]=accepted marker type", "vdi/vdi_defs.h opcode 18 (was misnamed vsin_mode); vdi/vdi_marker.c vdi_vsm_type");
        Vdi(33, "vsin_mode", "VDI input mode", "void vsin_mode(short device, short mode)", "contrl[0]=33; intin[0]=device (1 locator, 2 valuator, 3 choice, 4 string); intin[1]=mode", "intout[0]=accepted mode", "vdi/vdi_defs.h opcode 33; vdi/vdi_input.c vdi_vsin_mode");

        return rows.ToImmutable();
    }
}
