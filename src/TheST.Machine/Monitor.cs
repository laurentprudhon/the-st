namespace TheST.Machine;

/// <summary>
/// Which tube is plugged in. **Not a register and not a wire**: the monitor is a start-up input the
/// machine holds for its whole life (ADR 0016 — the host owns the device, the machine owns what it
/// computes), and the board reads it as one pin level, `MONOMON`, which the 74LS86 at `U209D` XORs
/// with `SINT` into the MFP's `GPIP7` (`research/standard-parts-implementation.md` §3.1 row 15:
/// "monochrome monitor detect" and "display enable", one pin, a real gate on sheet 2).
///
/// <para>
/// Software can neither set nor clear it — the only thing a program sees is that `GPIP7` carries the
/// line's inverse on a mono machine, which is how TOS and the games that care tell the two apart
/// (Hatari's `MFP_Main_Compute_GPIP7`, Steem's `mfp_gpip_set_bit(MFP_GPIP_MONO_BIT, COLOUR_MONITOR ^
/// …)`). What the tube can actually display is the host's business, not the machine's: the raster
/// follows `$FF8260`'s mode bits on this tree, as it does in both reference emulators.
/// </para>
/// </summary>
public enum Monitor
{
    /// <summary>A 15 kHz colour tube on the video socket: `MONOMON` low, so `GPIP7` follows `SINT`.</summary>
    Colour,

    /// <summary>The SM124 (or another high-resolution mono monitor): `MONOMON` high, `GPIP7` inverted.</summary>
    Mono,
}
