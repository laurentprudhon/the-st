// ============================================================================================
// The Pexec door (#719): a GEMDOS program started from the host through the VBL queue the tree
// already names (`the-st-boot-instruments` §5.5, LowMemoryMap row `$456 _vblqueue`).
//
// TOS's VBL handler `jsr`s every non-null slot of the 8-long array `_vblqueue` (sysvar $456 is a
// long pointer to it) in supervisor mode, once a VBL (bios/vectors.S:436-447). A stub written into
// a free slot is therefore a guest call with no filesystem, no desktop and no click:
//
//     42 B9 <slot>.l          clr.l slot.l        one-shot: the slot clears itself before the trap
//     46 FC 23 00             move.w #$2300,sr    supervisor at the desktop's GEMDOS mask, IPL 3 (#734)
//     42 A7                   clr.l -(sp)         env = NULL
//     48 7A <disp>            pea cmd(pc)         command line (a length byte + text, or one NUL)
//     48 7A <disp>            pea name(pc)        "A:\NAME.PRG"
//     3F 3C 00 00             move.w #0,-(sp)     mode 0: load and execute, the caller waits
//     3F 3C 00 4B             move.w #$4B,-(sp)   GEMDOS Pexec
//     4E 41                   trap #1
//     4F EF 00 10             lea 16(sp),sp       the five arguments Pexec consumed
//     4E 75                   rts                 back to the VBL handler (after the program exits)
//     name: ... 0   cmd: ...
//
// The stub is poked at `(SSP - 0x400) & ~1`, in the supervisor stack area below TOS's own stack
// pointer — outside the GEMDOS pool, which allocates from the top of RAM downwards. The host write
// lands at the frame boundary (a settled instant: the engine drains the instant's batch before
// `Run` returns) and no CPU state is touched, so the core's own prefetch queue stays whole.
// Measured on 1895d99c (2026-12-29): `monkey.st` (9331) under TOS 1.62 UK reaches the Medway Boys
// cracktro at frame 1500 from a pexec at frame 1000; under EmuTOS 1.4 UK the guest runs at frame
// 1500 from a pexec at frame 800.
// ============================================================================================

using System.Globalization;
using System.Text;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class PexecGuest
{
    /// <summary>Where a stub that installed landed: its address, its slot and the queue's.</summary>
    internal readonly record struct Installed(uint StubAddress, int Slot, uint QueueAddress, int Bytes);

    /// <summary>The Pexec stub: `clr.l slot.l` then the five arguments and the trap, then the name and command line.</summary>
    internal static byte[] Stub(string program, string commandLine, uint slotAddress)
    {
        byte[] name = Encoding.Latin1.GetBytes(program + "\0");
        byte[] command = Encoding.Latin1.GetBytes(commandLine);
        byte[] commandField = command.Length == 0 ? [0] : [(byte)command.Length, .. command];

        var code = new List<byte>();
        code.AddRange([0x42, 0xB9, (byte)(slotAddress >> 24), (byte)(slotAddress >> 16), (byte)(slotAddress >> 8), (byte)slotAddress]);
        code.AddRange([0x46, 0xFC, 0x23, 0x00]);                  // move.w #$2300,sr (#734: the desktop's GEMDOS mask, IPL 3)
        code.AddRange([0x42, 0xA7]);                              // clr.l -(sp)
        int peaCommand = code.Count;
        code.AddRange([0x48, 0x7A, 0x00, 0x00]);                  // pea cmd(pc) — patched below
        int peaName = code.Count;
        code.AddRange([0x48, 0x7A, 0x00, 0x00]);                  // pea name(pc) — patched below
        code.AddRange([0x3F, 0x3C, 0x00, 0x00]);                  // move.w #0,-(sp)
        code.AddRange([0x3F, 0x3C, 0x00, 0x4B]);                  // move.w #$4B,-(sp)
        code.AddRange([0x4E, 0x41]);                              // trap #1
        code.AddRange([0x4F, 0xEF, 0x00, 0x10]);                  // lea 16(sp),sp
        code.AddRange([0x4E, 0x75]);                              // rts

        int nameAt = code.Count;
        code.AddRange(name);
        int commandAt = code.Count;
        code.AddRange(commandField);

        // PEA (d16,PC): the displacement is relative to the extension word, the word after the opcode.
        void Patch(int at, int target)
        {
            short displacement = (short)(target - (at + 2));
            code[at + 2] = (byte)(displacement >> 8);
            code[at + 3] = (byte)displacement;
        }

        Patch(peaCommand, commandAt);
        Patch(peaName, nameAt);
        return code.ToArray();
    }

    /// <summary>
    /// Poke the stub into the first free `_vblqueue` slot. Returns the install, or null with the
    /// reason in <paramref name="refusal"/> — the queue's pointer and slots are read through the
    /// machine's pins, never assumed.
    /// </summary>
    internal static Installed? Install(MachineModel machine, string program, string commandLine, out string refusal)
    {
        refusal = string.Empty;
        uint queue = machine.PeekLong(0x456);
        if (queue < 0x100 || queue >= 0xF0000)
        {
            refusal = $"the _vblqueue pointer reads ${queue:x6}, not a RAM pointer";
            return null;
        }

        int slot = -1;
        for (int index = 0; index < 8; index++)
        {
            if (machine.PeekLong(queue + (uint)(index * 4)) == 0)
            {
                slot = index;
                break;
            }
        }

        if (slot < 0)
        {
            refusal = $"all eight _vblqueue slots at ${queue:x6} are taken";
            return null;
        }

        uint stack = machine.Cpu.SSP;
        uint address = (stack - 0x400) & ~1u;
        if (address < 0x2000 || address + 0x100 >= stack)
        {
            refusal = $"the supervisor stack pointer ${stack:x6} leaves no room for the stub below it";
            return null;
        }

        byte[] stub = Stub(program, commandLine, queue + (uint)(slot * 4));
        machine.PokeBytes(address, stub);
        machine.PokeBytes(queue + (uint)(slot * 4), [(byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address]);
        return new Installed(address, slot, queue, stub.Length);
    }

    /// <summary>The run.state value: `FRAME PROGRAM (stub at $…, vblqueue slot N at $…), slot_after=…`, or `none`.</summary>
    internal static string Describe(int frame, string program, Installed? installed, MachineModel machine, string refusal)
    {
        if (installed is not { } pexec)
        {
            return frame > 0
                ? $"{frame.ToString(CultureInfo.InvariantCulture)} {program} refused — {refusal}"
                : "none";
        }

        uint slotAddress = pexec.QueueAddress + (uint)(pexec.Slot * 4);
        return $"{frame.ToString(CultureInfo.InvariantCulture)} {program} (stub at ${pexec.StubAddress:x6}, {pexec.Bytes} bytes; "
            + $"vblqueue slot {pexec.Slot} at ${slotAddress:x6}), slot_after={machine.PeekLong(slotAddress):x8}";
    }
}
