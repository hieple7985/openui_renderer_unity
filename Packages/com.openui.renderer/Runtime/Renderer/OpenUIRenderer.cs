using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace OpenUI
{
    /// <summary>
    /// Renders OpenUI Lang with uGUI. Call SetText() with the full text received so far on every streamed chunk;
    /// the tree is rebuilt from the statements that have completed.
    /// </summary>
    public class OpenUIRenderer : MonoBehaviour
    {
        public Font font;
        public int fontSize = 16;
        /// <summary>Raised for @ToAssistant("...") button actions.</summary>
        public event Action<string> OnAssistantMessage;
        /// <summary>Same click as OnAssistantMessage, plus the current value of every Input and Select by field name.</summary>
        public event Action<string, IReadOnlyDictionary<string, string>> OnAction;

        // ponytail: one flat value store for all forms (field names are assumed unique); also keeps typed text across streaming rebuilds.
        readonly Dictionary<string, string> formValues = new Dictionary<string, string>();

        string lastText;
        readonly Dictionary<string, int> tabSelection = new Dictionary<string, int>(); // survives rebuilds while streaming
        readonly Dictionary<string, int> selectChoice = new Dictionary<string, int>();

        public void SetText(string text)
        {
            if (text == lastText) return;
            lastText = text;
            for (int i = transform.childCount - 1; i >= 0; i--) { var child = transform.GetChild(i).gameObject; if (Application.isPlaying) Destroy(child); else DestroyImmediate(child); }
            var defs = OpenUILang.Parse(text, out var root);
            if (root == null) return;
            Build(defs[root], defs, transform, new HashSet<string> { root });
        }

        Font Font => font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        static Node Resolve(Node n, Dictionary<string, Node> defs, HashSet<string> seen)
        {
            while (n != null && n.Kind == NodeKind.Ref)
            {
                if (!defs.TryGetValue(n.Name, out var next) || !seen.Add(n.Name)) return null; // unresolved yet (still streaming) or cyclic
                n = next;
            }
            return n;
        }

        static string Text(Node n, Dictionary<string, Node> defs)
        {
            n = Resolve(n, defs, new HashSet<string>());
            if (n == null) return "";
            return n.Kind == NodeKind.String ? n.Str : n.Kind == NodeKind.Number ? n.Num.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        }

        GameObject NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        GameObject Group(string name, Transform parent, bool horizontal, float gap)
        {
            var go = NewRect(name, parent);
            HorizontalOrVerticalLayoutGroup g = horizontal ? (HorizontalOrVerticalLayoutGroup)go.AddComponent<HorizontalLayoutGroup>() : go.AddComponent<VerticalLayoutGroup>();
            g.spacing = gap; g.childForceExpandWidth = !horizontal; g.childForceExpandHeight = false;
            g.childControlWidth = true; g.childControlHeight = true;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return go;
        }

        Text Label(string text, Transform parent, int size, FontStyle style = FontStyle.Normal)
        {
            var go = NewRect("Text", parent);
            var t = go.AddComponent<Text>();
            t.font = Font; t.fontSize = size; t.fontStyle = style; t.color = Color.black; t.text = text;
            return t;
        }

        void Children(Node list, Dictionary<string, Node> defs, Transform parent, HashSet<string> seen)
        {
            list = Resolve(list, defs, new HashSet<string>(seen));
            if (list == null || list.Kind != NodeKind.Array) return;
            foreach (var c in list.Items) Build(c, defs, parent, seen);
        }

        void Build(Node n, Dictionary<string, Node> defs, Transform parent, HashSet<string> seen)
        {
            n = Resolve(n, defs, new HashSet<string>(seen));
            if (n == null || n.Kind != NodeKind.Call) return;
            switch (n.Name)
            {
                case "Stack":
                case "Card":
                {
                    bool card = n.Name == "Card";
                    int dirIdx = card ? 2 : 1;
                    bool row = Text(n.Arg(dirIdx), defs) == "row";
                    var go = Group(n.Name, parent, row, 8);
                    if (card) { go.AddComponent<Image>().color = new Color(0.95f, 0.95f, 0.97f); go.GetComponent<HorizontalOrVerticalLayoutGroup>().padding = new RectOffset(12, 12, 12, 12); }
                    Children(n.Arg(0), defs, go.transform, seen);
                    break;
                }
                case "TextContent":
                {
                    var size = Text(n.Arg(1), defs);
                    bool big = size.StartsWith("large");
                    Label(Text(n.Arg(0), defs), parent, big ? fontSize + 8 : size == "small" ? fontSize - 3 : fontSize, size.EndsWith("heavy") ? FontStyle.Bold : FontStyle.Normal);
                    break;
                }
                case "Buttons":
                {
                    var go = Group("Buttons", parent, Text(n.Arg(1), defs) != "column", 8);
                    Children(n.Arg(0), defs, go.transform, seen);
                    break;
                }
                case "Button":
                {
                    var go = NewRect("Button", parent);
                    var img = go.AddComponent<Image>();
                    bool primary = Text(n.Arg(2), defs) == "primary";
                    img.color = primary ? new Color(0.2f, 0.45f, 0.95f) : new Color(0.85f, 0.85f, 0.88f);
                    var btn = go.AddComponent<Button>();
                    var lt = Label(Text(n.Arg(0), defs), go.transform, fontSize);
                    lt.color = primary ? Color.white : Color.black; lt.alignment = TextAnchor.MiddleCenter;
                    var le = go.AddComponent<LayoutElement>(); le.minHeight = fontSize * 2f; le.flexibleWidth = 0; le.preferredWidth = Mathf.Max(80, lt.preferredWidth + 24);
                    var action = Resolve(n.Arg(1), defs, new HashSet<string>(seen));
                    if (action != null && action.Kind == NodeKind.Call && action.Name == "@ToAssistant")
                    {
                        var msg = Text(action.Arg(0), defs);
                        btn.onClick.AddListener(() =>
                        {
                            OnAssistantMessage?.Invoke(msg);
                            OnAction?.Invoke(msg, new Dictionary<string, string>(formValues));
                        });
                    }
                    break;
                }
                case "Form":
                {
                    var go = Group("Form", parent, false, 8);
                    Children(n.Arg(2), defs, go.transform, seen);
                    Build(n.Arg(1), defs, go.transform, seen);
                    break;
                }
                case "FormControl":
                {
                    var go = Group("FormControl", parent, false, 2);
                    Label(Text(n.Arg(0), defs), go.transform, fontSize - 2, FontStyle.Bold);
                    Build(n.Arg(1), defs, go.transform, seen);
                    break;
                }
                case "Input":
                {
                    var go = NewRect("Input", parent);
                    go.AddComponent<Image>().color = new Color(0.9f, 0.9f, 0.93f);
                    var field = go.AddComponent<InputField>();
                    var ph = Label(Text(n.Arg(1), defs), go.transform, fontSize); ph.color = Color.gray; ph.fontStyle = FontStyle.Italic;
                    var tx = Label("", go.transform, fontSize);
                    foreach (var t in new[] { ph, tx }) { var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(6, 2); r.offsetMax = new Vector2(-6, -2); }
                    field.textComponent = tx; field.placeholder = ph;
                    var fname = Text(n.Arg(0), defs);
                    if (formValues.TryGetValue(fname, out var typed)) field.text = typed;
                    field.onValueChanged.AddListener(v => formValues[fname] = v);
                    go.AddComponent<LayoutElement>().minHeight = fontSize * 2f;
                    break;
                }
                case "Table":
                    BuildTable(n, defs, parent);
                    break;
                case "CardHeader":
                {
                    var go = Group("CardHeader", parent, false, 0);
                    Label(Text(n.Arg(0), defs), go.transform, fontSize + 4, FontStyle.Bold);
                    var sub = Text(n.Arg(1), defs);
                    if (sub.Length > 0) Label(sub, go.transform, fontSize - 2).color = Color.gray;
                    break;
                }
                case "Tabs":
                    BuildTabs(n, defs, parent, seen);
                    break;
                case "Select":
                    BuildSelect(n, defs, parent);
                    break;
                case "BarChart":
                    BuildBarChart(n, defs, parent);
                    break;
                default:
                    Label("[" + n.Name + "]", parent, fontSize - 2).color = Color.red; // component not supported yet
                    break;
            }
        }

        List<Node> Items(Node n, Dictionary<string, Node> defs)
        {
            var a = Resolve(n, defs, new HashSet<string>());
            return a != null && a.Kind == NodeKind.Array ? a.Items.Select(i => Resolve(i, defs, new HashSet<string>())).Where(i => i != null).ToList() : new List<Node>();
        }

        void BuildTabs(Node n, Dictionary<string, Node> defs, Transform parent, HashSet<string> seen)
        {
            var items = Items(n.Arg(0), defs).Where(i => i.Kind == NodeKind.Call && i.Name == "TabItem").ToList();
            if (items.Count == 0) return;
            var go = Group("Tabs", parent, false, 6);
            var bar = Group("TabBar", go.transform, true, 4);
            var key = string.Join("|", items.Select(i => Text(i.Arg(0), defs)));
            tabSelection.TryGetValue(key, out int sel);
            sel = Mathf.Clamp(sel, 0, items.Count - 1);
            var panels = new List<GameObject>();
            for (int i = 0; i < items.Count; i++)
            {
                var panel = Group("TabContent", go.transform, false, 8);
                Children(items[i].Arg(2), defs, panel.transform, seen);
                // content may be a single component rather than an array
                if (panel.transform.childCount == 0) Build(items[i].Arg(2), defs, panel.transform, seen);
                panel.SetActive(i == sel);
                panels.Add(panel);
                int idx = i;
                var b = MakeButton(Text(items[i].Arg(1), defs), bar.transform, idx == sel);
                b.onClick.AddListener(() => { tabSelection[key] = idx; for (int k = 0; k < panels.Count; k++) panels[k].SetActive(k == idx); });
            }
        }

        Button MakeButton(string label, Transform parent, bool primary)
        {
            var go = NewRect("Button", parent);
            go.AddComponent<Image>().color = primary ? new Color(0.2f, 0.45f, 0.95f) : new Color(0.85f, 0.85f, 0.88f);
            var btn = go.AddComponent<Button>();
            var lt = Label(label, go.transform, fontSize);
            lt.color = primary ? Color.white : Color.black; lt.alignment = TextAnchor.MiddleCenter;
            var le = go.AddComponent<LayoutElement>(); le.minHeight = fontSize * 2f; le.preferredWidth = Mathf.Max(80, lt.preferredWidth + 24);
            return btn;
        }

        // ponytail: a click-to-cycle button instead of a dropdown popup; swap for a real dropdown if long option lists matter.
        void BuildSelect(Node n, Dictionary<string, Node> defs, Transform parent)
        {
            var opts = Items(n.Arg(1), defs)
                .Select(o => o.Kind == NodeKind.Call ? Text(o.Arg(1) ?? o.Arg(0), defs) : Text(o, defs)).ToList();
            var name = Text(n.Arg(0), defs);
            if (opts.Count == 0) { Label(Text(n.Arg(2), defs), parent, fontSize).color = Color.gray; return; }
            selectChoice.TryGetValue(name, out int cur); cur %= opts.Count;
            formValues[name] = opts[cur];
            var btn = MakeButton(opts[cur] + "  v", parent, false);
            var lbl = btn.GetComponentInChildren<Text>();
            btn.onClick.AddListener(() => { selectChoice[name] = cur = (cur + 1) % opts.Count; lbl.text = opts[cur] + "  v"; formValues[name] = opts[cur]; });
        }

        void BuildBarChart(Node n, Dictionary<string, Node> defs, Transform parent)
        {
            var labels = Items(n.Arg(0), defs).Select(l => Text(l, defs)).ToList();
            var series = new List<List<double>>();
            var names = new List<string>();
            foreach (var s in Items(n.Arg(1), defs))
            {
                names.Add(s.Kind == NodeKind.Call ? Text(s.Arg(0), defs) : "");
                // Series(category, values) or a bare array of numbers
                var vals = s.Kind == NodeKind.Call ? Items(s.Arg(1), defs) : s.Kind == NodeKind.Array ? Items(s, defs) : new List<Node>();
                series.Add(vals.Select(v => v.Kind == NodeKind.Number ? v.Num : 0).ToList());
            }
            if (labels.Count == 0 || series.Count == 0) return;
            double max = Math.Max(1e-9, series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            float height = n.Arg(5) != null && Resolve(n.Arg(5), defs, new HashSet<string>())?.Kind == NodeKind.Number ? (float)Resolve(n.Arg(5), defs, new HashSet<string>()).Num : 180f;
            var chart = NewRect("BarChart", parent);
            var row = chart.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10; row.childControlWidth = row.childControlHeight = true; row.childForceExpandHeight = true; row.childForceExpandWidth = true;
            chart.AddComponent<LayoutElement>().minHeight = height + fontSize * 2;
            var palette = new[] { new Color(0.2f, 0.45f, 0.95f), new Color(0.95f, 0.55f, 0.15f), new Color(0.25f, 0.7f, 0.45f), new Color(0.75f, 0.3f, 0.7f) };
            if (names.Any(x => x.Length > 0))
            {
                var legend = Group("Legend", parent, true, 12);
                for (int k = 0; k < names.Count; k++)
                {
                    var sw = NewRect("Swatch", legend.transform); sw.AddComponent<Image>().color = palette[k % palette.Length];
                    var sle = sw.AddComponent<LayoutElement>(); sle.minWidth = sle.preferredWidth = 12; sle.minHeight = sle.preferredHeight = 12;
                    Label(names[k], legend.transform, fontSize - 3);
                }
            }
            for (int i = 0; i < labels.Count; i++)
            {
                var col = NewRect("Group", chart.transform);
                var v = col.AddComponent<VerticalLayoutGroup>(); v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false; v.childForceExpandWidth = true;
                var bars = NewRect("Bars", col.transform);
                var h = bars.AddComponent<HorizontalLayoutGroup>(); h.childAlignment = TextAnchor.LowerCenter; h.spacing = 2; h.childControlWidth = h.childControlHeight = false; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
                bars.AddComponent<LayoutElement>().minHeight = height;
                for (int k = 0; k < series.Count; k++)
                {
                    double val = i < series[k].Count ? series[k][i] : 0;
                    var bar = NewRect("Bar", bars.transform);
                    bar.AddComponent<Image>().color = palette[k % palette.Length];
                    bar.GetComponent<RectTransform>().sizeDelta = new Vector2(24, Mathf.Max(1f, (float)(val / max) * height));
                }
                var lt = Label(labels[i], col.transform, fontSize - 3); lt.alignment = TextAnchor.UpperCenter;
            }
        }

        void BuildTable(Node n, Dictionary<string, Node> defs, Transform parent)
        {
            var cols = Resolve(n.Arg(0), defs, new HashSet<string>());
            if (cols == null || cols.Kind != NodeKind.Array) return;
            var go = NewRect("Table", parent);
            var row = go.AddComponent<HorizontalLayoutGroup>(); row.spacing = 12; row.childForceExpandHeight = false; row.childControlWidth = row.childControlHeight = true;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            foreach (var cn in cols.Items)
            {
                var col = Resolve(cn, defs, new HashSet<string>());
                if (col == null || col.Kind != NodeKind.Call || col.Name != "Col") continue;
                var cg = Group("Col", go.transform, false, 2);
                Label(Text(col.Arg(0), defs), cg.transform, fontSize, FontStyle.Bold);
                var data = Resolve(col.Arg(1), defs, new HashSet<string>());
                if (data != null && data.Kind == NodeKind.Array)
                    foreach (var cell in data.Items) Label(Text(cell, defs), cg.transform, fontSize);
            }
        }
    }
}
