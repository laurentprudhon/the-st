using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Guide;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // guide build / guide check — the self-contained book builder and its checker (#565)
    // =========================================================================================

    const string GuideUsage =
        "guide build <guide-dir> [--out <page.html>] | guide check <guide-dir|page.html>";

    static JsonOut GuideVerb(List<string> arguments)
    {
        if (arguments.Count == 0)
        {
            throw new ArgumentException(GuideUsage);
        }

        return arguments[0] switch
        {
            "build" => GuideBuildVerb(arguments),
            "check" => GuideCheckVerb(arguments),
            _ => throw new ArgumentException($"unknown guide command '{arguments[0]}'; {GuideUsage}")
        };
    }

    static JsonOut GuideBuildVerb(List<string> arguments)
    {
        if (arguments.Count < 2 || arguments[1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("guide build needs a guide directory; " + GuideUsage);
        }

        string guideDirectory = arguments[1];
        string? outFile = null;
        for (int index = 2; index < arguments.Count; index++)
        {
            if (arguments[index] == "--out" && index + 1 < arguments.Count)
            {
                outFile = arguments[++index];
            }
            else
            {
                throw new ArgumentException($"unknown option '{arguments[index]}'; {GuideUsage}");
            }
        }

        GuideBuildReport report = GuideBuilder.Build(guideDirectory, outFile);
        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "guide").Prop("command", "build")
            .Prop("file", report.File)
            .Prop("bytes", report.Bytes)
            .Prop("sha256", report.Sha256)
            .Prop("files", report.Files)
            .Prop("lines", report.Lines)
            .Prop("chapters", report.Chapters)
            .Prop("images", report.Images)
            .Prop("audioPlayers", report.AudioPlayers)
            .Prop("assets", report.Assets)
            .Prop("downloads", report.Downloads)
            .Prop("palettes", report.Palettes)
            .Prop("paletteCells", report.PaletteCells)
            .Prop("directives", report.Directives)
            .Prop("figures", report.Figures)
            .Prop("addressSpans", report.AddressSpans)
            .Prop("citationSpans", report.CitationSpans)
            .Prop("clean", report.Clean);
        WriteGuideIssues(json, report.Issues);
        json.EndObject();
        return json;
    }

    static JsonOut GuideCheckVerb(List<string> arguments)
    {
        if (arguments.Count != 2 || arguments[1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("guide check takes a guide directory or a built page; " + GuideUsage);
        }

        string target = arguments[1];
        GuideCheckReport report = target.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && File.Exists(target)
            ? GuideCheck.CheckFile(target)
            : GuideCheck.Check(target);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "guide").Prop("command", "check")
            .Prop("file", report.File)
            .Prop("bytes", report.Bytes)
            .Prop("sha256", report.Sha256)
            .Prop("hrefs", report.Hrefs)
            .Prop("anchors", report.Anchors)
            .Prop("external", report.External)
            .Prop("ids", report.Ids)
            .Prop("srcs", report.Srcs)
            .Prop("dataUris", report.DataUris)
            .Prop("palettes", report.Palettes)
            .Prop("paletteCells", report.PaletteCells)
            .Prop("directives", report.Directives)
            .Prop("collapsedLists", report.CollapsedLists)
            .Prop("bannedTokens", report.BannedTokens)
            .Prop("bannedRules", report.BannedRules)
            .Prop("svgs", report.Svgs)
            .Prop("decode", report.Decode)
            .Prop("clean", report.Clean);
        json.BeginArray("failures");
        foreach (GuideCheckFailure failure in report.Failures)
        {
            json.BeginObject();
            json.Prop("rule", failure.Rule).Prop("token", failure.Token).Prop("detail", failure.Detail);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static void WriteGuideIssues(JsonOut json, ImmutableArray<GuideIssue> issues)
    {
        json.BeginArray("issues");
        foreach (GuideIssue issue in issues)
        {
            json.BeginObject();
            json.Prop("rule", issue.Rule).Prop("file", issue.File).Prop("token", issue.Token).Prop("detail", issue.Detail);
            json.EndObject();
        }

        json.EndArray();
    }
}
