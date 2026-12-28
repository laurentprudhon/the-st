using System.Globalization;
using TheST.Emulator.Analysis.Guide;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // check-citations / excerpt — a guide's citations resolved against the reverse C, the store
    // and the run ledgers, and one function's block quoted verbatim (#517)
    // =========================================================================================

    const string CheckCitationsUsage =
        "check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…";

    static JsonOut CheckCitationsVerb(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(CheckCitationsUsage);
        }

        string guideDirectory = arguments[0];
        var projects = new List<string>();
        var ledgers = new List<string>();
        string? storePath = null;
        for (int index = 1; index < arguments.Count; index++)
        {
            string option = arguments[index];
            if (index + 1 >= arguments.Count)
            {
                throw new ArgumentException($"{option} needs a path; {CheckCitationsUsage}");
            }

            string value = arguments[++index];
            switch (option)
            {
                case "--project":
                    projects.Add(value);
                    break;
                case "--store":
                    storePath = value;
                    break;
                case "--ledger":
                    ledgers.Add(value);
                    break;
                default:
                    throw new ArgumentException($"unknown option '{option}'; {CheckCitationsUsage}");
            }
        }

        CitationReport report = GuideCitations.Check(guideDirectory, projects, storePath, ledgers);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "check-citations")
            .Prop("guideFiles", report.GuideFiles)
            .Prop("addressTokens", report.AddressTokens)
            .Prop("pairs", report.Pairs)
            .Prop("mentions", report.Mentions)
            .Prop("unresolved", report.Unresolved)
            .Prop("clean", report.Clean)
            .Prop("codeBlocks", report.CodeBlocks)
            .Prop("codeFragments", report.CodeFragments);

        json.BeginArray("gaps");
        foreach (CitationGap gap in report.Gaps)
        {
            json.BeginObject();
            json.Prop("file", gap.File).Prop("kind", gap.Kind).Prop("token", gap.Token).Prop("reason", gap.Reason);
            json.EndObject();
        }

        json.EndArray();

        json.BeginObject("vocabulary");
        json.BeginArray("projects");
        foreach (CitationProject project in report.Projects)
        {
            json.BeginObject();
            json.Prop("project", project.Name)
                .Prop("functions", project.Functions)
                .Prop("declarations", project.Declarations)
                .Prop("arrays", project.Arrays)
                .Prop("arraysKept", project.ArraysKept)
                .Prop("arraysSkipped", project.ArraysSkipped)
                .Prop("loadBase", project.LoadBase.ToString("X8", CultureInfo.InvariantCulture))
                .Prop("imageStart", project.ImageStart.ToString("X8", CultureInfo.InvariantCulture))
                .Prop("imageLength", project.ImageLength);
            json.EndObject();
        }

        json.EndArray();
        json.Prop("storeNames", report.StoreNames)
            .Prop("ledgers", report.Ledgers)
            .Prop("measuredPcs", report.MeasuredPcs);
        json.EndObject();
        json.EndObject();
        return json;
    }

    const string ExcerptUsage = "excerpt <project> <function> [--book] [--lines <first>..<last>]";

    static JsonOut ExcerptVerb(List<string> arguments)
    {
        var positional = new List<string>();
        bool book = false;
        int first = 0;
        int last = 0;
        string? range = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (argument == "--book")
            {
                book = true;
                continue;
            }

            if (argument == "--lines")
            {
                if (index + 1 >= arguments.Count)
                {
                    throw new ArgumentException($"--lines needs a range first..last; {ExcerptUsage}");
                }

                range = arguments[++index];
                string[] bounds = range.Split("..");
                if (bounds.Length != 2
                    || !int.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out first)
                    || !int.TryParse(bounds[1], NumberStyles.None, CultureInfo.InvariantCulture, out last)
                    || first < 1
                    || last < first)
                {
                    throw new ArgumentException($"--lines takes a 1-based range first..last with first <= last, not '{range}'; {ExcerptUsage}");
                }

                continue;
            }

            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"unknown option '{argument}'; {ExcerptUsage}");
            }

            positional.Add(argument);
        }

        if (positional.Count != 2)
        {
            throw new ArgumentException(ExcerptUsage);
        }

        CitationExcerpt excerpt = GuideCitations.Excerpt(positional[0], positional[1], book, first, last);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "excerpt")
            .Prop("name", excerpt.Name)
            .Prop("address", "0x" + excerpt.Address.ToString("X8", CultureInfo.InvariantCulture))
            .Prop("book", book)
            .Prop("lines", excerpt.Lines)
            .Prop("fenced", excerpt.Fenced);
        if (range is not null)
        {
            json.Prop("range", range);
        }

        json.EndObject();
        return json;
    }
}
