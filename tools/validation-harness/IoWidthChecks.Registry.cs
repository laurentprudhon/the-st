#if DEBUG
// ============================================================================================
// check-io-widths — the structural census and the divergence registry, as data (#348).
//
// The two-layer law of #340 (`design/system-control-unit.md` §18) needs a structural check as
// well as the hand-written bus rows: every read/write net the System Control Unit's layer 1
// declares must have a layer-2 route, and every address the vendored oracle tables name must be
// classified exactly once in `io-widths-registry.tsv`. The registry is the data; this file only
// parses it and derives the same facts through `Machine`, so a decode that drops a route or an
// address that appears in the oracle tables without a recorded law fails here.
//
// On the post-#341 tree layer 1 has 19 HasReadNet addresses, 16 with a HasWriteNet twin (the
// video counter triple $FF8205/07/09 is writable on the STE) and 3 read-only (the sound counter
// triple $FF8909/0B/0D).
//
// Two data files:
//   io-widths-registry.tsv    — the classification of every oracle address (and the block-sweep
//                               extensions): class, read outcome, write outcome, divergence ids, law.
//   io-widths-divergences.tsv — the named disagreements with the oracles, one row each
//                               (address set, law, oracle, pointer, the note the check prints):
//                               2 rows after #388 — #341 resolved D1 (video roles), #350 ruled
//                               D4/D5/D7/D9 as decided laws, #387 moved D3 to the oracles'
//                               void-zero law and #388 moved D2 to the oracles' sync readback;
//                               D6/D8 remain.
//
// The derived set equals the recorded set: for every divergence id, the addresses whose registry
// rows name that id must be exactly the divergence row's own address set, and the set of ids the
// registry references must be exactly the set the file records (pinned count 9).
// ============================================================================================

using System.Globalization;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static partial class IoWidthChecks
{
    internal sealed record RegistryRow(uint From, uint To, string Class, string Read, string Write,
        string[] Divergence, string Law, int Line);

    internal sealed record DivergenceRow(string Id, string AddressSet, string Law, string Oracle,
        string Pointer, string Note, int Line);

    static string LocateHarnessData(string name) => LocateHarnessFile(name);

    static string LocateHarnessFile(string name)
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "tools", "validation-harness", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        string relative = Path.Combine(Directory.GetCurrentDirectory(), "tools", "validation-harness", name);
        if (File.Exists(relative))
        {
            return relative;
        }

        throw new FileNotFoundException($"{name} not found beside the harness or at the repo root");
    }

    static uint ParseHexAddress(string text)
    {
        text = text.Trim();
        if (text.StartsWith("$", StringComparison.Ordinal))
        {
            text = text[1..];
        }
        else if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return uint.Parse(text, NumberStyles.HexNumber);
    }

    /// <summary>
    /// The byte addresses one oracle row covers: Hatari's width column is SIZE_BYTE/WORD/LONG or a
    /// void run whose byte count is the span field; Steem's is byte/word/long (the span column is
    /// its register count, 1, so it does not multiply an address there).
    /// </summary>
    static IEnumerable<uint> ExpandOracleRow(string source, uint address, string width, string span)
    {
        int count;
        if (source.StartsWith("hatari", StringComparison.Ordinal))
        {
            count = width switch
            {
                "SIZE_BYTE" => 1,
                "SIZE_WORD" => 2,
                "SIZE_LONG" => 4,
                "void" => int.Parse(span, CultureInfo.InvariantCulture),
                _ => 1,
            };
        }
        else
        {
            count = width switch
            {
                "byte" => 1,
                "word" => 2,
                "long" => 4,
                _ => 1,
            };
        }

        for (int i = 0; i < count; i++)
        {
            yield return address + (uint)i;
        }
    }

    static SortedSet<uint> OracleAddresses()
    {
        var addresses = new SortedSet<uint>();
        foreach (string line in File.ReadLines(LocateHarnessFile("io-widths-oracles.tsv")))
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("source\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            uint address = ParseHexAddress(fields[1]);
            foreach (uint byteAddress in ExpandOracleRow(fields[0], address, fields[2], fields[3]))
            {
                addresses.Add(byteAddress);
            }
        }

        return addresses;
    }

    static List<RegistryRow> LoadRegistry()
    {
        var rows = new List<RegistryRow>();
        int lineNo = 0;
        foreach (string line in File.ReadLines(LocateHarnessFile("io-widths-registry.tsv")))
        {
            lineNo++;
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("from\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length < 7)
            {
                throw new FormatException($"io-widths-registry.tsv:{lineNo}: expected 7 columns, got {fields.Length}");
            }

            string[] divergence = fields[5] == "-"
                ? []
                : fields[5].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            rows.Add(new RegistryRow(ParseHexAddress(fields[0]), ParseHexAddress(fields[1]),
                fields[2], fields[3], fields[4], divergence, fields[6], lineNo));
        }

        return rows;
    }

    static List<DivergenceRow> LoadDivergences()
    {
        var rows = new List<DivergenceRow>();
        int lineNo = 0;
        foreach (string line in File.ReadLines(LocateHarnessFile("io-widths-divergences.tsv")))
        {
            lineNo++;
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("id\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length < 6)
            {
                throw new FormatException($"io-widths-divergences.tsv:{lineNo}: expected 6 columns, got {fields.Length}");
            }

            rows.Add(new DivergenceRow(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5], lineNo));
        }

        return rows;
    }

    /// <summary>An address set like <c>$FF8205,$FF8262-$FF8263</c>, expanded to its bytes.</summary>
    static HashSet<uint> ExpandAddressSet(string text)
    {
        var set = new HashSet<uint>();
        foreach (string token in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int dash = token.IndexOf('-');
            if (dash < 0)
            {
                set.Add(ParseHexAddress(token));
                continue;
            }

            uint from = ParseHexAddress(token[..dash]);
            uint to = ParseHexAddress(token[(dash + 1)..]);
            for (uint address = from; address <= to; address++)
            {
                set.Add(address);
            }
        }

        return set;
    }

    static Dictionary<uint, RegistryRow> ExpandRegistry(List<RegistryRow> rows, out Dictionary<uint, int> duplicates)
    {
        var map = new Dictionary<uint, RegistryRow>();
        duplicates = [];
        foreach (RegistryRow row in rows)
        {
            if (row.To < row.From)
            {
                throw new FormatException($"io-widths-registry.tsv:{row.Line}: range {row.From:X6}..{row.To:X6} is reversed");
            }

            for (uint address = row.From; address <= row.To; address++)
            {
                if (!map.TryAdd(address, row))
                {
                    duplicates[address] = duplicates.GetValueOrDefault(address) + 1;
                }
            }
        }

        return map;
    }

    static List<OracleRow> LoadOracleRows()
    {
        var rows = new List<OracleRow>();
        foreach (string line in File.ReadLines(LocateTable()))
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("source\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            rows.Add(new OracleRow(fields[0], ParseHexAddress(fields[1]), fields[2], fields[3],
                fields[4], fields[5], int.Parse(fields[6], CultureInfo.InvariantCulture)));
        }

        return rows;
    }

    static HashSet<uint> DivergenceAddresses(string id)
    {
        DivergenceRow row = LoadDivergences().First(entry => entry.Id == id);
        return ExpandAddressSet(row.AddressSet);
    }

    // ---- 9. the structural two-layer census and the oracle classification --------------------

    static void TheStructuralCensus()
    {
        Console.WriteLine("12. the structural census — every net has a route, every oracle address a recorded law");

        SortedSet<uint> oracle = OracleAddresses();
        List<RegistryRow> registryRows = LoadRegistry();
        Dictionary<uint, RegistryRow> registry = ExpandRegistry(registryRows, out Dictionary<uint, int> duplicates);

        int missing = 0;
        foreach (uint address in oracle)
        {
            if (!registry.ContainsKey(address))
            {
                missing++;
            }
        }

        int extensions = registry.Keys.Count(address => !oracle.Contains(address));
        int duplicated = duplicates.Count;

        Check(oracle.Count == 842,
            "the transcribed oracle table expands to 842 byte addresses (the pinned census of 463 rows)",
            $"{oracle.Count} address(es) from {oracle.Count} expanded bytes; the table's own row counts are section 1");

        Check(missing == 0 && duplicated == 0 && extensions == 204,
            "every oracle address is classified exactly once in io-widths-registry.tsv — and the block-sweep extensions are the 204 bytes outside the oracle table",
            $"{oracle.Count} oracle address(es), {registry.Count} registry address(es) ({extensions} extension(s)), " +
            $"{missing} missing, {duplicated} duplicated" +
            (duplicated == 0 ? string.Empty : $" (first ${duplicates.Keys.Min():X6})"));

        // the taxonomy and its internal consistency
        var badRows = new List<string>();
        foreach (RegistryRow row in registryRows)
        {
            bool classOk = row.Class is "answer" or "bus-fault" or "ignored-write" or "model-slot";
            bool readOk = row.Read is "answer" or "fault";
            bool writeOk = row.Write is "accept" or "ignore" or "fault";
            bool shapeOk = row.Class switch
            {
                "answer" => row.Read == "answer" && row.Write == "accept",
                "ignored-write" => row.Read == "answer" && row.Write == "ignore",
                "bus-fault" => row.Read == "fault",
                "model-slot" => row.Divergence.Length > 0,
                _ => false,
            };
            if (!classOk || !readOk || !writeOk || !shapeOk)
            {
                badRows.Add($"line {row.Line}: ${row.From:X6}..${row.To:X6} {row.Class}/{row.Read}/{row.Write}");
            }
        }

        Check(badRows.Count == 0,
            "every registry row's class, read and write outcomes are consistent with the recorded taxonomy",
            badRows.Count == 0
                ? $"{registryRows.Count} rows across {registry.Count} byte addresses"
                : $"{badRows.Count} bad row(s): {string.Join("; ", badRows.Take(4))}");

        // layer 1 — every HasReadNet address, enumerated from the chip's own predicate
        var readNets = new List<uint>();
        for (uint address = 0xFF8000; address <= 0xFF9FFF; address++)
        {
            if (SystemControlUnit.HasReadNet(address))
            {
                readNets.Add(address);
            }
        }

        int writableNets = readNets.Count(SystemControlUnit.HasWriteNet);
        int readOnlyNets = readNets.Count - writableNets;

        Check(readNets.Count == 19 && writableNets == 16 && readOnlyNets == 3,
            "layer 1 enumerates 19 HasReadNet addresses — 16 with a HasWriteNet twin and the 3 read-only sound counter nets",
            $"{readNets.Count} read net(s): {writableNets} writable, {readOnlyNets} read-only; " +
            "enumerated from SystemControlUnit.HasReadNet over $FF8000-$FF9FFF");

        var netClassMismatches = new List<string>();
        foreach (uint address in readNets)
        {
            if (!registry.TryGetValue(address, out RegistryRow? row))
            {
                netClassMismatches.Add($"${address:X6} has no registry row");
                continue;
            }

            string expectedWrite = SystemControlUnit.HasWriteNet(address) ? "accept" : "ignore";
            if (row.Read != "answer" || row.Write != expectedWrite)
            {
                netClassMismatches.Add($"${address:X6} registry {row.Read}/{row.Write}, layer 1 expects answer/{expectedWrite}");
            }
        }

        Check(netClassMismatches.Count == 0,
            "every layer-1 net is recorded with the read/write outcome its HasReadNet/HasWriteNet pair declares",
            netClassMismatches.Count == 0
                ? $"{readNets.Count} net row(s) disagree with layer 1 by 0"
                : string.Join("; ", netClassMismatches.Take(4)));

        // layer 2 — the writable read nets through Machine: a byte store lands and reads back.
        // One fresh machine per net: the video counter triple ($FF8205/07/09) is a live counter
        // whose byte a line reload or a group fetch would move between the two accesses, and the
        // machine's own instant is the clean witness for a single net (probe at tick 1000, inside
        // line 0's blanking, where nothing fetches).
        var writable = readNets.Where(SystemControlUnit.HasWriteNet).ToArray();
        int netsWired = 0;
        var netBad = new List<string>();
        foreach (uint address in writable)
        {
            var one = new BusBench();
            // 0x02 is safe for every net: RCONFIG keeps its low nibble, SYNCSEL keeps bit 1, the
            // line width reads 0x02, SCNTL's bit 0 stays clear (the channel stays off), and the
            // video counter's written byte clears bit 0 only.
            one.Write(1_000, address, 0x02, bytes: true);
            one.Read(1_300, address, bytes: true);
            one.RunTo(1_900);

            // $FF820A forces bits 2-7 high on read (#388): store $02 answers $FE.
            byte expectedNet = address == 0xFF820A ? (byte)0xFE : (byte)0x02;
            bool ok = one.Driver.Answers.Count == 1
                      && !one.Driver.Faulted[0]
                      && (byte)(one.Driver.Answers[0] & 0xFF) == expectedNet;
            if (ok)
            {
                netsWired++;
            }
            else
            {
                netBad.Add($"${address:X6} answered {(one.Driver.Answers.Count > 0 ? $"${one.Driver.Answers[0] & 0xFF:X2}" : "nothing")}" +
                           $", {one.Driver.Faulted.Count(faulted => faulted)} fault(s)");
            }
        }

        Check(netsWired == writable.Length,
            "every writable layer-1 read net has a layer-2 route — a byte store through Machine lands and reads back",
            $"{netsWired} of {writable.Length} net(s) answered 0x02" +
            (netBad.Count == 0 ? string.Empty : $" — {string.Join("; ", netBad.Take(4))}"));

        // the 3 read-only sound counter nets: a read route answers the counter, a store is ignored
        uint[] readOnly = readNets.Where(address => !SystemControlUnit.HasWriteNet(address)).ToArray();
        var readOnlyBench = new BusBench();
        long roAt = 1_000;
        foreach (uint address in readOnly)
        {
            readOnlyBench.Read(roAt, address, bytes: true);
            roAt += 300;
            readOnlyBench.Write(roAt, address, 0x5A, bytes: true);
            roAt += 300;
            readOnlyBench.Read(roAt, address, bytes: true);
            roAt += 300;
        }

        readOnlyBench.RunTo(roAt + 300);
        bool readOnlyWired = readOnlyBench.Driver.Answers.Count == readOnly.Length * 2
                             && readOnlyBench.Driver.Faulted.All(faulted => !faulted);
        for (int i = 0; i + 1 < readOnlyBench.Driver.Answers.Count; i += 2)
        {
            if (readOnlyBench.Driver.Answers[i] != readOnlyBench.Driver.Answers[i + 1]
                || (byte)(readOnlyBench.Driver.Answers[i] & 0xFF) == SystemControlUnit.NoReadImage)
            {
                readOnlyWired = false;
            }
        }

        Check(readOnlyWired && readOnly.Length == 3,
            "the 3 read-only sound counter nets answer the running counter through the bus (never the idle image) and a store leaves them unchanged",
            $"{readOnly.Length} net(s), {readOnlyBench.Driver.Answers.Count} read(s), " +
            $"{readOnlyBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // the classification derived from the bus equals the registry: read sweep, then write sweep
        uint[] allAddresses = registry.Keys.OrderBy(address => address).ToArray();
        var readSweep = new BusBench();
        long readAt = 1_000;
        foreach (uint address in allAddresses)
        {
            readSweep.Read(readAt, address, bytes: true);
            readAt += 200;
        }

        readSweep.RunTo(readAt + 500);

        int readMismatch = 0;
        string firstRead = string.Empty;
        long derivedReadFaults = 0;
        for (int i = 0; i < allAddresses.Length; i++)
        {
            bool derivedFault = i < readSweep.Driver.Faulted.Count && readSweep.Driver.Faulted[i];
            if (derivedFault)
            {
                derivedReadFaults++;
            }

            bool recordedFault = registry[allAddresses[i]].Read == "fault";
            if (derivedFault != recordedFault)
            {
                readMismatch++;
                if (firstRead.Length == 0)
                {
                    firstRead = $"${allAddresses[i]:X6} answered {(derivedFault ? "BERR" : "ok")}, registry says {registry[allAddresses[i]].Read}";
                }
            }
        }

        Check(readMismatch == 0 && readSweep.Driver.Faulted.Count == allAddresses.Length,
            "a byte read through Machine at every registry address matches its recorded read outcome (answer vs bus fault)",
            $"{allAddresses.Length} addresses read, {derivedReadFaults} fault(s) derived, {readMismatch} mismatch(es)" +
            (firstRead.Length == 0 ? string.Empty : $" — {firstRead}"));

        var writeSweep = new BusBench();
        long writeAt = 1_000;
        foreach (uint address in allAddresses)
        {
            // zero is the neutral probe for every register: it leaves the raster in its reset mode,
            // the MMU in its power-on mapping and SCNTL off.
            writeSweep.Write(writeAt, address, 0x00, bytes: true);
            writeAt += 200;
        }

        writeSweep.RunTo(writeAt + 500);

        int writeMismatch = 0;
        string firstWrite = string.Empty;
        long derivedWriteFaults = 0;
        for (int i = 0; i < allAddresses.Length; i++)
        {
            bool derivedFault = i < writeSweep.Driver.Faulted.Count && writeSweep.Driver.Faulted[i];
            if (derivedFault)
            {
                derivedWriteFaults++;
            }

            bool recordedFault = registry[allAddresses[i]].Write == "fault";
            if (derivedFault != recordedFault)
            {
                writeMismatch++;
                if (firstWrite.Length == 0)
                {
                    firstWrite = $"${allAddresses[i]:X6} answered {(derivedFault ? "BERR" : "ok")}, registry says {registry[allAddresses[i]].Write}";
                }
            }
        }

        Check(writeMismatch == 0 && writeSweep.Driver.Faulted.Count == allAddresses.Length,
            "a byte store through Machine at every registry address matches its recorded write outcome (accept vs bus fault)",
            $"{allAddresses.Length} addresses stored, {derivedWriteFaults} fault(s) derived, {writeMismatch} mismatch(es)" +
            (firstWrite.Length == 0 ? string.Empty : $" — {firstWrite}"));

        // the rows marked ignored-write really ignore: read, store 0x5A, read — unchanged. All staged
        // in the blanking lines (the first 38 lines of the frame) where the video counter is at its
        // base and nothing is fetching, so a counter read is the same two instants running.
        uint[] ignored = allAddresses.Where(address => registry[address].Write == "ignore").ToArray();
        var ignoreBench = new BusBench();
        long ignoreAt = 1_000;
        foreach (uint address in ignored)
        {
            ignoreBench.Read(ignoreAt, address, bytes: true);
            ignoreAt += 300;
            ignoreBench.Write(ignoreAt, address, 0x5A, bytes: true);
            ignoreAt += 300;
            ignoreBench.Read(ignoreAt, address, bytes: true);
            ignoreAt += 300;
        }

        ignoreBench.RunTo(ignoreAt + 300);
        int ignoreChanged = 0;
        string firstIgnore = string.Empty;
        if (ignoreBench.Driver.Answers.Count != ignored.Length * 2 || ignoreBench.Driver.Faulted.Any(faulted => faulted))
        {
            ignoreChanged = ignored.Length;
            firstIgnore = $"{ignoreBench.Driver.Answers.Count} answer(s) for {ignored.Length * 2}, " +
                          $"{ignoreBench.Driver.Faulted.Count(faulted => faulted)} fault(s)";
        }
        else
        {
            for (int i = 0; i < ignored.Length; i++)
            {
                ushort before = ignoreBench.Driver.Answers[i * 2];
                ushort after = ignoreBench.Driver.Answers[(i * 2) + 1];
                if (before != after)
                {
                    ignoreChanged++;
                    if (firstIgnore.Length == 0)
                    {
                        firstIgnore = $"${ignored[i]:X6}: ${before:X4} → ${after:X4} after a store of $5A";
                    }
                }
            }
        }

        Check(ignoreChanged == 0,
            "every registry row marked write=ignore really ignores a store — the read answer is identical before and after $5A",
            $"{ignored.Length} ignored-write address(es), {ignoreChanged} changed" +
            (firstIgnore.Length == 0 ? string.Empty : $" — {firstIgnore}"));
        Console.WriteLine();
    }

    // ---- 11. the divergence registry, as data ------------------------------------------------

    static void TheDivergenceRegistry()
    {
        Console.WriteLine("14. the divergence registry — io-widths-divergences.tsv, derived set == recorded set");

        List<DivergenceRow> divergences = LoadDivergences();
        List<RegistryRow> registryRows = LoadRegistry();
        Dictionary<uint, RegistryRow> registry = ExpandRegistry(registryRows, out _);

        var recordedIds = divergences.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var derivedIds = registryRows.SelectMany(row => row.Divergence).ToHashSet(StringComparer.Ordinal);

        Check(divergences.Count == 2 && derivedIds.Count == 2 && recordedIds.SetEquals(derivedIds),
            "the divergence registry is 2 rows after #388 (D6, D8: #341 resolved D1, #350 ruled D4/D5/D7/D9, #387 moved D3 to the oracles' void-zero law and #388 moved D2 to the oracles' sync readback) and the ids the classification references are exactly those recorded",
            $"{divergences.Count} recorded, {derivedIds.Count} referenced; " +
            $"missing {string.Join(",", recordedIds.Except(derivedIds))}, " +
            $"unrecorded {string.Join(",", derivedIds.Except(recordedIds))}");

        Check(divergences.All(row => row.Law.Length > 0 && row.Oracle.Length > 0 && row.Pointer.Length > 0
                                    && row.AddressSet.Length > 0 && row.Note.Length > 0),
            "every divergence row carries an address set, our law, the oracle source, a pointer and its note",
            $"{divergences.Count} row(s) complete");

        int ruledAt350 = divergences.Count(row => row.Pointer.Contains("#350", StringComparison.Ordinal));
        Check(ruledAt350 == 1,
            "the residual #350-referenced note (D6 decision 3) names the decided ruling it remains beside — asserted as the current law, not reopened",
            $"{ruledAt350} of {divergences.Count} row(s) reference #350: " +
            $"{string.Join(",", divergences.Where(row => row.Pointer.Contains("#350", StringComparison.Ordinal)).Select(row => row.Id))}");

        // derived == recorded, address by address and id by id
        var setMismatches = new List<string>();
        var addressMismatchCount = 0;
        foreach (DivergenceRow row in divergences)
        {
            HashSet<uint> recordedSet = ExpandAddressSet(row.AddressSet);
            var derivedSet = new HashSet<uint>();
            foreach (var pair in registry)
            {
                if (pair.Value.Divergence.Contains(row.Id, StringComparer.Ordinal))
                {
                    derivedSet.Add(pair.Key);
                }
            }

            if (!recordedSet.SetEquals(derivedSet))
            {
                addressMismatchCount++;
                setMismatches.Add($"{row.Id}: recorded {recordedSet.Count}, derived {derivedSet.Count} " +
                                  $"(recorded-only {string.Join(",", recordedSet.Except(derivedSet).Take(2).Select(address => $"${address:X6}"))}; " +
                                  $"derived-only {string.Join(",", derivedSet.Except(recordedSet).Take(2).Select(address => $"${address:X6}"))})");
            }
        }

        Check(addressMismatchCount == 0,
            "each divergence row's address set equals the addresses whose registry rows name its id — no unrecorded disagreement",
            addressMismatchCount == 0
                ? $"{divergences.Count} address set(s) match the registry exactly"
                : string.Join("; ", setMismatches.Take(4)));

        foreach (DivergenceRow row in divergences)
        {
            Note(row.Note);
        }

        Console.WriteLine();
    }
}
#endif
