using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>What one build produced: the page written (name, bytes, sha256), the counts the chapters
/// carry, and the issues it met (a note is an external url printed as text; anything else is a
/// failure and makes the build exit 1).</summary>
public sealed record GuideBuildReport(
    string File,
    long Bytes,
    string Sha256,
    int Files,
    int Lines,
    int Chapters,
    int Images,
    int AudioPlayers,
    int Assets,
    int Downloads,
    int Palettes,
    int PaletteCells,
    int Directives,
    int Figures,
    int AddressSpans,
    int CitationSpans,
    ImmutableArray<GuideIssue> Issues)
{
    public bool Clean => !Issues.Any(issue => !GuideBuilder.IsNote(issue.Rule));
}

/// <summary>
/// <c>guide build &lt;guide-dir&gt;</c> (#565): the self-contained book page, in the tree, with no
/// dependency — the guide's markdown files rendered by <see cref="GuideMarkdown"/> into the page the
/// committed <c>rick-dangerous-guide.html</c> is the reference for (its stylesheet, sidebar, filter
/// script, ids and classes are the design), every asset the markdown names inlined as a data URI,
/// every chapter link an in-page anchor, the palette placeholders filled from the manifest.
///
/// <para><b>Only what the markdown points at is inlined.</b> A file that sits in <c>img/</c> or
/// <c>audio/</c> and is named by no chapter (a catalogue, a render script) is left alone; a file the
/// markdown does name and the directory lacks is an issue and fails the build.</para>
///
/// <para><b>One page, no request.</b> Every <c>src</c> and every <c>href</c> the builder writes is a
/// data URI or an in-page <c>#anchor</c>; an external url is printed as text, never as a link.</para>
/// </summary>
public static class GuideBuilder
{
    /// <summary>The rule of an issue that is a note rather than a failure.</summary>
    public const string NoteRule = "external-link";

    public static bool IsNote(string rule) => string.Equals(rule, NoteRule, StringComparison.Ordinal);

    public static GuideBuildReport Build(string guideDirectory, string? outFile = null)
    {
        string directory = Path.GetFullPath(guideDirectory);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"guide directory not found: {guideDirectory}");
        }

        ImmutableArray<string> markdownFiles =
        [
            .. Directory.GetFiles(directory, "*.md")
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Select(name => name!)
                .OrderBy(name => name, StringComparer.Ordinal)
        ];

        GuideManifest manifest = GuideManifest.Load(directory, markdownFiles);
        if (manifest.Output.IndexOfAny(['/', '\\']) >= 0)
        {
            throw new ArgumentException($"guide.json: output must be a file name, not a path: {manifest.Output}");
        }

        var issues = new List<GuideIssue>();
        var assets = new Dictionary<string, string?>(StringComparer.Ordinal);
        var anchors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (GuideChapter chapter in manifest.Chapters)
        {
            anchors[chapter.File] = "#" + chapter.Id;
        }

        string? Asset(string relative)
        {
            string name = relative.Trim();
            if (name.StartsWith("./", StringComparison.Ordinal))
            {
                name = name[2..];
            }

            if (assets.TryGetValue(name, out string? cached))
            {
                return cached;
            }

            string? resolved = null;
            string full = Path.GetFullPath(Path.Combine(directory, name));
            if (full.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(full))
            {
                byte[] bytes = File.ReadAllBytes(full);
                resolved = "data:" + MediaType(name) + ";base64," + Convert.ToBase64String(bytes);
            }

            assets[name] = resolved;
            return resolved;
        }

        string? Anchor(string target)
        {
            string name = target.Trim();
            if (name.StartsWith("./", StringComparison.Ordinal))
            {
                name = name[2..];
            }

            return anchors.TryGetValue(name, out string? anchor) ? anchor : null;
        }

        string? Palette(string id) => manifest.Palettes.TryGetValue(id, out ImmutableArray<string> words)
            ? string.Join(' ', words)
            : null;

        var sections = new List<(GuideChapter Chapter, GuideChapterRender Render)>();
        int files = 0;
        int lines = 0;
        int images = 0;
        int audioPlayers = 0;
        int downloads = 0;
        int directives = 0;
        int figures = 0;
        int addressSpans = 0;
        int citationSpans = 0;
        foreach (GuideChapter chapter in manifest.Chapters)
        {
            string path = Path.Combine(directory, chapter.File);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"the guide lists {chapter.File} but the directory has no such file");
            }

            string markdown = File.ReadAllText(path);
            if (chapter.ShowTitle)
            {
                files++;
                lines += markdown.Count(c => c == '\n');
            }

            var renderer = new GuideMarkdown(chapter.File, chapter.Id, Asset, Anchor, Palette);
            GuideChapterRender render = renderer.Render(markdown, chapter.ShowTitle);
            sections.Add((chapter, render));
            issues.AddRange(render.Issues);
            images += render.Images;
            audioPlayers += render.AudioPlayers;
            downloads += render.Downloads;
            directives += render.Directives;
            figures += render.Figures;
            addressSpans += render.AddressSpans;
            citationSpans += render.CitationSpans;
        }

        var counts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["files"] = files.ToString(CultureInfo.InvariantCulture),
            ["lines"] = lines.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ').Replace('\u00A0', ' '),
            ["audio"] = audioPlayers.ToString(CultureInfo.InvariantCulture),
            ["chapters"] = manifest.Chapters.Length.ToString(CultureInfo.InvariantCulture),
            ["rendered"] = manifest.Rendered
        };

        string html = Compose(manifest, sections, counts);

        string outputName = outFile is null ? manifest.Output : Path.GetFileName(outFile);
        string outputPath = outFile is null ? Path.Combine(directory, manifest.Output) : Path.GetFullPath(outFile);
        if (Path.GetDirectoryName(outputPath) is { } outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
        }

        byte[] page = new UTF8Encoding(false).GetBytes(html);
        File.WriteAllBytes(outputPath, page);

        int palettes = Count(html, "class=\"sw-grid\"");
        int cells = Count(html, "<div class=\"sw\">");

        return new GuideBuildReport(
            outputName,
            page.LongLength,
            AnalysisHash.Sha256Hex(page),
            files,
            lines,
            manifest.Chapters.Length,
            images,
            audioPlayers,
            assets.Values.Count(value => value is not null),
            downloads,
            palettes,
            cells,
            directives,
            figures,
            addressSpans,
            citationSpans,
            [.. issues]);
    }

    static string Compose(
        GuideManifest manifest,
        List<(GuideChapter Chapter, GuideChapterRender Render)> sections,
        Dictionary<string, string> counts)
    {
        var html = new StringBuilder(64 * 1024);
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>").Append(GuideMarkdown.EscapeHtml(manifest.Title)).Append("</title>\n")
            .Append("<style>").Append(GuideTemplate.Style).Append("\n</style>\n</head>\n<body>\n")
            .Append("<button class=\"dl-btn\" id=\"dl\" title=\"Download this self-contained HTML file\">Download HTML</button>\n")
            .Append("<div class=\"layout\">\n<aside>\n")
            .Append("  <div class=\"brand\">\n")
            .Append("    <div class=\"mark\">").Append(GuideMarkdown.EscapeHtml(manifest.BrandMark)).Append("</div>\n")
            .Append("    <div><b>").Append(GuideMarkdown.EscapeHtml(manifest.BrandName)).Append("</b><small>")
            .Append(GuideMarkdown.EscapeHtml(manifest.BrandTag)).Append("</small></div>\n")
            .Append("  </div>\n")
            .Append("  <input class=\"search\" id=\"navsearch\" type=\"search\" placeholder=\"Filter chapters…\" aria-label=\"Filter table of contents\">\n")
            .Append("  <nav><ul>");

        foreach ((GuideChapter chapter, GuideChapterRender render) in sections)
        {
            html.Append("<li class=\"nav-item\"><a href=\"#").Append(chapter.Id).Append("\" class=\"nav-link\">")
                .Append("<span class=\"nav-k\">").Append(GuideMarkdown.EscapeHtml(chapter.Kicker)).Append("</span>")
                .Append(GuideMarkdown.EscapeHtml(chapter.Nav)).Append("</a>");
            if (render.Sections.Length > 0)
            {
                html.Append("<ul class=\"nav-subs\">");
                foreach (GuideHeading heading in render.Sections)
                {
                    html.Append("<li><a href=\"#").Append(heading.Id).Append("\" class=\"nav-sub\">")
                        .Append(GuideMarkdown.EscapeHtml(heading.Label)).Append("</a></li>");
                }

                html.Append("</ul>");
            }

            html.Append("</li>");
        }

        html.Append("</ul></nav>\n  <div class=\"sidebar-foot\">\n    ");
        var first = true;
        foreach (string line in manifest.Sidebar)
        {
            if (!first)
            {
                html.Append("<br>\n    ");
            }

            html.Append(Substitute(line, counts));
            first = false;
        }

        html.Append("\n  </div>\n</aside>\n<main>\n<div class=\"wrap\">\n<header class=\"hero\">\n")
            .Append("  <div class=\"kicker\">").Append(GuideMarkdown.EscapeHtml(manifest.Kicker)).Append("</div>\n")
            .Append("  <h1 class=\"title\">").Append(manifest.TitleHtml).Append("</h1>\n")
            .Append("  <p class=\"lede\">").Append(GuideMarkdown.EscapeHtml(manifest.Lede)).Append("</p>\n")
            .Append("  <div class=\"badges\">\n");
        foreach (GuideBadge badge in manifest.Badges)
        {
            html.Append("    <span class=\"badge").Append(string.IsNullOrEmpty(badge.Class) ? string.Empty : " " + GuideMarkdown.EscapeHtml(badge.Class)).Append("\"><b>")
                .Append(Substitute(badge.Count, counts)).Append("</b> ")
                .Append(GuideMarkdown.EscapeHtml(badge.Text)).Append("</span>\n");
        }

        html.Append("  </div>\n  <div class=\"hero-meta\">\n    ").Append(manifest.MetaHtml).Append("\n  </div>\n</header>\n");

        foreach ((GuideChapter chapter, GuideChapterRender render) in sections)
        {
            html.Append("<section class=\"chapter\" id=\"").Append(chapter.Id).Append("\">\n")
                .Append(render.Html)
                .Append("</section>\n");
        }

        html.Append("<footer>\n  ").Append(manifest.FooterHtml).Append("\n</footer>\n</div>\n</main>\n</div>\n")
            .Append("<script>").Append(GuideTemplate.Script.Replace(GuideTemplate.OutputToken, manifest.Output, StringComparison.Ordinal))
            .Append("\n</script>\n</body>\n</html>\n");
        return html.ToString();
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

    static string Substitute(string text, Dictionary<string, string> counts)
    {
        var builder = new StringBuilder(text);
        foreach ((string key, string value) in counts)
        {
            builder.Replace("{" + key + "}", value);
        }

        return builder.ToString();
    }

    static string MediaType(string name)
    {
        return Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".sndh" or ".snd" => "application/octet-stream",
            ".st" or ".msa" or ".stx" or ".prg" or ".dat" or ".bin" => "application/octet-stream",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };
    }
}
