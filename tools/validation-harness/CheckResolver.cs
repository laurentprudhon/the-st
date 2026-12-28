using TheST.Emulator.Input;

namespace TheST.Harness;

/// <summary>
/// <c>check-resolver</c> — #148's witness: a character becomes a position in the image's own table
/// (<c>design/input-path.md</c> §6, ADR 0017 §3.1–§3.3), over all 22 layouts of
/// <c>research/keyboard-layouts.json</c>, with no network, no image file and no machine.
///
/// <para>
/// <b>The load-bearing row is the bijection.</b> Every character some position prints, in the unshifted
/// or the shifted column, must resolve back to an entry that prints the same code with the Shift state
/// it needs — for all 22 layouts. That one row catches a transcription error in the data (a code that
/// does not round-trip through its charset) and a search that reads the wrong column, and it is the row
/// a re-generated JSON breaks first. The Caps column is not among the columns: a reader who latches
/// Caps on the machine gets capitals because the machine decided, and the emulator neither reads nor
/// compensates for that state (ADR 0017 §3.2).
/// </para>
///
/// <para>
/// <b>Expectations are measured here, never asked of the model.</b> The keypad's <c>$6D</c>, the main
/// row's <c>$02</c>, the six positions the two Swedish layouts disagree at, the one code
/// <c>1.62-cz</c> prints above <c>$7F</c>, the wrapper's bytes — every one is written out in this file
/// from the image's tables and the ticket's criteria, so a change in the resolver has to disagree with
/// this file to pass. Where an assertion <i>is</i> agreement (the bijection), the resolver is called
/// because agreement is what is being asserted.
/// </para>
///
/// <para>
/// <b>Nothing here boots, so the boot pair is not this check's to quote</b>: the check contains no
/// engine, no clock and no digest, and it passes in Debug and in Release for the same reason.
/// </para>
/// </summary>
internal static class ResolverChecks
{
    /// <summary>The UK EmuTOS layout five images share — the sample every character row types through.</summary>
    const string UnitedKingdom = "e105f5a25ec0";

    /// <summary>The two accepted Swedish TOS 1.62 layouts, which disagree in six shifted keypad positions.</summary>
    const string SwedishRebuild = "3c8c0a086487";
    const string SwedishRetail = "378873c0a764";

    /// <summary>The Czech TOS 1.62 image whose layout prints one code above <c>$7F</c>.</summary>
    const string Czech = "09f087ef61eb";

    /// <summary>The French EmuTOS layout: '7' is the shifted column of the main block's digit key (#685).</summary>
    const string French = "18c4c2259c94";

    static int _failures;
    static string _data = "research/keyboard-layouts.json";

    static ReadOnlySpan<KeyColumn> TwoColumns => [KeyColumn.Normal, KeyColumn.Shifted];

    static ReadOnlySpan<KeyColumn> ThreeColumns => [KeyColumn.Normal, KeyColumn.Shifted, KeyColumn.Caps];

    internal static int Run(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--data" && i + 1 < args.Length)
            {
                _data = args[++i];
            }
            else
            {
                Console.Error.WriteLine($"check-resolver: unknown option '{args[i]}' — usage: check-resolver [--data PATH]");
                return 1;
            }
        }

        _failures = 0;
        Console.WriteLine("check-resolver — #148: a character becomes a position in the image's own table");
        Console.WriteLine($"data: {_data}");
        Console.WriteLine();

        KeyboardLayouts data;
        try
        {
            data = KeyboardLayouts.Load(_data);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or KeyNotFoundException)
        {
            Console.WriteLine($"   FAIL  the data does not load — {error.Message}");
            Console.WriteLine();
            Console.WriteLine("resolver FAIL — 1 assertion(s)");
            return 1;
        }

        Shape(data);                  // criterion 8, first: the file's shape before any algorithm reads it
        Bijection(data);              // criterion 1
        CapsNeverASource(data);       // criterion 2
        TheBlock(data);               // criterion 3
        TheTwoSwedishLayouts(data);   // criterion 4
        TheCzechLayout(data);         // criterion 5
        TheFallbackList(data);        // criterion 6
        TheWrapper(data);             // criterion 7
        TheKeyIdentity(data);         // criterion 8 — #685
        TheLanguages(data);           // criterion 9 — #685, every layout's pair through the same path

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "resolver PASS" : $"resolver FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =============================================================================================
    // 8. The data's shape — a re-generated JSON's regression is this row, not a document's surprise.
    // =============================================================================================
    static void Shape(KeyboardLayouts data)
    {
        Row("Row 8 — the data's shape: schema, counts, 128-byte columns, and every code in its charset");

        Check(data.Layouts.Count == 22, "layouts", $"{data.Layouts.Count} layout ids");
        Check(data.Images.Length == 29, "images",
            $"{data.Images.Length} = {data.Images.Count(i => i.Family == "emutos")} emutos + {data.Images.Count(i => i.Family == "tos")} tos");
        Check(data.Excluded.Length == 2, "excluded", string.Join(", ", data.Excluded.Select(e => e.Image)));
        Check(data.Charsets.Count == 3, "charsets", string.Join(", ", data.Charsets.Keys.OrderBy(n => n)));

        var byCharset = data.Layouts.Values.GroupBy(l => l.Charset.Name).ToDictionary(g => g.Key, g => g.Count());
        Check(byCharset.GetValueOrDefault("st") == 17 && byCharset.GetValueOrDefault("l2") == 4 && byCharset.GetValueOrDefault("tr") == 1,
            "layouts by charset",
            $"{byCharset.GetValueOrDefault("st")} st, {byCharset.GetValueOrDefault("l2")} l2, {byCharset.GetValueOrDefault("tr")} tr");

        var shapes = data.Layouts.Values.GroupBy(l => l.Alt.Shape).ToDictionary(g => g.Key, g => g.Count());
        Check(shapes.GetValueOrDefault(AltLayerShape.Pairs) == 10 && shapes.GetValueOrDefault(AltLayerShape.None) == 12 && shapes.GetValueOrDefault(AltLayerShape.Full) == 0,
            "Alt layers",
            $"{shapes.GetValueOrDefault(AltLayerShape.Pairs)} pair lists, {shapes.GetValueOrDefault(AltLayerShape.None)} none, {shapes.GetValueOrDefault(AltLayerShape.Full)} full");

        var shortColumns = new List<string>();
        var unmapped = new List<string>();
        var brokenRoundTrips = new List<string>();
        var entries = 0;
        foreach (var layout in Sorted(data))
        {
            foreach (var column in ThreeColumns)
            {
                if (Table(layout, column).Length != KeyboardLayout.Columns)
                {
                    shortColumns.Add($"{layout.Id}/{column}={Table(layout, column).Length}");
                }
            }

            foreach (var column in ThreeColumns)
            {
                for (var position = 0; position < KeyboardLayout.Columns; position++)
                {
                    var code = layout.CodeAt(column, position);
                    if (code == 0)
                    {
                        continue;
                    }

                    entries++;
                    var character = layout.Charset.ToCharacter(code, out var named);
                    if (!named)
                    {
                        unmapped.Add($"{layout.Id}/{column}/${position:X2}=${code:X2}");
                        continue;
                    }

                    if (layout.Charset.ToCode(character) != code)
                    {
                        brokenRoundTrips.Add($"{layout.Id}/{column}/${position:X2}=${code:X2}");
                    }
                }
            }
        }

        Check(shortColumns.Count == 0, "every column is 128 bytes",
            $"{data.Layouts.Count} layouts × 3 columns, {shortColumns.Count} short{First(shortColumns)}");
        Check(unmapped.Count == 0, "every non-zero code is in its layout's charset",
            $"{entries} codes over three columns, {unmapped.Count} unmapped{First(unmapped)}");
        Check(brokenRoundTrips.Count == 0, "every code round-trips through its charset",
            $"{entries} codes, {brokenRoundTrips.Count} ambiguous{First(brokenRoundTrips)}");

        var pairs = 0;
        var outside = new List<string>();
        var unmappedAlt = new List<string>();
        var zeroed = new List<string>();
        foreach (var layout in Sorted(data))
        {
            foreach (var pair in layout.Alt.Pairs)
            {
                pairs++;
                if (pair.Position is < 0 or > KeyboardLayout.Columns - 1)
                {
                    outside.Add($"{layout.Id}/${pair.Position:X2}");
                }

                if (pair.Code == 0)
                {
                    zeroed.Add($"{layout.Id}/${pair.Position:X2}");
                    continue;
                }

                layout.Charset.ToCharacter(pair.Code, out var named);
                if (!named)
                {
                    unmappedAlt.Add($"{layout.Id}/${pair.Position:X2}=${pair.Code:X2}");
                }
            }
        }

        Check(outside.Count == 0, "every Alt pair's scancode is inside 0–127",
            $"{pairs} entries, {outside.Count} outside{First(outside)}");

        // The four the file really carries: the Turkish and Hungarian EmuTOS Alt lists name the euro and
        // two curly quotes with codes the ISO charsets stop short of — $80, $93 and $94 are C1 controls in
        // 8859-2/8859-9, and the charsets name only $A0–$FF. Since #151 the file records them per layout
        // (`residue`) with the reason it keeps them, so this row checks the two against each other: a
        // regenerated file that fixed or worsened the class disagrees with the derivation and fails here,
        // and a change in the class changes the number this row asserts.
        var residueInFile = Sorted(data)
            .SelectMany(layout => layout.Residue.Select(p => (Layout: layout, Pair: p)))
            .Select(e => $"{e.Layout.Id}/${e.Pair.Position:X2}=${e.Pair.Code:X2}")
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        var unmappedSorted = unmappedAlt.OrderBy(s => s, StringComparer.Ordinal).ToList();
        Check(residueInFile.SequenceEqual(unmappedSorted) && data.ResidueNote.Length > 0,
            "the Alt codes no charset names are the ones the file records, with the reason",
            $"{pairs} entries, {pairs - unmappedAlt.Count - zeroed.Count} mapped, {residueInFile.Count} recorded: " +
            $"{string.Join(", ", residueInFile)}");

        var euro = unmappedAlt.Count(e => e.EndsWith("=$80", StringComparison.Ordinal));
        var leftQuote = unmappedAlt.Count(e => e.EndsWith("=$93", StringComparison.Ordinal));
        var rightQuote = unmappedAlt.Count(e => e.EndsWith("=$94", StringComparison.Ordinal));
        Check(unmappedAlt.Count == 4 && euro == 2 && leftQuote == 1 && rightQuote == 1,
            "the four Alt codes the ISO charsets do not name",
            $"{pairs} entries, {pairs - unmappedAlt.Count - zeroed.Count} mapped, then {string.Join(", ", unmappedAlt)}");

        // One pair names code $00 on purpose: the image's Alt layer prints nothing at that position, and
        // the decoder's loop reads the pair rather than skipping it (`keytbl_es_altnorm`'s `$27,$00`).
        Check(zeroed.Count == 1 && zeroed[0] == "0512adee7a42/$27", "one Alt pair zeroes a position rather than naming a character",
            $"{zeroed.Count}: {string.Join(", ", zeroed)}");

        var orphans = new List<string>();
        foreach (var image in data.Images)
        {
            if (!data.Layouts.ContainsKey(image.Layout) || !data.Charsets.ContainsKey(image.Charset))
            {
                orphans.Add(image.Image);
            }
        }

        Check(orphans.Count == 0, "every image's layout and charset is defined", $"{data.Images.Length} rows, {orphans.Count} orphans{First(orphans)}");
        Check(data.Images.Select(i => i.Layout).Distinct().Count() == 22, "29 images, 22 layouts",
            $"{data.Images.Select(i => i.Layout).Distinct().Count()} distinct ids");
    }

    // =============================================================================================
    // 1. The bijection — the load-bearing row.
    // =============================================================================================
    static void Bijection(KeyboardLayouts data)
    {
        Row("Row 1 — the bijection: every character a position prints resolves back to an entry that prints it");

        var totalEntries = 0;
        var totalExact = 0;
        var totalDuplicate = 0;
        var totalLost = 0;
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];

        foreach (var layout in Sorted(data))
        {
            var resolver = new KeyResolver(data, layout.Id);
            var entries = 0;
            var exact = 0;
            var duplicate = 0;
            var wrong = new List<string>();

            foreach (var column in TwoColumns)
            {
                for (var position = 0; position < KeyboardLayout.Columns; position++)
                {
                    var code = layout.CodeAt(column, position);
                    if (code == 0)
                    {
                        continue;
                    }

                    entries++;
                    var character = layout.Charset.ToCharacter(code, out _);
                    var count = resolver.Resolve(
                        new KeyStroke(character, KeyboardPositions.BlockOf(position), position, HeldModifiers.None), targets);

                    if (count != 1 || targets[0].Source is not (ResolutionSource.Normal or ResolutionSource.Shifted))
                    {
                        wrong.Add($"${position:X2}/{column}→{count} target(s)");
                        continue;
                    }

                    var target = targets[0];
                    var source = target.Source == ResolutionSource.Shifted ? KeyColumn.Shifted : KeyColumn.Normal;
                    if (layout.CodeAt(source, target.Position) != code || target.NeedsShift != (source == KeyColumn.Shifted))
                    {
                        wrong.Add($"${position:X2}/{column}→${target.Position:X2}/{source}");
                        continue;
                    }

                    // The unshifted column is searched first and ownss its characters: an entry read from
                    // the unshifted column must come back unshifted. Only a shifted entry may be answered by
                    // a duplicate unshifted entry elsewhere in the block (that is the preference), never the
                    // other way round.
                    if (column == KeyColumn.Normal && source != KeyColumn.Normal)
                    {
                        wrong.Add($"${position:X2}/Normal→${target.Position:X2}/Shifted");
                        continue;
                    }

                    if (target.Position == position && source == column)
                    {
                        exact++;
                    }
                    else
                    {
                        duplicate++;
                    }
                }
            }

            totalEntries += entries;
            totalExact += exact;
            totalDuplicate += duplicate;
            totalLost += wrong.Count;

            Check(wrong.Count == 0, $"{layout.Id} ({layout.Family}, {layout.Charset.Name})",
                $"{entries} entries: {exact} resolve to themselves, {duplicate} to a duplicate entry printing the same code"
                + (wrong.Count == 0 ? string.Empty : $"; {wrong.Count} elsewhere{First(wrong)}"));
        }

        Check(totalLost == 0, "all 22 layouts resolve every entry",
            $"{totalEntries} column entries; {totalExact} exact, {totalDuplicate} duplicates, {totalLost} lost");
    }

    // =============================================================================================
    // 2. The Caps column is read, never searched.
    // =============================================================================================
    static void CapsNeverASource(KeyboardLayouts data)
    {
        Row("Row 2 — the Caps column is read, never searched: a letter still needs Shift, and the Caps row's own characters reach nothing");

        var letters = 0;
        var elsewhere = 0;
        var capsOnly = 0;
        var capsOnlyFirst = new List<string>();
        var wrong = new List<string>();
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];

        foreach (var layout in Sorted(data))
        {
            var resolver = new KeyResolver(data, layout.Id);
            for (var position = 0; position < KeyboardLayout.Columns; position++)
            {
                var caps = layout.CodeAt(KeyColumn.Caps, position);
                var normal = layout.CodeAt(KeyColumn.Normal, position);
                var shifted = layout.CodeAt(KeyColumn.Shifted, position);
                if (caps == 0 || caps == normal)
                {
                    // A digit prints the same character in Caps and unshifted — nothing to decide.
                    continue;
                }

                var character = layout.Charset.ToCharacter(caps, out _);
                var count = resolver.Resolve(
                    new KeyStroke(character, KeyboardPositions.BlockOf(position), position, HeldModifiers.None), targets);

                if (caps == shifted)
                {
                    // The ordinary letter: Caps prints the shifted column's character, so the answer must be
                    // that entry with Shift — a Caps-searching resolver would answer 'a' for 'A'.
                    letters++;
                    if (count != 1 || !targets[0].NeedsShift || targets[0].Position != position)
                    {
                        wrong.Add($"{layout.Id}/${position:X2}: {(count == 1 ? $"${targets[0].Position:X2}/shift={targets[0].NeedsShift}" : $"{count} target(s)")}");
                    }

                    continue;
                }

                // Caps carries a character of its own here — the Czech caps row's accented capitals, the
                // Swiss 'Ü'. No column prints it at this position: either it is a duplicate of a shifted
                // entry elsewhere (one position in the file) or it is the Caps column's alone, and then the
                // only honest answer is the position rule.
                var inColumns = false;
                foreach (var column in TwoColumns)
                {
                    for (var at = 0; at < KeyboardLayout.Columns; at++)
                    {
                        inColumns |= layout.CodeAt(column, at) == caps && KeyboardPositions.BlockOf(at) == KeyboardPositions.BlockOf(position);
                    }
                }

                if (inColumns)
                {
                    elsewhere++;
                    if (count != 1 || targets[0].Source == ResolutionSource.Position)
                    {
                        wrong.Add($"{layout.Id}/${position:X2}: {(count == 1 ? $"${targets[0].Position:X2}/{targets[0].Source}" : $"{count} target(s)")}");
                    }

                    continue;
                }

                capsOnly++;
                if (capsOnlyFirst.Count < 4)
                {
                    capsOnlyFirst.Add($"{layout.Id}/${position:X2}=U+{character:X4}");
                }

                if (count != 1 || targets[0].Source != ResolutionSource.Position)
                {
                    wrong.Add($"{layout.Id}/${position:X2}: {(count == 1 ? $"${targets[0].Position:X2}/{targets[0].Source}" : $"{count} target(s)")} — the Caps column answered");
                }
            }
        }

        Check(wrong.Count == 0, "no character is ever answered by the Caps column",
            $"{letters} letters need Shift, {elsewhere} duplicate a shifted entry, {capsOnly} fall to the position rule{First(wrong)}");
        Check(letters > 0 && capsOnly > 0, "both cases exist in the data",
            $"{letters} letter positions, {capsOnly} Caps-only characters: {string.Join(", ", capsOnlyFirst)}…");
    }

    // =============================================================================================
    // 3. The block table: main, keypad, and the trap at $61.
    // =============================================================================================
    static void TheBlock(KeyboardLayouts data)
    {
        Row("Row 3 — the block: keypad '1' is $6D, main '1' is $02, and $61 is Undo, not the keypad's '='");

        Check(KeyboardPositions.Count == 95 && KeyboardPositions.KeypadPositions.Length == 18 && KeyboardPositions.MainCount == 77,
            "the table is 95 positions", $"{KeyboardPositions.MainCount} main + {KeyboardPositions.KeypadPositions.Length} keypad");
        Check(KeyboardPositions.BlockOf(0x61) == KeyBlock.Main, "$61 is in the main block", "Undo (ADR 0017 §3.5)");
        Check(KeyboardPositions.BlockOf(0x62) == KeyBlock.Main, "$62 is in the main block", "Help (ADR 0017 §3.5)");
        Check(!KeyboardPositions.KeypadPositions.Contains(0x61), "the keypad block names no $61", "SDLK_KP_EQUALS is Hatari's host key, not the ST's");

        var keypadOne = 0;
        var mainOne = 0;
        var shiftedMainOne = new List<string>();
        var wrong = new List<string>();
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        foreach (var layout in Sorted(data))
        {
            var resolver = new KeyResolver(data, layout.Id);

            var keypad = resolver.Resolve(new KeyStroke('1', KeyBlock.Keypad, 0x02, HeldModifiers.None), targets);
            if (keypad == 1 && targets[0].Position == 0x6D && !targets[0].NeedsShift)
            {
                keypadOne++;
            }
            else
            {
                wrong.Add($"{layout.Id} keypad '1' → {(keypad == 1 ? $"${targets[0].Position:X2}/{targets[0].Source}" : "nothing")}");
            }

            var main = resolver.Resolve(new KeyStroke('1', KeyBlock.Main, 0x02, HeldModifiers.None), targets);
            if (main == 1 && targets[0].Position == 0x02)
            {
                mainOne++;
                if (targets[0].NeedsShift)
                {
                    shiftedMainOne.Add(layout.Id);
                }
            }
            else
            {
                wrong.Add($"{layout.Id} main '1' → {(main == 1 ? $"${targets[0].Position:X2}/{targets[0].Source}" : "nothing")}");
            }

            // The keypad has no '=' — ADR 0017 §3.5's own row — so an '=' from a keypad key is the main
            // key's, and $61 never answers as a keypad position.
            var equals = resolver.Resolve(new KeyStroke('=', KeyBlock.Keypad, 0x61, HeldModifiers.None), targets);
            if (equals != 1 || targets[0].Position == 0x61)
            {
                wrong.Add($"{layout.Id} '=' → {(equals == 1 ? $"${targets[0].Position:X2}" : "nothing")}");
            }
        }

        Check(keypadOne == 22, "keypad '1' resolves to $6D in all 22 layouts", $"{keypadOne} of {data.Layouts.Count}");
        Check(mainOne == 22, "main-row '1' resolves to $02 in all 22 layouts",
            $"{mainOne} of {data.Layouts.Count}; Shift required on {shiftedMainOne.Count}: {string.Join(", ", shiftedMainOne.OrderBy(id => id, StringComparer.Ordinal))}");
        Check(wrong.Count == 0, "no layout answers a keypad character from the wrong block or from $61", $"{wrong.Count} wrong{First(wrong)}");

        // The fallback the criterion asks for, on the layout every keyboard has in common: a letter is not
        // on the keypad, so the keypad block's answer is the main block's.
        var uk = new KeyResolver(data, UnitedKingdom);
        Span<KeyTarget> fallback = stackalloc KeyTarget[KeyResolver.MaxTargets];
        var letter = uk.Resolve(new KeyStroke('a', KeyBlock.Keypad, 0x1E, HeldModifiers.None), fallback);
        Check(letter == 1 && fallback[0].Position == 0x1E && fallback[0].Source == ResolutionSource.Normal,
            "a keypad-block letter falls to the main block",
            letter == 1 ? $"'a' → ${fallback[0].Position:X2}/{fallback[0].Source}" : $"'a' → {letter} target(s)");

        // An unmatched block value — a caller's bug, not a machine state — falls back to main, never to a
        // fabricated position.
        var unmatched = uk.Resolve(new KeyStroke('1', (KeyBlock)7, 0x6D, HeldModifiers.None), fallback);
        Check(unmatched == 1 && fallback[0].Position == 0x02 && fallback[0].Source == ResolutionSource.Normal,
            "an unmatched block value falls back to the main block",
            unmatched == 1 ? $"(KeyBlock)7, '1' → ${fallback[0].Position:X2}/{fallback[0].Source}" : $"(KeyBlock)7 → {unmatched} target(s)");
    }

    // =============================================================================================
    // 4. The two Swedish layouts disagree, and each answers from its own table.
    // =============================================================================================
    static void TheTwoSwedishLayouts(KeyboardLayouts data)
    {
        Row("Row 4 — the two accepted se layouts differ at six shifted keypad positions, and neither types the wrong key");

        var rebuild = data.Layout(SwedishRebuild);
        var retail = data.Layout(SwedishRetail);
        int[] positions = [0x47, 0x48, 0x4B, 0x4D, 0x50, 0x52];
        int[] digits = ['7', '8', '4', '6', '2', '0'];

        Check(rebuild.Id != retail.Id && rebuild.Family == retail.Family && rebuild.Charset.Name == retail.Charset.Name,
            "two ids, one family and one charset",
            $"{rebuild.Id} and {retail.Id}, both {rebuild.Family}/{rebuild.Charset.Name}");

        var rebuildValues = string.Join(" ", positions.Select(p => $"${p:X2}=${rebuild.CodeAt(KeyColumn.Shifted, p):X2}"));
        var retailValues = string.Join(" ", positions.Select(p => $"${p:X2}=${retail.CodeAt(KeyColumn.Shifted, p):X2}"));
        var differ = positions.Count(p => rebuild.CodeAt(KeyColumn.Shifted, p) != retail.CodeAt(KeyColumn.Shifted, p));
        var elsewhere = Enumerable.Range(0, KeyboardLayout.Columns)
            .Count(p => rebuild.CodeAt(KeyColumn.Normal, p) != retail.CodeAt(KeyColumn.Normal, p)
                        || (rebuild.CodeAt(KeyColumn.Shifted, p) != retail.CodeAt(KeyColumn.Shifted, p) && !positions.Contains(p)));

        Check(differ == 6 && elsewhere == 0, "the disagreement is exactly the six shifted keypad positions",
            $"rebuild {rebuildValues} / retail {retailValues}; {elsewhere} other positions differ");

        // The keypad's own positions for 7 8 4 6 2 0 — the unshifted column carries every one, which is
        // why the retail dump's blank shifted entries never become a key.
        int[] keypadDigits = [0x67, 0x68, 0x6A, 0x6C, 0x6E, 0x70];
        var typed = new List<string>();
        var wrong = new List<string>();
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        foreach (var layout in new[] { rebuild, retail })
        {
            var resolver = new KeyResolver(data, layout.Id);
            for (var i = 0; i < positions.Length; i++)
            {
                var count = resolver.Resolve(new KeyStroke(digits[i], KeyBlock.Keypad, keypadDigits[i], HeldModifiers.None), targets);
                if (count != 1 || targets[0].Position != keypadDigits[i] || targets[0].NeedsShift)
                {
                    wrong.Add($"{layout.Id} '{digits[i]}' → {(count == 1 ? $"${targets[0].Position:X2}/shift={targets[0].NeedsShift}" : $"{count} target(s)")}");
                    continue;
                }

                typed.Add($"{digits[i]}→${targets[0].Position:X2}");
            }
        }

        Check(wrong.Count == 0, "both layouts type their keypad digits through the unshifted column",
            $"both: {string.Join(" ", typed.Take(6))}");

        // The retail image's shifted entries are $00 — a shifted keypad digit prints nothing there — and
        // that is why the unshifted-first order is load-bearing: the same character still types.
        Check(retail.CodeAt(KeyColumn.Shifted, 0x47) == 0 && rebuild.CodeAt(KeyColumn.Shifted, 0x47) == 0x37,
            "the retail dump prints nothing at shifted $47 and the rebuild prints '7'",
            $"retail ${retail.CodeAt(KeyColumn.Shifted, 0x47):X2}, rebuild ${rebuild.CodeAt(KeyColumn.Shifted, 0x47):X2}");

        var retailResolver = new KeyResolver(data, retail.Id);
        var seven = retailResolver.Resolve(new KeyStroke('7', KeyBlock.Keypad, 0x67, HeldModifiers.None), targets);
        Check(seven == 1 && targets[0].Position == 0x67 && !targets[0].NeedsShift,
            "the retail layout's blank shifted entry never becomes a key",
            seven == 1 ? $"'7' → ${targets[0].Position:X2}/{targets[0].Source}, shift={targets[0].NeedsShift}" : $"'7' → {seven} target(s)");
    }

    // =============================================================================================
    // 5. The Czech image: one code above $7F, and no accented letter reachable.
    // =============================================================================================
    static void TheCzechLayout(KeyboardLayouts data)
    {
        Row("Row 5 — 1.62-cz prints one code above $7F, and its accented letters fall to the position rule");

        var czech = data.Layout(Czech);
        var high = new List<string>();
        foreach (var column in ThreeColumns)
        {
            for (var position = 0; position < KeyboardLayout.Columns; position++)
            {
                var code = czech.CodeAt(column, position);
                if (code > 0x7F)
                {
                    high.Add($"{column}/${position:X2}=${code:X2}");
                }
            }
        }

        Check(high.Count == 1 && high[0] == "Shifted/$04=$DD", "exactly one code above $7F in three columns",
            $"{high.Count}: {string.Join(", ", high)} — U+{Char(czech, 0xDD):X4}");

        var resolver = new KeyResolver(data, Czech);
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];

        var section = resolver.Resolve(new KeyStroke(0x00A7, KeyBlock.Main, 0x04, HeldModifiers.None), targets);
        Check(section == 1 && targets[0].Position == 0x04 && targets[0].Source == ResolutionSource.Shifted,
            "the one high code is reachable, and needs Shift",
            section == 1 ? "'§' → $04/" + targets[0].Source : $"'§' → {section} target(s)");

        // The letters the study calls unreachable (#25, study §8): every one falls to the host key's own
        // position, because the image's table has no position for it — never to a neighbouring layout.
        int[] letters = [0x00E9, 0x010D, 0x0159, 0x0161, 0x017E, 0x00FD, 0x00E1, 0x00ED, 0x00FA, 0x016F, 0x011B, 0x0165, 0x010F, 0x0148];
        var reachable = new List<string>();
        foreach (var letter in letters)
        {
            var count = resolver.Resolve(new KeyStroke(letter, KeyBlock.Main, 0x12, HeldModifiers.None), targets);
            if (count != 1 || targets[0].Source != ResolutionSource.Position || targets[0].Position != 0x12)
            {
                reachable.Add($"U+{letter:X4}");
            }
        }

        Check(reachable.Count == 0, "no Czech accented letter resolves to a position",
            $"{letters.Length} letters, all to the stroke's own position (${0x12:X2}){(reachable.Count == 0 ? string.Empty : $"; reached {string.Join(", ", reachable)}")}");

        var normalHigh = czech.Normal.Count(c => c > 0x7F) + czech.Caps.Count(c => c > 0x7F);
        Check(normalHigh == 0, "the unshifted and Caps columns carry no code above $7F", $"{normalHigh} codes");
    }

    // =============================================================================================
    // 6. The ASCII fallback list — the only place the emulator edits what the user typed.
    // =============================================================================================
    static void TheFallbackList(KeyboardLayouts data)
    {
        Row("Row 6 — the ASCII fallback list: the curly quotes, the dashes, the ellipsis and the NBSP");

        Check(Sequence(0x2019) == "27" && Sequence(0x2018) == "27", "the curly single quotes become '", $"’ ${Sequence(0x2019)}…, ‘ ${Sequence(0x2018)}…");
        Check(Sequence(0x201C) == "22" && Sequence(0x201D) == "22", "the curly double quotes become \"", $"“ ${Sequence(0x201C)}, ” ${Sequence(0x201D)}");
        Check(Sequence(0x2013) == "2D" && Sequence(0x2014) == "2D", "the en and em dashes become -", $"– ${Sequence(0x2013)}, — ${Sequence(0x2014)}");
        Check(Sequence(0x2026) == "2E2E2E", "the ellipsis becomes ...", $"… ${Sequence(0x2026)} (three periods, three taps)");
        Check(Sequence(0x00A0) == "20", "the non-breaking space becomes a space", $"NBSP ${Sequence(0x00A0)}");
        // The list is the ADR's, and nothing else may be edited: sweep the code points an image's set can
        // reach and count the ones the fallback touches.
        var named = new List<int>();
        for (var character = 1; character <= 0x2200; character++)
        {
            if (!KeyResolver.AsciiFallback(character).IsEmpty)
            {
                named.Add(character);
            }
        }

        int[] expected = [0x00A0, 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026];
        Check(named.SequenceEqual(expected), "nothing else is edited",
            $"{named.Count} code points over 1–U+2200: {string.Join(" ", named.Select(c => $"U+{c:X4}"))}");

        var uk = new KeyResolver(data, UnitedKingdom);
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];

        var apostrophe = uk.Resolve(new KeyStroke(0x2019, KeyBlock.Main, 0x28, HeldModifiers.None), targets);
        Check(apostrophe == 1 && targets[0].Position == 0x28 && !targets[0].NeedsShift, "'’' types at the apostrophe's own position",
            apostrophe == 1 ? $"$28/{targets[0].Source}, shift={targets[0].NeedsShift}" : $"{apostrophe} target(s)");

        var quote = uk.Resolve(new KeyStroke(0x201C, KeyBlock.Main, 0x28, HeldModifiers.None), targets);
        var quotePrints = quote == 1 && uk.Layout.CodeAt(KeyColumn.Shifted, targets[0].Position) == 0x22;
        Check(quotePrints, "'“' types as a double quote, Shift and all",
            quote == 1 ? $"${targets[0].Position:X2}/{targets[0].Source}, shift={targets[0].NeedsShift}" : $"{quote} target(s)");

        var ellipsis = uk.Resolve(new KeyStroke(0x2026, KeyBlock.Main, 0x34, HeldModifiers.None), targets);
        Check(ellipsis == 3 && targets[0].Position == 0x34 && targets[1].Position == 0x34 && targets[2].Position == 0x34,
            "'…' becomes three periods at the '.' key",
            ellipsis == 3 ? $"3 targets, all ${targets[0].Position:X2}/{targets[0].Source}" : $"{ellipsis} target(s)");

        var euro = uk.Resolve(new KeyStroke(0x20AC, KeyBlock.Main, 0x12, HeldModifiers.None), targets);
        Check(euro == 1 && targets[0].Source == ResolutionSource.Position && targets[0].Position == 0x12,
            "a character outside the set falls to the host key's position",
            euro == 1 ? "'€' → $12/Position" : $"'€' → {euro} target(s)");
    }

    // =============================================================================================
    // 7. The Shift wrapper, and nothing left stuck.
    // =============================================================================================
    static void TheWrapper(KeyboardLayouts data)
    {
        Row("Row 7 — the wrapper: $2A before the make, $AA after the break, neither when the entry needs no Shift");

        var resolver = new KeyResolver(data, UnitedKingdom);
        Span<byte> bytes = stackalloc byte[64];

        // uk: $1E prints 'a' unshifted and 'A' shifted — the same position, the Shift state the difference.
        var capital = Press(resolver, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        Check(capital == "2A1E", "a Shift-carrying key's press sends $2A before the make", $"press 'A' → ${capital}");
        var capitalRelease = Release(resolver, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        Check(capitalRelease == "9EAA", "and its release sends the break, then $AA", $"release 'A' → ${capitalRelease}");
        Check(resolver.PendingCount == 0, "a full press and release leaves nothing pending", $"{resolver.PendingCount} pending");

        var lower = Press(resolver, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        var lowerRelease = Release(resolver, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        Check(lower == "1E" && lowerRelease == "9E", "a key needing no Shift sends neither wrapper byte", $"press ${lower}, release ${lowerRelease}");

        var cut = Press(resolver, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.Shift), bytes);
        var cutRelease = Release(resolver, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.Shift), bytes);
        Check(cut == "AA1E" && cutRelease == "9E2A", "a held Shift is released to match an unshifted entry, and restored",
            $"press 'a' while holding Shift → ${cut}; release → ${cutRelease}");

        var passthrough = Press(resolver, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.Shift), bytes);
        var passthroughRelease = Release(resolver, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.Shift), bytes);
        Check(passthrough == "1E" && passthroughRelease == "9E", "nothing is sent when the entry matches what the user holds",
            $"press 'A' while holding Shift → ${passthrough}; release → ${passthroughRelease}");

        var arrow = Press(resolver, new KeyStroke(0, KeyBlock.Main, 0x48, HeldModifiers.None), bytes);
        var arrowRelease = Release(resolver, new KeyStroke(0, KeyBlock.Main, 0x48, HeldModifiers.None), bytes);
        Check(arrow == "48" && arrowRelease == "C8", "a key with no character goes by position, Shift untouched",
            $"Up → press ${arrow}, release ${arrowRelease}");

        var taps = Press(resolver, new KeyStroke(0x2026, KeyBlock.Main, 0x34, HeldModifiers.None), bytes);
        var tapsRelease = Release(resolver, new KeyStroke(0x2026, KeyBlock.Main, 0x34, HeldModifiers.None), bytes);
        Check(taps == "34B434B434" && tapsRelease == "B4", "three periods are three taps, and the last is held",
            $"press '…' → ${taps}; release → ${tapsRelease}");

        Press(resolver, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        Press(resolver, new KeyStroke('b', KeyBlock.Main, 0x30, HeldModifiers.None), bytes);
        var all = resolver.ReleaseAll(bytes);
        var allBytes = Hex(bytes, all);
        Check(allBytes == "9EAA" + "B0" && resolver.PendingCount == 0, "losing focus retires every key and its wrapper",
            $"ReleaseAll → ${allBytes}, {resolver.PendingCount} pending");

        var nothing = resolver.Press(new KeyStroke(0, KeyBlock.Main, -1, HeldModifiers.None), bytes);
        Check(nothing == 0, "a stroke with no character and no position sends nothing", $"{nothing} bytes");
    }

    // =============================================================================================
    // 8. The host key's own position: pairing across a modifier change, and the Shift the host holds.
    // =============================================================================================
    static void TheKeyIdentity(KeyboardLayouts data)
    {
        Row("Row 8 — the host key's own position: a release pairs by it, and the Shift the host holds is a key (#685)");

        Span<byte> bytes = stackalloc byte[64];
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        var uk = new KeyResolver(data, UnitedKingdom);

        // A1: the key's position pairs the release although the character the browser resolved changed.
        var pressLower = Press(uk, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        var releaseUpper = Release(uk, new KeyStroke('A', KeyBlock.Main, 0x1E, HeldModifiers.Shift), bytes);
        Check(pressLower == "1E" && releaseUpper == "9E" && uk.PendingCount == 0,
            "a release breaks the make of its own position although the resolved character changed with Shift — the host key, not the character",
            $"key-down 'a' at $1E → {pressLower}; key-up 'A' at $1E → {releaseUpper}, {uk.PendingCount} pending");

        // A V1 post without a position pairs by the character's code point, as it did. The position is
        // -1 so an unresolved character never falls into the position rule as a scancode (#685 trap 1).
        var legacyPress = Press(uk, new KeyStroke('a', KeyBlock.Main, -1, HeldModifiers.None), bytes);
        var legacyRelease = Release(uk, new KeyStroke('a', KeyBlock.Main, -1, HeldModifiers.None), bytes);
        Check(legacyPress == "1E" && legacyRelease == "9E" && uk.PendingCount == 0,
            "a V1 stroke with no position pairs by the character's code point, and its make and break are the same bytes",
            $"press → {legacyPress}, release → {legacyRelease}");

        var unmapped = Press(uk, new KeyStroke(0x20AC, KeyBlock.Main, -1, HeldModifiers.None), bytes);
        Check(unmapped.Length == 0,
            "an unmapped character with no position sends nothing — a code point is never read as a scancode",
            $"'€' at position -1 → {unmapped.Length / 2} byte(s)");

        // A2: Shift down, 7 (unshifted UK entry) cut and made, release restoring Shift, Shift up — the brief's
        // witness sequence, then the next 'a' carries no wrapper.
        var shiftDown = Press(uk, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
        var sevenDown = Press(uk, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var sevenUp = Release(uk, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var shiftUp = Release(uk, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
        Check(shiftDown == "2A" && sevenDown == "AA08" && sevenUp == "882A" && shiftUp == "AA" && uk.PendingCount == 0,
            "Shift down (2A), 7 (AA 08), release (88 2A), Shift up (AA) — the Shift the wrapper cut is the host's own key and ends up released",
            $"Shift ↓ {shiftDown}, 7 ↓ {sevenDown}, 7 ↑ {sevenUp}, Shift ↑ {shiftUp}");

        var nextDown = Press(uk, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        var nextUp = Release(uk, new KeyStroke('a', KeyBlock.Main, 0x1E, HeldModifiers.None), bytes);
        Check(nextDown == "1E" && nextUp == "9E",
            "the next 'a' after the shifted digit carries no wrapper — the machine's Shift is up",
            $"press {nextDown}, release {nextUp}");

        // Shift released mid-stroke: the cut is not restored, or the machine is left latched (red on the parent).
        var down = Press(uk, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
        var cut = Press(uk, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var up = Release(uk, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
        var after = Release(uk, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.None), bytes);
        Check(down == "2A" && cut == "AA08" && up == "AA" && after == "88" && uk.PendingCount == 0,
            "a Shift released mid-stroke is not re-latched by the release: a cut is restored only while the host still holds that key",
            $"Shift ↓ {down}, 7 ↓ {cut}, Shift ↑ {up}, 7 ↑ {after}");

        // The right Shift is its own scancode: cut with $B6 and restored with $36, never the left Shift's.
        var right = new KeyResolver(data, UnitedKingdom);
        var rightDown = Press(right, new KeyStroke(0, KeyBlock.Main, 0x36, HeldModifiers.Shift), bytes);
        var rightCut = Press(right, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var rightRestore = Release(right, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var rightUp = Release(right, new KeyStroke(0, KeyBlock.Main, 0x36, HeldModifiers.None), bytes);
        Check(rightDown == "36" && rightCut == "B608" && rightRestore == "8836" && rightUp == "B6" && right.PendingCount == 0,
            "the right Shift the host holds is cut with its own break ($B6) and restored with its own make ($36)",
            $"Shift ↓ {rightDown}, 7 ↓ {rightCut}, 7 ↑ {rightRestore}, Shift ↑ {rightUp}");

        // The French table: '7' is the shifted column of the main digit key; under held Shift its make
        // travels alone because the machine's Shift is the host's own $2A (the seam sends that key, #685).
        var french = new KeyResolver(data, French);
        var resolved = french.Resolve(new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), targets);
        var fShiftDown = Press(french, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
        var fSevenDown = Press(french, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var fSevenUp = Release(french, new KeyStroke('7', KeyBlock.Main, 0x08, HeldModifiers.Shift), bytes);
        var fShiftUp = Release(french, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
        Check(resolved == 1 && targets[0].Position == 0x08 && targets[0].NeedsShift && targets[0].Source == ResolutionSource.Shifted
              && fShiftDown == "2A" && fSevenDown == "08" && fSevenUp == "88" && fShiftUp == "AA",
            "on the French table '7' is a shifted entry: under held Shift its make travels alone, the machine's Shift being the host's own $2A",
            resolved == 1
                ? $"resolve $7 → ${targets[0].Position:X2}/{targets[0].Source}, shift={targets[0].NeedsShift}; Shift ↓ {fShiftDown}, 7 ↓ {fSevenDown}, 7 ↑ {fSevenUp}, Shift ↑ {fShiftUp}"
                : $"resolve $7 → {resolved} target(s)");
    }

    // =============================================================================================
    // 9. Every layout through the new key path — the witness on each of the 22 tables (#685).
    // =============================================================================================
    static void TheLanguages(KeyboardLayouts data)
    {
        Row("Row 9 — all 22 layouts through the new key path: the pair, the held Shift key, the mid-stroke release");

        Span<byte> bytes = stackalloc byte[64];
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        int clean = 0;
        string firstCleanRefusal = "none";
        bool leftOk = true, rightOk = true, midStrokeOk = true, shiftedHeldOk = true, pairOk = true;
        string leftDetail = "", rightDetail = "", midDetail = "", shiftedDetail = "", pairDetail = "";
        int tested = 0;

        foreach (var layout in Sorted(data))
        {
            var resolver = new KeyResolver(data, layout.Id);

            // A clean pair: one main-block position whose unshifted and shifted characters each resolve
            // to that own position in their own column — no other key's column shadows either.
            int pair = -1, plainCode = 0, shiftedCode = 0;
            for (var position = 0; position < KeyboardLayout.Columns && pair < 0; position++)
            {
                if (KeyboardPositions.BlockOf(position) != KeyBlock.Main)
                {
                    continue;
                }

                byte plain = layout.CodeAt(KeyColumn.Normal, position);
                byte shifted = layout.CodeAt(KeyColumn.Shifted, position);
                if (plain == 0 || shifted == 0 || plain == shifted)
                {
                    continue;
                }

                int plainChar = layout.Charset.ToCharacter(plain, out _);
                int shiftedChar = layout.Charset.ToCharacter(shifted, out _);
                if (plainChar == 0 || shiftedChar == 0)
                {
                    continue;
                }

                if (resolver.Resolve(new KeyStroke(plainChar, KeyBlock.Main, position, HeldModifiers.None), targets) == 1
                    && targets[0].Position == position && targets[0].Source == ResolutionSource.Normal && !targets[0].NeedsShift
                    && resolver.Resolve(new KeyStroke(shiftedChar, KeyBlock.Main, position, HeldModifiers.None), targets) == 1
                    && targets[0].Position == position && targets[0].Source == ResolutionSource.Shifted && targets[0].NeedsShift)
                {
                    pair = position;
                    plainCode = plainChar;
                    shiftedCode = shiftedChar;
                }
            }

            if (pair < 0)
            {
                firstCleanRefusal = layout.Id;
                continue;
            }

            clean++;
            tested++;
            string make = pair.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
            string brk = (pair | 0x80).ToString("X2", System.Globalization.CultureInfo.InvariantCulture);

            // Left Shift held: the unshifted entry cuts the host's key ($AA), is restored ($2A) on the
            // release while the host still holds Shift, and the Shift key's own break ($AA) ends it.
            var lDown = Press(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
            var lMake = Press(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var lBreak = Release(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var lUp = Release(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
            if (!(lDown == "2A" && lMake == "AA" + make && lBreak == brk + "2A" && lUp == "AA" && resolver.PendingCount == 0))
            {
                leftOk = false;
                if (leftDetail.Length == 0)
                {
                    leftDetail = $"{layout.Id} at ${make}: {lDown} | {lMake} | {lBreak} | {lUp}";
                }
            }

            // Right Shift held: the same pair through $36/$B6, never the left Shift's bytes.
            var rDown = Press(resolver, new KeyStroke(0, KeyBlock.Main, 0x36, HeldModifiers.Shift), bytes);
            var rMake = Press(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var rBreak = Release(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var rUp = Release(resolver, new KeyStroke(0, KeyBlock.Main, 0x36, HeldModifiers.None), bytes);
            if (!(rDown == "36" && rMake == "B6" + make && rBreak == brk + "36" && rUp == "B6" && resolver.PendingCount == 0))
            {
                rightOk = false;
                if (rightDetail.Length == 0)
                {
                    rightDetail = $"{layout.Id} at ${make}: {rDown} | {rMake} | {rBreak} | {rUp}";
                }
            }

            // Shift released mid-stroke: the cut is not restored by the key's release.
            var mDown = Press(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
            var mMake = Press(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var mUp = Release(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
            var mBreak = Release(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.None), bytes);
            if (!(mDown == "2A" && mMake == "AA" + make && mUp == "AA" && mBreak == brk && resolver.PendingCount == 0))
            {
                midStrokeOk = false;
                if (midDetail.Length == 0)
                {
                    midDetail = $"{layout.Id} at ${make}: {mDown} | {mMake} | {mUp} | {mBreak}";
                }
            }

            // The shifted entry under held Shift: the host's own Shift key is the machine's, so the
            // make travels alone and the release adds no wrapper.
            var sDown = Press(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.Shift), bytes);
            var sMake = Press(resolver, new KeyStroke(shiftedCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var sBreak = Release(resolver, new KeyStroke(shiftedCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            var sUp = Release(resolver, new KeyStroke(0, KeyBlock.Main, 0x2A, HeldModifiers.None), bytes);
            if (!(sDown == "2A" && sMake == make && sBreak == brk && sUp == "AA" && resolver.PendingCount == 0))
            {
                shiftedHeldOk = false;
                if (shiftedDetail.Length == 0)
                {
                    shiftedDetail = $"{layout.Id} at ${make}: {sDown} | {sMake} | {sBreak} | {sUp}";
                }
            }

            // The pair across a modifier change mid-stroke: press the plain character, release the
            // shifted one at the same position with Shift held — the break is the same position's.
            var pMake = Press(resolver, new KeyStroke(plainCode, KeyBlock.Main, pair, HeldModifiers.None), bytes);
            var pBreak = Release(resolver, new KeyStroke(shiftedCode, KeyBlock.Main, pair, HeldModifiers.Shift), bytes);
            if (!(pMake == make && pBreak == brk && resolver.PendingCount == 0))
            {
                pairOk = false;
                if (pairDetail.Length == 0)
                {
                    pairDetail = $"{layout.Id} at ${make}: {pMake} | {pBreak}";
                }
            }
        }

        Check(clean == data.Layouts.Count && clean == 22,
            "every one of the 22 layouts carries a clean main-block pair whose two characters resolve to its own position",
            $"{clean} of {data.Layouts.Count} layout(s) tested; first without a clean pair: {firstCleanRefusal}");
        Check(leftOk, "left Shift: for every layout the held Shift key cuts ($AA), the release restores ($2A) while held, and the Shift key's own break ($AA) ends it",
            leftOk ? $"{tested} of {tested} layout(s) at their own pair" : leftDetail);
        Check(rightOk, "right Shift: for every layout the held right Shift key is cut with its own $B6 and restored with its own $36",
            rightOk ? $"{tested} of {tested} layout(s)" : rightDetail);
        Check(midStrokeOk, "for every layout a Shift released mid-stroke is not re-latched by the key's release",
            midStrokeOk ? $"{tested} of {tested} layout(s)" : midDetail);
        Check(shiftedHeldOk, "for every layout a shifted entry under held Shift travels alone — the host's own Shift key is the machine's",
            shiftedHeldOk ? $"{tested} of {tested} layout(s)" : shiftedDetail);
        Check(pairOk, "for every layout the plain press and the shifted release of one position pair across the modifier change",
            pairOk ? $"{tested} of {tested} layout(s)" : pairDetail);
    }

    // =============================================================================================
    // Helpers
    // =============================================================================================
    static void Row(string header)
    {
        Console.WriteLine(header);
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
        }
        else
        {
            _failures++;
            Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
        }
    }

    /// <summary>
    /// The layouts in id order. The loader keeps them in an immutable dictionary, whose enumeration order
    /// is hash-based and therefore differs from process to process — and this check's log is quoted, so the
    /// lines must come out in the same order twice.
    /// </summary>
    static IEnumerable<KeyboardLayout> Sorted(KeyboardLayouts data) =>
        data.Layouts.Values.OrderBy(l => l.Id, StringComparer.Ordinal);

    static byte[] Table(KeyboardLayout layout, KeyColumn column) =>
        column == KeyColumn.Normal ? layout.Normal : column == KeyColumn.Shifted ? layout.Shifted : layout.Caps;

    static string First(List<string> items) => items.Count == 0 ? string.Empty : $" (first: {items[0]})";

    /// <summary>The fallback expansion as hex code points, or the character itself when the list is silent.</summary>
    static string Sequence(int character)
    {
        var fallback = KeyResolver.AsciiFallback(character);
        if (fallback.IsEmpty)
        {
            return Convert.ToHexString([(byte)character]);
        }

        var bytes = new byte[fallback.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)fallback[i];
        }

        return Convert.ToHexString(bytes);
    }

    static int Char(KeyboardLayout layout, int code) => layout.Charset.ToCharacter(code, out _);

    /// <summary>Presses through the resolver and prints the bytes as hex, in the image's own order.</summary>
    static string Press(KeyResolver resolver, KeyStroke stroke, Span<byte> bytes) =>
        Hex(bytes, resolver.Press(stroke, bytes));

    static string Release(KeyResolver resolver, KeyStroke stroke, Span<byte> bytes) =>
        Hex(bytes, resolver.Release(stroke, bytes));

    static string Hex(Span<byte> bytes, int count) => Convert.ToHexString(bytes[..count]);
}
