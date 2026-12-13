using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenUI
{
    /// <summary>A component call together with the loop variables in effect where it was written.</summary>
    public sealed class Bound { public Node Node; public Scope Scope; }

    public sealed class Scope
    {
        readonly Dictionary<string, object> vars = new Dictionary<string, object>();
        readonly Scope parent;
        public Scope(Scope parent = null) { this.parent = parent; }
        /// <summary>The form a component sits in, or null at page level.</summary>
        public string FormName;
        public static Scope Form(string name) => new Scope(null) { FormName = name };
        public void Set(string k, object v) { vars[k] = v; }
        public bool TryGet(string k, out object v)
        {
            for (var s = this; s != null; s = s.parent) if (s.vars.TryGetValue(k, out v)) return true;
            v = null; return false;
        }
    }

    /// <summary>What the host receives for actions the renderer does not run itself.</summary>
    public sealed class OpenUIEvent
    {
        public string Type;                          // continue_conversation, open_url, or a custom action name
        public string Message;                       // @ToAssistant message
        public object Params;                        // ToAssistant context, the url, or the positional args of a custom action
        public Dictionary<string, object> FormState; // current Input/Select values and $variables
        public string FormName;                      // the form the action was triggered from, or null
    }

    /// <summary>Evaluates OpenUI Lang expressions, holds $variable state, and runs actions. No Unity dependencies.</summary>
    public sealed class OpenUIRuntime
    {
        public Dictionary<string, Node> Defs = new Dictionary<string, Node>();
        readonly Dictionary<string, object> defaults = new Dictionary<string, object>();
        public readonly Dictionary<string, object> State = new Dictionary<string, object>();   // user-changed $variables
        public readonly Dictionary<string, object> Form = new Dictionary<string, object>();    // Input/Select values by field name

        /// <summary>Called for Query/Mutation tools. Must be synchronous; throw to signal failure.</summary>
        public Func<string, Dictionary<string, object>, object> ToolProvider;
        readonly Dictionary<string, object> queryCache = new Dictionary<string, object>();

        int depth;

        public void Load(Dictionary<string, Node> defs)
        {
            Defs = defs;
            defaults.Clear();
            foreach (var kv in defs)
                if (kv.Key[0] == '$') defaults[kv.Key.Substring(1)] = Eval(kv.Value, null);
        }

        public object GetState(string name) => State.TryGetValue(name, out var v) ? v : defaults.TryGetValue(name, out var d) ? d : null;

        // ---- evaluation ----
        public object Eval(Node n, Scope sc)
        {
            if (n == null) return null;
            if (++depth > 200) { depth--; return null; }
            try { return EvalInner(n, sc); } finally { depth--; }
        }

        object EvalInner(Node n, Scope sc)
        {
            switch (n.Kind)
            {
                case NodeKind.String: return n.Str;
                case NodeKind.Number: return n.Num;
                case NodeKind.Bool: return n.Bool;
                case NodeKind.Null: return null;
                case NodeKind.Array: return n.Items.Select(x => Eval(x, sc)).ToList();
                case NodeKind.Object:
                {
                    var d = new Dictionary<string, object>();
                    foreach (var f in n.Fields) d[f.Key] = Eval(f.Value, sc);
                    return d;
                }
                case NodeKind.StateRef: return GetState(n.Name);
                case NodeKind.Ref:
                {
                    if (sc != null && sc.TryGet(n.Name, out var lv)) return lv;
                    if (!Defs.TryGetValue(n.Name, out var def)) return null; // not streamed in yet
                    if (def.Kind == NodeKind.Call && def.Name == "Query") return QueryValue(def, sc);
                    return Eval(def, null);
                }
                case NodeKind.Member: return Get(Eval(n.Items[0], sc), n.Name);
                case NodeKind.Index: return At(Eval(n.Items[0], sc), Eval(n.Items[1], sc));
                case NodeKind.Ternary: return Truthy(Eval(n.Items[0], sc)) ? Eval(n.Items[1], sc) : Eval(n.Items[2], sc);
                case NodeKind.Unary:
                {
                    var v = Eval(n.Items[0], sc);
                    return n.Name == "!" ? (object)!Truthy(v) : -ToNum(v);
                }
                case NodeKind.Binary: return EvalBinary(n, sc);
                case NodeKind.Call:
                    if (n.Name[0] == '@') return CallFunction(n, sc);
                    if (n.Name == "Query" || n.Name == "Mutation") return null; // inline use is reserved
                    return new Bound { Node = n, Scope = sc };
            }
            return null;
        }

        object EvalBinary(Node n, Scope sc)
        {
            if (n.Name == "&&") { var l = Eval(n.Items[0], sc); return Truthy(l) ? Eval(n.Items[1], sc) : l; }
            if (n.Name == "||") { var l = Eval(n.Items[0], sc); return Truthy(l) ? l : Eval(n.Items[1], sc); }
            var a = Eval(n.Items[0], sc); var b = Eval(n.Items[1], sc);
            switch (n.Name)
            {
                case "+": return (a is string || b is string) ? ToStr(a) + ToStr(b) : (object)(ToNum(a) + ToNum(b));
                case "-": return ToNum(a) - ToNum(b);
                case "*": return ToNum(a) * ToNum(b);
                case "/": return ToNum(b) == 0 ? null : (object)(ToNum(a) / ToNum(b));
                case "%": return ToNum(b) == 0 ? null : (object)(ToNum(a) % ToNum(b));
                case "==": return LooseEquals(a, b);
                case "!=": return !LooseEquals(a, b);
                case ">": return Compare(a, b) > 0;
                case "<": return Compare(a, b) < 0;
                case ">=": return Compare(a, b) >= 0;
                case "<=": return Compare(a, b) <= 0;
            }
            return null;
        }

        // ---- value helpers ----
        public static bool Truthy(object v) => v != null && !(v is bool b && !b) && !(v is double d && (d == 0 || double.IsNaN(d))) && !(v is string s && s.Length == 0);

        public static string ToStr(object v)
        {
            switch (v)
            {
                case null: return "";
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case double d: return double.IsNaN(d) || double.IsInfinity(d) ? "" : d.ToString("R", CultureInfo.InvariantCulture);
                case List<object> _: case Dictionary<string, object> _: case Bound _: return "";
                default: return v.ToString();
            }
        }

        public static double ToNum(object v)
        {
            switch (v)
            {
                case double d: return d;
                case bool b: return b ? 1 : 0;
                case string s: return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;
                default: return 0;
            }
        }

        static bool LooseEquals(object a, object b)
        {
            if (a == null || b == null) return a == b;
            if (a is double || b is double) return ToNum(a) == ToNum(b);
            return ToStr(a) == ToStr(b);
        }

        static int Compare(object a, object b)
        {
            if (a == null || b == null) return a == b ? 0 : a == null ? -1 : 1;
            if (a is string sa && b is string sb) return string.CompareOrdinal(sa, sb);
            double x = ToNum(a), y = ToNum(b);
            if (double.IsNaN(x) || double.IsNaN(y)) return 0;
            return x.CompareTo(y);
        }

        public static object Get(object obj, string field)
        {
            if (obj is Dictionary<string, object> d) return d.TryGetValue(field, out var v) ? v : null;
            if (obj is List<object> l) return l.Select(x => Get(x, field)).ToList(); // column pluck
            return null;
        }

        /// <summary>`obj[idx]`: a numeric index on a list, a string key on an object. A null object or index, or an index out of range, gives null.</summary>
        public static object At(object obj, object idx)
        {
            if (obj == null || idx == null) return null;
            if (obj is List<object> l) { int k = (int)ToNum(idx); return k >= 0 && k < l.Count ? l[k] : null; }
            if (obj is Dictionary<string, object> d) return d.TryGetValue(ToStr(idx), out var v) ? v : null;
            return null;
        }

        // ---- form scope, validation and layout tokens: filled in by the spec-gap work ----
        public void SetField(string form, string field, string value) { }
        public object Field(string form, string field) => null;
        public static Dictionary<string, object> ParseRules(string rules) => null;
        public static string Validate(Dictionary<string, object> rules, string value) => null;
        public static float GapPixels(string token) => 0f;

        static List<object> AsList(object v) => v as List<object> ?? new List<object>();

        // ---- built-in functions ----
        object CallFunction(Node n, Scope sc)
        {
            var name = n.Name.Substring(1);
            if (name == "Each")
            {
                var list = AsList(Eval(n.Arg(0), sc));
                var v = ToStr(Eval(n.Arg(1), sc));
                return list.Select(item => { var inner = new Scope(sc); inner.Set(v, item); return Eval(n.Arg(2), inner); }).ToList();
            }
            var a = n.Items.Select(x => Eval(x, sc)).ToList();
            object A(int i) => i < a.Count ? a[i] : null;
            var nums = AsList(A(0)).Select(ToNum).ToList();
            switch (name)
            {
                case "Count": return (double)AsList(A(0)).Count;
                case "Sum": return nums.Sum();
                case "Avg": return nums.Count == 0 ? 0 : nums.Average();
                case "Min": return nums.Count == 0 ? 0 : nums.Min();
                case "Max": return nums.Count == 0 ? 0 : nums.Max();
                case "First": return AsList(A(0)).FirstOrDefault();
                case "Last": return AsList(A(0)).LastOrDefault();
                case "Filter":
                {
                    var field = ToStr(A(1)); var op = ToStr(A(2)); var val = A(3);
                    return AsList(A(0)).Where(it =>
                    {
                        var f = Get(it, field);
                        switch (op)
                        {
                            case "==": return LooseEquals(f, val);
                            case "!=": return !LooseEquals(f, val);
                            case ">": return Compare(f, val) > 0;
                            case "<": return Compare(f, val) < 0;
                            case ">=": return Compare(f, val) >= 0;
                            case "<=": return Compare(f, val) <= 0;
                            case "contains": return ToStr(f).IndexOf(ToStr(val), StringComparison.OrdinalIgnoreCase) >= 0;
                        }
                        return false;
                    }).ToList();
                }
                case "Sort":
                {
                    var field = ToStr(A(1)); bool desc = ToStr(A(2)) == "desc";
                    var cmp = Comparer<object>.Create(Compare);
                    var src = AsList(A(0));
                    return (desc ? src.OrderByDescending(it => Get(it, field), cmp) : src.OrderBy(it => Get(it, field), cmp)).ToList();
                }
                case "Round": return Map(A(0), x => Math.Round(x, (int)Math.Max(0, Math.Min(15, ToNum(A(1)))), MidpointRounding.AwayFromZero));
                case "Abs": return Map(A(0), Math.Abs);
                case "Floor": return Map(A(0), Math.Floor);
                case "Ceil": return Map(A(0), Math.Ceiling);
            }
            return null; // unknown-function: the call is null, the statement stays
        }

        static object Map(object v, Func<double, double> f) => v is List<object> l ? l.Select(x => (object)f(ToNum(x))).ToList() : (object)f(ToNum(v));

        // ---- queries & mutations ----
        object QueryValue(Node q, Scope sc)
        {
            var defaultsValue = Eval(q.Arg(2), sc);
            if (ToolProvider == null) return defaultsValue;
            var tool = ToStr(Eval(q.Arg(0), sc));
            var args = Eval(q.Arg(1), sc) as Dictionary<string, object> ?? new Dictionary<string, object>();
            var key = tool + "|" + KeyOf(args);
            if (queryCache.TryGetValue(key, out var cached)) return cached;
            try { return queryCache[key] = ToolProvider(tool, args) ?? defaultsValue; }
            catch (Exception) { return queryCache[key] = defaultsValue; } // cache the failure too so a down backend is not retried on every render
        }

        static string KeyOf(object v)
        {
            switch (v)
            {
                case List<object> l: return "[" + string.Join(",", l.Select(KeyOf)) + "]";
                case Dictionary<string, object> d: return "{" + string.Join(",", d.OrderBy(k => k.Key).Select(k => k.Key + ":" + KeyOf(k.Value))) + "}";
                case string s: return "\"" + s + "\"";
                default: return ToStr(v);
            }
        }

        // ---- actions ----
        /// <summary>Runs an action expression (Action([...]) or a single @call). Returns true when the UI must be rebuilt.</summary>
        public bool Run(Node action, Scope sc, Action<OpenUIEvent> emit)
        {
            var steps = new List<Node>();
            Collect(action, steps, 0);
            var host = emit;
            emit = e => { try { host?.Invoke(e); } catch (Exception) { /* a faulty host handler must not abort the remaining steps */ } };
            bool dirty = false;
            foreach (var st in steps)
            {
                var name = st.Name.Substring(1);
                switch (name)
                {
                    case "Set":
                        if (st.Arg(0)?.Kind == NodeKind.StateRef) { State[st.Arg(0).Name] = Eval(st.Arg(1), sc); dirty = true; }
                        break;
                    case "Reset":
                        foreach (var r in st.Items) if (r.Kind == NodeKind.StateRef) { State.Remove(r.Name); dirty = true; }
                        break;
                    case "ToAssistant":
                        emit?.Invoke(new OpenUIEvent { Type = "continue_conversation", Message = ToStr(Eval(st.Arg(0), sc)), Params = Eval(st.Arg(1), sc), FormState = Snapshot() });
                        break;
                    case "OpenUrl":
                        emit?.Invoke(new OpenUIEvent { Type = "open_url", Params = ToStr(Eval(st.Arg(0), sc)), FormState = Snapshot() });
                        break;
                    case "Run":
                    {
                        if (st.Arg(0)?.Kind != NodeKind.Ref || !Defs.TryGetValue(st.Arg(0).Name, out var target) || target.Kind != NodeKind.Call) break;
                        if (target.Name == "Query") { queryCache.Clear(); dirty = true; }
                        else if (target.Name == "Mutation" && ToolProvider != null)
                        {
                            try { ToolProvider(ToStr(Eval(target.Arg(0), sc)), Eval(target.Arg(1), sc) as Dictionary<string, object> ?? new Dictionary<string, object>()); queryCache.Clear(); dirty = true; }
                            catch (Exception) { return dirty; } // a failed mutation stops the remaining steps
                        }
                        break;
                    }
                    default:
                        emit?.Invoke(new OpenUIEvent { Type = name, Params = st.Items.Select(x => Eval(x, sc)).ToList(), FormState = Snapshot() });
                        break;
                }
            }
            return dirty;
        }

        void Collect(Node n, List<Node> steps, int d)
        {
            if (n == null || d > 20) return;
            if (n.Kind == NodeKind.Ref && Defs.TryGetValue(n.Name, out var def)) { if (d < 8) Collect(def, steps, d + 1); return; }
            if (n.Kind != NodeKind.Call) return;
            if (n.Name == "Action") { if (n.Arg(0)?.Kind == NodeKind.Array) foreach (var s in n.Arg(0).Items) Collect(s, steps, d + 1); }
            else if (n.Name[0] == '@') steps.Add(n);
        }

        Dictionary<string, object> Snapshot()
        {
            var d = new Dictionary<string, object>(Form);
            foreach (var kv in defaults) d["$" + kv.Key] = GetState(kv.Key);
            return d;
        }
    }
}
