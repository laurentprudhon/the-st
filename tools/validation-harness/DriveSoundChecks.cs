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
//   4. two drives are two voices;
//   5. the seam carries them as text — `drive-sound` with `{drive, kind, tracks}`, round-tripped.
//
// No machine, no clock, no image, no audio device: the Emulator's own types.
// ============================================================================================

using System.Collections.Immutable;
using TheST.Emulator.Audio;
using TheST.Emulator.Host;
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
        TwoDrivesTwoVoices();
        TheSeamCarriesThem();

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

    // ---- 4. two drives ----------------------------------------------------------------------------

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

    // ---- 5. the seam -------------------------------------------------------------------------------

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
