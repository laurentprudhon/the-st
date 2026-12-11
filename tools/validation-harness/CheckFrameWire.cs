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
