using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Nodes;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Analysis.Session;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // rename / retype — the deterministic passes over a decompiled project (#553)
    // =========================================================================================

    const string RenameUsage =
        "rename <project> <old> <new> [--scope <function|struct>] [--store <dir> --evidence <text>]";

    const string RetypeUsage =
        "retype <project> --address <addr> --name <name> [--type <u8|u16|u32|s8|s16|s32> | --struct <Name>] [--count N] [--until <typed literal>] [--store <dir> --evidence <text>]";

    static JsonOut RenameVerb(List<string> arguments)
    {
        var positional = new List<string>();
        string? scope = null;
        string? storeDirectory = null;
        string? evidence = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--scope":
                    scope = Next(arguments, ref index, "--scope");
                    break;
                case "--store":
                    storeDirectory = Next(arguments, ref index, "--store");
                    break;
                case "--evidence":
                    evidence = Next(arguments, ref index, "--evidence");
                    break;
                default:
                    if (arguments[index].StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"unknown rename option '{arguments[index]}'; {RenameUsage}");
                    }

                    positional.Add(arguments[index]);
                    break;
            }
        }

        if (positional.Count != 3)
        {
            throw new ArgumentException(RenameUsage);
        }

        string projectPath = positional[0];
        ProjectDocument project = ProjectDocument.Open(projectPath);
        RenameOutcome outcome = RenamePass.Rename(project, positional[1], positional[2], scope);
        RoundTripReport verify = RoundTrip.Verify(outcome.Project);
        if (!verify.Equal)
        {
            throw new ReverseCException("rename", "rename", 0, "the renamed project does not round-trip equal");
        }

        string? storeState = null;
        if (storeDirectory is not null)
        {
            string row = string.IsNullOrWhiteSpace(evidence) ? string.Empty : evidence!.Trim();
            if (row.Length == 0)
            {
                throw new ArgumentException("a store name needs its evidence: pass --evidence <body fact>");
            }

            storeState = RecordName(storeDirectory, outcome.Project.Manifest, new SessionName(
                outcome.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture), outcome.NewName, outcome.Kind,
                row, outcome.Location, outcome.Scope, outcome.Offset));
        }

        // The row is recorded before the project is written: a store refusal (or a missing
        // --evidence) leaves the project untouched instead of rewritten with no row (#616).
        WriteProject(projectPath, outcome.Project);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "rename")
            .Prop("old", outcome.OldName).Prop("name", outcome.NewName)
            .Prop("kind", outcome.Kind)
            .Prop("address", "0x" + outcome.AnchorAddress.ToString("X8", CultureInfo.InvariantCulture));
        if (outcome.Location.Length > 0)
        {
            json.Prop("location", outcome.Location);
        }

        if (outcome.Scope.Length > 0)
        {
            json.Prop("scope", outcome.Scope);
        }

        if (outcome.Offset.Length > 0)
        {
            json.Prop("offset", outcome.Offset);
        }

        json.Prop("equal", true).Prop("written", true);
        if (storeState is not null)
        {
            json.Prop("store", storeState);
        }

        json.EndObject();
        return json;
    }

    static JsonOut RetypeVerb(List<string> arguments)
    {
        string? projectPath = null;
        uint? address = null;
        string? name = null;
        ReverseCType? scalarType = null;
        string? structName = null;
        int count = 1;
        long untilValue = 0;
        int untilWidth = 0;
        string? storeDirectory = null;
        string? evidence = null;
        for (int index = 0; index < arguments.Count; index++)
        {
            string option = arguments[index];
            switch (option)
            {
                case "--address":
                    address = ParseAddress(Next(arguments, ref index, "--address"));
                    break;
                case "--name":
                    name = Next(arguments, ref index, "--name");
                    break;
                case "--type":
                {
                    string text = Next(arguments, ref index, "--type");
                    if (!ReverseCType.TryParseName(text, out ReverseCType? parsed))
                    {
                        throw new ArgumentException($"unknown type '{text}': write u8, u16, u32, s8, s16 or s32");
                    }

                    scalarType = parsed;
                    break;
                }
                case "--struct":
                    structName = Next(arguments, ref index, "--struct");
                    break;
                case "--count":
                {
                    string text = Next(arguments, ref index, "--count");
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 1)
                    {
                        throw new ArgumentException($"--count needs a positive integer, found '{text}'");
                    }

                    break;
                }
                case "--until":
                {
                    string text = Next(arguments, ref index, "--until");
                    MatchLiteral(text, out untilValue, out untilWidth);
                    break;
                }
                case "--store":
                    storeDirectory = Next(arguments, ref index, "--store");
                    break;
                case "--evidence":
                    evidence = Next(arguments, ref index, "--evidence");
                    break;
                default:
                    if (option.StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"unknown retype option '{option}'; {RetypeUsage}");
                    }

                    if (projectPath is not null)
                    {
                        throw new ArgumentException(RetypeUsage);
                    }

                    projectPath = option;
                    break;
            }
        }

        if (projectPath is null || address is null || name is null || (scalarType is null) == (structName is null))
        {
            throw new ArgumentException(RetypeUsage);
        }

        ProjectDocument project = ProjectDocument.Open(projectPath);
        RetypeOutcome outcome = RenamePass.Retype(project, address.Value, name, scalarType, structName, count,
            untilValue, untilWidth);
        RoundTripReport verify = RoundTrip.Verify(outcome.Project);
        if (!verify.Equal)
        {
            throw new ReverseCException("retype", "retype", 0, "the retyped project does not round-trip equal");
        }

        string? storeState = null;
        if (storeDirectory is not null)
        {
            string row = string.IsNullOrWhiteSpace(evidence) ? string.Empty : evidence!.Trim();
            if (row.Length == 0)
            {
                throw new ArgumentException("a store name needs its evidence: pass --evidence <body fact>");
            }

            storeState = RecordName(storeDirectory, outcome.Project.Manifest, new SessionName(
                outcome.Address.ToString("X8", CultureInfo.InvariantCulture), outcome.Name, outcome.Kind, row));
        }

        // Record the row before the project is written (#616): a refused store leaves the C untouched.
        WriteProject(projectPath, outcome.Project);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "retype")
            .Prop("name", outcome.Name)
            .Prop("kind", outcome.Kind)
            .Prop("address", "0x" + outcome.Address.ToString("X8", CultureInfo.InvariantCulture))
            .Prop("extent", outcome.Extent)
            .Prop("type", (structName is not null ? "struct " + structName : outcome.Type.Render()))
            .Prop("count", outcome.Count)
            .Prop("equal", true).Prop("written", true);
        if (outcome.UntilWidth > 0)
        {
            json.Prop("until", "0x" + (outcome.UntilValue & (outcome.UntilWidth == 1 ? 0xFF : outcome.UntilWidth == 2 ? 0xFFFF : 0xFFFFFFFFL))
                .ToString(outcome.UntilWidth == 1 ? "X2" : outcome.UntilWidth == 2 ? "X4" : "X8", CultureInfo.InvariantCulture) +
                (outcome.UntilWidth == 1 ? "b" : outcome.UntilWidth == 2 ? "w" : "l"));
        }

        if (storeState is not null)
        {
            json.Prop("store", storeState);
        }

        json.EndObject();
        return json;
    }

    static void MatchLiteral(string text, out long value, out int width)
    {
        value = 0;
        width = 0;
        string trimmed = text.Trim();
        if (trimmed.Length < 2 || trimmed[^1] is not ('b' or 'w' or 'l'))
        {
            throw new ArgumentException($"--until needs a typed literal (0xFFb, 0x00FFw, 0xFFFFw, 0xFFFFFFFFl), found '{text}'");
        }

        width = trimmed[^1] switch { 'b' => 1, 'w' => 2, _ => 4 };
        string digits = trimmed[..^1];
        bool hex = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || digits.StartsWith('$');
        if (hex)
        {
            digits = digits.StartsWith('$') ? digits[1..] : digits[2..];
        }

        if (!long.TryParse(digits, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            throw new ArgumentException($"--until: '{text}' is not a number");
        }
    }

    static string RecordName(string storeDirectory, Manifest manifest, SessionName name)
    {
        byte[] bytes = manifest.IsRom
            ? manifest.OriginalText
            : [.. manifest.HeaderBytes, .. manifest.OriginalText, .. manifest.OriginalData, .. manifest.OriginalSymbols, .. manifest.OriginalRelocations];
        string id = SessionStore.IdOf(bytes);
        string sha256 = SessionStore.Sha256Of(bytes);
        string format = manifest.IsRom ? "rom" : "prg";

        // The document is the one that owns the bytes (#606): the image's own document, or the
        // document of the image these bytes were derived from (a revival project's body, unpacked
        // program or data file). No claim -> a document keyed by the bytes; two claims -> refused.
        ImmutableArray<string> claimants = SessionStore.Claimants(storeDirectory, id, sha256);
        if (claimants.Length > 1)
        {
            throw new ReverseCException("rename", "store", 0,
                $"the store claims the project's bytes in more than one document ({string.Join(", ", claimants)}): the naming has no single document");
        }

        string documentId = claimants.Length == 1 ? claimants[0] : id;
        SessionDocument document = SessionStore.Load(storeDirectory, documentId, sha256, format, out bool present);
        foreach (SessionName existing in document.Names)
        {
            bool samePlace = string.Equals(existing.Address, name.Address, StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(existing.Location.Trim().ToLowerInvariant(), name.Location.Trim().ToLowerInvariant(), StringComparison.Ordinal) &&
                             string.Equals(existing.Scope, name.Scope, StringComparison.Ordinal);
            if (samePlace && existing.Name != name.Name)
            {
                throw new ReverseCException("rename", "store", 0,
                    $"the store already names {name.Address}{(name.Location.Length > 0 ? " " + name.Location : string.Empty)} '{existing.Name}'");
            }

            if (existing == name)
            {
                return present ? "present" : "saved";
            }
        }

        SessionDocument updated = document with { Names = [.. document.Names, name] };
        SessionLint lint = SessionStore.Lint(updated);
        if (!lint.Clean)
        {
            throw new ReverseCException("rename", "store", 0,
                "the store lint flags the new row: " + string.Join("; ", lint.Flagged.Select(flag => flag.Name + ": " + flag.Reason)));
        }

        SessionStore.Save(storeDirectory, updated);
        return "saved";
    }

    static void WriteProject(string projectPath, ProjectDocument project)
    {
        if (Directory.Exists(projectPath))
        {
            string declarationsPath = Path.Combine(projectPath, "decl", "declarations.c");
            string statementsPath = Path.Combine(projectPath, "src", "statements.c");
            if (File.Exists(declarationsPath) && File.Exists(statementsPath))
            {
                File.WriteAllText(declarationsPath, project.Declarations);
                File.WriteAllText(statementsPath, project.Statements);
                return;
            }

            WriteProjectJson(Path.Combine(projectPath, "project.json"), project);
            return;
        }

        WriteProjectJson(projectPath, project);
    }

    static void WriteProjectJson(string path, ProjectDocument project)
    {
        string text = File.ReadAllText(path);
        JsonNode? node = JsonNode.Parse(text);
        if (node is not JsonObject root || root["statements"] is null || root["declarations"] is null)
        {
            throw new ReverseCException("rename", "project.json", 0,
                "the project JSON carries no declarations/statements (an init manifest keeps them in decl/ and src/; pass the project directory)");
        }

        root["declarations"] = project.Declarations;
        root["statements"] = project.Statements;
        File.WriteAllText(path, root.ToJsonString() + "\n");
    }
}
