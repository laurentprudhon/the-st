using System.Collections.Immutable;
using System.Globalization;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One symbol: its address, its type column, its name and the optional .src description.</summary>
public sealed record SymbolEntry(
    uint Address,
    string Type,
    string Name,
    string? SourceFileLine,
    string? SourceText,
    int SymLine,
    int SrcLine);

/// <summary>
/// The EmuTOS symbol table: <c>.sym</c> lines are <c>0xADDR TYPE NAME</c> and the line-aligned
/// <c>.src</c> adds <c>file:line</c> and the source text after the name. Duplicate addresses are
/// real (<c>_memvalid</c> and <c>memvalid</c> both at $420) and every name is kept; the <c>.src</c>
/// remainder is never split on spaces inside the source text.
/// </summary>
public sealed class SymbolTable
{
    SymbolTable(ImmutableArray<SymbolEntry> entries, int symLineCount, int srcLineCount)
    {
        Entries = entries;
        SymbolLineCount = symLineCount;
        SourceLineCount = srcLineCount;
    }

    public ImmutableArray<SymbolEntry> Entries { get; }
    public int SymbolLineCount { get; }
    public int SourceLineCount { get; }

    public static SymbolTable Load(string symbolText, string? sourceText = null)
    {
        ArgumentNullException.ThrowIfNull(symbolText);

        var symLines = new List<RawSymbol>();
        foreach (string raw in symbolText.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (!TryParseFirstThree(line, out uint address, out string type, out string name, out _))
            {
                continue;
            }

            symLines.Add(new RawSymbol(address, type, name));
        }

        var sourceLines = new List<RawSource>();
        if (sourceText is not null)
        {
            foreach (string raw in sourceText.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.Length == 0 || line.TrimStart().StartsWith('#'))
                {
                    continue;
                }

                if (!TryParseFirstThree(line, out uint address, out string type, out string name, out string rest))
                {
                    continue;
                }

                string fileLine = string.Empty;
                string source = string.Empty;
                if (rest.Length > 0)
                {
                    int split = 0;
                    while (split < rest.Length && !char.IsWhiteSpace(rest[split]))
                    {
                        split++;
                    }

                    fileLine = rest[..split];
                    source = rest[split..].TrimStart();
                }

                sourceLines.Add(new RawSource(address, type, name, fileLine, source));
            }
        }

        var entries = ImmutableArray.CreateBuilder<SymbolEntry>(symLines.Count);
        for (int index = 0; index < symLines.Count; index++)
        {
            RawSymbol symbol = symLines[index];
            RawSource? source = null;
            if (sourceLines.Count > 0)
            {
                if (index < sourceLines.Count)
                {
                    RawSource candidate = sourceLines[index];
                    if (candidate.Address == symbol.Address && candidate.Name == symbol.Name)
                    {
                        source = candidate;
                    }
                }

                if (source is null)
                {
                    foreach (RawSource candidate in sourceLines)
                    {
                        if (candidate.Address == symbol.Address && candidate.Name == symbol.Name)
                        {
                            source = candidate;
                            break;
                        }
                    }
                }
            }

            entries.Add(new SymbolEntry(symbol.Address, symbol.Type, symbol.Name,
                source?.FileLine, source?.Source, index + 1, source is null ? 0 : sourceLines.IndexOf(source) + 1));
        }

        return new SymbolTable(entries.ToImmutable(), symLines.Count, sourceLines.Count);
    }

    /// <summary>Load a .sym file and, when present, its sibling .src; a .src path loads as both.</summary>
    public static SymbolTable LoadFile(string symbolPath, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(symbolPath);
        string extension = Path.GetExtension(symbolPath).ToLowerInvariant();
        if (extension == ".src")
        {
            string srcText = File.ReadAllText(symbolPath);
            return Load(srcText, srcText);
        }

        string symText = File.ReadAllText(symbolPath);
        string? src = sourcePath;
        if (src is null)
        {
            string candidate = Path.ChangeExtension(symbolPath, ".src");
            if (File.Exists(candidate))
            {
                src = candidate;
            }
        }

        string? srcTextRead = src is null ? null : File.ReadAllText(src);
        return Load(symText, srcTextRead);
    }

    public ImmutableArray<SymbolEntry> FindByAddress(uint address)
    {
        var result = ImmutableArray.CreateBuilder<SymbolEntry>();
        foreach (SymbolEntry entry in Entries)
        {
            if (entry.Address == address)
            {
                result.Add(entry);
            }
        }

        return result.ToImmutable();
    }

    public uint? FindAddress(string name)
    {
        foreach (SymbolEntry entry in Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                return entry.Address;
            }
        }

        return null;
    }

    static bool TryParseFirstThree(string line, out uint address, out string type, out string name, out string rest)
    {
        address = 0;
        type = string.Empty;
        name = string.Empty;
        rest = string.Empty;

        int index = 0;
        string addressField = NextField(line, ref index);
        string typeField = NextField(line, ref index);
        string nameField = NextField(line, ref index);
        if (addressField.Length == 0 || typeField.Length == 0 || nameField.Length == 0)
        {
            return false;
        }

        string hex = addressField.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? addressField[2..]
            : addressField;
        if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address))
        {
            return false;
        }

        type = typeField;
        name = nameField;
        rest = line[index..].TrimStart();
        return true;
    }

    static string NextField(string line, ref int index)
    {
        while (index < line.Length && char.IsWhiteSpace(line[index]))
        {
            index++;
        }

        int start = index;
        while (index < line.Length && !char.IsWhiteSpace(line[index]))
        {
            index++;
        }

        return line[start..index];
    }

    sealed record RawSymbol(uint Address, string Type, string Name);

    sealed record RawSource(uint Address, string Type, string Name, string FileLine, string Source);
}
