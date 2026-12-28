using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Emulator.Analysis.Disassembly;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The notation's own small parser (no package): fixed-width types, pointers, packed structs, enums,
/// <c>const</c>/<c>#define</c>, the machine objects, top-level placement <c>@ location</c>, typed
/// literals, labels at addresses and the statement language (tier-1 operators, tier-2 intrinsic
/// calls, tier-3 sugars, and the v2 declarations/statements of design §5.5). Every error is a named
/// <see cref="ReverseCException"/> carrying the file and line.
/// </summary>
public static class Parser
{
    public const string DeclarationsFile = "declarations.c";
    public const string StatementsFile = "statements.c";

    public static RTranslationUnit ParseProject(string declarations, string statements)
    {
        var unit = new ParserInstance(declarations, DeclarationsFile);
        unit.ScanTypeNames();
        var structs = new List<RStruct>();
        var enums = new List<REnum>();
        var consts = new List<RConst>();
        var data = new List<RDataDecl>();
        var labels = new List<RGlobalLabel>();

        while (!unit.AtEnd)
        {
            if (unit.IsEnumDefinition())
            {
                REnum enumeration = unit.ParseEnum();
                enums.Add(enumeration);
                foreach (REnumMember member in enumeration.Members)
                {
                    consts.Add(new RConst(member.Name, enumeration.Underlying, member.Value));
                }
            }
            else if (unit.IsStructDefinition())
            {
                structs.Add(unit.ParseStruct());
            }
            else if (unit.IsKeyword("const"))
            {
                RConst constant = unit.ParseConst();
                consts.Add(constant);
                unit.Consts[constant.Name] = constant.Value;
            }
            else if (unit.IsKeyword("label"))
            {
                labels.Add(unit.ParseGlobalLabel());
            }
            else
            {
                data.AddRange(unit.ParseDataDecls());
            }
        }

        var functions = new List<RFunction>();
        var stmt = new ParserInstance(statements, StatementsFile);
        foreach (KeyValuePair<string, ReverseCType> pair in unit.EnumTypes)
        {
            stmt.EnumTypes[pair.Key] = pair.Value;
        }

        foreach (string name in unit.StructNames)
        {
            stmt.StructNames.Add(name);
        }

        stmt.Consts.Clear();
        foreach (RConst constant in consts)
        {
            stmt.Consts[constant.Name] = constant.Value;
        }

        while (!stmt.AtEnd)
        {
            functions.Add(stmt.ParseFunction());
        }

        return new RTranslationUnit
        {
            Structs = structs.ToImmutableArray(),
            Enums = enums.ToImmutableArray(),
            Consts = consts.ToImmutableArray(),
            Data = data.ToImmutableArray(),
            Functions = functions.ToImmutableArray(),
            Labels = labels.ToImmutableArray()
        };
    }

    /// <summary>Parse a single statement (used by the round-trip sweep and by the tests).</summary>
    public static RStmt ParseSingleStatement(string text, string file = StatementsFile)
    {
        var parser = new ParserInstance(text, file);
        RStmt statement = parser.ParseStatement();
        if (parser.PeekText == ";")
        {
            parser.Next();
        }

        if (!parser.AtEnd)
        {
            parser.Fail("unexpected text after the statement");
        }

        return statement;
    }

    /// <summary>Parse the body of a function (a sequence of statements, without the braces).</summary>
    public static ImmutableArray<RStmt> ParseStatements(string text, string file = StatementsFile)
    {
        var parser = new ParserInstance(text, file);
        var list = new List<RStmt>();
        while (!parser.AtEnd)
        {
            list.Add(parser.ParseStatement());
        }

        return list.ToImmutableArray();
    }

    public static long EvaluateConstant(RExpr expr, IReadOnlyDictionary<string, long>? consts = null)
    {
        switch (expr)
        {
            case RNumber number:
                return number.Value;
            case RIdent ident:
                if (consts is not null && consts.TryGetValue(ident.Name, out long value))
                {
                    return value;
                }

                throw new ReverseCException("parse", DeclarationsFile, 0, $"'{ident.Name}' is not a constant");
            case RUnary unary:
            {
                long operand = EvaluateConstant(unary.Operand, consts);
                return unary.Op switch
                {
                    '-' => -operand,
                    '+' => operand,
                    '~' => ~operand,
                    _ => throw new ReverseCException("parse", DeclarationsFile, 0, $"unknown unary operator '{unary.Op}'")
                };
            }

            case RBinary binary:
            {
                long left = EvaluateConstant(binary.Left, consts);
                long right = EvaluateConstant(binary.Right, consts);
                return binary.Op switch
                {
                    '+' => left + right,
                    '-' => left - right,
                    '*' => left * right,
                    '/' => right == 0 ? throw new ReverseCException("parse", DeclarationsFile, 0, "division by zero") : left / right,
                    '%' => right == 0 ? throw new ReverseCException("parse", DeclarationsFile, 0, "division by zero") : left % right,
                    '&' => left & right,
                    '|' => left | right,
                    '^' => left ^ right,
                    '<' => left << (int)right,
                    '>' => left >> (int)right,
                    _ => throw new ReverseCException("parse", DeclarationsFile, 0, $"unknown operator '{binary.Op}'")
                };
            }

            case RRelation relation:
                return EvaluateRelation(relation, consts);

            case RCast cast:
                return EvaluateConstant(cast.Value, consts);

            default:
                throw new ReverseCException("parse", DeclarationsFile, 0, "expected a constant expression");
        }
    }

    static long EvaluateRelation(RRelation relation, IReadOnlyDictionary<string, long>? consts)
    {
        long left = EvaluateConstant(relation.Left, consts);
        long right = EvaluateConstant(relation.Right, consts);
        return relation.Op switch
        {
            "==" => left == right ? 1 : 0,
            "!=" => left != right ? 1 : 0,
            "<" => left < right ? 1 : 0,
            "<=" => left <= right ? 1 : 0,
            ">" => left > right ? 1 : 0,
            ">=" => left >= right ? 1 : 0,
            _ => throw new ReverseCException("parse", DeclarationsFile, 0, $"unknown relation '{relation.Op}'")
        };
    }

    /// <summary>Reassemble <c>#define NAME expression</c> lines into <c>const u32 NAME = expression;</c>.</summary>
    public static string Preprocess(string text)
    {
        if (!text.Contains("#define", StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder();
        foreach (string rawLine in text.Split('\n'))
        {
            string trimmed = rawLine.TrimStart();
            if (trimmed.StartsWith("#define", StringComparison.Ordinal))
            {
                string rest = trimmed["#define".Length..].Trim();
                int space = rest.IndexOfAny([' ', '\t']);
                if (space <= 0)
                {
                    builder.Append(rawLine).Append('\n');
                    continue;
                }

                string name = rest[..space];
                string expression = rest[(space + 1)..].Trim();
                builder.Append("const u32 ").Append(name).Append(" = ").Append(expression).Append(";\n");
            }
            else
            {
                builder.Append(rawLine).Append('\n');
            }
        }

        return builder.ToString();
    }

    enum TokenKind
    {
        Ident,
        Number,
        Punct,
        End
    }

    readonly record struct Token(TokenKind Kind, string Text, int Line);

    sealed class ParserInstance
    {
        static readonly string[] MultiPunct =
            ["<<=", ">>=", "+=", "-=", "&=", "|=", "^=", "<<", ">>", "++", "--", "==", "!=", "<=", ">=", "->"];

        readonly string _file;
        readonly List<Token> _tokens = [];
        int _index;
        int _peeked = -1;

        public Dictionary<string, long> Consts { get; } = new();
        public Dictionary<string, ReverseCType> EnumTypes { get; } = new(StringComparer.Ordinal);
        public HashSet<string> StructNames { get; } = new(StringComparer.Ordinal);

        public ParserInstance(string text, string file)
        {
            _file = file;
            Lex(Preprocess(text));
        }

        public bool AtEnd => Peek.Kind == TokenKind.End;

        public string PeekText => Peek.Text;

        Token Peek
        {
            get
            {
                if (_peeked >= 0)
                {
                    return _tokens[_peeked];
                }

                return _index < _tokens.Count ? _tokens[_index] : new Token(TokenKind.End, "<end>", LastLine);
            }
        }

        int LastLine => _tokens.Count > 0 ? _tokens[^1].Line : 1;

        public Token Next()
        {
            Token token = Peek;
            if (_index < _tokens.Count)
            {
                _index++;
            }

            _peeked = -1;
            return token;
        }

        Token Lookahead(int offset)
        {
            if (_peeked < 0)
            {
                _peeked = _index;
            }

            int at = _peeked + offset;
            return at < _tokens.Count ? _tokens[at] : new Token(TokenKind.End, "<end>", LastLine);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public void Fail(string message)
        {
            throw new ReverseCException("parse", _file, Peek.Line, message);
        }

        void Expect(string text)
        {
            if (PeekText != text)
            {
                Fail($"expected '{text}', found '{PeekText}'");
            }

            Next();
        }

        bool Accept(string text)
        {
            if (PeekText != text)
            {
                return false;
            }

            Next();
            return true;
        }

        public bool IsKeyword(string text) => Peek.Kind == TokenKind.Ident && Peek.Text == text;

        /// <summary><c>struct Name { … }</c> (a definition) against <c>struct Name variable @ …</c> (a placed declaration).</summary>
        public bool IsStructDefinition() =>
            IsKeyword("struct") && Lookahead(1).Kind == TokenKind.Ident && Lookahead(2).Text == "{";

        public bool IsEnumDefinition() =>
            IsKeyword("enum") && Lookahead(1).Kind == TokenKind.Ident && Lookahead(2).Text == ":";

        /// <summary>Pre-scan the declarations text for the struct and enum names (a pointer may name a later struct).</summary>
        public void ScanTypeNames()
        {
            for (int i = 0; i + 2 < _tokens.Count; i++)
            {
                if (_tokens[i].Kind != TokenKind.Ident)
                {
                    continue;
                }

                if (_tokens[i].Text == "struct" && _tokens[i + 1].Kind == TokenKind.Ident && _tokens[i + 2].Text == "{")
                {
                    StructNames.Add(_tokens[i + 1].Text);
                }
                else if (_tokens[i].Text == "enum" && _tokens[i + 1].Kind == TokenKind.Ident && _tokens[i + 2].Text == ":" &&
                         i + 3 < _tokens.Count && _tokens[i + 3].Kind == TokenKind.Ident &&
                         ReverseCType.TryParseName(_tokens[i + 3].Text, out ReverseCType underlying))
                {
                    EnumTypes[_tokens[i + 1].Text] = ReverseCType.EnumOf(_tokens[i + 1].Text, underlying);
                }
            }
        }

        string ExpectIdent(string what)
        {
            if (Peek.Kind != TokenKind.Ident)
            {
                Fail($"expected {what}, found '{PeekText}'");
            }

            return Next().Text;
        }

        // ---- lexer ---------------------------------------------------------------------------

        static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        void Lex(string text)
        {
            int line = 1;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\n')
                {
                    line++;
                    i++;
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n')
                    {
                        i++;
                    }

                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                    {
                        if (text[i] == '\n')
                        {
                            line++;
                        }

                        i++;
                    }

                    if (i + 1 >= text.Length)
                    {
                        throw new ReverseCException("parse", _file, line, "unterminated block comment");
                    }

                    i += 2;
                    continue;
                }

                if (char.IsDigit(c) || (c == '$' && i + 1 < text.Length && Uri.IsHexDigit(text[i + 1])))
                {
                    int start = i;
                    if (c == '$')
                    {
                        i++;
                        while (i < text.Length && Uri.IsHexDigit(text[i]))
                        {
                            i++;
                        }

                        // A trailing lowercase b is a typed-literal width suffix ($80b = 0x80 width b);
                        // w/l are not hex digits and are appended when they follow the digits.
                        if (i < text.Length && text[i] is 'w' or 'l' && (i + 1 >= text.Length || !IsIdentChar(text[i + 1])))
                        {
                            i++;
                        }

                        _tokens.Add(new Token(TokenKind.Number, text[start..i], line));
                        continue;
                    }

                    if (c == '0' && i + 1 < text.Length && (text[i + 1] == 'x' || text[i + 1] == 'X'))
                    {
                        i += 2;
                        int digits = i;
                        while (i < text.Length && Uri.IsHexDigit(text[i]))
                        {
                            i++;
                        }

                        if (i == digits)
                        {
                            throw new ReverseCException("parse", _file, line, "hexadecimal literal without digits");
                        }

                        if (i < text.Length && text[i] is 'w' or 'l' && (i + 1 >= text.Length || !IsIdentChar(text[i + 1])))
                        {
                            i++;
                        }

                        _tokens.Add(new Token(TokenKind.Number, text[start..i], line));
                        continue;
                    }

                    while (i < text.Length && char.IsDigit(text[i]))
                    {
                        i++;
                    }

                    if (i < text.Length && text[i] is 'b' or 'w' or 'l' && (i + 1 >= text.Length || !IsIdentChar(text[i + 1])))
                    {
                        i++;
                    }

                    _tokens.Add(new Token(TokenKind.Number, text[start..i], line));
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < text.Length && IsIdentChar(text[i]))
                    {
                        i++;
                    }

                    _tokens.Add(new Token(TokenKind.Ident, text[start..i], line));
                    continue;
                }

                string? multi = null;
                foreach (string candidate in MultiPunct)
                {
                    if (i + candidate.Length <= text.Length &&
                        string.CompareOrdinal(text, i, candidate, 0, candidate.Length) == 0)
                    {
                        multi = candidate;
                        break;
                    }
                }

                if (multi is not null)
                {
                    _tokens.Add(new Token(TokenKind.Punct, multi, line));
                    i += multi.Length;
                    continue;
                }

                if ("{}()[];:,=+-*/%&|^~@<>!.".IndexOf(c) >= 0)
                {
                    _tokens.Add(new Token(TokenKind.Punct, c.ToString(), line));
                    i++;
                    continue;
                }

                throw new ReverseCException("parse", _file, line, $"unexpected character '{c}'");
            }

            _tokens.Add(new Token(TokenKind.End, "<end>", line));
        }

        // ---- numbers and constant expressions -------------------------------------------------

        /// <summary>Split a typed-literal suffix (lowercase <c>b</c>/<c>w</c>/<c>l</c>) from a number token.</summary>
        static bool TrySplitSuffix(string text, out string digits, out int width)
        {
            digits = text;
            width = 0;
            if (text.Length < 2)
            {
                return false;
            }

            char last = text[^1];
            if (last is not ('b' or 'w' or 'l'))
            {
                return false;
            }

            int suffix = last == 'b' ? 1 : last == 'w' ? 2 : 4;
            string prefix = text[..^1];
            if (prefix.StartsWith('$'))
            {
                if (prefix.Length >= 2 && prefix[1..].All(Uri.IsHexDigit))
                {
                    digits = prefix;
                    width = suffix;
                    return true;
                }

                return false;
            }

            if (prefix.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (prefix.Length >= 3 && prefix[2..].All(Uri.IsHexDigit))
                {
                    digits = prefix;
                    width = suffix;
                    return true;
                }

                return false;
            }

            if (prefix.All(char.IsDigit))
            {
                digits = prefix;
                width = suffix;
                return true;
            }

            return false;
        }

        RNumber ParseNumberToken(Token token)
        {
            string text = token.Text;
            string digits = text;
            int width = 0;
            if (TrySplitSuffix(text, out string stripped, out int suffixWidth))
            {
                digits = stripped;
                width = suffixWidth;
            }

            long value;
            try
            {
                if (digits.StartsWith('$'))
                {
                    value = unchecked((long)Convert.ToUInt64(digits[1..], 16));
                }
                else if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    value = unchecked((long)Convert.ToUInt64(digits[2..], 16));
                }
                else
                {
                    value = long.Parse(digits, CultureInfo.InvariantCulture);
                }
            }
            catch (Exception exception) when (exception is FormatException or OverflowException)
            {
                throw new ReverseCException("parse", _file, token.Line, $"bad number '{text}'");
            }

            if (width > 0)
            {
                ulong max = width == 1 ? 0xFFUL : width == 2 ? 0xFFFFUL : 0xFFFFFFFFUL;
                if (value < 0 || unchecked((ulong)value) > max)
                {
                    throw new ReverseCException("parse", _file, token.Line, $"{text} does not fit {width * 8} bits");
                }
            }

            return new RNumber(value, width);
        }

        long ParseConstExpression()
        {
            try
            {
                RExpr expr = ParseExpression();
                return EvaluateConstant(expr, Consts);
            }
            catch (ReverseCException exception) when (exception.Line == 0)
            {
                throw new ReverseCException(exception.Kind, _file, Peek.Line, exception.Message);
            }
        }

        // ---- top-level declarations -----------------------------------------------------------

        public RStruct ParseStruct()
        {
            int line = Peek.Line;
            Next();
            string name = ExpectIdent("a struct name");
            StructNames.Add(name);
            Expect("{");
            var fields = new List<RField>();
            while (!Accept("}"))
            {
                ReverseCType type = ParseType();
                string fieldName = ExpectIdent("a field name");
                int array = 0;
                if (Accept("["))
                {
                    array = (int)ParseConstExpression();
                    Expect("]");
                }

                Expect(";");
                fields.Add(new RField(fieldName, type, array));
            }

            Expect(";");
            if (fields.Count == 0)
            {
                throw new ReverseCException("parse", _file, line, $"struct '{name}' has no fields");
            }

            return new RStruct(name, fields.ToImmutableArray());
        }

        public REnum ParseEnum()
        {
            int line = Peek.Line;
            Next();
            string name = ExpectIdent("an enum name");
            Expect(":");
            ReverseCType underlying = ParseType();
            if (underlying.Kind is not (ReverseCTypeKind.U8 or ReverseCTypeKind.U16 or ReverseCTypeKind.U32
                or ReverseCTypeKind.S8 or ReverseCTypeKind.S16 or ReverseCTypeKind.S32))
            {
                Fail($"an enum's underlying type is one of u8 u16 u32 s8 s16 s32, found '{underlying.Render()}'");
            }

            Expect("{");
            var members = new List<REnumMember>();
            long next = 0;
            bool any = false;
            while (!Accept("}"))
            {
                string memberName = ExpectIdent("an enumerator name");
                long value = next;
                if (Accept("="))
                {
                    value = ParseConstExpression();
                }

                int bits = underlying.Size * 8;
                long min = underlying.Signed ? -(1L << (bits - 1)) : 0;
                long max = underlying.Signed ? (1L << (bits - 1)) - 1 : (1L << bits) - 1;
                if (value < min || value > max)
                {
                    throw new ReverseCException("parse", _file, line,
                        $"enumerator '{memberName}' = {value} does not fit {underlying.Render()}");
                }

                members.Add(new REnumMember(memberName, value));
                Consts[memberName] = value;
                any = true;
                next = value + 1;
                if (Accept(","))
                {
                    continue;
                }

                Expect("}");
                break;
            }

            if (!any)
            {
                throw new ReverseCException("parse", _file, line, $"enum '{name}' has no enumerators");
            }

            Expect(";");
            return new REnum(name, underlying, members.ToImmutableArray());
        }

        public RGlobalLabel ParseGlobalLabel()
        {
            int line = Peek.Line;
            Next();
            string name = ExpectIdent("a label name");
            Expect("@");
            uint address = unchecked((uint)ParseConstExpression());
            Expect(";");
            return new RGlobalLabel(name, address, line);
        }

        public RConst ParseConst()
        {
            Next();
            ReverseCType type = ParseType();
            string name = ExpectIdent("a constant name");
            Expect("=");
            RExpr expr = ParseExpression();
            Expect(";");
            long value = EvaluateConstant(expr, Consts);
            return new RConst(name, type, value);
        }

        (int Count, long Until, int UntilWidth) ParseArraySuffix()
        {
            int count = 0;
            long until = 0;
            int untilWidth = 0;
            if (Accept("["))
            {
                if (IsKeyword("until"))
                {
                    Next();
                    RExpr bound = ParseExpression();
                    int width = LiteralWidth(bound);
                    if (width == 0)
                    {
                        Fail("an [until S] bound is a typed literal (0xFFb, 0x00FFw, 0xFFFFw, 0xFFFFFFFFl)");
                    }

                    until = EvaluateConstant(bound, Consts);
                    untilWidth = width;
                }
                else
                {
                    count = (int)ParseConstExpression();
                }

                Expect("]");
            }

            return (count, until, untilWidth);
        }

        static int LiteralWidth(RExpr expr) => expr switch
        {
            RNumber number => number.Width,
            RUnary { Op: '-' or '+' } unary => LiteralWidth(unary.Operand),
            RIdent ident => 0,
            RCast cast => cast.Type.Size,
            _ => 0
        };

        public ImmutableArray<RDataDecl> ParseDataDecls()
        {
            int line = Peek.Line;
            if (IsKeyword("extern"))
            {
                Fail("old spelling 'extern' (#669): the v2 notation replaces an overlay with a piece that owns its extent");
            }

            bool external = false;
            ReverseCType type = ParseType();
            string first = ExpectIdent("a declaration name");
            (int arrayLength, long untilValue, int untilWidth) = ParseArraySuffix();

            RPlacement? place = null;
            uint? address = null;
            RInit? init = null;

            if (PeekText == ",")
            {
                // A comma list is only legal for the machine objects (declared, never placed).
                var list = new List<RDataDecl> { MachineDecl(first, type, arrayLength, external, line) };
                while (Accept(","))
                {
                    string next = ExpectIdent("a declaration name");
                    (int nextArray, _, _) = ParseArraySuffix();
                    list.Add(MachineDecl(next, type, nextArray, external, line));
                }

                Expect(";");
                return list.ToImmutableArray();
            }

            if (Accept("@"))
            {
                place = ParsePlacement();
                if (place.Kind == RPlacementKind.Absolute)
                {
                    address = place.Address;
                }
                else
                {
                    Fail($"a top-level declaration's placement is an absolute address, found '{PlacementText(place)}'");
                }
            }

            if (Accept("="))
            {
                init = ParseInit();
            }

            Expect(";");
            if (place is null && init is null && !external)
            {
                return ImmutableArray.Create(MachineDecl(first, type, arrayLength, external, line));
            }

            return ImmutableArray.Create(new RDataDecl(first, type, arrayLength, address, init, external, line,
                place, untilValue, untilWidth));
        }

        static string PlacementText(RPlacement place) => place.Kind switch
        {
            RPlacementKind.DataRegister => "d" + place.Register.ToString(CultureInfo.InvariantCulture),
            RPlacementKind.AddressRegister => place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture),
            RPlacementKind.StackSlot => (place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture)) +
                                        (place.Offset >= 0 ? " + " : " - ") + Math.Abs(place.Offset).ToString(CultureInfo.InvariantCulture),
            RPlacementKind.Flag => "sr." + (place.Flag ?? "flag"),
            _ => "0x" + place.Address.ToString("X8", CultureInfo.InvariantCulture)
        };

        RDataDecl MachineDecl(string name, ReverseCType type, int array, bool external, int line)
        {
            if (array != 0)
            {
                throw new ReverseCException("parse", _file, line, $"machine object '{name}' cannot be an array");
            }

            if (external || !MachineObjects.TryParseRegister(name, out _, out _, out _, out ReverseCType expected))
            {
                throw new ReverseCException("parse", _file, line,
                    $"declaration '{name}' is neither a machine object nor placed with '@ address'");
            }

            if (expected != type)
            {
                throw new ReverseCException("parse", _file, line,
                    $"machine object '{name}' is '{expected.Render()}', declared '{type.Render()}'");
            }

            return new RDataDecl(name, type, 0, null, null, false, line) { IsMachineObject = true };
        }

        /// <summary>Parse the location after <c>@</c>: an absolute address, a register, a stack slot or a flag <c>sr.&lt;bit&gt;</c>.</summary>
        RPlacement ParsePlacement()
        {
            int line = Peek.Line;
            if (Peek.Kind == TokenKind.Ident)
            {
                string name = Peek.Text;
                if (name == "sr")
                {
                    if (Lookahead(1).Text != ".")
                    {
                        Fail("a flag placement is '@ sr.<bit>' (sr.c, sr.v, sr.z, sr.n, sr.x)");
                    }

                    Next();
                    Next();
                    string flag = ExpectIdent("a flag name (c, v, z, n, x)");
                    return new RPlacement(RPlacementKind.Flag, Flag: flag);
                }

                if (MachineObjects.TryParseRegisterOrBare(name, out OperandKind kind, out int register, out int sizeCode, out _))
                {
                    if (kind == OperandKind.DataRegister)
                    {
                        Next();
                        if (PeekText is "+" or "-")
                        {
                            Fail("a data register placement has no offset");
                        }

                        int aliasSize = sizeCode < 0 ? -1 : sizeCode == 0 ? 1 : sizeCode == 1 ? 2 : 4;
                        return new RPlacement(RPlacementKind.DataRegister, Register: register, RegisterAliasSize: aliasSize);
                    }

                    if (kind == OperandKind.AddressRegister)
                    {
                        Next();
                        int offset;
                        if (Accept("+"))
                        {
                            offset = (int)ParseConstExpression();
                        }
                        else if (Accept("-"))
                        {
                            offset = -(int)ParseConstExpression();
                        }
                        else
                        {
                            return new RPlacement(RPlacementKind.AddressRegister, Register: register);
                        }

                        if (offset is < short.MinValue or > short.MaxValue)
                        {
                            throw new ReverseCException("parse", _file, line,
                                $"the stack slot offset {offset} is outside -32768..32767");
                        }

                        return new RPlacement(RPlacementKind.StackSlot, Register: register, Offset: offset);
                    }

                    Fail($"'{name}' is not a valid placement");
                }

                if (MachineObjects.IsFlag(name))
                {
                    Fail($"'{name}' is a bare flag letter; a flag placement is written '@ sr.{name}'");
                }

                if (!Consts.ContainsKey(name))
                {
                    Fail($"'{name}' is not a placement: expected an address, a register, a stack slot or a flag '@ sr.<bit>'");
                }
            }

            long value = ParseConstExpression();
            return new RPlacement(RPlacementKind.Absolute, Address: unchecked((uint)value));
        }

        RInit ParseInit()
        {
            if (Accept("{"))
            {
                var items = new List<RInit>();
                if (!Accept("}"))
                {
                    while (true)
                    {
                        items.Add(ParseInit());
                        if (Accept(","))
                        {
                            if (Accept("}"))
                            {
                                break;
                            }

                            continue;
                        }

                        Expect("}");
                        break;
                    }
                }

                return new RInitList(items.ToImmutableArray());
            }

            return new RInitExpr(ParseExpression());
        }

        ReverseCType ParseType()
        {
            if (IsKeyword("struct"))
            {
                Next();
                string structName = ExpectIdent("a struct name");
                return ParsePointerSuffix(ReverseCType.StructOf(structName));
            }

            if (IsKeyword("enum"))
            {
                Next();
                string enumName = ExpectIdent("an enum name");
                if (!EnumTypes.TryGetValue(enumName, out ReverseCType? enumType))
                {
                    Fail($"unknown enum '{enumName}'");
                }

                return ParsePointerSuffix(enumType!);
            }

            if (Peek.Kind == TokenKind.Ident)
            {
                string name = Peek.Text;
                if (ReverseCType.TryParseName(name, out ReverseCType? parsed))
                {
                    Next();
                    return ParsePointerSuffix(parsed);
                }

                if (EnumTypes.TryGetValue(name, out ReverseCType? enumType))
                {
                    Next();
                    return ParsePointerSuffix(enumType);
                }

                if (StructNames.Contains(name))
                {
                    Next();
                    return ParsePointerSuffix(ReverseCType.StructOf(name));
                }
            }

            Fail($"expected a type name, found '{PeekText}'");
            return null!;
        }

        ReverseCType ParsePointerSuffix(ReverseCType type)
        {
            while (Accept("*"))
            {
                type = ReverseCType.Pointer(type);
            }

            return type;
        }

        // ---- functions and statements ---------------------------------------------------------

        public RFunction ParseFunction()
        {
            int line = Peek.Line;
            ReverseCType resultType = ParseType();
            string name = ExpectIdent("a function name");
            Expect("(");
            var parameters = new List<RParam>();
            bool tbd = false;
            if (!Accept(")"))
            {
                if (IsKeyword("void") && Lookahead(1).Text == ")")
                {
                    Fail("the (void) parameter list is the old notation (#669); write () after the function name");
                }
                else
                {
                    while (true)
                    {
                        if (IsKeyword("TBD"))
                        {
                            Next();
                            tbd = true;
                            if (Accept(","))
                            {
                                continue;
                            }

                            Expect(")");
                            break;
                        }

                        int paramLine = Peek.Line;
                        string mode = "in";
                        if (Peek.Kind == TokenKind.Ident && Peek.Text is "in" or "out" or "inout")
                        {
                            // 'in' is the default mode; only treat the word as a mode when a type follows it.
                            string candidate = Peek.Text;
                            Token after = Lookahead(1);
                            if (after.Kind == TokenKind.Ident && !(after.Text is ")" or ","))
                            {
                                mode = candidate;
                                Next();
                            }
                        }

                        ReverseCType paramType = ParseType();
                        string paramName = ExpectIdent("a parameter name");
                        Expect("@");
                        RPlacement paramPlace = ParsePlacement();
                        parameters.Add(new RParam(mode, paramName, paramType, paramPlace, paramLine));
                        if (Accept(","))
                        {
                            continue;
                        }

                        Expect(")");
                        break;
                    }
                }
            }

            var uses = new List<string>();
            if (IsKeyword("uses"))
            {
                Next();
                Expect("(");
                if (!Accept(")"))
                {
                    while (true)
                    {
                        uses.Add(ExpectIdent("a uses name"));
                        if (Accept(","))
                        {
                            continue;
                        }

                        Expect(")");
                        break;
                    }
                }
            }

            Expect("@");
            uint address = unchecked((uint)ParseConstExpression());
            Expect("{");
            var body = new List<RStmt>();
            while (!Accept("}"))
            {
                if (AtEnd)
                {
                    Fail($"function '{name}' is not closed");
                }

                body.Add(ParseStatement());
            }

            return new RFunction(name, address, body.ToImmutableArray(), line, resultType,
                parameters.ToImmutableArray(), uses.ToImmutableArray(), tbd);
        }

        bool IsTypeStart(int offset)
        {
            Token token = Lookahead(offset);
            if (token.Kind != TokenKind.Ident)
            {
                return false;
            }

            if (token.Text is "struct" or "enum")
            {
                return Lookahead(offset + 1).Kind == TokenKind.Ident && Lookahead(offset + 2).Text != "{";
            }

            return ReverseCType.TryParseName(token.Text, out _) || EnumTypes.ContainsKey(token.Text) ||
                   StructNames.Contains(token.Text);
        }

        bool LooksLikeDeclaration() => IsTypeStart(0);

        RLocalDecl ParseLocalDeclaration(int line)
        {
            ReverseCType type = ParseType();
            string name = ExpectIdent("a declaration name");
            (int count, long untilValue, int untilWidth) = ParseArraySuffix();
            if (!Accept("@"))
            {
                Fail($"local declaration '{name}' needs a placement (@ address, @ dN, @ aN or @ aN ± k)");
            }

            RPlacement place = ParsePlacement();
            if (PeekText == "=")
            {
                Fail($"local declaration '{name}' cannot have an initializer");
            }

            Expect(";");
            var declaration = new RDataDecl(name, type, count, null, null, false, line, place, untilValue, untilWidth);
            return new RLocalDecl(declaration) { Line = line };
        }

        public RStmt ParseStatement()
        {
            int line = Peek.Line;
            if (PeekText == ";")
            {
                Next();
                return new RBlock(ImmutableArray<RStmt>.Empty) { Line = line };
            }

            if (PeekText == "{")
            {
                return ParseBlock().withLine(line);
            }

            if (Peek.Kind == TokenKind.Ident && PeekText != "if" && PeekText != "while" && PeekText != "do" &&
                PeekText != "for" && PeekText != "goto" && LooksLikeDeclaration())
            {
                return ParseLocalDeclaration(line);
            }

            if (Peek.Kind == TokenKind.Ident && PeekText != "if" && PeekText != "while" && PeekText != "do" &&
                PeekText != "for" && PeekText != "goto" && Lookahead(1).Text == ":")
            {
                string label = Next().Text;
                Next();
                return new RLabel(label) { Line = line };
            }

            if (IsKeyword("if"))
            {
                Next();
                Expect("(");
                RExpr condition = ParseExpression();
                Expect(")");
                RStmt then = ParseStatement();
                RStmt? otherwise = null;
                if (IsKeyword("else"))
                {
                    Next();
                    otherwise = ParseStatement();
                }

                return new RIf(condition, then, otherwise) { Line = line };
            }

            if (IsKeyword("while"))
            {
                Next();
                Expect("(");
                RExpr condition = ParseExpression();
                Expect(")");
                return new RWhile(condition, AsBlock(ParseStatement(), line)) { Line = line };
            }

            if (IsKeyword("do"))
            {
                Next();
                RBlock body = AsBlock(ParseStatement(), line);
                if (!IsKeyword("while"))
                {
                    Fail("expected 'while' after the do block");
                }

                Next();
                Expect("(");
                RExpr condition = ParseExpression();
                Expect(")");
                Expect(";");
                return new RDoWhile(body, condition) { Line = line };
            }

            if (IsKeyword("for"))
            {
                Next();
                Expect("(");
                RStmt? init = PeekText == ";" ? null : ParseSimpleStatement(expectSemicolon: false);
                Expect(";");
                RExpr condition = ParseExpression();
                Expect(";");
                RStmt? step = PeekText == ")" ? null : ParseSimpleStatement(expectSemicolon: false);
                Expect(")");
                return new RFor(init, condition, step, AsBlock(ParseStatement(), line)) { Line = line };
            }

            if (IsKeyword("goto"))
            {
                Next();
                bool shortForm = false;
                if (Accept("."))
                {
                    string form = ExpectIdent("a branch form");
                    if (form != "s")
                    {
                        Fail($"a branch form is .s, found '.{form}'");
                    }

                    shortForm = true;
                }

                string target = ExpectIdent("a label name");
                Expect(";");
                return new RGoto(target, shortForm) { Line = line };
            }

            return ParseSimpleStatement().withLine(line);
        }

        static RBlock AsBlock(RStmt statement, int line)
        {
            if (statement is RBlock block)
            {
                return block;
            }

            return new RBlock(ImmutableArray.Create(statement)) { Line = line };
        }

        RStmt ParseSimpleStatement(bool expectSemicolon = true)
        {
            int line = Peek.Line;
            RExpr target = ParseExpression();
            if (Accept("="))
            {
                RExpr value = ParseExpression();
                if (expectSemicolon)
                {
                    Expect(";");
                }

                return new RAssign(target, value) { Line = line };
            }

            foreach (string op in new[] { "+=", "-=", "&=", "|=", "^=", "<<=", ">>=" })
            {
                if (Accept(op))
                {
                    RExpr value = ParseExpression();
                    if (expectSemicolon)
                    {
                        Expect(";");
                    }

                    return new ROpAssign(op, target, value) { Line = line };
                }
            }

            if (expectSemicolon)
            {
                Expect(";");
            }

            switch (target)
            {
                case RCall call:
                    return new RCallStmt(call.Name, call.Args) { Line = line };
                case RPostOp post:
                    return new RIncDec(post.Target, post.Delta) { Line = line };
                case RPreDec pre:
                    return new RIncDec(pre.Target, -1) { Line = line };
                default:
                    throw new ReverseCException("parse", _file, line, "statement is neither an assignment nor a call");
            }
        }

        RBlock ParseBlock()
        {
            int line = Peek.Line;
            Expect("{");
            var list = new List<RStmt>();
            while (!Accept("}"))
            {
                if (AtEnd)
                {
                    Fail("block is not closed");
                }

                var statement = ParseStatement();
                if (statement is RLocalDecl)
                {
                    Fail("a declaration cannot sit inside a block (scope is the function)");
                }

                list.Add(statement);
            }

            return new RBlock(list.ToImmutableArray()) { Line = line };
        }

        // ---- expressions ----------------------------------------------------------------------

        public RExpr ParseExpression() => ParseRelational();

        RExpr ParseRelational()
        {
            RExpr left = ParseBitOr();
            while (PeekText is "==" or "!=" or "<" or "<=" or ">" or ">=")
            {
                string op = Next().Text;
                left = new RRelation(op, left, ParseBitOr());
            }

            return left;
        }

        RExpr ParseBitOr()
        {
            RExpr left = ParseBitXor();
            while (PeekText == "|")
            {
                Next();
                left = new RBinary('|', left, ParseBitXor());
            }

            return left;
        }

        RExpr ParseBitXor()
        {
            RExpr left = ParseBitAnd();
            while (PeekText == "^")
            {
                Next();
                left = new RBinary('^', left, ParseBitAnd());
            }

            return left;
        }

        RExpr ParseBitAnd()
        {
            RExpr left = ParseShift();
            while (PeekText == "&")
            {
                Next();
                left = new RBinary('&', left, ParseShift());
            }

            return left;
        }

        RExpr ParseShift()
        {
            RExpr left = ParseAdditive();
            while (PeekText is "<<" or ">>")
            {
                string op = Next().Text;
                left = new RBinary(op == "<<" ? 'L' : 'R', left, ParseAdditive());
            }

            return left;
        }

        RExpr ParseAdditive()
        {
            RExpr left = ParseMultiplicative();
            while (PeekText is "+" or "-")
            {
                char op = Next().Text[0];
                left = new RBinary(op, left, ParseMultiplicative());
            }

            return left;
        }

        RExpr ParseMultiplicative()
        {
            RExpr left = ParseUnary();
            while (PeekText is "*" or "/" or "%")
            {
                char op = Next().Text[0];
                left = new RBinary(op, left, ParseUnary());
            }

            return left;
        }

        RExpr ParseUnary()
        {
            int line = Peek.Line;
            if (PeekText is "-" or "+" or "~" or "!")
            {
                char op = Next().Text[0];
                return new RUnary(op, ParseUnary());
            }

            if (PeekText == "++")
            {
                Next();
                return new RPostOp(ParseUnary(), 1);
            }

            if (PeekText == "--")
            {
                Next();
                return new RPreDec(ParseUnary());
            }

            if (PeekText == "*")
            {
                Next();
                ReverseCType type = ParseCastPointerType();
                return new RDeref(type, ParseUnary());
            }

            return ParsePostfix();
        }

        ReverseCType ParseCastPointerType()
        {
            Expect("(");
            ReverseCType type = ParseType();
            if (type.Kind != ReverseCTypeKind.Pointer)
            {
                Fail($"a dereference names a pointer type, found '{type.Render()}'");
            }

            Expect(")");
            return type;
        }

        bool LooksLikeCast()
        {
            if (PeekText != "(")
            {
                return false;
            }

            int offset = 1;
            Token token = Lookahead(offset);
            if (token.Kind != TokenKind.Ident)
            {
                return false;
            }

            if (token.Text is "struct" or "enum")
            {
                offset++;
                if (Lookahead(offset).Kind != TokenKind.Ident)
                {
                    return false;
                }

                offset++;
            }
            else if (ReverseCType.TryParseName(token.Text, out _) || EnumTypes.ContainsKey(token.Text) ||
                     StructNames.Contains(token.Text))
            {
                offset++;
            }
            else
            {
                return false;
            }

            while (Lookahead(offset).Text == "*")
            {
                offset++;
            }

            return Lookahead(offset).Text == ")";
        }

        RExpr ParsePostfix()
        {
            RExpr expr = ParsePrimary();
            while (true)
            {
                if (Accept("["))
                {
                    RExpr index = ParseExpression();
                    Expect("]");
                    expr = new RIndex(expr, index);
                    continue;
                }

                if (Accept("->"))
                {
                    string field = ExpectIdent("a field name");
                    expr = new RArrow(expr, field);
                    continue;
                }

                if (Accept("."))
                {
                    string field = ExpectIdent("a field or condition name");
                    expr = new RMember(expr, field);
                    continue;
                }

                if (PeekText is "++" or "--")
                {
                    int delta = Next().Text == "++" ? 1 : -1;
                    expr = new RPostOp(expr, delta);
                    continue;
                }

                break;
            }

            return expr;
        }

        RExpr ParsePrimary()
        {
            int line = Peek.Line;
            if (PeekText == "(" && LooksLikeCast())
            {
                Next();
                ReverseCType type = ParseType();
                Expect(")");
                return new RCast(type, ParseUnary());
            }

            if (PeekText == "(")
            {
                Next();
                RExpr inner = ParseExpression();
                Expect(")");
                return inner;
            }

            if (Peek.Kind == TokenKind.Number)
            {
                return ParseNumberToken(Next());
            }

            if (Peek.Kind == TokenKind.Ident)
            {
                string name = Next().Text;
                if (Accept("("))
                {
                    var args = new List<RExpr>();
                    if (!Accept(")"))
                    {
                        while (true)
                        {
                            args.Add(ParseExpression());
                            if (Accept(","))
                            {
                                continue;
                            }

                            Expect(")");
                            break;
                        }
                    }

                    return new RCall(name, args.ToImmutableArray());
                }

                return new RIdent(name);
            }

            throw new ReverseCException("parse", _file, line, $"unexpected token '{PeekText}' in an expression");
        }
    }
}

static class StatementExtensions
{
    public static RStmt withLine(this RStmt statement, int line) => statement switch
    {
        RAssign assign => assign with { Line = line },
        ROpAssign op => op with { Line = line },
        RIncDec inc => inc with { Line = line },
        RCallStmt call => call with { Line = line },
        RLabel label => label with { Line = line },
        RGoto got => got with { Line = line },
        RIf ifs => ifs with { Line = line },
        RWhile whiles => whiles with { Line = line },
        RDoWhile doWhile => doWhile with { Line = line },
        RFor fors => fors with { Line = line },
        RBlock block => block with { Line = line },
        RLocalDecl local => local with { Line = line },
        _ => statement
    };
}
