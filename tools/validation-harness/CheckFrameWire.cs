// ============================================================================================
// check-frame-rgba — H1, and check-frame-rect — H2 (`design/validation.md` §5a, `design/host-layer.md` §10).
//
// H1: the 0RGB → RGBA8 expansion. A known word becomes the known four bytes, alpha is 255, and the
// 4-bit channels are ×17 exactly — the whole of the format's definition, checked on the arithmetic
// rather than on a picture nobody can read.
//
// H2: the rectangle diff against the last frame *sent*. Two buffers become the expected rect list:
// no change, one changed pixel, a changed row, two rows that merge, two spans that do not, and a
// full-raster change. The last rows drive the encoder instead of the diff, because "against the last
// frame sent" is the encoder's rule: an uncommitted message (a socket write that failed) leaves the
// change to be carried again.
//
// No machine, no clock, no image: the Emulator's own types, and every expectation recomputed here.
// ============================================================================================

using System.Collections.Immutable;
using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class FrameWireChecks
{
    static int _failures;

    const int Columns = 16;
    const int Rows = 4;

    internal static int RunRgba()
    {
        _failures = 0;
        Console.WriteLine("check-frame-rgba — H1: the 0RGB word expanded to RGBA8, ×17 a channel, alpha 255");
        Console.WriteLine();

        KnownWords();
        EveryChannel();
        TheRasterIsWhole();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "frame-rgba PASS — the format is 'rgba8', 17 a channel, alpha 255"
            : $"frame-rgba FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    internal static int RunRects()
    {
        _failures = 0;
        Console.WriteLine("check-frame-rect — H2: the rectangle diff against the last frame sent");
        Console.WriteLine();

        NoChange();
        OnePixel();
        OneRow();
        TwoRowsMerge();
        TwoSpansDoNot();
        FullRaster();
        TheEncoderDiffsAgainstWhatWasSent();
        ThePageCannotRecoverFromASkippedMessage();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "frame-rect PASS — no change is no rect, a full change is one, and a failed send is carried again"
            : $"frame-rect FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- H1 ------------------------------------------------------------------------------------

    static void KnownWords()
    {
        Console.WriteLine("the known words — the design's own examples, byte by byte");

        (ushort word, byte r, byte g, byte b, string name)[] words =
        [
            (0x0000, 0x00, 0x00, 0x00, "black"),
            (0x0FFF, 0xFF, 0xFF, 0xFF, "white"),
            (0x0700, 0x77, 0x00, 0x00, "$700 — the palette's red"),
            (0x0070, 0x00, 0x77, 0x00, "$070 — its green"),
            (0x0007, 0x00, 0x00, 0x77, "$007 — its blue"),
            (0x0F00, 0xFF, 0x00, 0x00, "$F00 — full red, alpha 255"),
        ];

        foreach ((ushort word, byte r, byte g, byte b, string name) in words)
        {
            byte[] rgba = new byte[4];
            RgbaFormat.Expand([word], rgba);
            Check(rgba[0] == r && rgba[1] == g && rgba[2] == b && rgba[3] == 255,
                $"${word:X4} ({name}) is R {r} G {g} B {b} A 255",
                $"read R {rgba[0]} G {rgba[1]} B {rgba[2]} A {rgba[3]}");
        }
    }

    static void EveryChannel()
    {
        Console.WriteLine("every channel — 16 levels × 17 is the whole of 0…255, with no gap and no rounding");

        var offsets = new List<string>();
        for (int level = 0; level < 16; level++)
        {
            ushort word = (ushort)((level << 8) | (level << 4) | level);
            byte[] rgba = new byte[4];
            RgbaFormat.Expand([word], rgba);
            int expected = level * 17;
            if (rgba[0] != expected || rgba[1] != expected || rgba[2] != expected)
            {
                offsets.Add($"{level} → {rgba[0]}/{rgba[1]}/{rgba[2]}, expected {expected}");
            }
        }

        Check(offsets.Count == 0, "all sixteen levels expand to level × 17 on all three channels",
            offsets.Count == 0 ? "16 levels, 48 channel values, no disagreement" : string.Join("; ", offsets));

        Check(RgbaFormat.ChannelScale == 17 && RgbaFormat.Alpha == 255 && RgbaFormat.BytesPerPixel == 4,
            "the constant is the check's: `ChannelScale` 17, `Alpha` 255, four bytes a pixel",
            $"{RgbaFormat.ChannelScale} / {RgbaFormat.Alpha} / {RgbaFormat.BytesPerPixel}");

        Check(RgbaFormat.Name == "rgba8",
            "the format has a name the page asserts — 'rgba8', never discovered",
            $"'{RgbaFormat.Name}'");
    }

    static void TheRasterIsWhole()
    {
        Console.WriteLine("the raster is whole — §3: no crop and no doubling on the wire");

        var words = new ushort[840 * 284];
        for (int index = 0; index < words.Length; index++)
        {
            words[index] = (ushort)(index & 0x0FFF);
        }

        var rgba = new byte[840 * 284 * 4];
        RgbaFormat.Expand(words, rgba);

        Check(rgba.Length == 954_240,
            "840 × 284 words are 954 240 bytes of RGBA8 — the committed raster, not the window",
            $"{rgba.Length} bytes");

        int wrong = 0;
        for (int index = 0; index < words.Length; index++)
        {
            int at = index * 4;
            ushort word = words[index];
            if (rgba[at] != ((word >> 8) & 0xF) * 17
                || rgba[at + 1] != ((word >> 4) & 0xF) * 17
                || rgba[at + 2] != (word & 0xF) * 17
                || rgba[at + 3] != 255)
            {
                wrong++;
            }
        }

        Check(wrong == 0, "every one of the 238 560 pixels is its own word expanded",
            $"{wrong} disagreement(s) over 238 560 pixels");
    }

    // ---- H2 ------------------------------------------------------------------------------------

    static void NoChange()
    {
        Console.WriteLine("no change — a still screen is no rectangle at all");

        byte[] screen = Screen(fill: 0);
        byte[] same = (byte[])screen.Clone();
        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, same, Columns, Rows);
        Check(rects.IsEmpty, "two identical buffers produce no rect", $"{rects.Length} rect(s)");
    }

    static void OnePixel()
    {
        Console.WriteLine("one changed pixel — a 1 × 1 rect, and only that");

        byte[] screen = Screen(fill: 0);
        byte[] changed = (byte[])screen.Clone();
        Paint(changed, x: 3, y: 2, w: 1, h: 1);

        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, changed, Columns, Rows);
        Check(rects.Length == 1 && rects[0] == new FrameRect(3, 2, 1, 1),
            "the changed pixel at (3, 2) is one rect {3, 2, 1 × 1}",
            Describe(rects));
    }

    static void OneRow()
    {
        Console.WriteLine("a changed row — its span, and no other row");

        byte[] screen = Screen(fill: 0);
        byte[] changed = (byte[])screen.Clone();
        Paint(changed, x: 5, y: 1, w: 5, h: 1);

        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, changed, Columns, Rows);
        Check(rects.Length == 1 && rects[0] == new FrameRect(5, 1, 5, 1),
            "columns 5–9 on row 1 is one rect {5, 1, 5 × 1}",
            Describe(rects));
    }

    static void TwoRowsMerge()
    {
        Console.WriteLine("two rows, one span — one rect, because a rect is a run of rows");

        byte[] screen = Screen(fill: 0);
        byte[] changed = (byte[])screen.Clone();
        Paint(changed, x: 8, y: 1, w: 2, h: 2);

        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, changed, Columns, Rows);
        Check(rects.Length == 1 && rects[0] == new FrameRect(8, 1, 2, 2),
            "the same two columns on two rows is one rect {8, 1, 2 × 2}",
            Describe(rects));
    }

    static void TwoSpansDoNot()
    {
        Console.WriteLine("two rows, two spans — two rects, and the empty row between them splits nothing");

        byte[] screen = Screen(fill: 0);
        byte[] changed = (byte[])screen.Clone();
        Paint(changed, x: 1, y: 0, w: 1, h: 1);
        Paint(changed, x: 10, y: 2, w: 3, h: 1);

        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, changed, Columns, Rows);
        Check(rects.Length == 2
              && rects[0] == new FrameRect(1, 0, 1, 1)
              && rects[1] == new FrameRect(10, 2, 3, 1),
            "rows 0 and 2 with different spans are two rects, in row order",
            Describe(rects));
    }

    static void FullRaster()
    {
        Console.WriteLine("a full-raster change — one rect covering the raster, as §3 says");

        byte[] screen = Screen(fill: 0);
        byte[] changed = Screen(fill: 1);

        ImmutableArray<FrameRect> rects = ScreenDiff.Rects(screen, changed, Columns, Rows);
        Check(rects.Length == 1 && rects[0] == new FrameRect(0, 0, Columns, Rows),
            "every pixel changed is one rect covering all 16 × 4",
            Describe(rects));
    }

    static void TheEncoderDiffsAgainstWhatWasSent()
    {
        Console.WriteLine("the encoder — the diff is against the frame sent, and a failed send is carried again");

        var encoder = new FrameWireEncoder();
        var surface = new FrameSurface(FrameRaster.Colour, Columns, Rows, Frame: 1, FirstTick: 641_024, FrameMs: 20.0);
        byte[] screen = Screen(fill: 0);

        FrameMessage? first = encoder.Begin(surface, screen);
        Check(first is { } full && full.Rects.Length == 1 && full.Rects[0] == new FrameRect(0, 0, Columns, Rows),
            "the first frame is a full-raster rect — the client has nothing to diff against",
            first?.Describe() ?? "no message");

        encoder.Commit(surface, screen);
        Check(encoder.Begin(surface, screen) is null,
            "an unchanged frame after the commit is no message at all",
            "nothing to send");

        byte[] painted = (byte[])screen.Clone();
        Paint(painted, x: 6, y: 3, w: 2, h: 1);
        FrameMessage? carried = encoder.Begin(surface, painted);
        Check(carried is { } message
              && message.Rects.Length == 1
              && message.Rects[0] == new FrameRect(6, 3, 2, 1)
              && message.Payload.Length == 2 * 4,
            "one changed pixel-pair costs one 2 × 1 rect and its 8 bytes, not the raster's 954 240",
            carried?.Describe() ?? "no message");

        if (carried is { } failed)
        {
            // The send failed: no commit. The next frame must still carry the change.
            FrameMessage? again = encoder.Begin(surface, painted);
            Check(again is { } repeat && repeat.Rects.Length == 1 && repeat.Rects[0] == failed.Rects[0],
                "a message that was never committed is carried again — a lost write costs a late frame, not a lost one",
                again?.Describe() ?? "no message");
        }

        if (carried is { } good)
        {
            byte[] decoded = FrameMessage.Decode(good.Encode()).Payload;
            byte[] expected = new byte[8];
            for (int row = 0; row < 1; row++)
            {
                int from = (((3 + row) * Columns) + 6) * 4;
                painted.AsSpan(from, 8).CopyTo(expected.AsSpan(row * 8, 8));
            }

            Check(decoded.SequenceEqual(expected),
                "the message's payload is those pixels in row-major order, no padding",
                $"{decoded.Length} bytes, {(decoded.SequenceEqual(expected) ? "equal" : "different")}");
        }

        // **The resync is the encoder's, and it is one line**: a page that could not paint a message has
        // said hello, and the seam calls this before the next `Begin` (#315). The claim to check is that
        // the very next message is the whole raster, however small the change since the commit was.
        encoder.Commit(surface, painted);
        byte[] after = (byte[])painted.Clone();
        Paint(after, x: 1, y: 0, w: 1, h: 1);
        Check(encoder.Begin(surface, after) is { } small && small.Rects.Length == 1 && small.Rects[0].Pixels == 1,
            "after a commit, one changed pixel is a 1-pixel rect — the encoder's normal answer",
            encoder.Begin(surface, after)?.Describe() ?? "no message");

        encoder.Resync();
        FrameMessage? whole = encoder.Begin(surface, after);
        Check(whole is { } raster && raster.Rects.Length == 1
                && raster.Rects[0] == new FrameRect(0, 0, Columns, Rows)
                && raster.Payload.Length == Columns * Rows * RgbaFormat.BytesPerPixel,
            "a resync makes the next message the whole raster, one frame later — the page's way back",
            whole?.Describe() ?? "no message");
    }

    // ---- H2's second half: the page's own model -------------------------------------------------
    //
    // **The one thing H2 could not see** (#315): every row above grades the diff arithmetic on a pair of
    // buffers it already has. None of them can see a *base*, because none of them has a consumer that can
    // fall behind. This row carries a page-side model through a scripted series of surfaces and asserts it
    // equals the source after **every** message — including the two ways a message can fail to land, which
    // are not the same event and must not be modelled by the same line:
    //
    //   * **a mailbox drop** — the instant never became a message (`FrameMailbox.TryTake` refused it, or
    //     `Begin` answered null). The encoder's sent copy did not move either, so the next message carries
    //     the union of both changes and the page converges. This costs bytes, never pixels.
    //   * **a skipped message** — the message was built and committed and the page could not paint it
    //     (`ui/main.js`'s `paintFrame` throwing half-way, the audio span short, a rect overrunning the
    //     payload). The encoder now believes the page holds pixels it does not have, and every later diff
    //     is a patch on a base the page never had. Nothing repairs it but a full raster.
    //
    // The row is written so the second case is *asserted*, not merely avoided: a series where the page
    // skips one message must leave exactly the pixels that message carried wrong, forever. That assertion
    // is what a dishonest `Commit` breaks — see the `Commit` call in the tree, which is the only thing that
    // makes a later diff small enough to be unrecoverable.

    static void ThePageCannotRecoverFromASkippedMessage()
    {
        Console.WriteLine("the page's model — a message dropped before `Begin` costs bytes, a message skipped after `Commit` costs the base");

        List<byte[]> series = Series();

        // ---- (a) the mailbox drops one instant: the page still converges, one message fewer ---------
        var encoder = new FrameWireEncoder();
        byte[] page = new byte[Columns * Rows * RgbaFormat.BytesPerPixel];
        int sent = 0, behind = 0;
        for (int index = 0; index < series.Count; index++)
        {
            if (index == Skipped)
            {
                continue;               // the mailbox refused this instant: no message, no commit
            }

            FrameMessage? message = encoder.Begin(Surface(index), series[index], default, full: !encoder.HasSent);
            if (message is null)
            {
                continue;               // nothing changed and no sound: no message at all
            }

            ApplyPage(page, message, Columns);
            encoder.Commit(Surface(index), series[index]);
            sent++;
            if (!page.AsSpan().SequenceEqual(series[index]))
            {
                behind++;
            }
        }

        Check(behind == 0 && sent == series.Count - 1,
            $"a dropped instant costs one message and no pixel — {sent} message(s) carry {series.Count} frames, each one equal to its source",
            $"{sent} message(s), {behind} frame(s) where the page disagreed with the machine");

        // ---- (b) the page skips a message the encoder committed -------------------------------------
        encoder = new FrameWireEncoder();
        page = new byte[Columns * Rows * RgbaFormat.BytesPerPixel];
        int stale = 0, painted = 0;
        for (int index = 0; index < series.Count; index++)
        {
            FrameMessage? message = encoder.Begin(Surface(index), series[index], default, full: !encoder.HasSent);
            if (message is null)
            {
                continue;
            }

            if (index != Skipped)
            {
                ApplyPage(page, message, Columns);
                painted++;
            }

            // **The commit happens either way** — that is the defect: the server's copy of what the page
            // holds moves on a send it cannot know was painted.
            encoder.Commit(Surface(index), series[index]);

            if (index > Skipped && !page.AsSpan().SequenceEqual(series[index]))
            {
                stale++;
            }
        }

        int after = series.Count - Skipped - 1;
        Check(stale == after,
            $"a skipped message leaves the page behind on every later frame — nothing repairs it: {stale} of {after} frame(s) after the skip disagree, the last one included",
            $"{painted} message(s) painted, {stale} frame(s) stale, the machine committed all {series.Count - 1}");

        // The pixels the skipped message carried are the ones the page never got, and no later message
        // names them again — that is the whole of the "green field" the owner saw.
        int at = ((Skipped * Columns) + (Columns - 4)) * RgbaFormat.BytesPerPixel;
        Check(page[at] == series[Skipped - 1][at]
              && page[at + 2] != series[Skipped][at + 2],
            "the skipped message's own pixels are still the frame before it — the page holds a base the server overwrote",
            $"page {page[at]:X2}{page[at + 1]:X2}{page[at + 2]:X2} on the frame before, {series[Skipped][at]:X2}{series[Skipped][at + 1]:X2}{series[Skipped][at + 2]:X2} on the frame the page never got");

        // ---- (c) and one full raster repairs it: what a resync buys, and what the fix will ask for ---
        byte[] last = series[^1];
        FrameMessage? whole = encoder.Begin(Surface(series.Count), last, default, full: true);
        if (whole is { } resync)
        {
            ApplyPage(page, resync, Columns);
            Check(resync.Rects.Length == 1 && resync.Rects[0] == new FrameRect(0, 0, Columns, Rows)
                  && page.AsSpan().SequenceEqual(last),
                "one full-raster message is the page's only way back — the seam's answer to a stale base",
                resync.Describe());
        }
    }

    /// <summary>
    /// The scripted desktop's shape in miniature: a field, a bar, three glyphs and a pointer that moves.
    /// Frame <see cref="Skipped"/> writes a glyph **no later frame touches**, which is what a stale base
    /// leaves on screen for ever.
    /// </summary>
    static List<byte[]> Series()
    {
        var series = new List<byte[]>();
        byte[] frame = Screen(fill: 0x00);
        for (int index = 0; index < Columns * Rows; index++)
        {
            frame[(index * 4) + 1] = 0x88;      // the desktop's green, not `Screen`'s grey
        }

        series.Add((byte[])frame.Clone());       // 0 — the field

        byte[] bar = (byte[])frame.Clone();
        for (int column = 0; column < Columns; column++)
        {
            At(bar, column, 0)[0] = 0xFF;
            At(bar, column, 0)[1] = 0xFF;
            At(bar, column, 0)[2] = 0xFF;
        }

        series.Add(bar);                         // 1 — the menu bar

        byte[] icon = (byte[])bar.Clone();
        for (int row = 2; row < 4; row++)
        {
            for (int column = 2; column < 4; column++)
            {
                At(icon, column, row)[0] = 0x00;
                At(icon, column, row)[1] = 0x00;
                At(icon, column, row)[2] = 0x00;
            }
        }

        series.Add(icon);                        // 2 — the first icon

        byte[] lost = (byte[])icon.Clone();
        for (int row = 2; row < 4; row++)
        {
            for (int column = Columns - 4; column < Columns - 2; column++)
            {
                At(lost, column, row)[0] = 0xFF;   // the glyph the page will never get: columns 12–13
                At(lost, column, row)[1] = 0xFF;
                At(lost, column, row)[2] = 0xFF;
            }
        }

        series.Add(lost);                        // 3 — Skipped: the second icon, never painted

        byte[] pointer = (byte[])lost.Clone();
        At(pointer, 7, 1)[2] = 0xFF;
        series.Add(pointer);                     // 4 — the pointer, elsewhere entirely

        byte[] moved = (byte[])pointer.Clone();
        At(moved, 7, 1)[0] = 0x00;
        At(moved, 7, 1)[1] = 0x88;
        At(moved, 7, 1)[2] = 0x00;
        At(moved, 8, 1)[2] = 0xFF;
        series.Add(moved);                       // 5 — the pointer walks

        byte[] walk = (byte[])moved.Clone();
        At(walk, 8, 1)[2] = 0x00;
        At(walk, 8, 1)[1] = 0x88;
        At(walk, 0, 3)[0] = 0xFF;
        series.Add(walk);                        // 6 — and again, with a third glyph

        return series;
    }

    const int Skipped = 3;

    static Span<byte> At(byte[] screen, int x, int y) =>
        screen.AsSpan((((y * Columns) + x) * RgbaFormat.BytesPerPixel), RgbaFormat.BytesPerPixel);

    static FrameSurface Surface(int frame) =>
        new(FrameRaster.Colour, Columns, Rows, frame, 641_024L * frame, 20.0);

    /// <summary>The six lines `ui/main.js`'s `paintFrame` runs: one `putImageData` per rect, 1:1, in order.</summary>
    static void ApplyPage(byte[] page, FrameMessage message, int columns)
    {
        int at = 0;
        foreach (FrameRect rect in message.Rects)
        {
            for (int row = rect.Y; row < rect.Bottom; row++)
            {
                int from = (((row * columns) + rect.X) * RgbaFormat.BytesPerPixel);
                int count = rect.W * RgbaFormat.BytesPerPixel;
                message.Payload.AsSpan(at, count).CopyTo(page.AsSpan(from, count));
                at += count;
            }
        }
    }

    // ---- the buffers ----------------------------------------------------------------------------

    static byte[] Screen(byte fill)
    {
        var screen = new byte[Columns * Rows * 4];
        for (int index = 0; index < Columns * Rows; index++)
        {
            screen[(index * 4) + 3] = 255;
            for (int channel = 0; channel < 3; channel++)
            {
                screen[(index * 4) + channel] = fill;
            }
        }

        return screen;
    }

    static void Paint(byte[] screen, int x, int y, int w, int h)
    {
        for (int row = y; row < y + h; row++)
        {
            for (int column = x; column < x + w; column++)
            {
                int at = (((row * Columns) + column) * 4);
                screen[at] = 0xFF;
                screen[at + 1] = 0x80;
                screen[at + 2] = 0x10;
            }
        }
    }

    static string Describe(ImmutableArray<FrameRect> rects) => rects.IsEmpty
        ? "no rect"
        : string.Join(", ", rects.Select(rect => $"{{{rect.X}, {rect.Y}, {rect.W} × {rect.H}}}"));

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
