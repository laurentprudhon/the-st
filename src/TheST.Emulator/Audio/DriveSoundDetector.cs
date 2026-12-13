using TheST.Emulator.Host;

namespace TheST.Emulator.Audio;

/// <summary>
/// The sounds a floppy drive makes, as the page plays them (#233's follow-up, the owner's ask of 2026-12-12:
/// "play drive sound samples … for example: disk insert, disk eject, motor on, head movement").
/// </summary>
public enum DriveSoundKind
{
    /// <summary>A disk went in — the lever's clunk.</summary>
    Insert,

    /// <summary>A disk came out.</summary>
    Eject,

    /// <summary>The spindle spun up: the motor came on.</summary>
    MotorOn,

    /// <summary>The motor let go.</summary>
    MotorOff,

    /// <summary>The head stepped one track — the click a seek is made of.</summary>
    Step,

    /// <summary>The head jumped more than one track — the rattle a real seek makes.</summary>
    Seek
}

/// <summary>One sound to play, for one drive, with the distance a seek covered.</summary>
public readonly record struct DriveSoundEvent(int Drive, DriveSoundKind Kind, int Tracks)
{
    /// <summary>The kind's name on the seam and in the page's sample table.</summary>
    public string Name => Kind switch
    {
        DriveSoundKind.Insert => "insert",
        DriveSoundKind.Eject => "eject",
        DriveSoundKind.MotorOn => "motor-on",
        DriveSoundKind.MotorOff => "motor-off",
        DriveSoundKind.Step => "step",
        DriveSoundKind.Seek => "seek",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind))
    };
}

/// <summary>
/// <para><b>The drives' mechanics turned into sounds, one frame at a time.</b> Two <see cref="DriveMotion"/>
/// values in, the sounds those two instants differ by out — the whole of the reference emulator's model
/// (Steem SSE's <c>floppy_drive.cpp</c>: <c>START</c> when the motor comes on, <c>MOTOR</c> while it turns,
/// <c>STEP</c> per track step with the volume scaled by the step, <c>SEEK</c> through a multi-track seek),
/// restated as events so that both halves stay testable without an audio device.</para>
///
/// <para><b>One teachable rule: the difference is the sound.</b> A state that has not changed makes no noise,
/// so the detector holds the last frame's motion and answers only the transitions. The four transitions are
/// the disk appearing, the disk going, the motor's two edges, and the track's change — the last split by its
/// distance, because a one-track step is one click and a fourteen-track seek is a rattle, and they are two
/// different samples.</para>
///
/// <para><b>One instance per connection</b>, like the resampler: the events are a page's to play, and two
/// pages must not each advance one detector's last state.</para>
/// </summary>
public sealed class DriveSoundDetector
{
    readonly DriveMotion[] _last = new DriveMotion[2];
    readonly bool[] _seen = new bool[2];

    /// <summary>
    /// The sounds the move from the last frame to <paramref name="motion"/> makes, in the order a listener
    /// hears them: a disk going in before the motor that spins it, a step before the motor that drove it
    /// stops. Nothing is answered for an unchanged state.
    /// </summary>
    public int Observe(int drive, in DriveMotion motion, Span<DriveSoundEvent> into)
    {
        if ((uint)drive >= 2)
        {
            throw new ArgumentOutOfRangeException(nameof(drive));
        }

        DriveMotion last = _last[drive];
        bool seen = _seen[drive];

        _last[drive] = motion;
        _seen[drive] = true;

        if (into.Length < 3)
        {
            throw new ArgumentException("three events is the most one frame can make", nameof(into));
        }

        int count = 0;

        if (seen && motion.Present != last.Present)
        {
            into[count++] = new DriveSoundEvent(drive, motion.Present ? DriveSoundKind.Insert : DriveSoundKind.Eject, 0);
        }

        if (seen && motion.MotorOn != last.MotorOn)
        {
            into[count++] = new DriveSoundEvent(drive, motion.MotorOn ? DriveSoundKind.MotorOn : DriveSoundKind.MotorOff, 0);
        }

        // **The carriage moves with the spindle, not with the medium.** A drive's stepper steps whether or not a
        // disk is on its chuck — the head is merely unloaded (TEAC §3, no load solenoid) — so a disk-less boot
        // clicks as it recalibrates (`Restore`/`Seek` on an empty drive is exactly what TOS does), and the sound
        // is the guest's own seek. What makes no noise is a track that changes with the motor off: that is the
        // guest writing the register, which no drive would obey.
        if (seen && motion.MotorOn && motion.Track != last.Track)
        {
            int distance = motion.Track - last.Track;
            int magnitude = Math.Abs(distance);

            into[count++] = new DriveSoundEvent(
                drive,
                magnitude == 1 ? DriveSoundKind.Step : DriveSoundKind.Seek,
                magnitude);
        }

        return count;
    }

    /// <summary>Forgets what the last frame said — a new machine, a re-connect, a page that restarted.</summary>
    public void Reset()
    {
        Array.Clear(_seen);
        Array.Clear(_last);
    }
}
