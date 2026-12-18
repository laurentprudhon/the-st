// ============================================================================================
// check-drive-sound — #233's follow-up: the drives' mechanics turned into the four sounds the page plays
// (the owner's ask of 2026-12-12: "play drive sound samples … disk insert, disk eject, motor on, head
// movement").
//
// The Emulator's model is the reference emulator's, restated as events (`Audio/DriveSoundDetector.cs`):
// a disk appearing or going, the spindle's two edges, and the head's change — one click for a step, a
// rattle for a jump of more than one track. The rows below are that sentence:
//
//   1. the first frame says nothing — a page joining a session mid-seek hears no insert;
//   2. the four transitions, in the order a listener hears them;
//   3. a track that changes with the motor off makes no noise (the guest writing the register);
//   4. an empty drive's carriage still clicks, and a disk on its chuck starts the spindle (#306);
//   5. two drives are two voices;
//   6. the seam carries them as text — `drive-sound` with `{drive, kind, tracks}`, round-tripped;
//   7. a boot, heard — an empty drive still speaks (#306);
//   8. a session that ends powered off — the wire's last word is `motor-on`, so the page's quiet has to
//      come from the machine's state and not from an event (#274).
//
// Rows 1-6 and 8 are the Emulator's own types; row 7 boots a machine (`MachineHost` + `Tick`), because a
// boot's silence is a fact no fixture can hold. The machine's half of #274's
// sentence — a powered-off machine publishes no frame at all, and a frame is the only thing that carries a
// block — is `check-host-loop`'s (`TheDeadMachineIsSilent`), where the host that publishes it lives.
// ============================================================================================

using System.Collections.Immutable;
using TheST.Emulator.Audio;
using TheST.Emulator.Host;
using TheST.Emulator.View;
using TheST.Machine.Chips;
using TheST.Emulator.Seam;

namespace TheST.Harness;

internal static class DriveSoundChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-drive-sound — #233's follow-up: the drives' mechanics as the page's four sounds");
        Console.WriteLine();

        TheFirstFrameIsSilent();
        TheFourTransitions();
        AMotorOffStepMakesNoNoise();
        AnEmptyDriveHasNoSpindleToHear();
        TwoDrivesTwoVoices();
        TheSeamCarriesThem();
        ABootIsHeard();
        ASessionThatEndsPoweredOff();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "drive-sound PASS — a disk in and out, the spindle's two edges, a click a step and a rattle a seek"
            : $"drive-sound FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the first frame ----------------------------------------------------------------------

    static void TheFirstFrameIsSilent()
    {
        Console.WriteLine("the first frame — a page joining a session mid-seek hears no insert");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[3];
        int count = detector.Observe(0, new DriveMotion(Present: true, MotorOn: true, Track: 40), into);

        Check(count == 0,
            "a machine already turning with a disk in makes no sound on the detector's first frame",
            $"{count} event(s) from a first observation of present, motor on, track 40");
    }

    // ---- 2. the four transitions ----------------------------------------------------------------

    static void TheFourTransitions()
    {
        Console.WriteLine("the four transitions — in, spin up, a step, a seek, spin down, out");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[3];
        var heard = new List<string>();

        void Frame(DriveMotion motion)
        {
            int count = detector.Observe(0, motion, into);
            for (int index = 0; index < count; index++)
            {
                heard.Add($"{into[index].Name}{(into[index].Tracks > 0 ? $"({into[index].Tracks})" : "")}");
            }
        }

        Frame(DriveMotion.None);                                                     // the machine as it was
        Frame(new DriveMotion(Present: true, MotorOn: false, Track: 0));             // a disk goes in
        Frame(new DriveMotion(Present: true, MotorOn: true, Track: 0));              // the motor comes on
        Frame(new DriveMotion(Present: true, MotorOn: true, Track: 1));              // one track: a click
        Frame(new DriveMotion(Present: true, MotorOn: true, Track: 15));             // fourteen: a rattle
        Frame(new DriveMotion(Present: true, MotorOn: true, Track: 15));             // nothing moved
        Frame(new DriveMotion(Present: true, MotorOn: false, Track: 15));            // the motor lets go
        Frame(new DriveMotion(Present: false, MotorOn: false, Track: 15));           // the disk comes out

        string[] expected = ["insert", "motor-on", "step(1)", "seek(14)", "motor-off", "eject"];

        Check(heard.SequenceEqual(expected),
            "eight frames of one drive are six sounds, in the order a listener hears them",
            $"[{string.Join(", ", heard)}] — expected [{string.Join(", ", expected)}]");

        // The distance is the seek's own number, and it is what the page scales the rattle by.
        Check(heard.Contains("seek(14)") && !heard.Contains("seek(1)"),
            "a jump of fourteen tracks is one seek of fourteen, not fourteen steps",
            string.Join(", ", heard));
    }

    // ---- 3. a step with the motor off -------------------------------------------------------------

    static void AMotorOffStepMakesNoNoise()
    {
        Console.WriteLine("a step with the motor off — the guest writing the register, and no drive would obey it");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[3];

        detector.Observe(0, new DriveMotion(Present: true, MotorOn: false, Track: 3), into);
        int count = detector.Observe(0, new DriveMotion(Present: true, MotorOn: false, Track: 9), into);

        Check(count == 0,
            "a track change with the spindle stopped is silent — the head is not moving, the register is",
            $"{count} event(s) for track 3 → 9 with the motor off");
    }

    // ---- 4. an empty drive -------------------------------------------------------------------------

    static void AnEmptyDriveHasNoSpindleToHear()
    {
        Console.WriteLine("an empty drive — the carriage clicks, and a disk on the chuck starts the spindle (#306)");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[4];

        // The level the machine sends for an empty drive the guest is probing: the pin is up and the drive is
        // selected, so the spindle turns — and the stepper steps, because the head is merely unloaded (TEAC §3,
        // no load solenoid). This is the noise the owner asked for: a real drive makes it with no disk in.
        detector.Observe(0, new DriveMotion(Present: false, MotorOn: true, Track: 0), into);
        int click = detector.Observe(0, new DriveMotion(Present: false, MotorOn: true, Track: 1), into);
        Check(click == 1 && into[0].Kind == DriveSoundKind.Step,
            "with nothing in the drive a track change still clicks — the stepper is the carriage's, not the medium's",
            $"{click} event(s) for track 0 → 1 with no media");

        int loaded = detector.Observe(0, new DriveMotion(Present: true, MotorOn: true, Track: 1), into);
        Check(loaded == 1 && into[0].Kind == DriveSoundKind.Insert,
            "and a disk on that chuck is the lever's clunk — the spindle was already turning, so it is no edge",
            $"{loaded} event(s)");

        var stopped = new DriveSoundDetector();
        stopped.Observe(0, new DriveMotion(Present: false, MotorOn: false, Track: 5), into);
        int quiet = stopped.Observe(0, new DriveMotion(Present: false, MotorOn: false, Track: 9), into);
        Check(quiet == 0,
            "a track change with the spindle stopped is still silent — a deselected drive does not move",
            $"{quiet} event(s) for track 5 → 9 with the motor off");
    }

    // ---- 5. two drives ----------------------------------------------------------------------------

    static void TwoDrivesTwoVoices()
    {
        Console.WriteLine("two drives — one detector, two last states, the event carries its socket");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[3];

        detector.Observe(0, DriveMotion.None, into);
        detector.Observe(1, DriveMotion.None, into);

        int a = detector.Observe(0, new DriveMotion(Present: true, MotorOn: true, Track: 0), into);
        int drive0 = a;
        int b = detector.Observe(1, new DriveMotion(Present: true, MotorOn: false, Track: 0), into);
        int drive1 = b;

        Check(drive0 == 2 && drive1 == 1 && into[0].Drive == 1,
            "drive A's insert and motor-on are two events on socket 0, and drive B's insert one on socket 1",
            $"A: {drive0} event(s); B: {drive1} event(s), the last naming drive {into[0].Drive}");
    }

    // ---- 6. the seam -------------------------------------------------------------------------------

    static void TheSeamCarriesThem()
    {
        Console.WriteLine("the seam — `drive-sound`, a text message with its sounds, round-tripped");

        var sent = new SeamText(SeamType.DriveSound, Sounds:
        [
            new DriveSound(0, "step", 1),
            new DriveSound(1, "seek", 14),
        ]);

        string json = SeamCodec.Encode(sent);
        SeamText back = SeamCodec.Decode(json);

        Check(SeamText.NameOf(SeamType.DriveSound) == "drive-sound"
              && back.Type == SeamType.DriveSound
              && back.Sounds.Length == 2
              && back.Sounds[0] == new DriveSound(0, "step", 1)
              && back.Sounds[1] == new DriveSound(1, "seek", 14),
            "two sounds survive the wire with their socket, kind and distance",
            json);

        Check(SeamCodec.Encode(back) == json,
            "and the message re-encodes to the bytes it came from — one shape per verb",
            SeamCodec.Encode(back));
    }

    // ---- 8. a boot, heard ---------------------------------------------------------------------------

    static void ABootIsHeard()
    {
        Console.WriteLine("a boot, heard — an empty drive still speaks, and no boot says `insert` (#306)");

        // 1600 frames: after the #362-#369 MFP fixes the disk-less desktop lands at frame 938 (864
        // on the parent) and the motor-off drop at frame 1239, past the old 1200-frame budget.
        var emutos = BootSounds("roms/emutos-1.4/etos256uk.img", frames: 1600);
        var pair = emutos.Where(name => !name.StartsWith("B:", StringComparison.Ordinal)).ToList();
        Check(pair.Count == 2 && pair[0] == "motor-on" && pair[1] == "motor-off",
            "EmuTOS's disk-less boot gives drive A one motor-on and one motor-off, and nothing else",
            pair.Count == 0 ? "no sound at all — the line never moved" : string.Join(", ", pair));
        Check(!pair.Contains("step") && !pair.Contains("seek"),
            "and no click: its Restore and Seek are to track 0 from track 0, so the carriage never moves",
            string.Join(", ", pair));

        string tos = Environment.GetEnvironmentVariable("TOS162_DIR") is { Length: > 0 } directory
            ? Path.Combine(directory, "tos162uk.rom")
            : "/opt/data/cache/tos162/tos162uk.rom";
        if (!File.Exists(tos))
        {
            Console.WriteLine($"   skip  TOS 1.62 — a user-supplied image (ADR 0010 §4); set TOS162_DIR to hear it ({tos})");
        }
        else
        {
            var sounds = BootSounds(tos, frames: 900);
            // TOS 1.62's disk-less probe steps the carriage out to track 4 and restores it to 0. At
            // the WD1772's datasheet step rates (#395) that motion spans frame samples, so the
            // detector hears it; the old 32x-fast rates hid it inside one frame.
            Check(sounds.Count == 4 && sounds[0] == "motor-on" && sounds[1] == "seek"
                  && sounds[2] == "seek" && sounds[3] == "motor-off",
                "TOS 1.62's disk-less boot yields motor-on, the probe's seek out and back, and motor-off",
                sounds.Count == 0 ? "no sound at all — the line never moved" : string.Join(", ", sounds));
        }

        var loaded = BootSounds("roms/emutos-1.4/etos256uk.img", frames: 1100, mount: true);
        Check(loaded.Contains("motor-on") && loaded.Contains("motor-off") && !loaded.Contains("insert"),
            "a boot with a disk in it is the spindle's two edges and no insert — a disk at power-on is no clunk",
            string.Join(", ", loaded));
    }

    /// <summary>
    /// One detector fed from a machine's own frames — the boot instrument's loop: `Tick`, take the mailbox's
    /// surface, observe both drives. The events are the page's (`drive-sound` messages), and this is the half
    /// of #306 that only a running machine can answer.
    /// </summary>
    static List<string> BootSounds(string image, int frames, bool mount = false)
    {
        var heard = new List<string>();
        using var host = new MachineHost();
        host.PowerOn(File.ReadAllBytes(image), FrameMonitor.Colour);
        if (mount)
        {
            host.Machine!.Disk.Drive(0).Insert(DiskMedia.Formatted(), 0);
        }

        var pixels = new byte[1024 * 758 * 4];   // the tube face's RGBA8 size: 1024 × 758 × 4 (#406)
        var block = new short[8_192 * 2];
        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[4];

        for (int frame = 1; frame <= frames; frame++)
        {
            host.Tick();
            if (!host.Mailbox.TryTake(pixels, block, out FrameSurface surface))
            {
                continue;
            }

            int a = detector.Observe(0, surface.Drive0, into);
            for (int index = 0; index < a; index++)
            {
                heard.Add(into[index].Name);
            }

            int b = detector.Observe(1, surface.Drive1, into);
            for (int index = 0; index < b; index++)
            {
                heard.Add($"B:{into[index].Name}");
            }

            if (heard.Contains("motor-off"))
            {
                break;        // the drop is the last thing a boot has to say
            }
        }

        return heard;
    }

    // ---- 9. a session that ends powered off ---------------------------------------------------------

    static void ASessionThatEndsPoweredOff()
    {
        Console.WriteLine("a session that ends powered off — the wire's last word is `motor-on`, and that is why the state must stop the loop");

        var detector = new DriveSoundDetector();
        DriveSoundEvent[] into = new DriveSoundEvent[3];
        var heard = new List<string>();

        void Frame(DriveMotion motion)
        {
            int count = detector.Observe(0, motion, into);
            for (int index = 0; index < count; index++)
            {
                heard.Add($"{into[index].Name}{(into[index].Tracks > 0 ? $"({into[index].Tracks})" : "")}");
            }
        }

        // The machine as it was, a disk going into A, the spindle starting — and then the power goes off,
        // which stages no frame at all (`MachineHost.Tick` returns false first; `check-host-loop` proves it).
        Frame(DriveMotion.None);
        Frame(new DriveMotion(Present: true, MotorOn: false, Track: 0));
        Frame(new DriveMotion(Present: true, MotorOn: true, Track: 0));

        Check(heard.SequenceEqual(["insert", "motor-on"]),
            "a boot with a disk in A is two sounds — and the second one arms the spindle's loop",
            $"[{string.Join(", ", heard)}] from three observed frames");

        // The wire is transitions only: the same motion again says nothing. A page that never hears
        // `motor-off` has no way to ask for it, so quiet has to come from the state (#274).
        int repeated = detector.Observe(0, new DriveMotion(Present: true, MotorOn: true, Track: 0), into);
        Check(repeated == 0 && !heard.Contains("motor-off"),
            "and nothing repeats it — the page cannot ask the wire whether the spindle is still turning",
            $"{repeated} event(s) from a repeated observation of `present, motor on`, and no `motor-off` heard");

        Check(SeamText.NameOf(SeamType.DriveSound) == "drive-sound" && heard[^1] == "motor-on",
            "so the page's silence is the machine's state (`DriveSounds.silence()`), never an event it must wait for",
            "the session's last word on the wire: `motor-on`");
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}