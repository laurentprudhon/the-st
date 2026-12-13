using System.Collections.Immutable;
using System.Text.Json;

namespace TheST.Emulator.Input;

/// <summary>
/// The machine's keyboard as a physical grid — <c>research/keyboard-rows.json</c>, schema
/// <c>the-st/keyboard-rows/1</c> — read once, before the page's first fetch (#264).
/// </summary>
/// <para>
/// <b>The grid is the places; the image's table is the characters.</b> The projection walks the
/// image's 128-column table for its legends (<see cref="Seam.ProjectionSource.KeyboardJson"/>), and it
/// cannot walk it for its <i>rows</i>: the keypad's run is column-major in the matrix, and the function
/// row, Help, Undo and the modifiers carry no character at all, so no order over the positions is the
/// keyboard's order. This file is that order, transcribed once from the machine's own keyboard.
/// </para>
/// <para>
/// <b>One grid, every language.</b> AZERTY, QWERTZ and the Nordic images move legends, not slots, so a
/// shell draws the same 95 keys whatever image it booted and the legends follow the image's table. A
/// row here knows nothing about a character: a slot is a position, a width in key units and its kind.
/// </para>
/// <para>
/// <b>The parse is strict, and the strictness is the type.</b> A slot outside 0–127, a position two
/// slots share, a row with no slot, a width that is not one the page can draw — each is a refusal here
/// rather than a panel that quietly loses a key. <c>scripts/check-keyboard-rows.py</c> grades the same
/// file against a reference image; this parse is what the machine's own answer stands on.
/// </para>
public sealed class KeyboardGrid
{
    /// <summary>The shape this parser compiles against; the page and the study share it.</summary>
    public const string Schema = "the-st/keyboard-rows/1";

    /// <summary>The columns an image's table indexes — a slot is one of these.</summary>
    public const int Columns = 128;

    /// <summary>The widths the page draws, in key units: a key, half again, two, and the space bar.</summary>
    public static ImmutableArray<double> Widths { get; } = [1.0, 1.5, 2.0, 8.5];

    readonly ImmutableArray<GridRow> _rows;

    KeyboardGrid(ImmutableArray<GridRow> rows)
    {
        _rows = rows;
    }

    /// <summary>The six rows, in the keyboard's own reading order.</summary>
    public ImmutableArray<GridRow> Rows => _rows;

    /// <summary>Every slot, in the rows' order — the page's own walk.</summary>
    public IEnumerable<GridSlot> Slots => _rows.SelectMany(row => row.Slots);

    /// <summary>Reads the file — <see cref="Parse"/> plus the file system.</summary>
    public static KeyboardGrid Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Parses the file's text, and refuses everything the panel could not draw.</summary>
    public static KeyboardGrid Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var schema = root.GetProperty("schema").GetString();
        if (schema != Schema)
        {
            throw new InvalidDataException($"keyboard-rows: schema '{schema}' is not '{Schema}'");
        }

        var rows = ImmutableArray.CreateBuilder<GridRow>();
        var seen = new HashSet<int>();

        foreach (var row in root.GetProperty("rows").EnumerateArray())
        {
            var rowName = row.GetProperty("name").GetString() ?? "?";
            var slots = ImmutableArray.CreateBuilder<GridSlot>();
            double previousLeft = double.NegativeInfinity;
            double previousWidth = 0;

            foreach (var slot in row.GetProperty("slots").EnumerateArray())
            {
                int position = slot.GetProperty("position").GetInt32();
                double left = slot.GetProperty("left").GetDouble();
                double width = slot.GetProperty("width").GetDouble();
                string kind = slot.GetProperty("class").GetString() ?? "?";
                int height = slot.TryGetProperty("height", out var tall) ? tall.GetInt32() : 1;
                string? name = slot.TryGetProperty("name", out var word) ? word.GetString() : null;

                if (position < 0 || position >= Columns)
                {
                    throw new InvalidDataException($"keyboard-rows: row '{rowName}' holds position {position}, outside 0–{Columns - 1}");
                }

                if (!seen.Add(position))
                {
                    throw new InvalidDataException($"keyboard-rows: position {position} is two slots — one cell, one key");
                }

                if (!Widths.Contains(width))
                {
                    throw new InvalidDataException($"keyboard-rows: row '{rowName}' gives position {position} a width of {width}, which the page does not draw");
                }

                if (left < previousLeft || left < previousLeft + previousWidth)
                {
                    throw new InvalidDataException($"keyboard-rows: row '{rowName}' puts position {position} on top of the slot before it");
                }

                if (height is not (1 or 2))
                {
                    throw new InvalidDataException($"keyboard-rows: row '{rowName}' gives position {position} a height of {height}; a key is one row or two");
                }

                if (name is not null && name.Trim().Length == 0)
                {
                    throw new InvalidDataException($"keyboard-rows: row '{rowName}' gives position {position} an empty name");
                }

                slots.Add(new GridSlot(position, name, left, width, KindOf(kind, rowName), height));
                previousLeft = left;
                previousWidth = width;
            }

            if (slots.Count == 0)
            {
                throw new InvalidDataException($"keyboard-rows: row '{rowName}' holds no slot");
            }

            rows.Add(new GridRow(rowName, slots.ToImmutable()));
        }

        if (rows.Count == 0)
        {
            throw new InvalidDataException("keyboard-rows: no row");
        }

        return new KeyboardGrid(rows.ToImmutable());
    }

    static GridClass KindOf(string kind, string row) => kind switch
    {
        "legend" => GridClass.Legend,
        "keypad" => GridClass.Keypad,
        "chrome" => GridClass.Chrome,
        "modifier" => GridClass.Modifier,
        _ => throw new InvalidDataException($"keyboard-rows: row '{row}' names class '{kind}', which is not one of the four")
    };

    /// <summary>One row of the keyboard, as the page draws one line.</summary>
    public sealed record GridRow(string Name, ImmutableArray<GridSlot> Slots);

    /// <summary>
    /// One key: the matrix position it answers, the word on its cap where the cap carries one, where it
    /// sits on the keyboard (in key units from the left edge), how wide, how tall, and which of the four
    /// kinds it is. A key with no <paramref name="Name"/> carries the image's characters instead — which
    /// is why the grid holds no character at all.
    /// </summary>
    public sealed record GridSlot(int Position, string? Name, double Left, double Width, GridClass Class, int Height);
}

/// <summary>
/// A slot's kind. It is the key's own fact and not the image's: <see cref="Legend"/> and
/// <see cref="Keypad"/> are the keys that print something, <see cref="Chrome"/> and
/// <see cref="Modifier"/> the ones that print nothing — which is what makes the grid, and not the
/// projection, the source of rows (#264's two conclusions).
/// </summary>
public enum GridClass
{
    /// <summary>A key whose position prints a character in the image's table.</summary>
    Legend,

    /// <summary>One of the keypad's eighteen.</summary>
    Keypad,

    /// <summary>A key that prints nothing: the ten function keys, Help, Undo.</summary>
    Chrome,

    /// <summary>Control, the two Shifts, Alternate, Caps Lock.</summary>
    Modifier,
}
