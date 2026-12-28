using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>Something the builder could not resolve while rendering: the rule, the markdown file,
/// the token and what was wrong. A missing asset or an unresolved link is an issue (the build fails);
/// an external URL printed as text is a note the report carries.</summary>
public sealed record GuideIssue(string Rule, string File, string Token, string Detail);

/// <summary>One rendered h2 of a chapter: its anchor id and its plain-text label for the sidebar.</summary>
public sealed record GuideHeading(string Id, string Label);

/// <summary>One chapter's render: the section's inner html (heading included when printed), its h2s,
/// the assets it inlined and the issues it recorded.</summary>
public sealed record GuideChapterRender(
    string Html,
    ImmutableArray<GuideHeading> Sections,
    int Images,
    int AudioPlayers,
    int Downloads,
    int Directives,
    int AddressSpans,
    int CitationSpans,
    int Figures,
    ImmutableArray<GuideIssue> Issues);

/// <summary>
/// The markdown subset the guide uses, rendered to the page's html (#565): the subset Python-Markdown
/// rendered for the scratch builder, kept to what the book's chapters actually carry — ATX headings,
/// paragraphs, fenced code, pipe tables, ordered/unordered lists nested four spaces deep, blockquotes,
/// raw HTML blocks passed through, and the inline syntax: code spans classified <c>code</c> /
/// <c>code addr</c> (a hex value of three or more digits) / <c>code cite</c> (an address written with
/// a value: <c>0x03DB1A = 0xFF</c>), images with <c>{: .cls }</c> attributes, links, <c>**bold**</c>
/// and <c>*italic*</c>.
///
/// <para><b>Links stay in the page.</b> A link to a sibling chapter file is mapped to that chapter's
/// anchor (<see cref="Func{T, TResult}"/> anchor); an in-page <c>#…</c> link is kept; an external URL
/// is printed as text with its url beside it, never as a link; anything else is resolved as a guide
/// asset (a data URI) or recorded as an unresolved link.</para>
///
/// <para><b>Code spans are resolved before the inline pass and fenced blocks are never touched by
/// it</b>: the <c>0x…</c> inside a code block stays plain text and is not wrapped in a <c>code</c>
/// span.</para>
/// </summary>
public sealed class GuideMarkdown
{
    const string SlotOpen = "\u0001";
    const string SlotClose = "\u0002";

    static readonly Regex CodeSpanPattern = new("`([^`]+)`", RegexOptions.CultureInvariant);
    static readonly Regex ImagePattern = new(@"!\[([^\]]*)\]\(([^)]+)\)(?:\{:\s*([^}]*?)\s*\})?", RegexOptions.CultureInvariant);
    static readonly Regex LinkPattern = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.CultureInvariant);
    static readonly Regex TagPattern = new(@"</?[A-Za-z][^>]*>", RegexOptions.CultureInvariant);
    static readonly Regex SlotPattern = new("\u0001(\\d+)\u0002", RegexOptions.CultureInvariant);
    static readonly Regex BoldPattern = new(@"\*\*([^*]+)\*\*", RegexOptions.CultureInvariant);
    static readonly Regex ItalicPattern = new(@"\*([^*\s][^*]*?)\*", RegexOptions.CultureInvariant);
    static readonly Regex AddressPattern = new(@"^0x[0-9A-Fa-f]{3,}$", RegexOptions.CultureInvariant);
    static readonly Regex CitationPattern = new(@"^0x[0-9A-Fa-f]{3,}\s*=\s*0x[0-9A-Fa-f]+$", RegexOptions.CultureInvariant);
    static readonly Regex DirectivePattern = new(@"^::([a-z][a-z0-9-]*)\{(.*)\}\s*$", RegexOptions.CultureInvariant);
    static readonly Regex FencePattern = new(@"^```(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex HeadingPattern = new(@"^(#{1,6})\s+(.*?)\s*$", RegexOptions.CultureInvariant);
    static readonly Regex TableDividerPattern = new(@"^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?\s*$", RegexOptions.CultureInvariant);
    static readonly Regex ListMarkerPattern = new(@"^( *)([-*+]|\d+\.) +(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex RawBlockPattern = new(@"^<\/?([A-Za-z][A-Za-z0-9]*)[\s>/]", RegexOptions.CultureInvariant);
    static readonly Regex AttributePattern = new(@"(?<![A-Za-z-])(src|href)=""([^""]*)""", RegexOptions.CultureInvariant);
    static readonly Regex BareCodeTagPattern = new(@"<code>", RegexOptions.CultureInvariant);
    static readonly Regex SwGridPattern = new(@"<div class=""sw-grid""([^>]*)></div>", RegexOptions.CultureInvariant);

    /// <summary>A map overlay's layer group: <c>&lt;g id="mask-deadly-3" data-bit="0x04" data-label="deadly" …&gt;</c>.</summary>
    static readonly Regex LayerGroupPattern = new(@"<g id=""(mask-[a-z]+-\d+)"" data-bit=""(0x[0-9A-F]{2})"" data-label=""([^""]*)""", RegexOptions.CultureInvariant);

    static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "canvas", "details", "div", "dl", "fieldset",
        "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr",
        "iframe", "li", "main", "nav", "ol", "p", "pre", "script", "section", "style", "svg", "table",
        "ul", "video"
    };

    readonly string _file;
    readonly string _chapterId;
    readonly Func<string, string?> _asset;
    readonly Func<string, string?> _anchor;
    readonly Func<string, string?> _palette;
    readonly Func<string, string?> _rawAsset;

    readonly List<GuideIssue> _issues = [];
    readonly List<GuideHeading> _sections = [];
    readonly List<string> _slots = [];
    readonly StringBuilder _body = new();

    int _s2;
    int _s3;
    int[] _layerCounter;
    int _images;
    int _audioPlayers;
    int _downloads;
    int _directives;
    int _addressSpans;
    int _citationSpans;
    int _figures;

    /// <param name="file">the markdown file's name (what an issue names)</param>
    /// <param name="chapterId">the chapter's anchor id, also each h2's prefix</param>
    /// <param name="asset">a guide-relative path to its data URI, null when the file is missing</param>
    /// <param name="anchor">a sibling markdown file name to its <c>#anchor</c>, null when not a chapter</param>
    /// <param name="palette">a <c>sw-grid</c> id to its sixteen colour words, null when unknown</param>
    /// <param name="rawAsset">a guide-relative path to its file text (the map overlays' SVG sources), null when missing</param>
    /// <param name="layerCounter">one build's shared overlay-layer counter (the layers' ids stay unique across the chapters)</param>
    public GuideMarkdown(
        string file,
        string chapterId,
        Func<string, string?> asset,
        Func<string, string?> anchor,
        Func<string, string?> palette,
        Func<string, string?>? rawAsset = null,
        int[]? layerCounter = null)
    {
        _file = file;
        _chapterId = chapterId;
        _asset = asset;
        _anchor = anchor;
        _palette = palette;
        _rawAsset = rawAsset ?? (_ => null);
        _layerCounter = layerCounter ?? new int[1];
    }

    public GuideChapterRender Render(string markdown, bool showTitle)
    {
        string normalized = markdown.Replace("\r\n", "\n", StringComparison.Ordinal);
        string[] lines = normalized.Split('\n');
        GuideFigurePlan figures = GuideFigureKit.Plan(_file, _chapterId, lines);
        _issues.AddRange(figures.Issues);
        int index = 0;
        while (index < lines.Length)
        {
            string line = lines[index];
            if (line.Trim().Length == 0)
            {
                index++;
                continue;
            }

            Match fence = FencePattern.Match(line);
            Match heading = HeadingPattern.Match(line);
            Match directive = DirectivePattern.Match(line);
            Match raw = RawBlockPattern.Match(line);
            if (fence.Success)
            {
                if (figures.Fences.Contains(index))
                {
                    // a figure fence: the primary renders the figure in place, its companions are consumed
                    if (figures.Figures.TryGetValue(index, out string? figureHtml))
                    {
                        _body.Append(figureHtml);
                        _figures++;
                    }

                    index = SkipFence(lines, index);
                }
                else
                {
                    RenderFence(lines, ref index, fence.Groups[1].Value.Trim());
                }
            }
            else if (heading.Success)
            {
                RenderHeading(heading, showTitle);
                index++;
            }
            else if (line.StartsWith('|') && index + 1 < lines.Length && TableDividerPattern.IsMatch(lines[index + 1]))
            {
                RenderTable(lines, ref index);
            }
            else if (directive.Success)
            {
                RenderDirective(directive);
                index++;
            }
            else if (line.StartsWith('>'))
            {
                RenderQuote(lines, ref index);
            }
            else if (ListMarkerPattern.IsMatch(line))
            {
                RenderList(lines, ref index, _body);
            }
            else if (raw.Success && BlockTags.Contains(raw.Groups[1].Value))
            {
                RenderRawBlock(lines, ref index, raw.Groups[1].Value);
            }
            else
            {
                RenderParagraph(lines, ref index);
            }
        }

        return new GuideChapterRender(
            _body.ToString(),
            [.. _sections],
            _images,
            _audioPlayers,
            _downloads,
            _directives,
            _addressSpans,
            _citationSpans,
            _figures,
            [.. _issues]);
    }

    /// <summary>The line after the closing fence of the fence opened at <paramref name="index"/>.</summary>
    static int SkipFence(string[] lines, int index)
    {
        index++;
        while (index < lines.Length && !lines[index].StartsWith("```", StringComparison.Ordinal))
        {
            index++;
        }

        return index < lines.Length ? index + 1 : index;
    }

    // =========================================================================================
    // blocks
    // =========================================================================================

    void RenderFence(string[] lines, ref int index, string language)
    {
        index++;
        var code = new StringBuilder();
        while (index < lines.Length && !lines[index].StartsWith("```", StringComparison.Ordinal))
        {
            code.Append(EscapeCode(lines[index])).Append('\n');
            index++;
        }

        if (index < lines.Length)
        {
            index++;
        }

        _body.Append("<pre class=\"codeblock\"><code");
        if (language.Length > 0)
        {
            _body.Append(" class=\"language-").Append(language).Append("\"");
        }

        _body.Append('>').Append(code).Append("</code></pre>\n");
    }

    void RenderHeading(Match heading, bool showTitle)
    {
        int level = heading.Groups[1].Value.Length;
        string raw = heading.Groups[2].Value;
        if (level == 1)
        {
            if (!showTitle)
            {
                return;
            }

            _body.Append("<h1 id=\"").Append(_chapterId).Append("\">").Append(Inline(raw)).Append("</h1>\n");
            return;
        }

        if (level == 2)
        {
            _s2++;
            _s3 = 0;
            string id = _chapterId + "-s" + _s2.ToString(CultureInfo.InvariantCulture);
            _sections.Add(new GuideHeading(id, PlainText(raw)));
            _body.Append("<h2 id=\"").Append(id).Append("\">").Append(Inline(raw)).Append("</h2>\n");
            return;
        }

        if (level == 3)
        {
            _s3++;
            string id = _chapterId + "-s" + _s2.ToString(CultureInfo.InvariantCulture) + "-" + _s3.ToString(CultureInfo.InvariantCulture);
            _body.Append("<h3 id=\"").Append(id).Append("\">").Append(Inline(raw)).Append("</h3>\n");
            return;
        }

        _body.Append("<h").Append(level).Append('>').Append(Inline(raw)).Append("</h").Append(level).Append(">\n");
    }

    void RenderTable(string[] lines, ref int index)
    {
        List<string> header = SplitRow(lines[index]);
        index += 2;
        var rows = new List<List<string>>();
        while (index < lines.Length && lines[index].TrimStart().StartsWith('|'))
        {
            rows.Add(SplitRow(lines[index]));
            index++;
        }

        _body.Append("<div class=\"table-wrap\"><table>\n<thead>\n<tr>\n");
        foreach (string cell in header)
        {
            _body.Append("<th>").Append(Inline(cell)).Append("</th>\n");
        }

        _body.Append("</tr>\n</thead>\n<tbody>\n");
        foreach (List<string> row in rows)
        {
            _body.Append("<tr>\n");
            for (int column = 0; column < header.Count; column++)
            {
                string cell = column < row.Count ? row[column] : string.Empty;
                _body.Append("<td>").Append(Inline(cell)).Append("</td>\n");
            }

            _body.Append("</tr>\n");
        }

        _body.Append("</tbody>\n</table></div>\n");
    }

    static List<string> SplitRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        var cells = new List<string>();
        var cell = new StringBuilder();
        bool inCode = false;
        foreach (char c in trimmed)
        {
            if (c == '`')
            {
                inCode = !inCode;
            }

            if (c == '|' && !inCode)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                continue;
            }

            cell.Append(c);
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    void RenderQuote(string[] lines, ref int index)
    {
        var quoted = new StringBuilder();
        while (index < lines.Length && lines[index].StartsWith('>'))
        {
            string text = lines[index][1..];
            if (text.StartsWith(' '))
            {
                text = text[1..];
            }

            if (quoted.Length > 0)
            {
                quoted.Append('\n');
            }

            quoted.Append(text);
            index++;
        }

        _body.Append("<blockquote>\n<p>").Append(Inline(quoted.ToString())).Append("</p>\n</blockquote>\n");
    }

    sealed record Marker(int Indent, char Kind, int Number, string Rest);

    static Marker? ParseMarker(string line)
    {
        Match match = ListMarkerPattern.Match(line);
        if (!match.Success)
        {
            return null;
        }

        string token = match.Groups[2].Value;
        bool ordered = token[^1] == '.';
        int number = ordered
            ? int.Parse(token[..^1], NumberStyles.None, CultureInfo.InvariantCulture)
            : 1;
        return new Marker(match.Groups[1].Length, ordered ? 'o' : 'u', number, match.Groups[3].Value);
    }

    static int LeadingSpaces(string line)
    {
        int count = 0;
        while (count < line.Length && line[count] == ' ')
        {
            count++;
        }

        return count;
    }

    void RenderList(string[] lines, ref int index, StringBuilder target)
    {
        Marker first = ParseMarker(lines[index])!;
        int indent = first.Indent;
        char kind = first.Kind;
        int start = first.Number;
        var items = new StringBuilder();
        while (index < lines.Length)
        {
            Marker? marker = ParseMarker(lines[index]);
            if (marker is null || marker.Indent != indent || marker.Kind != kind)
            {
                break;
            }

            var text = new StringBuilder(marker.Rest);
            var children = new StringBuilder();
            index++;
            while (index < lines.Length)
            {
                string line = lines[index];
                if (line.Trim().Length == 0)
                {
                    int next = index + 1;
                    while (next < lines.Length && lines[next].Trim().Length == 0)
                    {
                        next++;
                    }

                    if (next >= lines.Length)
                    {
                        index = next;
                        break;
                    }

                    Marker? after = ParseMarker(lines[next]);
                    bool continues = (after is not null && after.Indent >= indent) || LeadingSpaces(lines[next]) > indent;
                    if (!continues)
                    {
                        index = next;
                        break;
                    }

                    index = next;
                    continue;
                }

                Marker? child = ParseMarker(line);
                if (child is not null)
                {
                    if (child.Indent > indent)
                    {
                        RenderList(lines, ref index, children);
                        continue;
                    }

                    break;
                }

                int lead = LeadingSpaces(line);
                if (lead > indent)
                {
                    text.Append('\n').Append(line[indent..]);
                    index++;
                    continue;
                }

                break;
            }

            items.Append("<li>").Append(Inline(text.ToString())).Append(children).Append("</li>\n");
        }

        if (kind == 'u')
        {
            target.Append("<ul>\n");
        }
        else if (start == 1)
        {
            target.Append("<ol>\n");
        }
        else
        {
            target.Append("<ol start=\"").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\">\n");
        }

        target.Append(items).Append(kind == 'u' ? "</ul>\n" : "</ol>\n");
    }

    void RenderRawBlock(string[] lines, ref int index, string tag)
    {
        var open = new Regex("<" + tag + @"[\s>/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var close = new Regex("</" + tag + "\\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var block = new List<string>();
        int depth = 0;
        do
        {
            string line = lines[index];
            index++;
            block.Add(line);
            depth += open.Matches(line).Count - close.Matches(line).Count;
        }
        while (depth > 0 && index < lines.Length);

        foreach (string line in block)
        {
            _body.Append(TransformRawLine(line)).Append('\n');
        }
    }

    string TransformRawLine(string line)
    {
        if (line.Contains("class=\"dl-file\"", StringComparison.Ordinal))
        {
            _downloads++;
        }

        string result = BareCodeTagPattern.Replace(line, "<code class=\"code\">");
        result = SwGridPattern.Replace(result, match => FillGrid(match.Groups[1].Value));
        result = AttributePattern.Replace(result, match => InlineAttribute(match.Groups[1].Value, match.Groups[2].Value));
        return result;
    }

    string FillGrid(string attributes)
    {
        Match id = Regex.Match(attributes, @"id=""([^""]+)""", RegexOptions.CultureInvariant);
        if (!id.Success)
        {
            _issues.Add(new GuideIssue("palette-unknown", _file, "sw-grid", "a sw-grid placeholder has no id"));
            return "<div class=\"sw-grid\"" + attributes + "></div>";
        }

        string gridId = id.Groups[1].Value;
        string? words = _palette(gridId);
        if (words is null)
        {
            _issues.Add(new GuideIssue("palette-unknown", _file, gridId, "no palette for this sw-grid id in guide.json"));
            return "<div class=\"sw-grid\"" + attributes + "></div>";
        }

        var builder = new StringBuilder("<div class=\"sw-grid\"").Append(attributes).Append('>');
        string[] entries = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int colour = 0; colour < entries.Length; colour++)
        {
            string word = entries[colour];
            if (word.Length != 4 ||
                !int.TryParse(word, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
            {
                _issues.Add(new GuideIssue("palette-bad-word", _file, word, "a palette word is four hex digits (a 9-bit 0RGB colour)"));
                continue;
            }

            // The ST colour word's three 3-bit components; the page shows each as one hex digit and
            // the chip as the 8-bit colour where a component v maps to the nibble 2v, twice
            // (v = 6 -> cc, v = 4 -> 88, v = 1 -> 22).
            int red = (value >> 8) & 7;
            int green = (value >> 4) & 7;
            int blue = value & 7;
            string redDigit = HexNibble(red * 2);
            string greenDigit = HexNibble(green * 2);
            string blueDigit = HexNibble(blue * 2);
            string hex = redDigit + redDigit + greenDigit + greenDigit + blueDigit + blueDigit;
            builder.Append("<div class=\"sw\"><span class=\"chip\" style=\"background:#")
                .Append(hex)
                .Append("\"></span><b>")
                .Append(colour.ToString(CultureInfo.InvariantCulture))
                .Append("</b><small>$")
                .Append(HexNibble(red)).Append(HexNibble(green)).Append(HexNibble(blue))
                .Append("</small></div>");
        }

        builder.Append("</div>");
        return builder.ToString();
    }

    static string HexNibble(int value) => value.ToString("x1", CultureInfo.InvariantCulture);

    string InlineAttribute(string name, string value)
    {
        if (value.StartsWith('#') || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return name + "=\"" + value + "\"";
        }

        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            _issues.Add(new GuideIssue("external-url", _file, value, "a raw html attribute points at an external url"));
            return name + "=\"" + value + "\"";
        }

        string? resolved = _asset(value);
        if (resolved is null)
        {
            _issues.Add(new GuideIssue("missing-asset", _file, value, "a raw html attribute names a file the guide does not carry"));
            return name + "=\"" + value + "\"";
        }

        return name + "=\"" + resolved + "\"";
    }

    void RenderDirective(Match directive)
    {
        string name = directive.Groups[1].Value;
        List<KeyValuePair<string, string>> pairs = ParsePairs(directive.Groups[2].Value);
        _directives++;
        if (name == "audio")
        {
            string src = pairs.FirstOrDefault(pair => pair.Key == "src").Value ?? string.Empty;
            string? resolved = ResolveAsset(src);
            if (resolved is null)
            {
                _issues.Add(new GuideIssue("missing-asset", _file, src, "an audio directive names a file the guide does not carry"));
            }

            _audioPlayers++;
            _body.Append("<p><audio controls preload=\"metadata\" src=\"").Append(resolved ?? src)
                .Append("\"></audio></p>\n");
            return;
        }

        if (name == "map")
        {
            // the interactive level map (#566): a one-screen-wide figure whose button opens the same
            // picture at 1:1 in a scrollable pane — the template's script toggles the figure's "open"
            // class, the CSS sizes the pane, and the picture stays one <img> (its bytes are not
            // written twice for the thumbnail and the pane). The optional overlays (#567) are
            // inlined as a <svg class="guide-map-layer"> stacked over the <img>: the objects layer
            // (spawn symbols and legend) and/or the masks layer (per-tile collision masks, one
            // hidden <g id="mask-…"> per type, each with a checkbox inside the figure).
            string src = pairs.FirstOrDefault(pair => pair.Key == "src").Value ?? string.Empty;
            string level = pairs.FirstOrDefault(pair => pair.Key == "level").Value ?? string.Empty;
            string width = pairs.FirstOrDefault(pair => pair.Key == "width").Value ?? string.Empty;
            string height = pairs.FirstOrDefault(pair => pair.Key == "height").Value ?? string.Empty;
            string caption = pairs.FirstOrDefault(pair => pair.Key == "caption").Value ?? string.Empty;
            string objects = pairs.FirstOrDefault(pair => pair.Key == "objects").Value ?? string.Empty;
            string masks = pairs.FirstOrDefault(pair => pair.Key == "masks").Value ?? string.Empty;
            string? resolved = ResolveAsset(src);
            if (resolved is null)
            {
                _issues.Add(new GuideIssue("missing-asset", _file, src, "a map directive names a file the guide does not carry"));
            }

            string? objectsLayer = objects.Length > 0 ? LayerSvg(objects) : null;
            string? masksLayer = masks.Length > 0 ? LayerSvg(masks) : null;

            string dimensions = width.Length > 0 && height.Length > 0
                ? width + " × " + height + " pixels"
                : string.Empty;
            string alt = caption.Length > 0
                ? caption
                : "The stitched level map" + (dimensions.Length > 0 ? " — " + dimensions : string.Empty);
            _body.Append("<figure class=\"guide-map\"");
            if (level.Length > 0)
            {
                _body.Append(" data-level=\"").Append(EscapeQuotes(level)).Append('"');
            }

            _body.Append(">\n<button type=\"button\" class=\"guide-map-open\" aria-label=\"Open the map at 1:1")
                .Append(dimensions.Length > 0 ? " — " + EscapeQuotes(dimensions) : string.Empty)
                .Append("\">");
            if (objectsLayer is not null || masksLayer is not null)
            {
                _body.Append("<span class=\"guide-map-stack\">");
            }

            _body.Append("<img src=\"").Append(resolved ?? src).Append("\" alt=\"").Append(EscapeQuotes(alt)).Append('"');
            if (width.Length > 0 && height.Length > 0)
            {
                _body.Append(" width=\"").Append(EscapeQuotes(width)).Append("\" height=\"")
                    .Append(EscapeQuotes(height)).Append('"');
            }

            _body.Append('>');
            if (objectsLayer is not null)
            {
                _body.Append(objectsLayer);
            }

            if (masksLayer is not null)
            {
                _body.Append(masksLayer);
            }

            if (objectsLayer is not null || masksLayer is not null)
            {
                _body.Append("</span>");
            }

            _body.Append("</button>\n<button type=\"button\" class=\"guide-map-close\" aria-label=\"Close the map\">Close the map</button>\n")
                .Append("<span class=\"guide-map-hint\">click the map to open it at 1:1")
                .Append(dimensions.Length > 0 ? " — " + dimensions : string.Empty)
                .Append("</span>\n");
            if (masksLayer is not null)
            {
                // one checkbox per mask type, inside the figure and outside the 1:1 pane: the
                // groups are the overlay's own (their id, bit and label are what guide maps wrote)
                _body.Append("<div class=\"guide-map-controls\">\n");
                foreach (Match group in LayerGroupPattern.Matches(masksLayer))
                {
                    string id = group.Groups[1].Value;
                    string bit = group.Groups[2].Value;
                    string label = group.Groups[3].Value;
                    _body.Append("  <label class=\"guide-map-check\"><input type=\"checkbox\" data-map-layer=\"")
                        .Append(id).Append("\"> <span>").Append(EscapeHtml(label)).Append("</span> <code>")
                        .Append(bit).Append("</code></label>\n");
                }

                _body.Append("</div>\n");
            }

            if (caption.Length > 0)
            {
                _body.Append("<figcaption>").Append(EscapeHtml(caption)).Append("</figcaption>\n");
            }

            _body.Append("</figure>\n");
            return;
        }

        _body.Append("<div class=\"guide-").Append(name).Append('"');
        foreach ((string key, string value) in pairs)
        {
            string attribute = key.StartsWith("data-", StringComparison.Ordinal) ? key : "data-" + key;
            string written = key is "src" or "href" ? ResolveAsset(value) ?? value : value;
            _body.Append(' ').Append(attribute).Append("=\"").Append(EscapeQuotes(written)).Append('"');
        }

        _body.Append("></div>\n");
    }

    static List<KeyValuePair<string, string>> ParsePairs(string text)
    {
        var pairs = new List<KeyValuePair<string, string>>();
        int index = 0;
        while (index < text.Length)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            if (index >= text.Length)
            {
                break;
            }

            int start = index;
            while (index < text.Length && text[index] != '=' && !char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            string key = text[start..index].ToLowerInvariant();
            string value = string.Empty;
            if (index < text.Length && text[index] == '=')
            {
                index++;
                if (index < text.Length && text[index] == '"')
                {
                    index++;
                    int close = text.IndexOf('"', index);
                    if (close < 0)
                    {
                        close = text.Length;
                    }

                    value = text[index..close];
                    index = Math.Min(close + 1, text.Length);
                }
                else
                {
                    int valueStart = index;
                    while (index < text.Length && !char.IsWhiteSpace(text[index]))
                    {
                        index++;
                    }

                    value = text[valueStart..index];
                }
            }

            if (key.Length > 0)
            {
                pairs.Add(new KeyValuePair<string, string>(key, value));
            }
        }

        return pairs;
    }

    void RenderParagraph(string[] lines, ref int index)
    {
        var paragraph = new StringBuilder();
        while (index < lines.Length)
        {
            string line = lines[index];
            if (line.Trim().Length == 0)
            {
                break;
            }

            if (paragraph.Length > 0 && StartsBlock(line))
            {
                break;
            }

            if (paragraph.Length > 0)
            {
                paragraph.Append('\n');
            }

            paragraph.Append(line);
            index++;
        }

        if (index < lines.Length && lines[index].Trim().Length == 0)
        {
            index++;
        }

        _body.Append("<p>").Append(Inline(paragraph.ToString())).Append("</p>\n");
    }

    static bool StartsBlock(string line)
    {
        if (FencePattern.IsMatch(line) || HeadingPattern.IsMatch(line) || DirectivePattern.IsMatch(line))
        {
            return true;
        }

        if (line.StartsWith('|') || line.StartsWith('>') || ListMarkerPattern.IsMatch(line))
        {
            return true;
        }

        Match raw = RawBlockPattern.Match(line);
        return raw.Success && BlockTags.Contains(raw.Groups[1].Value);
    }

    // =========================================================================================
    // inline
    // =========================================================================================

    string Inline(string text)
    {
        return InlineCore(text);
    }

    string InlineCore(string text)
    {
        var slots = new List<string>();
        string result = text;

        result = CodeSpanPattern.Replace(result, match => Stash(slots, CodeSpan(match.Groups[1].Value)));
        result = ImagePattern.Replace(result, match => Stash(slots, Image(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Success ? match.Groups[3].Value : null)));
        result = LinkPattern.Replace(result, match => Stash(slots, Link(match.Groups[1].Value, match.Groups[2].Value, slots)));
        result = TagPattern.Replace(result, match => Stash(slots, InlineTag(match.Value)));
        result = EscapeHtml(result);
        result = BoldPattern.Replace(result, "<strong>$1</strong>");
        result = ItalicPattern.Replace(result, "<em>$1</em>");

        for (int pass = 0; pass < 6; pass++)
        {
            if (!SlotPattern.IsMatch(result))
            {
                break;
            }

            result = SlotPattern.Replace(result, match =>
            {
                int index = int.Parse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture);
                return index < slots.Count ? slots[index] : string.Empty;
            });
        }

        return result;
    }

    static string Stash(List<string> slots, string html)
    {
        slots.Add(html);
        return SlotOpen + (slots.Count - 1).ToString(CultureInfo.InvariantCulture) + SlotClose;
    }

    string CodeSpan(string text)
    {
        string trimmed = text.Trim();
        if (CitationPattern.IsMatch(trimmed))
        {
            _citationSpans++;
            return "<code class=\"code cite\">" + EscapeCode(text) + "</code>";
        }

        if (AddressPattern.IsMatch(trimmed))
        {
            _addressSpans++;
            return "<code class=\"code addr\">" + EscapeCode(text) + "</code>";
        }

        return "<code class=\"code\">" + EscapeCode(text) + "</code>";
    }

    string Image(string alt, string source, string? attributes)
    {
        _images++;
        string? resolved = ResolveAsset(source);
        if (resolved is null)
        {
            _issues.Add(new GuideIssue("missing-asset", _file, source, "the markdown points at a file the guide does not carry"));
        }

        var builder = new StringBuilder("<img alt=\"").Append(EscapeQuotes(alt)).Append('"');
        if (attributes is not null)
        {
            foreach (string token in attributes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.StartsWith('.'))
                {
                    builder.Append(" class=\"").Append(EscapeHtml(token[1..])).Append('"');
                }
                else if (token.StartsWith('#'))
                {
                    builder.Append(" id=\"").Append(EscapeHtml(token[1..])).Append('"');
                }
            }
        }

        builder.Append(" src=\"").Append(resolved ?? source).Append("\" />");
        return builder.ToString();
    }

    string Link(string text, string target, List<string> slots)
    {
        string trimmedTarget = target.Trim();
        if (trimmedTarget.StartsWith('#'))
        {
            return "<a href=\"" + trimmedTarget + "\">" + InlineInto(text, slots) + "</a>";
        }

        string? anchor = _anchor(trimmedTarget);
        if (anchor is not null)
        {
            return "<a href=\"" + anchor + "\">" + InlineInto(text, slots) + "</a>";
        }

        if (trimmedTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmedTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmedTarget.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            _issues.Add(new GuideIssue("external-link", _file, trimmedTarget, "an external url is printed as text"));
            string label = InlineInto(text, slots);
            return string.Equals(text.Trim(), trimmedTarget, StringComparison.Ordinal)
                ? label
                : label + " (" + EscapeHtml(trimmedTarget) + ")";
        }

        string? resolved = ResolveAsset(trimmedTarget);
        if (resolved is not null)
        {
            return "<a href=\"" + resolved + "\">" + InlineInto(text, slots) + "</a>";
        }

        _issues.Add(new GuideIssue("unresolved-link", _file, trimmedTarget, "a link target is neither a chapter, an anchor nor a guide asset"));
        return InlineInto(text, slots);
    }

    string InlineInto(string text, List<string> slots)
    {
        // The link's text is rendered in the caller's slot table so a code span inside it resolves there.
        string result = text;
        result = CodeSpanPattern.Replace(result, match => Stash(slots, CodeSpan(match.Groups[1].Value)));
        result = TagPattern.Replace(result, match => Stash(slots, InlineTag(match.Value)));
        result = EscapeHtml(result);
        result = BoldPattern.Replace(result, "<strong>$1</strong>");
        result = ItalicPattern.Replace(result, "<em>$1</em>");
        return result;
    }

    string InlineTag(string tag)
    {
        string result = tag;
        if (result.Contains("class=\"dl-file\"", StringComparison.Ordinal))
        {
            _downloads++;
        }
        else if (result.StartsWith("<audio", StringComparison.OrdinalIgnoreCase))
        {
            _audioPlayers++;
        }

        result = AttributePattern.Replace(result, match => InlineAttribute(match.Groups[1].Value, match.Groups[2].Value));
        return string.Equals(result, "<code>", StringComparison.OrdinalIgnoreCase) ? "<code class=\"code\">" : result;
    }

    /// <summary>
    /// One map overlay's SVG source inlined as the figure's layer: the file's own <c>&lt;svg…&gt;</c>
    /// element (the XML prolog dropped) with the class <c>guide-map-layer</c> added to its root so
    /// the stylesheet stacks it over the map's <c>&lt;img&gt;</c>. A file the guide lacks, or one
    /// that is not an SVG, is a <c>missing-asset</c> issue and no layer.
    /// </summary>
    string? LayerSvg(string path)
    {
        string trimmed = path.Trim();
        if (trimmed.StartsWith("./", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }

        string? text = _rawAsset(trimmed);
        if (text is null)
        {
            _issues.Add(new GuideIssue("missing-asset", _file, path, "a map overlay names a file the guide does not carry"));
            return null;
        }

        int at = text.IndexOf("<svg", StringComparison.Ordinal);
        if (at < 0)
        {
            _issues.Add(new GuideIssue("missing-asset", _file, path, "a map overlay is not an SVG document"));
            return null;
        }

        string body = text[at..].TrimEnd();
        // one page: a layer's ids are made unique per placement (the same overlay can be placed
        // twice — chapter 3 and chapter 9's object layer — and the checkbox names its own group)
        _layerCounter[0]++;
        string suffix = "-" + _layerCounter[0].ToString(CultureInfo.InvariantCulture);
        body = Regex.Replace(body, "id=\"([A-Za-z0-9_-]+)\"", match => "id=\"" + match.Groups[1].Value + suffix + "\"");
        return body.Replace("<svg ", "<svg class=\"guide-map-layer\" ", StringComparison.Ordinal);
    }

    string? ResolveAsset(string path)
    {
        string trimmed = path.Trim();
        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (trimmed.Length == 0)
        {
            return null;
        }

        return _asset(trimmed);
    }

    static string PlainText(string raw)
    {
        string text = CodeSpanPattern.Replace(raw, "$1");
        text = TagPattern.Replace(text, string.Empty);
        text = text.Replace("**", string.Empty, StringComparison.Ordinal).Replace("*", string.Empty, StringComparison.Ordinal);
        return text.Trim();
    }

    internal static string EscapeHtml(string text)
    {
        return text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
    }

    /// <summary>Text for an attribute value: html-escaped and with the quote escaped.</summary>
    internal static string EscapeQuotes(string text)
    {
        return EscapeHtml(text).Replace("\"", "&quot;", StringComparison.Ordinal);
    }

    /// <summary>Text inside a code element: python-markdown escaped the quote there as well.</summary>
    static string EscapeCode(string text)
    {
        return EscapeQuotes(text);
    }
}
