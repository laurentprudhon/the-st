using System.Collections.Immutable;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One TOS trap selector row: the trap number, its selector, its family name and notes.</summary>
/// <remarks>
/// The selector is stored as the number the TOS references write: GEMDOS's pushed word is
/// hexadecimal ($3F Fread), BIOS's small function number is hexadecimal, XBIOS's function number is
/// decimal (20 = Scrdmp), and AES/VDI's opcode is the number in <c>d0.w</c>. Formatting to hex happens
/// only at output — copying a decimal XBIOS number as a hex selector is the study's named trap (§5.3).
/// </remarks>
public sealed record TrapRow(int Trap, int Selector, string Family, string Name, string Notes);

/// <summary>The immutable trap-selector vocabulary: pure data and lookup, no logic.</summary>
public static class TrapTable
{
    public static readonly ImmutableArray<TrapRow> Rows = Build();

    public static TrapRow? Find(int trap, int selector)
    {
        foreach (TrapRow row in Rows)
        {
            if (row.Trap == trap && row.Selector == selector)
            {
                return row;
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

    static ImmutableArray<TrapRow> Build()
    {
        var rows = ImmutableArray.CreateBuilder<TrapRow>();

        // ---- GEMDOS (trap #1): selector pushed as a word before the trap -----------------------
        void Gemdos(int selector, string name, string notes = "") =>
            rows.Add(new TrapRow(1, selector, "GEMDOS", name, notes));

        Gemdos(0x00, "Pterm0", "terminate process");
        Gemdos(0x01, "Cconin", "console input, echo");
        Gemdos(0x02, "Cconout", "console output");
        Gemdos(0x03, "Cauxin", "aux input");
        Gemdos(0x04, "Cauxout", "aux output");
        Gemdos(0x05, "Cprnout", "printer output");
        Gemdos(0x06, "Crawio", "raw console I/O");
        Gemdos(0x07, "Crawcin", "raw console input");
        Gemdos(0x08, "Cnecin", "console input, no echo");
        Gemdos(0x09, "Cconws", "console output string");
        Gemdos(0x0A, "Cconrs", "console input line into buffer");
        Gemdos(0x0B, "Cconis", "console input status");
        Gemdos(0x0E, "Dsetdrv", "select current drive");
        Gemdos(0x15, "Srealloc", "reallocate stack");
        Gemdos(0x19, "Dgetdrv", "current drive");
        Gemdos(0x1A, "Fsetdta", "set disk transfer address");
        Gemdos(0x2F, "Fgetdta", "get disk transfer address");
        Gemdos(0x30, "Sversion", "TOS version and date");
        Gemdos(0x31, "Ptermres", "terminate and stay resident");
        Gemdos(0x36, "Dfree", "free space on a drive");
        Gemdos(0x39, "Dcreate", "create directory");
        Gemdos(0x3A, "Ddelete", "delete directory");
        Gemdos(0x3B, "Dsetpath", "set current directory");
        Gemdos(0x3C, "Fcreate", "create file");
        Gemdos(0x3D, "Fopen", "open file");
        Gemdos(0x3E, "Fclose", "close file");
        Gemdos(0x3F, "Fread", "read file");
        Gemdos(0x40, "Fwrite", "write file");
        Gemdos(0x41, "Fdelete", "delete file");
        Gemdos(0x42, "Fseek", "seek in file");
        Gemdos(0x43, "Fattrib", "get/set file attributes");
        Gemdos(0x44, "Mxalloc", "allocate memory (alt)");
        Gemdos(0x45, "Fdup", "duplicate file handle");
        Gemdos(0x47, "Dgetpath", "get current directory");
        Gemdos(0x48, "Malloc", "allocate memory");
        Gemdos(0x49, "Mfree", "free memory");
        Gemdos(0x4A, "Mshrink", "shrink memory block");
        Gemdos(0x4B, "Pexec", "load and execute program");
        Gemdos(0x4C, "Pterm", "terminate with return code");
        Gemdos(0x4E, "Fsfirst", "find first matching file");
        Gemdos(0x4F, "Fsnext", "find next matching file");
        Gemdos(0x56, "Frename", "rename file");
        Gemdos(0x57, "Fdatime", "get/set timestamp");

        // ---- BIOS (trap #13) ------------------------------------------------------------------
        void Bios(int selector, string name, string notes = "") =>
            rows.Add(new TrapRow(13, selector, "BIOS", name, notes));

        Bios(0, "Getmpb", "get memory parameter block");
        Bios(1, "Bconstat", "BIOS console status");
        Bios(2, "Bconin", "BIOS console input");
        Bios(3, "Bconout", "BIOS console output");
        Bios(4, "Rwabs", "read/write disk sectors");
        Bios(5, "Setexc", "set exception vector");
        Bios(6, "Tickcal", "calendar time in ticks");
        Bios(7, "Getbpb", "get BIOS parameter block");
        Bios(8, "Bcostat", "output device status");
        Bios(9, "Mediach", "media change status");
        Bios(10, "Drvmap", "drive bitmap");
        Bios(11, "Kbshift", "keyboard shift state");

        // ---- XBIOS (trap #14): selectors are the DECIMAL numbers TOS references write ----------
        void Xbios(int selector, string name, string notes = "") =>
            rows.Add(new TrapRow(14, selector, "XBIOS", name, notes));

        Xbios(0, "Initmous", "initialize mouse");
        Xbios(1, "Ssbrk", "set stack/break");
        Xbios(2, "Physbase", "physical screen base");
        Xbios(3, "Logbase", "logical screen base");
        Xbios(4, "Getrez", "screen resolution");
        Xbios(5, "Setscreen", "set screen");
        Xbios(6, "Setpalette", "set palette");
        Xbios(7, "Setcolor", "set colour");
        Xbios(8, "Floprd", "floppy read");
        Xbios(9, "Flopwr", "floppy write");
        Xbios(10, "Flopfmt", "floppy format");
        Xbios(12, "Midiws", "MIDI write string");
        Xbios(13, "Mfpint", "set MFP interrupt");
        Xbios(14, "Iorec", "I/O record");
        Xbios(15, "Rsconf", "RS232 configuration");
        Xbios(16, "Keytbl", "keyboard translation table");
        Xbios(17, "Random", "random number");
        Xbios(18, "Protobt", "prototype boot sector");
        Xbios(19, "Flopver", "floppy verify");
        Xbios(20, "Scrdmp", "screen dump");
        Xbios(21, "Cursconf", "cursor configuration");
        Xbios(22, "Settime", "set time");
        Xbios(23, "Gettime", "get time");
        Xbios(24, "Bioskeys", "reset keyboard tables");
        Xbios(25, "Ikbdws", "send bytes to IKBD");
        Xbios(26, "Jdisint", "disable MFP interrupt");
        Xbios(27, "Jenabint", "enable MFP interrupt");
        Xbios(28, "Giaccess", "read/write YM2149 register");
        Xbios(29, "Offgibit", "clear GPIP bit");
        Xbios(30, "Ongibit", "set GPIP bit");
        Xbios(31, "Xbtimer", "start MFP timer");
        Xbios(32, "Dosound", "start YM sound string");
        Xbios(33, "Setprt", "set printer");
        Xbios(34, "Kbdvbase", "keyboard vector base");
        Xbios(35, "Kbrate", "key repeat rate");
        Xbios(36, "Prtblk", "print block");
        Xbios(37, "Vsync", "wait for vertical sync");
        Xbios(38, "Supexec", "supervisor execute");
        Xbios(39, "Puntaes", "reset AES");
        Xbios(64, "Blitmode", "blitter mode (STE)");
        Xbios(81, "EgetShift", "get shift state (STE)");
        Xbios(83, "EsetColor", "set STE colour");
        Xbios(88, "VsetMode", "set video mode (STE)");
        Xbios(89, "VgetMonitor", "video monitor (STE)");
        Xbios(91, "VgetSize", "screen size (STE)");
        Xbios(93, "VsetRGB", "set STE RGB");
        Xbios(94, "VgetRGB", "get STE RGB");

        // ---- GEM/AES/VDI (trap #2): opcode in d0.w ---------------------------------------------
        // The AES opcode is the number GEM documentation gives (10 appl_init …); the VDI opcodes
        // are the low numbers (1 v_opnwk …). Rows are stored as their own numbers; the annotator
        // reads the opcode from d0.w, never from a "next word" rule.
        void Aes(int selector, string name, string notes = "") =>
            rows.Add(new TrapRow(2, selector, "AES", name, notes));

        Aes(10, "appl_init", "AES application init");
        Aes(11, "appl_read", "AES read");
        Aes(12, "appl_write", "AES write");
        Aes(13, "appl_find", "AES find application");
        Aes(14, "appl_tplay", "AES play input");
        Aes(15, "appl_trecord", "AES record input");
        Aes(17, "appl_yield", "AES yield");
        Aes(19, "appl_exit", "AES application exit");
        Aes(20, "evnt_keybd", "AES keyboard event");
        Aes(21, "evnt_button", "AES button event");
        Aes(22, "evnt_mouse", "AES mouse event");
        Aes(23, "evnt_mesag", "AES message event");
        Aes(24, "evnt_timer", "AES timer event");
        Aes(25, "evnt_multi", "AES multi event wait");
        Aes(26, "evnt_dclick", "AES double-click rate");
        Aes(30, "menu_bar", "AES menu bar");
        Aes(31, "menu_icheck", "AES menu check");
        Aes(32, "menu_ienable", "AES menu enable");
        Aes(33, "menu_tnormal", "AES menu normal");
        Aes(34, "menu_text", "AES menu text");
        Aes(35, "menu_register", "AES menu register");
        Aes(40, "objc_add", "AES add object");
        Aes(41, "objc_delete", "AES delete object");
        Aes(42, "objc_draw", "AES draw object");
        Aes(43, "objc_find", "AES find object");
        Aes(44, "objc_offset", "AES object offset");
        Aes(45, "objc_order", "AES object order");
        Aes(46, "objc_edit", "AES edit object");
        Aes(47, "objc_change", "AES change object");
        Aes(50, "form_do", "AES form dialog");
        Aes(51, "form_dial", "AES form dialog box");
        Aes(52, "form_alert", "AES alert box");
        Aes(70, "graf_rubberbox", "AES rubber box");
        Aes(71, "graf_dragbox", "AES drag box");
        Aes(72, "graf_movebox", "AES move box");
        Aes(73, "graf_growbox", "AES grow box");
        Aes(74, "graf_shrinkbox", "AES shrink box");
        Aes(75, "graf_watchbox", "AES watch box");
        Aes(76, "graf_slidebox", "AES slide box");
        Aes(77, "graf_handle", "AES handle");
        Aes(78, "graf_mouse", "AES mouse form");
        Aes(79, "graf_mkstate", "AES mouse/key state");
        Aes(100, "wind_create", "AES create window");
        Aes(101, "wind_open", "AES open window");
        Aes(102, "wind_close", "AES close window");
        Aes(103, "wind_delete", "AES delete window");
        Aes(104, "wind_get", "AES get window");
        Aes(105, "wind_set", "AES set window");
        Aes(110, "rsrc_load", "AES load resource");
        Aes(111, "rsrc_free", "AES free resource");
        Aes(112, "rsrc_gaddr", "AES resource address");
        Aes(113, "rsrc_saddr", "AES set resource address");

        void Vdi(int selector, string name, string notes = "") =>
            rows.Add(new TrapRow(2, selector, "VDI", name, notes));

        Vdi(1, "v_opnwk", "VDI open workstation");
        Vdi(2, "v_clswk", "VDI close workstation");
        Vdi(3, "v_clrwk", "VDI clear workstation");
        Vdi(5, "v_escape", "VDI escape");
        Vdi(6, "v_pline", "VDI polyline");
        Vdi(7, "v_pmarker", "VDI polymarker");
        Vdi(8, "v_gtext", "VDI graphic text");
        Vdi(9, "v_fillarea", "VDI filled area");
        Vdi(11, "v_gdp", "VDI generalised drawing");
        Vdi(12, "vst_height", "VDI text height");
        Vdi(13, "vst_rotation", "VDI text rotation");
        Vdi(14, "vs_color", "VDI set colour");
        Vdi(15, "vsl_type", "VDI line type");
        Vdi(16, "vsl_width", "VDI line width");
        Vdi(17, "vsl_height", "VDI line height");
        Vdi(18, "vsin_mode", "VDI interior style");

        return rows.ToImmutable();
    }
}
