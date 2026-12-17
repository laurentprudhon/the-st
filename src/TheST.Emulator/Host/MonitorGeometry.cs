using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>Which border crop of the tube's face the host shows (design/beam-raster.md §6.6).</summary>
public enum MonitorView
{
    /// <summary>The no-border crop: the hardware's display envelope.</summary>
    Minimum,

    /// <summary>The standard raster including its borders — the default view.</summary>
    Standard,

    /// <summary>The whole face: everything the tube can show.</summary>
    Maximum
}

/// <summary>A rectangle in face cells (floats), the unit every monitor geometry is stated in.</summary>
public readonly record struct FaceRect(double X, double Y, double Width, double Height)
{
    public double CenterX => X + (Width / 2.0);
    public double CenterY => Y + (Height / 2.0);
    public double Right => X + Width;
    public double Bottom => Y + Height;

    /// <summary>Whether this rectangle contains <paramref name="inner"/> (within a hair's tolerance).</summary>
    public bool Contains(FaceRect inner) =>
        inner.X >= X - 0.05 && inner.Y >= Y - 0.05
        && inner.Right <= Right + 0.05 && inner.Bottom <= Bottom + 0.05;
}

/// <summary>
/// The monitor geometry table for one simulated tube (design/beam-raster.md §6.6): the standard
/// <see cref="Display"/> rectangle and the three border crops, all in <b>face cells</b> — columns
/// are <c>(x + 0.5) × ReferenceSweep / Width</c> ticks; rows are the tube's vertical normalisation
/// over the standard field (313 lines colour, 501 mono).
/// </summary>
public sealed class MonitorGeometryTable
{
    internal MonitorGeometryTable(
        FrameMonitor monitor, int faceWidth, int faceHeight, int referenceSweep,
        double areaWidthMm, double areaHeightMm,
        FaceRect display, FaceRect minimum, FaceRect standard, FaceRect maximum)
    {
        Monitor = monitor;
        FaceWidth = faceWidth;
        FaceHeight = faceHeight;
        ReferenceSweep = referenceSweep;
        AreaWidthMm = areaWidthMm;
        AreaHeightMm = areaHeightMm;
        Display = display;
        Minimum = minimum;
        Standard = standard;
        Maximum = maximum;
    }

    public FrameMonitor Monitor { get; }
    public int FaceWidth { get; }
    public int FaceHeight { get; }
    public int ReferenceSweep { get; }

    /// <summary>The tube's visible area in millimetres (216 × 160 colour, 210 × 130 mono).</summary>
    public double AreaWidthMm { get; }
    public double AreaHeightMm { get; }

    /// <summary>The tube's area aspect — square cells on that area.</summary>
    public double AreaAspect => AreaWidthMm / AreaHeightMm;

    /// <summary>The standard <c>DE</c> window: the centring key (design §6.6).</summary>
    public FaceRect Display { get; }

    /// <summary>The no-border crop: the hardware's display envelope.</summary>
    public FaceRect Minimum { get; }

    /// <summary>The standard raster including its borders — the default view.</summary>
    public FaceRect Standard { get; }

    /// <summary>The whole face.</summary>
    public FaceRect Maximum { get; }

    /// <summary>The border crop a view names.</summary>
    public FaceRect Crop(MonitorView view) => view switch
    {
        MonitorView.Minimum => Minimum,
        MonitorView.Maximum => Maximum,
        _ => Standard
    };

    /// <summary>
    /// A crop of <paramref name="width"/> × <paramref name="height"/> face cells centred on
    /// <see cref="Display"/>'s centre, clamped to the face (the host's own zoom between the three
    /// views). When the face's edge bites the crop shifts inwards, so the display stays inside it.
    /// </summary>
    public FaceRect CropCentred(double width, double height)
    {
        width = Math.Clamp(width, 1.0, FaceWidth);
        height = Math.Clamp(height, 1.0, FaceHeight);

        double x = Display.CenterX - (width / 2.0);
        double y = Display.CenterY - (height / 2.0);

        x = Math.Clamp(x, 0.0, FaceWidth - width);
        y = Math.Clamp(y, 0.0, FaceHeight - height);
        return new FaceRect(x, y, width, height);
    }

    /// <summary>A crop of the same size as <paramref name="view"/>, centred on the display.</summary>
    public FaceRect CropCentred(MonitorView view)
    {
        FaceRect crop = Crop(view);
        return CropCentred(crop.Width, crop.Height);
    }
}

/// <summary>
/// The Emulator's monitor geometry table — design/beam-raster.md §6.6 verbatim, per simulated tube
/// in face cells: the colour tube's 1024 × 758 face (2 ticks a column, 216 × 160 mm) and the SM124's
/// 896 × 555 one (1 tick a column, 210 × 130 mm).
/// </summary>
public static class MonitorGeometry
{
    /// <summary>The colour tube (SC1224 class): 1024 × 758 face, 2 ticks/column, 216 × 160 mm.</summary>
    public static readonly MonitorGeometryTable Colour = new(
        FrameMonitor.Colour,
        faceWidth: 1024,
        faceHeight: 758,
        referenceSweep: 2048,
        areaWidthMm: 216,
        areaHeightMm: 160,
        display: new FaceRect(112, 152.6, 640, 484.3),
        minimum: new FaceRect(16, 82.3, 920, 663.6),
        standard: new FaceRect(56, 58.1, 840, 687.8),
        maximum: new FaceRect(0, 0, 1024, 758));

    /// <summary>The SM124: 896 × 555 face, 1 tick/column, 210 × 130 mm.</summary>
    public static readonly MonitorGeometryTable Mono = new(
        FrameMonitor.Mono,
        faceWidth: 896,
        faceHeight: 555,
        referenceSweep: 896,
        areaWidthMm: 210,
        areaHeightMm: 130,
        display: new FaceRect(16, 73.1, 640, 443.2),
        minimum: new FaceRect(16, 73.1, 640, 443.2),
        standard: new FaceRect(0, 0, 736, 555),
        maximum: new FaceRect(0, 0, 896, 555));

    /// <summary>The table for the tube plugged in.</summary>
    public static MonitorGeometryTable Of(FrameMonitor monitor) =>
        monitor == FrameMonitor.Mono ? Mono : Colour;

    /// <summary>The face rectangle a tube's kind shows (for the snapshot's geometry).</summary>
    public static (int Width, int Height) FaceOf(FrameRaster raster) =>
        raster == FrameRaster.Mono ? (896, 555) : (1024, 758);
}
