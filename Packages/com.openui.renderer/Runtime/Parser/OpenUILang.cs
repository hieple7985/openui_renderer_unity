using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenUI
{
    public enum NodeKind { Call, String, Number, Bool, Null, Array, Object, Ref, StateRef, Binary, Unary, Ternary, Member, Index }

    public sealed class Node
    {
        public NodeKind Kind;
        public string Name;                 // Call: type or @function name; Ref/StateRef/Member: identifier; Binary/Unary: operator
        public string Str;
        public double Num;
        public bool Bool;
        public List<Node> Items = new List<Node>();                       // Call args, Array items, operands
        public List<KeyValuePair<string, Node>> Fields = new List<KeyValuePair<string, Node>>(); // Object

        public Node Arg(int i) => i < Items.Count ? Items[i] : null;
    }

    /// <summary>
    /// Line-oriented OpenUI Lang parser. Parse() can be fed the full text received so far:
    /// statements that are still open (unbalanced brackets or string) are skipped until they complete.
    /// </summary>
    public static class OpenUILang
    {
        /// <param name="complete">True once the stream has ended: a last line without a newline that ends in an identifier or number is then accepted.</param>
        public static Dictionary<string, Node> Parse(string text, out string root, bool complete = false)
        {
            text = ExtractProgram(text ?? "");
            var defs = new Dictionary<string, Node>();
            root = null;
            string first = null;
            foreach (var stmt in SplitStatements(text, complete))
            {
                int eq = FindAssign(stmt);
                if (eq <= 0) continue;
                var id = stmt.Substring(0, eq).Trim();
                if (!IsIdent(id)) continue;
                var p = new Parser(stmt.Substring(eq + 1));
                Node n;
                try { n = p.ParseExpr(); p.SkipWs(); if (!p.AtEnd) continue; }
                catch (FormatException) { continue; }
                catch (IndexOutOfRangeException) { continue; }
                catch (InvalidOperationException) { continue; }
                defs[id] = n;
                if (first == null && n.Kind == NodeKind.Call && n.Name[0] != '@' && n.Name != "Query" && n.Name != "Mutation" && n.Name != "Action") first = id;
            }
            root = defs.ContainsKey("root") ? "root" : first;
            return defs;
        }

        static readonly Regex FenceLine = new Regex(@"^[ \t]*```[ \t]*([\w.+-]*)[ \t]*(.*?)[ \t]*$", RegexOptions.Compiled);
        static readonly Regex StatementStart = new Regex(@"^[ \t]*\$?[A-Za-z_]\w*\s*=(?!=)", RegexOptions.Compiled);
        static readonly Regex MarkerLine = new Regex(@"^\]\]>openui:([a-z]+)(?:\?.*)?$", RegexOptions.Compiled);
        // A content marker that starts mid-line (followed by '?', end of line or end of text) begins a new line there.
        static readonly Regex MidLineContent = new Regex(@"([^\n])(?=\]\]>openui:content(?:\?|$))", RegexOptions.Compiled);

        /// <summary>
        /// Finds the program in a message, the way the reference parser does: the last `]]>openui:content` section of a stored
        /// message, else the code inside Markdown fences, else the text as written. Lets a host pass a whole message.
        /// While a message streams, a section is used once its marker line has arrived.
        /// </summary>
        public static string ExtractProgram(string text)
        {
            text = MidLineContent.Replace(text.Replace("\r\n", "\n").Replace("\r", "\n"), "$1\n");
            var lines = text.Split('\n');

            var kinds = new List<string>(); var at = new List<int>();
            for (int i = 0; i < lines.Length; i++)
            {
                var m = MarkerLine.Match(lines[i]);
                if (m.Success) { kinds.Add(m.Groups[1].Value); at.Add(i); }
            }
            if (kinds.Count > 0)
            {
                int win = kinds.LastIndexOf("content");
                if (win < 0) return text; // only context/end so far: keep what is there until a content section arrives
                int from = at[win] + 1, to = lines.Length;
                for (int k = win + 1; k < kinds.Count; k++) { to = at[k]; break; } // the next marker of any kind ends the section
                return string.Join("\n", lines.Skip(from).Take(to - from));
            }

            var blocks = new List<string>(); var outside = new List<string>();
            List<string> body = null; bool script = false;
            foreach (var raw in lines)
            {
                var f = FenceLine.Match(raw);
                if (f.Success)
                {
                    if (body != null) { if (!script) blocks.Add(string.Join("\n", body)); body = null; script = false; continue; }
                    string tag = f.Groups[1].Value, code = f.Groups[2].Value;
                    script = tag.Equals("openui-js", StringComparison.OrdinalIgnoreCase);
                    body = code.Length == 0 ? new List<string>() : new List<string> { tag + " " + code };
                    continue;
                }
                if (body != null) body.Add(raw); else outside.Add(raw);
            }
            if (body != null && !script) blocks.Add(string.Join("\n", body)); // an unterminated fence runs to the end of the text
            if (blocks.Count == 0) return text;
            var joined = blocks.Where(b => b.Trim().Length > 0).ToList();
            if (joined.Any(b => StatementStart.IsMatch(b.TrimStart()))) return string.Join("\n", joined);
            return outside.Any(l => StatementStart.IsMatch(l)) ? string.Join("\n", outside) : string.Join("\n", joined);
        }

        // The first '=' that is not part of ==, !=, <=, >=.
        static int FindAssign(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '=') continue;
                if (i + 1 < s.Length && s[i + 1] == '=') return -1;
                return i;
            }
            return -1;
        }

        // A statement continues past a newline inside unclosed brackets, inside an unterminated string, and while a ternary is open.

        // Cuts the text into statements. A trailing statement that is still growing (unbalanced brackets, open string, bare identifier)
        // is left out until it is complete, which is what makes a streamed prefix safe to parse.
        static List<string> SplitStatements(string s, bool complete)
        {
            var res = new List<string>();
            var lines = s.Split('\n');
            for (int i = 0; i < lines.Length; )
            {
                int used; bool closed;
                var stmt = ReadStatement(lines, i, out used, out closed);
                i += used;
                if (stmt.Trim().Length == 0) continue;
                // A statement is accepted once a newline ended it. The last line of the text has no newline yet, and cannot be told
                // apart from the start of a longer expression (`f(1)` may grow into `f(1) + 2`), so it waits for its newline or for the
                // end of the stream. This is what keeps a streamed UI from showing a statement and then changing its shape.
                if (!closed && !complete) continue;
                res.Add(stmt);
            }
            return res;
        }

        // Reads one statement starting at lines[from]; returns how many lines it used.
        // A line that has no closing newline yet is still growing, so the statement is only ended by a line that is fully there.
        static string ReadStatement(string[] lines, int from, out int used, out bool closedByNewline)
        {
            var sb = new StringBuilder();
            int depth = 0, ternaries = 0; char quote = '\0';
            used = 0; closedByNewline = false;
            for (int i = from; i < lines.Length; i++)
            {
                used++;
                bool lineComplete = i + 1 < lines.Length;        // the split leaves no empty tail after a final newline-less line
                var line = StripComment(lines[i], ref quote);
                if (i > from) sb.Append('\n');
                sb.Append(line);
                if (!lineComplete) break;                        // wait for the rest of this line
                if (quote != '\0') continue;                     // a string can span lines
                foreach (char c in line)
                {
                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') depth = Math.Max(0, depth - 1);
                    else if (c == '?') ternaries++;
                    else if (c == ':' && ternaries > 0) ternaries--;
                }
                if (depth > 0 || ternaries > 0) continue;        // brackets or a ternary still open
                // The line is balanced, but the next line may hold the '?' of the ternary this line is the condition of. Hold the
                // statement without counting that '?': it is counted when its own line is read.
                if (i + 1 < lines.Length && StartsTernaryArm(lines[i + 1])) continue;
                closedByNewline = true;
                return sb.ToString();
            }
            // Ran out of lines with something still open, or on a line that has no newline yet.
            return sb.ToString();
        }

        // True when a line starts with '?' outside a string or comment, which continues the statement above it.
        static bool StartsTernaryArm(string line)
        {
            char quote = '\0';
            var t = StripComment(line, ref quote).TrimStart();
            return t.Length > 0 && t[0] == '?';
        }

        // Removes a // or # comment that is outside a string. quote carries the open string across lines.
        static string StripComment(string line, ref char quote)
        {
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0')
                {
                    // An escape hides the next character in both quote styles, so \' and \" never end a string.
                    if (c == '\\' && i + 1 < line.Length) i++;
                    else if (c == quote) quote = '\0';
                    continue;
                }
                if (c == '"' || c == '\'') { quote = c; continue; }
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return line.Substring(0, i);
                if (c == '#') return line.Substring(0, i);
            }
            return line;
        }

        static bool LooksFinished(string stmt)
        {
            var t = stmt.TrimEnd();
            if (t.Length == 0) return false;
            char last = t[t.Length - 1];
            // A number, identifier, true/false/null or a reference may still grow into something else.
            return last == ')' || last == ']' || last == '}' || last == '"' || last == '\'';
        }

        static bool IsIdent(string s)
        {
            if (s.Length > 0 && s[0] == '$') s = s.Substring(1);
            if (s.Length == 0 || !(char.IsLetter(s[0]) || s[0] == '_')) return false;
            foreach (var c in s) if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            return true;
        }

        sealed class Parser
        {
            readonly string s; int i; int nest;
            public Parser(string src) { s = src; }
            public bool AtEnd => i >= s.Length;
            public void SkipWs() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            bool Eat(string op)
            {
                SkipWs();
                if (string.CompareOrdinal(s, i, op, 0, op.Length) != 0) return false;
                i += op.Length; return true;
            }

            bool Peek(string op) { SkipWs(); return string.CompareOrdinal(s, i, op, 0, op.Length) == 0; }

            static Node Bin(string op, Node a, Node b) => new Node { Kind = NodeKind.Binary, Name = op, Items = { a, b } };

            public Node ParseExpr()
            {
                if (++nest > 64) throw new FormatException("too deeply nested"); // keeps hostile model output from overflowing the stack
                try { return ParseExprInner(); } finally { nest--; }
            }

            Node ParseExprInner()
            {
                var c = ParseOr();
                if (Eat("?"))
                {
                    var a = ParseExpr();
                    if (!Eat(":")) throw new FormatException("expected :");
                    var b = ParseExpr();
                    return new Node { Kind = NodeKind.Ternary, Items = { c, a, b } };
                }
                return c;
            }

            Node ParseOr() { var l = ParseAnd(); while (Eat("||")) l = Bin("||", l, ParseAnd()); return l; }
            Node ParseAnd() { var l = ParseEq(); while (Eat("&&")) l = Bin("&&", l, ParseEq()); return l; }

            Node ParseEq()
            {
                var l = ParseCmp();
                while (true)
                {
                    if (Eat("==")) l = Bin("==", l, ParseCmp());
                    else if (Eat("!=")) l = Bin("!=", l, ParseCmp());
                    else return l;
                }
            }

            Node ParseCmp()
            {
                var l = ParseAdd();
                while (true)
                {
                    if (Eat(">=")) l = Bin(">=", l, ParseAdd());
                    else if (Eat("<=")) l = Bin("<=", l, ParseAdd());
                    else if (Eat(">")) l = Bin(">", l, ParseAdd());
                    else if (Eat("<")) l = Bin("<", l, ParseAdd());
                    else return l;
                }
            }

            Node ParseAdd()
            {
                var l = ParseMul();
                while (true)
                {
                    if (Eat("+")) l = Bin("+", l, ParseMul());
                    else if (Eat("-")) l = Bin("-", l, ParseMul());
                    else return l;
                }
            }

            Node ParseMul()
            {
                var l = ParseUnary();
                while (true)
                {
                    if (Eat("*")) l = Bin("*", l, ParseUnary());
                    else if (Eat("/")) l = Bin("/", l, ParseUnary());
                    else if (Eat("%")) l = Bin("%", l, ParseUnary());
                    else return l;
                }
            }

            Node ParseUnary()
            {
                if (++nest > 64) throw new FormatException("too deeply nested");
                try { return ParseUnaryInner(); } finally { nest--; }
            }

            Node ParseUnaryInner()
            {
                SkipWs();
                if (!AtEnd && s[i] == '!' && !Peek("!=")) { i++; return new Node { Kind = NodeKind.Unary, Name = "!", Items = { ParseUnary() } }; }
                if (!AtEnd && s[i] == '-')
                {
                    i++;
                    var operand = ParseUnary();
                    if (operand.Kind == NodeKind.Number) { operand.Num = -operand.Num; return operand; }
                    return new Node { Kind = NodeKind.Unary, Name = "-", Items = { operand } };
                }
                return ParsePostfix();
            }

            Node ParsePostfix()
            {
                var n = ParsePrimary();
                while (true)
                {
                    if (i < s.Length && s[i] == '.' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] == '_'))
                    {
                        i++; int st = i;
                        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                        n = new Node { Kind = NodeKind.Member, Name = s.Substring(st, i - st), Items = { n } };
                    }
                    else if (i < s.Length && s[i] == '[')
                    {
                        i++;
                        var idx = ParseExpr();
                        SkipWs();
                        if (i >= s.Length || s[i] != ']') throw new FormatException("expected ]");
                        i++;
                        n = new Node { Kind = NodeKind.Index, Items = { n, idx } };
                    }
                    else return n;
                }
            }

            Node ParsePrimary()
            {
                SkipWs();
                if (AtEnd) throw new FormatException("eof");
                char c = s[i];
                if (c == '"') return new Node { Kind = NodeKind.String, Str = ReadString() };
                if (c == '\'') return new Node { Kind = NodeKind.String, Str = ReadSingleQuoted() };
                if (c == '(') { i++; var inner = ParseExpr(); if (!Eat(")")) throw new FormatException("expected )"); return inner; }
                if (c == '[') { i++; var n = new Node { Kind = NodeKind.Array }; ReadList(n.Items, ']'); return n; }
                if (c == '{') return ReadObject();
                if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]))) return ReadNumber();
                if (char.IsLetter(c) || c == '_' || c == '@' || c == '$')
                {
                    int st = i; i++;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    var name = s.Substring(st, i - st);
                    if (name[0] == '$') return new Node { Kind = NodeKind.StateRef, Name = name.Substring(1) };
                    SkipWs();
                    if (i < s.Length && s[i] == '(')
                    {
                        i++; var n = new Node { Kind = NodeKind.Call, Name = name }; ReadList(n.Items, ')'); return n;
                    }
                    if (name == "true" || name == "false") return new Node { Kind = NodeKind.Bool, Bool = name == "true" };
                    if (name == "null") return new Node { Kind = NodeKind.Null };
                    return new Node { Kind = NodeKind.Ref, Name = name };
                }
                throw new FormatException("unexpected '" + c + "'");
            }

            void ReadList(List<Node> items, char close)
            {
                while (true)
                {
                    SkipWs();
                    if (AtEnd) throw new FormatException("eof");
                    if (s[i] == close) { i++; return; }
                    items.Add(ParseExpr());
                    SkipWs();
                    if (AtEnd) throw new FormatException("eof");
                    if (s[i] == ',') i++;
                    else if (s[i] != close) throw new FormatException("expected ,");
                }
            }

            Node ReadObject()
            {
                i++; var n = new Node { Kind = NodeKind.Object };
                while (true)
                {
                    SkipWs();
                    if (AtEnd) throw new FormatException("eof");
                    if (s[i] == '}') { i++; return n; }
                    string key;
                    if (s[i] == '"') key = ReadString();
                    else { int st = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; key = s.Substring(st, i - st); }
                    SkipWs();
                    if (AtEnd || s[i] != ':') throw new FormatException("expected :");
                    i++;
                    n.Fields.Add(new KeyValuePair<string, Node>(key, ParseExpr()));
                    SkipWs();
                    if (!AtEnd && s[i] == ',') i++;
                }
            }

            string ReadString()
            {
                var sb = new StringBuilder(); i++;
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && i < s.Length)
                    {
                        char e = s[i++];
                        if (e == 'u' && i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp)) { sb.Append((char)cp); i += 4; }
                        else sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e);
                    }
                    else sb.Append(c);
                }
                throw new FormatException("unterminated string");
            }

            // Single-quoted strings decode only \' \\ \n and \t; any other escape keeps the escaped character.
            string ReadSingleQuoted()
            {
                var sb = new StringBuilder(); i++;
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '\'') return sb.ToString();
                    if (c == '\\' && i < s.Length)
                    {
                        char e = s[i++];
                        if (e == 'n') sb.Append('\n');
                        else if (e == 't') sb.Append('\t');
                        else sb.Append(e); // covers \' and \\ as well as \x -> x
                    }
                    else sb.Append(c);
                }
                throw new FormatException("unterminated string");
            }

            Node ReadNumber()
            {
                int st = i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                {
                    i++;
                    if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                    while (i < s.Length && char.IsDigit(s[i])) i++;
                }
                if (!double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    throw new FormatException("bad number");
                return new Node { Kind = NodeKind.Number, Num = d };
            }
        }
    }
}
