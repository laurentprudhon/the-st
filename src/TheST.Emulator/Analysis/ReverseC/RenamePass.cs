using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>The rename pass's result: the rewritten project and the store row that records the name.</summary>
public sealed record RenameOutcome(ProjectDocument Project, string Kind, uint AnchorAddress, string Location,
                                   string Scope, string Offset, string OldName, string NewName);

/// <summary>The retype pass's result: the rewritten project, the new declaration's extent and store anchor.</summary>
public sealed record RetypeOutcome(ProjectDocument Project, string Kind, uint Address, int Extent, string Name,
                                   ReverseCType Type, int Count, long UntilValue, int UntilWidth);

/// <summary>
/// The deterministic rename and retype passes (#553) over a decompiled project's declarations and
/// statements. Scope-aware, word-bounded, comments and end-of-line listings preserved, unknown or
/// ambiguous names refused by name; every edit is proven by the round-trip gate before it is returned.
/// </summary>
public static class RenamePass
{
    static readonly Regex IdentifierPattern = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    static readonly Regex RegisterNamePattern = new(@"^(?:d[0-7][bwl]?|a[0-6]|sp|sr|ccr|[nzvcx])$", RegexOptions.CultureInvariant);
    static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "if", "while", "do", "for", "else", "goto", "struct", "enum", "const", "void", "label", "uses",
        "u8", "u16", "u32", "s8", "s16", "s32", "bool", "TBD", "in", "out", "inout", "true", "false"
    };

    enum TargetKind
    {
        Function,
        Data,
        Struct,
        Enum,
        Constant,
        GlobalLabel,
        LocalLabel,
        Parameter,
        Local,
        Field
    }

    readonly record struct Token(SyntaxKind Kind, int Start, int Length, string Text);

    enum SyntaxKind
    {
        Ident,
        Number,
        Punct,
        Comment
    }

    // =========================================================================================
    // rename
    // =========================================================================================

    public static RenameOutcome Rename(ProjectDocument project, string oldName, string newName, string? scope)
    {
        if (!IdentifierPattern.IsMatch(oldName))
        {
            throw new ReverseCException("rename", "rename", 0, $"'{oldName}' is not an identifier");
        }

        if (!IdentifierPattern.IsMatch(newName) || Reserved.Contains(newName) || RegisterNamePattern.IsMatch(newName))
        {
            throw new ReverseCException("rename", "rename", 0,
                $"'{newName}' is not a usable identifier (reserved word, register name or not an identifier)");
        }

        if (oldName == newName)
        {
            throw new ReverseCException("rename", "rename", 0, $"'{oldName}' is already named '{newName}'");
        }

        RTranslationUnit unit = Parser.ParseProject(project.Declarations, project.Statements);
        ResolveTarget(unit, oldName, scope, out TargetKind kind, out RFunction? function, out RParam? parameter,
            out RDataDecl? local, out RStruct? structDef, out RField field, out RDataDecl? dataDecl,
            out RGlobalLabel? globalLabel, out string? labelName, out int fieldOffset);

        var structSizes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (RStruct structure in unit.Structs)
        {
            int size = 0;
            foreach (RField item in structure.Fields)
            {
                size += ElementSize(item.Type, structSizes) * Math.Max(1, item.ArrayLength);
            }

            structSizes[structure.Name] = size;
        }

        var globalNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (RFunction item in unit.Functions)
        {
            globalNames.Add(item.Name);
        }

        foreach (RDataDecl item in unit.Data)
        {
            if (!item.IsMachineObject && item.Place is { Kind: RPlacementKind.Absolute })
            {
                globalNames.Add(item.Name);
            }
        }

        foreach (RStruct item in unit.Structs)
        {
            globalNames.Add(item.Name);
        }

        foreach (REnum item in unit.Enums)
        {
            globalNames.Add(item.Name);
        }

        foreach (RConst item in unit.Consts)
        {
            globalNames.Add(item.Name);
        }

        foreach (RGlobalLabel item in unit.Labels)
        {
            globalNames.Add(item.Name);
        }

        // ---- scope-aware rewrite -----------------------------------------------------------
        List<Token> declarationTokens = Tokenize(project.Declarations);
        List<Token> statementTokens = Tokenize(project.Statements);
        var structSpans = new List<(string Name, int Start, int End)>();
        foreach (RStruct structure in unit.Structs)
        {
            if (FindStructSpan(project.Declarations, structure.Name) is { } span)
            {
                structSpans.Add((structure.Name, span.Start, span.End));
            }
        }

        var functionSpans = new List<(RFunction Function, int Start, int End, HashSet<string> Locals)>();
        foreach (RFunction item in unit.Functions)
        {
            int[] lines = LineStarts(project.Statements);
            int startLine = Math.Clamp(item.Line - 1, 0, lines.Length - 1);
            if (FindBraceSpan(project.Statements, lines[startLine]) is not { } span)
            {
                continue;
            }

            var locals = new HashSet<string>(StringComparer.Ordinal);
            foreach (RParam itemParam in item.Params)
            {
                locals.Add(itemParam.Name);
            }

            foreach (RStmt statement in Flatten(item.Body))
            {
                if (statement is RLocalDecl declaration)
                {
                    locals.Add(declaration.Declaration.Name);
                }
                else if (statement is RLabel label)
                {
                    locals.Add(label.Name);
                }
            }

            functionSpans.Add((item, span.Start, span.End, locals));
        }

        uint AnchorAddress;
        string storeLocation = string.Empty;
        string storeScope = string.Empty;
        string storeOffset = string.Empty;
        string storeKind;

        bool RewriteDeclaration(ProjectDocument document, Token token, List<Token> tokens, int index)
        {
            bool insideStructBody = structSpans.Any(span => token.Start >= span.Start && token.Start < span.End);
            switch (kind)
            {
                case TargetKind.Function:
                case TargetKind.Data:
                case TargetKind.Struct:
                case TargetKind.Enum:
                case TargetKind.Constant:
                case TargetKind.GlobalLabel:
                {
                    if (PrecededByMemberAccess(document.Declarations, token.Start, tokens, index))
                    {
                        return false;
                    }

                    if (insideStructBody && IsFieldNamePosition(tokens, index))
                    {
                        return false;
                    }

                    foreach ((RFunction fn, int start, int end, HashSet<string> locals) in functionSpans)
                    {
                        if (token.Start >= start && token.Start < end && locals.Contains(oldName) && fn.Name != oldName)
                        {
                            return false;
                        }
                    }

                    return true;
                }
                case TargetKind.LocalLabel:
                    return false;
                case TargetKind.Parameter:
                case TargetKind.Local:
                    return false;
                case TargetKind.Field:
                {
                    (string Name, int Start, int End) owner = structSpans.First(span => span.Name == structDef!.Name);
                    if (token.Start >= owner.Start && token.Start < owner.End)
                    {
                        return IsFieldNamePosition(tokens, index);
                    }

                    return IsFieldAccess(tokens, index);
                }
                default:
                    return false;
            }
        }

        bool RewriteStatement(ProjectDocument document, Token token, List<Token> tokens, int index)
        {
            switch (kind)
            {
                case TargetKind.Function:
                case TargetKind.Data:
                case TargetKind.Struct:
                case TargetKind.Enum:
                case TargetKind.Constant:
                case TargetKind.GlobalLabel:
                {
                    if (PrecededByMemberAccess(document.Statements, token.Start, tokens, index))
                    {
                        return false;
                    }

                    foreach ((RFunction fn, int start, int end, HashSet<string> locals) in functionSpans)
                    {
                        if (token.Start >= start && token.Start < end && locals.Contains(oldName) && fn.Name != oldName)
                        {
                            return false;
                        }
                    }

                    return true;
                }
                case TargetKind.Parameter:
                case TargetKind.Local:
                {
                    if (!functionSpans.Any(span => span.Function.Name == function!.Name &&
                                                   token.Start >= span.Start && token.Start < span.End))
                    {
                        return false;
                    }

                    if (PrecededByMemberAccess(document.Statements, token.Start, tokens, index) ||
                        FollowedByCallParen(tokens, index) ||
                        PrecededByKeyword(tokens, index, "struct") || PrecededByKeyword(tokens, index, "enum") ||
                        PrecededByKeyword(tokens, index, "label"))
                    {
                        return false;
                    }

                    return !InsideUsesClause(tokens, index, functionSpans, function!.Name);
                }
                case TargetKind.LocalLabel:
                {
                    if (!functionSpans.Any(span => span.Function.Name == function!.Name &&
                                                   token.Start >= span.Start && token.Start < span.End))
                    {
                        return false;
                    }

                    return IsBranchPosition(tokens, index);
                }
                case TargetKind.Field:
                    return IsFieldAccess(tokens, index);
                default:
                    return false;
            }
        }

        // ---- new-name collisions ------------------------------------------------------------
        switch (kind)
        {
            case TargetKind.Function:
            case TargetKind.Data:
            case TargetKind.Struct:
            case TargetKind.Enum:
            case TargetKind.Constant:
            case TargetKind.GlobalLabel:
            {
                if (globalNames.Contains(newName))
                {
                    throw new ReverseCException("rename", "rename", 0, $"'{newName}' is already a symbol in the project");
                }

                foreach ((RFunction fn, int _, int _, HashSet<string> locals) in functionSpans)
                {
                    if (locals.Contains(newName))
                    {
                        throw new ReverseCException("rename", "rename", 0,
                            $"'{newName}' is already a local, parameter or label in function '{fn.Name}'");
                    }
                }

                break;
            }
            case TargetKind.Parameter:
            case TargetKind.Local:
            case TargetKind.LocalLabel:
            {
                if (globalNames.Contains(newName))
                {
                    throw new ReverseCException("rename", "rename", 0, $"'{newName}' is already a global symbol");
                }

                var locals = functionSpans.First(span => span.Function.Name == function!.Name).Locals;
                if (locals.Contains(newName))
                {
                    throw new ReverseCException("rename", "rename", 0,
                        $"'{newName}' is already a local, parameter or label in function '{function!.Name}'");
                }

                break;
            }
            case TargetKind.Field:
            {
                if (structDef!.Fields.Any(item => item.Name == newName))
                {
                    throw new ReverseCException("rename", "rename", 0,
                        $"struct '{structDef.Name}' already declares a field '{newName}'");
                }

                break;
            }
        }

        // ---- rewrite -------------------------------------------------------------------------
        var declarationBuilder = new ProjectDocument(project.Manifest, project.Declarations, project.Statements, null);
        string declarations = RewriteTokens(project.Declarations, declarationTokens, oldName, newName,
            (token, tokens, index) => RewriteDeclaration(declarationBuilder, token, tokens, index));
        string statements = RewriteTokens(project.Statements, statementTokens, oldName, newName,
            (token, tokens, index) => RewriteStatement(declarationBuilder, token, tokens, index));

        if (declarations == project.Declarations && statements == project.Statements)
        {
            throw new ReverseCException("rename", "rename", 0,
                $"'{oldName}' has no declaration or use in the project that the rename pass can rewrite" +
                (scope is null ? string.Empty : $" in scope '{scope}'"));
        }

        // ---- the round trip, before the edit is accepted ----------------------------------------
        ProjectDocument rewritten = new(project.Manifest, declarations, statements, null);
        RoundTripReport report = RoundTrip.Verify(rewritten);
        if (report.CompileError is { } error)
        {
            throw new ReverseCException("rename", "rename", 0,
                $"the rename '{oldName}' -> '{newName}' does not compile: {error.Locate()}");
        }

        if (!report.Equal)
        {
            string detail = report.First is { } first
                ? $"{first.Segment} at 0x{(first.Address ?? 0):X8}: expected {first.Expected}, actual {first.Actual}"
                : "the round trip differs";
            throw new ReverseCException("rename", "rename", 0,
                $"the rename '{oldName}' -> '{newName}' does not round-trip: {detail}");
        }

        switch (kind)
        {
            case TargetKind.Function:
                AnchorAddress = function!.Address;
                storeKind = "function";
                break;
            case TargetKind.Data:
                AnchorAddress = dataDecl!.Address ?? 0;
                storeKind = dataDecl.Type.Kind == ReverseCTypeKind.Struct ? "struct"
                    : dataDecl.ArrayLength > 0 || dataDecl.IsUntil ? "array" : "variable";
                break;
            case TargetKind.Struct:
                AnchorAddress = unit.Data.FirstOrDefault(item => item.Type.Kind == ReverseCTypeKind.Struct &&
                                                                 item.Type.StructName == structDef!.Name)?.Address ?? 0;
                storeKind = "struct";
                break;
            case TargetKind.Enum:
                AnchorAddress = 0;
                storeKind = "enum";
                break;
            case TargetKind.Constant:
                AnchorAddress = 0;
                storeKind = "constant";
                break;
            case TargetKind.GlobalLabel:
                AnchorAddress = globalLabel!.Address;
                storeKind = "label";
                break;
            case TargetKind.LocalLabel:
            {
                // A label row anchors at the label's own address (the binding the compiler's layout
                // gave it), never at the function's entry: a function's second label is a second place.
                // The function stays the row's scope.
                LabelBinding? binding = report.Compiled?.LocalLabels.FirstOrDefault(item =>
                    string.Equals(item.Function, function!.Name, StringComparison.Ordinal) &&
                    string.Equals(item.Name, newName, StringComparison.Ordinal));
                if (binding is null)
                {
                    throw new ReverseCException("rename", "rename", 0,
                        $"the label '{newName}' has no binding in function '{function!.Name}' after the rename");
                }

                AnchorAddress = binding.Address;
                storeScope = function!.Name;
                storeKind = "label";
                break;
            }
            case TargetKind.Parameter:
                AnchorAddress = function!.Address;
                storeScope = function.Name;
                storeLocation = PlacementText(parameter!.Place);
                storeKind = "parameter";
                break;
            case TargetKind.Local:
                AnchorAddress = function!.Address;
                storeScope = function.Name;
                storeLocation = PlacementText(local!.Place ?? new RPlacement(RPlacementKind.Absolute));
                storeKind = "variable";
                break;
            default:
                AnchorAddress = 0;
                storeKind = "field";
                storeScope = structDef!.Name;
                storeLocation = "field";
                storeOffset = "0x" + fieldOffset.ToString("X2", CultureInfo.InvariantCulture);
                break;
        }

        return new RenameOutcome(rewritten, storeKind, AnchorAddress, storeLocation, storeScope, storeOffset,
            oldName, newName);
    }

    static void ResolveTarget(RTranslationUnit unit, string oldName, string? scope, out TargetKind kind,
        out RFunction? function, out RParam? parameter, out RDataDecl? local, out RStruct? structDef,
        out RField field, out RDataDecl? dataDecl, out RGlobalLabel? globalLabel, out string? labelName,
        out int fieldOffset)
    {
        function = null;
        parameter = null;
        local = null;
        structDef = null;
        field = default!;
        dataDecl = null;
        globalLabel = null;
        labelName = null;
        fieldOffset = 0;
        kind = TargetKind.Function;

        if (scope is not null)
        {
            RStruct? scopedStruct = unit.Structs.FirstOrDefault(item => item.Name == scope);
            if (scopedStruct is not null)
            {
                if (FindField(scopedStruct, oldName, out field, out fieldOffset))
                {
                    structDef = scopedStruct;
                    kind = TargetKind.Field;
                    return;
                }

                throw new ReverseCException("rename", "rename", 0,
                    $"struct '{scope}' has no field '{oldName}'");
            }

            function = unit.Functions.FirstOrDefault(item => item.Name == scope) ??
                       throw new ReverseCException("rename", "rename", 0, $"unknown scope '{scope}': no function or struct carries it");
            ResolveInFunction(function, oldName, out kind, out parameter, out local, out labelName);
            return;
        }

        if (unit.Functions.Any(item => item.Name == oldName))
        {
            function = unit.Functions.First(item => item.Name == oldName);
            kind = TargetKind.Function;
            return;
        }

        dataDecl = unit.Data.FirstOrDefault(item => !item.IsMachineObject &&
                                                    item.Place is { Kind: RPlacementKind.Absolute } &&
                                                    item.Name == oldName);
        if (dataDecl is not null)
        {
            kind = TargetKind.Data;
            return;
        }

        structDef = unit.Structs.FirstOrDefault(item => item.Name == oldName);
        if (structDef is not null)
        {
            kind = TargetKind.Struct;
            return;
        }

        if (unit.Enums.Any(item => item.Name == oldName))
        {
            kind = TargetKind.Enum;
            return;
        }

        if (unit.Consts.Any(item => item.Name == oldName))
        {
            kind = TargetKind.Constant;
            return;
        }

        globalLabel = unit.Labels.FirstOrDefault(item => item.Name == oldName);
        if (globalLabel is not null)
        {
            kind = TargetKind.GlobalLabel;
            return;
        }

        // function-local names: a parameter or local of exactly one function, then a local label
        var parameterOwners = new List<RFunction>();
        var localOwners = new List<RFunction>();
        var labelOwners = new List<RFunction>();
        foreach (RFunction item in unit.Functions)
        {
            if (item.Params.Any(p => p.Name == oldName))
            {
                parameterOwners.Add(item);
            }

            if (Flatten(item.Body).Any(statement => statement is RLocalDecl declaration && declaration.Declaration.Name == oldName))
            {
                localOwners.Add(item);
            }

            if (Flatten(item.Body).Any(statement => statement is RLabel label && label.Name == oldName))
            {
                labelOwners.Add(item);
            }
        }

        var owners = parameterOwners.Concat(localOwners).Distinct().ToList();
        if (owners.Count > 1)
        {
            throw new ReverseCException("rename", "rename", 0,
                $"'{oldName}' is a local name in more than one function ({string.Join(", ", owners.Select(item => item.Name))}); pass --scope <function>");
        }

        if (owners.Count == 1)
        {
            ResolveInFunction(owners[0], oldName, out kind, out parameter, out local, out labelName);
            function = owners[0];
            return;
        }

        if (labelOwners.Count > 1)
        {
            throw new ReverseCException("rename", "rename", 0,
                $"label '{oldName}' is declared in more than one function ({string.Join(", ", labelOwners.Select(item => item.Name))}); pass --scope <function>");
        }

        if (labelOwners.Count == 1)
        {
            function = labelOwners[0];
            kind = TargetKind.LocalLabel;
            labelName = oldName;
            return;
        }

        var fieldStructs = unit.Structs.Where(item => item.Fields.Any(f => f.Name == oldName)).ToList();
        if (fieldStructs.Count > 1)
        {
            throw new ReverseCException("rename", "rename", 0,
                $"field '{oldName}' is declared by more than one struct ({string.Join(", ", fieldStructs.Select(item => item.Name))}); pass --scope <struct>");
        }

        if (fieldStructs.Count == 1)
        {
            structDef = fieldStructs[0];
            FindField(structDef, oldName, out field, out fieldOffset);
            kind = TargetKind.Field;
            return;
        }

        throw new ReverseCException("rename", "rename", 0,
            $"no function, data declaration, struct, enum, constant, label, parameter, local or field named '{oldName}'");
    }

    static void ResolveInFunction(RFunction function, string oldName, out TargetKind kind, out RParam? parameter,
        out RDataDecl? local, out string? labelName)
    {
        parameter = function.Params.FirstOrDefault(item => item.Name == oldName);
        if (parameter is not null)
        {
            kind = TargetKind.Parameter;
            local = null;
            labelName = null;
            return;
        }

        local = Flatten(function.Body)
            .Where(statement => statement is RLocalDecl)
            .Select(statement => ((RLocalDecl)statement).Declaration)
            .FirstOrDefault(declaration => declaration.Name == oldName);
        if (local is not null)
        {
            kind = TargetKind.Local;
            labelName = null;
            return;
        }

        if (Flatten(function.Body).Any(statement => statement is RLabel label && label.Name == oldName))
        {
            kind = TargetKind.LocalLabel;
            labelName = oldName;
            return;
        }

        throw new ReverseCException("rename", "rename", 0,
            $"function '{function.Name}' has no parameter, local or label named '{oldName}'");
    }

    // =========================================================================================
    // retype
    // =========================================================================================

    public static RetypeOutcome Retype(ProjectDocument project, uint address, string name, ReverseCType? scalarType,
        string? structName, int count, long untilValue, int untilWidth)
    {
        if (!IdentifierPattern.IsMatch(name) || Reserved.Contains(name) || RegisterNamePattern.IsMatch(name))
        {
            throw new ReverseCException("retype", "retype", 0, $"'{name}' is not a usable identifier");
        }

        RTranslationUnit unit = Parser.ParseProject(project.Declarations, project.Statements);
        var structSizes = new Dictionary<string, int>(StringComparer.Ordinal);
        RStruct? structure = null;
        foreach (RStruct item in unit.Structs)
        {
            int size = 0;
            foreach (RField fieldItem in item.Fields)
            {
                size += ElementSize(fieldItem.Type, structSizes) * Math.Max(1, fieldItem.ArrayLength);
            }

            structSizes[item.Name] = size;
        }

        ReverseCType type;
        if (structName is not null)
        {
            structure = unit.Structs.FirstOrDefault(item => item.Name == structName) ??
                        throw new ReverseCException("retype", "retype", 0, $"unknown struct '{structName}' in the project's declarations");
            type = ReverseCType.StructOf(structName);
        }
        else
        {
            if (scalarType is null || scalarType.Kind is ReverseCTypeKind.Void or ReverseCTypeKind.Struct or ReverseCTypeKind.Pointer or ReverseCTypeKind.Enum)
            {
                throw new ReverseCException("retype", "retype", 0, "retype needs --type <u8|u16|u32|s8|s16|s32> or --struct <Name>");
            }

            type = scalarType;
        }

        int element = structure is not null ? structSizes[structure.Name] : type.Size;
        if (element is not (1 or 2 or 4) && structure is null)
        {
            throw new ReverseCException("retype", "retype", 0, $"type '{type.Render()}' is not 1, 2 or 4 bytes");
        }

        if (structure is not null && element <= 0)
        {
            throw new ReverseCException("retype", "retype", 0, $"struct '{structure.Name}' has no size");
        }

        byte[] image = project.Manifest.IsRom
            ? project.Manifest.OriginalText
            : [.. project.Manifest.OriginalText, .. project.Manifest.OriginalData];
        uint execStart = project.Manifest.ImageStart;

        bool isArray = count > 1 || untilWidth > 0;
        string arrayText;
        int extent;
        if (untilWidth > 0)
        {
            arrayText = "[until " + FormatTerminator(untilValue, untilWidth) + "]";
            extent = ScanUntil(image, execStart, address, element, untilValue, untilWidth);
            if (extent < 0)
            {
                throw new ReverseCException("retype", "retype", 0,
                    $"the terminator {FormatTerminator(untilValue, untilWidth)} is not in the data at 0x{address:X8} before the end of the image");
            }
        }
        else if (count > 1)
        {
            arrayText = "[" + count.ToString(CultureInfo.InvariantCulture) + "]";
            extent = element * count;
        }
        else
        {
            arrayText = string.Empty;
            extent = element;
        }

        // ---- the covering declaration ---------------------------------------------------------
        RDataDecl? covering = null;
        uint oldStart = 0;
        int oldExtent = 0;
        foreach (RDataDecl declaration in unit.Data)
        {
            if (declaration.IsMachineObject || declaration.Place is not { Kind: RPlacementKind.Absolute } ||
                declaration.Address is not { } declAddress)
            {
                continue;
            }

            int declExtent = DeclarationExtent(declaration, image, execStart, structSizes);
            if (declExtent <= 0 || address < declAddress || (long)address >= (long)declAddress + declExtent)
            {
                continue;
            }

            covering = declaration;
            oldStart = declAddress;
            oldExtent = declExtent;
            break;
        }

        if (covering is null)
        {
            throw new ReverseCException("retype", "retype", 0,
                $"no placed data declaration covers address 0x{address:X8}");
        }

        if (covering.Init is not null)
        {
            throw new ReverseCException("retype", "retype", 0,
                $"declaration '{covering.Name}' spells its bytes (an initializer or a relocated pointer); retype a view declaration instead");
        }

        long oldEnd = (long)oldStart + oldExtent;
        if ((long)address + extent > oldEnd)
        {
            throw new ReverseCException("retype", "retype", 0,
                $"the retyped region 0x{address:X8}..0x{(address + (uint)extent):X8} ({extent} bytes) is outside the declaration '{covering.Name}' (0x{oldStart:X8}..0x{oldEnd:X8}, {oldExtent} bytes)");
        }

        var declarationNames = new HashSet<string>(unit.Data.Where(item => !item.IsMachineObject).Select(item => item.Name),
            StringComparer.Ordinal);
        if (declarationNames.Contains(name))
        {
            throw new ReverseCException("retype", "retype", 0, $"a declaration named '{name}' already exists in the project");
        }

        string typeText = structure is not null ? "struct " + structure.Name : type.Render();
        var replacement = new List<string>();
        if (address > oldStart)
        {
            replacement.Add("u8 " + covering.Name + "[" + (address - oldStart).ToString(CultureInfo.InvariantCulture) +
                            "] @ 0x" + oldStart.ToString("X8", CultureInfo.InvariantCulture) + ";");
        }

        replacement.Add(typeText + " " + name + arrayText + " @ 0x" + address.ToString("X8", CultureInfo.InvariantCulture) + ";");

        uint after = unchecked(address + (uint)extent);
        if (after < oldEnd)
        {
            string postName = "d_" + after.ToString("X8", CultureInfo.InvariantCulture);
            while (declarationNames.Contains(postName))
            {
                postName += "_tail";
            }

            replacement.Add("u8 " + postName + "[" + (oldEnd - after).ToString(CultureInfo.InvariantCulture) +
                            "] @ 0x" + after.ToString("X8", CultureInfo.InvariantCulture) + ";");
        }

        string declarations = ReplaceDeclaration(project.Declarations, covering, replacement);
        string typeTextForShape = structure is not null ? "struct " + structure.Name : type.Render();
        bool sameShape = covering.Type.Kind == type.Kind && covering.Type.Render() == typeTextForShape &&
                         oldExtent == extent && covering.IsUntil == (untilWidth > 0) &&
                         covering.ArrayLength == (isArray && untilWidth == 0 ? count : 0);
        string statements = RewriteCastUses(project.Statements, unit, address, extent, name, type, structure,
            element, structSizes, count, isArray, untilWidth > 0, covering.Name, address == oldStart, sameShape);

        ProjectDocument rewritten = new(project.Manifest, declarations, statements, null);
        RoundTripReport report = RoundTrip.Verify(rewritten);
        if (report.CompileError is { } error)
        {
            throw new ReverseCException("retype", "retype", 0, $"the retype to '{name}' does not compile: {error.Locate()}");
        }

        if (!report.Equal)
        {
            string detail = report.First is { } first
                ? $"{first.Segment} at 0x{(first.Address ?? 0):X8}: expected {first.Expected}, actual {first.Actual}"
                : "the round trip differs";
            throw new ReverseCException("retype", "retype", 0,
                $"the retype to '{name}' does not round-trip: {detail}");
        }

        string kind = structure is not null ? (isArray ? "array" : "struct") : isArray ? "array" : "variable";
        return new RetypeOutcome(rewritten, kind, address, extent, name, type, count, untilValue, untilWidth);
    }

    static string RewriteCastUses(string statements, RTranslationUnit unit, uint baseAddress, int extent, string name,
        ReverseCType type, RStruct? structure, int element, Dictionary<string, int> structSizes, int count,
        bool isArray, bool isUntil, string coveringName, bool coveringNameDisappears, bool sameShape)
    {
        if (isUntil)
        {
            // [until S] extents are scans; an indexed rewrite could not be proven by width alone.
            // The covering name's uses entries are still kept consistent when the name disappears.
            if (!coveringNameDisappears)
            {
                return statements;
            }

            List<Token> untilTokens = Tokenize(statements);
            return RewriteTokens(statements, untilTokens, coveringName, name,
                (_, tokens, index) => IsInsideUsesList(tokens, index));
        }

        var symbolAddresses = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (RDataDecl declaration in unit.Data)
        {
            if (!declaration.IsMachineObject && declaration.Address is { } declAddress)
            {
                symbolAddresses[declaration.Name] = declAddress;
            }
        }

        foreach (RFunction function in unit.Functions)
        {
            symbolAddresses[function.Name] = function.Address;
        }

        foreach (RGlobalLabel label in unit.Labels)
        {
            symbolAddresses[label.Name] = label.Address;
        }

        List<Token> tokens = Tokenize(statements);
        var replacements = new List<(int Start, int Length, string Text)>();
        for (int index = 0; index < tokens.Count; index++)
        {
            Token token = tokens[index];
            if (token.Kind != SyntaxKind.Punct || token.Text != "*" || index + 1 >= tokens.Count ||
                tokens[index + 1].Text != "(")
            {
                continue;
            }

            // *(T*)<address expression> — T a scalar cast type
            int cursor = index + 2;
            if (cursor + 2 >= tokens.Count || tokens[cursor].Kind != SyntaxKind.Ident ||
                tokens[cursor + 1].Kind != SyntaxKind.Punct || tokens[cursor + 1].Text != "*" ||
                tokens[cursor + 2].Kind != SyntaxKind.Punct || tokens[cursor + 2].Text != ")")
            {
                continue;
            }

            string inner = tokens[cursor].Text;
            if (!ReverseCType.TryParseName(inner, out ReverseCType? castType) || castType is null)
            {
                continue;
            }

            int afterCast = cursor + 3;
            if (afterCast >= tokens.Count)
            {
                continue;
            }

            uint value = 0;
            int consumed = afterCast;
            Token addressToken = tokens[afterCast];
            if (addressToken.Kind == SyntaxKind.Number)
            {
                if (!TryNumber(addressToken.Text, out value))
                {
                    continue;
                }

                consumed = afterCast + 1;
            }
            else if (addressToken.Kind == SyntaxKind.Ident && addressToken.Text == "abs_l" && afterCast + 3 < tokens.Count &&
                     tokens[afterCast + 1].Text == "(")
            {
                Token arg = tokens[afterCast + 2];
                if (arg.Kind == SyntaxKind.Number)
                {
                    if (!TryNumber(arg.Text, out value))
                    {
                        continue;
                    }
                }
                else if (arg.Kind == SyntaxKind.Ident && symbolAddresses.TryGetValue(arg.Text, out uint symbolValue))
                {
                    value = symbolValue;
                }
                else
                {
                    continue;
                }

                if (tokens[afterCast + 3].Text != ")")
                {
                    continue;
                }

                consumed = afterCast + 4;
            }
            else if (addressToken.Kind == SyntaxKind.Ident && symbolAddresses.TryGetValue(addressToken.Text, out uint direct))
            {
                value = direct;
                consumed = afterCast + 1;
            }
            else
            {
                continue;
            }

            if (value < baseAddress || (long)value >= (long)baseAddress + extent)
            {
                continue;
            }

            string? replacement = null;
            if (structure is null)
            {
                if (castType.Kind == type.Kind && value == baseAddress)
                {
                    replacement = name;
                }
                else if (isArray && castType.Kind == type.Kind && (value - baseAddress) % (uint)element == 0 &&
                         (value - baseAddress) / (uint)element < (uint)count)
                {
                    int elementIndex = (int)((value - baseAddress) / (uint)element);
                    replacement = name + "[" + elementIndex.ToString(CultureInfo.InvariantCulture) + "]";
                }
            }
            else
            {
                uint delta = value - baseAddress;
                int elementIndex = element == 0 ? 0 : (int)(delta / (uint)element);
                int within = element == 0 ? -1 : (int)(delta % (uint)element);
                if (elementIndex < (isArray ? count : 1) && within >= 0)
                {
                    int offset = 0;
                    foreach (RField field in structure.Fields)
                    {
                        int fieldSize = ElementSize(field.Type, structSizes);
                        if (field.ArrayLength == 0 && fieldSize > 0 && offset == within && field.Type.Render() == inner &&
                            field.Type.Kind == castType.Kind)
                        {
                            replacement = name +
                                          (isArray ? "[" + elementIndex.ToString(CultureInfo.InvariantCulture) + "]" : string.Empty) +
                                          "." + field.Name;
                            break;
                        }

                        offset += fieldSize * Math.Max(1, field.ArrayLength);
                    }
                }
            }

            if (replacement is null)
            {
                continue;
            }

            int startOffset = token.Start;
            int endOffset = tokens[consumed - 1].Start + tokens[consumed - 1].Length;
            replacements.Add((startOffset, endOffset - startOffset, replacement));
            index = consumed - 1;
        }

        if (coveringNameDisappears)
        {
            for (int index = 0; index < tokens.Count; index++)
            {
                Token token = tokens[index];
                if (token.Kind != SyntaxKind.Ident || token.Text != coveringName)
                {
                    continue;
                }

                if (IsInsideUsesList(tokens, index) ||
                    sameShape && !replacements.Any(item => token.Start >= item.Start && token.Start < item.Start + item.Length))
                {
                    replacements.Add((token.Start, token.Length, name));
                }
            }
        }

        if (replacements.Count == 0)
        {
            return statements;
        }

        var builder = new StringBuilder(statements);
        foreach ((int start, int length, string text) in replacements.OrderByDescending(item => item.Start))
        {
            builder.Remove(start, length).Insert(start, text);
        }

        return builder.ToString();
    }

    static bool IsInsideUsesList(List<Token> tokens, int index)
    {
        int depth = 0;
        for (int cursor = index - 1; cursor >= 0; cursor--)
        {
            Token token = tokens[cursor];
            if (token.Kind == SyntaxKind.Punct && token.Text == ")")
            {
                depth++;
            }
            else if (token.Kind == SyntaxKind.Punct && token.Text == "(")
            {
                if (depth == 0)
                {
                    return cursor >= 1 && tokens[cursor - 1].Kind == SyntaxKind.Ident && tokens[cursor - 1].Text == "uses";
                }

                depth--;
            }
        }

        return false;
    }

    static bool TryNumber(string text, out uint value)
    {
        string digits = text;
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
            return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        if (digits.StartsWith('$'))
        {
            return uint.TryParse(digits[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        return uint.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    static string ReplaceDeclaration(string declarations, RDataDecl declaration, List<string> replacementLines)
    {
        int[] lines = LineStarts(declarations);
        int startLine = Math.Clamp(declaration.Line - 1, 0, lines.Length - 1);
        int startOffset = lines[startLine];
        List<Token> tokens = Tokenize(declarations);
        var endOffset = -1;
        int depth = 0;
        foreach (Token token in tokens)
        {
            if (token.Start < startOffset)
            {
                continue;
            }

            if (token.Kind == SyntaxKind.Punct)
            {
                if (token.Text is "{" or "(" or "[")
                {
                    depth++;
                }
                else if (token.Text is "}" or ")" or "]")
                {
                    depth--;
                }
                else if (token.Text == ";" && depth <= 0)
                {
                    endOffset = token.Start + token.Length;
                    break;
                }
            }
        }

        if (endOffset < 0)
        {
            throw new ReverseCException("retype", "retype", 0, $"cannot find the end of declaration '{declaration.Name}'");
        }

        return declarations[..startOffset] + string.Join("\n", replacementLines) + declarations[endOffset..];
    }

    // =========================================================================================
    // shared helpers
    // =========================================================================================

    static int DeclarationExtent(RDataDecl declaration, byte[] image, uint execStart, Dictionary<string, int> structSizes)
    {
        int element = ElementSize(declaration.Type, structSizes);
        if (element <= 0)
        {
            return 0;
        }

        if (declaration.IsUntil)
        {
            return declaration.Address is { } address
                ? Math.Max(0, ScanUntil(image, execStart, address, element, declaration.UntilValue, declaration.UntilWidth))
                : 0;
        }

        return element * Math.Max(1, declaration.ArrayLength);
    }

    static int ElementSize(ReverseCType type, Dictionary<string, int> structSizes) => type.Kind switch
    {
        ReverseCTypeKind.Struct => structSizes.TryGetValue(type.StructName!, out int size) ? size : 0,
        ReverseCTypeKind.Pointer => 4,
        ReverseCTypeKind.Enum => type.Underlying?.Size ?? 0,
        _ => type.Size
    };

    static bool FindField(RStruct structure, string fieldName, out RField field, out int offset)
    {
        var sizes = new Dictionary<string, int>(StringComparer.Ordinal);
        int cursor = 0;
        foreach (RField item in structure.Fields)
        {
            if (item.Name == fieldName)
            {
                field = item;
                offset = cursor;
                return true;
            }

            int size = ElementSize(item.Type, sizes);
            cursor += size * Math.Max(1, item.ArrayLength);
        }

        field = default!;
        offset = 0;
        return false;
    }

    static int ScanUntil(byte[] image, uint execStart, uint address, int stride, long terminator, int width)
    {
        if (width <= 0 || stride <= 0 || address < execStart)
        {
            return -1;
        }

        uint masked = width switch
        {
            1 => (uint)(terminator & 0xFF),
            2 => (uint)(terminator & 0xFFFF),
            _ => unchecked((uint)terminator)
        };
        long start = (long)address - execStart;
        for (long slot = 0; ; slot++)
        {
            long at = start + slot * stride;
            if (at < 0 || at + width > image.Length)
            {
                return -1;
            }

            bool match = true;
            for (int i = 0; i < width; i++)
            {
                if (image[at + i] != (byte)(masked >> (8 * (width - 1 - i))))
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                long extent = slot * stride + width;
                return extent > int.MaxValue ? -1 : (int)extent;
            }
        }
    }

    static string FormatTerminator(long value, int width)
    {
        string suffix = width switch { 1 => "b", 2 => "w", _ => "l" };
        string format = width switch { 1 => "X2", 2 => "X4", _ => "X8" };
        uint masked = width == 1 ? (uint)(value & 0xFF) : width == 2 ? (uint)(value & 0xFFFF) : unchecked((uint)value);
        return "0x" + masked.ToString(format, CultureInfo.InvariantCulture) + suffix;
    }

    static string PlacementText(RPlacement place) => place.Kind switch
    {
        RPlacementKind.Absolute => "0x" + place.Address.ToString("X8", CultureInfo.InvariantCulture),
        RPlacementKind.DataRegister => "d" + place.Register.ToString(CultureInfo.InvariantCulture),
        RPlacementKind.AddressRegister => place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture),
        RPlacementKind.StackSlot => (place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture)) +
                                    (place.Offset >= 0 ? " + " : " - ") + Math.Abs(place.Offset).ToString(CultureInfo.InvariantCulture),
        RPlacementKind.Flag => place.Flag ?? "flag",
        _ => "?"
    };

    static IEnumerable<RStmt> Flatten(ImmutableArray<RStmt> statements)
    {
        foreach (RStmt statement in statements)
        {
            yield return statement;
            switch (statement)
            {
                case RBlock block:
                    foreach (RStmt inner in Flatten(block.Statements))
                    {
                        yield return inner;
                    }

                    break;
                case RIf ifs:
                    if (ifs.Then is not null)
                    {
                        foreach (RStmt inner in Flatten(ImmutableArray.Create(ifs.Then)))
                        {
                            yield return inner;
                        }
                    }

                    if (ifs.Else is not null)
                    {
                        foreach (RStmt inner in Flatten(ImmutableArray.Create(ifs.Else)))
                        {
                            yield return inner;
                        }
                    }

                    break;
                case RWhile whileStatement:
                    foreach (RStmt inner in Flatten(whileStatement.Body.Statements))
                    {
                        yield return inner;
                    }

                    break;
                case RDoWhile doWhile:
                    foreach (RStmt inner in Flatten(doWhile.Body.Statements))
                    {
                        yield return inner;
                    }

                    break;
                case RFor forLoop:
                    foreach (RStmt inner in Flatten(forLoop.Body.Statements))
                    {
                        yield return inner;
                    }

                    break;
            }
        }
    }

    static int[] LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return [.. starts];
    }

    static (int Start, int End)? FindBraceSpan(string text, int from)
    {
        int open = text.IndexOf('{', Math.Min(from, text.Length - 1));
        if (open < 0)
        {
            return null;
        }

        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                {
                    i++;
                }

                i++;
                continue;
            }

            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return (from, i + 1);
                }
            }
        }

        return null;
    }

    static (int Start, int End)? FindStructSpan(string declarations, string name)
    {
        Match match = Regex.Match(declarations,
            @"\bstruct\s+" + Regex.Escape(name) + @"\s*\{",
            RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            return null;
        }

        int open = match.Index + match.Length - 1;
        int depth = 0;
        for (int i = open; i < declarations.Length; i++)
        {
            if (declarations[i] == '/' && i + 1 < declarations.Length && declarations[i + 1] == '/')
            {
                while (i < declarations.Length && declarations[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (declarations[i] == '/' && i + 1 < declarations.Length && declarations[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < declarations.Length && !(declarations[i] == '*' && declarations[i + 1] == '/'))
                {
                    i++;
                }

                i++;
                continue;
            }

            if (declarations[i] == '{')
            {
                depth++;
            }
            else if (declarations[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return (match.Index, i + 1);
                }
            }
        }

        return null;
    }

    static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                int start = i;
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }

                tokens.Add(new Token(SyntaxKind.Comment, start, i - start, text[start..i]));
                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int start = i;
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                {
                    i++;
                }

                i = Math.Min(text.Length, i + 2);
                tokens.Add(new Token(SyntaxKind.Comment, start, i - start, text[start..i]));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                tokens.Add(new Token(SyntaxKind.Ident, start, i - start, text[start..i]));
                continue;
            }

            if (char.IsDigit(c))
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                tokens.Add(new Token(SyntaxKind.Number, start, i - start, text[start..i]));
                continue;
            }

            tokens.Add(new Token(SyntaxKind.Punct, i, 1, c.ToString()));
            i++;
        }

        return tokens;
    }

    static string RewriteTokens(string text, List<Token> tokens, string oldName, string newName,
        Func<Token, List<Token>, int, bool> shouldRewrite)
    {
        var builder = new StringBuilder(text);
        for (int index = tokens.Count - 1; index >= 0; index--)
        {
            Token token = tokens[index];
            if (token.Kind != SyntaxKind.Ident || token.Text != oldName)
            {
                continue;
            }

            if (shouldRewrite(token, tokens, index))
            {
                builder.Remove(token.Start, token.Length).Insert(token.Start, newName);
            }
        }

        return builder.ToString();
    }

    static bool PrecededByMemberAccess(string text, int start, List<Token> tokens, int index)
    {
        if (index <= 0)
        {
            return false;
        }

        Token previous = tokens[index - 1];
        if (previous.Kind == SyntaxKind.Punct && previous.Text == ".")
        {
            return true;
        }

        if (previous.Kind == SyntaxKind.Punct && previous.Text == ">" && index >= 2 &&
            tokens[index - 2].Kind == SyntaxKind.Punct && tokens[index - 2].Text == "-")
        {
            return true;
        }

        return false;
    }

    static bool IsFieldAccess(List<Token> tokens, int index)
    {
        if (!PrecededByMemberAccess(string.Empty, 0, tokens, index))
        {
            return false;
        }

        // `sr.x` / `ccr.x` is the flag x, not a member access on a user struct
        Token previous = tokens[index - 1];
        int dotIndex = previous.Text == "." ? index - 2 : index - 3;
        return !(dotIndex >= 0 && tokens[dotIndex].Kind == SyntaxKind.Ident &&
                 tokens[dotIndex].Text is "sr" or "ccr");
    }

    static bool FollowedByCallParen(List<Token> tokens, int index) =>
        index + 1 < tokens.Count && tokens[index + 1].Kind == SyntaxKind.Punct && tokens[index + 1].Text == "(";

    static bool PrecededByKeyword(List<Token> tokens, int index, string keyword) =>
        index > 0 && tokens[index - 1].Kind == SyntaxKind.Ident && tokens[index - 1].Text == keyword;

    static bool IsFieldNamePosition(List<Token> tokens, int index)
    {
        int cursor = index + 1;
        if (cursor < tokens.Count && tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == "[")
        {
            while (cursor < tokens.Count && !(tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == "]"))
            {
                cursor++;
            }

            cursor++;
        }

        if (cursor < tokens.Count && tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == ":")
        {
            return false; // a bit-field? the notation has none; keep the name as a field only before ';'
        }

        return cursor < tokens.Count && tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == ";";
    }

    static bool IsBranchPosition(List<Token> tokens, int index)
    {
        if (index + 1 < tokens.Count && tokens[index + 1].Kind == SyntaxKind.Punct && tokens[index + 1].Text == ":")
        {
            return true;
        }

        if (index >= 1 && tokens[index - 1].Kind == SyntaxKind.Ident && tokens[index - 1].Text == "goto")
        {
            return true;
        }

        if (index >= 3 && tokens[index - 1].Kind == SyntaxKind.Ident && tokens[index - 1].Text == "s" &&
            tokens[index - 2].Kind == SyntaxKind.Punct && tokens[index - 2].Text == "." &&
            tokens[index - 3].Kind == SyntaxKind.Ident && tokens[index - 3].Text == "goto")
        {
            return true;
        }

        // inside a branch-like call's argument list: dbranch(...), dbf(...), bge_s(...), bra_w(...), jsr(...)
        int depth = 0;
        for (int cursor = index - 1; cursor >= 0; cursor--)
        {
            Token token = tokens[cursor];
            if (token.Kind == SyntaxKind.Punct && token.Text == ")")
            {
                depth++;
            }
            else if (token.Kind == SyntaxKind.Punct && token.Text == "(")
            {
                if (depth == 0)
                {
                    if (cursor >= 1 && tokens[cursor - 1].Kind == SyntaxKind.Ident)
                    {
                        string callee = tokens[cursor - 1].Text;
                        return callee == "dbranch" || callee == "jsr" || callee == "jmp" || callee == "bra" ||
                               Regex.IsMatch(callee, @"^(?:d(?:b[a-z]{2}|bf)|b(?:ra|sr|[a-z]{2})_(?:s|w))$", RegexOptions.CultureInvariant);
                    }

                    return false;
                }

                depth--;
            }
        }

        return false;
    }

    static bool InsideUsesClause(List<Token> tokens, int index, List<(RFunction Function, int Start, int End, HashSet<string> Locals)> spans,
                                 string functionName)
    {
        (RFunction Function, int Start, int End, HashSet<string> Locals) span = spans.First(item => item.Function.Name == functionName);
        // the head is the text before the body's opening brace; a `uses(` inside it owns its parenthesised list
        for (int cursor = index - 1; cursor >= 0; cursor--)
        {
            if (tokens[cursor].Start < span.Start)
            {
                break;
            }

            if (tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == "{")
            {
                break;
            }

            if (tokens[cursor].Kind == SyntaxKind.Punct && tokens[cursor].Text == ")")
            {
                continue;
            }

            if (tokens[cursor].Kind == SyntaxKind.Ident && tokens[cursor].Text == "uses" && cursor + 1 < tokens.Count &&
                tokens[cursor + 1].Text == "(")
            {
                int depth = 0;
                for (int scan = cursor + 1; scan < tokens.Count; scan++)
                {
                    if (tokens[scan].Kind == SyntaxKind.Punct && tokens[scan].Text == "(")
                    {
                        depth++;
                    }
                    else if (tokens[scan].Kind == SyntaxKind.Punct && tokens[scan].Text == ")")
                    {
                        depth--;
                        if (depth == 0)
                        {
                            return index < scan;
                        }
                    }
                }
            }
        }

        return false;
    }
}
