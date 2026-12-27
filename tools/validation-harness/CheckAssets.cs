// ============================================================================================
// check-assets — #430 (design/analysis-toolchain.md §6, S5): the assets library's witnesses.
//
// Every fixture is a literal in this file: no committed game, picture, disk image or tune.
//   1. planar screen and palette: a 32 × 8 four-plane picture in the screen's word-interleaved
//      layout and in the contiguous-plane asset layout, decoded and re-encoded byte for byte;
//      the ST $0RGB word beside the STE 12-bit word and both 8-bit expansions;
//   2. the committed frame is the reference: a bare machine paints a literal 320 × 200 screen
//      with a literal palette; the decode from the views equals the committed tube face pixel
//      for pixel (face column 112 + 2x, FaceRow(63 + y)) and the palette words equal its pixels;
//   3. masked sprites and tiles: five fields a group with the mask first, a set mask bit
//      transparent, plane 0 the LSB — decoded, re-encoded, and the set's shape as data;
//   3b. the plane-byte-rows tile layout (#485): an 8 × 8 four-plane tile is 8 rows of 4 plane
//      bytes (bit 7 leftmost), width 8 and width 16 decode and re-encode identically, a 17-tile
//      sheet PNG rebuilds its 544 tile bytes from the PNG's own sheet rule, one mutated byte red;
//   3c. the longword-row sprite layout (#486): 32-px rows of four big-endian plane longs, no mask
//      field (all planes zero transparent), re-encoded identically, a sheet PNG rebuilt from its
//      metadata, one mutated byte red;
//   3d. the tracker decode and the relocatable SNDH player (#487): a literal 8 070-byte driver
//      with every pattern- and note-stream opcode form, its tables read back, a five-tick render
//      equal to a hand-computed register script, the relocation scan's two sites, the wrapped
//      image's shim decoded through the tree's own reader, and each refusal named;
//   4. the PNG writer: indexed 8-bit PNG over System.IO.Compression, valid IHDR/PLTE/tEXt/IDAT/
//      IEND (every CRC checked here), binary → PNG → binary byte-identical, and a corrupt PNG
//      refused;
//   5. the YM2149 capture: a literal 68000 program writes a scripted register sequence across
//      frames; the bus-wire recorder's capture equals the literal script, frame cuts at
//      Ticks.Frame (641 024), selects counted, ignored writes counted;
//   6. the SNDH wrap: three bra.w entry branches at 0/4/8, 'SNDH' at 12, tags, 'HDNS', then the
//      driver's bytes; read back identical;
//   7. the RSC reader: a literal resource with two trees, string objects, free strings and a
//      BITBLK; the header offsets are the canonical layout's (EmuTOS draft.c), the read-back
//      model equals the fixture and Write(Read(bytes)) is byte-identical;
//   8. CLI `assets`: screen (with PNG round trip), sprite, tile, sndh, rsc — the envelope,
//      determinism, --out, and no absolute host path;
//   9. the STE DMA sound capture (#450, in SteDmaChecks.cs): a literal 68000 program's
//      programmed-state writes, the Sound chip's completed FrameBlocks, SREQ/SLOAD and the
//      Microwire/LMC commands, cut at the completed block.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Assets;
using TheST.Emulator.Debugger;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class AssetsChecks
{
    const uint ScreenBase = 0x000F0000;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-assets — #430 S5: screens, sprites, palettes, sounds, PNG and RSC");
        Console.WriteLine();

        ScreenAndPalette();
        Console.WriteLine();
        CommittedFrameIsTheReference();
        Console.WriteLine();
        MaskedSpritesAndTiles();
        Console.WriteLine();
        PlaneByteRowsTiles();
        Console.WriteLine();
        LongwordRowSprites();
        Console.WriteLine();
        TrackerSound();
        Console.WriteLine();
        PngWriter();
        Console.WriteLine();
        PsgCapture();
        Console.WriteLine();
        _failures += SteDmaChecks.Run();
        Console.WriteLine();
        SndhWrap();
        Console.WriteLine();
        RscReader();
        Console.WriteLine();
        CliVerb();
        Console.WriteLine();
        TileMap();
        Console.WriteLine();
        GifWriter();

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-assets PASS");
            return 0;
        }

        Console.WriteLine($"check-assets FAIL — {_failures} failing");
        return 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }

    // =========================================================================================
    // Fixtures — literal builders, independent of the library they grade.
    // =========================================================================================

    static ushort[] BuildPaletteWords()
    {
        // Sixteen distinct ST $0RGB words: 0 black, 1 pale ($0777, the machine's reset word), and for
        // the other fourteen a two-bit code per channel spread over R, G and B with B odd — fourteen
        // distinct values, none of them 0 or $0777.
        var words = new ushort[16];
        words[0] = 0x0000;
        words[1] = 0x0777;
        for (int i = 2; i < 16; i++)
        {
            int x = i - 2;
            words[i] = (ushort)((((x) & 3) << 8) | ((((x >> 2) & 3) << 4)) | ((((x >> 4) & 3) | 1)));
        }

        return words;
    }

    static byte[] ScreenIndices(int width, int height)
    {
        var indices = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                indices[(y * width) + x] = (byte)((x + (y * 3)) & 0xF);
            }
        }

        return indices;
    }

    static byte[] BuildInterleaved(byte[] indices, int width, int height, int planes)
    {
        int groupsPerRow = width / 16;
        int rowBytes = groupsPerRow * planes * 2;
        var bytes = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            for (int group = 0; group < groupsPerRow; group++)
            {
                int groupOffset = (y * rowBytes) + (group * planes * 2);
                for (int pixel = 0; pixel < 16; pixel++)
                {
                    int index = indices[(y * width) + (group * 16) + pixel];
                    int bit = 15 - pixel;
                    for (int plane = 0; plane < planes; plane++)
                    {
                        if (((index >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        int at = groupOffset + (plane * 2);
                        int word = (bytes[at] << 8) | bytes[at + 1];
                        word |= 1 << bit;
                        bytes[at] = (byte)(word >> 8);
                        bytes[at + 1] = (byte)word;
                    }
                }
            }
        }

        return bytes;
    }

    static byte[] BuildContiguous(byte[] indices, int width, int height, int planes)
    {
        int rowBytes = width / 8;
        int planeBytes = rowBytes * height;
        var bytes = new byte[planeBytes * planes];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = indices[(y * width) + x];
                for (int plane = 0; plane < planes; plane++)
                {
                    if (((index >> plane) & 1) != 0)
                    {
                        bytes[(plane * planeBytes) + (y * rowBytes) + (x / 8)] |= (byte)(1 << (7 - (x & 7)));
                    }
                }
            }
        }

        return bytes;
    }

    static byte[] BuildSpriteSet(byte[] indices, bool[] transparent, int width, int height, int count)
    {
        int groupsPerRow = width / 16;
        int spritePixels = width * height;
        int spriteBytes = groupsPerRow * 10 * height;
        var bytes = new byte[spriteBytes * count];
        for (int sprite = 0; sprite < count; sprite++)
        {
            int spriteStart = sprite * spriteBytes;
            for (int y = 0; y < height; y++)
            {
                for (int group = 0; group < groupsPerRow; group++)
                {
                    int at = spriteStart + (y * groupsPerRow * 10) + (group * 10);
                    var fields = new ushort[5];
                    for (int pixel = 0; pixel < 16; pixel++)
                    {
                        int index = (sprite * spritePixels) + (y * width) + (group * 16) + pixel;
                        int bit = 15 - pixel;
                        if (transparent[index])
                        {
                            fields[0] |= (ushort)(1 << bit);
                            continue;
                        }

                        int value = indices[index];
                        for (int plane = 0; plane < 4; plane++)
                        {
                            if (((value >> plane) & 1) != 0)
                            {
                                fields[1 + plane] |= (ushort)(1 << bit);
                            }
                        }
                    }

                    for (int field = 0; field < 5; field++)
                    {
                        bytes[at + (field * 2)] = (byte)(fields[field] >> 8);
                        bytes[at + (field * 2) + 1] = (byte)fields[field];
                    }
                }
            }
        }

        return bytes;
    }

    static int FaceRow(int line) => (int)Math.Ceiling((line * 758.0 / 313.0) - 0.5);

    // #485: the row-interleaved plane-byte layout — each row carries plane 0's bytes, then plane
    // 1's, up to plane 3, Width / 8 bytes a plane; bit 7 of a byte is its group's leftmost pixel.
    static byte[] BuildPlaneByteRows(byte[] indices, int width, int height, int planes)
    {
        int rowBytes = width / 8;
        var bytes = new byte[rowBytes * planes * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = indices[(y * width) + x];
                for (int plane = 0; plane < planes; plane++)
                {
                    if (((index >> plane) & 1) != 0)
                    {
                        bytes[(y * rowBytes * planes) + (plane * rowBytes) + (x / 8)] |= (byte)(1 << (7 - (x & 7)));
                    }
                }
            }
        }

        return bytes;
    }

    // #486: the unmasked longword-row sprite shape — each row is four big-endian 32-bit planes,
    // bit 31 of each long the leftmost pixel; a pixel with all four planes zero is transparent.
    static byte[] BuildLongwordRows(byte[] indices, int width, int height, int count)
    {
        int wordsPerRow = width / 32;
        int rowBytes = wordsPerRow * 16;
        int spriteBytes = rowBytes * height;
        var bytes = new byte[spriteBytes * count];
        for (int sprite = 0; sprite < count; sprite++)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = indices[(sprite * width * height) + (y * width) + x];
                    int word = x / 32;
                    int byteInLong = (x & 31) / 8;
                    int mask = 1 << (7 - (x & 7));
                    for (int plane = 0; plane < 4; plane++)
                    {
                        if (((index >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        int at = (sprite * spriteBytes) + (y * rowBytes) + (word * 16) + (plane * 4);
                        bytes[at + byteInLong] |= (byte)mask;
                    }
                }
            }
        }

        return bytes;
    }

    // =========================================================================================
    // 1. planar screen and palette
    // =========================================================================================

    static void ScreenAndPalette()
    {
        Console.WriteLine("1. planar screen and palette — word-interleaved and contiguous, $0RGB beside STE 12-bit");

        const int width = 32;
        const int height = 8;
        byte[] indices = ScreenIndices(width, height);
        ushort[] paletteWords = BuildPaletteWords();
        Palette palette = Palette.FromStWords(paletteWords);

        byte[] interleaved = BuildInterleaved(indices, width, height, 4);
        var interleavedGeometry = new PlanarGeometry(width, height, 4, PlanarLayout.WordInterleaved);
        PlanarImage decodedInterleaved = PlanarScreen.Decode(interleaved, interleavedGeometry, palette);
        byte[] reencoded = PlanarScreen.Encode(decodedInterleaved);

        Check(decodedInterleaved.Indices.AsSpan().SequenceEqual(indices),
            "the word-interleaved decode reads the 32 × 8 fixture's indices, plane 0 the LSB",
            $"{width} × {height}, {decodedInterleaved.Indices.Length} pixels, first row {Convert.ToHexString(decodedInterleaved.Indices.AsSpan(0, 16))}");
        Check(reencoded.AsSpan().SequenceEqual(interleaved),
            "encode(decode(bytes)) returns the identical 128 bytes — the interleaved round trip",
            $"{interleaved.Length} bytes, layout {PlanarGeometry.Token(decodedInterleaved.Geometry.Layout)}");
        Check(decodedInterleaved.Geometry.Layout == PlanarLayout.WordInterleaved
              && decodedInterleaved.Geometry.StrideBytes == 16
              && decodedInterleaved.Geometry.DataBytes == 128,
            "the geometry is data: 32 × 8 × 4 word-interleaved has a 16-byte stride and 128 data bytes",
            $"stride {decodedInterleaved.Geometry.StrideBytes}, plane {decodedInterleaved.Geometry.PlaneBytes}, data {decodedInterleaved.Geometry.DataBytes}");

        byte[] contiguous = BuildContiguous(indices, width, height, 4);
        var contiguousGeometry = new PlanarGeometry(width, height, 4, PlanarLayout.ContiguousPlanes);
        PlanarImage decodedContiguous = PlanarScreen.Decode(contiguous, contiguousGeometry, palette);
        byte[] reencodedContiguous = PlanarScreen.Encode(decodedContiguous);
        Check(decodedContiguous.Indices.AsSpan().SequenceEqual(indices)
              && decodedContiguous.Geometry.Layout == PlanarLayout.ContiguousPlanes,
            "the contiguous-plane decode reads the same indices and says which layout it read",
            $"layout {PlanarGeometry.Token(decodedContiguous.Geometry.Layout)}, {contiguous.Length} bytes");
        Check(reencodedContiguous.AsSpan().SequenceEqual(contiguous),
            "encode(decode(bytes)) returns the identical contiguous-plane bytes");

        // The palette: ST $0RGB (three bits a channel) beside the machine's rotated STE 12-bit word.
        PaletteEntry second = palette[1];        // ST $0777 -> the Shaders' rotation -> $0EEE
        PaletteEntry third = palette[2];         // ST $0123 (i=2: R 2, G 6, B 2) -> $0246? computed below
        ushort st2 = paletteWords[2];
        ushort expectedRotated2 = (ushort)(
            (RotateNibble12((st2 >> 12) & 0xF) << 12) | (RotateNibble12((st2 >> 8) & 0xF) << 8)
            | (RotateNibble12((st2 >> 4) & 0xF) << 4) | RotateNibble12(st2 & 0xF));
        Check(second.St0Rgb == 0x0777 && second.Ste12Bit == 0x0EEE && second.Colour == new Rgb24(238, 238, 238)
              && third.St0Rgb == st2 && third.Ste12Bit == expectedRotated2
              && third.Colour == ExpandSte(expectedRotated2),
            "ST $0RGB and STE 12-bit words sit side by side; the colour is the rotated word's nibble × 17",
            $"latch $0777 -> ST ${second.St0Rgb:X4} STE ${second.Ste12Bit:X4} {second.Colour.Hex}; latch ${st2:X4} -> STE ${third.Ste12Bit:X4} {third.Colour.Hex}");

        byte[] expectedStColour = [Expand3(third.StRed), Expand3(third.StGreen), Expand3(third.StBlue)];
        Rgb24 stColour = third.StColour;
        Check(stColour.R == expectedStColour[0] && stColour.G == expectedStColour[1] && stColour.B == expectedStColour[2]
              && third.StRed == (st2 >> 8) && third.StGreen == ((st2 >> 4) & 7) && third.StBlue == (st2 & 7),
            "the ST field colour expands each 3-bit channel to 8 bits (v × 255 / 7)",
            $"{third.StColour.Hex} vs {Convert.ToHexString(expectedStColour)}");

        Palette fromSte = Palette.FromSteWords([0x0EEE, 0x0246, 0x0123]);
        Check(fromSte[0].Ste12Bit == 0x0EEE && fromSte[0].St0Rgb == 0x0777
              && fromSte[0].Colour == new Rgb24(238, 238, 238)
              && Palette.FromLatches([0x0777])[0].Ste12Bit == 0x0EEE,
            "FromSteWords keeps the 12-bit word and derives the ST word; FromLatches rotates the latch",
            $"STE $0EEE -> ST ${fromSte[0].St0Rgb:X4}; latch $0777 -> STE ${Palette.FromLatches([0x0777])[0].Ste12Bit:X4}");
    }

    static int RotateNibble12(int nibble) => ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01);

    static Rgb24 ExpandSte(ushort word) =>
        new((byte)(((word >> 8) & 0xF) * 17), (byte)(((word >> 4) & 0xF) * 17), (byte)((word & 0xF) * 17));

    static byte Expand3(int value) => (byte)(((value << 5) | (value << 2) | (value >> 1)) & 0xFF);

    // =========================================================================================
    // 2. the committed frame is the reference
    // =========================================================================================

    static void CommittedFrameIsTheReference()
    {
        Console.WriteLine("2. the committed frame is the reference — a bare machine paints a literal screen");

        byte[] indices = ScreenIndices(320, 200);
        ushort[] paletteWords = BuildPaletteWords();
        var bench = new BareMachine(indices, paletteWords);
        long frameTicks = TheST.Machine.Ticks.Frame;
        bench.Run(3 * frameTicks);

        var machine = bench.Machine;
        FrameSnapshot? snapshot = FrameSnapshotProjection.Of(machine.Video, machine.Sound, machine.Tube);
        Check(snapshot is { Picture: { } picture } && picture.Columns == 1024 && picture.Rows == 758
              && picture.Pixels.Length == 1024 * 758,
            "the machine committed a 1024 × 758 tube face after three frames",
            snapshot?.Picture is { } p ? $"first tick {p.FirstTick}, {p.Frames} field(s)" : "no snapshot");

        if (snapshot?.Picture is not { } committed)
        {
            return;
        }

        var video = new VideoView(machine.View, snapshot);
        var memory = new MemoryView(machine.View);
        PlanarImage decoded = PlanarScreen.FromView(video, memory);

        Check(decoded.Indices.AsSpan().SequenceEqual(indices)
              && decoded.Geometry.Width == 320 && decoded.Geometry.Height == 200 && decoded.Geometry.Planes == 4
              && decoded.Geometry.Layout == PlanarLayout.WordInterleaved,
            "PlanarScreen.FromView decodes the screen at $44E in the Shifter's mode",
            $"{PlanarScreen.Describe(decoded.Geometry)}, base ${memory.ScreenBase.ToString("X6", CultureInfo.InvariantCulture)}, {decoded.Indices.Length:N0} pixels");

        DecodedFrame viewDecode = video.DecodePlanar();
        bool indicesAgree = viewDecode.Indices.AsSpan().SequenceEqual(decoded.Indices.AsSpan());
        bool coloursAgree = true;
        for (int i = 0; i < 16; i++)
        {
            if (viewDecode.Colours[i] != decoded.Palette[i].Ste12Bit)
            {
                coloursAgree = false;
            }
        }

        Check(indicesAgree && coloursAgree,
            "the library decode agrees with VideoView.DecodePlanar index for index and colour word for colour word",
            viewDecode.Colours.Length == 16 ? $"palette ${viewDecode.Colours[1]:X4} vs ${decoded.Palette[1].Ste12Bit:X4}" : "colour count");

        int wrong = 0;
        int firstX = -1, firstY = -1;
        ushort firstExpected = 0, firstObserved = 0;
        for (int y = 0; y < 200; y++)
        {
            int row = FaceRow(SystemControlUnit.FirstActiveLine + y);
            int rowAt = row * Video.ColourColumns;
            for (int x = 0; x < 320; x++)
            {
                ushort expected = decoded.Palette[decoded.IndexAt(x, y)].Ste12Bit;
                ushort observed = committed.Pixels[rowAt + Video.LeftBorderColumns + (x * 2)];
                if (observed != expected)
                {
                    wrong++;
                    if (firstX < 0)
                    {
                        firstX = x;
                        firstY = y;
                        firstExpected = expected;
                        firstObserved = observed;
                    }
                }
            }
        }

        Check(wrong == 0,
            "the planar decode matches the committed tube face pixel for pixel (64 000 pixels)",
            wrong == 0
                ? $"320 × 200 pixels, face columns {Video.LeftBorderColumns} + 2x, rows FaceRow({SystemControlUnit.FirstActiveLine} + y)"
                : $"{wrong} of 64 000 differ — first at ({firstX}, {firstY}): ${firstObserved:X4} where ${firstExpected:X4} is expected");

        // The palette equals the committed frame's colours: every entry's STE word appears in the face
        // at a pixel of its index, and its 8-bit expansion is the face word's nibble × 17.
        int colourWrong = 0;
        for (int i = 0; i < 16; i++)
        {
            byte index = (byte)i;
            int px = -1, py = -1;
            for (int y = 0; y < 200 && px < 0 && i > 0; y++)
            {
                for (int x = 0; x < 320 && px < 0; x++)
                {
                    if (decoded.IndexAt(x, y) == index)
                    {
                        px = x;
                        py = y;
                    }
                }
            }

            if (px < 0 && i > 0)
            {
                colourWrong++;
                continue;
            }

            ushort faceWord = px >= 0 ? committed.Pixels[(FaceRow(SystemControlUnit.FirstActiveLine + py) * Video.ColourColumns) + Video.LeftBorderColumns + (px * 2)] : (ushort)0;
            Rgb24 colour = decoded.Palette[i].Colour;
            if (i > 0 && (faceWord != decoded.Palette[i].Ste12Bit || colour != ExpandSte(faceWord)))
            {
                colourWrong++;
            }
        }

        Check(colourWrong == 0,
            "the palette the decode uses equals the committed frame's palette at the frozen instant",
            $"16 entries, {colourWrong} disagreeing; entry 1 = ${decoded.Palette[1].Ste12Bit:X4} {decoded.Palette[1].Colour.Hex}");
    }

    // =========================================================================================
    // 3. masked sprites and tiles
    // =========================================================================================

    static void MaskedSpritesAndTiles()
    {
        Console.WriteLine("3. masked sprites and tiles — mask first, a set bit transparent, plane 0 the LSB");

        const int width = 32;
        const int height = 2;
        const int count = 2;
        var indices = new byte[width * height * count];
        var transparent = new bool[width * height * count];
        for (int sprite = 0; sprite < count; sprite++)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int at = (sprite * width * height) + (y * width) + x;
                    indices[at] = (byte)((x + (y * 3) + (sprite * 7)) & 0xF);
                    transparent[at] = ((x + y + sprite) % 5) == 0;
                }
            }
        }

        byte[] bytes = BuildSpriteSet(indices, transparent, width, height, count);
        MaskedSpriteSet set = MaskedSprites.Decode(bytes, width, height, count);
        byte[] reencoded = MaskedSprites.Encode(set);

        bool cellsAgree = true;
        for (int sprite = 0; sprite < count && cellsAgree; sprite++)
        {
            MaskedSprite item = set.Sprites[sprite];
            for (int y = 0; y < height && cellsAgree; y++)
            {
                for (int x = 0; x < width && cellsAgree; x++)
                {
                    int at = (sprite * width * height) + (y * width) + x;
                    if (item.IsTransparent(x, y) != transparent[at]
                        || (!transparent[at] && item.IndexAt(x, y) != indices[at]))
                    {
                        cellsAgree = false;
                    }
                }
            }
        }

        Check(cellsAgree,
            "the masked sprite decode reads indices and transparency (set mask bit = transparent)",
            $"{width} × {height} × {count}: {set.Sprites[0].TransparentCount} + {set.Sprites[1].TransparentCount} transparent pixels");
        Check(reencoded.AsSpan().SequenceEqual(bytes),
            "encode(decode(bytes)) returns the identical masked sprite bytes");
        Check(set.GroupsPerRow == 2 && MaskedSpriteSet.FieldsPerGroup == 5 && MaskedSpriteSet.BytesPerGroup == 10
              && set.SpriteBytes == 2 * 10 * height,
            "the own grid is data: 16-pixel groups, five 16-bit fields a group (mask first), ten bytes",
            $"groups/row {set.GroupsPerRow}, fields/group {MaskedSpriteSet.FieldsPerGroup}, sprite bytes {set.SpriteBytes}");

        // A single group: the mask word $8000 makes pixel 0 (the LSB position) transparent; plane 0
        // word $0001 makes pixel 15 index 1 with every other plane clear.
        byte[] maskFirst = [0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        MaskedSprite masked = MaskedSprites.Decode(maskFirst, 16, 1, 1).Sprites[0];
        Check(masked.IsTransparent(0, 0) && !masked.IsTransparent(1, 0) && masked.IsTransparent(0, 0) && masked.IndexAt(0, 0) == 0,
            "a set mask bit ($8000, bit 15) is transparent and its index is recorded 0",
            $"pixel 0 transparent {masked.IsTransparent(0, 0)}, pixel 1 transparent {masked.IsTransparent(1, 0)}");

        byte[] plane0Lsb = [0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        MaskedSprite one = MaskedSprites.Decode(plane0Lsb, 16, 1, 1).Sprites[0];
        Check(one.IndexAt(15, 0) == 1 && one.IndexAt(14, 0) == 0 && !one.IsTransparent(15, 0),
            "plane 0 is the colour index's least significant bit (plane 0 word $0001 -> pixel 15 index 1)",
            $"index at pixel 15 = {one.IndexAt(15, 0)}");

        // Tiles: two 16 × 16 four-plane tiles in both planar layouts.
        const int tileWidth = 16;
        const int tileHeight = 16;
        var tile0 = new byte[tileWidth * tileHeight];
        var tile1 = new byte[tileWidth * tileHeight];
        for (int y = 0; y < tileHeight; y++)
        {
            for (int x = 0; x < tileWidth; x++)
            {
                tile0[(y * tileWidth) + x] = (byte)((x + y) & 0xF);
                tile1[(y * tileWidth) + x] = (byte)(((x * 2) + y + 1) & 0xF);
            }
        }

        byte[] tileInterleaved = [.. BuildInterleaved(tile0, tileWidth, tileHeight, 4), .. BuildInterleaved(tile1, tileWidth, tileHeight, 4)];
        TileSet tileSet = Tiles.Decode(tileInterleaved, tileWidth, tileHeight, 4, 2, PlanarLayout.WordInterleaved);
        byte[] tileReencoded = Tiles.Encode(tileSet);
        Check(tileSet.Count == 2 && tileSet.TileBytes == 128 && tileSet.DataBytes == 256
              && tileSet.Tiles[0].Indices.AsSpan().SequenceEqual(tile0)
              && tileSet.Tiles[1].Indices.AsSpan().SequenceEqual(tile1),
            "the tile set decodes two 16 × 16 four-plane tiles (128 bytes each)",
            $"{tileSet.Count} tiles, {tileSet.TileBytes} bytes each, layout {PlanarGeometry.Token(tileSet.Layout)}");
        Check(tileReencoded.AsSpan().SequenceEqual(tileInterleaved),
            "encode(decode(bytes)) returns the identical tile bytes (word-interleaved)");

        byte[] tileContiguous = [.. BuildContiguous(tile0, tileWidth, tileHeight, 4), .. BuildContiguous(tile1, tileWidth, tileHeight, 4)];
        TileSet contiguousSet = Tiles.Decode(tileContiguous, tileWidth, tileHeight, 4, 2, PlanarLayout.ContiguousPlanes);
        byte[] contiguousReencoded = Tiles.Encode(contiguousSet);
        Check(contiguousSet.Layout == PlanarLayout.ContiguousPlanes
              && contiguousSet.Tiles[1].Indices.AsSpan().SequenceEqual(tile1)
              && contiguousReencoded.AsSpan().SequenceEqual(tileContiguous),
            "the contiguous-plane tile set decodes the same tiles and round-trips byte for byte");
    }

    // =========================================================================================
    // 3b. the plane-byte-rows tile layout and its sheet PNG (#485)
    // =========================================================================================

    static void PlaneByteRowsTiles()
    {
        Console.WriteLine("3b. plane-byte-rows — 8 rows of 4 plane bytes a tile, width-8 and width-16, sheet PNG");

        bool tokenOk = PlanarGeometry.Token(PlanarLayout.PlaneByteRows) == "plane-byte-rows"
                       && PlanarGeometry.ParseLayout("plane-byte-rows") == PlanarLayout.PlaneByteRows;
        var tileGeometry = new PlanarGeometry(8, 8, 4, PlanarLayout.PlaneByteRows);
        string wordInterleavedRefusal = string.Empty;
        bool wordInterleavedRefused = false;
        try
        {
            _ = new PlanarGeometry(8, 8, 4, PlanarLayout.WordInterleaved);
        }
        catch (ArgumentException exception)
        {
            wordInterleavedRefused = true;
            wordInterleavedRefusal = exception.Message;
        }

        Check(tokenOk && wordInterleavedRefused && tileGeometry.DataBytes == 32 && tileGeometry.RowBytes == 1
              && tileGeometry.StrideBytes == 4,
            "the layout token is plane-byte-rows: an 8 × 8 four-plane tile is 32 bytes (four plane bytes a row)",
            $"token {PlanarGeometry.Token(tileGeometry.Layout)}, {tileGeometry.DataBytes} bytes a tile; word-interleaved width 8: {wordInterleavedRefusal}");

        var indices = new byte[8 * 8];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                indices[(y * 8) + x] = (byte)((x + (2 * y)) & 0xF);
            }
        }

        byte[] tileBytes = BuildPlaneByteRows(indices, 8, 8, 4);
        bool literalShape = tileBytes.Length == 32
                            && tileBytes[0] == 0x55 && tileBytes[1] == 0x33 && tileBytes[2] == 0x0F && tileBytes[3] == 0x00
                            && tileBytes[4] == 0x55 && tileBytes[5] == 0xCC && tileBytes[6] == 0x3C && tileBytes[7] == 0x03;
        Check(literalShape,
            "one tile is eight rows of four plane bytes: row y at y*4 holds plane 0..3, bit 7 the leftmost pixel",
            $"row 0 {tileBytes[0]:X2} {tileBytes[1]:X2} {tileBytes[2]:X2} {tileBytes[3]:X2}, row 1 {tileBytes[4]:X2} {tileBytes[5]:X2} {tileBytes[6]:X2} {tileBytes[7]:X2}");

        TileSet set = Tiles.Decode(tileBytes, 8, 8, 4, 1, PlanarLayout.PlaneByteRows);
        byte[] reencoded = Tiles.Encode(set);
        Check(set.TileBytes == 32 && set.Tiles[0].Indices.AsSpan().SequenceEqual(indices),
            "assets tile decodes the plane-byte-rows tile to its eight-pixel rows (plane 0 the LSB)",
            $"{set.Count} tile, {set.TileBytes} bytes, indices {AnalysisHash.Sha256Hex(set.Tiles[0].Indices.AsSpan())[..16]}…");
        Check(reencoded.AsSpan().SequenceEqual(tileBytes),
            "encode(decode(bytes)) returns the identical plane-byte-rows tile bytes");

        // the width-16 generalisation: two bytes a plane a row, eight bytes a row.
        var wideIndices = new byte[16 * 2];
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                wideIndices[(y * 16) + x] = (byte)((x + (3 * y)) & 0xF);
            }
        }

        byte[] wideBytes = BuildPlaneByteRows(wideIndices, 16, 2, 4);
        var wideGeometry = new PlanarGeometry(16, 2, 4, PlanarLayout.PlaneByteRows);
        PlanarImage wideImage = PlanarScreen.Decode(wideBytes, wideGeometry, Palette.FromStWords(BuildPaletteWords()));
        byte[] wideReencoded = PlanarScreen.Encode(wideImage);
        Check(wideGeometry.RowBytes == 2 && wideGeometry.StrideBytes == 8 && wideGeometry.DataBytes == 16
              && wideImage.Indices.AsSpan().SequenceEqual(wideIndices) && wideReencoded.AsSpan().SequenceEqual(wideBytes),
            "the layout generalises to width 16: two bytes a plane a row, eight bytes a row, decoded and re-encoded identically",
            $"RowBytes {wideGeometry.RowBytes}, StrideBytes {wideGeometry.StrideBytes}, {wideBytes.Length} bytes; row 0 plane 0 = {wideBytes[0]:X2} {wideBytes[1]:X2}");

        // the sheet: 17 tiles fill a 16 × 2 grid of 8 × 8 cells (128 × 16); the fifteenth cell of row 2 is padding.
        const int sheetCount = 17;
        var sheetBytes = new byte[sheetCount * 32];
        var sheetIndices = new byte[sheetCount * 8 * 8];
        for (int tile = 0; tile < sheetCount; tile++)
        {
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    sheetIndices[(tile * 64) + (y * 8) + x] = (byte)((x + (y * 2) + tile) & 0xF);
                }
            }

            BuildPlaneByteRows(sheetIndices[(tile * 64)..((tile + 1) * 64)], 8, 8, 4)
                .CopyTo(sheetBytes, tile * 32);
        }

        TileSet sheetSet = Tiles.Decode(sheetBytes, 8, 8, 4, sheetCount, PlanarLayout.PlaneByteRows);
        Palette sheetPalette = Palette.FromStWords(BuildPaletteWords());
        PlanarImage sheetImage = Tiles.ToSheet(sheetSet, sheetPalette);
        var sheetAsset = new PictureAsset(0x0000, sheetImage, Tiles.SheetRule(sheetSet));
        byte[] sheetPng = sheetAsset.ToPng();
        PictureAsset sheetBack = PictureAsset.FromPng(sheetPng);
        string sheetRule = sheetBack.Sheet ?? string.Empty;
        TileSet sheetAgain = Tiles.FromSheet(sheetBack);
        byte[] sheetRebuilt = Tiles.Encode(sheetAgain);
        bool paddingZero = true;
        for (int x = 8; x < 128; x++)
        {
            if (sheetImage.Indices[(8 * 128) + x] != 0)
            {
                paddingZero = false;
            }
        }

        Check(sheetImage.Geometry == new PlanarGeometry(128, 16, 4, PlanarLayout.PlaneByteRows)
              && paddingZero,
            "a 17-tile sheet composes into a 16 × 2 grid of 8 × 8 cells (128 × 16), the unused cell left at index 0",
            $"sheet {sheetImage.Geometry.Width} × {sheetImage.Geometry.Height}, rule '{Tiles.SheetRule(sheetSet)}'");
        Check(sheetRule == "tiles,8,8,17,plane-byte-rows" && sheetAgain.Count == sheetCount
              && sheetRebuilt.AsSpan().SequenceEqual(sheetBytes),
            "binary → sheet PNG → binary rebuilds the 544 tile bytes from the PNG's own sheet metadata",
            $"rule '{sheetRule}', {sheetPng.Length}-byte PNG, {sheetRebuilt.Length} bytes rebuilt");

        // a wrong byte is observed red in both directions: a mutated source byte changes a pixel, a
        // mutated pixel changes one source byte.
        byte[] mutatedBytes = (byte[])tileBytes.Clone();
        mutatedBytes[1] ^= 0x01;
        TileSet mutatedSet = Tiles.Decode(mutatedBytes, 8, 8, 4, 1, PlanarLayout.PlaneByteRows);
        int pixelMismatches = 0;
        for (int at = 0; at < 64; at++)
        {
            if (mutatedSet.Tiles[0].Indices[at] != indices[at])
            {
                pixelMismatches++;
            }
        }

        var mutatedIndices = (byte[])indices.Clone();
        mutatedIndices[0] ^= 0x08;
        byte[] mutatedEncode = BuildPlaneByteRows(mutatedIndices, 8, 8, 4);
        int byteMismatches = 0;
        for (int at = 0; at < tileBytes.Length; at++)
        {
            if (mutatedEncode[at] != tileBytes[at])
            {
                byteMismatches++;
            }
        }

        Check(pixelMismatches == 1 && byteMismatches == 1 && !Tiles.Encode(mutatedSet).SequenceEqual(tileBytes),
            "one mutated plane byte changes exactly one pixel and one mutated pixel changes exactly one plane bit (the rows can go red)",
            $"{pixelMismatches} pixel mismatch, {byteMismatches} byte mismatch");
    }

    // =========================================================================================
    // 3c. the longword-row sprite layout and its sheet PNG (#486)
    // =========================================================================================

    static void LongwordRowSprites()
    {
        Console.WriteLine("3c. longword-row sprites — four big-endian plane longs a 32-px row, no mask field, sheet PNG");

        bool tokens = SpriteLayouts.Token(SpriteLayout.LongwordRow) == "longword-row"
                      && SpriteLayouts.Token(SpriteLayout.Masked) == "masked"
                      && SpriteLayouts.Parse("longword-row") == SpriteLayout.LongwordRow
                      && SpriteLayouts.Parse("masked") == SpriteLayout.Masked;

        // one 32 × 2 literal: row 0 plane 0 = $80000000 (pixel 0 index 1), plane 1 = $40000000
        // (pixel 1 index 2); row 1 plane 3 = $00000001 (pixel 31 index 8).
        byte[] literal =
        [
            0x80, 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
        ];
        LongwordSpriteSet one = LongwordSprites.Decode(literal, 32, 2, 1);
        LongwordSprite frame = one.Sprites[0];
        bool literalShape = one.SpriteBytes == 32 && LongwordSpriteSet.WordPixels == 32 && LongwordSpriteSet.BytesPerWordRow == 16
                            && frame.IndexAt(0, 0) == 1 && frame.IndexAt(1, 0) == 2
                            && frame.IsTransparent(2, 0) && frame.IndexAt(2, 0) == 0
                            && frame.IndexAt(31, 1) == 8 && !frame.IsTransparent(31, 1) && frame.IsTransparent(0, 1)
                            && LongwordSprites.Encode(one).AsSpan().SequenceEqual(literal);
        Check(tokens && literalShape,
            "a 32-px row is four big-endian plane longs, bit 31 the leftmost pixel, no mask: all planes zero is transparent",
            $"32 × 2 sprite = {one.SpriteBytes} B; pixel 0 = {frame.IndexAt(0, 0)}, pixel 1 = {frame.IndexAt(1, 0)}, pixel 31 row 1 = {frame.IndexAt(31, 1)}, {frame.TransparentCount} transparent pixels");

        // a two-frame set of 32 × 3 (16 bytes a row, 48 bytes a frame)
        const int width = 32;
        const int height = 3;
        const int count = 2;
        var indices = new byte[count * width * height];
        for (int sprite = 0; sprite < count; sprite++)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    byte value = (byte)((x + (y * 5) + (sprite * 7)) & 0xF);
                    indices[(sprite * width * height) + (y * width) + x] = value == 0 ? (byte)0 : value;
                }
            }
        }

        byte[] bytes = BuildLongwordRows(indices, width, height, count);
        LongwordSpriteSet set = LongwordSprites.Decode(bytes, width, height, count);
        byte[] reencoded = LongwordSprites.Encode(set);
        bool cellsAgree = true;
        for (int sprite = 0; sprite < count && cellsAgree; sprite++)
        {
            LongwordSprite item = set.Sprites[sprite];
            for (int y = 0; y < height && cellsAgree; y++)
            {
                for (int x = 0; x < width && cellsAgree; x++)
                {
                    int at = (sprite * width * height) + (y * width) + x;
                    if (item.IsTransparent(x, y) != (indices[at] == 0) || item.IndexAt(x, y) != indices[at])
                    {
                        cellsAgree = false;
                    }
                }
            }
        }

        Check(set.SpriteBytes == 48 && set.DataBytes == 96 && cellsAgree,
            "the longword-row decode reads indices and derives transparency (all four planes zero)",
            $"{set.Count} frames × {set.SpriteBytes} B, transparent {set.Sprites[0].TransparentCount} + {set.Sprites[1].TransparentCount} pixels");
        Check(reencoded.AsSpan().SequenceEqual(bytes),
            "encode(decode(bytes)) returns the identical longword-row sprite bytes");

        string widthRefusal = string.Empty;
        bool widthRefused = false;
        try
        {
            LongwordSprites.Decode(new byte[64], 16, 2, 1);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            widthRefused = true;
            widthRefusal = exception.Message;
        }

        Check(widthRefused, "a longword-row width that is not a multiple of 32 is refused by name", widthRefusal);

        // a 17-frame sheet (16 columns × 2 rows of 32 × 3 frames = 512 × 6) through the PNG
        const int sheetCount = 17;
        var sheetIndices = new byte[sheetCount * width * height];
        for (int sprite = 0; sprite < sheetCount; sprite++)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    sheetIndices[(sprite * width * height) + (y * width) + x] = (byte)((x + (y * 3) + sprite) & 0xF);
                }
            }
        }

        byte[] sheetBytes = BuildLongwordRows(sheetIndices, width, height, sheetCount);
        LongwordSpriteSet sheetSet = LongwordSprites.Decode(sheetBytes, width, height, sheetCount);
        PlanarImage sheetImage = LongwordSprites.ToSheet(sheetSet, Palette.FromStWords(BuildPaletteWords()));
        var sheetAsset = new PictureAsset(0x0000, sheetImage, LongwordSprites.SheetRule(sheetSet));
        byte[] sheetPng = sheetAsset.ToPng();
        PictureAsset sheetBack = PictureAsset.FromPng(sheetPng);
        string sheetRule = sheetBack.Sheet ?? string.Empty;
        LongwordSpriteSet sheetAgain = LongwordSprites.FromSheet(sheetBack);
        byte[] sheetRebuilt = LongwordSprites.Encode(sheetAgain);
        bool paddingZero = true;
        for (int x = width; x < 512; x++)
        {
            if (sheetImage.Indices[(3 * 512) + x] != 0)
            {
                paddingZero = false;
            }
        }

        Check(sheetImage.Geometry == new PlanarGeometry(512, 6, 4, PlanarLayout.ContiguousPlanes) && paddingZero,
            "a 17-frame sprite sheet composes into a 16 × 2 grid of 32 × 3 frames (512 × 6), the unused cell left at index 0",
            $"sheet {sheetImage.Geometry.Width} × {sheetImage.Geometry.Height}, rule '{LongwordSprites.SheetRule(sheetSet)}'");
        Check(sheetRule == "sprites,32,3,17,longword-row" && sheetAgain.Count == sheetCount
              && sheetRebuilt.AsSpan().SequenceEqual(sheetBytes),
            "binary → sheet PNG → binary rebuilds the 816 longword-row bytes from the PNG's own sheet metadata",
            $"rule '{sheetRule}', {sheetPng.Length}-byte PNG, {sheetRebuilt.Length} bytes rebuilt");

        byte[] mutatedBytes = (byte[])bytes.Clone();
        mutatedBytes[3] ^= 0x01;
        LongwordSpriteSet mutatedSet = LongwordSprites.Decode(mutatedBytes, width, height, count);
        int pixelMismatches = 0;
        for (int at = 0; at < width * height; at++)
        {
            if (mutatedSet.Sprites[0].Indices[at] != indices[at])
            {
                pixelMismatches++;
            }
        }

        var mutatedIndices = (byte[])indices.Clone();
        mutatedIndices[5] ^= 0x04;
        byte[] mutatedEncode = BuildLongwordRows(mutatedIndices, width, height, count);
        int byteMismatches = 0;
        for (int at = 0; at < bytes.Length; at++)
        {
            if (mutatedEncode[at] != bytes[at])
            {
                byteMismatches++;
            }
        }

        Check(pixelMismatches == 1 && byteMismatches == 1 && !LongwordSprites.Encode(mutatedSet).SequenceEqual(bytes),
            "one mutated longword byte changes exactly one pixel and one mutated pixel changes exactly one plane bit (the rows can go red)",
            $"{pixelMismatches} pixel mismatch, {byteMismatches} byte mismatch");
    }

    // =========================================================================================
    // 3d. the tracker decode and the relocatable SNDH player (#487)
    // =========================================================================================

    static void TrackerSound()
    {
        Console.WriteLine("3d. tracker decode and SNDH player — literal 8 070-byte driver, tables, render, relocation");

        byte[] fixture = BuildTrackerDriver();
        SoundTrackerDriver driver = SoundTrackerDriver.Read(fixture);

        // the tables
        bool tables = driver.Channels.Length == TrackerLayout.ChannelCount
                      && driver.Channels[0].Command == 0 && driver.Channels[0].Param == 0
                      && driver.Channels[8].Command == 2 && driver.Channels[8].StreamPointer == 0x0003FB72
                      && driver.Channels[27].Command == 0 && driver.Channels[27].Param == 8
                      && driver.Channels[1].Command == 0 && driver.Channels[1].Param == 1
                      && driver.Periods.Length == TrackerLayout.PeriodCount
                      && driver.Periods[0] == 0x0400 && driver.Periods[35] == 0x0423 && driver.Periods[83] == 0x0453
                      && driver.NoteOffsets.Length == TrackerLayout.NoteOffsetCount
                      && driver.NoteOffsets[0] == 0x0000 && driver.NoteOffsets[1] == 0x0020
                      && driver.NoteOffsets[2] == 0x0040 && driver.NoteOffsets[3] == 0x0000
                      && driver.Instruments.Length == 90 && driver.Instruments[0] == 0x7F
                      && driver.Instruments[1] == 0xFE && driver.Instruments[4] == 0x6C
                      && driver.Instruments[9] == 0x01
                      && driver.Effects.Length == 260 && driver.Effects[0] == 0x7F
                      && driver.Envelopes.Length == 48 && driver.Envelopes[0] == 0x03
                      && driver.Envelopes[1] == 0xDE && driver.Envelopes[8] == 0x92
                      && driver.SongBookings.Length == 9
                      && driver.SongBookings.SequenceEqual([0, 1, 2, 3, 4, 5, 6, 7, 27]);
        Check(tables,
            "the literal driver's tables read back: 29 channel entries, 9 music bookings (0..7, 27), 84 periods, 51 note offsets, 9 instruments, 20 effects, 6 envelopes",
            $"{driver.Channels.Length} channels, bookings {string.Join(",", driver.SongBookings)}, periods[35] = ${driver.Periods[35].ToString("X4", CultureInfo.InvariantCulture)}");

        // the note-offset quirk: selectors 51..54 read the words that follow the 51-word table
        // (envelope row 0), selector 55 reads envelope row 1's first word ($9262) and is refused.
        int stream51 = 0;
        string selector55 = string.Empty;
        try
        {
            stream51 = driver.NoteStream(51);
        }
        catch (InvalidDataException exception)
        {
            selector55 = "selector 51 refused: " + exception.Message;
        }

        string stream55 = string.Empty;
        try
        {
            _ = driver.NoteStream(55);
        }
        catch (InvalidDataException exception)
        {
            stream55 = exception.Message;
        }

        Check(stream51 == TrackerLayout.NoteStreams + 0x03DE && selector55.Length == 0
              && stream55.Contains("selector 55", StringComparison.Ordinal)
              && stream55.Contains("0x9262", StringComparison.Ordinal),
            "the note-offset lookup has no bound exactly as the engine reads it: selector 51 names 0x03DE (envelope row 0), selector 55's 0x9262 is refused by name",
            $"selector 51 → 0x{stream51:X4}; {stream55}");

        // every pattern-stream and note-stream opcode form, read from the streams to their 0xFF.
        TrackerSongDecode song0 = driver.DecodeSong(0);
        TrackerSongChannel ch0 = song0.Channels[0];
        TrackerSongChannel ch1 = song0.Channels[1];
        TrackerSongChannel ch2 = song0.Channels[2];
        string patternKinds = string.Join(",", ch0.Commands.Select(c => c.Kind));
        string phraseKinds = string.Join(",", ch0.Phrases[0].Commands.Select(c => c.Kind));
        bool patternOk = song0.Booking == 0 && ch0.StreamOffset == 0x1D58 && ch1.StreamOffset == 0x1D68
                         && ch2.StreamOffset == 0x1D78
                         && patternKinds == "Phrase,TickCount,Transpose,ScratchWrite,Phrase,End"
                         && ch0.Commands[0].Value == 0 && ch0.Commands[1].Value == 8
                         && ch0.Commands[2].Value == -5 && ch0.Commands[3].Value == 3 && ch0.Commands[3].Second == 5
                         && ch0.Commands[4].Value == 0
                         && ch1.Commands.Length == 3 && ch1.Commands[1].Value == 0x1F
                         && ch2.Commands.Length == 1 && ch2.Commands[0].Kind == TrackerCommandKind.End;
        bool phraseOk = ch0.Phrases.Length == 1
                        && ch0.Phrases[0].Selector == 0 && ch0.Phrases[0].StreamOffset == 0x191A
                        && ch1.Phrases.Length == 1
                        && ch1.Phrases[0].Selector == 1 && ch1.Phrases[0].StreamOffset == 0x193A
                        && phraseKinds == "Instrument,Flags,Note,Rest,RawPeriod,Effect,Effect,End"
                        && ch0.Phrases[0].Commands[0].Value == 0
                        && ch0.Phrases[0].Commands[1].Value == 5
                        && ch0.Phrases[0].Commands[2].Value == 23 && ch0.Phrases[0].Commands[2].Second == 16
                        && ch0.Phrases[0].Commands[3].Value == 0 && ch0.Phrases[0].Commands[3].Second == 4
                        && ch0.Phrases[0].Commands[4].Value == 0x01FA && ch0.Phrases[0].Commands[4].Second == 2
                        && ch0.Phrases[0].Commands[5].Value == 0xC4 && ch0.Phrases[0].Commands[5].Second == 3
                        && ch0.Phrases[0].Commands[6].Value == 0xC2 && ch0.Phrases[0].Commands[6].Second == 0
                        && ch1.Phrases[0].Commands.Length == 4
                        && ch1.Phrases[0].Commands[2].Value == 24 && ch1.Phrases[0].Commands[2].Second == 8;
        Check(patternOk && phraseOk,
            "song 0 decodes: every pattern-stream opcode (phrase selector, tick count, transpose -5, scratch write slot 3, end) and every note-stream opcode (instrument, flags, note, rest, raw period, 3-byte effect, 1-byte 0xC2 effect, end)",
            $"ch0 pattern [{patternKinds}], phrase 0 [{phraseKinds}], offsets 0x{ch0.StreamOffset:X4}/0x{ch0.Phrases[0].StreamOffset:X4}");

        TrackerSongDecode song8 = driver.DecodeSong(8);
        Check(song8.Booking == 27 && song8.Channels[0].StreamOffset == 0x1D98
              && song8.Channels[0].Phrases.Length == 1 && song8.Channels[0].Phrases[0].StreamOffset == 0x195A
              && song8.Channels[0].Phrases[0].Commands.Length == 2
              && song8.Channels[0].Phrases[0].Commands[0].Kind == TrackerCommandKind.Rest,
            "song 8 (booking 27) decodes to its shared stream and the rest-only phrase 2",
            $"booking {song8.Booking}, stream 0x{song8.Channels[0].StreamOffset:X4}, phrase 0x{song8.Channels[0].Phrases[0].StreamOffset:X4}");

        // the five-tick render, equal to the hand-computed script: play's four mute writes and the
        // first tick's eleven; then the mix update's eleven writes a tick, the period from the
        // literal table (index 23 + 0x0C = 35 → $0423), the attack's peak $6C/8 = $0D and the decay
        // $6C→$6A→$68→$66 landing $0C by the fifth tick.
        (byte Register, byte Value)[] script =
        [
            (7, 0x3F), (8, 0x00), (9, 0x00), (10, 0x00),
            (7, 0x3F), (0, 0x00), (1, 0x00), (2, 0x00), (3, 0x00), (4, 0x00), (5, 0x00), (6, 0x00), (8, 0x00), (9, 0x00), (10, 0x00),
            (7, 0x3C), (0, 0x23), (1, 0x04), (2, 0x24), (3, 0x04), (4, 0x00), (5, 0x00), (6, 0x00), (8, 0x0D), (9, 0x0D), (10, 0x00),
            (7, 0x3C), (0, 0x23), (1, 0x04), (2, 0x24), (3, 0x04), (4, 0x00), (5, 0x00), (6, 0x00), (8, 0x0D), (9, 0x0D), (10, 0x00),
            (7, 0x3C), (0, 0x23), (1, 0x04), (2, 0x24), (3, 0x04), (4, 0x00), (5, 0x00), (6, 0x00), (8, 0x0D), (9, 0x0D), (10, 0x00),
            (7, 0x3C), (0, 0x23), (1, 0x04), (2, 0x24), (3, 0x04), (4, 0x00), (5, 0x00), (6, 0x00), (8, 0x0C), (9, 0x0C), (10, 0x00),
        ];
        TrackerSongRender render = TrackerEngine.RenderSong(driver, 0, 5);
        var rendered = render.Ticks.SelectMany(t => t.Select(w => (w.Register, w.Value))).ToArray();
        bool scriptOk = rendered.Length == script.Length;
        int mismatch = -1;
        for (int at = 0; at < Math.Min(rendered.Length, script.Length); at++)
        {
            if (rendered[at].Register != script[at].Register || rendered[at].Value != script[at].Value)
            {
                scriptOk = false;
                mismatch = at;
                break;
            }
        }

        Check(scriptOk,
            "the five-tick render equals the hand-computed register script: the periods from the literal table, the attack's peak and the decay's volume steps on R8/R9",
            mismatch >= 0
                ? $"first mismatch at {mismatch}: rendered R{rendered[mismatch].Register}={rendered[mismatch].Value.ToString("X2", CultureInfo.InvariantCulture)} against script R{script[mismatch].Register}={script[mismatch].Value.ToString("X2", CultureInfo.InvariantCulture)}"
                : $"{rendered.Length} writes, {render.Ticks.Length} ticks");

        // a mutated source byte moves the render: the note's period index changes.
        byte[] mutated = (byte[])fixture.Clone();
        mutated[0x191C] = 0x18;
        TrackerSongRender mutatedRender = TrackerEngine.RenderSong(SoundTrackerDriver.Read(mutated), 0, 3);
        bool moved = mutatedRender.Ticks[1].Any(w => w.Register == 0 && w.Value == 0x24)
                     && mutatedRender.Ticks[1].Any(w => w.Register == 1 && w.Value == 0x04);
        Check(moved && !mutatedRender.Ticks[1].SequenceEqual(render.Ticks[1]),
            "one mutated note byte moves the rendered period (index 0x24 → $0424) and the tick's write list goes red",
            $"mutated tick 1 R0 = ${mutatedRender.Ticks[1].First(w => w.Register == 0).Value.ToString("X2", CultureInfo.InvariantCulture)}");

        // the refusals, each by name
        var refusals = new List<string>();
        void Refused(Action action)
        {
            try
            {
                action();
            }
            catch (InvalidDataException exception)
            {
                refusals.Add(exception.Message);
                return;
            }

            refusals.Add("(accepted)");
        }

        Refused(() => SoundTrackerDriver.Read(new byte[8069]));
        byte[] badCommand = (byte[])fixture.Clone();
        Put16(badCommand, TrackerLayout.ChannelTable + TrackerLayout.ChannelBytes, 3);
        Refused(() => SoundTrackerDriver.Read(badCommand));
        byte[] badSong = (byte[])fixture.Clone();
        Put16(badSong, TrackerLayout.SongTable, 0x0010);
        Refused(() => SoundTrackerDriver.Read(badSong));
        byte[] badOffset = (byte[])fixture.Clone();
        Put16(badOffset, TrackerLayout.NoteOffsets, 0xFFF0);
        Refused(() => SoundTrackerDriver.Read(badOffset));
        byte[] badSpan = (byte[])fixture.Clone();
        Put16(badSpan, TrackerLayout.ChannelTable - 2, 0x303C);   // a 4-byte instruction at a span's last word
        Refused(() => SoundTrackerDriver.Read(badSpan));
        byte[] badSelector = (byte[])fixture.Clone();
        badSelector[TrackerLayout.SongTable + 0x76] = 55;
        Refused(() => SoundTrackerDriver.Read(badSelector).DecodeSong(8));
        byte[] badNote = (byte[])fixture.Clone();
        badNote[0x195A] = 0x7C;
        Refused(() => TrackerEngine.RenderSong(SoundTrackerDriver.Read(badNote), 8, 1));
        byte[] noBooking = (byte[])fixture.Clone();
        Put16(noBooking, TrackerLayout.ChannelTable + TrackerLayout.ChannelBytes, 1);
        SoundTrackerDriver unbooked = SoundTrackerDriver.Read(noBooking);
        Refused(() => unbooked.DecodeSong(1));
        Refused(() => SoundTrackerPlayer.Wrap(unbooked));

        bool refusalsOk = refusals.Count == 9
                          && refusals[0].Contains("8069 bytes", StringComparison.Ordinal)
                          && refusals[1].Contains("command 3", StringComparison.Ordinal)
                          && refusals[2].Contains("outside the song streams", StringComparison.Ordinal)
                          && refusals[3].Contains("0xFFF0", StringComparison.Ordinal)
                          && refusals[4].Contains("decodes past its end", StringComparison.Ordinal)
                          && refusals[5].Contains("selector 55", StringComparison.Ordinal)
                          && refusals[6].Contains("period index -120", StringComparison.Ordinal)
                          && refusals[7].Contains("no music booking", StringComparison.Ordinal)
                          && refusals[8].Contains("subtune 1 cannot be mapped", StringComparison.Ordinal);
        Check(refusalsOk,
            "each refusal names its cause: a short driver, an unknown channel command, a song offset outside the streams, a note offset past the blob, a code span overrunning, selector 55, period index -120, a song without a booking and a subtune it cannot map",
            string.Join(" | ", refusals.Select(r => r.Length > 70 ? r[..70] + "…" : r)));

        // the player: the two relocated longwords, the subtune table, the shim decoded through the
        // tree's own reader, and the image read back.
        ImmutableArray<int> relocations = SoundTrackerPlayer.FindRelocations(fixture);
        SoundTrackerPlayer.PlayerImage player = SoundTrackerPlayer.Wrap(driver, [new SndhTag("TITL", "Fixture\0"u8.ToArray())]);
        SndhImage read = Sndh.Read(player.Image);
        int expectedShim = 8070 + 2 + (2 * 4) + (9 * 2);
        bool playerOk = relocations.Length == 2 && relocations[0] == 0x002 && relocations[1] == 0x00C
                        && player.SubtuneBookings.SequenceEqual([0, 1, 2, 3, 4, 5, 6, 7, 27])
                        && player.ShimOffset == expectedShim && player.Shim.Length == 43
                        && player.Init == expectedShim && player.Exit == TrackerLayout.PsgReset
                        && player.Play == TrackerLayout.SoundTick
                        && read.Init == expectedShim && read.Exit == 0 && read.Play == 0x1FC
                        && read.Code.Length == expectedShim + 86
                        && Word(read.Code, 8070) == 2
                        && Sndh.Wrap(read.Code, read.Init, read.Exit, read.Play, read.Tags).AsSpan().SequenceEqual(player.Image);
        Check(playerOk,
            "the wrapped image: the two in-region longwords relocated (0x002 the timer-vector immediate, 0x00C the absolute lea), the 9-word subtune table, the 43-word shim at 8098, play = sound_tick (0x1FC), exit = psg_reset, read back byte-identical",
            $"relocations {string.Join(",", relocations)}, shim 0x{player.ShimOffset:X}, code {read.Code.Length} B, image {player.Image.Length} B");

        var shimTexts = new List<string>();
        int shimBytes = 0;
        int cursor = player.ShimOffset;
        while (cursor < read.Code.Length)
        {
            var instruction = TheST.Emulator.Analysis.Disassembly.InstructionReader.Read(
                read.Code, 0, (uint)cursor);
            if (instruction is null)
            {
                shimTexts.Add("(undecodable)");
                break;
            }

            shimTexts.Add(instruction.Text);
            shimBytes += instruction.Length;
            cursor += instruction.Length;
        }

        string joined = string.Join(";", shimTexts);
        Check(shimBytes == player.Shim.Length * 2 && shimTexts.Count == 30
              && shimTexts[^1] == "rts"
              && joined.Contains("subi.l #$000367FC,d1", StringComparison.Ordinal)
              && joined.Contains("jsr 1014(a0)", StringComparison.Ordinal)
              && joined.Contains("jsr 190(a0)", StringComparison.Ordinal),
            "the shim decodes through the tree's reader over all 86 bytes: the load delta against $00367FC, the two jsr offsets (sound_timer_install 1014, sound_play 190)",
            $"{shimTexts.Count} instructions, {shimBytes} bytes; then: {shimTexts[^6]} … {shimTexts[^1]}");
    }

    /// <summary>
    /// The literal tracker driver fixture: 8 070 bytes at the measured layout's offsets, four NOP
    /// spans with two in-region absolute-long references, the channel table (bookings 0..7 → songs
    /// 0..7, entry 8 a timer effect, entry 27 → song 8), the song table, streams carrying every
    /// opcode form, and the tables. No bytes of the title's driver.
    /// </summary>
    static byte[] BuildTrackerDriver()
    {
        byte[] driver = new byte[TrackerLayout.RegionBytes];

        foreach ((int start, int end) in TrackerLayout.CodeSpans)
        {
            for (int at = start; at < end; at += 2)
            {
                Put16(driver, at, 0x4E71);                              // nop
            }
        }

        // 0x000: move.l #$0036C0E,$00000134 — the timer-A vector install (the immediate is in-region)
        Put16(driver, 0x000, 0x23FC);
        Put32(driver, 0x002, 0x0036C0E);
        Put32(driver, 0x006, 0x00000134);
        // 0x00A: lea $0036C84,a1 (the channel structs, absolute long)
        Put16(driver, 0x00A, 0x43F9);
        Put32(driver, 0x00C, 0x0036C84);
        // 0x010: lea $00000010(pc),a0 (PC-relative — not a relocation site)
        Put16(driver, 0x010, 0x41FA);
        Put16(driver, 0x012, 0x0010);

        for (int index = 0; index < TrackerLayout.ChannelCount; index++)
        {
            int at = TrackerLayout.ChannelTable + (index * TrackerLayout.ChannelBytes);
            int command = 1;
            int param = 0;
            uint pointer = 0;
            if (index < 8)
            {
                command = 0;
                param = index;
            }
            else if (index == 8)
            {
                command = 2;
                pointer = 0x0003FB72;
            }
            else if (index == 27)
            {
                command = 0;
                param = 8;
            }

            Put16(driver, at, (ushort)command);
            Put16(driver, at + 2, (ushort)param);
            Put32(driver, at + 4, pointer);
        }

        Put16(driver, TrackerLayout.SongTable + 0, 0x0036);
        Put16(driver, TrackerLayout.SongTable + 2, 0x0046);
        Put16(driver, TrackerLayout.SongTable + 4, 0x0056);
        for (int song = 1; song < TrackerLayout.SongCount; song++)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                Put16(driver, TrackerLayout.SongTable + (song * TrackerLayout.SongGraphBytes) + (channel * 2), 0x0076);
            }
        }

        byte[] stream0 = [0x00, 0x88, 0xFE, 0xFB, 0xC3, 0x05, 0x00, 0xFF];
        byte[] stream1 = [0x01, 0xBF, 0xFF];
        byte[] stream2 = [0xFF];
        byte[] shared = [0x02, 0xFF];
        stream0.CopyTo(driver, TrackerLayout.SongTable + 0x36);
        stream1.CopyTo(driver, TrackerLayout.SongTable + 0x46);
        stream2.CopyTo(driver, TrackerLayout.SongTable + 0x56);
        shared.CopyTo(driver, TrackerLayout.SongTable + 0x76);

        byte[] phrase0 = [0x80, 0x95, 0x17, 0x10, 0x7F, 0x04, 0x7E, 0x01, 0xFA, 0x02, 0xC4, 0x11, 0x22, 0x33, 0xC2, 0xFF];
        byte[] phrase1 = [0x80, 0x95, 0x18, 0x08, 0xFF];
        byte[] phrase2 = [0x7F, 0x02, 0xFF];
        phrase0.CopyTo(driver, TrackerLayout.NoteStreams + 0x00);
        phrase1.CopyTo(driver, TrackerLayout.NoteStreams + 0x20);
        phrase2.CopyTo(driver, TrackerLayout.NoteStreams + 0x40);

        for (int index = 0; index < TrackerLayout.NoteOffsetCount; index++)
        {
            ushort offset = index switch
            {
                0 => 0x0000,
                1 => 0x0020,
                2 => 0x0040,
                _ => 0x0000,
            };
            Put16(driver, TrackerLayout.NoteOffsets + (index * 2), offset);
        }

        for (int index = 0; index < TrackerLayout.PeriodCount; index++)
        {
            Put16(driver, TrackerLayout.NotePeriods + (index * 2), (ushort)(0x0400 + index));
        }

        byte[] instrument0 = [0x7F, 0xFE, 0x20, 0xF8, 0x6C, 0xFF, 0x00, 0x00, 0x00, 0x01];
        instrument0.CopyTo(driver, TrackerLayout.Instruments);
        byte[] effect0 = [0x7F, 0xF6, 0x20, 0xFC, 0x7F, 0x00, 0x01, 0x23, 0x00, 0x02, 0x9B, 0x00, 0x02];
        effect0.CopyTo(driver, TrackerLayout.Effects);

        // the psg struct masks (tone/noise on and off per channel), as the driver carries them
        byte[][] psgMasks =
        [
            [0xFE, 0xF7, 0x09],
            [0xFD, 0xEF, 0x12],
            [0xFB, 0xDF, 0x24],
        ];
        for (int channel = 0; channel < 3; channel++)
        {
            psgMasks[channel].CopyTo(driver, TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes));
        }

        byte[] envelope0 = [0x03, 0xDE, 0x03, 0xE8, 0x03, 0xF1, 0x03, 0xF6];
        byte[] envelope1 = [0x92, 0x62, 0xC2, 0x00, 0x00, 0x00, 0x00, 0x00];
        envelope0.CopyTo(driver, TrackerLayout.Envelopes);
        envelope1.CopyTo(driver, TrackerLayout.Envelopes + 8);
        return driver;
    }

    static void Put16(byte[] target, int offset, ushort value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    static int Word(byte[] source, int at) => (source[at] << 8) | source[at + 1];

    // =========================================================================================
    // 4. the PNG writer
    // =========================================================================================

    static void PngWriter()
    {
        Console.WriteLine("4. the PNG writer — ours over System.IO.Compression; binary → PNG → binary identical");

        byte[] indices = ScreenIndices(32, 8);
        ushort[] paletteWords = BuildPaletteWords();
        Palette palette = Palette.FromStWords(paletteWords);
        var geometry = new PlanarGeometry(32, 8, 4, PlanarLayout.WordInterleaved);
        byte[] planar = BuildInterleaved(indices, 32, 8, 4);
        PlanarImage image = PlanarScreen.Decode(planar, geometry, palette);
        var asset = new PictureAsset(0x1234, image);
        byte[] binary = asset.ToBytes();
        byte[] png = asset.ToPng();

        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        bool signatureOk = png.Length > 8 && png.AsSpan(0, 8).SequenceEqual(signature);
        Chunk[] chunks = ParseChunks(png);
        bool crcOk = chunks.All(chunk => chunk.CrcOk);
        Chunk ihdr = chunks.First(chunk => chunk.Type == "IHDR");
        uint width = ReadU32(ihdr.Data, 0);
        uint height = ReadU32(ihdr.Data, 4);
        bool ihdrOk = ihdr.Data.Length == 13 && width == 32 && height == 8
                      && ihdr.Data[8] == 8 && ihdr.Data[9] == 3 && ihdr.Data[10] == 0 && ihdr.Data[11] == 0 && ihdr.Data[12] == 0;
        Check(signatureOk && crcOk && ihdrOk,
            "the PNG is valid: signature, IHDR (32 × 8, bit depth 8, indexed colour), every chunk's CRC",
            $"{png.Length} bytes, {chunks.Length} chunks: {string.Join(" ", chunks.Select(chunk => chunk.Type))}");

        Chunk plte = chunks.First(chunk => chunk.Type == "PLTE");
        bool plteOk = plte.Data.Length == 48;
        for (int i = 0; i < 16 && plteOk; i++)
        {
            Rgb24 colour = palette.Colour(i);
            plteOk = plte.Data[(i * 3) + 0] == colour.R && plte.Data[(i * 3) + 1] == colour.G && plte.Data[(i * 3) + 2] == colour.B;
        }

        Check(plteOk,
            "PLTE carries the sixteen palette colours as the machine paints them (STE 12-bit nibble × 17)",
            $"entry 1 = #{plte.Data[3]:X2}{plte.Data[4]:X2}{plte.Data[5]:X2}, entry 15 = #{plte.Data[45]:X2}{plte.Data[46]:X2}{plte.Data[47]:X2}");

        Chunk text = chunks.First(chunk => chunk.Type == "tEXt");
        int nul = Array.IndexOf(text.Data, (byte)0);
        string keyword = Encoding.Latin1.GetString(text.Data, 0, nul);
        string metadata = Encoding.Latin1.GetString(text.Data, nul + 1, text.Data.Length - nul - 1);
        Check(keyword == "the-st" && metadata.Contains("first=1234", StringComparison.Ordinal)
              && metadata.Contains("width=32", StringComparison.Ordinal) && metadata.Contains("height=8", StringComparison.Ordinal)
              && metadata.Contains("planes=4", StringComparison.Ordinal)
              && metadata.Contains("layout=word-interleaved", StringComparison.Ordinal)
              && metadata.Contains("palette=0000," + paletteWords[1].ToString("X4", CultureInfo.InvariantCulture), StringComparison.Ordinal),
            "the metadata block holds the first word, the palette and the shape in a tEXt chunk",
            metadata.Length > 110 ? metadata[..110] + "…" : metadata);

        byte[]? inflated = InflateIdat(chunks);
        Check(inflated is not null && inflated.Length == (32 + 1) * 8 && inflated[0] == 0 && inflated[33] == 0,
            "IDAT inflates to (width + 1) × height filtered scanlines — filter 0, one byte + 32 indices a row",
            inflated is null ? "inflate failed" : $"{inflated.Length} bytes, row filters {inflated[0]}, {inflated[33]}");

        PictureAsset back = PictureAsset.FromPng(png);
        byte[] rebuilt = back.ToBytes();
        Check(rebuilt.AsSpan().SequenceEqual(binary) && back.FirstWord == 0x1234
              && back.Image.Indices.AsSpan().SequenceEqual(indices)
              && back.Image.Geometry == geometry,
            "binary → PNG → binary returns the identical bytes (162-byte picture: 2 + 32 palette + 128 data)",
            $"{binary.Length} bytes in, {rebuilt.Length} out, {png.Length}-byte PNG");

        // A corrupt PNG must be refused: flip one IDAT payload byte (the CRC no longer matches).
        byte[] corrupt = (byte[])png.Clone();
        int idatAt = IndexOfChunk(corrupt, "IDAT");
        corrupt[idatAt + 8] ^= 0x55;
        string refusal = string.Empty;
        bool refused = false;
        try
        {
            PictureAsset.FromPng(corrupt);
        }
        catch (InvalidDataException exception)
        {
            refused = true;
            refusal = exception.Message;
        }

        Check(refused, "a corrupt PNG (one IDAT byte flipped) is refused by name", refusal);

        // The full 320 × 200 screen round-trips too.
        byte[] screen = ScreenIndices(320, 200);
        var screenGeometry = PlanarGeometry.Low();
        PlanarImage screenImage = PlanarScreen.Decode(BuildInterleaved(screen, 320, 200, 4), screenGeometry, palette);
        var screenAsset = new PictureAsset(0x00AB, screenImage);
        byte[] screenPng = screenAsset.ToPng();
        byte[] screenBack = PictureAsset.FromPng(screenPng).ToBytes();
        Check(screenBack.AsSpan().SequenceEqual(screenAsset.ToBytes()),
            "a 320 × 200 four-plane picture round-trips through the PNG byte-identically",
            $"{screenAsset.ToBytes().Length} bytes, PNG {screenPng.Length} bytes");
    }

    readonly record struct Chunk(string Type, byte[] Data, bool CrcOk);

    static Chunk[] ParseChunks(byte[] png)
    {
        var chunks = new List<Chunk>();
        int at = 8;
        while (at + 12 <= png.Length)
        {
            int length = (int)ReadU32(png, at);
            string type = Encoding.ASCII.GetString(png, at + 4, 4);
            byte[] data = png.AsSpan(at + 8, length).ToArray();
            uint stored = ReadU32(png, at + 8 + length);
            byte[] typed = png.AsSpan(at + 4, 4 + length).ToArray();
            chunks.Add(new Chunk(type, data, stored == Crc32Literal(typed)));
            at += 12 + length;
            if (type == "IEND")
            {
                break;
            }
        }

        return [.. chunks];
    }

    static int IndexOfChunk(byte[] png, string type)
    {
        int at = 8;
        while (at + 12 <= png.Length)
        {
            int length = (int)ReadU32(png, at);
            if (Encoding.ASCII.GetString(png, at + 4, 4) == type)
            {
                return at;
            }

            at += 12 + length;
        }

        return -1;
    }

    static byte[]? InflateIdat(Chunk[] chunks)
    {
        using var data = new MemoryStream();
        foreach (Chunk chunk in chunks)
        {
            if (chunk.Type == "IDAT")
            {
                data.Write(chunk.Data);
            }
        }

        data.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(data, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true))
        {
            zlib.CopyTo(inflated);
        }

        return inflated.ToArray();
    }

    static uint ReadU32(byte[] source, int at) =>
        ((uint)source[at] << 24) | ((uint)source[at + 1] << 16) | ((uint)source[at + 2] << 8) | source[at + 3];

    static uint Crc32Literal(byte[] bytes)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    // =========================================================================================
    // 5. the PSG capture (the YM2149 register writes from the machine's own bus wire)
    // =========================================================================================

    static void PsgCapture()
    {
        Console.WriteLine("5. the YM2149 capture — a literal driver's register writes per video frame");

        Check(TheST.Machine.Ticks.Frame == 641_024,
            "the frame-cut rule is the machine's own PAL frame: Ticks.Frame = 313 × 2 048 = 641 024 ticks",
            $"{TheST.Machine.Ticks.Frame} ticks, {TheST.Machine.Ticks.Frame / (double)TheST.Machine.Ticks.Second * 1_000.0:F3} ms");

        var program = new PsgProgram();
        var recorder = new PsgRecorder(program.Machine.Engine, program.Machine.View);
        program.Start();
        recorder.RunTo(3 * TheST.Machine.Ticks.Frame);
        PsgCapture capture = recorder.Capture(3);

        var expected = new (int Frame, byte Register, byte Value)[]
        {
            (0, 0, 0x40), (0, 1, 0x00), (0, 7, 0x3F),
            (1, 0, 0x80), (1, 8, 0x0F),
            (2, 1, 0x01), (2, 7, 0x00),
        };

        bool same = capture.Writes.Length == expected.Length;
        int firstWrong = -1;
        for (int i = 0; i < expected.Length && same; i++)
        {
            PsgWrite write = capture.Writes[i];
            if (write.Frame != expected[i].Frame || write.Register != expected[i].Register || write.Value != expected[i].Value)
            {
                same = false;
                firstWrong = i;
            }
        }

        Check(same,
            "the captured register writes equal the literal script, register and value, frame by frame",
            same
                ? $"{capture.Writes.Length} writes in frames {string.Join(", ", capture.ByFrame().Select(f => $"{f.Frame}:{f.Writes.Length}"))}"
                : firstWrong >= 0
                    ? $"write {firstWrong}: frame {capture.Writes[firstWrong].Frame} reg {capture.Writes[firstWrong].Register} value ${capture.Writes[firstWrong].Value:X2} vs expected frame {expected[firstWrong].Frame} reg {expected[firstWrong].Register} value ${expected[firstWrong].Value:X2}"
                    : $"captured {capture.Writes.Length} writes, expected {expected.Length}");

        bool framesCut = capture.Writes.All(write => write.Frame == write.Instant / 641_024);
        Check(framesCut && capture.Frames == 3 && capture.FrameTicks == 641_024
              && capture.ByFrame().Length == 3,
            "each write belongs to the frame its instant falls in — frame f opens at f × 641 024",
            string.Join(", ", capture.ByFrame().Select(frame =>
                $"frame {frame.Frame}: {frame.Writes[0].Instant}–{frame.Writes[^1].Instant}")));

        Check(capture.SelectWrites == 8 && capture.IgnoredWrites == 2,
            "the address-port selects are counted (8), and the chip's ignored writes too (the odd alias and a data write with select $20)",
            $"{capture.SelectWrites} select(s), {capture.IgnoredWrites} ignored, {capture.Writes.Length} captured write(s)");

        byte[] captureHash = Encoding.ASCII.GetBytes(string.Join(",", capture.Writes.Select(w => $"{w.Frame}/{w.Register}/{w.Value}")));
        PsgWrite first = capture.Writes.Length > 0 ? capture.Writes[0] : default;
        Check(capture.Writes.Length > 0 && first.Instant == capture.Writes[0].Instant && capture.Writes[0].Instant < 641_024,
            "the first scripted write lands in frame 0, as the literal program's first instructions do",
            $"first write at tick {first.Instant} (frame {first.Frame}), {AnalysisHash.Sha256Hex(captureHash)[..16]}…");

        // #451: the PSG register anchor — the Sound chip's own channel holds one record per
        // accepted data-port write, equal to the bus-wire capture's writes in register and value
        // and in order (the capture cuts at the CPU's assertion instant; the anchor is stamped
        // with the chip's own instant, when the System Control Unit answered and the store landed —
        // check-sound's anchor row compares the anchor with the bus cycle's release instant).
        IWireLog anchors = program.Machine.Engine.Log(Channels.PsgRegisters);
        bool anchored = anchors.Count == capture.Writes.Length && capture.Writes.Length == 7;

        for (int index = 0; index < capture.Writes.Length && anchored; index++)
        {
            Record record = anchors[index];
            PsgWrite write = capture.Writes[index];
            anchored &= record.Instant >= write.Instant
                && record.Mask == 0xFFFF
                && (record.Value >> 8) == write.Register
                && (record.Value & 0xFF) == write.Value;
        }

        Check(anchored,
            "Channels.PsgRegisters holds one anchor per accepted data write — 7 records equal to the capture's bus-wire writes, register and value, in order, stamped at the answering bus cycle",
            anchored
                ? $"{anchors.Count} anchor(s) = {capture.Writes.Length} write(s): " +
                  string.Join(" ", capture.Writes.Select((w, i) => $"{w.Instant}→{anchors[i].Instant}:R{w.Register}=${w.Value:X2}"))
                : $"{anchors.Count} anchor(s)" +
                  (anchors.Count > 0 ? $", first at {anchors[0].Instant} value ${anchors[0].Value:X4}" : string.Empty) +
                  $" vs {capture.Writes.Length} write(s)" +
                  (capture.Writes.Length > 0 ? $", first at {capture.Writes[0].Instant} R{capture.Writes[0].Register}=${capture.Writes[0].Value:X2}" : string.Empty));

        Check(anchors.Count == capture.Writes.Length && capture.SelectWrites == 8 && capture.IgnoredWrites == 2,
            "the select writes and the chip's ignored writes append no anchor — 7 anchors for 7 accepted writes beside 8 selects and 2 ignored writes",
            $"{anchors.Count} anchor(s) for {capture.Writes.Length} accepted write(s), {capture.SelectWrites} select(s), {capture.IgnoredWrites} ignored write(s)");
    }

    /// <summary>
    /// A bare machine whose literal 68000 program writes the PSG script: frame 0's three writes,
    /// a void odd-alias write, a delay past a frame boundary, frame 1's select-$20-ignored write
    /// and two real writes, another delay, frame 2's two writes, then STOP.
    /// </summary>
    sealed class PsgProgram
    {
        readonly List<ushort> _code = [];
        bool _started;

        public PsgProgram()
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007F000);
            Put32(rom, 4, 0x00000100);
            Machine.LoadRom(rom);

            // frame 0
            Write(0, 0x40);
            Write(1, 0x00);
            Write(7, 0x3F);
            MoveB(0x99, 0xFF8801);          // odd alias: void, the chip ignores the store
            Delay(16_440);                  // #467: 40 ticks a dbra iteration on the four-clock bus

            // frame 1
            MoveB(0x20, 0xFF8800);          // a select above 15: the next data write is ignored
            MoveB(0x55, 0xFF8802);
            Write(0, 0x80);
            Write(8, 0x0F);
            Delay(16_440);

            // frame 2
            Write(1, 0x01);
            Write(7, 0x00);
            Stop();
        }

        public MachineModel Machine { get; }

        void Write(byte register, byte value)
        {
            MoveB(register, 0xFF8800);
            MoveB(value, 0xFF8802);
        }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void Delay(ushort count)
        {
            _code.Add(0x303C);              // move.w #count,d0
            _code.Add(count);
            _code.Add(0x51C8);              // dbra d0,loop (10 clocks = 40 ticks an iteration, #467)
            _code.Add(0xFFFE);
        }

        void Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
        }

        public void Start()
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            if (!_started)
            {
                _started = true;
                Machine.Start();
            }
        }
    }

    // =========================================================================================
    // 6. the SNDH wrap
    // =========================================================================================

    static void SndhWrap()
    {
        Console.WriteLine("6. the SNDH wrap — three bra.w entries at 0/4/8, 'SNDH' at 12, tags, 'HDNS', the driver");

        var driver = new byte[48];
        driver[0] = 0x4E;
        driver[1] = 0x75;
        driver[4] = 0x4E;
        driver[5] = 0x75;
        driver[8] = 0x4E;
        driver[9] = 0x75;
        for (int i = 10; i < driver.Length; i++)
        {
            driver[i] = (byte)((i * 7) + 3);
        }

        const int initOffset = 0;
        const int exitOffset = 4;
        const int playOffset = 8;
        SndhTag[] tags = [new("TITL", Encoding.Latin1.GetBytes("Test Tune\0")), new("COMP", Encoding.Latin1.GetBytes("Someone\0"))];
        byte[] image = Sndh.Wrap(driver, initOffset, exitOffset, playOffset, tags);

        int expectedCodeOffset = 16 + (8 + 10) + (8 + 8) + 8;   // header + tags + 'HDNS'+len
        bool branchWords = image[0] == 0x60 && image[1] == 0x00
                           && image[4] == 0x60 && image[5] == 0x00
                           && image[8] == 0x60 && image[9] == 0x00;
        int[] targets = new int[3];
        for (int branch = 0; branch < 3; branch++)
        {
            int at = branch * 4;
            short displacement = (short)((image[at + 2] << 8) | image[at + 3]);
            targets[branch] = at + 2 + displacement;
        }

        Check(branchWords && image.Length == expectedCodeOffset + driver.Length
              && image[12] == (byte)'S' && image[13] == (byte)'N' && image[14] == (byte)'D' && image[15] == (byte)'H',
            "the wrap writes three bra.w opcodes ($6000) at 0/4/8 and 'SNDH' at offset 12, big-endian",
            $"{image.Length} bytes: header $6000 ${image[2]:X2}${image[3]:X2} $6000 ${image[6]:X2}${image[7]:X2} $6000 ${image[10]:X2}${image[11]:X2} 'SNDH'");

        Check(targets[0] == expectedCodeOffset + initOffset
              && targets[1] == expectedCodeOffset + exitOffset
              && targets[2] == expectedCodeOffset + playOffset,
            "each branch's displacement resolves to the driver's own entry offset after the tags",
            $"code at {expectedCodeOffset}: init {targets[0]}, exit {targets[1]}, play {targets[2]}");

        bool tagBytes = image[16] == (byte)'T' && image[17] == (byte)'I' && image[18] == (byte)'T' && image[19] == (byte)'L'
                        && ((image[20] << 24) | (image[21] << 16) | (image[22] << 8) | image[23]) == 10
                        && image[24] == (byte)'T' && image[30] == (byte)'u' && image[33] == 0
                        && image[34] == (byte)'C' && image[35] == (byte)'O' && image[36] == (byte)'M' && image[37] == (byte)'P'
                        && ((image[38] << 24) | (image[39] << 16) | (image[40] << 8) | image[41]) == 8;
        int terminatorAt = expectedCodeOffset - 8;
        bool terminator = image[terminatorAt] == (byte)'H' && image[terminatorAt + 1] == (byte)'D'
                          && image[terminatorAt + 2] == (byte)'N' && image[terminatorAt + 3] == (byte)'S'
                          && image[terminatorAt + 4] == 0 && image[terminatorAt + 5] == 0
                          && image[terminatorAt + 6] == 0 && image[terminatorAt + 7] == 0;
        bool driverBytes = image.AsSpan(expectedCodeOffset, driver.Length).SequenceEqual(driver);
        Check(tagBytes && terminator && driverBytes,
            "the tags are framed ID + big-endian length + data, closed by 'HDNS' + 0, then the unmodified driver",
            $"TITL length 10, COMP length 8, terminator at {terminatorAt}, driver at {expectedCodeOffset}");

        SndhImage read = Sndh.Read(image);
        Check(read.Init == initOffset && read.Exit == exitOffset && read.Play == playOffset
              && read.CodeOffset == expectedCodeOffset
              && read.Code.AsSpan().SequenceEqual(driver)
              && read.Tags.Length == 2
              && read.Tags[0].Id == "TITL" && read.Tags[0].Data.AsSpan().SequenceEqual(tags[0].Data)
              && read.Tags[1].Id == "COMP" && read.Tags[1].Data.AsSpan().SequenceEqual(tags[1].Data),
            "Read answers the entry offsets, the tags and the driver's bytes identically",
            $"init {read.Init}, exit {read.Exit}, play {read.Play}, code {read.Code.Length} bytes at {read.CodeOffset}");

        byte[] again = Sndh.Wrap(read.Code, read.Init, read.Exit, read.Play, read.Tags);
        Check(again.AsSpan().SequenceEqual(image),
            "Read -> Wrap reproduces the image byte for byte (deterministic, no timestamp or host fact)",
            $"{again.Length} bytes, {AnalysisHash.Sha256Hex(again)[..16]}…");

        string refused = string.Empty;
        bool refusedBadSignature = false;
        try
        {
            byte[] tampered = (byte[])image.Clone();
            tampered[12] = (byte)'X';
            Sndh.Read(tampered);
        }
        catch (InvalidDataException exception)
        {
            refusedBadSignature = true;
            refused = exception.Message;
        }

        Check(refusedBadSignature, "a tampered signature is refused by name", refused);
    }

    // =========================================================================================
    // 7. the RSC reader
    // =========================================================================================

    static void RscReader()
    {
        Console.WriteLine("7. the RSC reader — header, trees, strings, BITBLK (EmuTOS rsdefs.h / draft.c)");

        var tree0 = new RscObject[]
        {
            new(Next: -1, Head: 1, Tail: 2, Type: 20, Flags: 0, State: 0, Spec: 0, X: 0, Y: 0, Width: 80, Height: 25),
            new(Next: 2, Head: -1, Tail: -1, Type: RscObject.GString, Flags: 0x0001, State: 0, Spec: 0, X: 0, Y: 0, Width: 40, Height: 13, Text: " Desk "),
            new(Next: -1, Head: -1, Tail: -1, Type: RscObject.GString, Flags: 0x0021, State: 0, Spec: 0, X: 40, Y: 0, Width: 40, Height: 13, Text: " File "),
        };
        var tree1 = new RscObject[]
        {
            new(Next: -1, Head: 1, Tail: 3, Type: 20, Flags: 0, State: 0, Spec: 0x0011, X: 0, Y: 0, Width: 160, Height: 80),
            new(Next: 2, Head: -1, Tail: -1, Type: RscObject.GString, Flags: 0, State: 0, Spec: 0, X: 4, Y: 4, Width: 60, Height: 13, Text: "Hello"),
            new(Next: 3, Head: -1, Tail: -1, Type: RscObject.GImage, Flags: 0, State: 0, Spec: 0, X: 4, Y: 20, Width: 32, Height: 16, ImageIndex: 0),
            new(Next: -1, Head: -1, Tail: -1, Type: RscObject.GButton, Flags: 0x0025, State: 0, Spec: 0, X: 60, Y: 60, Width: 30, Height: 16, Text: " OK "),
        };
        byte[] bitmap = [0xFF, 0x00, 0xF0, 0x0F, 0xAA, 0x55, 0xCC, 0x33];
        var blocks = new RscBitBlock[]
        {
            new(Index: 0, StructOffset: 0, DataOffset: 0, WidthBytes: 4, Height: 2, X: 1, Y: 2, Colour: 0, Data: [.. bitmap]),
        };
        var freeStrings = new RscString[] { new(0, "alpha"), new(0, "beta gamma") };
        var model = new RscFile(
            [new RscTree(0, 0, [.. tree0]), new RscTree(1, 0, [.. tree1])],
            [.. freeStrings],
            [.. blocks]);
        byte[] bytes = model.Write();

        // The canonical layout's offsets, written out literally from draft.c's analyse_resource:
        //   trindex 36 | objects 44 (7 × 24 = 168) | tedinfo 212 | iconblk 212 | bitblk 212 (+14 = 226)
        //   frstr 226 (+8 = 234) | free strings 17 | string 251 | object strings 25 | frimg 276
        //   imdata 276 | data 8 | rssize 284
        RscHeader header = model.Header;
        Check(bytes.Length == 284
              && header.Version == 0 && header.TreeIndexOffset == 36 && header.ObjectOffset == 44
              && header.TedInfoOffset == 212 && header.BitBlockOffset == 212 && header.FreeStringIndexOffset == 226
              && header.StringOffset == 251 && header.ImageDataOffset == 276 && header.FreeImageIndexOffset == 276
              && header.Objects == 7 && header.Trees == 2 && header.BitBlocks == 1 && header.FreeStrings == 2
              && header.ResourceSize == 284,
            "the writer emits the canonical layout: header 36, tree index, objects, bitblks, free strings, object strings, data",
            $"trindex {header.TreeIndexOffset}, object {header.ObjectOffset}, bitblk {header.BitBlockOffset}, frstr {header.FreeStringIndexOffset}, string {header.StringOffset}, imdata {header.ImageDataOffset}, rssize {header.ResourceSize}");

        int Word(int offset) => (bytes[offset] << 8) | bytes[offset + 1];
        int Long(int offset) => (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
        Check(Word(0) == 0 && Word(18) == 36 && Word(20) == 7 && Word(22) == 2 && Word(34) == 284
              && Long(36) == 44 && Long(40) == 116
              && Long(44 + 12) == 0
              && Long(68 + 12) == 251 && Long(92 + 12) == 258
              && Long(140 + 12) == 265 && Long(164 + 12) == 212 && Long(188 + 12) == 271,
            "the header bytes carry the fields at rsdefs.h's offsets; tree specs point at the string pool and the BITBLK",
            $"tree index [{Long(36)}, {Long(40)}], string objects at {Long(80)}/{Long(104)}, image spec {Long(176)}");

        RscFile read = RscFile.Read(bytes);
        RscHeader rh = read.Header;
        bool headerSame = rh.Version == 0 && rh.ObjectOffset == 44 && rh.TreeIndexOffset == 36
                          && rh.FreeStringIndexOffset == 226 && rh.StringOffset == 251 && rh.ImageDataOffset == 276
                          && rh.Objects == 7 && rh.Trees == 2 && rh.BitBlocks == 1 && rh.FreeStrings == 2 && rh.ResourceSize == 284;
        Check(headerSame && read.Trees.Length == 2 && read.Trees[0].Objects.Length == 3 && read.Trees[1].Objects.Length == 4,
            "Read parses the header and the two trees (3 + 4 objects, LASTOB ending each)",
            $"trees {read.Trees.Length}, objects {read.Trees.Sum(tree => tree.Objects.Length)}");

        RscObject desk = read.Trees[0].Objects[1];
        RscObject file = read.Trees[0].Objects[2];
        RscObject hello = read.Trees[1].Objects[1];
        RscObject ok = read.Trees[1].Objects[3];
        RscObject imageObject = read.Trees[1].Objects[2];
        Check(desk.Text == " Desk " && file.Text == " File " && hello.Text == "Hello" && ok.Text == " OK "
              && desk.IsLast == false && file.IsLast && ok.IsLast
              && imageObject.IsImageType && imageObject.ImageIndex == 0
              && read.Trees[1].Objects[0].Spec == 0x0011,
            "the object trees carry their texts, the LASTOB flags and the image's BITBLK index",
            $"texts '{desk.Text}', '{file.Text}', '{hello.Text}', '{ok.Text}'; image {imageObject.ImageIndex}");

        Check(read.FreeStrings.Length == 2 && read.FreeStrings[0].Text == "alpha" && read.FreeStrings[1].Text == "beta gamma"
              && read.BitBlocks.Length == 1 && read.BitBlocks[0].WidthBytes == 4 && read.BitBlocks[0].Height == 2
              && read.BitBlocks[0].Data.AsSpan().SequenceEqual(bitmap),
            "the free strings and the BITBLK's 4 × 2 bitmap bytes read back",
            $"strings '{read.FreeStrings[0].Text}', '{read.FreeStrings[1].Text}'; bitmap {Convert.ToHexString(read.BitBlocks[0].Data.AsSpan())}");

        byte[] rewritten = read.Write();
        Check(rewritten.AsSpan().SequenceEqual(bytes),
            "Write(Read(bytes)) is byte-identical (the round trip)",
            $"{rewritten.Length} bytes, {Convert.ToHexString(rewritten.AsSpan(0, 4))} … {Convert.ToHexString(rewritten.AsSpan(280, 4))}");

        byte[] badLength = (byte[])bytes.Clone();
        badLength[35] ^= 0x01;
        string refusal = string.Empty;
        bool refused = false;
        try
        {
            RscFile.Read(badLength);
        }
        catch (InvalidDataException exception)
        {
            refused = true;
            refusal = exception.Message;
        }

        Check(refused, "an old-format header whose rsh_rssize disagrees with the file length is refused", refusal);
    }

    // =========================================================================================
    // 8. CLI assets
    // =========================================================================================

    static void CliVerb()
    {
        Console.WriteLine("8. CLI assets — the verbs, their envelope, determinism and --out");

        string directory = Path.Combine(Path.GetTempPath(), "assets-430-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            byte[] indices = ScreenIndices(32, 8);
            ushort[] paletteWords = BuildPaletteWords();
            byte[] raw = BuildInterleaved(indices, 32, 8, 4);
            string rawPath = Path.Combine(directory, "screen.bin");
            File.WriteAllBytes(rawPath, raw);
            string paletteToken = string.Join(",", paletteWords.Select(w => w.ToString("X4", CultureInfo.InvariantCulture)));
            string pngPath = Path.Combine(directory, "screen.png");

            string screenArgs = $"assets screen {rawPath} --width 32 --height 8 --planes 4 --layout word-interleaved --palette {paletteToken} --first-word 1234 --png {pngPath}";
            string first = RunCli(screenArgs, out int firstExit);
            string second = RunCli(screenArgs, out int secondExit);
            Check(firstExit == 0 && secondExit == 0 && first == second,
                "CLI assets screen: exit 0, payload byte-stable across two runs");

            bool noHostPath = !first.Contains(directory, StringComparison.Ordinal)
                              && !first.Contains("/tmp", StringComparison.Ordinal)
                              && !first.Contains("/opt/", StringComparison.Ordinal);
            using (JsonDocument document = JsonDocument.Parse(first))
            {
                JsonElement root = document.RootElement;
                bool envelope = root.GetProperty("ok").GetBoolean()
                                && root.GetProperty("verb").GetString() == "assets"
                                && root.GetProperty("asset").GetString() == "screen"
                                && root.GetProperty("width").GetInt32() == 32 && root.GetProperty("height").GetInt32() == 8
                                && root.GetProperty("layout").GetString() == "word-interleaved";
                JsonElement png = root.GetProperty("png");
                bool pngRow = png.GetProperty("identical").GetBoolean()
                              && png.GetProperty("bytes").GetInt32() == new FileInfo(pngPath).Length
                              && png.GetProperty("colourType").GetString() == "indexed-8"
                              && png.GetProperty("paletteEntries").GetInt32() == 16;
                bool paletteRow = root.GetProperty("palette").GetArrayLength() == 16
                                  && root.GetProperty("palette")[1].GetProperty("ste12Bit").GetString() == "0EEE"
                                  && root.GetProperty("palette")[1].GetProperty("rgb").GetString() == "#eeeeee"
                                  && root.GetProperty("indices").GetArrayLength() == 256
                                  && root.GetProperty("indicesSha256").GetString()!.Length == 64;
                Check(envelope && pngRow && paletteRow && noHostPath,
                    "CLI assets screen envelope: geometry, palette words, indices hash, PNG round trip identical, no host path",
                    $"{first.Length} chars, PNG {png.GetProperty("bytes").GetInt32()} bytes");
            }

            string outPath = Path.Combine(directory, "screen.json");
            string outRun = RunCli(screenArgs + $" --out {outPath}", out int outExit);
            using (JsonDocument document = JsonDocument.Parse(outRun))
            {
                JsonElement root = document.RootElement;
                bool small = outExit == 0 && root.GetProperty("ok").GetBoolean()
                             && root.GetProperty("verb").GetString() == "assets"
                             && root.GetProperty("outBytes").GetInt32() > 1000
                             && File.Exists(outPath)
                             && File.ReadAllText(outPath).TrimEnd('\n') == first;
                Check(small, "CLI assets --out writes the payload file and prints the small envelope");
            }

            // sprite
            const int spriteWidth = 32;
            const int spriteHeight = 2;
            var spriteIndices = new byte[spriteWidth * spriteHeight];
            var spriteTransparent = new bool[spriteWidth * spriteHeight];
            for (int y = 0; y < spriteHeight; y++)
            {
                for (int x = 0; x < spriteWidth; x++)
                {
                    int at = (y * spriteWidth) + x;
                    spriteIndices[at] = (byte)((x + y) & 0xF);
                    spriteTransparent[at] = (x % 4) == 0;
                }
            }

            byte[] spriteBytes = BuildSpriteSet(spriteIndices, spriteTransparent, spriteWidth, spriteHeight, 1);
            string spritePath = Path.Combine(directory, "sprites.bin");
            File.WriteAllBytes(spritePath, spriteBytes);
            string spriteRun = RunCli($"assets sprite {spritePath} --width {spriteWidth} --height {spriteHeight} --count 1", out int spriteExit);
            using (JsonDocument document = JsonDocument.Parse(spriteRun))
            {
                JsonElement root = document.RootElement;
                bool ok = spriteExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "sprite"
                          && root.GetProperty("maskFirst").GetBoolean() && root.GetProperty("maskTransparent").GetBoolean()
                          && root.GetProperty("plane0Lsb").GetBoolean()
                          && root.GetProperty("roundTrip").GetBoolean()
                          && root.GetProperty("sprites").GetArrayLength() == 1
                          && root.GetProperty("sprites")[0].GetProperty("transparent").GetInt32() == 16;
                Check(ok, "CLI assets sprite: the typed grid facts, 16 transparent pixels of 64, round trip true");
            }

            // longword-row sprites with a sheet PNG round trip (#486)
            const int lwWidth = 32;
            const int lwHeight = 2;
            var lwIndices = new byte[lwWidth * lwHeight];
            for (int i = 0; i < lwIndices.Length; i++)
            {
                lwIndices[i] = (byte)(((i % lwWidth) + (i / lwWidth)) & 0xF);
            }

            byte[] lwBytes = BuildLongwordRows(lwIndices, lwWidth, lwHeight, 1);
            string lwPath = Path.Combine(directory, "frames.bin");
            File.WriteAllBytes(lwPath, lwBytes);
            string lwPng = Path.Combine(directory, "frames.png");
            string lwRun = RunCli($"assets sprite {lwPath} --width {lwWidth} --height {lwHeight} --count 1 --layout longword-row --png {lwPng} --png-roundtrip", out int lwExit);
            using (JsonDocument document = JsonDocument.Parse(lwRun))
            {
                JsonElement root = document.RootElement;
                bool ok = lwExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "sprite"
                          && root.GetProperty("layout").GetString() == "longword-row"
                          && !root.GetProperty("maskFirst").GetBoolean()
                          && root.GetProperty("transparentWhere").GetString() == "all-planes-zero"
                          && root.GetProperty("roundTrip").GetBoolean()
                          && root.GetProperty("png").GetProperty("identical").GetBoolean()
                          && root.GetProperty("png").GetProperty("sheet").GetString() == "sprites,32,2,1,longword-row"
                          && root.GetProperty("sprites").GetArrayLength() == 1
                          && File.Exists(lwPng)
                          && File.ReadAllBytes(lwPng).Length == root.GetProperty("png").GetProperty("bytes").GetInt32();
                Check(ok, "CLI assets sprite --layout longword-row: decoded, --png writes the frame sheet PNG, --png-roundtrip identical");
            }

            // tile
            var tile = new byte[16 * 16];
            for (int i = 0; i < tile.Length; i++)
            {
                tile[i] = (byte)(i & 0xF);
            }

            byte[] tileBytes = BuildInterleaved(tile, 16, 16, 4);
            string tilePath = Path.Combine(directory, "tiles.bin");
            File.WriteAllBytes(tilePath, tileBytes);
            string tileRun = RunCli($"assets tile {tilePath} --width 16 --height 16 --planes 4 --count 1 --layout word-interleaved", out int tileExit);
            using (JsonDocument document = JsonDocument.Parse(tileRun))
            {
                JsonElement root = document.RootElement;
                bool ok = tileExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "tile"
                          && root.GetProperty("roundTrip").GetBoolean()
                          && root.GetProperty("tiles").GetArrayLength() == 1;
                Check(ok, "CLI assets tile: 16 × 16 four-plane tile decoded and round-tripped");
            }

            // tile in the plane-byte-rows layout with a sheet PNG round trip (#485)
            var glyph = new byte[8 * 8];
            for (int i = 0; i < glyph.Length; i++)
            {
                glyph[i] = (byte)(((i / 8) + (i % 8)) & 0xF);
            }

            byte[] planeBytes = BuildPlaneByteRows(glyph, 8, 8, 4);
            string planePath = Path.Combine(directory, "font.bin");
            File.WriteAllBytes(planePath, planeBytes);
            string planePng = Path.Combine(directory, "font.png");
            string planeRun = RunCli($"assets tile {planePath} --width 8 --height 8 --planes 4 --count 1 --layout plane-byte-rows --png {planePng} --png-roundtrip", out int planeExit);
            using (JsonDocument document = JsonDocument.Parse(planeRun))
            {
                JsonElement root = document.RootElement;
                bool ok = planeExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("layout").GetString() == "plane-byte-rows"
                          && root.GetProperty("roundTrip").GetBoolean()
                          && root.GetProperty("png").GetProperty("identical").GetBoolean()
                          && root.GetProperty("png").GetProperty("sheet").GetString() == "tiles,8,8,1,plane-byte-rows"
                          && File.Exists(planePng)
                          && File.ReadAllBytes(planePng).Length == root.GetProperty("png").GetProperty("bytes").GetInt32();
                Check(ok, "CLI assets tile plane-byte-rows: an 8 × 8 tile decoded, --png writes the sheet PNG, --png-roundtrip identical");
            }

            // sndh
            var driver = new byte[32];
            for (int i = 0; i < driver.Length; i++)
            {
                driver[i] = (byte)(0x40 + i);
            }

            string driverPath = Path.Combine(directory, "driver.bin");
            string sndhPath = Path.Combine(directory, "tune.sndh");
            File.WriteAllBytes(driverPath, driver);
            string sndhRun = RunCli($"assets sndh {driverPath} --init 0 --exit 4 --play 8 --title TestTune --write {sndhPath}", out int sndhExit);
            using (JsonDocument document = JsonDocument.Parse(sndhRun))
            {
                JsonElement root = document.RootElement;
                bool ok = sndhExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "sndh"
                          && root.GetProperty("identical").GetBoolean()
                          && root.GetProperty("init").GetInt32() == 0 && root.GetProperty("play").GetInt32() == 8
                          && root.GetProperty("tags").GetArrayLength() == 1
                          && root.GetProperty("tags")[0].GetProperty("id").GetString() == "TITL"
                          && File.Exists(sndhPath)
                          && File.ReadAllBytes(sndhPath).Length == root.GetProperty("imageBytes").GetInt32();
                Check(ok, "CLI assets sndh: wrapped driver read back identical, tags listed, --write writes the image");
            }

            // sndh decode and the relocatable player (#487)
            string fixturePath = Path.Combine(directory, "tracker.bin");
            File.WriteAllBytes(fixturePath, BuildTrackerDriver());
            string decodeRun = RunCli($"assets sndh decode {fixturePath} --song 0 --frames 2", out int decodeExit);
            using (JsonDocument document = JsonDocument.Parse(decodeRun))
            {
                JsonElement root = document.RootElement;
                JsonElement songs = root.GetProperty("songs");
                JsonElement ticks = root.GetProperty("render").GetProperty("songs")[0].GetProperty("ticks");
                bool ok = decodeExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("decode").GetBoolean()
                          && songs.GetArrayLength() == 1
                          && songs[0].GetProperty("booking").GetInt32() == 0
                          && songs[0].GetProperty("channels")[0].GetProperty("commands")[0].GetProperty("kind").GetString() == "phrase"
                          && songs[0].GetProperty("channels")[0].GetProperty("phrases")[0].GetProperty("commands")[2].GetProperty("value").GetInt32() == 23
                          && ticks.GetArrayLength() == 2
                          && ticks[0].GetArrayLength() == 15
                          && ticks[1].GetArrayLength() == 11
                          && ticks[1][0][0].GetInt32() == 7 && ticks[1][0][1].GetInt32() == 0x3C
                          && ticks[1][1][0].GetInt32() == 0 && ticks[1][1][1].GetInt32() == 0x23;
                Check(ok, $"CLI assets sndh decode: tables, song 0's stream and phrases, and the rendered register writes per tick ({songs[0].GetProperty("channels")[0].GetProperty("commands").GetArrayLength()} commands, {ticks.GetArrayLength()} ticks)");
            }

            string playerPath = Path.Combine(directory, "tracker.sndh");
            string playerRun = RunCli($"assets sndh {fixturePath} --player --title Fixture --write {playerPath}", out int playerExit);
            using (JsonDocument document = JsonDocument.Parse(playerRun))
            {
                JsonElement root = document.RootElement;
                JsonElement playerRoot = root.GetProperty("player");
                bool ok = playerExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("identical").GetBoolean()
                          && root.GetProperty("init").GetInt32() == 8098
                          && root.GetProperty("play").GetInt32() == 508 && root.GetProperty("exit").GetInt32() == 0
                          && playerRoot.GetProperty("relocations").GetInt32() == 2
                          && playerRoot.GetProperty("shimOffset").GetInt32() == 8098
                          && playerRoot.GetProperty("relocationOffsets")[0].GetString() == "0x2"
                          && playerRoot.GetProperty("relocationOffsets")[1].GetString() == "0xC"
                          && playerRoot.GetProperty("subtuneBookings").GetArrayLength() == 9
                          && File.Exists(playerPath)
                          && Sndh.Read(File.ReadAllBytes(playerPath)).Init == 8098;
                Check(ok, "CLI assets sndh --player: init is the shim at 8098, play 508, exit 0, the two relocations, the nine subtune bookings, identical read back");
            }

            // rsc
            var tree = new RscObject[]
            {
                new(Next: -1, Head: 1, Tail: 1, Type: 20, Flags: 0, State: 0, Spec: 0, X: 0, Y: 0, Width: 40, Height: 20),
                new(Next: -1, Head: -1, Tail: -1, Type: RscObject.GString, Flags: 0x0021, State: 0, Spec: 0, X: 0, Y: 0, Width: 40, Height: 13, Text: "Hi"),
            };
            var rsc = new RscFile(
                [new RscTree(0, 0, [.. tree])],
                [new RscString(0, "free")],
                []);
            string rscPath = Path.Combine(directory, "fixture.rsc");
            File.WriteAllBytes(rscPath, rsc.Write());
            string rscRun = RunCli($"assets rsc {rscPath}", out int rscExit);
            using (JsonDocument document = JsonDocument.Parse(rscRun))
            {
                JsonElement root = document.RootElement;
                JsonElement header = root.GetProperty("header");
                bool ok = rscExit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "rsc"
                          && header.GetProperty("nobs").GetInt32() == 2 && header.GetProperty("ntree").GetInt32() == 1
                          && header.GetProperty("nstring").GetInt32() == 1
                          && root.GetProperty("strings")[0].GetProperty("text").GetString() == "free"
                          && root.GetProperty("trees")[0].GetProperty("objects")[1].GetProperty("text").GetString() == "Hi";
                Check(ok, "CLI assets rsc: header fields, strings and object texts");
            }

            // refusals: a missing required option and an unknown kind both exit 1 with the envelope
            string missing = RunCli($"assets screen {rawPath} --width 32", out int missingExit);
            string unknown = RunCli($"assets nope {rawPath}", out int unknownExit);
            using (JsonDocument missingDoc = JsonDocument.Parse(missing))
            using (JsonDocument unknownDoc = JsonDocument.Parse(unknown))
            {
                bool missingOk = missingExit == 1 && !missingDoc.RootElement.GetProperty("ok").GetBoolean()
                                 && missingDoc.RootElement.GetProperty("where").GetString() == "assets"
                                 && missingDoc.RootElement.GetProperty("error").GetString()!.Contains("--height", StringComparison.Ordinal);
                bool unknownOk = unknownExit == 1 && !unknownDoc.RootElement.GetProperty("ok").GetBoolean()
                                 && unknownDoc.RootElement.GetProperty("error").GetString()!.Contains("unknown asset kind", StringComparison.Ordinal);
                Check(missingOk && unknownOk,
                    "CLI assets refuses a missing option and an unknown kind with exit 1 and the error envelope",
                    $"{missingDoc.RootElement.GetProperty("error").GetString()} | {unknownDoc.RootElement.GetProperty("error").GetString()}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // a leftover temp directory is harmless
            }
        }
    }

    // =========================================================================================
    // assets gif (#568): an animated GIF over indexed frames, read back through the tree's reader
    // =========================================================================================

    static void GifWriter()
    {
        Console.WriteLine("assets gif (#568) — LZW GIF89a over indexed frames, read back through the tree's own reader");

        ushort[] words = BuildPaletteWords();
        Palette palette = Palette.FromStWords(words);
        const int width = 8;
        const int height = 3;
        var frames = new List<GifFrame>();
        for (int frame = 0; frame < 3; frame++)
        {
            var indices = new byte[width * height];
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = frame == 0 ? (byte)((i % 15) + 1)
                    : frame == 1 ? (byte)(15 - (i % 15))
                    : (byte)(i == 10 ? 7 : 0);
            }

            frames.Add(new GifFrame(width, height, indices));
        }

        const int Delay = 4;
        var gif = new AnimatedGif(palette, frames, Delay, loop: 0, transparentIndex: 0);
        byte[] bytes = Gif.Write(gif);
        byte[] again = Gif.Write(gif);
        GifReadBack back = Gif.Read(bytes);
        bool paletteEqual = back.Palette.Length == palette.Count;
        for (int i = 0; i < palette.Count && paletteEqual; i++)
        {
            paletteEqual = back.Palette[i] == palette.Colour(i);
        }

        bool framesEqual = back.Frames.Length == frames.Count;
        for (int f = 0; f < frames.Count && framesEqual; f++)
        {
            framesEqual = back.Frames[f].SameAs(frames[f]);
        }

        Check(Encoding.ASCII.GetString(bytes, 0, 6) == "GIF89a" && bytes[^1] == 0x3B
              && bytes.AsSpan().SequenceEqual(again.AsSpan()),
            "the writer writes a GIF89a file, ends it with 0x3B, and two writes are byte-identical (no timestamps, no comments)",
            $"{bytes.Length} bytes, sha256 {AnalysisHash.Sha256Hex(bytes)[..16]}…");

        Check(back.Width == width && back.Height == height && paletteEqual && framesEqual && back.Palette.Length == 16,
            "the reader returns the canvas, the 16-entry colour table (the palette's own 8-bit colours) and every frame's indices",
            $"{back.Width} × {back.Height}, {back.Palette.Length} entries, {back.Frames.Length} frames");

        Check(back.Delays.Length == 3 && back.Delays.All(d => d == Delay) && back.Loop == 0 && back.LoopBlocks == 1
              && back.TransparentIndex == 0 && back.EveryFrameTransparent,
            "per-frame delay 4 cs on every frame, one NETSCAPE2.0 loop block with loop 0, transparent index 0 on every frame",
            $"delays {string.Join('/', back.Delays)}, loop {back.Loop} in {back.LoopBlocks} block, transparent {back.TransparentIndex}");

        var scaled = new AnimatedGif(palette, frames.Take(1), Delay, loop: 0, transparentIndex: 0, scale: 2);
        GifReadBack scaledBack = Gif.Read(Gif.Write(scaled));
        Check(scaledBack.Width == width * 2 && scaledBack.Height == height * 2
              && scaledBack.Frames[0].SameAs(frames[0].Scaled(2)),
            "an integer scale enlarges the canvas and repeats each pixel as a scale × scale block (nearest neighbour)",
            $"{scaledBack.Width} × {scaledBack.Height}, frame equal to the scaled source");

        // the negative proof: one corrupted byte goes red — the signature refused, the colour
        // table unequal, a byte of the first frame's LZW data a different picture or a refusal
        byte[] signature = (byte[])bytes.Clone();
        signature[0] ^= 0x01;
        bool signatureRefused = false;
        try
        {
            Gif.Read(signature);
        }
        catch (ArgumentException)
        {
            signatureRefused = true;
        }

        byte[] table = (byte[])bytes.Clone();
        table[13] ^= 0x01;
        GifReadBack tableBack = Gif.Read(table);
        bool tableChanged = tableBack.Palette[0] != palette.Colour(0);

        byte[] pixels = (byte[])bytes.Clone();
        int descriptor = 61 + 5 + 2 + 11 + 4 + 1; // past the global table and the NETSCAPE loop block: 0x2C
        while (descriptor < pixels.Length && pixels[descriptor] != 0x2C)
        {
            descriptor++;
        }

        pixels[descriptor + 12] ^= 0x01; // the first byte of the first frame's LZW data
        bool pixelsChanged = false;
        try
        {
            GifReadBack pixelsBack = Gif.Read(pixels);
            pixelsChanged = pixelsBack.Frames.Length != frames.Count || !pixelsBack.Frames[0].SameAs(frames[0]);
        }
        catch (ArgumentException)
        {
            pixelsChanged = true;
        }

        Check(signatureRefused && tableChanged && pixelsChanged,
            "one corrupted byte goes red: the signature is refused, a colour-table byte makes the palette unequal, an LZW byte changes the picture",
            $"signature refused {signatureRefused}, palette changed {tableChanged}, picture changed {pixelsChanged}");

        // the CLI verb: a two-frame longword-row file, frames 1,0,1, delay 6, loop 3, scale 2
        string directory = Path.Combine(Path.GetTempPath(), $"the-st-gif-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = new byte[2 * 32 * 3];
            for (int sprite = 0; sprite < 2; sprite++)
            {
                for (int i = 0; i < 32 * 3; i++)
                {
                    source[(sprite * 96) + i] = (byte)((i + sprite) & 0xF);
                }
            }

            string framesPath = Path.Combine(directory, "frames.bin");
            File.WriteAllBytes(framesPath, BuildLongwordRows(source, 32, 3, 2));
            string palettePath = Path.Combine(directory, "palette.bin");
            var paletteBytes = new byte[32];
            for (int i = 0; i < 16; i++)
            {
                paletteBytes[i * 2] = (byte)(words[i] >> 8);
                paletteBytes[i * 2 + 1] = (byte)(words[i] & 0xFF);
            }

            File.WriteAllBytes(palettePath, paletteBytes);
            string gifPath = Path.Combine(directory, "out.gif");
            string run = RunCli(
                $"assets gif {framesPath} --width 32 --height 3 --count 2 --frames 1,0,1 --delay 6 --loop 3 --scale 2 --palette-file {palettePath} --write {gifPath}",
                out int exit);
            using (JsonDocument document = JsonDocument.Parse(run))
            {
                JsonElement root = document.RootElement;
                JsonElement roundTrip = root.GetProperty("roundTrip");
                bool ok = exit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "gif"
                          && root.GetProperty("frames").GetArrayLength() == 3
                          && root.GetProperty("frames")[0].GetInt32() == 1 && root.GetProperty("frames")[1].GetInt32() == 0
                          && root.GetProperty("width").GetInt32() == 64 && root.GetProperty("height").GetInt32() == 6
                          && root.GetProperty("delayCentiseconds").GetInt32() == 6 && root.GetProperty("loop").GetInt32() == 3
                          && root.GetProperty("paletteSource").GetString() == "file"
                          && root.GetProperty("signature").GetString() == "GIF89a"
                          && roundTrip.GetProperty("frames").GetInt32() == 3
                          && roundTrip.GetProperty("delayCentiseconds").GetInt32() == 6
                          && roundTrip.GetProperty("loop").GetInt32() == 3
                          && roundTrip.GetProperty("loopBlocks").GetInt32() == 1
                          && roundTrip.GetProperty("transparentIndex").GetInt32() == 0
                          && roundTrip.GetProperty("paletteEqual").GetBoolean()
                          && roundTrip.GetProperty("framesEqual").GetBoolean()
                          && roundTrip.GetProperty("identical").GetBoolean()
                          && roundTrip.GetProperty("deterministic").GetBoolean()
                          && File.Exists(gifPath)
                          && Gif.Read(File.ReadAllBytes(gifPath)).Frames.Length == 3;
                Check(ok, "CLI assets gif: the play order quoted, the palette read from a file, delay/loop/scale, --write writes the GIF and the read back is the picture",
                    $"frames [1,0,1], 64 × 6, {root.GetProperty("bytes").GetInt32()} bytes");
            }

            string refusal = RunCli($"assets gif {framesPath} --width 32 --height 3 --count 2 --frames 0,2", out int refusalExit);
            using (JsonDocument document = JsonDocument.Parse(refusal))
            {
                Check(refusalExit == 1 && document.RootElement.GetProperty("error").GetString()!.Contains("carries 2 frames", StringComparison.Ordinal),
                    "CLI assets gif refuses a frame index the file does not carry, exit 1 with the envelope",
                    document.RootElement.GetProperty("error").GetString()!);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // a leftover temp directory is harmless
            }
        }
    }

    static string RunCli(string arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), writer);
        return writer.ToString().TrimEnd('\n');
    }

    // =========================================================================================
    // assets map (#518): a tileset and a cell grid rendered to a PNG and to text rows
    // =========================================================================================

    static void TileMap()
    {
        Console.WriteLine("assets map (#518) — a two-tile tileset and a hand-written cell grid to a PNG and text rows");

        string directory = Path.Combine(Path.GetTempPath(), $"the-st-assets-map-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            // Two 16 x 16 x 4 word-interleaved tiles (2 x 128 bytes), behind a 16-byte header, and a
            // 3 x 2 cell grid of 2-byte big-endian cells at offset 16 + 256 = 272.
            const int HeaderBytes = 16;
            const int TileBytes = 128;
            const int MapOffset = HeaderBytes + (2 * TileBytes);
            byte[] tile0 = ScreenIndices(16, 16);
            for (int i = 0; i < tile0.Length; i++)
            {
                tile0[i] = (byte)((tile0[i] & 1) != 0 ? 3 : 0);
            }

            byte[] tile1 = ScreenIndices(16, 16);
            for (int i = 0; i < tile1.Length; i++)
            {
                tile1[i] = (byte)((tile1[i] & 1) != 0 ? 12 : 7);
            }

            int[,] cells = { { 0, 1, 0 }, { 1, 1, 0 } };
            byte[] fixture = new byte[MapOffset + (9 * 2)];
            for (int i = 0; i < HeaderBytes; i++)
            {
                fixture[i] = (byte)(0x40 + i);
            }

            BuildInterleaved(tile0, 16, 16, 4).CopyTo(fixture, HeaderBytes);
            BuildInterleaved(tile1, 16, 16, 4).CopyTo(fixture, HeaderBytes + TileBytes);
            for (int row = 0; row < 2; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    int at = MapOffset + (((row * 3) + column) * 2);
                    fixture[at] = (byte)(cells[row, column] >> 8);
                    fixture[at + 1] = (byte)cells[row, column];
                }
            }

            string fixturePath = Path.Combine(directory, "map.bin");
            File.WriteAllBytes(fixturePath, fixture);
            string paletteOption = string.Join(",", BuildPaletteWords().Select(word => word.ToString("X4", CultureInfo.InvariantCulture)));
            string pngPath = Path.Combine(directory, "map.png");
            string rowsPath = Path.Combine(directory, "map.txt");

            // The composed picture the fixture names, built here from the two tiles.
            byte[][] tiles = [tile0, tile1];
            var expected = new byte[48 * 32];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 48; x++)
                {
                    int tile = cells[y / 16, x / 16];
                    expected[(y * 48) + x] = tiles[tile][((y % 16) * 16) + (x % 16)];
                }
            }

            string run = RunCli(
                $"assets map {fixturePath} --tileset {HeaderBytes} --tile-bytes {TileBytes} --layout word-interleaved " +
                $"--map {MapOffset} --cols 3 --rows 2 --cell 2 --palette {paletteOption} --png {pngPath} " +
                $"--png-roundtrip --rows-out {rowsPath}", out int exit);
            using (JsonDocument document = JsonDocument.Parse(run))
            {
                JsonElement root = document.RootElement;
                bool ok = exit == 0 && root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("asset").GetString() == "map"
                          && root.GetProperty("geometry").GetString() == "48x32x4 word-interleaved"
                          && root.GetProperty("width").GetInt32() == 48 && root.GetProperty("height").GetInt32() == 32
                          && root.GetProperty("tilesetOffset").GetInt32() == HeaderBytes
                          && root.GetProperty("tileBytes").GetInt32() == TileBytes
                          && root.GetProperty("tileWidth").GetInt32() == 16 && root.GetProperty("tileHeight").GetInt32() == 16
                          && root.GetProperty("tileCount").GetInt32() == 2 && root.GetProperty("maxTile").GetInt32() == 1
                          && root.GetProperty("mapOffset").GetInt32() == MapOffset
                          && root.GetProperty("cols").GetInt32() == 3 && root.GetProperty("rows").GetInt32() == 2
                          && root.GetProperty("cell").GetInt32() == 2 && root.GetProperty("indexMask").GetInt32() == 0xFFFF
                          && root.GetProperty("scale").GetInt32() == 1;
                Check(ok,
                    "CLI assets map: the geometry, tile shape and offsets it reads, and the cell grid it composes",
                    $"{run[..Math.Min(run.Length, 200)]}");

                string indicesSha = root.GetProperty("indicesSha256").GetString() ?? string.Empty;
                Check(indicesSha == AnalysisHash.Sha256Hex(expected),
                    "the composed pixels' sha256 equals the expected 3 x 2 grid of the two tiles",
                    $"{indicesSha} against {AnalysisHash.Sha256Hex(expected)}");

                JsonElement png = root.GetProperty("png");
                byte[] pngBytes = File.Exists(pngPath) ? File.ReadAllBytes(pngPath) : [];
                bool pngOk = png.GetProperty("identical").GetBoolean()
                             && png.GetProperty("width").GetInt32() == 48 && png.GetProperty("height").GetInt32() == 32
                             && png.GetProperty("colourType").GetString() == "indexed-8"
                             && png.GetProperty("paletteEntries").GetInt32() == 16
                             && png.GetProperty("signature").GetString() == "PNG"
                             && png.GetProperty("bytes").GetInt32() == pngBytes.Length
                             && png.GetProperty("sha256").GetString() == AnalysisHash.Sha256Hex(pngBytes);
                Check(pngOk, "assets map --png --png-roundtrip writes the PNG and reports its size, sha256 and identical:true",
                    $"{pngBytes.Length} bytes, sha256 {png.GetProperty("sha256").GetString()}");

                bool readBack = false;
                if (pngBytes.Length > 0)
                {
                    PictureAsset back = Png.Read(pngBytes);
                    readBack = back.Image.Geometry.Width == 48 && back.Image.Geometry.Height == 32
                               && back.Image.Geometry.Layout == PlanarLayout.WordInterleaved
                               && back.Image.Indices.AsSpan().SequenceEqual(expected)
                               && back.Image.Palette.StWords().Take(16).SequenceEqual(BuildPaletteWords());
                }

                Check(readBack,
                    "the PNG reads back as the composed picture: its tEXt geometry, its palette and every pixel index",
                    readBack ? "48 x 32, 16 colours, 1 536 indices equal" : "the round trip does not match");

                string rowsText = File.Exists(rowsPath) ? File.ReadAllText(rowsPath) : string.Empty;
                bool rowsOk = rowsText == "0000 0001 0000\n0001 0001 0000\n"
                              && root.GetProperty("text").GetProperty("lines").GetInt32() == 2
                              && root.GetProperty("text").GetProperty("bytes").GetInt32() == Encoding.UTF8.GetByteCount(rowsText)
                              && root.GetProperty("text").GetProperty("sha256").GetString() == AnalysisHash.Sha256Hex(Encoding.UTF8.GetBytes(rowsText));
                Check(rowsOk,
                    "assets map --rows-out writes one text line per cell row, the cells as 4-digit hex",
                    rowsText.Replace("\n", "\\n"));
            }

            // Determinism: a second run's PNG and rows are byte-identical.
            string pngPath2 = Path.Combine(directory, "map2.png");
            string rowsPath2 = Path.Combine(directory, "map2.txt");
            string run2 = RunCli(
                $"assets map {fixturePath} --tileset {HeaderBytes} --tile-bytes {TileBytes} --layout word-interleaved " +
                $"--map {MapOffset} --cols 3 --rows 2 --cell 2 --palette {paletteOption} --png {pngPath2} " +
                $"--png-roundtrip --rows-out {rowsPath2}", out int exit2);
            Check(exit2 == 0 && run2 == run &&
                  File.ReadAllBytes(pngPath).AsSpan().SequenceEqual(File.ReadAllBytes(pngPath2)) &&
                  File.ReadAllText(rowsPath) == File.ReadAllText(rowsPath2),
                "two runs write byte-identical PNGs, rows and payloads (no clock, no host path)",
                $"{run.Length} payload chars");

            // --scale 2: the composed picture doubled, the PNG 96 x 64, the pixels replicated 2 x 2.
            string scaledPng = Path.Combine(directory, "map-scale2.png");
            string scaledRun = RunCli(
                $"assets map {fixturePath} --tileset {HeaderBytes} --tile-bytes {TileBytes} --layout word-interleaved " +
                $"--map {MapOffset} --cols 3 --rows 2 --cell 2 --scale 2 --png {scaledPng} --png-roundtrip", out int scaledExit);
            using (JsonDocument scaledDoc = JsonDocument.Parse(scaledRun))
            {
                JsonElement root = scaledDoc.RootElement;
                PictureAsset? scaledBack = File.Exists(scaledPng) ? Png.Read(File.ReadAllBytes(scaledPng)) : null;
                var expectedScaled = new byte[96 * 64];
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 96; x++)
                    {
                        expectedScaled[(y * 96) + x] = expected[((y / 2) * 48) + (x / 2)];
                    }
                }

                Check(scaledExit == 0 && root.GetProperty("width").GetInt32() == 96 && root.GetProperty("height").GetInt32() == 64
                      && root.GetProperty("scale").GetInt32() == 2
                      && root.GetProperty("png").GetProperty("width").GetInt32() == 96
                      && root.GetProperty("png").GetProperty("height").GetInt32() == 64
                      && root.GetProperty("png").GetProperty("identical").GetBoolean()
                      && scaledBack is not null && scaledBack.Image.Indices.AsSpan().SequenceEqual(expectedScaled),
                    "--scale 2 doubles every pixel: a 96 x 64 PNG whose indices are the composed grid replicated 2 x 2",
                    $"{root.GetProperty("png").GetProperty("bytes").GetInt32()} bytes");
            }

            // --index-mask: the tile index is the cell's low bits; the high bits are the map's own flags.
            byte[] flagged = new byte[HeaderBytes + (2 * TileBytes) + 4];
            Array.Copy(fixture, flagged, HeaderBytes + (2 * TileBytes));
            flagged[^4] = 0x80; flagged[^3] = 0x01;   // cell value $8001 -> tile 1 under mask $0001
            flagged[^2] = 0x80; flagged[^1] = 0x00;   // cell value $8000 -> tile 0
            string flaggedPath = Path.Combine(directory, "flagged.bin");
            File.WriteAllBytes(flaggedPath, flagged);
            string flaggedRows = Path.Combine(directory, "flagged.txt");
            string flaggedPng = Path.Combine(directory, "flagged.png");
            string flaggedRun = RunCli(
                $"assets map {flaggedPath} --tileset {HeaderBytes} --tile-bytes {TileBytes} --layout word-interleaved " +
                $"--map {HeaderBytes + (2 * TileBytes)} --cols 2 --rows 1 --cell 2 --index-mask 1 --png {flaggedPng} --rows-out {flaggedRows}",
                out int flaggedExit);
            using (JsonDocument flaggedDoc = JsonDocument.Parse(flaggedRun))
            {
                JsonElement root = flaggedDoc.RootElement;
                string text = File.Exists(flaggedRows) ? File.ReadAllText(flaggedRows) : string.Empty;
                var expectedFlagged = new byte[32 * 16];
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        int tile = x < 16 ? 1 : 0;
                        expectedFlagged[(y * 32) + x] = tiles[tile][(y * 16) + (x % 16)];
                    }
                }

                PictureAsset? back = File.Exists(flaggedPng) ? Png.Read(File.ReadAllBytes(flaggedPng)) : null;
                Check(flaggedExit == 0 && root.GetProperty("indexMask").GetInt32() == 1
                      && text == "0001 0000\n"
                      && back is not null && back.Image.Indices.AsSpan().SequenceEqual(expectedFlagged),
                    "--index-mask 1 reads tile 1 from $8001 and tile 0 from $8000: the low bit is the index, the high bit the flags",
                    text.Replace("\n", "\\n"));
            }

            // The refusals: a cell naming a tile the tileset does not hold, a missing --tileset, a bad cell width.
            byte[] badCell = (byte[])fixture.Clone();
            badCell[MapOffset] = 0x00; badCell[MapOffset + 1] = 0x05;   // tile 5 of a 2-tile tileset
            string badCellPath = Path.Combine(directory, "bad-cell.bin");
            File.WriteAllBytes(badCellPath, badCell);
            string badCellRun = RunCli(
                $"assets map {badCellPath} --tileset {HeaderBytes} --tile-bytes {TileBytes} --layout word-interleaved " +
                $"--map {MapOffset} --cols 3 --rows 2 --cell 2", out int badCellExit);
            using (JsonDocument badDoc = JsonDocument.Parse(badCellRun))
            {
                JsonElement root = badDoc.RootElement;
                Check(badCellExit == 1 && !root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("error").GetString()!.Contains("cell (0,0) names tile 5", StringComparison.Ordinal),
                    "a cell naming a tile outside the tileset is refused by cell and index",
                    root.GetProperty("error").GetString() ?? string.Empty);
            }

            string noTileset = RunCli($"assets map {fixturePath} --map {MapOffset} --cols 3 --rows 2", out int noTilesetExit);
            string badCellWidth = RunCli(
                $"assets map {fixturePath} --tileset {HeaderBytes} --map {MapOffset} --cols 3 --rows 2 --cell 5", out int badCellWidthExit);
            string unknownKind = RunCli($"assets nope {fixturePath}", out int unknownKindExit);
            using (JsonDocument noTilesetDoc = JsonDocument.Parse(noTileset))
            using (JsonDocument badCellWidthDoc = JsonDocument.Parse(badCellWidth))
            using (JsonDocument unknownKindDoc = JsonDocument.Parse(unknownKind))
            {
                Check(noTilesetExit == 1 && noTilesetDoc.RootElement.GetProperty("error").GetString()!.Contains("needs --tileset", StringComparison.Ordinal)
                      && badCellWidthExit == 1 && badCellWidthDoc.RootElement.GetProperty("error").GetString()!.Contains("--cell 5", StringComparison.Ordinal)
                      && unknownKindExit == 1 && unknownKindDoc.RootElement.GetProperty("error").GetString()!.Contains("screen, sprite, tile, sndh, rsc, map or gif", StringComparison.Ordinal),
                    "assets map refuses a missing --tileset, a cell width past 4 bytes, and the unknown-kind message names map",
                    $"{noTilesetDoc.RootElement.GetProperty("error").GetString()} | {badCellWidthDoc.RootElement.GetProperty("error").GetString()} | {unknownKindDoc.RootElement.GetProperty("error").GetString()}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // a leftover temp directory is harmless
            }
        }
    }

    // =========================================================================================
    // The bare machine for the screen-and-palette fixture: reset vectors, a literal program
    // (video base registers, the $44E var, sixteen palette latches, STOP) over a seeded screen.
    // =========================================================================================

    sealed class BareMachine
    {
        readonly List<ushort> _code = [];
        bool _started;

        public BareMachine(byte[] screenIndices, ushort[] paletteWords)
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007F000);
            Put32(rom, 4, 0x00000100);
            Machine.LoadRom(rom);

            BuildInterleaved(screenIndices, 320, 200, 4).CopyTo(Machine.Ram.MachineBytes[(int)ScreenBase..]);

            // $44E (_v_bas_ad) = the screen base, as a long
            _code.Add(0x23FC);
            _code.Add((ushort)((ScreenBase >> 16) & 0xFFFF));
            _code.Add((ushort)(ScreenBase & 0xFFFF));
            _code.Add(0x0000);
            _code.Add(0x044E);

            // the video base registers ($FF8201 high, $FF8203 mid, $FF820D low)
            MoveB((byte)((ScreenBase >> 16) & 0xFF), 0xFF8201);
            MoveB((byte)((ScreenBase >> 8) & 0xFF), 0xFF8203);
            MoveB((byte)(ScreenBase & 0xFF), 0xFF820D);

            for (int i = 0; i < 16; i++)
            {
                _code.Add(0x33FC);
                _code.Add(paletteWords[i]);
                _code.Add((ushort)((0xFF8240 + (i * 2)) >> 16));
                _code.Add((ushort)(0xFF8240 + (i * 2)));
            }

            _code.Add(0x4E72);
            _code.Add(0x2700);
        }

        public MachineModel Machine { get; }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        public void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            if (!_started)
            {
                _started = true;
                Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }

    static void Put32(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }
}
