// ============================================================================================
// check-emutos-reversible — #447 S9: EmuTOS decompiled, named from its own symbols, verified
// byte-identical. The real 256 KB UK image (`design/analysis-toolchain.md` §5.5, §9).
//
// Heavy witness (the row is in scripts/validate.sh): it loads the ROM, seeds the CFG from the
// symbol table, decompiles plain and symbol-named, compiles both back through the gate, compares
// the rebuilt 262 144-byte image's SHA-256 with the image's, checks the init directory shape and
// that a tampered statement is reported at its address. The census and the unknown-byte list are
// printed inside the stated budget.
// ============================================================================================

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.ReverseC;

namespace TheST.Harness;

internal static class EmutosReversibleChecks
{
    static int _failures;
    static readonly TimeSpan Budget = TimeSpan.FromSeconds(120);

    internal static int Run(string[] args)
    {
        _failures = 0;
        string imagePath = args.Length > 0 ? args[0] : "roms/emutos-1.4/etos256uk.img";
        string symPath = args.Length > 1 ? args[1] : "roms/emutos-1.4/etos256uk.sym";
        string srcPath = args.Length > 2 ? args[2] : "roms/emutos-1.4/etos256uk.src";
        if (!File.Exists(imagePath) || !File.Exists(symPath) || !File.Exists(srcPath))
        {
            Console.Error.WriteLine("check-emutos-reversible: needs roms/emutos-1.4/etos256uk.img, .sym and .src (a fresh worktree must copy roms/)");
            return 1;
        }

        Stopwatch watch = Stopwatch.StartNew();
        byte[] rom = File.ReadAllBytes(imagePath);
        string romSha = Convert.ToHexString(SHA256.HashData(rom)).ToLowerInvariant();
        Console.WriteLine("check-emutos-reversible — #447 S9: EmuTOS decompiled, named from its own symbols, verified byte-identical");
        Console.WriteLine($"subject: etos256uk.img {rom.Length} bytes, sha256 {romSha}");

        string directory = Path.Combine(Path.GetTempPath(), "emutos-reversible-447-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            Coverage(imagePath, symPath);
            string symbolProject = Project(directory, imagePath, symPath, srcPath, rom, romSha);
            Init(directory, imagePath, symPath, srcPath);
            Tamper(directory, symbolProject);
            Shipping(directory, imagePath, symPath, srcPath, romSha);
            Console.WriteLine();
            Console.WriteLine($"census/timing: {watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s of the stated {Budget.TotalSeconds:0} s budget");
            Check(watch.Elapsed <= Budget, $"the check ran inside its stated {Budget.TotalSeconds:0} s budget",
                $"{watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "emutos-reversible PASS — coverage, the symbol-named project, both round trips equal to the 262 144-byte image, the init directory, the tampered statement reported"
            : $"emutos-reversible FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");
        if (!condition)
        {
            _failures++;
        }
    }

    // =========================================================================================
    // 1. the CFG on the ROM: symbol seeds, vector seeds, coverage, unknown bytes listed
    // =========================================================================================
    static void Coverage(string imagePath, string symPath)
    {
        Console.WriteLine();
        Console.WriteLine("1. the CFG on the ROM — symbol text addresses as seeds, the vector handlers, the unknown bytes listed");

        string payload = RunCli($"cfg {imagePath} --base 0x00e00000 --entry 0x00e00000 --symbols {symPath}", out int exit);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        JsonElement coverage = root.GetProperty("coverage");
        int total = coverage.GetProperty("totalBytes").GetInt32();
        int code = coverage.GetProperty("codeBytes").GetInt32();
        int data = coverage.GetProperty("dataBytes").GetInt32();
        int unknown = coverage.GetProperty("unknownBytes").GetInt32();
        int functions = root.GetProperty("functions").GetArrayLength();
        JsonElement unknownRanges = root.GetProperty("unknownRanges");
        int listed = 0;
        bool reasonsNamed = true;
        bool hasUnreached = false;
        bool hasNotInstruction = false;
        bool handleMovec = false;
        foreach (JsonElement range in unknownRanges.EnumerateArray())
        {
            listed += range.GetProperty("bytes").GetInt32();
            string reason = range.GetProperty("reason").GetString() ?? string.Empty;
            reasonsNamed &= reason.Length > 0;
            hasUnreached |= reason.Contains("not reached", StringComparison.Ordinal);
            hasNotInstruction |= reason.Contains("not a 68000 instruction", StringComparison.Ordinal);
            if (range.GetProperty("address").GetString() == "00E00070" &&
                reason.Contains("not a 68000 instruction", StringComparison.Ordinal))
            {
                handleMovec = true;
            }
        }

        Check(exit == 0 && total == 262144 && code + data + unknown == total,
            "the symbol-seeded CFG covers the 262 144-byte image: code + data + unknown equals the total",
            $"total {total}, code {code}, data {data}, unknown {unknown}, functions {functions}");

        Check(functions >= 1200 && code > 150000,
            "the symbol text addresses seed the ROM at scale (over 1 200 functions and 150 000 code bytes)",
            $"{functions} functions, {code} code bytes, {root.GetProperty("blocks").GetArrayLength()} blocks, {root.GetProperty("edges").GetArrayLength()} edges, {root.GetProperty("jumpTables").GetArrayLength()} jump tables");

        bool stubHandlers = false;
        foreach (JsonElement function in root.GetProperty("functions").EnumerateArray())
        {
            string entry = function.GetProperty("entry").GetString() ?? string.Empty;
            if (entry == "00E00074" || entry == "00E00088")
            {
                stubHandlers = true;
            }
        }

        Check(stubHandlers,
            "the vector handlers the start-up stub installs (0xE00074, 0xE00088) are recovered as functions",
            "an install site move.l #handler,vector($000) seeds the CFG");

        Check(unknown == listed && unknownRanges.GetArrayLength() > 0 && reasonsNamed && hasUnreached && hasNotInstruction && handleMovec,
            "every unknown byte is listed with its address and reason (the stub's movec at 0xE00070 included)",
            $"{unknownRanges.GetArrayLength()} ranges, {listed} bytes, all reasoning: {reasonsNamed}; 0xE00070 is 'not a 68000 instruction': {handleMovec}");
    }

    // =========================================================================================
    // 2. the decompiled project, plain and symbol-named, both verified byte-identical
    // =========================================================================================
    static string Project(string directory, string imagePath, string symPath, string srcPath, byte[] rom, string romSha)
    {
        Console.WriteLine();
        Console.WriteLine("2. the decompiled project — plain and symbol-named, both verified byte-identical");

        string plainPath = Path.Combine(directory, "plain.json");
        string plainOut = RunCli($"decompile {imagePath} --base 0x00e00000 --out {plainPath}", out int plainExit);
        using (JsonDocument document = JsonDocument.Parse(plainOut))
        {
            Check(plainExit == 0 && document.RootElement.GetProperty("ok").GetBoolean(),
                "CLI decompile of the ROM without symbols: exit 0, the small out envelope",
                plainOut);
        }

        string plainVerify = RunCli($"compile --verify {plainPath}", out int plainVerifyExit);
        using (JsonDocument document = JsonDocument.Parse(plainVerify))
        {
            JsonElement root = document.RootElement;
            bool ok = plainVerifyExit == 0 && root.GetProperty("ok").GetBoolean() && root.GetProperty("equal").GetBoolean() &&
                      root.GetProperty("segments").GetArrayLength() == 1 &&
                      root.GetProperty("segments")[0].GetProperty("segment").GetString() == "image" &&
                      root.GetProperty("segments")[0].GetProperty("originalBytes").GetInt32() == 262144 &&
                      root.GetProperty("segments")[0].GetProperty("rebuiltBytes").GetInt32() == 262144 &&
                      root.GetProperty("rebuilt").GetProperty("romSha256").GetString() == romSha;
            Check(ok, "compile --verify of the plain decompile exits 0 and the rebuilt 262 144-byte image's sha256 equals the ROM's",
                root.GetProperty("rebuilt").GetProperty("romSha256").GetString() ?? string.Empty);
        }

        string symbolPath = Path.Combine(directory, "symbol.json");
        string first = RunCli($"decompile {imagePath} --base 0x00e00000 --symbols {symPath} --src {srcPath} --out {symbolPath}", out int symbolExit);
        byte[] firstBytes = File.ReadAllBytes(symbolPath);

        string secondPath = Path.Combine(directory, "symbol-again.json");
        string second = RunCli($"decompile {imagePath} --base 0x00e00000 --symbols {symPath} --src {srcPath} --out {secondPath}", out int secondExit);
        byte[] secondBytes = File.ReadAllBytes(secondPath);
        Check(symbolExit == 0 && secondExit == 0 && firstBytes.AsSpan().SequenceEqual(secondBytes),
            "the symbol-named decompile is byte-identical across two runs",
            $"{firstBytes.Length} bytes, {first} / {second}");

        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(symbolPath)))
        {
            JsonElement root = document.RootElement;
            JsonElement manifest = root.GetProperty("manifest");
            JsonElement census = root.GetProperty("census");
            int instructions = census.GetProperty("instructions").GetInt32();
            int tier1 = census.GetProperty("tier1").GetInt32();
            int tier2 = census.GetProperty("tier2").GetInt32();
            int tier3 = census.GetProperty("tier3").GetInt32();
            int statements = census.GetProperty("statements").GetInt32();
            int functions = census.GetProperty("functions").GetInt32();
            int dataBytes = census.GetProperty("dataBytes").GetInt32();
            int codeBytes = census.GetProperty("codeBytes").GetInt32();
            int symbolsResolved = census.GetProperty("symbolsResolved").GetInt32();
            int symbolsInImage = census.GetProperty("symbolsInImage").GetInt32();
            int unknownBytes = census.GetProperty("unknownBytes").GetInt32();
            bool censusShape = manifest.GetProperty("kind").GetString() == "rom" &&
                               manifest.GetProperty("loadBase").GetUInt32() == 0x00E00000 &&
                               manifest.GetProperty("entry").GetUInt32() == 0x00E00000 &&
                               manifest.GetProperty("imageLength").GetInt32() == 262144 &&
                               manifest.GetProperty("original").GetProperty("image").GetString()!.Length == 262144 * 2 &&
                               instructions == 53218 &&
                               tier1 == 24515 && tier2 == 28218 && tier3 == 485 &&
                               tier1 + tier2 + tier3 == instructions &&
                               statements == 52868 &&
                               functions == 1276 &&
                               symbolResolved(census) &&
                               symbolsInImage == 1199 &&
                               codeBytes + dataBytes == 262144 &&
                               unknownBytes == 88030;
            Check(censusShape,
                "the census prints statements, tiers, functions, data bytes, symbols resolved and unknown bytes",
                $"instructions {instructions} (tier1 {tier1}, tier2 {tier2}, tier3 {tier3}), statements {statements}, functions {functions}, dataBytes {dataBytes}, codeBytes {codeBytes}, symbolsResolved {symbolsResolved}/{symbolsInImage}, unknownBytes {unknownBytes}");

            string statementsText = root.GetProperty("statements").GetString() ?? string.Empty;
            bool named = statementsText.Contains("void _main() uses(_main_cont) @ 0x00E00030", StringComparison.Ordinal) &&
                         statementsText.Contains("void _biostrap() uses(bios_ent, bios_vecs) @ 0x00E00BB2", StringComparison.Ordinal) &&
                         !statementsText.Contains("void _v_bas_ad", StringComparison.Ordinal) &&
                         !root.GetProperty("declarations").GetString()!.Contains("_v_bas_ad @", StringComparison.Ordinal) &&
                         !statementsText.Contains("sub_00E08C98(", StringComparison.Ordinal) &&
                         !statementsText.Contains("sub_00E0A580(", StringComparison.Ordinal) &&
                         !statementsText.Contains("sub_00E3AC28(", StringComparison.Ordinal) &&
                         !statementsText.Contains("sub_00E3E540(", StringComparison.Ordinal) &&
                         !statementsText.Contains("@ 0x00E3EC2C {", StringComparison.Ordinal) &&
                         !statementsText.Contains("@ 0x00E3EC38 {", StringComparison.Ordinal) &&
                         root.GetProperty("declarations").GetString()!.Contains("struct GemMupb _ui_mupb @ 0x00E3EC2C;", StringComparison.Ordinal);
            Check(named,
                "a symbol at a recovered function entry names the function (_main, _biostrap); RAM sysvars name nothing in the image; the six T rows on data (0x00E08C98, 0x00E0A580, 0x00E3AC28, 0x00E3E540, 0x00E3EC2C, 0x00E3EC38) seed no function and _ui_mupb is a struct GemMupb view",
                "_main at 0x00E00030, _biostrap at 0x00E00BB2, _v_bas_ad ($44E) absent");
        }

        string verify = RunCli($"compile --verify {symbolPath}", out int verifyExit);
        using (JsonDocument document = JsonDocument.Parse(verify))
        {
            JsonElement root = document.RootElement;
            bool equal = verifyExit == 0 && root.GetProperty("ok").GetBoolean() && root.GetProperty("equal").GetBoolean() &&
                         root.GetProperty("firstMismatch").ValueKind == JsonValueKind.Null &&
                         root.GetProperty("segments")[0].GetProperty("equal").GetBoolean() &&
                         root.GetProperty("rebuilt").GetProperty("romSha256").GetString() == romSha;
            Check(equal, "compile --verify of the symbol-named project exits 0 and the rebuilt ROM's sha256 equals the image's",
                $"{verifyExit}, image sha256 {romSha}");
        }

        return symbolPath;
    }

    static bool symbolResolved(JsonElement census) =>
        census.GetProperty("symbolsResolved").GetInt32() == 1019;

    // =========================================================================================
    // 3. the init directory shape
    // =========================================================================================
    static void Init(string directory, string imagePath, string symPath, string srcPath)
    {
        Console.WriteLine();
        Console.WriteLine("3. the init directory — the project's shape and its verify command");

        string projectDir = Path.Combine(directory, "emutos-project");
        string init = RunCli($"init {projectDir} --rom {imagePath} --base 0x00e00000 --symbols {symPath} --src {srcPath} --skill-source .hermes/skills/the-st-disk-analysis", out int initExit);
        using (JsonDocument document = JsonDocument.Parse(init))
        {
            JsonElement root = document.RootElement;
            bool shape = initExit == 0 && root.GetProperty("ok").GetBoolean() &&
                         root.GetProperty("verify").GetProperty("equal").GetBoolean() &&
                         root.GetProperty("rom").GetProperty("sha256").GetString() == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(imagePath))).ToLowerInvariant() &&
                         File.Exists(Path.Combine(projectDir, "project.json")) &&
                         File.Exists(Path.Combine(projectDir, "decl", "declarations.c")) &&
                         File.Exists(Path.Combine(projectDir, "src", "statements.c")) &&
                         File.Exists(Path.Combine(projectDir, "verify"));
            Check(shape, "CLI init writes the project directory (project.json, decl, src, verify) and its own verify is equal",
                init);
        }

        string dirVerify = RunCli($"compile --verify {projectDir}", out int dirVerifyExit);
        using (JsonDocument document = JsonDocument.Parse(dirVerify))
        {
            Check(dirVerifyExit == 0 && document.RootElement.GetProperty("ok").GetBoolean() &&
                  document.RootElement.GetProperty("equal").GetBoolean(),
                "compile --verify over the init directory reads decl/declarations.c and src/statements.c and equals",
                document.RootElement.GetProperty("segments").GetRawText());
        }
    }

    // =========================================================================================
    // 4. the gate catches a changed statement at its address
    // =========================================================================================
    static void Tamper(string directory, string projectPath)
    {
        Console.WriteLine();
        Console.WriteLine("4. a tampered statement — the gate names the address, the line and the words");

        string text = File.ReadAllText(projectPath);
        string tampered = text.Replace("move_to_sr(0x2700);", "move_to_sr(0x2701);", StringComparison.Ordinal);
        string tamperedPath = Path.Combine(directory, "tampered.json");
        File.WriteAllText(tamperedPath, tampered);
        string output = RunCli($"compile --verify {tamperedPath}", out int exit);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        JsonElement first = root.GetProperty("firstMismatch");
        bool verdict = exit == 1 && !root.GetProperty("ok").GetBoolean() && !root.GetProperty("equal").GetBoolean() &&
                       first.GetProperty("segment").GetString() == "image" &&
                       first.GetProperty("address").GetString() == "0x00E0004E" &&
                       first.GetProperty("expected").GetString() == "46FC 2700" &&
                       first.GetProperty("actual").GetString() == "46FC 2701";
        Check(verdict, "a wrong statement in the ROM project is reported at its address with expected and actual words",
            $"{first.GetProperty("address").GetString()} line {first.GetProperty("line")}: expected {first.GetProperty("expected").GetString()}, actual {first.GetProperty("actual").GetString()}");
    }

    // =========================================================================================
    // 5. the shipped artifact — beside the ROM and embedded in the Emulator, GPL-2 notice travels
    // =========================================================================================
    static void Shipping(string directory, string imagePath, string symPath, string srcPath, string romSha)
    {
        Console.WriteLine();
        Console.WriteLine("5. the shipped artifact — beside the ROM, embedded in the Emulator, licence notice in the payload");

        const string artifactDirectory = "roms/emutos-1.4/etos256uk-reversec";
        string projectPath = Path.Combine(artifactDirectory, "project.json");
        string gzipPath = Path.Combine(artifactDirectory, "project.json.gz");
        string licensePath = Path.Combine(artifactDirectory, "LICENSE.txt");
        string readmePath = Path.Combine(artifactDirectory, "README.md");
        bool filesExist = File.Exists(projectPath) && File.Exists(gzipPath) && File.Exists(licensePath) &&
                          File.Exists(readmePath) && File.Exists(Path.Combine(artifactDirectory, "verify"));
        string projectSha = filesExist ? Sha(projectPath) : string.Empty;
        string gzipSha = filesExist ? Sha(gzipPath) : string.Empty;
        long projectBytes = filesExist ? new FileInfo(projectPath).Length : 0;
        long gzipBytes = filesExist ? new FileInfo(gzipPath).Length : 0;
        bool license = filesExist && File.ReadAllBytes(licensePath).AsSpan().SequenceEqual(File.ReadAllBytes("roms/emutos-1.4/LICENSE.txt"));
        bool notice = filesExist && File.ReadAllText(readmePath).Contains("GNU GPL v2", StringComparison.Ordinal) &&
                      File.ReadAllText(readmePath).Contains("EmuTOS", StringComparison.Ordinal);
        Check(filesExist && projectBytes == 3978449 && gzipBytes == 842710 && license && notice &&
              projectSha == "f4884b6e74a238968a63863e68a50247316b103cdcdb6c85600d551e7f6b0f89" &&
              gzipSha == "41a8a0b6a7c2b1cf8330c2cd425eeceb6a2e2380d7cac680158a5827984ba243",
            "the shipped artifact exists (project.json 3 978 449 B in the v2 notation, its gzip 842 710 B, LICENSE.txt, README.md, verify) with its GPL-2 notice",
            $"project.json sha256 {projectSha}, project.json.gz sha256 {gzipSha}, license {license}, notice {notice}");

        string verifyOut = RunCli($"compile --verify {projectPath}", out int verifyExit);
        using (JsonDocument document = JsonDocument.Parse(verifyOut))
        {
            Check(verifyExit == 0 && document.RootElement.GetProperty("equal").GetBoolean() &&
                  document.RootElement.GetProperty("rebuilt").GetProperty("romSha256").GetString() == romSha,
                "compile --verify of the shipped project document exits 0 and its rebuilt ROM sha256 equals the image's",
                document.RootElement.GetProperty("rebuilt").GetProperty("romSha256").GetString() ?? string.Empty);
        }

        string regeneratedPath = Path.Combine(directory, "regenerated.json");
        RunCli($"decompile {imagePath} --base 0x00e00000 --symbols {symPath} --src {srcPath} --out {regeneratedPath}", out _);
        bool regenerated = filesExist && File.ReadAllBytes(regeneratedPath).AsSpan().SequenceEqual(File.ReadAllBytes(projectPath));
        Check(regenerated,
            "the tool regeneration of the project document (the default v2 emitter, as the script runs it) is byte-identical to the shipped artifact (the script's proof)",
            $"{new FileInfo(regeneratedPath).Length} bytes regenerated");

        EmutosProject? shipped = EmutosShipped.ShippedProject;
        Check(shipped is not null && EmutosShipped.LoadError is null && shipped.SourceSha256 == romSha &&
              shipped.Statements.Length == 52868 && shipped.IsBijection,
            "the Emulator assembly carries the compressed project embedded: it loads lazily and matches the ROM's sha256",
            shipped is null ? EmutosShipped.LoadError ?? "no embedded resource" : $"{shipped.Statements.Length} statements, source sha256 {shipped.SourceSha256}");
    }

    static string Sha(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    static string RunCli(string arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), writer);
        return writer.ToString().TrimEnd('\n');
    }
}
