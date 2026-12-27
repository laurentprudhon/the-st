using System.Collections.Immutable;
using System.Globalization;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One rectangle in the figure's own coordinates, for the geometry audit.</summary>
internal readonly record struct FigureBox(double X, double Y, double W, double H)
{
    public double Right => X + W;

    public double Bottom => Y + H;
}

/// <summary>
/// The figure kit's ink and its two colour catalogues (#571): the wire groups of a block diagram and
/// the kinds of an address/record/bit layout. The words are the book's own where the book has them
/// (`book/tools/draw-blocks.py`'s GROUPS, its BAND_COLOURS); the guide adds the ones its own
/// figures name. An unknown word is a build failure, never a silent grey.
/// </summary>
internal static class FigurePaint
{
    public const string Font = "'DejaVu Sans', 'Helvetica Neue', Helvetica, Arial, sans-serif";

    public const string Ink = "#111111";
    public const string Muted = "#555555";
    public const string Dim = "#888888";
    public const string Rule = "#c9c9c9";
    public const string BoxFill = "#f6f7f9";
    public const string BoxStroke = "#333333";
    public const string Paper = "#ffffff";

    /// <summary>The wire groups, in legend order: name, line colour, legend text.</summary>
    public static readonly ImmutableArray<(string Name, string Colour, string Legend)> Groups =
    [
        ("bus", "#1f4e79", "the CPU bus"),
        ("memory", "#2e7d6f", "the memory interface"),
        ("video", "#6a3d9a", "the display fetch"),
        ("sound", "#2f7d32", "the sound path"),
        ("interrupt", "#b3261e", "interrupts"),
        ("select", "#6b6b6b", "address decode"),
        ("input", "#b35c00", "input links"),
        ("grant", "#a0306f", "bus ownership"),
        ("storage", "#8a5a00", "the disk path"),
        ("flow", "#1f4e79", "a control step"),
        ("data", "#2e7d6f", "data moving"),
        ("state", "#6a3d9a", "a state change"),
        ("trigger", "#b35c00", "an input event"),
    ];

    /// <summary>The layout kinds (bands, records, bit plates): name, fill, ink.</summary>
    public static readonly ImmutableArray<(string Name, string Fill, string Ink)> Kinds =
    [
        ("ram", "#2e7d6f", "#ffffff"),
        ("rom", "#1f4e79", "#ffffff"),
        ("cartridge", "#8a5a00", "#ffffff"),
        ("io", "#6a3d9a", "#ffffff"),
        ("input", "#3c6e9f", "#ffffff"),
        ("screen", "#8a5a00", "#ffffff"),
        ("storage", "#2e7d6f", "#ffffff"),
        ("sound", "#6a3d9a", "#ffffff"),
        ("system", "#5f5f5f", "#ffffff"),
        ("fault", "#e6e6e6", "#444444"),
        ("hole", "#e6e6e6", "#444444"),
        ("free", "#efefef", "#444444"),
        ("code", "#4a4a4a", "#ffffff"),
        ("data", "#1f4e79", "#ffffff"),
        ("workspace", "#3c6e9f", "#ffffff"),
        ("image", "#6a3d9a", "#ffffff"),
        ("header", "#8a5a00", "#ffffff"),
        ("palette", "#2f7d32", "#ffffff"),
        ("index", "#b35c00", "#ffffff"),
        ("colour", "#a0306f", "#ffffff"),
        ("plane", "#6b6b6b", "#ffffff"),
        ("bit", "#c9c9c9", "#444444"),
    ];

    public static bool TryGroup(string name, out string colour)
    {
        foreach ((string group, string ink, string _) in Groups)
        {
            if (string.Equals(group, name, StringComparison.Ordinal))
            {
                colour = ink;
                return true;
            }
        }

        colour = string.Empty;
        return false;
    }

    public static bool TryKind(string name, out string fill, out string ink)
    {
        foreach ((string kind, string fillColour, string inkColour) in Kinds)
        {
            if (string.Equals(kind, name, StringComparison.Ordinal))
            {
                fill = fillColour;
                ink = inkColour;
                return true;
            }
        }

        fill = string.Empty;
        ink = string.Empty;
        return false;
    }

    /// <summary>An SVG coordinate or size: invariant culture, at most one decimal, never `-0`.</summary>
    public static string N(double value)
    {
        double rounded = Math.Abs(value) < 0.05 ? 0 : value;
        return rounded.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public static string Esc(string text)
    {
        return text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
    }

    public static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        string current = string.Empty;
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > width)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = current.Length == 0 ? word : current + " " + word;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    /// <summary>Do two boxes overlap by more than <paramref name="pad"/> pixels on both axes?</summary>
    public static bool Hit(FigureBox a, FigureBox b, double pad = 0)
    {
        return !(a.Right <= b.X + pad || b.Right <= a.X + pad || a.Bottom <= b.Y + pad || b.Bottom <= a.Y + pad);
    }

    /// <summary>Does an axis-aligned segment touch a box (padded inward by <paramref name="pad"/>)?</summary>
    public static bool SegmentHits(double x1, double y1, double x2, double y2, FigureBox box, double pad = 0)
    {
        if (Math.Abs(y1 - y2) < 0.001)
        {
            double left = Math.Min(x1, x2);
            double right = Math.Max(x1, x2);
            return y1 > box.Y + pad && y1 < box.Bottom - pad && right > box.X + pad && left < box.Right - pad;
        }

        if (Math.Abs(x1 - x2) < 0.001)
        {
            double top = Math.Min(y1, y2);
            double bottom = Math.Max(y1, y2);
            return x1 > box.X + pad && x1 < box.Right - pad && bottom > box.Y + pad && top < box.Bottom - pad;
        }

        return false;
    }
}
