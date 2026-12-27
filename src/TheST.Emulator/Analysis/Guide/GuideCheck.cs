using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One failed rule of <c>guide check</c>: the rule, the offending token and what is wrong.</summary>
public sealed record GuideCheckFailure(string Rule, string Token, string Detail);

/// <summary>The check's verdict on one built page: the counts it read and the failures it found.</summary>
public sealed record GuideCheckReport(
    string File,
    long Bytes,
    string Sha256,
    int Hrefs,
    int Anchors,
    int External,
    int Ids,
    int Srcs,
    int DataUris,
    int Palettes,
    int PaletteCells,
    int Directives,
    int CollapsedLists,
    int BannedTokens,
    int BannedRules,
    int Svgs,
    string Decode,
    ImmutableArray<GuideCheckFailure> Failures)
{
    public bool Clean => Failures.IsEmpty;
}

/// <summary>
/// <c>guide check &lt;guide-dir&gt;</c> (#565): the built page graded as a self-contained book — the
/// structural check, with no browser (none is on the host: the data URIs are decoded structurally
/// and the report says so).
///
/// <list type="number">
/// <item>every <c>href</c> is an in-page <c>#anchor</c> or a <c>data:</c> download — a link to a
/// sibling <c>.md</c> fails as <c>href-off-page</c>;</item>
/// <item>every <c>#anchor</c> has a matching <c>id</c> in the page (<c>dead-anchor</c>);</item>
/// <item>every <c>src</c> is a data URI and decodes as what its media type says — a PNG signature, a
/// GIF header, a JPEG signature, an MP3 frame (ID3 or sync), an SNDH's <c>SNDH</c> magic or a gzip
/// header (<c>src-not-inline</c>, <c>data-uri-bad</c>, <c>data-uri-type</c>);</item>
/// <item>no <c>http://</c>/<c>https://</c> in any <c>href</c> or <c>src</c> (<c>external-url</c>) — a url
/// printed as text is allowed, the owner's ruling;</item>
/// <item>the banned-token list when the guide carries <c>banned-tokens.txt</c> (one regex per line,
/// <c>#</c> comments, optional — not required), matched against the page's visible text
/// (<c>banned-token</c>, <c>banned-rule</c>);</item>
/// <item>no collapsed nested list — a <c>&lt;ul&gt;</c> or <c>&lt;ol&gt;</c> inside a <c>&lt;p&gt;</c>,
/// the measured pitfall of the 2026-12-22 rewrite (<c>collapsed-list</c>);</item>
/// <item>every <c>sw-grid</c> palette placeholder is filled (<c>palette-empty</c>) and no
/// <c>::name{…}</c> directive is left unexpanded (<c>directive-unexpanded</c>).</item>
/// </list>
/// </summary>
public static class GuideCheck
{
    /// <summary>The banned-token list's file name inside the guide directory, when the guide has one.</summary>
    public const string BannedTokensFile = "banned-tokens.txt";

    /// <summary>What the decode row states: structural decode, never a browser run.</summary>
    public const string DecodeStatement = "data URIs decoded structurally (signature per media type); no headless browser ran";

    static readonly Regex IdPattern = new(@"\bid=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex HrefPattern = new(@"\bhref=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex SrcPattern = new(@"\bsrc=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex DirectivePattern = new(@">\s*::[a-z][a-z0-9-]*\{", RegexOptions.CultureInvariant);
    static readonly Regex CollapsedListPattern = new(@"<p\b[^>]*>(?:(?!</p\b).)*?<(?:ul|ol)\b", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    static readonly Regex ScriptOrStylePattern = new(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    static readonly Regex TagPattern = new(@"<[^>]+>", RegexOptions.CultureInvariant);
    static readonly Regex SpacePattern = new(@"\s+", RegexOptions.CultureInvariant);
    static readonly Regex DataUriPattern = new(@"^data:([^;,]*)(;base64)?,(.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    static readonly Regex SwGridTagPattern = new(@"class=""sw-grid""([^>]*)>", RegexOptions.CultureInvariant);
    static readonly Regex AssetAttributePattern = new(@"\bdata-asset=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex IdAttributePattern = new(@"\bid=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex SvgHrefPattern = new(@"\b(?:xlink:)?href\s*=\s*""([^""]*)""", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex SvgUrlPattern = new(@"url\(\s*['""]?([^)'""]*)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex SvgImagePattern = new(@"<image\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex SvgFontPattern = new(@"@font-face|@import", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    static readonly Regex FigureFenceCodePattern = new(
        @"class=""language-(?:blocks|edges|layout|figure|bands|records|bits|grid|signals)""",
        RegexOptions.CultureInvariant);
    static readonly Regex FigureFenceTextPattern = new(
        @"^```(?:blocks|edges|layout|figure|bands|records|bits|grid|signals)\b",
        RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>Check the built page of a guide directory (the manifest's output, else the one page).</summary>
    public static GuideCheckReport Check(string guideDirectory)
    {
        string directory = Path.GetFullPath(guideDirectory);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"guide directory not found: {guideDirectory}");
        }

        string page = ResolvePage(directory);
        string banned = Path.Combine(directory, BannedTokensFile);
        return CheckFile(page, File.Exists(banned) ? banned : null);
    }

    static string ResolvePage(string directory)
    {
        string manifestPath = Path.Combine(directory, GuideManifest.FileName);
        if (File.Exists(manifestPath))
        {
            ImmutableArray<string> markdownFiles =
            [
                .. Directory.GetFiles(directory, "*.md")
                    .Select(path => Path.GetFileName(path)!)
                    .OrderBy(name => name, StringComparer.Ordinal)
            ];
            GuideManifest manifest = GuideManifest.Load(directory, markdownFiles);
            string named = Path.Combine(directory, manifest.Output);
            if (File.Exists(named))
            {
                return named;
            }
        }

        string[] pages = Directory.GetFiles(directory, "*.html");
        return pages.Length switch
        {
            1 => pages[0],
            0 => throw new FileNotFoundException($"no built page in {Path.GetFileName(directory)}: run guide build first"),
            _ => throw new ArgumentException($"more than one .html in {Path.GetFileName(directory)} and guide.json names none of them")
        };
    }

    /// <summary>Check one page file, against the banned-token list beside it (or the one named).</summary>
    public static GuideCheckReport CheckFile(string pagePath, string? bannedTokensPath = null)
    {
        string? banned = bannedTokensPath;
        if (banned is null && Path.GetDirectoryName(Path.GetFullPath(pagePath)) is { } directory)
        {
            string beside = Path.Combine(directory, BannedTokensFile);
            if (File.Exists(beside))
            {
                banned = beside;
            }
        }

        byte[] bytes = File.ReadAllBytes(pagePath);
        string html = System.Text.Encoding.UTF8.GetString(bytes);
        string file = Path.GetFileName(pagePath);
        var failures = new List<GuideCheckFailure>();

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in IdPattern.Matches(html))
        {
            ids.Add(match.Groups[1].Value);
        }

        int hrefs = 0;
        int anchors = 0;
        int external = 0;
        int srcs = 0;
        int dataUris = 0;
        int palettes = 0;
        int paletteCells = 0;

        foreach (Match match in HrefPattern.Matches(html))
        {
            hrefs++;
            string target = match.Groups[1].Value;
            if (target.StartsWith('#'))
            {
                anchors++;
                if (!ids.Contains(target[1..]))
                {
                    failures.Add(new GuideCheckFailure("dead-anchor", target, "no element in the page carries this id"));
                }
            }
            else if (target.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                Decode(target, failures, ref dataUris);
            }
            else if (IsExternal(target))
            {
                external++;
                failures.Add(new GuideCheckFailure("external-url", target, "a link points outside the page"));
            }
            else
            {
                failures.Add(new GuideCheckFailure("href-off-page", target, "a link is neither an in-page anchor nor a data URI"));
            }
        }

        foreach (Match match in SrcPattern.Matches(html))
        {
            srcs++;
            string target = match.Groups[1].Value;
            if (target.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                Decode(target, failures, ref dataUris);
            }
            else if (IsExternal(target))
            {
                external++;
                failures.Add(new GuideCheckFailure("external-url", target, "a src points outside the page"));
            }
            else
            {
                failures.Add(new GuideCheckFailure("src-not-inline", target, "a src is not a data URI"));
            }
        }

        int scan = 0;
        while ((scan = html.IndexOf("class=\"sw-grid\"", scan, StringComparison.Ordinal)) >= 0)
        {
            palettes++;
            Match tag = SwGridTagPattern.Match(html, scan);
            Match id = tag.Success ? IdAttributePattern.Match(tag.Groups[1].Value) : Match.Empty;
            string token = id.Success ? "#" + id.Groups[1].Value : "sw-grid";
            int close = html.IndexOf('>', scan);
            string after = close >= 0 ? html[(close + 1)..] : string.Empty;
            if (!after.StartsWith("<div class=\"sw\">", StringComparison.Ordinal))
            {
                failures.Add(new GuideCheckFailure("palette-empty", token, "a sw-grid placeholder carries no chips"));
            }

            scan = close >= 0 ? close : scan + 1;
        }

        int cell = 0;
        while ((cell = html.IndexOf("<div class=\"sw\">", cell, StringComparison.Ordinal)) >= 0)
        {
            paletteCells++;
            cell += 4;
        }

        int directives = 0;
        foreach (Match match in DirectivePattern.Matches(html))
        {
            directives++;
            string snippet = html[match.Index..Math.Min(html.Length, match.Index + 40)].Replace('\n', ' ');
            failures.Add(new GuideCheckFailure("directive-unexpanded", snippet.TrimStart('>', ' ', '\n'), "a ::name{…} directive was not expanded"));
        }

        int collapsed = 0;
        foreach (Match match in CollapsedListPattern.Matches(html))
        {
            collapsed++;
            string snippet = match.Value.Replace('\n', ' ');
            failures.Add(new GuideCheckFailure("collapsed-list", snippet.Length > 60 ? snippet[..60] : snippet, "a list is nested inside a paragraph (the 2026-12-22 rewrite's pitfall)"));
        }

        // the deduped asset references (#566): a tag carrying data-asset with no data URI of its own
        // must be bound by a first occurrence that carries the same key and its data URI
        var bound = new HashSet<string>(StringComparer.Ordinal);
        var referenced = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match match in TagPattern.Matches(ScriptOrStylePattern.Replace(html, " ")))
        {
            string tag = match.Value;
            Match asset = AssetAttributePattern.Match(tag);
            if (!asset.Success)
            {
                continue;
            }

            string key = asset.Groups[1].Value;
            referenced.Add(key);
            Match src = SrcPattern.Match(tag);
            Match href = HrefPattern.Match(tag);
            bool inline = (src.Success && src.Groups[1].Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                          || (href.Success && href.Groups[1].Value.StartsWith("data:", StringComparison.OrdinalIgnoreCase));
            if (inline)
            {
                bound.Add(key);
            }
        }

        foreach (string key in referenced)
        {
            if (!bound.Contains(key))
            {
                failures.Add(new GuideCheckFailure("asset-unbound", key, "a data-asset reference has no occurrence carrying its data URI"));
            }
        }

        // the figures (#571): an inline <svg> carries no external reference, and no figure fence is
        // left unrendered in the page
        int svgs = 0;
        int scanAt = 0;
        while ((scanAt = html.IndexOf("<svg", scanAt, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int close = html.IndexOf("</svg>", scanAt, StringComparison.OrdinalIgnoreCase);
            if (close < 0)
            {
                break;
            }

            svgs++;
            string region = html[scanAt..(close + 6)];
            foreach (Match match in SvgHrefPattern.Matches(region))
            {
                string target = match.Groups[1].Value;
                if (!target.StartsWith('#'))
                {
                    failures.Add(new GuideCheckFailure("svg-external", Snippet(target), "an inline svg carries an href that is not an in-page anchor"));
                }
            }

            foreach (Match match in SvgUrlPattern.Matches(region))
            {
                string target = match.Groups[1].Value.Trim();
                if (!target.StartsWith('#'))
                {
                    failures.Add(new GuideCheckFailure("svg-external", Snippet(target), "an inline svg references a url that is not an id in the page"));
                }
            }

            foreach (Match match in SvgImagePattern.Matches(region))
            {
                failures.Add(new GuideCheckFailure("svg-external", "<image>", "an inline svg carries an <image> element: the page must stay one file"));
            }

            foreach (Match match in SvgFontPattern.Matches(region))
            {
                failures.Add(new GuideCheckFailure("svg-external", match.Value, "an inline svg carries a webfont rule"));
            }

            scanAt = close + 6;
        }

        foreach (Match match in FigureFenceCodePattern.Matches(html))
        {
            failures.Add(new GuideCheckFailure("figure-unexpanded", match.Value, "a figure fence was left to render as a code block"));
        }

        foreach (Match match in FigureFenceTextPattern.Matches(html))
        {
            failures.Add(new GuideCheckFailure("figure-unexpanded", match.Value.Trim(), "a figure fence was left unrendered in the page"));
        }

        int bannedTokens = 0;
        int bannedRules = 0;
        if (banned is not null)
        {
            string text = VisibleText(html);
            string[] lines = File.ReadAllLines(banned);
            for (int lineNumber = 0; lineNumber < lines.Length; lineNumber++)
            {
                string line = lines[lineNumber].Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                bannedRules++;
                Regex rule;
                try
                {
                    rule = new Regex(line, RegexOptions.CultureInvariant);
                }
                catch (ArgumentException exception)
                {
                    failures.Add(new GuideCheckFailure("banned-rule", line, "line " + (lineNumber + 1).ToString(CultureInfo.InvariantCulture) + ": " + exception.Message));
                    continue;
                }

                foreach (Match match in rule.Matches(text))
                {
                    bannedTokens++;
                    failures.Add(new GuideCheckFailure("banned-token", match.Value, "banned-tokens.txt line " + (lineNumber + 1).ToString(CultureInfo.InvariantCulture) + ": " + line));
                }
            }
        }

        return new GuideCheckReport(
            file,
            bytes.LongLength,
            AnalysisHash.Sha256Hex(bytes),
            hrefs,
            anchors,
            external,
            ids.Count,
            srcs,
            dataUris,
            palettes,
            paletteCells,
            directives,
            collapsed,
            bannedTokens,
            bannedRules,
            svgs,
            DecodeStatement,
            [.. failures]);
    }

    static bool IsExternal(string target)
    {
        return target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
               target.StartsWith("//", StringComparison.Ordinal);
    }

    static void Decode(string uri, List<GuideCheckFailure> failures, ref int decoded)
    {
        Match match = DataUriPattern.Match(uri);
        if (!match.Success || !match.Groups[2].Success)
        {
            failures.Add(new GuideCheckFailure("data-uri-bad", Snippet(uri), "not a base64 data URI"));
            return;
        }

        string mediaType = match.Groups[1].Value.ToLowerInvariant();
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(match.Groups[3].Value);
        }
        catch (FormatException)
        {
            failures.Add(new GuideCheckFailure("data-uri-bad", Snippet(uri), "the base64 payload does not decode"));
            return;
        }

        if (bytes.Length == 0)
        {
            failures.Add(new GuideCheckFailure("data-uri-bad", Snippet(uri), "the data URI carries no bytes"));
            return;
        }

        bool ok = mediaType switch
        {
            "image/png" => StartsWith(bytes, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            "image/gif" => StartsWith(bytes, [0x47, 0x49, 0x46, 0x38]),
            "image/jpeg" => StartsWith(bytes, [0xFF, 0xD8, 0xFF]),
            "image/webp" => bytes.Length >= 12 && StartsWith(bytes, [0x52, 0x49, 0x46, 0x46]) && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            "audio/mpeg" => StartsWith(bytes, [0x49, 0x44, 0x33]) ||
                            (bytes.Length >= 2 && bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0),
            "audio/wav" => bytes.Length >= 12 && StartsWith(bytes, [0x52, 0x49, 0x46, 0x46]) && bytes[8] == 0x57 && bytes[9] == 0x41 && bytes[10] == 0x56 && bytes[11] == 0x45,
            "application/octet-stream" => StartsWith(bytes, [0x1F, 0x8B]) || HasMagic(bytes, "SNDH", 64),
            "image/svg+xml" => true,
            _ => false
        };

        if (!ok)
        {
            failures.Add(new GuideCheckFailure("data-uri-bad", Snippet(uri), "the decoded bytes are not a " + mediaType + " payload"));
            return;
        }

        decoded++;
    }

    static bool StartsWith(byte[] bytes, ReadOnlySpan<byte> signature)
    {
        return bytes.AsSpan().StartsWith(signature);
    }

    static bool HasMagic(byte[] bytes, string magic, int window)
    {
        ReadOnlySpan<byte> span = bytes.AsSpan(0, Math.Min(bytes.Length, window));
        return span.IndexOf(System.Text.Encoding.ASCII.GetBytes(magic)) >= 0;
    }

    static string Snippet(string value)
    {
        int comma = value.IndexOf(',');
        string head = comma >= 0 ? value[..comma] : value;
        return head.Length > 60 ? head[..60] : head;
    }

    static string VisibleText(string html)
    {
        string text = ScriptOrStylePattern.Replace(html, " ");
        text = TagPattern.Replace(text, " ");
        text = text
            .Replace("&amp;", "&", StringComparison.Ordinal)
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&quot;", "\"", StringComparison.Ordinal)
            .Replace("&#39;", "'", StringComparison.Ordinal)
            .Replace("&nbsp;", " ", StringComparison.Ordinal);
        return SpacePattern.Replace(text, " ");
    }
}
