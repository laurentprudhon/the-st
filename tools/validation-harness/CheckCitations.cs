// ============================================================================================
// check-citations — #517: a guide's citations checked from the tree, and the excerpt helper.
//
// Literal fixtures only — a project document (decl/declarations.c, src/statements.c, project.json),
// a session store, a run ledger and markdown guides, built in C# under the temp directory:
//   1. the clean guide: the four counts from the fixture's own text, exit 0, and the vocabularies'
//      counts (the whole-image blob's range skipped, the small array's range kept);
//   2. the dirty guide: a `name` at a wrong address, an address inside the skipped blob and an
//      unknown symbol — three unresolved rows and exit 1;
//   3. the thresholds: five hex digits is an address and four is a constant (both sides), a pair
//      and a mention of one name count apart, a name placed at two addresses is unresolved;
//   4. excerpt: the function's block copied verbatim and fenced, an unknown name and an ambiguous
//      name refused by name;
//   5. the envelope: --out writes the payload file and keeps the exit code, two runs are
//      byte-identical, no host path, and a named refusal when the guide is absent.
// ============================================================================================

using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;

namespace TheST.Harness;

internal static class CitationChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-citations — #517: the guide's citations and the excerpt helper");
        Console.WriteLine();

        string root = Path.Combine(Path.GetTempPath(), "citations-517-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(root);
        try
        {
            Fixture fixture = BuildFixture(root);

            TheCleanGuide(fixture);
            Console.WriteLine();
            TheDirtyGuide(fixture);
            Console.WriteLine();
            TheThresholds(fixture);
            Console.WriteLine();
            TheExcerpt(fixture);
            Console.WriteLine();
            TheCodeBlocks(fixture);
            Console.WriteLine();
            TheEnvelope(fixture);
        }
        finally
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
                // a leftover temp directory is not a failing assertion
            }
        }

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-citations PASS");
            return 0;
        }

        Console.WriteLine($"check-citations FAIL — {_failures} failing");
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

    sealed class Fixture
    {
        public required string ProjectDirectory { get; init; }

        public required string StorePath { get; init; }

        public required string LedgerPath { get; init; }

        public required string CleanGuide { get; init; }

        public required string DirtyGuide { get; init; }

        public required string EdgeGuide { get; init; }

        public required string ExcerptGuide { get; init; }

        public required string BrokenExcerptGuide { get; init; }

        public required string StatementsText { get; init; }

        public string[] Project => ["--project", ProjectDirectory, "--store", StorePath, "--ledger", LedgerPath];
    }

    const string StatementsText = """
// the reversible C of the fixture program at base 0x00010000.
u16 f_fixture(u16 arg_08 @ a6 + 8) uses(small_table, rec_fixture) @ 0x00010000 {
  enter_frame(a6, -2);  // 0x00010000  link a6,#-2
  u8 local_02 @ a6 - 2;
  local_02 = d0b;  // 0x00010002  move.b d0,-2(a6)
  d0 = 0x1234w;  // 0x00010004  move.w #$1234,d0
  sr = rec_fixture.kind > 3;  // 0x00010008  cmpi.w #$0003,$00010098
  if (sr.ne) goto.s L_00010014;  // 0x0001000E  bne.s $00010014
  move_l(*(u32*)a0, *(u32*)(a1++));  // 0x00010010  move.l (a0),(a1)+
L_00010014:
  rts();  // 0x00010014  rts
}

void f_twin() @ 0x00010010 {
  rts();  // 0x00010010  rts
}

void f_twin() @ 0x00010080 {
  rts();  // 0x00010080  rts
}
""";

    const string DeclarationsText = """
// the machine's own objects
u32 d0l; u16 d0w; u8 d0b; u32 a0; u32 a1; u32 a6; u32 sp; u16 sr;
// v2 declarations: an enum, a packed struct with fields, typed scalars and a [until S] view
enum FixtureMode : u8 {
  FIXTURE_IDLE = 0,
  FIXTURE_RUN = 1,
};
struct Fixture {
  u16 kind;
  u8 live;
  u8 pad;
};
const u16 FIXTURE_MAGIC = 0x1234;
label fixture_entry @ 0x00010000;
u8 small_table[32] @ 0x00010020;
u8 big_blob[240] @ 0x00010040;
struct Fixture rec_fixture @ 0x00010098;
u16 fixture_word @ 0x000100A0;
FixtureMode fixture_mode @ 0x000100A2;
u8 terminator_list[until 0xFFb] @ 0x000100A4;
""";

    const string CleanGuideText = """
# fixture guide

The entry is `f_fixture` 0x00010000 and the table is `small_table` 0x00010020.
The record is `rec_fixture` 0x00010098 and its store name is `stored_name` 0x00010098.
The typed scalar is `fixture_word` 0x000100A0 and the mode variable is `fixture_mode`.

Inside the function 0x1234 is a constant, four hex digits and not an address.
The address 0x0001002A lies inside `small_table`.
The address 0x000100A6 lies inside `terminator_list`.
The measured read PC is 0x000200A0, the project base is 0x00010000, and the symbols `f_fixture`, `small_table` and `move_l` resolve.
""";

    const string MeasuredGuideText = """
The reads' PC is 0x000200A4, the vector install PC is 0x000200A8 and the handler PC is 0x000200B0.
""";

    const string DirtyGuideText = """
# dirty guide

The entry is `f_fixture` 0x00010020 — the name is placed at 0x00010000.
The address 0x00010050 lies inside the blob the check skips.
The symbol `no_such_symbol` is not in any vocabulary.
""";

    const string EdgeGuideText = """
# edge cases

The constant 0xABCD is a 16-bit value, not an address; 0x0ABCD has five digits and is one.
`f_twin` 0x00010010 is ambiguous; the mention `f_twin` still exists.
""";

    const string ExcerptGuideText = """"
# excerpt guide

The block below is the function's own statements in the book form.

```c
u16 f_fixture(u16 arg_08 @ a6 + 8) uses(small_table, rec_fixture) @ 0x00010000 {
  enter_frame(a6, -2);
  u8 local_02 @ a6 - 2;
  local_02 = d0b;
  d0 = 0x1234w;
  sr = rec_fixture.kind > 3;
  if (sr.ne) goto.s L_00010014;
  move_l(*(u32*)a0, *(u32*)(a1++));
L_00010014:
  rts();
}
```

A slice of the same block:

```c
  if (sr.ne) goto.s L_00010014;
  move_l(*(u32*)a0, *(u32*)(a1++));
L_00010014:
```
"""";

    const string BrokenExcerptGuideText = """"
# broken excerpt

A head whose block was trimmed:

```c
u16 f_fixture(u16 arg_08 @ a6 + 8) uses(small_table, rec_fixture) @ 0x00010000 {
  enter_frame(a6, -2);
  rts();
}
```

A fragment that still carries a listing comment:

```c
  if (sr.ne) goto.s L_00010014;
  move_l(*(u32*)a0, *(u32*)(a1++));  // 0x00010010  move.l (a0),(a1)+
L_00010014:
```
"""";

    const string StoreText = """
{
  "schema": "the-st/analysis/1",
  "image": { "id": "0000000000000001", "sha256": "0000000000000000000000000000000000000000000000000000000000000001", "format": "st" },
  "names": [
    { "address": "00010098", "name": "stored_name", "kind": "data", "evidence": "the fixture's store name" }
  ],
  "comments": [],
  "labels": [],
  "findings": [],
  "notes": [],
  "phases": []
}
""";

    const string LedgerText = """
{
  "ok": true,
  "verb": "keys",
  "frames": 4,
  "frameTicks": 641024,
  "reached": 2564096,
  "ledger": {
    "bytes": [
      { "receivedAt": 641024, "value": 255, "readAt": 1282048, "readingPc": "000200A0" }
    ],
    "reads": [
      { "at": 1282048, "pc": "000200A4", "value": 255 }
    ],
    "vectors": [
      { "at": 1923072, "address": "00000118", "value": 4096, "pc": "000200A8", "bytes": 8 }
    ]
  },
  "map": {
    "bytes": 1,
    "handlers": [
      { "pc": "000200B0", "bytes": 1, "firstAt": 1282048, "lastAt": 1282048, "values": [255] }
    ],
    "vectors": 1
  },
  "injected": []
}
""";

    static Fixture BuildFixture(string root)
    {
        var utf8 = new UTF8Encoding(false);

        string project = Path.Combine(root, "proj");
        Directory.CreateDirectory(Path.Combine(project, "decl"));
        Directory.CreateDirectory(Path.Combine(project, "src"));
        byte[] imageBytes = new byte[256];
        imageBytes[0xA7] = 0xFF; // the terminator of terminator_list at 0x000100A4 (+3 bytes)
        string image = Convert.ToHexString(imageBytes).ToLowerInvariant();
        File.WriteAllText(
            Path.Combine(project, "project.json"),
            "{\"schema\":\"the-st/reversec/1\",\"manifest\":{\"schema\":\"the-st/reversec/1\",\"kind\":\"rom\","
            + "\"loadBase\":65536,\"entry\":65536,\"imageLength\":256,\"original\":{\"image\":\"" + image + "\"}}}\n",
            utf8);
        File.WriteAllText(Path.Combine(project, "decl", "declarations.c"), DeclarationsText, utf8);
        File.WriteAllText(Path.Combine(project, "src", "statements.c"), StatementsText, utf8);

        string store = Path.Combine(root, "analysis.json");
        File.WriteAllText(store, StoreText, utf8);

        string ledger = Path.Combine(root, "keys.json");
        File.WriteAllText(ledger, LedgerText, utf8);

        string clean = Path.Combine(root, "clean-guide");
        Directory.CreateDirectory(clean);
        File.WriteAllText(Path.Combine(clean, "clean.md"), CleanGuideText, utf8);
        File.WriteAllText(Path.Combine(clean, "measured.md"), MeasuredGuideText, utf8);

        string dirty = Path.Combine(root, "dirty-guide");
        Directory.CreateDirectory(dirty);
        File.WriteAllText(Path.Combine(dirty, "dirty.md"), DirtyGuideText, utf8);

        string edge = Path.Combine(root, "edge-guide");
        Directory.CreateDirectory(edge);
        File.WriteAllText(Path.Combine(edge, "edge.md"), EdgeGuideText, utf8);

        string excerptGuide = Path.Combine(root, "excerpt-guide");
        Directory.CreateDirectory(excerptGuide);
        File.WriteAllText(Path.Combine(excerptGuide, "excerpt.md"), ExcerptGuideText, utf8);

        string brokenExcerptGuide = Path.Combine(root, "broken-excerpt-guide");
        Directory.CreateDirectory(brokenExcerptGuide);
        File.WriteAllText(Path.Combine(brokenExcerptGuide, "broken.md"), BrokenExcerptGuideText, utf8);

        return new Fixture
        {
            ProjectDirectory = project,
            StorePath = store,
            LedgerPath = ledger,
            CleanGuide = clean,
            DirtyGuide = dirty,
            EdgeGuide = edge,
            ExcerptGuide = excerptGuide,
            BrokenExcerptGuide = brokenExcerptGuide,
            StatementsText = StatementsText
        };
    }

    static string RunCli(string[] arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments, writer);
        return writer.ToString().TrimEnd('\n', '\r');
    }

    static string[] CheckArgs(Fixture fixture, string guide) => ["check-citations", guide, .. fixture.Project];

    // =========================================================================================
    // 1. the clean guide — the four counts from the fixture's own text, exit 0
    // =========================================================================================

    static void TheCleanGuide(Fixture fixture)
    {
        Console.WriteLine("1. the clean guide — the counts, the vocabularies and the skipped blob range");

        string payload = RunCli(CheckArgs(fixture, fixture.CleanGuide), out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;

        // Counted by hand from the two guide files:
        //   clean.md     : address tokens 0x00010000, 0x00010020, 0x00010098 (twice), 0x000100A0,
        //                  0x0001002A, 0x000100A6, 0x000200A0, 0x00010000 = 9; pairs f_fixture/small_table/
        //                  rec_fixture/stored_name/fixture_word = 5; mentions f_fixture, small_table,
        //                  rec_fixture, stored_name, fixture_word, fixture_mode, small_table,
        //                  terminator_list, f_fixture, small_table, move_l = 11; 0x1234 is four digits.
        //   measured.md  : three measured PCs = 3 address tokens.
        bool counts = exitCode == 0
                      && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("verb").GetString() == "check-citations"
                      && root.GetProperty("guideFiles").GetInt32() == 2
                      && root.GetProperty("addressTokens").GetInt32() == 12
                      && root.GetProperty("pairs").GetInt32() == 5
                      && root.GetProperty("mentions").GetInt32() == 11
                      && root.GetProperty("unresolved").GetInt32() == 0
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("gaps").GetArrayLength() == 0;
        Check(counts, "clean guide: 2 files, 12 address tokens, 5 pairs, 11 mentions, 0 unresolved, exit 0",
            $"exit {exitCode}: {payload}");

        JsonElement project = root.GetProperty("vocabulary").GetProperty("projects")[0];
        bool projectRow = project.GetProperty("project").GetString() == "proj"
                          && project.GetProperty("functions").GetInt32() == 3
                          && project.GetProperty("declarations").GetInt32() == 6
                          && project.GetProperty("arrays").GetInt32() == 3
                          && project.GetProperty("arraysKept").GetInt32() == 2
                          && project.GetProperty("arraysSkipped").GetInt32() == 1
                          && project.GetProperty("loadBase").GetString() == "00010000"
                          && project.GetProperty("imageLength").GetInt32() == 256;
        bool vocabCounts = root.GetProperty("vocabulary").GetProperty("storeNames").GetInt32() == 1
                           && root.GetProperty("vocabulary").GetProperty("ledgers").GetInt32() == 1
                           && root.GetProperty("vocabulary").GetProperty("measuredPcs").GetInt32() == 4;
        Check(projectRow && vocabCounts,
            "the vocabulary: 3 functions, 6 declarations (typed scalars, a struct, three arrays), the 32-byte and [until] arrays kept and the 240/256 blob skipped, 1 store name, 4 measured PCs");
    }

    // =========================================================================================
    // 2. the dirty guide — three unresolved rows and exit 1
    // =========================================================================================

    static void TheDirtyGuide(Fixture fixture)
    {
        Console.WriteLine("2. the dirty guide — a wrong address, an address in the skipped blob, an unknown symbol");

        string payload = RunCli(CheckArgs(fixture, fixture.DirtyGuide), out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;

        JsonElement gaps = root.GetProperty("gaps");
        bool rows = gaps.GetArrayLength() == 3;
        var kinds = new List<string>();
        var reasons = new List<string>();
        foreach (JsonElement gap in gaps.EnumerateArray())
        {
            kinds.Add(gap.GetProperty("kind").GetString() ?? string.Empty);
            reasons.Add(gap.GetProperty("file").GetString() + "|" + gap.GetProperty("reason").GetString());
        }

        bool pair = kinds.Count(kind => kind == "pair") == 1
                    && reasons.Any(reason => reason.StartsWith("dirty.md|", StringComparison.Ordinal)
                                             && reason.Contains("`f_fixture` 0x00010020 but the vocabulary places it at 0x10000", StringComparison.Ordinal));
        bool address = kinds.Count(kind => kind == "address") == 1
                       && reasons.Any(reason => reason == "dirty.md|address 0x00010050 resolves nowhere");
        bool symbol = kinds.Count(kind => kind == "symbol") == 1
                      && reasons.Any(reason => reason == "dirty.md|symbol `no_such_symbol` is not in any vocabulary");

        Check(rows && pair && address && symbol,
            "dirty guide: one pair at a wrong address, one address inside the skipped blob, one unknown symbol",
            string.Join("; ", reasons));

        Check(exitCode == 1
              && root.GetProperty("unresolved").GetInt32() == 3
              && !root.GetProperty("clean").GetBoolean()
              && root.GetProperty("addressTokens").GetInt32() == 3
              && root.GetProperty("pairs").GetInt32() == 1
              && root.GetProperty("mentions").GetInt32() == 1,
            "dirty guide: unresolved 3, clean false, exit 1; the 4-digit constant is not counted",
            $"exit {exitCode}, addressTokens {root.GetProperty("addressTokens").GetInt32()}, mentions {root.GetProperty("mentions").GetInt32()}");
    }

    // =========================================================================================
    // 3. the thresholds — both sides of each rule
    // =========================================================================================

    static void TheThresholds(Fixture fixture)
    {
        Console.WriteLine("3. the thresholds — hex digits, pair and mention counted apart, a name at two addresses");

        string payload = RunCli(CheckArgs(fixture, fixture.EdgeGuide), out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;

        JsonElement gaps = root.GetProperty("gaps");
        bool twoGaps = gaps.GetArrayLength() == 2;
        bool ambiguous = false;
        bool fiveDigits = false;
        foreach (JsonElement gap in gaps.EnumerateArray())
        {
            string kind = gap.GetProperty("kind").GetString() ?? string.Empty;
            string token = gap.GetProperty("token").GetString() ?? string.Empty;
            string reason = gap.GetProperty("reason").GetString() ?? string.Empty;
            if (kind == "pair" && token == "`f_twin` 0x00010010" && reason.StartsWith("`f_twin` resolves to 2 addresses", StringComparison.Ordinal))
            {
                ambiguous = true;
            }

            if (kind == "address" && token == "0x0ABCD" && reason == "address 0x0ABCD resolves nowhere")
            {
                fiveDigits = true;
            }
        }

        Check(twoGaps && ambiguous && fiveDigits,
            "edge guide: 0x0ABCD (five digits) is an address and resolves nowhere; 0xABCD (four) is not counted; `f_twin` is unresolved at two addresses",
            string.Join("; ", gaps.EnumerateArray().Select(gap => gap.GetProperty("kind").GetString() + " " + gap.GetProperty("token").GetString())));

        Check(exitCode == 1
              && root.GetProperty("addressTokens").GetInt32() == 2
              && root.GetProperty("pairs").GetInt32() == 1
              && root.GetProperty("mentions").GetInt32() == 2,
            "edge guide: the pair and the two mentions of `f_twin` are counted apart",
            $"exit {exitCode}, addressTokens {root.GetProperty("addressTokens").GetInt32()}, pairs {root.GetProperty("pairs").GetInt32()}, mentions {root.GetProperty("mentions").GetInt32()}");
    }

    // =========================================================================================
    // 4. excerpt — the verbatim block, and the two refused names
    // =========================================================================================

    static void TheExcerpt(Fixture fixture)
    {
        Console.WriteLine("4. excerpt — the block copied from the statements text, fenced, and the refusals");

        string payload = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture"], out int exitCode);
        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement root = document.RootElement;
            string[] source = fixture.StatementsText.Split('\n');
            string block = string.Join("\n", source[1..12]);
            string expected = "```c\n" + block + "\n```";
            bool fenced = root.GetProperty("ok").GetBoolean()
                          && root.GetProperty("verb").GetString() == "excerpt"
                          && root.GetProperty("name").GetString() == "f_fixture"
                          && root.GetProperty("address").GetString() == "0x00010000"
                          && root.GetProperty("lines").GetInt32() == 11
                          && root.GetProperty("fenced").GetString() == expected
                          && expected.Contains("  move_l(*(u32*)a0, *(u32*)(a1++));  // 0x00010010  move.l (a0),(a1)+", StringComparison.Ordinal);
            Check(exitCode == 0 && fenced,
                "excerpt f_fixture: the eleven lines from the v2 head (parameter, uses) to the closing brace at column 0, verbatim, fenced",
                $"exit {exitCode}, {root.GetProperty("lines").GetInt32()} lines");
        }

        string unknown = RunCli(["excerpt", fixture.ProjectDirectory, "no_such_fn"], out int unknownExit);
        Check(unknownExit == 1
              && unknown.Contains("\"ok\":false", StringComparison.Ordinal)
              && unknown.Contains("no function named 'no_such_fn'", StringComparison.Ordinal),
            "excerpt refuses an unknown name by name",
            unknown);

        string ambiguous = RunCli(["excerpt", fixture.ProjectDirectory, "f_twin"], out int ambiguousExit);
        Check(ambiguousExit == 1
              && ambiguous.Contains("is ambiguous", StringComparison.Ordinal)
              && ambiguous.Contains("2 functions carry it", StringComparison.Ordinal)
              && ambiguous.Contains("0x00010010", StringComparison.Ordinal)
              && ambiguous.Contains("0x00010080", StringComparison.Ordinal),
            "excerpt refuses an ambiguous name with its addresses",
            ambiguous);
    }

    // =========================================================================================
    // 4b. the code blocks — the book form, a slice, and the guide's fences graded against the statements
    // =========================================================================================

    static void TheCodeBlocks(Fixture fixture)
    {
        Console.WriteLine("4b. the code blocks — excerpt --book drops only the listing, --lines quotes a fragment, the guide's fences are graded");

        string book = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture", "--book"], out int bookExit);
        using (JsonDocument document = JsonDocument.Parse(book))
        {
            JsonElement root = document.RootElement;
            string expected = "```c\n"
                              + "u16 f_fixture(u16 arg_08 @ a6 + 8) uses(small_table, rec_fixture) @ 0x00010000 {\n"
                              + "  enter_frame(a6, -2);\n"
                              + "  u8 local_02 @ a6 - 2;\n"
                              + "  local_02 = d0b;\n"
                              + "  d0 = 0x1234w;\n"
                              + "  sr = rec_fixture.kind > 3;\n"
                              + "  if (sr.ne) goto.s L_00010014;\n"
                              + "  move_l(*(u32*)a0, *(u32*)(a1++));\n"
                              + "L_00010014:\n"
                              + "  rts();\n"
                              + "}\n"
                              + "```";
            string fenced = root.GetProperty("fenced").GetString() ?? string.Empty;
            bool listingGone = !fenced.Contains("// 0x", StringComparison.Ordinal);
            bool kept = fenced.Contains("u8 local_02 @ a6 - 2;", StringComparison.Ordinal)
                        && fenced.Contains("@ 0x00010000 {", StringComparison.Ordinal);
            Check(bookExit == 0
                  && root.GetProperty("book").GetBoolean()
                  && root.GetProperty("lines").GetInt32() == 11
                  && fenced == expected
                  && listingGone
                  && kept,
                "excerpt --book f_fixture: the eleven lines with only the trailing listing dropped — head, declaration, label and statements byte-identical",
                $"exit {bookExit}, {root.GetProperty("lines").GetInt32()} lines: {fenced.Replace("\n", " / ", StringComparison.Ordinal)}");
        }

        string slice = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture", "--book", "--lines", "4..6"], out int sliceExit);
        using (JsonDocument document = JsonDocument.Parse(slice))
        {
            JsonElement root = document.RootElement;
            string expected = "```c\n  local_02 = d0b;\n  d0 = 0x1234w;\n  sr = rec_fixture.kind > 3;\n```";
            Check(sliceExit == 0
                  && root.GetProperty("lines").GetInt32() == 3
                  && root.GetProperty("range").GetString() == "4..6"
                  && root.GetProperty("fenced").GetString() == expected,
                "excerpt --lines 4..6: exactly the three lines of the block, fenced",
                $"exit {sliceExit}");
        }

        string outside = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture", "--lines", "5..12"], out int outsideExit);
        Check(outsideExit == 1
              && outside.Contains("\"ok\":false", StringComparison.Ordinal)
              && outside.Contains("outside the block's 11 lines", StringComparison.Ordinal),
            "excerpt refuses a range outside the block by name",
            outside);

        string reversed = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture", "--lines", "6..4"], out int reversedExit);
        Check(reversedExit == 1
              && reversed.Contains("first <= last", StringComparison.Ordinal),
            "excerpt refuses a reversed range by name",
            reversed);

        string unknownOption = RunCli(["excerpt", fixture.ProjectDirectory, "f_fixture", "--bookx"], out int optionExit);
        Check(optionExit == 1
              && unknownOption.Contains("unknown option '--bookx'", StringComparison.Ordinal),
            "excerpt refuses an unknown option by name",
            unknownOption);

        string payload = RunCli(CheckArgs(fixture, fixture.ExcerptGuide), out int exitCode);
        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement root = document.RootElement;
            Check(exitCode == 0
                  && root.GetProperty("codeBlocks").GetInt32() == 2
                  && root.GetProperty("codeFragments").GetInt32() == 1
                  && root.GetProperty("unresolved").GetInt32() == 0
                  && root.GetProperty("clean").GetBoolean(),
                "excerpt guide: the whole-function fence and the slice both match the statements in the book form — 2 code blocks, 1 fragment, 0 unresolved",
                $"exit {exitCode}: {payload}");
        }

        string brokenPayload = RunCli(CheckArgs(fixture, fixture.BrokenExcerptGuide), out int brokenExit);
        using (JsonDocument document = JsonDocument.Parse(brokenPayload))
        {
            JsonElement root = document.RootElement;
            JsonElement gaps = root.GetProperty("gaps");
            var reasons = new List<string>();
            foreach (JsonElement gap in gaps.EnumerateArray())
            {
                reasons.Add(gap.GetProperty("kind").GetString() + "|" + gap.GetProperty("reason").GetString());
            }

            Check(brokenExit == 1
                  && gaps.GetArrayLength() == 2
                  && root.GetProperty("codeBlocks").GetInt32() == 2
                  && root.GetProperty("codeFragments").GetInt32() == 1
                  && reasons.Any(reason => reason.StartsWith("excerpt|", StringComparison.Ordinal)
                                           && reason.Contains("has 4 lines against the function's 11", StringComparison.Ordinal))
                  && reasons.Any(reason => reason.StartsWith("excerpt|", StringComparison.Ordinal)
                                           && reason.Contains("not a line-for-line slice", StringComparison.Ordinal)),
                "broken excerpt guide: a trimmed block and a fragment carrying a listing are two unresolved rows and exit 1",
                string.Join("; ", reasons));
        }
    }

    // =========================================================================================
    // 5. the envelope — --out, determinism, no host path, a missing guide and a bad option
    // =========================================================================================

    static void TheEnvelope(Fixture fixture)
    {
        Console.WriteLine("5. the envelope — --out, determinism, no host path and the named refusals");

        string first = RunCli(CheckArgs(fixture, fixture.CleanGuide), out int firstExit);
        string second = RunCli(CheckArgs(fixture, fixture.CleanGuide), out int secondExit);
        Check(firstExit == 0 && secondExit == 0 && first == second,
            "check-citations: two runs are byte-identical");

        bool noHostPath = !first.Contains(fixture.ProjectDirectory, StringComparison.Ordinal)
                          && !first.Contains(Path.GetTempPath().TrimEnd('/'), StringComparison.Ordinal)
                          && !first.Contains("/opt/", StringComparison.Ordinal);
        Check(noHostPath, "check-citations: the payload carries no host path",
            $"{first.Length} chars");

        string outPath = Path.Combine(fixture.ProjectDirectory, "citations-payload.json");
        string outRun = RunCli([.. CheckArgs(fixture, fixture.CleanGuide), "--out", outPath], out int outExit);
        using (JsonDocument document = JsonDocument.Parse(outRun))
        {
            JsonElement root = document.RootElement;
            Check(outExit == 0
                  && root.GetProperty("ok").GetBoolean()
                  && root.GetProperty("verb").GetString() == "check-citations"
                  && root.GetProperty("outBytes").GetInt32() > 50
                  && File.Exists(outPath)
                  && File.ReadAllText(outPath).TrimEnd('\n') == first,
                "--out writes the payload file and prints the small envelope");
        }

        string dirtyOut = RunCli([.. CheckArgs(fixture, fixture.DirtyGuide), "--out", outPath], out int dirtyExit);
        Check(dirtyExit == 1 && File.ReadAllText(outPath).Contains("\"unresolved\":3", StringComparison.Ordinal),
            "--out keeps the exit code: an unresolved guide still exits 1");

        string missing = RunCli(CheckArgs(fixture, Path.Combine(fixture.CleanGuide, "absent")), out int missingExit);
        Check(missingExit == 1
              && missing.Contains("\"ok\":false", StringComparison.Ordinal)
              && missing.Contains("guide directory not found", StringComparison.Ordinal)
              && missing.Contains("\"where\":\"check-citations\"", StringComparison.Ordinal),
            "a guide directory that does not exist is a named refusal",
            missing);

        string badOption = RunCli(["check-citations", fixture.CleanGuide, "--projectx", fixture.ProjectDirectory], out int badExit);
        Check(badExit == 1
              && badOption.Contains("\"ok\":false", StringComparison.Ordinal)
              && badOption.Contains("unknown option '--projectx'", StringComparison.Ordinal),
            "an unknown option is refused by name",
            badOption);
    }
}
