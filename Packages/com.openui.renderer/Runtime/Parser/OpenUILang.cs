using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenUI
{
    public enum NodeKind { Call, String, Number, Bool, Null, Array, Object, Ref }

    public sealed class Node
    {
        public NodeKind Kind;
        public string Name;                 // Call: type name (actions keep the leading '@'); Ref: identifier
        public string Str;
        public double Num;
        public bool Bool;
        public List<Node> Items = new List<Node>();                       // Call args / Array items
        public List<KeyValuePair<string, Node>> Fields = new List<KeyValuePair<string, Node>>(); // Object

        public Node Arg(int i) => i < Items.Count ? Items[i] : null;
    }

    /// <summary>
    /// Line-oriented OpenUI Lang parser. Parse() can be fed the full text received so far:
    /// statements that are still open (unbalanced brackets or string) are skipped until they complete.
    /// </summary>
    public static class OpenUILang
    {
        public static Dictionary<string, Node> Parse(string text, out string root)
        {
            var defs = new Dictionary<string, Node>();
            root = null;
            string first = null;
            foreach (var stmt in SplitStatements(text))
            {
                int eq = stmt.IndexOf('=');
                if (eq <= 0) continue;
                var id = stmt.Substring(0, eq).Trim();
                if (!IsIdent(id)) continue;
                var p = new Parser(stmt.Substring(eq + 1));
                Node n;
                try { n = p.ParseExpr(); p.SkipWs(); if (!p.AtEnd) continue; }
                catch (FormatException) { continue; }
                defs[id] = n;
                if (first == null && n.Kind == NodeKind.Call) first = id;
            }
            root = defs.ContainsKey("root") ? "root" : first;
            return defs;
        }

        // Splits on newlines that sit outside strings and brackets; an unterminated trailing statement is dropped.
        static List<string> SplitStatements(string s)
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
                else if (c == ')' || c == ']' || c == '}') { depth--; sb.Append(c); }
                else if (c == '\n' && depth <= 0)
                {
                    if (sb.ToString().Trim().Length > 0) res.Add(sb.ToString());
                    sb.Clear(); depth = 0;
                }
                else sb.Append(c);
            }
            // Trailing statement without a newline: a bare identifier or number may still be growing, so only a closed bracket or string counts as complete.
            var tail = sb.ToString().TrimEnd();
            if (!inStr && depth == 0 && tail.Length > 0 && ")]}\"".IndexOf(tail[tail.Length - 1]) >= 0) res.Add(tail);
            return res;
        }

        static bool IsIdent(string s)
        {
            if (s.Length == 0 || !(char.IsLetter(s[0]) || s[0] == '_')) return false;
            foreach (var c in s) if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            return true;
        }

        sealed class Parser
        {
            readonly string s; int i;
            public Parser(string src) { s = src; }
            public bool AtEnd => i >= s.Length;
            public void SkipWs() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            public Node ParseExpr()
            {
                SkipWs();
                if (AtEnd) throw new FormatException("eof");
                char c = s[i];
                if (c == '"') return new Node { Kind = NodeKind.String, Str = ReadString() };
                if (c == '[') { i++; var n = new Node { Kind = NodeKind.Array }; ReadList(n.Items, ']'); return n; }
                if (c == '{') return ReadObject();
                if (char.IsDigit(c) || c == '-' || c == '.') return ReadNumber();
                if (char.IsLetter(c) || c == '_' || c == '@')
                {
                    int st = i; i++;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    var name = s.Substring(st, i - st);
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
                        sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e);
                    }
                    else sb.Append(c);
                }
                throw new FormatException("unterminated string");
            }

            Node ReadNumber()
            {
                int st = i; i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '-' || s[i] == '+')) i++;
                if (!double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    throw new FormatException("bad number");
                return new Node { Kind = NodeKind.Number, Num = d };
            }
        }
    }
}
