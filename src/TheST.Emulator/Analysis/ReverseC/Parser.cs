using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The notation's own small parser (no package): fixed-width types, pointers, packed structs,
/// <c>const</c>/<c>#define</c>, the machine objects, top-level placement <c>@ address</c>, labels at
/// addresses and the statement language (tier-1 operators, tier-2 intrinsic calls, tier-3 sugars).
/// Every error is a named <see cref="ReverseCException"/> carrying the file and line.
/// </summary>
public static class Parser
{
    public const string DeclarationsFile = "declarations.c";
    public const string StatementsFile = "statements.c";

    public static RTranslationUnit ParseProject(string declarations, string statements)
    {
        var decl = new ParserInstance(declarations, DeclarationsFile);
        ParserInstance unit = decl;
        var structs = new List<RStruct>();
        var consts = new List<RConst>();
        var data = new List<RDataDecl>();

        while (!unit.AtEnd)
        {
            if (unit.IsStructDefinition())
            {
                structs.Add(unit.ParseStruct());
            }
            else if (unit.IsKeyword("const"))
            {
                RConst constant = unit.ParseConst();
                consts.Add(constant);
                unit.Consts[constant.Name] = constant.Value;
            }
            else
            {
                data.AddRange(unit.ParseDataDecls());
            }
        }

        var functions = new List<RFunction>();
        var stmt = new ParserInstance(statements, StatementsFile);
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
            Consts = consts.ToImmutableArray(),
            Data = data.ToImmutableArray(),
            Functions = functions.ToImmutableArray()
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

            default:
                throw new ReverseCException("parse", DeclarationsFile, 0, "expected a constant expression");
        }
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
        static readonly string[] MultiPunct = ["<<=", ">>=", "+=", "-=", "&=", "|=", "^=", "<<", ">>", "++", "--", "==", "!="];

        readonly string _file;
        readonly List<Token> _tokens = [];
        int _index;
        int _peeked = -1;

        public Dictionary<string, long> Consts { get; } = new();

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

        string ExpectIdent(string what)
        {
            if (Peek.Kind != TokenKind.Ident)
            {
                Fail($"expected {what}, found '{PeekText}'");
            }

            return Next().Text;
        }

        // ---- lexer ---------------------------------------------------------------------------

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

                        _tokens.Add(new Token(TokenKind.Number, "$" + text[start..i], line));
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

                        _tokens.Add(new Token(TokenKind.Number, text[start..i], line));
                        continue;
                    }

                    while (i < text.Length && char.IsDigit(text[i]))
                    {
                        i++;
                    }

                    _tokens.Add(new Token(TokenKind.Number, text[start..i], line));
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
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

                if ("{}()[];:,=+-*/%&|^~@<>!".IndexOf(c) >= 0)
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

        long ParseNumberToken(Token token)
        {
            string text = token.Text;
            try
            {
                if (text.StartsWith('$'))
                {
                    return unchecked((long)Convert.ToUInt64(text[1..], 16));
                }

                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    return unchecked((long)Convert.ToUInt64(text[2..], 16));
                }

                return long.Parse(text, CultureInfo.InvariantCulture);
            }
            catch (Exception exception) when (exception is FormatException or OverflowException)
            {
                throw new ReverseCException("parse", _file, token.Line, $"bad number '{text}'");
            }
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

        public ImmutableArray<RDataDecl> ParseDataDecls()
        {
            int line = Peek.Line;
            bool external = Accept("extern");
            ReverseCType type = ParseType();
            string first = ExpectIdent("a declaration name");
            int arrayLength = 0;
            if (Accept("["))
            {
                arrayLength = (int)ParseConstExpression();
                Expect("]");
            }

            uint? address = null;
            RInit? init = null;

            if (PeekText == ",")
            {
                // A comma list is only legal for the machine objects (declared, never placed).
                var list = new List<RDataDecl> { MachineDecl(first, type, arrayLength, external, line) };
                while (Accept(","))
                {
                    string next = ExpectIdent("a declaration name");
                    int nextArray = 0;
                    if (Accept("["))
                    {
                        nextArray = (int)ParseConstExpression();
                        Expect("]");
                    }

                    list.Add(MachineDecl(next, type, nextArray, external, line));
                }

                Expect(";");
                return list.ToImmutableArray();
            }

            if (Accept("@"))
            {
                address = (uint)ParseConstExpression();
            }

            if (Accept("="))
            {
                init = ParseInit();
            }

            Expect(";");
            if (address is null && init is null)
            {
                return ImmutableArray.Create(MachineDecl(first, type, arrayLength, external, line));
            }

            return ImmutableArray.Create(new RDataDecl(first, type, arrayLength, address, init, external, line));
        }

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
                string name = ExpectIdent("a struct name");
                return ReverseCType.StructOf(name);
            }

            ReverseCType? type = null;
            if (Peek.Kind == TokenKind.Ident && ReverseCType.TryParseName(Peek.Text, out ReverseCType parsed))
            {
                type = parsed;
            }

            if (type is null)
            {
                Fail($"expected a type name, found '{PeekText}'");
            }

            Next();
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
            if (!IsKeyword("void"))
            {
                Fail($"expected 'void <name>(void) @ address {{ … }}', found '{PeekText}'");
            }

            Next();
            string name = ExpectIdent("a function name");
            Expect("(");
            if (!Accept("void"))
            {
                // an empty parameter list is accepted too
            }

            Expect(")");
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

            return new RFunction(name, address, body.ToImmutableArray(), line);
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
                string target = ExpectIdent("a label name");
                Expect(";");
                return new RGoto(target) { Line = line };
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

                list.Add(ParseStatement());
            }

            return new RBlock(list.ToImmutableArray()) { Line = line };
        }

        // ---- expressions ----------------------------------------------------------------------

        public RExpr ParseExpression() => ParseBitOr();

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

        RExpr ParsePostfix()
        {
            RExpr expr = ParsePrimary();
            while (PeekText is "++" or "--")
            {
                int delta = Next().Text == "++" ? 1 : -1;
                expr = new RPostOp(expr, delta);
            }

            return expr;
        }

        RExpr ParsePrimary()
        {
            int line = Peek.Line;
            if (PeekText == "(")
            {
                Next();
                RExpr inner = ParseExpression();
                Expect(")");
                return inner;
            }

            if (Peek.Kind == TokenKind.Number)
            {
                return new RNumber(ParseNumberToken(Next()));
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
        _ => statement
    };
}
