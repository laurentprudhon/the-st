namespace TheST.Machine.Chips;

/// <summary>
/// The MFP's eight port pins, as a seam: <c>GPIP0</c>–<c>GPIP7</c> with their levels. The keyboard
/// link's <c>IRQ</c> reaches <c>GPIP4</c>, which the MFP's encoder maps to source 6
/// (<c>design/input-path.md</c> §2 item 4), so <see cref="Chip"/>s that drive a line take this and the
/// bench takes a double. <c>TimersAndEvents</c> implements it — the method is its own.
/// </summary>
public interface IGpipPins
{
    /// <summary>
    /// One input buffer's level: <paramref name="level"/> is the <b>pin's</b> level, so an active-low
    /// line asserts with <c>false</c>. Answers whether the line moved (an output's pin does not).
    /// </summary>
    bool DrivePin(int bit, bool level, long instant);
}
