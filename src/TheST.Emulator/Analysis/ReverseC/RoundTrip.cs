using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>The first mismatch, as the agent reads it: segment, address, source line, expected and actual words.</summary>
public sealed record MismatchInfo(
    string Segment,
    uint? Address,
    uint FileOffset,
    int Line,
    string Function,
    string Statement,
    string Expected,
    string Actual);

/// <summary>One segment's verdict: header, text, data or relocations.</summary>
public sealed record SegmentVerdict(string Segment, bool Equal, int OriginalLength, int RebuiltLength, int FirstDifference);

/// <summary>One function's verdict: its address range compared byte for byte.</summary>
public sealed record FunctionVerdict(string Name, uint Entry, int Statements, bool Equal, uint? FirstMismatch);

/// <summary>
/// The round-trip gate's value: harness and CLI both read it. Compares the rebuilt TEXT, DATA, the
/// relocation stream and the header fields with the original bytes the manifest carries; reports
/// function by function and stops at the first mismatch with its address, source line and the
/// expected and actual words.
/// </summary>
public sealed class RoundTripReport
{
    public bool Equal { get; init; }
    public ReverseCException? CompileError { get; init; }
    public CompileResult? Compiled { get; init; }
    public ImmutableArray<SegmentVerdict> Segments { get; init; } = ImmutableArray<SegmentVerdict>.Empty;
    public ImmutableArray<FunctionVerdict> Functions { get; init; } = ImmutableArray<FunctionVerdict>.Empty;
    public MismatchInfo? First { get; init; }

    public void Write(JsonOut json, bool includeFunctions = true)
    {
        json.Prop("equal", Equal);
        if (CompileError is not null)
        {
            json.BeginObject("compileError");
            json.Prop("file", CompileError.File).Prop("line", CompileError.Line).Prop("error", CompileError.Message);
            json.EndObject();
        }

        json.BeginArray("segments");
        foreach (SegmentVerdict segment in Segments)
        {
            json.BeginObject();
            json.Prop("segment", segment.Segment).Prop("equal", segment.Equal)
                .Prop("originalBytes", segment.OriginalLength).Prop("rebuiltBytes", segment.RebuiltLength)
                .Prop("firstDifference", segment.FirstDifference);
            json.EndObject();
        }

        json.EndArray();

        if (includeFunctions)
        {
            json.BeginArray("functions");
            foreach (FunctionVerdict function in Functions)
            {
                json.BeginObject();
                json.Prop("name", function.Name).Prop("entry", Hex(function.Entry))
                    .Prop("statements", function.Statements).Prop("equal", function.Equal);
                if (function.FirstMismatch is { } mismatch)
                {
                    json.Prop("firstMismatch", Hex(mismatch));
                }
                else
                {
                    json.PropNull("firstMismatch");
                }

                json.EndObject();
            }

            json.EndArray();
        }

        if (First is { } first)
        {
            json.BeginObject("firstMismatch");
            json.Prop("segment", first.Segment);
            if (first.Address is { } address)
            {
                json.Prop("address", Hex(address));
            }
            else
            {
                json.PropNull("address");
            }

            json.Prop("fileOffset", first.FileOffset);
            if (first.Line > 0)
            {
                json.Prop("line", first.Line);
            }
            else
            {
                json.PropNull("line");
            }

            json.Prop("function", first.Function).Prop("statement", first.Statement)
                .Prop("expected", first.Expected).Prop("actual", first.Actual);
            json.EndObject();
        }
        else
        {
            json.PropNull("firstMismatch");
        }
    }

    static string Hex(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
}

/// <summary>The round-trip gate: <c>compile(decompile(bytes)) == bytes</c>, per segment and per function.</summary>
public static class RoundTrip
{
    public static RoundTripReport Verify(DecompiledProject decompiled, byte[]? prgBytes = null, uint loadBase = 0)
    {
        ProjectDocument project = new(decompiled.Manifest, decompiled.Declarations, decompiled.Statements, decompiled.Census);
        return Verify(project);
    }

    public static RoundTripReport Verify(byte[] prgBytes, uint loadBase, bool emitSugars = true)
    {
        DecompiledProject decompiled = Decompiler.Decompile(prgBytes, loadBase, emitSugars);
        return Verify(decompiled, prgBytes, loadBase);
    }

    public static RoundTripReport Verify(ProjectDocument project)
    {
        Manifest manifest = project.Manifest;
        CompileResult compiled = Compiler.Compile(project);
        if (!compiled.Ok)
        {
            return new RoundTripReport
            {
                Equal = false,
                CompileError = compiled.Error,
                Compiled = compiled
            };
        }

        byte[] originalImage = Concat(manifest.OriginalText, manifest.OriginalData);
        byte[] rebuiltImage = Concat(compiled.Text, compiled.Data);

        var segments = ImmutableArray.CreateBuilder<SegmentVerdict>();
        if (manifest.IsRom)
        {
            // A ROM has no PRG header, DATA, symbols or relocation stream: the whole image is the one
            // segment the gate compares (its first 28 bytes are the image's own start-up code).
            segments.Add(Segment("image", manifest.OriginalText, Concat(compiled.Text, compiled.Data)));
        }
        else
        {
            segments.Add(Segment("header", manifest.HeaderBytes, compiled.Header));
            segments.Add(Segment("text", manifest.OriginalText, compiled.Text));
            segments.Add(Segment("data", manifest.OriginalData, compiled.Data));
            segments.Add(Segment("relocations", manifest.OriginalRelocations, compiled.RelocationStream));
        }

        // ---- per function: the byte range its statements occupy, compared byte for byte --------
        var functions = ImmutableArray.CreateBuilder<FunctionVerdict>();
        uint execStart = manifest.ImageStart;
        foreach (IGrouping<(string Name, uint Entry), StatementLayout> group in
                 compiled.Statements.GroupBy(statement => (statement.Function, statement.FunctionEntry)))
        {
            uint start = group.Min(statement => statement.Address);
            uint end = group.Max(statement => unchecked(statement.Address + (uint)(statement.Words.Length * 2)));
            uint? mismatch = null;
            int from = (int)(start - execStart);
            int to = Math.Min(originalImage.Length, (int)(end - execStart));
            for (int i = from; i < to && i < rebuiltImage.Length; i++)
            {
                if (originalImage[i] != rebuiltImage[i])
                {
                    mismatch = unchecked(execStart + (uint)i);
                    break;
                }
            }

            functions.Add(new FunctionVerdict(group.Key.Name, group.Key.Entry, group.Count(), mismatch is null, mismatch));
        }

        // ---- the first mismatch, statement by statement ------------------------------------------
        MismatchInfo? first = null;
        if (manifest.IsRom)
        {
            SegmentVerdict imageVerdict = segments[0];
            if (!imageVerdict.Equal)
            {
                first = CodeMismatch("image", manifest, compiled, originalImage, rebuiltImage, execStart,
                    imageVerdict.FirstDifference);
            }
        }
        else
        {
            SegmentVerdict headerVerdict = segments[0];
            SegmentVerdict textVerdict = segments[1];
            SegmentVerdict dataVerdict = segments[2];
            SegmentVerdict relocationVerdict = segments[3];

            if (!headerVerdict.Equal)
            {
                int at = headerVerdict.FirstDifference;
                first = new MismatchInfo("header", null, (uint)at, 0, string.Empty, string.Empty,
                    WordAt(manifest.HeaderBytes, at), WordAt(compiled.Header, at));
            }
            else if (!textVerdict.Equal)
            {
                int at = textVerdict.FirstDifference;
                first = CodeMismatch("text", manifest, compiled, originalImage, rebuiltImage, execStart, at);
            }
            else if (!dataVerdict.Equal)
            {
                int at = dataVerdict.FirstDifference;
                first = CodeMismatch("data", manifest, compiled, originalImage, rebuiltImage, execStart,
                    manifest.Tsize + at);
            }
            else if (!relocationVerdict.Equal)
            {
                first = RelocationMismatch(manifest, compiled);
            }
        }

        bool equal = segments.All(segment => segment.Equal);

        return new RoundTripReport
        {
            Equal = equal,
            Compiled = compiled,
            Segments = segments.ToImmutable(),
            Functions = functions.ToImmutable(),
            First = first
        };
    }

    static SegmentVerdict Segment(string name, byte[] original, byte[] rebuilt)
    {
        int first = FirstDifference(original, rebuilt);
        return new SegmentVerdict(name, first < 0 && original.Length == rebuilt.Length, original.Length, rebuilt.Length, first);
    }

    static int FirstDifference(byte[] original, byte[] rebuilt)
    {
        int count = Math.Min(original.Length, rebuilt.Length);
        for (int i = 0; i < count; i++)
        {
            if (original[i] != rebuilt[i])
            {
                return i;
            }
        }

        return original.Length == rebuilt.Length ? -1 : count;
    }

    static MismatchInfo CodeMismatch(string segment, Manifest manifest, CompileResult compiled, byte[] originalImage,
        byte[] rebuiltImage, uint execStart, int imageOffset)
    {
        uint address = unchecked(execStart + (uint)imageOffset);
        StatementLayout? statement = compiled.Statements.FirstOrDefault(item =>
            item.Address <= address && address < unchecked(item.Address + (uint)(item.Words.Length * 2)));
        if (statement is not null)
        {
            int from = (int)(statement.Address - execStart);
            int length = statement.Words.Length * 2;
            var expected = new StringBuilder();
            for (int i = 0; i < length; i += 2)
            {
                if (i > 0)
                {
                    expected.Append(' ');
                }

                expected.Append(from + i + 1 < originalImage.Length
                    ? ((originalImage[from + i] << 8) | originalImage[from + i + 1]).ToString("X4", CultureInfo.InvariantCulture)
                    : "????");
            }

            var actual = new StringBuilder();
            for (int i = 0; i < statement.Words.Length; i++)
            {
                if (i > 0)
                {
                    actual.Append(' ');
                }

                actual.Append(statement.Words[i].ToString("X4", CultureInfo.InvariantCulture));
            }

            return new MismatchInfo(segment, statement.Address, unchecked(statement.Address - manifest.LoadBase),
                statement.Line, statement.Function, statement.Text, expected.ToString(), actual.ToString());
        }

        DataRegion? region = compiled.DataRegions.FirstOrDefault(item =>
            item.Address <= address && address < unchecked(item.Address + (uint)item.Length));
        int wordOffset = Math.Max(0, imageOffset & ~1);
        string expectedWord = WordAt(originalImage, wordOffset);
        string actualWord = WordAt(rebuiltImage, wordOffset);
        return new MismatchInfo(segment, address, unchecked(address - manifest.LoadBase), region?.Line ?? 0,
            string.Empty, region?.Name ?? $"0x{address:X8}", expectedWord, actualWord);
    }

    static string WordAt(byte[] bytes, int offset)
    {
        if (offset < 0 || offset + 1 >= bytes.Length)
        {
            return "????";
        }

        return ((bytes[offset] << 8) | bytes[offset + 1]).ToString("X4", CultureInfo.InvariantCulture);
    }

    static MismatchInfo RelocationMismatch(Manifest manifest, CompileResult compiled)
    {
        int count = Math.Max(manifest.Relocations.Length, compiled.Fixups.Length);
        for (int i = 0; i < count; i++)
        {
            string expected = i < manifest.Relocations.Length ? $"0x{manifest.Relocations[i]:X8}" : "(none)";
            string actual = i < compiled.Fixups.Length ? $"0x{compiled.Fixups[i]:X8}" : "(none)";
            if (expected != actual)
            {
                uint fileOffset = i < manifest.Relocations.Length ? manifest.Relocations[i]
                    : compiled.Fixups[i];
                return new MismatchInfo("relocations", null, fileOffset, 0, string.Empty,
                    $"relocation #{i}", expected, actual);
            }
        }

        int at = FirstDifference(manifest.OriginalRelocations, compiled.RelocationStream);
        return new MismatchInfo("relocations", null, (uint)Math.Max(0, at), 0, string.Empty, "relocation stream",
            at >= 0 && at < manifest.OriginalRelocations.Length ? manifest.OriginalRelocations[at].ToString("X2")
                : string.Empty,
            at >= 0 && at < compiled.RelocationStream.Length ? compiled.RelocationStream[at].ToString("X2")
                : string.Empty);
    }

    static byte[] Concat(byte[] first, byte[] second)
    {
        byte[] result = new byte[first.Length + second.Length];
        Array.Copy(first, 0, result, 0, first.Length);
        Array.Copy(second, 0, result, first.Length, second.Length);
        return result;
    }
}
