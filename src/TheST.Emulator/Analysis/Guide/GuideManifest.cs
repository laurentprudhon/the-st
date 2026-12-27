using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One chapter of the book: its markdown file, its anchor id, its sidebar kicker and
/// label, and whether its <c>#</c> heading is printed (the intro's is the page's own title).</summary>
public sealed record GuideChapter(string File, string Id, string Kicker, string Nav, bool ShowTitle);

/// <summary>One hero badge: a count (a literal or a placeholder: <c>{files}</c>, <c>{lines}</c>,
/// <c>{audio}</c>) and its text; <c>Class</c> is the badge's extra css class (the green one).</summary>
public sealed record GuideBadge(string Count, string Text, string? Class);

/// <summary>
/// The manifest a guide directory may carry beside its markdown, <c>guide.json</c> (#565): the
/// page's own identity and chrome — title, hero, sidebar notes, the palettes the <c>sw-grid</c>
/// placeholders are filled from, and the chapter list with the anchor id of each file. The builder
/// derives what it can when the file is absent: <c>README.md</c> is the intro (<c>#about</c>, its
/// heading is not printed), <c>NN-slug.md</c> is a chapter (<c>#ch-NN</c>, or <c>#slug</c> for
/// <c>00-</c>), and a chapter's h1 is its sidebar label.
/// </summary>
public sealed record GuideManifest(
    string Title,
    string Output,
    string BrandMark,
    string BrandName,
    string BrandTag,
    string Kicker,
    string TitleHtml,
    string Lede,
    ImmutableArray<GuideBadge> Badges,
    string MetaHtml,
    string FooterHtml,
    ImmutableArray<string> Sidebar,
    string Rendered,
    ImmutableArray<GuideChapter> Chapters,
    ImmutableDictionary<string, ImmutableArray<string>> Palettes,
    string? PalettesSource)
{
    /// <summary>The manifest's file name inside the guide directory.</summary>
    public const string FileName = "guide.json";

    /// <summary>The anchor id of the intro (<c>README.md</c>).</summary>
    public const string AboutId = "about";

    public static GuideManifest Load(string guideDirectory, ImmutableArray<string> markdownFiles)
    {
        string path = Path.Combine(guideDirectory, FileName);
        if (!File.Exists(path))
        {
            return Derived(guideDirectory, markdownFiles);
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        JsonElement root = document.RootElement;
        string title = Text(root, "title") ?? Path.GetFileName(Path.GetFullPath(guideDirectory));
        string output = Text(root, "output") ?? Path.GetFileName(Path.GetFullPath(guideDirectory)) + ".html";

        var chapters = new List<GuideChapter>();
        if (root.TryGetProperty("chapters", out JsonElement chapterRows) && chapterRows.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement row in chapterRows.EnumerateArray())
            {
                string file = Text(row, "file") ?? throw new ArgumentException("guide.json: a chapter row has no file");
                string id = Text(row, "id") ?? throw new ArgumentException($"guide.json: chapter {file} has no id");
                bool isAbout = string.Equals(file, "README.md", StringComparison.Ordinal);
                chapters.Add(new GuideChapter(
                    file,
                    id,
                    Text(row, "kicker") ?? (isAbout ? "Intro" : "Chapter"),
                    Text(row, "nav") ?? HeadingOf(Path.Combine(guideDirectory, file), file),
                    Boolean(row, "showTitle", !isAbout)));
            }
        }
        else
        {
            chapters.AddRange(DeriveChapters(guideDirectory, markdownFiles));
        }

        var badges = new List<GuideBadge>();
        if (root.TryGetProperty("badges", out JsonElement badgeRows) && badgeRows.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement row in badgeRows.EnumerateArray())
            {
                badges.Add(new GuideBadge(
                    Text(row, "count") ?? "0",
                    Text(row, "text") ?? string.Empty,
                    Text(row, "class")));
            }
        }

        var sidebar = ImmutableArray.CreateBuilder<string>();
        if (root.TryGetProperty("sidebar", out JsonElement sidebarRows) && sidebarRows.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement row in sidebarRows.EnumerateArray())
            {
                sidebar.Add(row.GetString() ?? string.Empty);
            }
        }

        var palettes = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(StringComparer.Ordinal);
        if (root.TryGetProperty("palettes", out JsonElement paletteRows) && paletteRows.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty palette in paletteRows.EnumerateObject())
            {
                var words = ImmutableArray.CreateBuilder<string>();
                foreach (JsonElement word in palette.Value.EnumerateArray())
                {
                    words.Add(word.GetString() ?? string.Empty);
                }

                palettes.Add(palette.Name, words.ToImmutable());
            }
        }

        return new GuideManifest(
            title,
            output,
            Text(root, "brand", "mark") ?? Initials(title),
            Text(root, "brand", "name") ?? title,
            Text(root, "brand", "tag") ?? string.Empty,
            Text(root, "kicker") ?? string.Empty,
            Text(root, "titleHtml") ?? EscapeText(title),
            Text(root, "lede") ?? string.Empty,
            [.. badges],
            Text(root, "metaHtml") ?? string.Empty,
            Text(root, "footerHtml") ?? string.Empty,
            [.. sidebar],
            Text(root, "rendered") ?? string.Empty,
            [.. chapters],
            palettes.ToImmutable(),
            Text(root, "palettesSource"));
    }

    static GuideManifest Derived(string guideDirectory, ImmutableArray<string> markdownFiles)
    {
        ImmutableArray<GuideChapter> chapters = [.. DeriveChapters(guideDirectory, markdownFiles)];
        string title = chapters.Length > 0
            ? FirstHeading(Path.Combine(guideDirectory, chapters[0].File)) ?? Path.GetFileName(Path.GetFullPath(guideDirectory))
            : Path.GetFileName(Path.GetFullPath(guideDirectory));
        string output = Path.GetFileName(Path.GetFullPath(guideDirectory)) + ".html";
        return new GuideManifest(
            title,
            output,
            Initials(title),
            title,
            string.Empty,
            string.Empty,
            EscapeText(title),
            string.Empty,
            ImmutableArray<GuideBadge>.Empty,
            string.Empty,
            string.Empty,
            [string.Empty],
            string.Empty,
            chapters,
            ImmutableDictionary<string, ImmutableArray<string>>.Empty,
            null);
    }

    static List<GuideChapter> DeriveChapters(string guideDirectory, ImmutableArray<string> markdownFiles)
    {
        var chapters = new List<GuideChapter>();
        foreach (string file in markdownFiles)
        {
            if (string.Equals(file, "README.md", StringComparison.Ordinal))
            {
                chapters.Insert(0, new GuideChapter(file, AboutId, "Intro", "About this guide", false));
                continue;
            }

            string stem = Path.GetFileNameWithoutExtension(file);
            int dash = stem.IndexOf('-', StringComparison.Ordinal);
            string number = dash > 0 && int.TryParse(stem[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out _) ? stem[..dash] : string.Empty;
            string slug = dash > 0 && number.Length > 0 ? stem[(dash + 1)..] : stem;
            string id = number.Length == 0 ? slug : number == "00" ? slug : "ch-" + number;
            string kicker = number.Length == 0 ? "Chapter"
                : number == "00" ? char.ToUpperInvariant(slug[0]) + slug[1..]
                : "Chapter " + int.Parse(number, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            chapters.Add(new GuideChapter(file, id, kicker, HeadingOf(Path.Combine(guideDirectory, file), file), true));
        }

        return chapters;
    }

    static string HeadingOf(string path, string fallback)
    {
        string? heading = FirstHeading(path);
        return heading ?? Path.GetFileNameWithoutExtension(fallback);
    }

    static string? FirstHeading(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        foreach (string line in File.ReadLines(path))
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                return line[2..].Trim();
            }
        }

        return null;
    }

    static string Initials(string title)
    {
        var builder = new System.Text.StringBuilder();
        foreach (string word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (char.IsLetterOrDigit(word[0]))
            {
                builder.Append(char.ToUpperInvariant(word[0]));
            }

            if (builder.Length == 2)
            {
                break;
            }
        }

        return builder.ToString();
    }

    static string EscapeText(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);

    static string? Text(JsonElement root, string name)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    static string? Text(JsonElement root, string name, string inner)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
               value.ValueKind == JsonValueKind.Object && value.TryGetProperty(inner, out JsonElement text) &&
               text.ValueKind == JsonValueKind.String
            ? text.GetString()
            : null;
    }

    static bool Boolean(JsonElement root, string name, bool fallback)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
               value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;
    }
}
