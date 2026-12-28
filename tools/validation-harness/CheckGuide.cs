// ============================================================================================
// check-guide — #565: the self-contained book builder and its checker, from the tree.
//
// Literal fixtures only, built under the temp directory: a three-file guide (README.md, a
// 00-manual.md, a 01-game.md) with one of everything the book uses — a link to a sibling chapter,
// a nested list, a pipe table, a fenced code block, an image with `{: .m }`, an `::audio` directive,
// a raw `<audio>` player, a `dl-file` download, a `sw-grid` palette placeholder, a hex address span,
// a constant and a citation — and its assets (a 70-byte PNG, an ID3-headed MP3, an SNDH-headed file)
// beside a guide.json manifest:
//   1. build: the counts (2 files, 3 chapters, 1 image, 2 players — a raw <audio> and an ::audio
//      directive — 1 download, 1 palette and 16 chips, 2 directives, 1 address span, 1 citation), exit 0, and the page's shape — chapter links mapped to
//      anchors, the heading ids, the code classes, the code block left unclassified, the palette
//      filled from the manifest's words, the nested list inside its item and not inside a <p>;
//   2. determinism: two builds are byte-identical, and no host path rides in the payload;
//   3. the check on the built page: exit 0, clean, the hrefs/anchors/ids/srcs/data-URIs counts and
//      the decode statement (structural, no browser);
//   4. each rule red on a broken copy of the page: a `.md` href, a dead anchor, an external image,
//      a truncated data URI, a non-inline src, an empty palette, an unexpanded directive, a list
//      collapsed inside a paragraph, and a banned-token match plus a malformed rule;
//   5. build refusals: a missing asset fails the build; an external link is printed as text and
//      leaves the build clean; `--out` writes the page elsewhere; a guide with no built page is a
//      named refusal.
//
// And #564 in the same file: `guide maps` over a two-level fixture scene (level 0 = three screens in
// a chain with no conflict, level 1 = two screens with a self-edge and a back edge, level 2 = the
// epilogue with screens null) and five 256 × 32 solid RGB screen images —
//   7. the build: 2 levels, 6 files, the envelope's counts, the epilogue skipped;
//   8. the layout JSON: the rects from the stitch rule, 7 markers a level with the positions
//      recomputed from the exit table, level 1's self and back connectors labelled;
//   9. the PNG: bounds = size, interior pixel = the screen's colour, edge pixel = the line colour,
//      marker point = the glyph colour; the SVG: the PNG embedded, the labels, the connectors, no
//      http but the namespace, no host path; two runs byte-identical;
//  10. the refusals: a missing image (and no file written), a wrong-size image, a truncated PNG,
//      an exit outside the level, a screen that does not place, an indexed PNG, a missing key or
//      directory and a missing option — each `ok:false`, exit 1.
// ============================================================================================

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Guide;

namespace TheST.Harness;

internal static class GuideChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-guide — #565: guide build and guide check, the self-contained book in the tree");
        Console.WriteLine();

        string root = Path.Combine(Path.GetTempPath(), "guide-565-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(root);
        try
        {
            Fixture fixture = BuildFixture(root);

            TheBuild(fixture);
            Console.WriteLine();
            ThePageShape(fixture);
            Console.WriteLine();
            TheEnvelope(fixture);
            Console.WriteLine();
            TheCheckPasses(fixture);
            Console.WriteLine();
            TheCheckIsRed(fixture);
            Console.WriteLine();
            TheRefusals(fixture);
            Console.WriteLine();
            TheMaps(root);
            Console.WriteLine();
            TheMapLayers(root);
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
            Console.WriteLine("check-guide PASS");
            return 0;
        }

        Console.WriteLine($"check-guide FAIL — {_failures} failing");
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
        public required string Directory { get; init; }

        public required string Page { get; init; }

        public required string Broken { get; init; }

        public required string CleanPage { get; init; }
    }

    const string ReadmeText = """
# A fixture book

An intro with a link to [the manual](00-manual.md), and the rules of the book.

## The rules

- a **bold** rule with an address `0x00012345`, a constant `0x12` and a citation `0x03DB1A = 0xFF`
""";

    const string ManualText = """
# The one-page manual

![one](img/one.png){: .m }

| key | what |
|---|---|
| `A` | the first |

1. one
   - nested a
   - nested b
2. two

```c
void f(void) { *(u8*)0x00012345 = 0; }
```

A raw player below:

<audio controls preload="metadata" src="audio/one.mp3"></audio>

The engine, to download: <a class="dl-file" href="audio/one.sndh" download>one.sndh</a>

<p class="palette-title">The fixture palette — the <code>pal</code> table</p>
<div class="sw-grid" id="pal-1"></div>
""";

    const string GameText = """
# 1 — The game

Back to [the manual](00-manual.md), or to [the first section](#ch-01-s1).

## Starting

### The first sub

The text of the first sub-section.

A directive in the middle:

::map{level=1 src=img/map_one.svg width=64 height=48 caption="A fixture map"}

::map{level=2 src=img/map_one.svg width=64 height=48 caption="A fixture map, repeated"}

::audio{src=audio/one.mp3}
""";

    const string ManifestText = """
{
  "title": "A fixture book",
  "output": "fixture-guide.html",
  "rendered": "2026-01-01",
  "brand": { "mark": "FB", "name": "A fixture book", "tag": "for the builder's rows" },
  "kicker": "a fixture",
  "titleHtml": "A fixture <span>book</span>",
  "lede": "Three files and one of everything.",
  "badges": [
    { "count": "{files}", "text": "files" },
    { "count": "{chapters}", "text": "chapters" },
    { "count": "{audio}", "text": "players" },
    { "count": "0", "text": "unresolved names", "class": "g" }
  ],
  "metaHtml": "A <em>(static)</em> fixture.",
  "sidebar": [
    "{files} files · {lines} lines",
    "Rendered {rendered}."
  ],
  "footerHtml": "<b>A fixture book</b>.",
  "palettes": {
    "pal-1": ["0000", "0600", "0533", "0743", "0111", "0025", "0036", "0120",
              "0231", "0210", "0420", "0630", "0222", "0333", "0444", "0555"]
  }
}
""";

    const string PngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    static readonly byte[] Mp3 = Encoding.ASCII.GetBytes("ID3\u0004\u0000\u0000\u0000\u0000\u0000\u0000").Concat(Enumerable.Repeat((byte)0x55, 16)).ToArray();

    static readonly byte[] Sndh = Encoding.ASCII.GetBytes("`\u0000\u0000\u00ecSNDHTITL\u0000\u0000\u0000\u000fone").Concat(Enumerable.Repeat((byte)0x00, 8)).ToArray();

    const string SvgText = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"64\" height=\"48\" viewBox=\"0 0 64 48\"><rect width=\"64\" height=\"48\" fill=\"#102030\"/></svg>\n";

    static Fixture BuildFixture(string root)
    {
        var utf8 = new UTF8Encoding(false);
        string directory = Path.Combine(root, "fixture");
        Directory.CreateDirectory(Path.Combine(directory, "img"));
        Directory.CreateDirectory(Path.Combine(directory, "audio"));
        File.WriteAllText(Path.Combine(directory, "README.md"), ReadmeText, utf8);
        File.WriteAllText(Path.Combine(directory, "00-manual.md"), ManualText, utf8);
        File.WriteAllText(Path.Combine(directory, "01-game.md"), GameText, utf8);
        File.WriteAllText(Path.Combine(directory, "guide.json"), ManifestText, utf8);
        File.WriteAllBytes(Path.Combine(directory, "img", "one.png"), Convert.FromBase64String(PngBase64));
        File.WriteAllText(Path.Combine(directory, "img", "map_one.svg"), SvgText, utf8);
        File.WriteAllBytes(Path.Combine(directory, "audio", "one.mp3"), Mp3);
        File.WriteAllBytes(Path.Combine(directory, "audio", "one.sndh"), Sndh);

        // an asset the markdown never names: the builder must leave it alone, not fail on it
        File.WriteAllText(Path.Combine(directory, "audio", "catalogue.json"), "{}\n", utf8);

        string broken = Path.Combine(root, "broken");
        Directory.CreateDirectory(broken);

        string clean = Path.Combine(root, "clean");
        Directory.CreateDirectory(clean);

        return new Fixture
        {
            Directory = directory,
            Page = Path.Combine(directory, "fixture-guide.html"),
            Broken = broken,
            CleanPage = clean
        };
    }

    static string RunCli(string[] arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments, writer);
        return writer.ToString().TrimEnd('\n', '\r');
    }

    // =========================================================================================
    // 1. the build — the counts
    // =========================================================================================

    static void TheBuild(Fixture fixture)
    {
        Console.WriteLine("1. guide build — the counts of a three-file fixture guide");

        string payload = RunCli(["guide", "build", fixture.Directory], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;

        // README.md (3 lines) and 00-manual.md / 01-game.md are the three chapters; the intro's
        // heading is not printed, so it is not a "file" of the count (2 files, and their lines).
        bool counts = exitCode == 0
                      && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("verb").GetString() == "guide"
                      && root.GetProperty("command").GetString() == "build"
                      && root.GetProperty("file").GetString() == "fixture-guide.html"
                      && root.GetProperty("files").GetInt32() == 2
                      && root.GetProperty("chapters").GetInt32() == 3
                      && root.GetProperty("images").GetInt32() == 1
                      && root.GetProperty("audioPlayers").GetInt32() == 2
                      && root.GetProperty("downloads").GetInt32() == 1
                      && root.GetProperty("palettes").GetInt32() == 1
                      && root.GetProperty("paletteCells").GetInt32() == 16
                      && root.GetProperty("directives").GetInt32() == 3
                      && root.GetProperty("addressSpans").GetInt32() == 1
                      && root.GetProperty("citationSpans").GetInt32() == 1
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("issues").GetArrayLength() == 0;
        Check(counts,
            "build: 2 files, 3 chapters, 1 image, 2 players, 1 download, 1 palette with 16 chips, 3 directives, 1 address span, 1 citation, clean, exit 0",
            $"exit {exitCode}: {payload}");

        bool assets = root.GetProperty("assets").GetInt32() == 4
                      && root.GetProperty("bytes").GetInt64() > 0
                      && root.GetProperty("sha256").GetString()!.Length == 64
                      && File.Exists(fixture.Page);
        Check(assets, "build: the four referenced assets inlined (an image, a player, a download, the map's SVG; the unnamed catalogue is left alone), the page written, its sha256 recorded");
    }

    // =========================================================================================
    // 2. the page's shape
    // =========================================================================================

    static void ThePageShape(Fixture fixture)
    {
        Console.WriteLine("2. the page's shape — anchors, ids, code classes, the palette, the nested list");

        string html = File.ReadAllText(fixture.Page);

        Check(!html.Contains("href=\"00-manual.md\"", StringComparison.Ordinal)
              && !html.Contains("href=\"01-game.md\"", StringComparison.Ordinal)
              && html.Contains("to <a href=\"#manual\">the manual</a>, and the rules of the book", StringComparison.Ordinal)
              && html.Contains("Back to <a href=\"#manual\">the manual</a>, or to <a href=\"#ch-01-s1\">the first section</a>", StringComparison.Ordinal),
            "chapter links become in-page anchors: 00-manual.md -> #manual (twice), #ch-01-s1 kept");

        Check(html.Contains("<section class=\"chapter\" id=\"about\">", StringComparison.Ordinal)
              && html.Contains("<h1 id=\"manual\">The one-page manual</h1>", StringComparison.Ordinal)
              && html.Contains("<h2 id=\"about-s1\">The rules</h2>", StringComparison.Ordinal)
              && html.Contains("<h2 id=\"ch-01-s1\">Starting</h2>", StringComparison.Ordinal)
              && html.Contains("<h3 id=\"ch-01-s1-1\">The first sub</h3>", StringComparison.Ordinal)
              && !html.Contains("<h1 id=\"about\">", StringComparison.Ordinal),
            "ids: #about (README's h1 not printed), #manual, #about-s1, #ch-01-s1, #ch-01-s1-1");

        int lines = File.ReadAllText(Path.Combine(fixture.Directory, "00-manual.md")).Count(c => c == '\n')
                    + File.ReadAllText(Path.Combine(fixture.Directory, "01-game.md")).Count(c => c == '\n');
        Check(html.Contains("<li class=\"nav-item\"><a href=\"#about\" class=\"nav-link\"><span class=\"nav-k\">Intro</span>About this guide</a><ul class=\"nav-subs\"><li><a href=\"#about-s1\" class=\"nav-sub\">The rules</a></li></ul></li>", StringComparison.Ordinal)
              && html.Contains("<li class=\"nav-item\"><a href=\"#manual\" class=\"nav-link\"><span class=\"nav-k\">Manual</span>The one-page manual</a></li>", StringComparison.Ordinal)
              && html.Contains("<li class=\"nav-item\"><a href=\"#ch-01\" class=\"nav-link\"><span class=\"nav-k\">Chapter 1</span>1 — The game</a><ul class=\"nav-subs\"><li><a href=\"#ch-01-s1\" class=\"nav-sub\">Starting</a></li></ul></li>", StringComparison.Ordinal)
              && html.Contains($"2 files · {lines} lines", StringComparison.Ordinal)
              && html.Contains("<span class=\"badge\"><b>2</b> files</span>", StringComparison.Ordinal)
              && html.Contains("<span class=\"badge\"><b>3</b> chapters</span>", StringComparison.Ordinal)
              && html.Contains("<span class=\"badge\"><b>2</b> players</span>", StringComparison.Ordinal)
              && html.Contains("<span class=\"badge g\"><b>0</b> unresolved names</span>", StringComparison.Ordinal),
            "the sidebar: derived chapter list (intro/manual/01-game), kickers, the h2 subs, the placeholder counts filled",
            $"expected 2 files · {lines} lines");

        Check(html.Contains("<code class=\"code addr\">0x00012345</code>", StringComparison.Ordinal)
              && html.Contains("<code class=\"code\">0x12</code>", StringComparison.Ordinal)
              && html.Contains("<code class=\"code cite\">0x03DB1A = 0xFF</code>", StringComparison.Ordinal),
            "code spans: 8 hex digits is code addr, 2 is a plain constant, `0x… = 0x…` is code cite");

        int fence = html.IndexOf("<pre class=\"codeblock\"><code class=\"language-c\">", StringComparison.Ordinal);
        string fenced = fence >= 0 ? html[fence..html.IndexOf("</code></pre>", fence, StringComparison.Ordinal)] : string.Empty;
        Check(fence >= 0
              && fenced.Contains("void f(void) { *(u8*)0x00012345 = 0; }", StringComparison.Ordinal)
              && !fenced.Contains("<code class=\"code addr\">", StringComparison.Ordinal),
            "a fenced block is left plain: the 0x00012345 inside it is not wrapped in a code addr span");

        Check(html.Contains("<img alt=\"one\" class=\"m\" src=\"data:image/png;base64,", StringComparison.Ordinal)
              && html.Contains("<audio controls preload=\"metadata\" data-asset=\"audio/one.mp3\" src=\"data:audio/mpeg;base64,", StringComparison.Ordinal)
              && html.Contains("<a class=\"dl-file\" href=\"data:application/octet-stream;base64,", StringComparison.Ordinal)
              && html.Contains("download>one.sndh</a>", StringComparison.Ordinal)
              && html.Contains("<p><audio controls preload=\"metadata\" data-asset=\"audio/one.mp3\"></audio></p>", StringComparison.Ordinal),
            "assets inlined: the image as image/png, the raw player as audio/mpeg (its first occurrence, keeping the data URI), the download as octet-stream (SNDH), preload=metadata kept; the ::audio repeat carries data-asset alone");

        Check(html.Contains("<div class=\"sw-grid\" id=\"pal-1\"><div class=\"sw\"><span class=\"chip\" style=\"background:#000000\"></span><b>0</b><small>$000</small></div>", StringComparison.Ordinal)
              && html.Contains("<span class=\"chip\" style=\"background:#cc0000\"></span><b>1</b><small>$600</small></div>", StringComparison.Ordinal)
              && html.Contains("<span class=\"chip\" style=\"background:#aaaaaa\"></span><b>15</b><small>$555</small></div></div>", StringComparison.Ordinal),
            "the palette placeholder is filled from the manifest's 16 words: $600 -> #cc0000, $555 -> #aaaaaa, the id kept");

        Check(html.Contains("<p class=\"palette-title\">The fixture palette — the <code class=\"code\">pal</code> table</p>", StringComparison.Ordinal)
              && html.Contains("<div class=\"table-wrap\"><table>", StringComparison.Ordinal)
              && html.Contains("<th>key</th>", StringComparison.Ordinal)
              && html.Contains("<td><code class=\"code\">A</code></td>", StringComparison.Ordinal),
            "raw html passthrough keeps its line and its bare <code> gets the class; a pipe table is wrapped in the scroll div");

        Check(html.Contains("<ol>\n<li>one<ul>\n<li>nested a</li>\n<li>nested b</li>\n</ul>\n</li>\n<li>two</li>\n</ol>", StringComparison.Ordinal),
            "an ordered list's nested list sits inside its item (four-space indentation), not collapsed into the paragraph");

        Check(html.Contains("<figure class=\"guide-map\" data-level=\"1\">\n<button type=\"button\" class=\"guide-map-open\" aria-label=\"Open the map at 1:1 — 64 × 48 pixels\"><img data-asset=\"img/map_one.svg\" src=\"data:image/svg+xml;base64,", StringComparison.Ordinal)
              && html.Contains("alt=\"A fixture map\" width=\"64\" height=\"48\"></button>", StringComparison.Ordinal)
              && html.Contains("<button type=\"button\" class=\"guide-map-close\" aria-label=\"Close the map\">Close the map</button>", StringComparison.Ordinal)
              && html.Contains("<span class=\"guide-map-hint\">click the map to open it at 1:1 — 64 × 48 pixels</span>", StringComparison.Ordinal)
              && html.Contains("<figcaption>A fixture map</figcaption>", StringComparison.Ordinal)
              && html.Contains("<p><audio controls preload=\"metadata\" data-asset=\"audio/one.mp3\"></audio></p>", StringComparison.Ordinal),
            "directives: ::map{level src width height caption} becomes a guide-map figure (the open button's one <img> carries the inlined SVG, the close button, the hint, the caption); ::audio{src=…} a preload=metadata player");

        int svgUris = 0;
        int svgAt = 0;
        while ((svgAt = html.IndexOf("data:image/svg+xml;base64,", svgAt, StringComparison.Ordinal)) >= 0)
        {
            svgUris++;
            svgAt += 5;
        }

        int assetRefs = 0;
        int assetAt = 0;
        while ((assetAt = html.IndexOf("data-asset=\"img/map_one.svg\"", assetAt, StringComparison.Ordinal)) >= 0)
        {
            assetRefs++;
            assetAt += 5;
        }

        Check(svgUris == 1
              && assetRefs == 2
              && html.Contains("<img data-asset=\"img/map_one.svg\" alt=\"A fixture map, repeated\" width=\"64\" height=\"48\">", StringComparison.Ordinal)
              && html.Contains("var assets = {};", StringComparison.Ordinal)
              && html.Contains("el.setAttribute(el.tagName === 'A' ? 'href' : 'src', assets[key]);", StringComparison.Ordinal),
            "a file named twice is inlined once: one SVG data URI, two data-asset references (the second with no src), the page script's map fills it");

        Check(html.Contains("<title>A fixture book</title>", StringComparison.Ordinal)
              && html.Contains("<h1 class=\"title\">A fixture <span>book</span></h1>", StringComparison.Ordinal)
              && html.Contains("Rendered 2026-01-01.", StringComparison.Ordinal)
              && html.Contains("a.download = 'fixture-guide.html';", StringComparison.Ordinal),
            "the chrome: title, hero, the manifest's date, the download name from the manifest's output");
    }

    // =========================================================================================
    // 3. the envelope — determinism, no host path, --out
    // =========================================================================================

    static void TheEnvelope(Fixture fixture)
    {
        Console.WriteLine("3. the envelope — two builds byte-identical, no host path, --out");

        string first = RunCli(["guide", "build", fixture.Directory], out _);
        byte[] firstBytes = File.ReadAllBytes(fixture.Page);
        string second = RunCli(["guide", "build", fixture.Directory], out int exitCode);
        byte[] secondBytes = File.ReadAllBytes(fixture.Page);
        Check(exitCode == 0 && firstBytes.AsSpan().SequenceEqual(secondBytes) && first == second,
            "two builds of the same guide are byte-identical (no clock, no host path)");

        Check(!first.Contains(fixture.Directory, StringComparison.OrdinalIgnoreCase)
              && !first.Contains(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)
              && !second.Contains(fixture.Directory, StringComparison.OrdinalIgnoreCase),
            "the payload carries no host path");

        string elsewhere = Path.Combine(fixture.CleanPage, "elsewhere.html");
        string payload = RunCli(["guide", "build", fixture.Directory, "--out", elsewhere], out int outExit);
        Check(outExit == 0 && File.Exists(elsewhere)
              && payload.Contains("\"file\":\"elsewhere.html\"", StringComparison.Ordinal)
              && File.ReadAllText(elsewhere).Contains("a.download = 'fixture-guide.html';", StringComparison.Ordinal),
            "--out writes the page where it is told and the download name stays the manifest's");

        string missing = RunCli(["guide", "build", Path.Combine(Path.GetDirectoryName(fixture.Directory)!, "no-such-guide")], out int missingExit);
        Check(missingExit == 1 && missing.Contains("\"ok\":false", StringComparison.Ordinal)
              && missing.Contains("guide directory not found", StringComparison.Ordinal),
            "a missing guide directory is a named refusal, exit 1");
    }

    // =========================================================================================
    // 4. the check on the built page
    // =========================================================================================

    static void TheCheckPasses(Fixture fixture)
    {
        Console.WriteLine("4. guide check on the built page — clean, the counts, the decode statement");

        string payload = RunCli(["guide", "check", fixture.Directory], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;

        bool counts = exitCode == 0
                      && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("verb").GetString() == "guide"
                      && root.GetProperty("command").GetString() == "check"
                      && root.GetProperty("file").GetString() == "fixture-guide.html"
                      && root.GetProperty("hrefs").GetInt32() == root.GetProperty("anchors").GetInt32() + 1
                      && root.GetProperty("anchors").GetInt32() >= 5
                      && root.GetProperty("external").GetInt32() == 0
                      && root.GetProperty("srcs").GetInt32() == 3
                      && root.GetProperty("dataUris").GetInt32() == 4
                      && root.GetProperty("palettes").GetInt32() == 1
                      && root.GetProperty("paletteCells").GetInt32() == 16
                      && root.GetProperty("collapsedLists").GetInt32() == 0
                      && root.GetProperty("bannedRules").GetInt32() == 0
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("failures").GetArrayLength() == 0;
        Check(counts,
            "check: every href is an anchor that resolves or the one data URI download, 3 srcs (an image, a player, the first map's SVG — the repeats are data-asset references), 4 data URIs decoded, 1 palette / 16 chips, clean, exit 0",
            $"exit {exitCode}: {payload}");

        string decode = root.GetProperty("decode").GetString() ?? string.Empty;
        Check(decode.Contains("structurally", StringComparison.Ordinal) && decode.Contains("no headless browser", StringComparison.Ordinal),
            "the check says what it measured: a structural decode, no headless browser ran", decode);

        // the same page named directly is checked the same way
        string direct = RunCli(["guide", "check", fixture.Page], out int directExit);
        Check(directExit == 0 && direct.Contains("\"clean\":true", StringComparison.Ordinal),
            "guide check accepts the page file itself as well as the guide directory");
    }

    // =========================================================================================
    // 5. each rule red
    // =========================================================================================

    static void TheCheckIsRed(Fixture fixture)
    {
        Console.WriteLine("5. each rule red — a broken copy of the built page, one defect at a time");

        string page = File.ReadAllText(fixture.Page);

        Red(fixture, "md-link.html", page.Replace("<a href=\"#manual\">the manual</a>", "<a href=\"00-manual.md\">the manual</a>", StringComparison.Ordinal),
            "href-off-page", "00-manual.md");

        Red(fixture, "dead-anchor.html", page.Replace("href=\"#ch-01-s1\"", "href=\"#no-such-id\"", StringComparison.Ordinal),
            "dead-anchor", "#no-such-id");

        Red(fixture, "external-image.html", page.Replace("src=\"data:image/png;base64,", "src=\"https://example.test/x.png\" data-x=\"", StringComparison.Ordinal),
            "external-url", "https://example.test/x.png");

        string imageStart = "src=\"data:image/png;base64,";
        int at = page.IndexOf(imageStart, StringComparison.Ordinal);
        int payloadEnd = page.IndexOf('"', at + imageStart.Length);
        string truncated = page[..(at + imageStart.Length)] + "iVBORw0KGgoAAAANSUhEU" + page[payloadEnd..];
        Red(fixture, "truncated.html", truncated, "data-uri-bad", "data:image/png;base64");

        Red(fixture, "src-relative.html", page.Replace(imageStart, "src=\"img/one.png\" data-x=\"", StringComparison.Ordinal),
            "src-not-inline", "img/one.png");

        int grid = page.IndexOf("<div class=\"sw-grid\" id=\"pal-1\">", StringComparison.Ordinal);
        int gridEnd = page.IndexOf("</div></div>\n", grid, StringComparison.Ordinal);
        string emptied = page[..grid] + "<div class=\"sw-grid\" id=\"pal-1\"></div>" + page[(gridEnd + "</div></div>\n".Length)..];
        Red(fixture, "palette-empty.html", emptied, "palette-empty", "#pal-1");

        // a deduped reference whose first occurrence lost its data URI: the key is left unbound
        string firstAsset = "data-asset=\"img/map_one.svg\" src=\"";
        int assetAt = page.IndexOf(firstAsset, StringComparison.Ordinal);
        int srcEnd = assetAt >= 0 ? page.IndexOf('"', assetAt + firstAsset.Length) : -1;
        string unbound = srcEnd < 0
            ? page
            : page[..assetAt] + "data-asset=\"img/map_one.svg\"" + page[(srcEnd + 1)..];
        Red(fixture, "asset-unbound.html", unbound, "asset-unbound", "img/map_one.svg");

        Red(fixture, "directive.html", page.Replace("<p>The text of the first sub-section.</p>", "<p>The text.</p>\n<p>::overlay{type=masks}</p>", StringComparison.Ordinal),
            "directive-unexpanded", "::overlay{type=masks}");

        int aboutSection = page.IndexOf("<section class=\"chapter\" id=\"about\">", StringComparison.Ordinal);
        int firstParagraphEnd = page.IndexOf("</p>\n", aboutSection, StringComparison.Ordinal);
        string collapsed = page[..firstParagraphEnd] + "<ul><li>x</li></ul>" + page[firstParagraphEnd..];
        Red(fixture, "collapsed.html", collapsed, "collapsed-list", "<p>An intro with a link");

        // the banned-token list: one rule that matches the prose, one that does not, and one malformed
        string bannedDirectory = Path.Combine(Path.GetDirectoryName(fixture.Directory)!, "banned");
        Directory.CreateDirectory(bannedDirectory);
        File.Copy(fixture.Page, Path.Combine(bannedDirectory, "fixture-guide.html"), true);
        File.WriteAllText(Path.Combine(bannedDirectory, "banned-tokens.txt"),
            "# the fixture's list\n" + "\\bfixture\\b\n" + "zzz-never-present\n" + "(unclosed\n", new UTF8Encoding(false));
        string bannedPayload = RunCli(["guide", "check", bannedDirectory], out int bannedExit);
        using JsonDocument bannedDocument = JsonDocument.Parse(bannedPayload);
        JsonElement bannedRoot = bannedDocument.RootElement;
        var rules = new List<string>();
        foreach (JsonElement failure in bannedRoot.GetProperty("failures").EnumerateArray())
        {
            rules.Add(failure.GetProperty("rule").GetString() + "|" + failure.GetProperty("token").GetString());
        }

        Check(bannedExit == 1
              && bannedRoot.GetProperty("bannedRules").GetInt32() == 3
              && bannedRoot.GetProperty("bannedTokens").GetInt32() >= 1
              && rules.Any(rule => rule.StartsWith("banned-rule|(unclosed", StringComparison.Ordinal))
              && rules.Any(rule => rule.StartsWith("banned-token|", StringComparison.Ordinal)),
            "the banned-token list: 3 rules read, the matching one red, the absent one green, the malformed one refused by its line (a rule is red only where it matches)",
            string.Join("; ", rules));

        // the page named directly reads the list beside it: a page path must not pass what the
        // directory check fails on
        string directPayload = RunCli(["guide", "check", Path.Combine(bannedDirectory, "fixture-guide.html")], out int directExit);
        using JsonDocument directDocument = JsonDocument.Parse(directPayload);
        Check(directExit == 1
              && directDocument.RootElement.GetProperty("bannedRules").GetInt32() == 3
              && directDocument.RootElement.GetProperty("bannedTokens").GetInt32() >= 1,
            "a page checked by its own path still reads the banned-tokens.txt beside it (no silent pass)",
            directPayload);
    }

    static void Red(Fixture fixture, string name, string page, string rule, string token)
    {
        string path = Path.Combine(fixture.Broken, name);
        File.WriteAllText(path, page, new UTF8Encoding(false));
        string payload = RunCli(["guide", "check", path], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        bool hit = false;
        var seen = new List<string>();
        foreach (JsonElement failure in root.GetProperty("failures").EnumerateArray())
        {
            string gotRule = failure.GetProperty("rule").GetString() ?? string.Empty;
            string gotToken = failure.GetProperty("token").GetString() ?? string.Empty;
            seen.Add(gotRule + "|" + gotToken);
            if (gotRule == rule && gotToken.Contains(token, StringComparison.Ordinal))
            {
                hit = true;
            }
        }

        Check(exitCode == 1
              && root.GetProperty("ok").GetBoolean()
              && !root.GetProperty("clean").GetBoolean()
              && hit,
            $"{name}: {rule} names its token, exit 1",
            $"exit {exitCode}: {string.Join("; ", seen)}");
    }

    // =========================================================================================
    // 6. the build's own refusals and notes
    // =========================================================================================

    static void TheRefusals(Fixture fixture)
    {
        Console.WriteLine("6. the build's refusals and notes — a missing asset, an external link, a page-less guide");

        string root = Path.GetDirectoryName(fixture.Directory)!;

        string missing = Path.Combine(root, "missing-asset");
        Directory.CreateDirectory(missing);
        File.WriteAllText(Path.Combine(missing, "README.md"), "# Gone\n\n![gone](img/gone.png)\n", new UTF8Encoding(false));
        string missingPayload = RunCli(["guide", "build", missing], out int missingExit);
        using JsonDocument missingDocument = JsonDocument.Parse(missingPayload);
        bool missingHit = false;
        foreach (JsonElement issue in missingDocument.RootElement.GetProperty("issues").EnumerateArray())
        {
            if (issue.GetProperty("rule").GetString() == "missing-asset" &&
                issue.GetProperty("token").GetString() == "img/gone.png")
            {
                missingHit = true;
            }
        }

        Check(missingExit == 1
              && !missingDocument.RootElement.GetProperty("clean").GetBoolean()
              && missingHit,
            "a file the markdown points at and the guide lacks fails the build: missing-asset img/gone.png (no manifest: the title comes from the h1)",
            missingPayload);

        string external = Path.Combine(root, "external-link");
        Directory.CreateDirectory(external);
        File.WriteAllText(Path.Combine(external, "README.md"),
            "# A site\n\nSee [the site](https://example.test/) and [here](http://example.test/x).\n", new UTF8Encoding(false));
        string externalPayload = RunCli(["guide", "build", external], out int externalExit);
        string externalPage = File.ReadAllText(Path.Combine(external, "external-link.html"));
        Check(externalExit == 0
              && externalPayload.Contains("\"rule\":\"external-link\"", StringComparison.Ordinal)
              && externalPayload.Contains("\"clean\":true", StringComparison.Ordinal)
              && externalPage.Contains("the site (https://example.test/)", StringComparison.Ordinal)
              && !externalPage.Contains("href=\"http", StringComparison.Ordinal),
            "an external url is printed as text with the url beside it, recorded as a note, and the build stays clean",
            externalPayload);

        string pageLess = Path.Combine(root, "page-less");
        Directory.CreateDirectory(pageLess);
        File.WriteAllText(Path.Combine(pageLess, "README.md"), "# No page yet\n\nText.\n", new UTF8Encoding(false));
        string pageLessPayload = RunCli(["guide", "check", pageLess], out int pageLessExit);
        Check(pageLessExit == 1
              && pageLessPayload.Contains("\"ok\":false", StringComparison.Ordinal)
              && pageLessPayload.Contains("no built page", StringComparison.Ordinal),
            "guide check on a directory with no built page is a named refusal, exit 1");

        string unknown = RunCli(["guide", "tangle", fixture.Directory], out int unknownExit);
        Check(unknownExit == 1 && unknown.Contains("unknown guide command", StringComparison.Ordinal),
            "an unknown guide command is refused by name");
    }

    // =========================================================================================
    // 7–10. guide maps — the stitched level maps (#564)
    // =========================================================================================

    // a two-level scene: level 0 = screens 0,1,2 (0→1 right row 2, entry 1; 1→2 right row 3,
    // entry 1; the consistent back edge 1→0 left row 1, entry 2; one "end" exit); level 1 = screens
    // 3,4 (3→4 right row 1, entry 0; the self-edge 3→3 right row 2, entry 1; the back edge 4→3
    // left row 2, entry 0 — implied y 24 against the placed 0 — and one "end" exit); level 2 = the
    // epilogue, screens null.
    const string MapsSceneText = """
    {
      "schema": "the-st/fixture/levels/1",
      "screens": [
        { "index": 0, "rows": 1, "height_px": 32, "tileset": "A" },
        { "index": 1, "rows": 1, "height_px": 32, "tileset": "B" },
        { "index": 2, "rows": 1, "height_px": 32, "tileset": "A" },
        { "index": 3, "rows": 1, "height_px": 32, "tileset": "B" },
        { "index": 4, "rows": 1, "height_px": 32, "tileset": "A" }
      ],
      "exits": [
        { "screen": 0, "side": "left", "x": 0, "y_px": 0, "next": "end", "entry_x": 0 },
        { "screen": 0, "side": "right", "x": 2, "y_px": 16, "next": 1, "entry_x": 1 },
        { "screen": 1, "side": "right", "x": 3, "y_px": 24, "next": 2, "entry_x": 1 },
        { "screen": 1, "side": "left", "x": 1, "y_px": 8, "next": 0, "entry_x": 2 },
        { "screen": 3, "side": "right", "x": 1, "y_px": 8, "next": 4, "entry_x": 0 },
        { "screen": 3, "side": "right", "x": 2, "y_px": 16, "next": 3, "entry_x": 1 },
        { "screen": 4, "side": "right", "x": 0, "y_px": 0, "next": "end", "entry_x": 0 },
        { "screen": 4, "side": "left", "x": 2, "y_px": 16, "next": 3, "entry_x": 0 }
      ],
      "level_defs": [
        { "level": 0, "first_screen": 0, "screens": 3 },
        { "level": 1, "first_screen": 3, "screens": 2 },
        { "level": 2, "first_screen": 0, "screens": null }
      ]
    }
    """;

    static readonly (byte R, byte G, byte B)[] MapsScreenColours =
    [
        (0x11, 0x22, 0x33), (0x44, 0x55, 0x66), (0x77, 0x88, 0x99), (0xAA, 0xBB, 0xCC), (0xDD, 0xEE, 0xFF)
    ];

    static readonly (byte R, byte G, byte B) MapsLine = (0xFF, 0x00, 0xFF);
    static readonly (byte R, byte G, byte B) MapsMarker = (0x00, 0xFF, 0xFF);

    sealed class MapsFixture
    {
        public required string Directory { get; init; }

        public required string Scene { get; init; }

        public required string Images { get; init; }

        public required string Out { get; init; }

        public required string Payload { get; init; }

        public required int ExitCode { get; init; }
    }

    static readonly string[] MapsFiles =
    [
        "level_0.png", "level_0.svg", "level_0.json",
        "level_1.png", "level_1.svg", "level_1.json"
    ];

    static RgbImage SolidScreen(byte r, byte g, byte b, int width = 256, int height = 32)
    {
        byte[] pixels = new byte[width * height * RgbImage.Channels];
        for (int at = 0; at < pixels.Length; at += RgbImage.Channels)
        {
            pixels[at] = r;
            pixels[at + 1] = g;
            pixels[at + 2] = b;
        }

        return new RgbImage(width, height, pixels);
    }

    static void WriteMapsImages(string images, int count)
    {
        Directory.CreateDirectory(images);
        for (int index = 0; index < count; index++)
        {
            (byte r, byte g, byte b) = MapsScreenColours[index];
            File.WriteAllBytes(Path.Combine(images, $"map_{index.ToString("D2", CultureInfo.InvariantCulture)}.png"), SolidScreen(r, g, b).ToPng());
        }
    }

    static MapsFixture BuildMapsFixture(string root)
    {
        var utf8 = new UTF8Encoding(false);
        string directory = Path.Combine(root, "maps");
        string images = Path.Combine(directory, "img");
        string output = Path.Combine(directory, "out");
        Directory.CreateDirectory(directory);
        Directory.CreateDirectory(output);
        WriteMapsImages(images, MapsScreenColours.Length);
        string scene = Path.Combine(directory, "levels.json");
        File.WriteAllText(scene, MapsSceneText, utf8);
        string payload = RunCli(["guide", "maps", scene, "--images", images, "--out", output], out int exitCode);
        return new MapsFixture
        {
            Directory = directory,
            Scene = scene,
            Images = images,
            Out = output,
            Payload = payload,
            ExitCode = exitCode
        };
    }

    static List<JsonElement> Screens(JsonElement layout) =>
        [.. layout.GetProperty("screens").EnumerateArray()];

    static bool ScreenIs(JsonElement screen, int index, int x, int y, int height, string tileset) =>
        screen.GetProperty("index").GetInt32() == index
        && screen.GetProperty("x").GetInt32() == x
        && screen.GetProperty("y").GetInt32() == y
        && screen.GetProperty("width").GetInt32() == 256
        && screen.GetProperty("height").GetInt32() == height
        && screen.GetProperty("tileset").GetString() == tileset;

    static JsonElement? FindMarker(JsonElement layout, int screen, string kind, string side, int row)
    {
        foreach (JsonElement marker in layout.GetProperty("markers").EnumerateArray())
        {
            if (marker.GetProperty("screen").GetInt32() == screen
                && marker.GetProperty("kind").GetString() == kind
                && marker.GetProperty("side").GetString() == side
                && marker.GetProperty("row").GetInt32() == row)
            {
                return marker;
            }
        }

        return null;
    }

    static void TheMaps(string root)
    {
        var utf8 = new UTF8Encoding(false);
        MapsFixture fixture = BuildMapsFixture(root);

        Console.WriteLine("7. guide maps — the build: a two-level fixture scene, five 256 × 32 RGB screen images");

        using JsonDocument envelopeDocument = JsonDocument.Parse(fixture.Payload);
        JsonElement envelope = envelopeDocument.RootElement;
        var reports = new List<JsonElement>();
        foreach (JsonElement report in envelope.GetProperty("reports").EnumerateArray())
        {
            reports.Add(report);
        }

        Check(fixture.ExitCode == 0
              && envelope.GetProperty("ok").GetBoolean()
              && envelope.GetProperty("verb").GetString() == "guide"
              && envelope.GetProperty("command").GetString() == "maps"
              && envelope.GetProperty("levels").GetInt32() == 2
              && envelope.GetProperty("files").GetInt32() == 6
              && reports.Count == 2
              && reports[0].GetProperty("level").GetInt32() == 0
              && reports[0].GetProperty("png").GetString() == "level_0.png"
              && reports[0].GetProperty("width").GetInt32() == 768
              && reports[0].GetProperty("height").GetInt32() == 56
              && reports[0].GetProperty("screens").GetInt32() == 3
              && reports[0].GetProperty("markers").GetInt32() == 7
              && reports[0].GetProperty("connectors").GetInt32() == 0
              && reports[1].GetProperty("level").GetInt32() == 1
              && reports[1].GetProperty("png").GetString() == "level_1.png"
              && reports[1].GetProperty("width").GetInt32() == 512
              && reports[1].GetProperty("height").GetInt32() == 40
              && reports[1].GetProperty("screens").GetInt32() == 2
              && reports[1].GetProperty("markers").GetInt32() == 7
              && reports[1].GetProperty("connectors").GetInt32() == 2,
            "build: levels 2 (the epilogue record, screens null, skipped), files 6; level 0 = 768 × 56, 3 screens, 7 markers, 0 connectors; level 1 = 512 × 40, 2 screens, 7 markers, 2 connectors",
            $"exit {fixture.ExitCode}: {fixture.Payload}");

        bool written = true;
        foreach (string name in MapsFiles)
        {
            written &= File.Exists(Path.Combine(fixture.Out, name));
        }

        byte[] png0 = File.ReadAllBytes(Path.Combine(fixture.Out, "level_0.png"));
        written &= reports[0].GetProperty("bytes").GetInt32() == png0.Length
                   && reports[0].GetProperty("sha256").GetString() == Convert.ToHexString(SHA256.HashData(png0)).ToLowerInvariant();
        Check(written,
            "the three files per rendered level are written (6 in all) and the report's bytes and sha256 are level_0.png's own");

        Console.WriteLine();
        Console.WriteLine("8. the layout JSON — the rects from the stitch rule, the markers recomputed from the exit table, the connectors");

        string sceneSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture.Scene))).ToLowerInvariant();
        using JsonDocument layout0Document = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixture.Out, "level_0.json")));
        JsonElement layout0 = layout0Document.RootElement;
        List<JsonElement> screens0 = Screens(layout0);
        Check(layout0.GetProperty("schema").GetString() == "the-st/fixture/level-layout/1"
              && layout0.GetProperty("source").GetProperty("levels").GetString() == sceneSha
              && layout0.GetProperty("source").GetProperty("level").GetInt32() == 0
              && layout0.GetProperty("source").GetProperty("first_screen").GetInt32() == 0
              && layout0.GetProperty("source").GetProperty("screens").GetInt32() == 3
              && layout0.GetProperty("bounds").GetProperty("width").GetInt32() == 768
              && layout0.GetProperty("bounds").GetProperty("height").GetInt32() == 56
              && screens0.Count == 3
              && ScreenIs(screens0[0], 0, 0, 0, 32, "A")
              && ScreenIs(screens0[1], 1, 256, 8, 32, "B")
              && ScreenIs(screens0[2], 2, 512, 24, 32, "A")
              && layout0.GetProperty("markers").GetArrayLength() == 7
              && layout0.GetProperty("connectors").GetArrayLength() == 0,
            "layout level 0: schema the-st/fixture/level-layout/1 from the scene's own schema, source sha/counts, bounds 768 × 56, rects (0, 0), (256, 8), (512, 24) — x + 256 a step, y = (x − entry_x) × 8 — 7 markers, connectors []",
            $"{layout0.GetProperty("schema").GetString()} screens {screens0.Count.ToString(CultureInfo.InvariantCulture)} markers {layout0.GetProperty("markers").GetArrayLength().ToString(CultureInfo.InvariantCulture)} connectors {layout0.GetProperty("connectors").GetArrayLength().ToString(CultureInfo.InvariantCulture)}");

        JsonElement? exitEnd = FindMarker(layout0, 0, "exit", "left", 0);
        JsonElement? exitRight = FindMarker(layout0, 0, "exit", "right", 2);
        JsonElement? entryOne = FindMarker(layout0, 1, "entry", "left", 1);
        JsonElement? entryZero = FindMarker(layout0, 0, "entry", "right", 2);
        Check(exitEnd is { } endMarker
              && endMarker.GetProperty("x").GetInt32() == 0 && endMarker.GetProperty("y").GetInt32() == 0
              && endMarker.GetProperty("next").GetString() == "end" && endMarker.GetProperty("entry_x").GetInt32() == 0
              && exitRight is { } exitMarker
              && exitMarker.GetProperty("x").GetInt32() == 255 && exitMarker.GetProperty("y").GetInt32() == 16
              && exitMarker.GetProperty("next").GetInt32() == 1 && exitMarker.GetProperty("entry_x").GetInt32() == 1
              && entryOne is { } oneMarker
              && oneMarker.GetProperty("x").GetInt32() == 256 && oneMarker.GetProperty("y").GetInt32() == 16
              && oneMarker.GetProperty("next").GetInt32() == 0 && oneMarker.GetProperty("entry_x").GetInt32() == 1
              && entryZero is { } zeroMarker
              && zeroMarker.GetProperty("x").GetInt32() == 255 && zeroMarker.GetProperty("y").GetInt32() == 16
              && zeroMarker.GetProperty("next").GetInt32() == 1 && zeroMarker.GetProperty("entry_x").GetInt32() == 2,
            "layout level 0 markers, three positions recomputed from the exit table: exit screen 0 left row 0 'end' → (0, 0); exit screen 0 right row 2 → (255, 16); its entry on screen 1's left edge row 1 → (256, 16); the consistent back edge 1→0's entry on screen 0's right edge row 2 → (255, 16)");

        using JsonDocument layout1Document = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixture.Out, "level_1.json")));
        JsonElement layout1 = layout1Document.RootElement;
        List<JsonElement> screens1 = Screens(layout1);
        var connectors = new List<JsonElement>();
        foreach (JsonElement connector in layout1.GetProperty("connectors").EnumerateArray())
        {
            connectors.Add(connector);
        }

        Check(layout1.GetProperty("bounds").GetProperty("width").GetInt32() == 512
              && layout1.GetProperty("bounds").GetProperty("height").GetInt32() == 40
              && screens1.Count == 2
              && ScreenIs(screens1[0], 3, 0, 0, 32, "B")
              && ScreenIs(screens1[1], 4, 256, 8, 32, "A")
              && layout1.GetProperty("markers").GetArrayLength() == 7
              && connectors.Count == 2
              && connectors[0].GetProperty("kind").GetString() == "self"
              && connectors[0].GetProperty("from_screen").GetInt32() == 3
              && connectors[0].GetProperty("to_screen").GetInt32() == 3
              && connectors[0].GetProperty("side").GetString() == "right"
              && connectors[0].GetProperty("row").GetInt32() == 2
              && connectors[0].GetProperty("label").GetString() == "right, 2 → 3"
              && connectors[1].GetProperty("kind").GetString() == "back"
              && connectors[1].GetProperty("from_screen").GetInt32() == 4
              && connectors[1].GetProperty("to_screen").GetInt32() == 3
              && connectors[1].GetProperty("entry_x").GetInt32() == 0
              && connectors[1].GetProperty("label").GetString() == "left, 2 → 3",
            "layout level 1: bounds 512 × 40, screens (0, 0) and (256, 8), 7 markers, 2 connectors — the self-edge 3→3 'right, 2 → 3' and the back edge 4→3 'left, 2 → 3' (implied y 24 against the placed 0)",
            $"screens {screens1.Count.ToString(CultureInfo.InvariantCulture)} markers {layout1.GetProperty("markers").GetArrayLength().ToString(CultureInfo.InvariantCulture)} connectors {connectors.Count.ToString(CultureInfo.InvariantCulture)}: {(connectors.Count == 2 ? connectors[0].GetProperty("label").GetString() + ", " + connectors[1].GetProperty("label").GetString() : string.Empty)}");

        Console.WriteLine();
        Console.WriteLine("9. the PNG and the SVG — the pixels, the embedded image, the labels, the determinism");

        RgbImage map0 = RgbImage.Read(png0);
        Check(map0.Width == 768 && map0.Height == 56
              && png0[24] == 8 && png0[25] == 2,
            "PNG level 0: 768 × 56 = the bounds, IHDR bit depth 8 / colour type 2 (truecolour RGB)");

        Check(map0.At(384, 24) == MapsScreenColours[1]
              && map0.At(640, 40) == MapsScreenColours[2]
              && map0.At(255, 50) == (0, 0, 0)
              && map0.At(256, 8) == MapsLine
              && map0.At(400, 39) == MapsLine
              && map0.At(511, 32) == MapsMarker
              && map0.At(256, 16) == MapsMarker
              && map0.At(255, 16) == MapsMarker,
            "PNG pixels: inside a rect the screen's own colour (#445566, #778899); on a rect edge the line colour #FF00FF at (256, 8) and (400, 39); outside every rect black at (255, 50); at every marker point the glyph #00FFFF — exit (511, 32), entry (256, 16) and (255, 16)");

        string svg0 = File.ReadAllText(Path.Combine(fixture.Out, "level_0.svg"));
        string svg1 = File.ReadAllText(Path.Combine(fixture.Out, "level_1.svg"));
        const string SvgNamespace = "http://www.w3.org/2000/svg";
        byte[] png1 = File.ReadAllBytes(Path.Combine(fixture.Out, "level_1.png"));
        Check(svg0.Contains("data:image/png;base64," + Convert.ToBase64String(png0), StringComparison.Ordinal)
              && svg0.Contains(">level 0<", StringComparison.Ordinal)
              && svg0.Contains(">screen 0<", StringComparison.Ordinal)
              && svg0.Contains(">screen 2<", StringComparison.Ordinal)
              && !svg0.Contains(fixture.Directory, StringComparison.Ordinal)
              && !svg0.Replace(SvgNamespace, string.Empty, StringComparison.Ordinal).Contains("http", StringComparison.Ordinal),
            "SVG level 0: the PNG embedded byte for byte as data:image/png;base64,…, the 'level 0' and 'screen N' text labels, no host path, no http but the SVG namespace",
            $"bytes {svg0.Length.ToString(CultureInfo.InvariantCulture)}");

        Check(svg1.Contains("data:image/png;base64," + Convert.ToBase64String(png1), StringComparison.Ordinal)
              && svg1.Contains(">right, 2 → 3<", StringComparison.Ordinal)
              && svg1.Contains(">left, 2 → 3<", StringComparison.Ordinal)
              && svg1.Split("<line ", StringSplitOptions.None).Length - 1 == 2
              && svg1.Contains(">level 1<", StringComparison.Ordinal)
              && svg1.Contains(">screen 4<", StringComparison.Ordinal),
            "SVG level 1: two connector lines over the embedded PNG, labelled 'right, 2 → 3' (self) and 'left, 2 → 3' (back), with the 'level 1' and 'screen 4' labels");

        var firstRun = new Dictionary<string, byte[]>();
        foreach (string name in MapsFiles)
        {
            firstRun[name] = File.ReadAllBytes(Path.Combine(fixture.Out, name));
        }

        string secondPayload = RunCli(["guide", "maps", fixture.Scene, "--images", fixture.Images, "--out", fixture.Out], out int secondExit);
        bool identical = secondExit == 0 && secondPayload == fixture.Payload;
        foreach (string name in MapsFiles)
        {
            identical &= firstRun[name].AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(fixture.Out, name)));
        }

        Check(identical, "two runs are byte-identical: the envelope and all six files (no clock, no timestamps)");

        bool noHostPath = !fixture.Payload.Contains(fixture.Directory, StringComparison.OrdinalIgnoreCase)
                          && !fixture.Payload.Contains(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase);
        foreach (string name in MapsFiles)
        {
            if (name.EndsWith(".json", StringComparison.Ordinal) || name.EndsWith(".svg", StringComparison.Ordinal))
            {
                string text = File.ReadAllText(Path.Combine(fixture.Out, name));
                noHostPath &= !text.Contains(fixture.Directory, StringComparison.OrdinalIgnoreCase)
                              && !text.Contains(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase);
            }
        }

        Check(noHostPath, "no host path in the envelope, the layout JSONs or the SVGs");

        Console.WriteLine();
        Console.WriteLine("10. the refusals — a missing or wrong image, a truncated PNG, a bad exit, a screen that does not place, an indexed PNG, a missing key or option");

        string refusals = Path.Combine(root, "maps-refusals");

        // a missing screen image: map_03.png absent (screens 0–2 only) — refused by name, and no file
        // of level 0 lands in the out directory (every level is composed before anything is written)
        string missingImage = Path.Combine(refusals, "missing-image");
        Directory.CreateDirectory(Path.Combine(missingImage, "out"));
        File.WriteAllText(Path.Combine(missingImage, "levels.json"), MapsSceneText, utf8);
        WriteMapsImages(Path.Combine(missingImage, "img"), 3);
        string missingImagePayload = RunCli(["guide", "maps", Path.Combine(missingImage, "levels.json"), "--images", Path.Combine(missingImage, "img"), "--out", Path.Combine(missingImage, "out")], out int missingImageExit);
        Check(missingImageExit == 1
              && missingImagePayload.Contains("\"ok\":false", StringComparison.Ordinal)
              && missingImagePayload.Contains("map_03.png", StringComparison.Ordinal)
              && Directory.GetFiles(Path.Combine(missingImage, "out")).Length == 0,
            "a missing screen image is refused by name (map_03.png), exit 1, and no level's file is written",
            missingImagePayload);

        Refuse(refusals, utf8, "wrong-size", "wrong-size", "map_00.png is 256 × 16 where screen 0 needs 256 × 32",
            setup => File.WriteAllBytes(Path.Combine(setup, "img", "map_00.png"), SolidScreen(0x11, 0x22, 0x33, 256, 16).ToPng()),
            check => check.Contains("256 × 16", StringComparison.Ordinal) && check.Contains("needs 256 × 32", StringComparison.Ordinal));

        Refuse(refusals, utf8, "truncated", "truncated", "a screen image cut in half is not a PNG",
            setup =>
            {
                string path = Path.Combine(setup, "img", "map_01.png");
                byte[] bytes = File.ReadAllBytes(path);
                File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);
            },
            check => check.Contains("map_01.png", StringComparison.Ordinal));

        Refuse(refusals, utf8, "outside", "outside", "an exit to a screen outside the level's range",
            setup => File.WriteAllText(Path.Combine(setup, "levels.json"),
                MapsSceneText.Replace("\"screen\": 0, \"side\": \"right\", \"x\": 2, \"y_px\": 16, \"next\": 1, \"entry_x\": 1",
                    "\"screen\": 0, \"side\": \"right\", \"x\": 2, \"y_px\": 16, \"next\": 4, \"entry_x\": 1", StringComparison.Ordinal), utf8),
            check => check.Contains("leads to screen 4", StringComparison.Ordinal) && check.Contains("outside the level's screens 0..2", StringComparison.Ordinal));

        Refuse(refusals, utf8, "unplaced", "unplaced", "a screen the exits never reach",
            setup => File.WriteAllText(Path.Combine(setup, "levels.json"),
                MapsSceneText.Replace("    { \"screen\": 1, \"side\": \"right\", \"x\": 3, \"y_px\": 24, \"next\": 2, \"entry_x\": 1 },\n", string.Empty, StringComparison.Ordinal), utf8),
            check => check.Contains("screen 2 does not place", StringComparison.Ordinal));

        Refuse(refusals, utf8, "indexed", "indexed", "an indexed RGBA PNG where an 8-bit RGB screen image is required",
            setup => File.WriteAllBytes(Path.Combine(setup, "img", "map_00.png"), Convert.FromBase64String(PngBase64)),
            check => check.Contains("8-bit RGB", StringComparison.Ordinal));

        string noExitsRoot = Path.Combine(refusals, "no-exits");
        Directory.CreateDirectory(noExitsRoot);
        string noExitsScene = Path.Combine(noExitsRoot, "levels.json");
        File.WriteAllText(noExitsScene, "{\"schema\":\"the-st/fixture/levels/1\",\"screens\":[],\"level_defs\":[]}\n", utf8);
        string noExitsPayload = RunCli(["guide", "maps", noExitsScene, "--images", fixture.Images, "--out", fixture.Out], out int noExitsExit);
        string noImagesPayload = RunCli(["guide", "maps", fixture.Scene, "--images", Path.Combine(refusals, "no-such-images"), "--out", fixture.Out], out int noImagesExit);
        string noOutPayload = RunCli(["guide", "maps", fixture.Scene, "--images", fixture.Images, "--out", Path.Combine(refusals, "no-such-out")], out int noOutExit);
        string noOptionPayload = RunCli(["guide", "maps", fixture.Scene, "--images", fixture.Images], out int noOptionExit);
        string badOptionPayload = RunCli(["guide", "maps", fixture.Scene, "--images", fixture.Images, "--out", fixture.Out, "--tangle", "1"], out int badOptionExit);
        Check(noExitsExit == 1 && noExitsPayload.Contains("levels JSON has no 'exits' key", StringComparison.Ordinal)
              && noImagesExit == 1 && noImagesPayload.Contains("images directory not found", StringComparison.Ordinal)
              && noOutExit == 1 && noOutPayload.Contains("output directory not found", StringComparison.Ordinal)
              && noOptionExit == 1 && noOptionPayload.Contains("needs --images <dir> and --out <dir>", StringComparison.Ordinal)
              && badOptionExit == 1 && badOptionPayload.Contains("unknown option '--tangle'", StringComparison.Ordinal),
            "a missing key (exits), a missing images directory, a missing output directory, a missing --out and an unknown option are each refused by name, exit 1",
            string.Join(" | ", noExitsPayload, noImagesPayload, noOutPayload, noOptionPayload, badOptionPayload));
    }

    // =========================================================================================
    // 11–13. the map overlays — guide maps' objects and masks layers, the layered ::map figure (#567)
    // =========================================================================================

    static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    // a one-level scene with the overlay inputs: two screens (tileset A selector 0, tileset B
    // selector 1), macro tile 1 = four rows of four tile numbers (1,2,3,4,5), macro tile 2 with
    // two tile-7s; mask A: 0x00 none, 1 0x04 deadly, 2 0x02 land, 3 0x80 support (and blocked),
    // 4 0x40 blocked, 5 0x20 climbable; mask B: 7 0x04 deadly
    static string OverlaySceneJson()
    {
        byte[] maskA = new byte[256];
        maskA[1] = 0x04;
        maskA[2] = 0x02;
        maskA[3] = 0x80;
        maskA[4] = 0x40;
        maskA[5] = 0x20;
        byte[] maskB = new byte[256];
        maskB[7] = 0x04;
        byte[] macro = new byte[256 * 16];
        byte[] entry1 = [1, 1, 2, 2, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 5, 5];
        byte[] entry2 = [7, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        Array.Copy(entry1, 0, macro, 16, 16);
        Array.Copy(entry2, 0, macro, 32, 16);
        return $$"""
        {
          "schema": "the-st/fixture/levels/1",
          "screens": [
            { "index": 0, "rows": 1, "height_px": 32, "tileset": "A", "tileset_selector": 0, "macro_rows": [[1, 1, 1, 1, 1, 1, 1, 1]] },
            { "index": 1, "rows": 1, "height_px": 32, "tileset": "B", "tileset_selector": 1, "macro_rows": [[2, 2, 2, 2, 2, 2, 2, 2]] }
          ],
          "exits": [
            { "screen": 0, "side": "right", "x": 2, "y_px": 16, "next": 1, "entry_x": 1 },
            { "screen": 1, "side": "left", "x": 1, "y_px": 8, "next": 0, "entry_x": 2 }
          ],
          "level_defs": [
            { "level": 0, "first_screen": 0, "screens": 2 },
            { "level": 1, "first_screen": 0, "screens": null }
          ],
          "spawns": [
            { "screen": 0, "name": "guard", "type": 4, "x_px": 16, "y_px": 8 },
            { "screen": 0, "name": "500-point item", "type": 18, "x_px": 40, "y_px": 0 },
            { "screen": 0, "name": "object 25", "type": 25, "x_px": 64, "y_px": 16 },
            { "screen": 0, "name": "object 42", "type": 42, "x_px": 80, "y_px": 16 },
            { "screen": 1, "name": "bullet refill", "type": 17, "x_px": 8, "y_px": 24 },
            { "screen": 1, "name": "bonus token", "type": 22, "x_px": 24, "y_px": 24 },
            { "screen": 1, "name": "bonus collect", "type": 23, "x_px": 32, "y_px": 24 }
          ],
          "collision": {
            "tables": [
              { "tileset": "A", "selector": 0, "masks": "{{Hex(maskA)}}" },
              { "tileset": "B", "selector": 1, "masks": "{{Hex(maskB)}}" }
            ]
          },
          "macro_tiles": { "address": "0x14BDA", "entries": 256, "tile_bytes": 16, "bytes": 4096, "hex": "{{Hex(macro)}}" }
        }
        """;
    }

    const string ObjectsOverlayText = """
<?xml version="1.0" encoding="UTF-8"?>
<svg xmlns="http://www.w3.org/2000/svg" width="64" height="48" viewBox="0 0 64 48">
<g id="objects">
<g id="family-guards" data-label="guards" data-count="1">
  <circle cx="12" cy="12" r="3.5" fill="#FFE040" stroke="#000000" stroke-width="1"/>
</g>
</g>
<g id="legend" font-family="monospace" font-size="15">
  <text x="8" y="40" fill="#FFFFFF">guards · 1</text>
</g>
</svg>
""";

    const string MasksOverlayText = """
<?xml version="1.0" encoding="UTF-8"?>
<svg xmlns="http://www.w3.org/2000/svg" width="64" height="48" viewBox="0 0 64 48">
<g id="mask-deadly" data-bit="0x04" data-label="deadly" data-count="6" data-rects="2" fill="#FF4040" fill-opacity="0.75" style="display:none">
  <rect x="0" y="0" width="16" height="16"/>
  <rect x="256" y="8" width="16" height="8"/>
</g>
<g id="mask-land" data-bit="0x02" data-label="land" data-count="4" data-rects="1" fill="#4CD964" fill-opacity="0.60" style="display:none">
  <rect x="16" y="0" width="16" height="16"/>
</g>
</svg>
""";

    static string LayeredGameText(string? objects, string? masks) => $$"""
# 1 — The game

::map{level=1 src=img/map_one.svg width=64 height=48 objects={{objects ?? "img/map_one.objects.svg"}} caption="A map with its objects"}

::map{level=2 src=img/map_one.svg width=64 height=48 masks={{masks ?? "img/map_one.masks.svg"}} caption="A map with its masks"}

::map{level=3 src=img/map_one.svg width=64 height=48 objects=img/map_one.objects.svg masks=img/map_one.masks.svg caption="Both layers"}
""";

    const string LayeredManifestText = """
{
  "title": "A layered book",
  "output": "layered.html",
  "rendered": "2026-01-01",
  "brand": { "mark": "LB", "name": "A layered book", "tag": "for the overlays' rows" },
  "kicker": "a fixture",
  "titleHtml": "A layered <span>book</span>",
  "lede": "One map, two layers.",
  "badges": [
    { "count": "{files}", "text": "files" },
    { "count": "{chapters}", "text": "chapters" }
  ],
  "metaHtml": "A <em>(static)</em> fixture.",
  "sidebar": [ "{files} files · {lines} lines" ],
  "footerHtml": "<b>A layered book</b>.",
  "palettes": {}
}
""";

    static void WriteLayeredGuide(string directory, UTF8Encoding utf8, string gameText)
    {
        Directory.CreateDirectory(Path.Combine(directory, "img"));
        File.WriteAllText(Path.Combine(directory, "guide.json"), LayeredManifestText, utf8);
        File.WriteAllText(Path.Combine(directory, "01-game.md"), gameText, utf8);
        File.WriteAllText(Path.Combine(directory, "img", "map_one.svg"), SvgText, utf8);
        File.WriteAllText(Path.Combine(directory, "img", "map_one.objects.svg"), ObjectsOverlayText, utf8);
        File.WriteAllText(Path.Combine(directory, "img", "map_one.masks.svg"), MasksOverlayText, utf8);
    }

    static void TheMapLayers(string root)
    {
        var utf8 = new UTF8Encoding(false);
        Console.WriteLine("11. guide maps — the objects and masks overlays: the two SVG layers, their counts and positions");

        string directory = Path.Combine(root, "layers");
        string images = Path.Combine(directory, "img");
        string output = Path.Combine(directory, "out");
        Directory.CreateDirectory(output);
        WriteMapsImages(images, MapsScreenColours.Length);
        string scene = Path.Combine(directory, "levels.json");
        File.WriteAllText(scene, OverlaySceneJson(), utf8);
        string payload = RunCli(["guide", "maps", scene, "--images", images, "--out", output], out int exitCode);
        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement envelope = document.RootElement;
            JsonElement report = envelope.GetProperty("reports")[0];
            Check(exitCode == 0
                  && envelope.GetProperty("levels").GetInt32() == 1
                  && envelope.GetProperty("files").GetInt32() == 5
                  && report.GetProperty("objects").GetInt32() == 7
                  && report.GetProperty("maskTiles").GetInt32() == 160
                  && report.GetProperty("written").GetInt32() == 5
                  && File.Exists(Path.Combine(output, "level_0.objects.svg"))
                  && File.Exists(Path.Combine(output, "level_0.masks.svg")),
                "overlay scene: 1 level, 5 files written (the PNG, the SVG, the layout, the objects layer and the masks layer), objects 7, maskTiles 160",
                $"exit {exitCode}: {payload}");
        }

        string objects = File.ReadAllText(Path.Combine(output, "level_0.objects.svg"));
        Check(objects.Contains("<g id=\"family-guards\" data-label=\"guards\" data-count=\"1\">", StringComparison.Ordinal)
              && objects.Contains("<circle cx=\"20\" cy=\"12\" r=\"3.5\" fill=\"#FFE040\"", StringComparison.Ordinal)
              && objects.Contains("<g id=\"family-pickups\" data-label=\"pickups\" data-count=\"1\">", StringComparison.Ordinal)
              && objects.Contains("<rect x=\"265\" y=\"33\" width=\"6\" height=\"6\" fill=\"#4CD964\"", StringComparison.Ordinal)
              && objects.Contains("<g id=\"family-items\" data-label=\"500-point items\" data-count=\"1\">", StringComparison.Ordinal)
              && objects.Contains("<g id=\"family-tokens\" data-label=\"bonus tokens\" data-count=\"2\">", StringComparison.Ordinal)
              && objects.Contains("<g id=\"family-objects\" data-label=\"objects\" data-count=\"2\">", StringComparison.Ordinal)
              && objects.Contains("guards · 1</text>", StringComparison.Ordinal)
              && objects.Contains("bonus tokens · 2</text>", StringComparison.Ordinal)
              && !objects.Contains("<image", StringComparison.Ordinal)
              && !objects.Contains(directory, StringComparison.Ordinal),
                "objects layer: one <g> per family with its census count (guards 1, pickups 1, 500-point items 1, bonus tokens 2, objects 2 — the two `object N` names join the generic family); one symbol per spawn at screen.x + x_px, screen.y + y_px — the guard circle at (20, 12) on screen 0, the pickup square at (265, 33) on screen 1 (placed at 256, 8); the legend names and counts; transparent, no host path",
                $"bytes {objects.Length.ToString(CultureInfo.InvariantCulture)}");

        string masks = File.ReadAllText(Path.Combine(output, "level_0.masks.svg"));
        Check(masks.Contains("<g id=\"mask-deadly\" data-bit=\"0x04\" data-label=\"deadly\" data-count=\"48\" data-rects=\"16\" fill=\"#FF4040\" fill-opacity=\"0.75\" style=\"display:none\">", StringComparison.Ordinal)
              && masks.Contains("<g id=\"mask-land\" data-bit=\"0x02\" data-label=\"land\" data-count=\"32\" data-rects=\"8\"", StringComparison.Ordinal)
              && masks.Contains("<g id=\"mask-climbable\" data-bit=\"0x20\" data-label=\"climbable\" data-count=\"32\" data-rects=\"1\"", StringComparison.Ordinal)
              && masks.Contains("<g id=\"mask-support\" data-bit=\"0x80\" data-label=\"support\" data-count=\"16\" data-rects=\"8\"", StringComparison.Ordinal)
              && masks.Contains("<g id=\"mask-blocked\" data-bit=\"0xD0\" data-label=\"blocked\" data-count=\"32\" data-rects=\"1\"", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"0\" y=\"0\" width=\"16\" height=\"16\"/>", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"256\" y=\"8\" width=\"16\" height=\"8\"/>", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"16\" y=\"0\" width=\"16\" height=\"16\"/>", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"0\" y=\"24\" width=\"256\" height=\"8\"/>", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"0\" y=\"16\" width=\"16\" height=\"8\"/>", StringComparison.Ordinal)
              && masks.Contains("<rect x=\"0\" y=\"16\" width=\"256\" height=\"8\"/>", StringComparison.Ordinal)
              && !masks.Contains("<image", StringComparison.Ordinal),
                "masks layer: five hidden <g>s with their bit, label, tile count and rect count — deadly 48 tiles / 16 rects (32 on tileset A + 16 on tileset B's tile 7), land 32 / 8, climbable 32 / 1, support 16 / 8, blocked 32 / 1 (bits 4, 6, 7: the 0x80 and 0x40 tiles, one merged run across the row); the merged rects at the screens' pixels (0,0) 16 × 16, (256,8) 16 × 8 over the screen placed at (256, 8), (16,0) 16 × 16, (0,24) 256 × 8, (0,16) 16 × 8 and the blocked row (0,16) 256 × 8",
                $"bytes {masks.Length.ToString(CultureInfo.InvariantCulture)}");

        string partial = Path.Combine(directory, "partial.json");
        string spawnsOnly = Path.Combine(directory, "spawns-only.json");
        File.WriteAllText(spawnsOnly, OverlaySceneJson().Replace("\"collision\":", "\"collision_absent\":", StringComparison.Ordinal), utf8);
        string partialPayload = RunCli(["guide", "maps", spawnsOnly, "--images", images, "--out", output], out int partialExit);
        Check(partialExit == 1
              && partialPayload.Contains("carries some of spawns, collision and macro_tiles and not all three", StringComparison.Ordinal),
            "a scene carrying spawns but not the collision tables is refused by name",
            partialPayload);

        Console.WriteLine();
        Console.WriteLine("12. the layered ::map figure — the stack, the inline layer, the checkboxes, the check");

        string guide = Path.Combine(root, "layered-guide");
        WriteLayeredGuide(guide, utf8, LayeredGameText(null, null));
        string buildPayload = RunCli(["guide", "build", guide], out int buildExit);
        string page = File.ReadAllText(Path.Combine(guide, "layered.html"));
        using (JsonDocument document = JsonDocument.Parse(buildPayload))
        {
            JsonElement rootElement = document.RootElement;
            Check(buildExit == 0
                  && rootElement.GetProperty("directives").GetInt32() == 3
                  && rootElement.GetProperty("clean").GetBoolean(),
                "build: three map directives, clean, exit 0",
                buildPayload);
        }

        Check(page.Contains("<span class=\"guide-map-stack\"><img data-asset=\"img/map_one.svg\" src=\"data:image/svg+xml;base64,", StringComparison.Ordinal)
              && page.Contains("<svg class=\"guide-map-layer\" xmlns=\"http://www.w3.org/2000/svg\"", StringComparison.Ordinal)
              && page.Contains("<g id=\"family-guards-1\" data-label=\"guards\" data-count=\"1\">", StringComparison.Ordinal)
              && page.Contains("<g id=\"mask-deadly-2\" data-bit=\"0x04\" data-label=\"deadly\" data-count=\"6\" data-rects=\"2\"", StringComparison.Ordinal)
              && page.Contains("<style>", StringComparison.Ordinal)
              && page.Contains(".guide-map-stack{position:relative", StringComparison.Ordinal)
              && page.Contains("data-map-layer=\"mask-deadly-2\"", StringComparison.Ordinal)
              && page.Contains("<span>deadly</span> <code>0x04</code></label>", StringComparison.Ordinal)
              && page.Contains("data-map-layer=\"mask-land-2\"", StringComparison.Ordinal)
              && !page.Contains("data-map-layer=\"mask-deadly-1\"", StringComparison.Ordinal)
              && page.Contains("box.checked ? '' : 'none'", StringComparison.Ordinal),
            "the layered figure: the map's <img> and the overlay inlined as <svg class=\"guide-map-layer\"> inside the one stack; the layer's ids suffixed per placement (family-guards-1, mask-deadly-2) so the page keeps one id each; the masks figure carries one checkbox per group with its bit (data-map-layer=\"mask-deadly-2\", deadly 0x04); the objects figure has no checkbox; the script toggles the group's display",
            $"page {(new FileInfo(Path.Combine(guide, "layered.html")).Length).ToString(CultureInfo.InvariantCulture)} bytes");

        string checkPayload = RunCli(["guide", "check", guide], out int checkExit);
        using (JsonDocument document = JsonDocument.Parse(checkPayload))
        {
            JsonElement rootElement = document.RootElement;
            Check(checkExit == 0
                  && rootElement.GetProperty("clean").GetBoolean()
                  && rootElement.GetProperty("svgs").GetInt32() == 4,
                "guide check on the layered guide: clean, 4 inline svgs counted (two objects layers, two masks layers)",
                checkPayload);
        }

        string brokenGuide = Path.Combine(root, "layered-broken");
        WriteLayeredGuide(brokenGuide, utf8, LayeredGameText(null, null));
        File.WriteAllText(
            Path.Combine(brokenGuide, "img", "map_one.objects.svg"),
            ObjectsOverlayText.Replace("<g id=\"family-guards\"", "<image href=\"https://example.com/x.png\"/>\n<g id=\"family-guards\"", StringComparison.Ordinal),
            utf8);
        string brokenBuild = RunCli(["guide", "build", brokenGuide], out int brokenBuildExit);
        string brokenCheck = RunCli(["guide", "check", brokenGuide], out int brokenCheckExit);
        Check(brokenBuildExit == 0
              && brokenCheckExit == 1
              && brokenCheck.Contains("\"rule\":\"svg-external\"", StringComparison.Ordinal),
            "an inline overlay carrying an <image> element fails guide check's svg-external rule",
            brokenCheck);

        string missingGuide = Path.Combine(root, "layered-missing");
        WriteLayeredGuide(missingGuide, utf8, LayeredGameText("img/absent.svg", null));
        string missingBuild = RunCli(["guide", "build", missingGuide], out int missingBuildExit);
        Check(missingBuildExit == 1
              && missingBuild.Contains("\"rule\":\"missing-asset\"", StringComparison.Ordinal)
              && missingBuild.Contains("a map overlay names a file the guide does not carry", StringComparison.Ordinal),
            "an overlay naming a file the guide lacks is a missing-asset issue and the build exits 1",
            missingBuild);
    }

    static void Refuse(
        string refusals,
        UTF8Encoding utf8,
        string name,
        string label,
        string story,
        Action<string> setup,
        Func<string, bool> assert)
    {
        string directory = Path.Combine(refusals, name);
        string images = Path.Combine(directory, "img");
        string output = Path.Combine(directory, "out");
        Directory.CreateDirectory(output);
        WriteMapsImages(images, MapsScreenColours.Length);
        string scene = Path.Combine(directory, "levels.json");
        File.WriteAllText(scene, MapsSceneText, utf8);
        setup(directory);
        string payload = RunCli(["guide", "maps", scene, "--images", images, "--out", output], out int exitCode);
        Check(exitCode == 1
              && payload.Contains("\"ok\":false", StringComparison.Ordinal)
              && assert(payload)
              && Directory.GetFiles(output).Length == 0,
            $"{label}: {story} — ok:false, exit 1, no file written",
            payload);
    }
}
