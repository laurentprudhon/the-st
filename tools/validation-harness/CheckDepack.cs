// ============================================================================================
// check-depack — #479: the Medway Boys / Zippy packer decoder and analysis-cli depack.
//
// Literal fixtures only (no committed game file): a hand-built packed GEMDOS PRG whose stream
// covers every token — literal runs short (0 0) and long (1 3), the 2-byte copy (0 1), the 3-byte
// copy (1 0), the 4-byte copy (1 1), the long copy (1 2), with overlapping copies and the refill
// sentinel crossed eight words deep — and eight named refusals (input not a PRG, TEXT too short,
// outlen below a header, the stream running past TEXT, a copy beyond the written output, a literal
// past outlen, a decoded magic that is not 601A, decoded sizes that do not fit the output).
//   1. the decoder: the output bytes and sha256, the header, the dead second seed word
//   2. analysis-cli depack: the envelope, --out writes the PRG and stdout keeps the one object
//   3. the refusals: the named InvalidDataException and the CLI's ok:false envelope, exit 1
// ============================================================================================

using System.Security.Cryptography;
using System.Text.Json;
using TheST.Emulator.Analysis;

namespace TheST.Harness;

internal static class DepackChecks
{
    static int _failures;

    // The literal fixture: a 52-byte GEMDOS PRG (28-byte header: 601A, tlen 20, dlen/blen/slen 0,
    // flags 0, absflag 0; 20 bytes of 4E 75 60 0C text; the 4-byte empty relocation stream 00000000)
    // packed by the Medway packer's six tokens: literal long 9 bytes, literal short 3 bytes, copy 2
    // (offset 4), copy 3 (offset 4), copy 4 (offset 4), long copy 3 (offset 4), copy 4 (offset 24),
    // long copy 18 (offset 1), literal short 6 bytes. 259 stream bits: seed 0 (31 bits, sentinel
    // 0x80000000) + 8 refill words; 11 32-bit words consumed (outlen, dead seed, seed 0, 8 refills).
    const string TinyPackedHex =
        "601a0000003c0000000000000000000000000000000000000000ffff4e7160004e754e7160004e754e714e75" +
        "0000000065800000028a400443182900203202900904e55c0c83072ae063000080000007deadbeef00000034" +
        "00000000";

    const string TinyExpectedHex =
        "601a00000014000000000000000000000000000000000000000000004e75600c4e75600c4e75600c4e75600c" +
        "4e75600c00000000";

    const string TinyExpectedSha = "3483f0032628cf3833ad4f2051553371be00ecba4b38fee4d1dde6c135bd4bbe";
    const int TinyOutLen = 52;
    const int TinyWords = 11;

    // The refusals, each literal bytes built with the same header helpers.
    const string NotPrgHex =          // 44 zero bytes: no 601A magic
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000";
    const string TextTooLongHex =     // 601A, tlen 1000 in a 44-byte file
        "601a000003e80000000000000000000000000000000000000000000000000000000000000000000000000000";
    const string OutLenTooSmallHex =  // tlen 16, outlen 20 at text_end - 4
        "601a000000100000000000000000000000000000000000000000ffff0000000000000000000000000000001400000000";
    const string StreamPastTextHex =  // tlen 20, outlen 52, zero seeds: the bit stream runs out of TEXT
        "601a000000140000000000000000000000000000000000000000ffff000000000000000000000000000000000000003400000000";
    const string CopyBeyondHex =      // first token is a 2-byte copy with offset 1: source above the output
        "601a000000100000000000000000000000000000000000000000ffff60004e7580000202deadbeef0000003400000000";
    const string LiteralPassHex =     // first token is a long literal of 264 bytes with outlen 32
        "601a000000100000000000000000000000000000000000000000ffff60004e75800007ffdeadbeef0000002000000000";
    const string BadDecodedMagicHex = // the tiny fixture with the last literal byte 60 -> 61 (magic 611A)
        "601a000000300000000000000000000000000000000000000000ffff60004e750000000865800000028a400443182900203202900904e55c0c83072ae063000080000007deadbeef0000003400000000";
    const string BadDecodedSizesHex = // the tiny fixture with the decoded header's tlen 20 -> 100
        "601a000000300000000000000000000000000000000000000000ffff60004e750000000065800000026a400443182900203202900904e55c0c83072ae063000080000007deadbeef0000003400000000";

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-depack — #479: the Medway packer decoder and analysis-cli depack");
        Console.WriteLine();

        DecoderSection();
        Console.WriteLine();
        CliSection();
        Console.WriteLine();
        RefusalSection();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "check-depack PASS"
            : $"check-depack FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. the decoder
    // =========================================================================================

    static void DecoderSection()
    {
        Console.WriteLine("1. decoder — a literal packed PRG covering every token decodes to the expected PRG");

        byte[] packed = Hex(TinyPackedHex);
        byte[] expected = Hex(TinyExpectedHex);
        MedwayDepackResult result = MedwayPack.Depack(packed);

        Check(result.OutLen == TinyOutLen && result.Prg.Length == TinyOutLen && result.Words == TinyWords,
            $"the output is the declared {TinyOutLen} bytes and the stream consumed {TinyWords} 32-bit words (8 refills crossed)",
            $"outlen {result.OutLen}, {result.Prg.Length} bytes, {result.Words} words");

        Check(result.Prg.AsSpan().SequenceEqual(expected),
            "the decoded bytes equal the expected PRG byte for byte",
            $"sha256 {Convert.ToHexString(SHA256.HashData(result.Prg)).ToLowerInvariant()}");

        string actualSha = Convert.ToHexString(SHA256.HashData(result.Prg)).ToLowerInvariant();
        Check(actualSha == TinyExpectedSha,
            $"the decoded PRG's sha256 is the literal {TinyExpectedSha}",
            actualSha);

        Check(result.Header.Magic == 0x601A && result.Header.Tsize == 20 && result.Header.Dsize == 0 &&
              result.Header.Bsize == 0 && result.Header.Ssize == 0 && result.Header.Flags == 0 &&
              result.Header.AbsFlag == 0,
            "the decoded header reads magic 601A, tlen 20, dlen 0, blen 0, slen 0, flags 0, absflag 0",
            $"magic {result.Header.Magic:X4}, tlen {result.Header.Tsize}, absflag {result.Header.AbsFlag}");

        PrgFile parsed = PrgFile.Parse(result.Prg);
        Check(parsed.Verdict == PrgVerdict.Prg && parsed.Errors.IsEmpty && parsed.Fixups.IsEmpty &&
              parsed.Header is { Tsize: 20, Dsize: 0, Bsize: 0, AbsFlag: 0 },
            "the decoded output parses as a standard GEMDOS PRG (verdict prg, no errors, no fixups)");

        // Trap 8: the second seed word's XOR accumulator is dead, but the word sits at text_end - 8.
        byte[] other = (byte[])packed.Clone();
        int textEnd = PrgFile.HeaderLength + (int)ReadBE32(packed, 2);
        other[textEnd - 8] = 0x12;
        other[textEnd - 7] = 0x34;
        other[textEnd - 6] = 0x56;
        other[textEnd - 5] = 0x78;
        MedwayDepackResult second = MedwayPack.Depack(other);
        Check(second.Prg.AsSpan().SequenceEqual(expected) && second.Words == TinyWords,
            "a different value at text_end - 8 (the dead second seed) decodes to the same output and word count");
    }

    // =========================================================================================
    // 2. analysis-cli depack
    // =========================================================================================

    static void CliSection()
    {
        Console.WriteLine("2. analysis-cli depack — the one JSON object, --out writes the PRG and stdout keeps the object");

        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-depack-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string packedPath = Path.Combine(directory, "packed.prg");
            byte[] packed = Hex(TinyPackedHex);
            byte[] expected = Hex(TinyExpectedHex);
            File.WriteAllBytes(packedPath, packed);

            int exit;
            string output = RunCli(out exit, "depack", packedPath);
            using (JsonDocument document = JsonDocument.Parse(output))
            {
                JsonElement root = document.RootElement;
                Check(exit == 0 && root.GetProperty("ok").GetBoolean() &&
                      root.GetProperty("verb").GetString() == "depack" &&
                      root.GetProperty("outlen").GetInt32() == TinyOutLen &&
                      root.GetProperty("sha256").GetString() == TinyExpectedSha &&
                      root.GetProperty("words").GetInt32() == TinyWords,
                    "depack answers ok:true, verb depack, outlen 52, the literal sha256 and words 11",
                    output[..Math.Min(160, output.Length)]);
                JsonElement header = root.GetProperty("header");
                Check(header.GetProperty("magic").GetString() == "601A" &&
                      header.GetProperty("tlen").GetInt32() == 20 &&
                      header.GetProperty("dlen").GetInt32() == 0 &&
                      header.GetProperty("blen").GetInt32() == 0 &&
                      header.GetProperty("slen").GetInt32() == 0 &&
                      header.GetProperty("absflag").GetInt32() == 0,
                    "the envelope's header carries magic 601A, tlen 20, dlen 0, blen 0, slen 0, absflag 0");
                Check(!output.Contains(packedPath, StringComparison.Ordinal) &&
                      !output.Contains(directory, StringComparison.Ordinal),
                    "the payload names no absolute host path");
            }

            int secondExit;
            string second = RunCli(out secondExit, "depack", packedPath);
            Check(secondExit == 0 && second == output,
                "a second depack run's envelope is byte-identical");

            string outPath = Path.Combine(directory, "out.prg");
            int outExit;
            string outOutput = RunCli(out outExit, "depack", packedPath, "--out", outPath);
            bool stdoutIsObject = false;
            bool hasOutLen = false;
            using (JsonDocument document = JsonDocument.Parse(outOutput))
            {
                JsonElement root = document.RootElement;
                stdoutIsObject = root.GetProperty("ok").GetBoolean() &&
                                 root.GetProperty("verb").GetString() == "depack";
                hasOutLen = root.TryGetProperty("outlen", out JsonElement value) && value.GetInt32() == TinyOutLen;
            }

            Check(outExit == 0 && stdoutIsObject && hasOutLen && !outOutput.Contains("outBytes", StringComparison.Ordinal),
                "--out is depack's own flag: stdout still carries the one depack object (not the generic outBytes reply)",
                outOutput[..Math.Min(160, outOutput.Length)]);
            Check(File.Exists(outPath) && File.ReadAllBytes(outPath).AsSpan().SequenceEqual(expected),
                "--out wrote the decoded PRG byte-identical to the expected output",
                File.Exists(outPath) ? $"{new FileInfo(outPath).Length} bytes" : "no file");
        }
        finally
        {
            TryDelete(directory);
        }
    }

    // =========================================================================================
    // 3. the refusals
    // =========================================================================================

    static void RefusalSection()
    {
        Console.WriteLine("3. refusals — named errors through the decoder and the CLI's ok:false envelope (exit 1)");

        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-depack-refuse-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            // The short input is a direct decoder call only: the CLI's envelope is graded by the fixtures.
            Check(Refuses(Hex("601a0000"), "shorter than the 28-byte GEMDOS PRG header"),
                "a 4-byte file is refused: shorter than the 28-byte GEMDOS PRG header");

            var fixtures = new (string Name, string HexValue, string Fragment)[]
            {
                ("not a PRG", NotPrgHex, "not a GEMDOS PRG: magic is $0000, expected $601A"),
                ("TEXT length does not fit", TextTooLongHex, "TEXT length 1000 does not fit the 44-byte file"),
                ("outlen below a header", OutLenTooSmallHex, "output length 20 is smaller than the 28-byte GEMDOS PRG header"),
                ("stream past TEXT", StreamPastTextHex, "runs past the start of TEXT"),
                ("copy beyond the output", CopyBeyondHex, "reaches beyond the written output"),
                ("literal past outlen", LiteralPassHex, "a literal run of 264 bytes would pass the output length 32"),
                ("decoded magic not 601A", BadDecodedMagicHex, "decoded output is not a GEMDOS PRG: magic is $611A"),
                ("decoded sizes too big", BadDecodedSizesHex, "decoded header sizes need 132 bytes, more than the 52-byte output"),
            };

            foreach ((string name, string hexValue, string fragment) in fixtures)
            {
                byte[] bytes = Hex(hexValue);
                bool decoderRefused = Refuses(bytes, fragment);
                string fixturePath = Path.Combine(directory, name.Replace(' ', '-') + ".prg");
                File.WriteAllBytes(fixturePath, bytes);
                string outPath = Path.Combine(directory, name.Replace(' ', '-') + "-out.prg");
                int exit;
                string output = RunCli(out exit, "depack", fixturePath, "--out", outPath);
                bool envelope = false;
                using (JsonDocument document = JsonDocument.Parse(output))
                {
                    JsonElement root = document.RootElement;
                    envelope = exit == 1 && !root.GetProperty("ok").GetBoolean() &&
                               root.GetProperty("where").GetString() == "depack" &&
                               root.GetProperty("error").GetString()!.Contains(fragment, StringComparison.Ordinal);
                }

                Check(decoderRefused && envelope && !File.Exists(outPath),
                    $"{name}: the decoder throws InvalidDataException and the CLI answers ok:false (exit 1) with the reason, writing nothing",
                    output[..Math.Min(150, output.Length)]);
            }

            string packedPath = Path.Combine(directory, "tiny.prg");
            File.WriteAllBytes(packedPath, Hex(TinyPackedHex));
            int unknownExit;
            string unknownOut = RunCli(out unknownExit, "depack", packedPath, "--nope");
            using (JsonDocument document = JsonDocument.Parse(unknownOut))
            {
                JsonElement root = document.RootElement;
                Check(unknownExit == 1 && !root.GetProperty("ok").GetBoolean() &&
                      root.GetProperty("error").GetString()!.Contains("unknown depack option '--nope'", StringComparison.Ordinal),
                    "an unknown depack option is an ok:false envelope naming it (exit 1)",
                    unknownOut[..Math.Min(150, unknownOut.Length)]);
            }
        }
        finally
        {
            TryDelete(directory);
        }
    }

    // =========================================================================================
    // Helpers
    // =========================================================================================

    static byte[] Hex(string text) => Convert.FromHexString(text);

    static uint ReadBE32(byte[] bytes, int offset) =>
        ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
        ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

    static bool Refuses(byte[] bytes, string expectedFragment)
    {
        try
        {
            MedwayPack.Depack(bytes);
            return false;
        }
        catch (InvalidDataException exception)
        {
            return exception.Message.Contains(expectedFragment, StringComparison.Ordinal);
        }
    }

    static string RunCli(out int exitCode, params string[] args)
    {
        using var writer = new StringWriter();
        exitCode = Cli.Run(args, writer);
        return writer.ToString().TrimEnd('\r', '\n');
    }

    static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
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
}
