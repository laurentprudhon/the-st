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
// ============================================================================================

using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;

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

::map{level=1 src=img/one.png}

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
                      && root.GetProperty("directives").GetInt32() == 2
                      && root.GetProperty("addressSpans").GetInt32() == 1
                      && root.GetProperty("citationSpans").GetInt32() == 1
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("issues").GetArrayLength() == 0;
        Check(counts,
            "build: 2 files, 3 chapters, 1 image, 2 players, 1 download, 1 palette with 16 chips, 2 directives, 1 address span, 1 citation, clean, exit 0",
            $"exit {exitCode}: {payload}");

        bool assets = root.GetProperty("assets").GetInt32() == 3
                      && root.GetProperty("bytes").GetInt64() > 0
                      && root.GetProperty("sha256").GetString()!.Length == 64
                      && File.Exists(fixture.Page);
        Check(assets, "build: the three referenced assets inlined (the unnamed catalogue is left alone), the page written, its sha256 recorded");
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
              && html.Contains("<p><audio controls preload=\"metadata\" src=\"data:audio/mpeg;base64,", StringComparison.Ordinal)
              && html.Contains("<a class=\"dl-file\" href=\"data:application/octet-stream;base64,", StringComparison.Ordinal)
              && html.Contains("download>one.sndh</a>", StringComparison.Ordinal)
              && html.Contains("src=\"data:audio/mpeg;base64,", StringComparison.Ordinal),
            "assets inlined: the image as image/png, the raw player as audio/mpeg, the download as octet-stream (SNDH), preload=metadata kept");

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

        Check(html.Contains("<div class=\"guide-map\" data-level=\"1\" data-src=\"data:image/png;base64,", StringComparison.Ordinal)
              && html.Contains("<p><audio controls preload=\"metadata\" src=\"data:audio/mpeg;base64,", StringComparison.Ordinal),
            "directives: ::map{level=1 src=…} becomes a data-* hook div with its src inlined; ::audio{src=…} a preload=metadata player");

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
                      && root.GetProperty("srcs").GetInt32() == 4
                      && root.GetProperty("dataUris").GetInt32() == 5
                      && root.GetProperty("palettes").GetInt32() == 1
                      && root.GetProperty("paletteCells").GetInt32() == 16
                      && root.GetProperty("collapsedLists").GetInt32() == 0
                      && root.GetProperty("bannedRules").GetInt32() == 0
                      && root.GetProperty("clean").GetBoolean()
                      && root.GetProperty("failures").GetArrayLength() == 0;
        Check(counts,
            "check: every href is an anchor that resolves or the one data URI download, 4 srcs (an image, two players, a hook's data-src), 5 data URIs decoded, 1 palette / 16 chips, clean, exit 0",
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
}
