// ============================================================================================
// check-guide-figures — #571: the figure kit, from the tree.
//
// Literal fixtures only, built under the temp directory: a two-file fixture guide (README.md and
// 01-figures.md) whose chapter carries one figure of every kind — a block map (blocks + edges +
// layout map), a chain (layout sequence), a flow diagram with a back-edge (layout flow), an
// address layout (bands), a typed record (records: bar to scale, byte ruler, field table), a bit
// plate (bits) and a timing graph (grid + signals) — each read back from the built page's inline
// SVG against the rows that declared it, and two builds byte-identical;
//   the check clean on the page with seven <svg> elements and no external reference;
//   one tiny fixture per failure class, each failing the build for its own reason and naming the
//   chapter, the rule and the line: an unknown layout, a blocks fence with no edges fence, a
//   missing column, a number that is not a number, an edge naming a block that does not exist, a
//   block with no cell, a band ending before it starts, a field past its record's total, a signal
//   off the grid, two lanes on one row, two segments of one lane overlapping, a repeat past the
//   line, and two drawings whose geometry cannot fit its labels (a block map and a timing graph);
//   each check rule red on a broken copy of the page: an <image> inside an inline svg
//   (svg-external), a figure fence left as a code block or as text (figure-unexpanded).
// ============================================================================================

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis;

namespace TheST.Harness;

internal static class GuideFigureChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-guide-figures — #571: the figure kit — blocks, chains, flows, bands, records, bits, timing");
        Console.WriteLine();

        string root = Path.Combine(Path.GetTempPath(), "guide-571-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(root);
        try
        {
            string fixture = BuildFixture(root);

            TheBuild(fixture);
            Console.WriteLine();
            TheFiguresReadBack(fixture);
            Console.WriteLine();
            TheEnvelope(fixture);
            Console.WriteLine();
            TheFailureFixtures(root);
            Console.WriteLine();
            TheCheckIsRed(fixture, root);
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
            Console.WriteLine("check-guide-figures PASS");
            return 0;
        }

        Console.WriteLine($"check-guide-figures FAIL — {_failures} failing");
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

    const string FiguresText = """
# 1 — Figures

The chapter's figures, one of every kind.

## The machine

```blocks
| id | title | detail |
|---|---|---|
| cpu | 68000 | the processor |
| ram | 1 MB RAM | $000000-$0FFFFF |
| shifter | Shifter | the display |
```

```edges
| from | to | group | label |
|---|---|---|---|
| cpu | ram | bus | the bus |
| cpu | shifter | video | pixels |
```

```layout
| key | value |
|---|---|
| kind | map |
| cpu | 0 0 |
| ram | 1 0 |
| shifter | 0 1 |
```

```figure
| title | note |
|---|---|
| the machine | three blocks |
```

The machine, in one picture.

## The boot chain

```blocks
| id | title | detail |
|---|---|---|
| disk | the disk | 368640 B |
| unpack | the unpacker | expands the stream |
| body | the game | runs |
```

```edges
| from | to | group | label |
|---|---|---|---|
| disk | unpack | storage | read |
| unpack | body | memory | load |
```

```figure
| title |
|---|
| the boot chain |
```

## The screen flow

```blocks
| id | title |
|---|---|
| title | the title |
| briefing | the briefing |
| play | the play loop |
```

```edges
| from | to | group | label |
|---|---|---|---|
| title | briefing | flow | fire |
| briefing | play | flow | fire |
| play | title | state | death |
```

```layout
| key | value |
|---|---|
| kind | flow |
| title | 0 0 |
| briefing | 1 0 |
| play | 2 0 |
```

```figure
| title |
|---|
| the screen flow |
```

## The body image

```bands
| start | end | what | kind | note |
|---|---|---|---|---|
| 0x00CB04 | 0x00CC04 | header | header | 256 B |
| 0x00CC04 | 0x0367DA | the image | code | code and tables |
| 0x063800 | 0x080000 | workspace | workspace | to the top of RAM |
```

```figure
| title | ruler |
|---|---|
| the body image | 0x10000 |
```

## The exit record

```records
| record | total | offset | size | field | note |
|---|---|---|---|---|---|
| Exit | 10 | 0x00 | 1 | side | which edge |
| Exit | 10 | 0x02 | 2 | x | the position |
| Exit | 10 | 0x04 | 4 | next | the screen |
| Exit | 10 | 0x08 | 2 | entry_x | where you come in |
| SpawnRecord | 6 | 0x00 | 2 | world_x | the column in the level |
| SpawnRecord | 6 | 0x02 | 1 | type | which object to create |
| SpawnRecord | 6 | 0x03 | 1 | flags | what it reacts to |
| SpawnRecord | 6 | 0x04 | 1 | pos_x | the column inside the screen |
| SpawnRecord | 6 | 0x05 | 1 | pos_y | the fine position |
```

```figure
| title |
|---|
| the exit record |
```

## A pixel and a colour

```bits
| row | from | to | kind | label | note |
|---|---|---|---|---|---|
| pixel | 0 | 3 | index | the colour index | plane 0 low, plane 3 high |
| colour word | 0 | 2 | colour | red | 3 bits |
| colour word | 4 | 6 | colour | green | 3 bits |
| colour word | 8 | 10 | colour | blue | 3 bits |
```

```figure
| title |
|---|
| a pixel and a colour |
```

## The bonus countdown

```grid
| length | unit | step | major |
|---|---|---|---|
| 5000 | frames | 25 | 500 |
```

```signals
| row | lane | from | to | level | label | pitch | count |
|---|---|---|---|---|---|---|---|
| 1 | countdown | 100 | 125 | 1 | one tick every 25 frames | 25 | 196 |
| 2 | banked | 500 | 700 | 1 | banked | | |
```

```figure
| title | note |
|---|---|
| the bonus countdown | 200 steps of 25 frames |
```
""";

    const string ReadmeText = """
# A fixture of figures

The intro, and the chapter with [the figures](01-figures.md).
""";

    const string ManifestText = """
{
  "title": "A fixture of figures",
  "output": "figures-guide.html",
  "rendered": "2026-01-01"
}
""";

    static string BuildFixture(string root)
    {
        var utf8 = new UTF8Encoding(false);
        string directory = Path.Combine(root, "fixture");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "README.md"), ReadmeText, utf8);
        File.WriteAllText(Path.Combine(directory, "01-figures.md"), FiguresText, utf8);
        File.WriteAllText(Path.Combine(directory, "guide.json"), ManifestText, utf8);
        return directory;
    }

    static string RunCli(string[] arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments, writer);
        return writer.ToString().TrimEnd('\n', '\r');
    }

    static int Count(string text, string token)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }

    static List<string> Figures(string html)
    {
        var figures = new List<string>();
        int index = 0;
        while ((index = html.IndexOf("<figure class=\"guide-figure\">", index, StringComparison.Ordinal)) >= 0)
        {
            int close = html.IndexOf("</figure>", index, StringComparison.Ordinal);
            if (close < 0)
            {
                break;
            }

            figures.Add(html[index..close]);
            index = close + 9;
        }

        return figures;
    }

    static bool HasText(string svg, string text)
    {
        return svg.Contains(">" + FigureEsc(text) + "</text>", StringComparison.Ordinal);
    }

    static string FigureEsc(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    static double TextY(string svg, string text)
    {
        Match match = Regex.Match(svg, "<text x=\"[^\"]*\" y=\"([0-9.]+)\"[^>]*>" + Regex.Escape(FigureEsc(text)) + "</text>", RegexOptions.CultureInvariant);
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : double.NaN;
    }

    static double TextX(string svg, string text)
    {
        Match match = Regex.Match(svg, "<text x=\"([0-9.]+)\" y=\"[0-9.]+\"[^>]*>" + Regex.Escape(FigureEsc(text)) + "</text>", RegexOptions.CultureInvariant);
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : double.NaN;
    }

    // =========================================================================================
    // 1. the build
    // =========================================================================================

    static void TheBuild(string fixture)
    {
        Console.WriteLine("1. guide build — the figure counts of the fixture guide");

        string payload = RunCli(["guide", "build", fixture], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        bool counts = exitCode == 0
                      && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("figures").GetInt32() == 7
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("issues").GetArrayLength() == 0
                      && root.GetProperty("chapters").GetInt32() == 2;
        Check(counts, "build: 7 figures (map, chain, flow, bands, records, bits, timing), clean, exit 0, no issue", $"exit {exitCode}: {payload}");

        string html = File.ReadAllText(Path.Combine(fixture, "figures-guide.html"));
        Check(Figures(html).Count == 7
              && Count(html, "<svg ") == 7
              && !html.Contains("class=\"language-blocks\"", StringComparison.Ordinal)
              && !html.Contains("class=\"language-bands\"", StringComparison.Ordinal)
              && html.Contains("<p>The machine, in one picture.</p>", StringComparison.Ordinal),
            "the page carries 7 inline <svg> figures in a guide-figure card, no figure fence rendered as a code block, and the chapter's caption paragraph stays");
    }

    // =========================================================================================
    // 2. each figure read back from its render
    // =========================================================================================

    static void TheFiguresReadBack(string fixture)
    {
        Console.WriteLine("2. each figure read back from its render — the boxes, wires, labels and ruler against the rows");

        string html = File.ReadAllText(Path.Combine(fixture, "figures-guide.html"));
        List<string> figures = Figures(html);
        if (figures.Count != 7)
        {
            Check(false, "seven figures to read back", "found " + figures.Count.ToString(CultureInfo.InvariantCulture));
            return;
        }

        string map = figures[0];
        Check(map.Contains("ch-01-f1-a-bus", StringComparison.Ordinal)
              && map.Contains("ch-01-f1-a-video", StringComparison.Ordinal)
              && Count(map, "marker-end=\"url(#ch-01-f1-a-") == 2
              && Count(map, "rx=\"7\" fill=\"#f6f7f9\"") == 3
              && HasText(map, "68000") && HasText(map, "1 MB RAM") && HasText(map, "Shifter")
              && HasText(map, "the bus") && HasText(map, "pixels")
              && HasText(map, "the machine") && HasText(map, "three blocks")
              && HasText(map, "the CPU bus") && HasText(map, "the display fetch")
              && !map.Contains("href=", StringComparison.Ordinal)
              && !map.Contains("url(http", StringComparison.Ordinal)
              && !map.Contains("<image", StringComparison.Ordinal),
            "map: 3 boxes, 2 wires with their group markers (bus, video), the labels, the title and the legend — and no external reference");

        string chain = figures[1];
        double diskY = TextY(chain, "the disk");
        double unpackY = TextY(chain, "the unpacker");
        double gameY = TextY(chain, "the game");
        Check(Count(chain, "rx=\"7\" fill=\"#f6f7f9\"") == 3
              && Count(chain, "marker-end=\"url(#ch-01-f2-a-") == 2
              && diskY < unpackY && unpackY < gameY
              && HasText(chain, "read") && HasText(chain, "load") && HasText(chain, "the boot chain"),
            "chain: 3 boxes one column top to bottom (the disk -> the unpacker -> the game), 2 wires (storage, memory), labels and title",
            string.Format(CultureInfo.InvariantCulture, "ys {0:0.#} < {1:0.#} < {2:0.#}", diskY, unpackY, gameY));

        string flow = figures[2];
        Check(Count(flow, "rx=\"7\" fill=\"#f6f7f9\"") == 3
              && Count(flow, "marker-end=\"url(#ch-01-f3-a-") == 3
              && Count(flow, ">fire</text>") == 2
              && HasText(flow, "death")
              && HasText(flow, "the title") && HasText(flow, "the briefing") && HasText(flow, "the play loop")
              && HasText(flow, "a control step") && HasText(flow, "a state change"),
            "flow: 3 boxes in one row, 3 wires (two fire, one death back-edge), the legend names both groups");

        string bands = figures[3];
        Check(Count(bands, "stroke-width=\"0.7\"") == 3
              && HasText(bands, "$000000") && HasText(bands, "$010000") && HasText(bands, "$040000")
              && HasText(bands, "header") && HasText(bands, "the image") && HasText(bands, "workspace")
              && HasText(bands, "$00CB04\u2013$00CC04") && HasText(bands, "$063800\u2013$080000")
              && HasText(bands, "the body image"),
            "bands: 3 band bars to scale over the address axis, a $010000 ruler, the labels, the hex ranges and the title");

        string records = figures[4];
        Check(Count(records, "fill=\"#dfe8f2\"") + Count(records, "fill=\"#c6d7e8\"") == 9
              && HasText(records, "Exit") && HasText(records, "10 B")
              && HasText(records, "SpawnRecord") && HasText(records, "6 B")
              && HasText(records, "+00") && HasText(records, "+09") && HasText(records, "+05") && !HasText(records, "+0A")
              && HasText(records, "+0x00") && HasText(records, "+0x02") && HasText(records, "+0x03") && HasText(records, "+0x04")
              && HasText(records, "+0x08") && HasText(records, "+0x05")
              && HasText(records, "side") && HasText(records, "entry_x") && HasText(records, "where you come in")
              && HasText(records, "world_x") && HasText(records, "pos_y"),
            "records: two bars to scale (Exit, 10 B — 4 field cells; SpawnRecord, 6 B — 5 field cells), their byte rulers +00..+09 and +00..+05, the field tables at their offsets");
        Check(TextX(records, "SpawnRecord") == 24
              && TextX(records, "10 B") == 624 && TextX(records, "6 B") == 624
              && Count(records, "text-anchor=\"end\"") == 2
              && !records.Contains("x=\"121.6\"", StringComparison.Ordinal),
            "records header: the byte total is right-aligned at the bar's end (x 624, text-anchor end), clear of a long name — no width estimate beside the name (#650)",
            string.Format(CultureInfo.InvariantCulture, "name x {0:0.#}, totals x {1:0.#} and {2:0.#}", TextX(records, "SpawnRecord"), TextX(records, "10 B"), TextX(records, "6 B")));

        string bits = figures[5];
        Check(Count(bits, "stroke=\"#999999\"") == 22
              && Count(bits, "font-size=\"8.4\"") == 22
              && HasText(bits, "pixel") && HasText(bits, "colour word")
              && HasText(bits, "bits 0..3") && HasText(bits, "bits 8..10") && HasText(bits, "index") && HasText(bits, "colour")
              && HasText(bits, "the colour index \u2014 plane 0 low, plane 3 high"),
            "bits: two rows of 11 bit cells (bits 10..0), 22 bit numbers, the span table naming bits 0..3 and 8..10");

        string timing = figures[6];
        Check(Count(timing, "stroke-width=\"1.9\"") == 2
              && HasText(timing, "countdown") && HasText(timing, "banked")
              && HasText(timing, "0 frames") && HasText(timing, "500 frames") && HasText(timing, "5000 frames")
              && HasText(timing, "one tick every 25 frames")
              && HasText(timing, "5000 frames \u00b7 one step every 25 frames \u00b7 labelled every 500 frames")
              && HasText(timing, "the bonus countdown") && HasText(timing, "200 steps of 25 frames"),
            "timing: 2 lane waveforms, the lane labels, the ruler 0 / 500 / 5000 frames, the segment label and the axis caption");
    }

    // =========================================================================================
    // 3. determinism and the check on the page
    // =========================================================================================

    static void TheEnvelope(string fixture)
    {
        Console.WriteLine("3. the envelope — two builds byte-identical, the check clean with 7 <svg>");

        string page = Path.Combine(fixture, "figures-guide.html");
        string first = RunCli(["guide", "build", fixture], out _);
        byte[] firstBytes = File.ReadAllBytes(page);
        string second = RunCli(["guide", "build", fixture], out int exitCode);
        byte[] secondBytes = File.ReadAllBytes(page);
        Check(exitCode == 0 && firstBytes.AsSpan().SequenceEqual(secondBytes) && first == second,
            "two builds of the same guide are byte-identical (the SVG carries no clock and no host path)");

        string payload = RunCli(["guide", "check", fixture], out int checkExit);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        bool clean = checkExit == 0
                     && root.GetProperty("clean").GetBoolean()
                     && root.GetProperty("svgs").GetInt32() == 7
                     && root.GetProperty("failures").GetArrayLength() == 0;
        Check(clean, "guide check: clean, 7 svgs, no failure", payload);
    }

    // =========================================================================================
    // 4. one tiny fixture per failure class
    // =========================================================================================

    sealed record FailureCase(string Name, string Markdown, string Rule, string Needle);

    static readonly FailureCase[] FailureCases =
    [
        new("unknown-layout",
            "# T\n\n```blocks\n| id | title |\n|---|---|\n| a | one |\n```\n\n```edges\n| from | to | group |\n|---|---|---|\n| a | a | flow |\n```\n\n```layout\n| key | value |\n|---|---|\n| kind | grid |\n```\n",
            "figure-fence", "| kind | grid |"),
        new("missing-edges",
            "# T\n\n```blocks\n| id | title |\n|---|---|\n| a | one |\n| b | two |\n```\n",
            "figure-fence", "```blocks"),
        new("missing-column",
            "# T\n\n```blocks\n| id | detail |\n|---|---|\n| a | one |\n```\n\n```edges\n| from | to | group |\n|---|---|---|\n| a | a | flow |\n```\n",
            "figure-row", "| id | detail |"),
        new("not-a-number",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| many | frames | 25 |\n```\n\n```signals\n| row | lane | from | to | level |\n|---|---|---|---|---|\n| 1 | a | 0 | 25 | 1 |\n```\n",
            "figure-row", "| many | frames | 25 |"),
        new("edge-unknown-block",
            "# T\n\n```blocks\n| id | title |\n|---|---|\n| a | one |\n```\n\n```edges\n| from | to | group |\n|---|---|---|\n| a | ghost | flow |\n```\n",
            "figure-edge", "| a | ghost | flow |"),
        new("block-no-cell",
            "# T\n\n```blocks\n| id | title |\n|---|---|\n| a | one |\n| b | two |\n```\n\n```edges\n| from | to | group |\n|---|---|---|\n| a | b | flow |\n```\n\n```layout\n| key | value |\n|---|---|\n| kind | map |\n| a | 0 0 |\n```\n",
            "figure-cell", "| b | two |"),
        new("span-end-before-start",
            "# T\n\n```bands\n| start | end | what | kind |\n|---|---|---|---|\n| 0x1000 | 0x0F00 | backwards | ram |\n```\n",
            "figure-span", "| 0x1000 | 0x0F00 | backwards | ram |"),
        new("field-past-total",
            "# T\n\n```records\n| record | total | offset | size | field |\n|---|---|---|---|---|\n| Exit | 10 | 0x08 | 4 | next |\n```\n",
            "figure-span", "| Exit | 10 | 0x08 | 4 | next |"),
        new("signal-off-grid",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| 5000 | frames | 25 |\n```\n\n```signals\n| row | lane | from | to | level |\n|---|---|---|---|---|\n| 1 | a | 10 | 25 | 1 |\n```\n",
            "figure-signal", "| 1 | a | 10 | 25 | 1 |"),
        new("two-lanes-one-row",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| 100 | frames | 1 |\n```\n\n```signals\n| row | lane | from | to | level |\n|---|---|---|---|---|\n| 1 | a | 0 | 10 | 1 |\n| 1 | b | 20 | 30 | 1 |\n```\n",
            "figure-signal", "| 1 | b | 20 | 30 | 1 |"),
        new("signal-overlap",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| 100 | frames | 1 |\n```\n\n```signals\n| row | lane | from | to | level |\n|---|---|---|---|---|\n| 1 | a | 0 | 40 | 1 |\n| 1 | a | 20 | 60 | 1 |\n```\n",
            "figure-signal", "| 1 | a | 20 | 60 | 1 |"),
        new("repeat-past-line",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| 100 | frames | 1 |\n```\n\n```signals\n| row | lane | from | to | level | pitch | count |\n|---|---|---|---|---|---|---|\n| 1 | a | 0 | 5 | 1 | 10 | 20 |\n```\n",
            "figure-signal", "| 1 | a | 0 | 5 | 1 | 10 | 20 |"),
        new("label-no-place",
            "# T\n\n```blocks\n| id | title |\n|---|---|\n| a | one |\n| b | two |\n```\n\n```edges\n| from | to | group | label |\n|---|---|---|---|\n| a | b | flow | the first long label of many |\n| a | b | flow | the second long label here |\n| a | b | flow | the third long label here |\n| a | b | flow | the fourth long label here |\n| a | b | flow | the fifth long label here |\n| a | b | flow | the sixth long label here |\n| a | b | flow | the seventh long label |\n| a | b | flow | the eighth long label |\n```\n\n```layout\n| key | value |\n|---|---|\n| kind | map |\n| a | 0 0 |\n| b | 1 0 |\n```\n",
            "figure-geometry", "| a | b | flow | the eighth long label |"),
        new("timing-label-collision",
            "# T\n\n```grid\n| length | unit | step |\n|---|---|---|\n| 5000 | frames | 25 |\n```\n\n```signals\n| row | lane | from | to | level | label |\n|---|---|---|---|---|---|\n| 1 | a | 0 | 25 | 1 | one tick every twenty frames |\n| 1 | a | 25 | 50 | 1 | another tick every twenty |\n```\n",
            "figure-geometry", "| 1 | a | 25 | 50 | 1 | another tick every twenty |"),
    ];

    static int LineOf(string markdown, string needle)
    {
        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            if (lines[index].Trim() == needle.Trim())
            {
                return index + 1;
            }
        }

        return -1;
    }

    static void TheFailureFixtures(string root)
    {
        Console.WriteLine("4. the failure fixtures — one tiny guide per class, each failing the build for its own reason");

        var utf8 = new UTF8Encoding(false);
        foreach (FailureCase failure in FailureCases)
        {
            string directory = Path.Combine(root, "fail-" + failure.Name);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "README.md"), failure.Markdown, utf8);
            string payload = RunCli(["guide", "build", directory], out int exitCode);
            using JsonDocument document = JsonDocument.Parse(payload);
            JsonElement element = document.RootElement;
            int line = LineOf(failure.Markdown, failure.Needle);
            var rows = new List<string>();
            bool hit = false;
            foreach (JsonElement issue in element.GetProperty("issues").EnumerateArray())
            {
                string rule = issue.GetProperty("rule").GetString() ?? string.Empty;
                string file = issue.GetProperty("file").GetString() ?? string.Empty;
                string token = issue.GetProperty("token").GetString() ?? string.Empty;
                string detail = issue.GetProperty("detail").GetString() ?? string.Empty;
                rows.Add(rule + "|" + token + "|" + detail);
                if (rule == failure.Rule
                    && file == "README.md"
                    && detail.StartsWith("line " + line.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                {
                    hit = true;
                }
            }

            Check(exitCode == 1
                  && element.GetProperty("ok").GetBoolean()
                  && !element.GetProperty("clean").GetBoolean()
                  && element.GetProperty("figures").GetInt32() == 0
                  && hit,
                failure.Name + ": exits 1, the figure is not drawn, " + failure.Rule + " names README.md line " +
                line.ToString(CultureInfo.InvariantCulture),
                "exit " + exitCode.ToString(CultureInfo.InvariantCulture) + ": " + string.Join("; ", rows));
        }
    }

    // =========================================================================================
    // 5. the check's own rules, red
    // =========================================================================================

    static void TheCheckIsRed(string fixture, string root)
    {
        Console.WriteLine("5. each check rule red on a broken copy of the page");

        string html = File.ReadAllText(Path.Combine(fixture, "figures-guide.html"));
        int svgEnd = html.IndexOf("</svg>", StringComparison.Ordinal);
        string withImage = html[..svgEnd] + "<image href=\"https://example.test/x.png\"/>" + html[svgEnd..];
        RedPage(root, "svg-image.html", withImage, "svg-external", "<image>");

        int svgStart = html.IndexOf("<svg ", StringComparison.Ordinal);
        string withFont = html[..svgStart] + "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><style>@font-face{font-family:x;src:url(https://example.test/f.woff)}</style></svg>" + html[svgStart..];
        RedPage(root, "svg-font.html", withFont, "svg-external", "@font-face");

        RedPage(root, "fence-code.html",
            html.Replace("<p>The machine, in one picture.</p>", "<pre class=\"codeblock\"><code class=\"language-blocks\">| id | title |\n</code></pre>", StringComparison.Ordinal),
            "figure-unexpanded", "language-blocks");

        RedPage(root, "fence-text.html",
            html.Replace("<p>The machine, in one picture.</p>", "```bands\n| start | end | what | kind |\n```", StringComparison.Ordinal),
            "figure-unexpanded", "```bands");

        // a figure's <text> is visible text: the banned-token list reads a label
        string banned = Path.Combine(root, "banned-figure");
        Directory.CreateDirectory(banned);
        File.Copy(Path.Combine(fixture, "figures-guide.html"), Path.Combine(banned, "figures-guide.html"), true);
        File.WriteAllText(Path.Combine(banned, "banned-tokens.txt"), "\\bthe bus\\b\nzzz-never-present\n", new UTF8Encoding(false));
        string bannedPayload = RunCli(["guide", "check", banned], out int bannedExit);
        using JsonDocument bannedDocument = JsonDocument.Parse(bannedPayload);
        JsonElement bannedRoot = bannedDocument.RootElement;
        var bannedRows = new List<string>();
        bool labelHit = false;
        foreach (JsonElement failure in bannedRoot.GetProperty("failures").EnumerateArray())
        {
            string rule = failure.GetProperty("rule").GetString() ?? string.Empty;
            string token = failure.GetProperty("token").GetString() ?? string.Empty;
            bannedRows.Add(rule + "|" + token);
            if (rule == "banned-token" && token == "the bus")
            {
                labelHit = true;
            }
        }

        Check(bannedExit == 1
              && bannedRoot.GetProperty("bannedRules").GetInt32() == 2
              && bannedRoot.GetProperty("bannedTokens").GetInt32() == 1
              && labelHit,
            "a banned-token rule reads a figure's own label (`the bus` in the map's SVG <text>): banned-token, exit 1",
            "exit " + bannedExit.ToString(CultureInfo.InvariantCulture) + ": " + string.Join("; ", bannedRows));
    }

    static void RedPage(string root, string name, string html, string rule, string token)
    {
        string directory = Path.Combine(root, "red-" + Path.GetFileNameWithoutExtension(name));
        Directory.CreateDirectory(directory);
        string page = Path.Combine(directory, name);
        File.WriteAllText(page, html, new UTF8Encoding(false));
        string payload = RunCli(["guide", "check", page], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement element = document.RootElement;
        var rows = new List<string>();
        bool hit = false;
        foreach (JsonElement failure in element.GetProperty("failures").EnumerateArray())
        {
            string gotRule = failure.GetProperty("rule").GetString() ?? string.Empty;
            string gotToken = failure.GetProperty("token").GetString() ?? string.Empty;
            rows.Add(gotRule + "|" + gotToken);
            if (gotRule == rule && gotToken.Contains(token, StringComparison.Ordinal))
            {
                hit = true;
            }
        }

        Check(exitCode == 1 && !element.GetProperty("clean").GetBoolean() && hit,
            name + ": " + rule + " names its token, exit 1",
            "exit " + exitCode.ToString(CultureInfo.InvariantCulture) + ": " + string.Join("; ", rows));
    }
}
