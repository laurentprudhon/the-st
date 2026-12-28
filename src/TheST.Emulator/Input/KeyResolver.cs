namespace TheST.Emulator.Input;

/// <summary>The modifiers the host is holding when a key goes down.</summary>
/// <remarks>
/// Shift is here because a character's entry decides whether the <i>machine</i> must see Shift, and the
/// host's own Shift key has already been sent as a key by position (ADR 0017 §3.3, #685) — so the
/// resolver only supplies the difference: Shift made when the entry needs it and the host holds none,
/// Shift cut when the host holds it and the entry needs none, and Shift restored to what the host still
/// holds on the release. Control and Alt are passed through untouched; Alt is additionally what
/// unlocks an image's Alt layer (ADR 0017 §3.3 step 4). The host's Caps Lock is <b>not</b> read.
/// </remarks>
[Flags]
public enum HeldModifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alternate = 4,
}

/// <summary>
/// One host keystroke as the resolver receives it: the character the host's own layout produced (0 for a
/// key that carries none — an arrow, an F-key, a modifier), the block its physical key sits in, the
/// machine's position of that key (-1 when the wire carried none — a V1 <c>post</c>, where the
/// character's own code point is the host identity), and the modifiers held at that instant.
/// </summary>
/// <remarks>
/// The character is an <see cref="int"/> code point, never a <see cref="char"/>: the charsets carry
/// U+00A0…U+2122, and `’` is U+2019 — a <c>char</c> would work for the Latin-1 ones and truncate the rest.
/// </remarks>
public readonly record struct KeyStroke(int Character, KeyBlock Block, int Position, HeldModifiers Held);

/// <summary>Where a resolved position came from — which of the image's own lookups answered.</summary>
public enum ResolutionSource
{
    /// <summary>Nothing can be sent.</summary>
    None,

    /// <summary>The unshifted column.</summary>
    Normal,

    /// <summary>The shifted column.</summary>
    Shifted,

    /// <summary>The image's Alt pair list.</summary>
    Alternate,

    /// <summary>The position rule: the host key's own position (ADR 0017 §3.1's third policy).</summary>
    Position,
}

/// <summary>One key to send: its position, whether the machine must see Shift for it, and where it came from.</summary>
public readonly record struct KeyTarget(int Position, bool NeedsShift, ResolutionSource Source);

/// <summary>
/// The resolver: a character becomes a position in the image's own table (ADR 0017 §3.1–§3.3,
/// <c>design/input-path.md</c> §6), and a keystroke becomes the make and break bytes to send.
/// </summary>
/// <para>
/// <b>The join, in the decoder's own order</b> (<c>roms/emutos-1.4/src/bios/ikbd.c:580-690</c>): the
/// character becomes a code in the image's charset (ASCII identity, the national block through that
/// charset's table, or ADR 0017 §3.1's ASCII fallback list for the typographic variants the machine has
/// no glyph for); the code is searched in the <b>unshifted</b> column first and the <b>shifted</b> one
/// second, with the stroke's own block deciding between two matching positions and the main block
/// answering when the intended one has no match; the <b>Alt layer</b> is consulted only when the code
/// exists in neither column and the chord carried Alt; and a character with no position falls to the
/// host key's own position. <b>The Caps column is never searched</b>: it is what the machine prints while
/// its own Caps key is latched, which is a state the emulator neither reads nor compensates for
/// (ADR 0017 §3.2).
/// </para>
/// <para>
/// <b>The Shift wrapper is per key, because the criterion's sentence spans two events.</b> The host's
/// Shift key is itself a key posted by position (ADR 0017 §3.3, #685), so the machine's Shift already
/// tracks the host's — the wrapper supplies only the difference a character entry asks for: a press
/// emits <c>$2A</c> before the make when the entry needs Shift and the host holds none, and cuts the
/// host's Shift with its break when the host holds Shift and the entry does not need it; the release
/// restores Shift to what the host still holds — a make for a cut key only while that key is still
/// down, and the break of a made Shift only while the host's own Shift key is not. The wrapper stays
/// pending between the two events, so <see cref="ReleaseAll"/> can retire every key the host has
/// pressed when focus is lost: nothing is left stuck on the machine (ADR 0017 §3.3's last rule).
/// </para>
/// <para>
/// <b>A keystroke may become more than one position.</b> The ellipsis is the one character whose ASCII
/// equivalent is a string — `…` falls back to `...` (ADR 0017 §3.1) — so a stroke resolves to up to three
/// targets and presses them as taps, the last one held for the release. Everything else is one target.
/// </para>
public sealed class KeyResolver
{
    /// <summary>The longest a stroke resolves to: `…` and its three periods.</summary>
    public const int MaxTargets = 3;

    /// <summary>
    /// The most bytes one press emits: up to two Shift cuts, three makes and two breaks between them.
    /// </summary>
    public const int MaxPressBytes = 7;

    /// <summary>The most bytes one release emits: the last break and the wrapper's restore.</summary>
    public const int MaxReleaseBytes = 3;

    /// <summary>
    /// The most bytes <see cref="ReleaseAll"/> emits: one break and two restores for each of the
    /// keyboard's 95 keys.
    /// </summary>
    public const int MaxReleaseAllBytes = 4 * KeyboardPositions.Count;

    /// <summary>ST scancode of the left Shift — the one a made wrapper sends and releases.</summary>
    public const byte ShiftMake = 0x2A;

    /// <summary>Its break; the cut of the host's left Shift and a made wrapper's release.</summary>
    public const byte ShiftBreak = 0xAA;

    /// <summary>ST scancode of the right Shift — the host key whose cut the wrapper names.</summary>
    public const byte ShiftRightMake = 0x36;

    /// <summary>Its break.</summary>
    public const byte ShiftRightBreak = 0xB6;

    const int CutLeft = 1;
    const int CutRight = 2;
    const int CutLegacy = 4;

    /// <summary>Apostrophe: the ASCII equivalent of both curly single quotes.</summary>
    static readonly int[] Apostrophe = [0x27];

    /// <summary>Quotation mark: both curly double quotes.</summary>
    static readonly int[] Quotation = [0x22];

    /// <summary>Hyphen-minus: the en and em dashes.</summary>
    static readonly int[] Hyphen = [0x2D];

    /// <summary>Three periods: the ellipsis.</summary>
    static readonly int[] Ellipsis = [0x2E, 0x2E, 0x2E];

    /// <summary>A space: the non-breaking space.</summary>
    static readonly int[] Space = [0x20];

    readonly KeyboardLayout _layout;
    readonly List<PendingKey> _pending = [];

    /// <summary>A resolver bound to one layout id — constructed from the image, never consulted per keystroke.</summary>
    public KeyResolver(KeyboardLayouts data, string layoutId)
    {
        _layout = data.Layout(layoutId);
    }

    public KeyboardLayout Layout => _layout;

    /// <summary>How many keys the host has pressed and not released, and whose wrapper is still pending.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// ADR 0017 §3.1's fallback list: the typographic variants the machine has no glyph for become their
    /// ASCII equivalents. This is the only place the emulator edits what the user typed.
    /// </summary>
    public static ReadOnlySpan<int> AsciiFallback(int character) => character switch
    {
        0x2018 or 0x2019 => Apostrophe,
        0x201C or 0x201D => Quotation,
        0x2013 or 0x2014 => Hyphen,
        0x2026 => Ellipsis,
        0x00A0 => Space,
        _ => default,
    };

    /// <summary>
    /// Where a stroke goes: up to <see cref="MaxTargets"/> positions, in the order they must be typed.
    /// Zero means nothing can be sent (no character and no valid position) — never a fabricated key.
    /// </summary>
    public int Resolve(KeyStroke stroke, Span<KeyTarget> targets)
    {
        var held = (stroke.Held & HeldModifiers.Shift) != 0;
        if (stroke.Character == 0)
        {
            return PositionTarget(stroke, held, targets);
        }

        var expansion = AsciiFallback(stroke.Character);
        var count = expansion.IsEmpty ? 1 : expansion.Length;
        var at = 0;
        for (var i = 0; i < count; i++)
        {
            var character = expansion.IsEmpty ? stroke.Character : expansion[i];
            if (!TryTarget(character, stroke, out var target))
            {
                return PositionTarget(stroke, held, targets);
            }

            targets[at++] = target;
        }

        return at;
    }

    /// <summary>
    /// The press: the wrapper's make if the entry needs Shift and the host holds none, or the break of the
    /// host's held Shift key(s) when the host holds Shift and the entry does not need it; then the make —
    /// plus a break between the taps of a multi-character fallback. A key with no character (a modifier,
    /// an arrow) goes by position and Shift passes through untouched. The wrapper stays pending for
    /// <see cref="Release"/>.
    /// </summary>
    public int Press(KeyStroke stroke, Span<byte> bytes)
    {
        Span<KeyTarget> targets = stackalloc KeyTarget[MaxTargets];
        var count = Resolve(stroke, targets);
        if (count == 0)
        {
            return 0;
        }

        var at = 0;
        var shiftSent = false;
        var cut = 0;
        if (targets[0].Source != ResolutionSource.Position)
        {
            var held = (stroke.Held & HeldModifiers.Shift) != 0;
            var needs = targets[0].NeedsShift;
            if (needs && !held)
            {
                bytes[at++] = ShiftMake;
                shiftSent = true;
            }
            else if (!needs && held)
            {
                // The host's own Shift key(s) are pending strokes by position; cut the ones held, so the
                // machine prints the unshifted entry. A V1 post carried no modifier key: keep the
                // wrapper's $AA with the restore on the release, as before (#685).
                if (HeldByHost(ShiftMake))
                {
                    bytes[at++] = ShiftBreak;
                    cut |= CutLeft;
                }

                if (HeldByHost(ShiftRightMake))
                {
                    bytes[at++] = ShiftRightBreak;
                    cut |= CutRight;
                }

                if (cut == 0)
                {
                    bytes[at++] = ShiftBreak;
                    cut = CutLegacy;
                }
            }
        }

        for (var i = 0; i < count; i++)
        {
            bytes[at++] = (byte)targets[i].Position;
            if (i < count - 1)
            {
                bytes[at++] = (byte)(targets[i].Position | 0x80);
            }
        }

        Remember(new PendingKey(HostId(stroke), targets[count - 1].Position, shiftSent, cut));
        return at;
    }

    /// <summary>
    /// The release: the break of the position the press left held, then the wrapper's restore — Shift
    /// released when the press made it and the host's own Shift key is not down, and Shift re-made for
    /// each cut key the host is still holding (so a Shift released mid-stroke is never re-latched). A
    /// release with no press pending emits nothing.
    /// </summary>
    public int Release(KeyStroke stroke, Span<byte> bytes)
    {
        var host = HostId(stroke);
        for (var i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Host != host)
            {
                continue;
            }

            var key = _pending[i];
            _pending.RemoveAt(i);

            var at = 0;
            bytes[at++] = (byte)(key.Make | 0x80);
            if (key.ShiftSent)
            {
                // Our made Shift has an owner once the host's own Shift key is down; otherwise retire it.
                if (!HeldByHost(ShiftMake))
                {
                    bytes[at++] = ShiftBreak;
                }
            }
            else if (key.Cut != 0)
            {
                if ((key.Cut & CutLeft) != 0 && HeldByHost(ShiftMake))
                {
                    bytes[at++] = ShiftMake;
                }

                if ((key.Cut & CutRight) != 0 && HeldByHost(ShiftRightMake))
                {
                    bytes[at++] = ShiftRightMake;
                }

                if ((key.Cut & CutLegacy) != 0 && (stroke.Held & HeldModifiers.Shift) != 0)
                {
                    bytes[at++] = ShiftMake;
                }
            }

            return at;
        }

        return 0;
    }

    /// <summary>
    /// The host lost focus: every key it has pressed gets its break, every made wrapper its Shift
    /// release, and every legacied cut its restore (a cut key the host held is itself in the list and
    /// gets its break), in the order the presses arrived — so no key and no Shift is left latched on the
    /// machine.
    /// </summary>
    public int ReleaseAll(Span<byte> bytes)
    {
        var at = 0;
        foreach (var key in _pending)
        {
            bytes[at++] = (byte)(key.Make | 0x80);
            if (key.ShiftSent)
            {
                bytes[at++] = ShiftBreak;
            }
            else if ((key.Cut & CutLegacy) != 0)
            {
                bytes[at++] = ShiftMake;
            }
        }

        _pending.Clear();
        return at;
    }

    void Remember(PendingKey key)
    {
        for (var i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Host == key.Host)
            {
                _pending[i] = key;   // the host suppresses auto-repeat (§3.3); a second press replaces
                return;
            }
        }

        _pending.Add(key);
    }

    /// <summary>
    /// The host key's own identity across its press and release (#685): the machine position the wire
    /// carried when it carried one, else the character's code point — the only id a V1 <c>post</c> has.
    /// </summary>
    static int HostId(in KeyStroke stroke) => stroke.Position >= 0 ? stroke.Position : stroke.Character;

    /// <summary>Whether the host is holding the Shift key at <paramref name="make"/> (a pending stroke).</summary>
    bool HeldByHost(int make)
    {
        foreach (var key in _pending)
        {
            if (key.Make == make)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The position rule: the host key's own position, Shift passing through untouched.</summary>
    static int PositionTarget(KeyStroke stroke, bool held, Span<KeyTarget> targets)
    {
        if ((uint)stroke.Position > KeyboardLayout.Columns - 1)
        {
            return 0;
        }

        targets[0] = new KeyTarget(stroke.Position, held, ResolutionSource.Position);
        return 1;
    }

    bool TryTarget(int character, KeyStroke stroke, out KeyTarget target)
    {
        var code = _layout.Charset.ToCode(character);
        if (code < 0)
        {
            target = default;
            return false;
        }

        if (TryFind(code, stroke.Block, out target))
        {
            return true;
        }

        if ((stroke.Held & HeldModifiers.Alternate) != 0 && TryAlternate(code, stroke.Block, out target))
        {
            return true;
        }

        target = default;
        return false;
    }

    /// <summary>
    /// The search: the unshifted column before the shifted one, and the stroke's block before the main
    /// block — so a keypad `1` is <c>$6D</c>, a main-row `1` is <c>$02</c>, and a character the keypad
    /// does not print (a letter) answers from the main block. The Caps column is not among the columns.
    /// </summary>
    bool TryFind(int code, KeyBlock block, out KeyTarget target)
    {
        foreach (var column in Columns)
        {
            if (TryScan(column, code, block, out var position) ||
                (block != KeyBlock.Main && TryScan(column, code, KeyBlock.Main, out position)))
            {
                var shifted = column == KeyColumn.Shifted;
                target = new KeyTarget(position, shifted, shifted ? ResolutionSource.Shifted : ResolutionSource.Normal);
                return true;
            }
        }

        target = default;
        return false;
    }

    static ReadOnlySpan<KeyColumn> Columns => [KeyColumn.Normal, KeyColumn.Shifted];

    bool TryScan(KeyColumn column, int code, KeyBlock block, out int position)
    {
        var table = column == KeyColumn.Normal ? _layout.Normal : _layout.Shifted;
        for (var at = 0; at < table.Length; at++)
        {
            if (table[at] == code && KeyboardPositions.BlockOf(at) == block)
            {
                position = at;
                return true;
            }
        }

        position = -1;
        return false;
    }

    /// <summary>
    /// The image's Alt layer: only the pair-list shape exists in the data (no image here carries a
    /// <c>DUAL_KEYBOARD</c> second table), and the stroke's block decides first, as the columns do.
    /// </summary>
    bool TryAlternate(int code, KeyBlock block, out KeyTarget target)
    {
        foreach (var pair in _layout.Alt.Pairs)
        {
            if (pair.Code != code)
            {
                continue;
            }

            if (KeyboardPositions.BlockOf(pair.Position) == block)
            {
                target = new KeyTarget(pair.Position, false, ResolutionSource.Alternate);
                return true;
            }
        }

        foreach (var pair in _layout.Alt.Pairs)
        {
            if (pair.Code == code)
            {
                target = new KeyTarget(pair.Position, false, ResolutionSource.Alternate);
                return true;
            }
        }

        target = default;
        return false;
    }

    readonly record struct PendingKey(int Host, int Make, bool ShiftSent, int Cut);
}
