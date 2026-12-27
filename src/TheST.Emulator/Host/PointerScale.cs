using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// The three modes `$FF8260`'s low bits name — one value more than <see cref="FrameRaster"/> carries,
/// because low and medium res are two pictures (320 × 200 against 640 × 200) whose emulated pixel is a
/// different shape on the host's display and yet the frame snapshot names one raster. It is the input
/// the pointer's scale needs and the reason the low/medium bit is read from the Shifter rather than
/// from the frame snapshot (ADR 0017 §3.4's 2026-12-10 amendment; `design/host-layer.md` §5's last
/// paragraph).
/// <para>
/// It mirrors the Machine's own <c>VideoMode</c> name for name, as <see cref="FrameRaster"/> mirrors
/// <c>VideoRaster</c>: no <c>TheST.Machine</c> type crosses the Emulator's surface (ADR 0016 §2).
/// </para>
/// </summary>
public enum FrameMode
{
    /// <summary>`00` — 320 × 200 in 16 colours: on the colour tube's 640 × 484.3-cell Display rectangle an emulated pixel is 2Z × 2.4215Z host pixels.</summary>
    Low,

    /// <summary>`01` — 640 × 200 in 4 colours: Z × 2.4215Z host pixels on the colour tube at zoom Z.</summary>
    Medium,

    /// <summary>`10` — the SM124's 640 × 400: Z × 1.108Z host pixels at zoom Z.</summary>
    Mono
}

/// <summary>
/// <para>§5's pointer rule as one value: how many host pixels one emulated pixel of displayed motion
/// is, per axis, at a mode, on a tube, at a zoom. <b>One teachable rule: a count is one emulated pixel
/// of displayed motion, and its size on the face is the Display rectangle's cells over the picture's
/// own pixels</b> (`design/beam-raster.md` §6.2, §6.6): <c>X = Display.Width ÷ pictureColumns × Z</c>,
/// <c>Y = Display.Height ÷ pictureRows × Z</c>, read from <see cref="MonitorGeometry"/> for the tube
/// plugged in. At Z 1 that is low res <b>2 × 2.4215</b>, medium <b>1 × 2.4215</b> (both the colour
/// tube's 640 × 484.3 cells over 320 × 200 and 640 × 200) and mono <b>1 × 1.108</b> (the SM124's
/// 640 × 443.2 cells over 640 × 400). The scales are fractional, never the old 840 × 284 raster's
/// 2Z or Z.</para>
///
/// <para><b>And the remainder is carried.</b> <c>counts += Δhost / scale</c> with a fractional
/// accumulator per axis (ADR 0017 §3.4, amended 2026-12-10): at Z 2 a three-pixel move is 1.5 counts, and
/// rounding it away makes slow motion disappear. <see cref="Counts"/> is that arithmetic and
/// <see cref="PointerAccumulator"/> is the state it needs — the session holds one, and nothing else
/// does.</para>
/// </summary>
public readonly record struct PointerScale(double X, double Y)
{
    /// <summary>
    /// The scale pair §5's table names for a mode, a tube and a zoom — the only place the table
    /// lives: the tube's Display rectangle (`design/beam-raster.md` §6.6) over the mode's picture
    /// (<see cref="FrameModes.PictureOf"/>), times the zoom.
    /// </summary>
    public static PointerScale Of(FrameMode mode, FrameMonitor monitor, int zoom)
    {
        MonitorGeometryTable table = MonitorGeometry.Of(monitor);
        (int columns, int rows) = FrameModes.PictureOf(mode);
        return new PointerScale(
            table.Display.Width / columns * zoom,
            table.Display.Height / rows * zoom);
    }

    /// <summary>The mode's own name, on the wire and in every projection — `low`, `medium`, `mono`.</summary>
    public static string NameOf(FrameMode mode) => mode switch
    {
        FrameMode.Low => "low",
        FrameMode.Medium => "medium",
        _ => "mono"
    };

    /// <summary>
    /// The whole counts one axis takes from <paramref name="hostPixels"/>, carrying the remainder in
    /// <paramref name="carry"/>. The scale is fractional and only the total is truncated — never the
    /// scale — toward zero, so a leftward move and a rightward one carry their fractions with the same
    /// sign as the motion and two opposite moves cancel exactly.
    /// </summary>
    public static int Counts(double hostPixels, double scale, ref double carry)
    {
        if (scale <= 0)
        {
            return 0;
        }

        double total = carry + (hostPixels / scale);
        int whole = (int)Math.Truncate(total);
        carry = total - whole;
        return whole;
    }
}

/// <summary>
/// The fraction a pointer's motion carries between two events, one per axis (§5's "the fraction
/// carried"). A session holds one of these for the pointer's life; a check drives it directly.
/// </summary>
public sealed class PointerAccumulator
{
    double _carryX;
    double _carryY;

    /// <summary>The two fractions as they stand — for a check, never for anything that decides.</summary>
    public double CarryX => _carryX;

    /// <summary>The Y axis's fraction.</summary>
    public double CarryY => _carryY;

    /// <summary>
    /// Takes one motion, in host pixels, at <paramref name="scale"/>, and answers the whole counts each
    /// axis owes the machine — the pair the chip's <c>Move</c> is called with.
    /// </summary>
    public (int Dx, int Dy) Take(double hostDx, double hostDy, PointerScale scale) => (
        PointerScale.Counts(hostDx, scale.X, ref _carryX),
        PointerScale.Counts(hostDy, scale.Y, ref _carryY));

    /// <summary>Forgets both fractions — a mode or zoom change is a new scale, not a rounding debt.</summary>
    public void Reset()
    {
        _carryX = 0;
        _carryY = 0;
    }
}

/// <summary>
/// The host's reading of `$FF8260`'s low bits, as <see cref="PointerScale"/> consumes it and as the
/// `mode` member of the `screen-geometry` and `status` projections reports it.
/// </summary>
public static class FrameModes
{
    /// <summary>The mode name, on the wire and in the projections.</summary>
    public static string NameOf(FrameMode mode) => PointerScale.NameOf(mode);

    /// <summary>
    /// The picture's own size in emulated pixels — what the status bar names instead of the tube's colour
    /// (`#265`): low res is 320 × 200 in 16 colours, medium 640 × 200 in 4, the SM124's high res 640 × 400.
    /// </summary>
    public static (int Columns, int Rows) PictureOf(FrameMode mode) => mode switch
    {
        FrameMode.Low => (320, 200),
        FrameMode.Medium => (640, 200),
        _ => (640, 400)
    };

    /// <summary>The picture's size as the status bar prints it — `320 × 200`, `640 × 200`, `640 × 400`.</summary>
    public static string ResolutionOf(FrameMode mode)
    {
        (int columns, int rows) = PictureOf(mode);
        return $"{columns} × {rows}";
    }

    /// <summary>The mode a tube shows before its guest has written `$FF8260`: low res on the colour tube, high res on the SM124.</summary>
    public static FrameMode Cold(FrameMonitor monitor) =>
        monitor == FrameMonitor.Mono ? FrameMode.Mono : FrameMode.Low;
}
