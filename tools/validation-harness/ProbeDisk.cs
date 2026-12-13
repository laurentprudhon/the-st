// ============================================================================================
// probe-disk — the seam's own reading of a disk in a drive (#303's instrument, and #305/#306's).
//
// **Why it exists.** Every reader this tree had stopped one layer short of the owner's question.
// `boot --floppy` mounts into a `Machine` at power-on and prints the guest's counters, and
// `check-disk-mediach` mounts into a machine and grades the socket — but the owner's report came from
// *the page*: a store entry chosen in the shell, `MachineHost.Insert`, and the bar's `status.cpu` read
// at frame boundaries. `host.Activity` is the part's own answer (#254), so a profile that prints it
// while a real medium is mounted measures the symptom the owner sees rather than a proxy.
//
// **What it walks**, in the order the page walks it: `SpoolStore` → `Find(handle)` → `Open(entry)` →
// `MachineHost.PowerOn(rom, FrameMonitor.Colour)` → `MachineHost.Insert(drive, image)` at a frame →
// `Tick()` past it, one line every ten frames and every frame after the mount. The line carries the
// activity, the guest's `pc`/`sr`, the controller's own counters (commands, INTRQ edges, BUSY, the
// bytes lost to LOST), the drive's mechanics, and the MFP's two pending registers plus `GPIP` — which
// is what S2 of #303's brief asked for, in one read.
//
// It is an instrument and not a gate row: nothing asserts here. The rows that grade this are
// `check-cadence`'s byte boundary and `check-disk-mediach`'s preserved track (#303).
//
//   probe-disk [ROM] [STORE-DIR] [HANDLE] [MOUNT-FRAME] [FRAMES]
// ============================================================================================

using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class DiskProbe
{
    internal static int Run(string[] args)
    {
        string rom = args.Length > 0 ? args[0] : "roms/emutos-1.4/etos256uk.img";
        string storePath = args.Length > 1 ? args[1] : "store";
        string? handle = args.Length > 2 ? args[2] : null;
        int mountFrame = args.Length > 3 ? int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 900;
        int frames = args.Length > 4 ? int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 1100;

        if (!File.Exists(rom))
        {
            Console.Error.WriteLine($"probe-disk: no ROM at {rom}");
            return 1;
        }

        var store = new SpoolStore(storePath);
        SpoolEntry? entry = handle is null
            ? store.Entries.FirstOrDefault(row => row.Readable)
            : store.Find(handle);
        if (entry is null)
        {
            Console.Error.WriteLine($"probe-disk: {(handle is null ? "the store has no readable entry" : $"no entry '{handle}'")} in {store.Directory}");
            return 1;
        }

        Console.WriteLine($"probe-disk — {store.Entries.Length} entr{(store.Entries.Length == 1 ? "y" : "ies")} in {store.Directory}");
        Console.WriteLine($"  mounting {entry.Handle} ({entry.Name}, {entry.Bytes.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bytes) in drive A at frame {mountFrame}");
        Console.WriteLine();

        using var host = new MachineHost();
        host.PowerOn(File.ReadAllBytes(rom), FrameMonitor.Colour);

        for (int frame = 1; frame <= frames; frame++)
        {
            if (frame == mountFrame)
            {
                bool mounted = host.Insert(0, store.Open(entry));
                Console.WriteLine($"  mount at frame {frame} → {(mounted ? "mounted" : "REFUSED")}, machine time {host.MachineTime}");
            }

            host.Tick();

            bool quiet = frame < mountFrame;
            if (quiet ? frame % 100 == 0 : frame % 10 == 0)
            {
                Line(host, frame, store);
            }
        }

        return 0;
    }

    static void Line(MachineHost host, int frame, SpoolStore store)
    {
        _ = store;
        TheST.Machine.Machine machine = host.Machine!;
        long now = machine.Engine.MachineTime;
        DriveSnapshot drive = machine.Disk.Drive(0).Snapshot(now);

        Console.WriteLine(
            $"f {frame,5} act {CpuActivityName(host.Activity),-7} pc {machine.Cpu.PC:x6} sr {machine.Cpu.SR:x4} " +
            $"ins {host.Instructions,9} | fdc cmds {machine.Disk.Fdc.Commands,3} irq {machine.Disk.Fdc.Interrupts,3} " +
            $"{(machine.Disk.Fdc.Running ? "BUSY" : "idle"),-4} lost {machine.Disk.Fdc.LostBytes,5} bursts {machine.Disk.Bursts,5} " +
            $"dropouts {machine.Disk.Dropouts,3} | drv present {(drive.Present ? 1 : 0)} motor {(drive.MotorOn ? 1 : 0)} " +
            $"track {drive.Track,3} sel {machine.Disk.SelectedDrive,2} | mfp ipra {machine.Timers.Register(0x0B, 0, false, now):x2} " +
            $"iprb {machine.Timers.Register(0x0D, 0, false, now):x2} gpip {machine.Timers.Register(0x01, 0, false, now):x2}");
    }

    static string CpuActivityName(CpuActivity activity) => activity switch
    {
        CpuActivity.Stopped => "stopped",
        CpuActivity.Running => "running",
        _ => "stuck"
    };
}
