namespace TheST.Emulator.Host;

/// <summary>
/// <b>One drive's mechanics, as the host hears them</b> (#233's follow-up): whether a disk sits in it, whether
/// the spindle turns, and which track the head is on. It is the three fields a sound is played from, restated
/// so that no <c>TheST.Machine</c> type crosses this surface (ADR 0016 §2) and so that it rides the frame
/// with the picture and the block.
///
/// <para><b>Why it rides the frame.</b> A drive is a mechanical thing the guest can move at any instant, and
/// the page must hear a step in the frame it happened in. Reading the machine beside the frame would work for
/// a state that only ever moves forward, but the frame is the one fact this host publishes, and the block
/// taught the lesson already: a consumer that samples the machine separately can see a different instant than
/// the picture it is drawing.</para>
/// </summary>
public readonly record struct DriveMotion(bool Present, bool MotorOn, int Track)
{
    /// <summary>No drive, or a powered-off machine: nothing to hear.</summary>
    public static DriveMotion None => default;
}
