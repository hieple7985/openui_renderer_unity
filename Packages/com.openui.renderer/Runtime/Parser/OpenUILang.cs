using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenUI
{
    public enum NodeKind { Call, String, Number, Bool, Null, Array, Object, Ref, StateRef, Binary, Unary, Ternary, Member }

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
            text = text ?? "";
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
                defs[id] = n;
                if (first == null && n.Kind == NodeKind.Call && n.Name[0] != '@' && n.Name != "Query" && n.Name != "Mutation" && n.Name != "Action") first = id;
            }
            root = defs.ContainsKey("root") ? "root" : first;
            return defs;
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

        // Splits on newlines that sit outside strings and brackets; an unterminated trailing statement is dropped.
        static List<string> SplitStatements(string s, bool complete)
        {
            var res = new List<string>();
            var sb = new StringBuilder();
            int depth = 0; bool inStr = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < s.Length) sb.Append(s[++i]);
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; sb.Append(c); }
                else if (c == '(' || c == '[' || c == '{') { depth++; sb.Append(c); }
                else if (c == ')' || c == ']' || c == '}') { depth = Math.Max(0, depth - 1); sb.Append(c); }
                else if (c == '\n' && depth <= 0)
                {
                    if (sb.ToString().Trim().Length > 0) res.Add(sb.ToString());
                    sb.Clear(); depth = 0;
                }
                else sb.Append(c);
            }
            // Trailing statement without a newline: a bare identifier or number may still be growing, so only a closed bracket or string counts as complete.
            var tail = sb.ToString().TrimEnd();
            if (!inStr && depth == 0 && tail.Length > 0 && (complete || ")]}\"".IndexOf(tail[tail.Length - 1]) >= 0)) res.Add(tail);
            return res;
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
                while (i < s.Length && s[i] == '.' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] == '_'))
                {
                    i++; int st = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    n = new Node { Kind = NodeKind.Member, Name = s.Substring(st, i - st), Items = { n } };
                }
                return n;
            }

            Node ParsePrimary()
            {
                SkipWs();
                if (AtEnd) throw new FormatException("eof");
                char c = s[i];
                if (c == '"') return new Node { Kind = NodeKind.String, Str = ReadString() };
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
