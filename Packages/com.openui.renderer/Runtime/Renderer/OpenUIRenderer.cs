using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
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

        /// <summary>Every action the renderer does not run itself: @ToAssistant, @OpenUrl and custom @Name actions.</summary>
        public event Action<OpenUIEvent> OnEvent;
        /// <summary>Shortcut for @ToAssistant("...") with the current form values.</summary>
        public event Action<string, IReadOnlyDictionary<string, string>> OnAction;
        public event Action<string> OnAssistantMessage;

        /// <summary>Backs Query() and Mutation(). Synchronous; throw to signal failure.</summary>
        public Func<string, Dictionary<string, object>, object> ToolProvider { get => runtime.ToolProvider; set => runtime.ToolProvider = value; }

        public OpenUIRuntime Runtime => runtime;

        readonly OpenUIRuntime runtime = new OpenUIRuntime();
        string lastText;
        string rootId;
        readonly Dictionary<string, int> tabSelection = new Dictionary<string, int>(); // survives rebuilds while streaming
        readonly Dictionary<string, int> selectChoice = new Dictionary<string, int>();

        static readonly Color Blue = new Color(0.2f, 0.45f, 0.95f);

        /// <param name="complete">Pass true with the final chunk so a last line without a newline is accepted.</param>
        public void SetText(string text, bool complete = false)
        {
            text = text ?? "";
            var key = complete ? text + "\u0001" : text;
            if (key == lastText) return;
            lastText = key;
            runtime.Load(OpenUILang.Parse(text, out rootId, complete));
            Rebuild();
        }

        float rebuildAt = -1;
        int buildDepth, tabCounter;
        readonly HashSet<string> touchedFields = new HashSet<string>();

        /// <summary>Rebuilds at the end of the frame, so a click that triggered it is not destroyed mid-dispatch. delay lets a pointer-up land first.</summary>
        void RequestRebuild(float delay = 0f)
        {
            if (!Application.isPlaying) { Rebuild(); return; }
            rebuildAt = Time.unscaledTime + delay;
        }

        void LateUpdate()
        {
            if (rebuildAt >= 0 && Time.unscaledTime >= rebuildAt) { rebuildAt = -1; Rebuild(); }
        }

        void Rebuild()
        {
            rebuildAt = -1;
            object root = null;
            if (rootId != null && runtime.Defs.TryGetValue(rootId, out var def))
            {
                try { root = runtime.Eval(def, null); }
                catch (Exception e) { Debug.LogException(e); return; } // keep the previous UI instead of blanking it
            }
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) { child.SetActive(false); Destroy(child); } else DestroyImmediate(child);
            }
            tabCounter = 0; buildDepth = 0; touchedFields.Clear();
            try { Build(root, transform); }
            catch (Exception e) { Debug.LogException(e); }
            foreach (var k in runtime.Form.Keys.Where(k => !touchedFields.Contains(k)).ToList()) runtime.Form.Remove(k); // fields that are no longer on screen
        }

        Font Font => font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

        // ---- prop access ----
        object P(Bound b, int i) => runtime.Eval(b.Node.Arg(i), b.Scope);
        string S(Bound b, int i) => OpenUIRuntime.ToStr(P(b, i));
        static List<object> Flat(object v)
        {
            var res = new List<object>();
            if (v is List<object> l) foreach (var x in l) res.AddRange(Flat(x));
            else if (v != null) res.Add(v);
            return res;
        }
        List<Bound> Comps(object v) => Flat(v).OfType<Bound>().ToList();
        List<Bound> Comps(Bound b, int i) => Comps(P(b, i));

        // ---- layout helpers ----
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

        Button MakeButton(string label, Transform parent, bool primary)
        {
            var go = NewRect("Button", parent);
            go.AddComponent<Image>().color = primary ? Blue : new Color(0.85f, 0.85f, 0.88f);
            var btn = go.AddComponent<Button>();
            var lt = Label(label, go.transform, fontSize);
            lt.color = primary ? Color.white : Color.black; lt.alignment = TextAnchor.MiddleCenter;
            var le = go.AddComponent<LayoutElement>(); le.minHeight = fontSize * 2f; le.preferredWidth = Mathf.Max(80, lt.preferredWidth + 24);
            return btn;
        }

        void Children(object v, Transform parent) { foreach (var c in Comps(v)) Build(c, parent); }

        // ---- components ----
        void Build(object ui, Transform parent)
        {
            if (++buildDepth > 64) { buildDepth--; return; } // a component that contains itself would otherwise overflow the stack
            try { BuildInner(ui, parent); } finally { buildDepth--; }
        }

        void BuildInner(object ui, Transform parent)
        {
            var b = ui as Bound;
            if (b == null)
            {
                if (ui is List<object>) foreach (var c in Comps(ui)) Build(c, parent);
                return;
            }
            var n = b.Node;
            switch (n.Name)
            {
                case "Stack":
                case "Card":
                {
                    bool card = n.Name == "Card";
                    bool row = S(b, card ? 2 : 1) == "row";
                    var go = Group(n.Name, parent, row, 8);
                    if (card) { go.AddComponent<Image>().color = new Color(0.95f, 0.95f, 0.97f); go.GetComponent<HorizontalOrVerticalLayoutGroup>().padding = new RectOffset(12, 12, 12, 12); }
                    Children(P(b, 0), go.transform);
                    break;
                }
                case "CardHeader":
                {
                    var go = Group("CardHeader", parent, false, 0);
                    Label(S(b, 0), go.transform, fontSize + 4, FontStyle.Bold);
                    var sub = S(b, 1);
                    if (sub.Length > 0) Label(sub, go.transform, fontSize - 2).color = Color.gray;
                    break;
                }
                case "TextContent":
                {
                    var size = S(b, 1);
                    Label(S(b, 0), parent, size.StartsWith("large") ? fontSize + 8 : size.StartsWith("small") ? fontSize - 3 : fontSize, size.EndsWith("heavy") ? FontStyle.Bold : FontStyle.Normal);
                    break;
                }
                case "Tag":
                {
                    var go = NewRect("Tag", parent);
                    go.AddComponent<Image>().color = new Color(0.88f, 0.9f, 0.98f);
                    var t = Label(S(b, 0), go.transform, fontSize - 3); t.alignment = TextAnchor.MiddleCenter;
                    var le = go.AddComponent<LayoutElement>(); le.minHeight = fontSize * 1.4f; le.preferredWidth = t.preferredWidth + 16; le.flexibleWidth = 0;
                    break;
                }
                case "Callout":
                {
                    var go = Group("Callout", parent, false, 2);
                    var kind = S(b, 0);
                    go.AddComponent<Image>().color = kind == "error" ? new Color(1f, 0.88f, 0.88f) : kind == "warning" ? new Color(1f, 0.95f, 0.8f) : kind == "success" ? new Color(0.87f, 0.97f, 0.88f) : new Color(0.88f, 0.93f, 1f);
                    go.GetComponent<HorizontalOrVerticalLayoutGroup>().padding = new RectOffset(10, 10, 8, 8);
                    Label(S(b, 1), go.transform, fontSize, FontStyle.Bold);
                    Label(S(b, 2), go.transform, fontSize - 1);
                    break;
                }
                case "Buttons":
                {
                    var go = Group("Buttons", parent, S(b, 1) != "column", 8);
                    Children(P(b, 0), go.transform);
                    break;
                }
                case "Button": BuildButton(b, parent); break;
                case "Form":
                {
                    var go = Group("Form", parent, false, 8);
                    Children(P(b, 2), go.transform);
                    Build(P(b, 1), go.transform);
                    break;
                }
                case "FormControl":
                {
                    var go = Group("FormControl", parent, false, 2);
                    Label(S(b, 0), go.transform, fontSize - 2, FontStyle.Bold);
                    Build(P(b, 1), go.transform);
                    var hint = S(b, 2);
                    if (hint.Length > 0) Label(hint, go.transform, fontSize - 3).color = Color.gray;
                    break;
                }
                case "Input": BuildInput(b, parent); break;
                case "Select": BuildSelect(b, parent); break;
                case "Table": BuildTable(b, parent); break;
                case "Tabs": BuildTabs(b, parent); break;
                case "BarChart": BuildBarChart(b, parent); break;
                case "LineChart": BuildLineChart(b, parent); break;
                default:
                    Label("[" + n.Name + "]", parent, fontSize - 2).color = Color.red; // component not supported yet
                    break;
            }
        }

        void BuildButton(Bound b, Transform parent)
        {
            bool primary = S(b, 2) == "primary";
            var btn = MakeButton(S(b, 0), parent, primary);
            var actionNode = b.Node.Arg(1);
            if (actionNode == null) return;
            btn.onClick.AddListener(() =>
            {
                if (runtime.Run(actionNode, b.Scope, Dispatch)) RequestRebuild();
            });
        }

        void Dispatch(OpenUIEvent e)
        {
            OnEvent?.Invoke(e);
            if (e.Type == "continue_conversation")
            {
                OnAssistantMessage?.Invoke(e.Message);
                OnAction?.Invoke(e.Message, runtime.Form.ToDictionary(kv => kv.Key, kv => OpenUIRuntime.ToStr(kv.Value)));
            }
            else if (e.Type == "open_url")
            {
                // The URL text comes from the model, so only web links are opened; the host can handle other schemes through OnEvent.
                var url = OpenUIRuntime.ToStr(e.Params);
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) Application.OpenURL(url);
                else Debug.LogWarning("[OpenUI] blocked non-http(s) URL: " + url);
            }
        }

        void BuildInput(Bound b, Transform parent)
        {
            var go = NewRect("Input", parent);
            go.AddComponent<Image>().color = new Color(0.9f, 0.9f, 0.93f);
            var field = go.AddComponent<InputField>();
            var ph = Label(S(b, 1), go.transform, fontSize); ph.color = Color.gray; ph.fontStyle = FontStyle.Italic;
            var tx = Label("", go.transform, fontSize);
            foreach (var t in new[] { ph, tx }) { var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(6, 2); r.offsetMax = new Vector2(-6, -2); }
            field.textComponent = tx; field.placeholder = ph;
            go.AddComponent<LayoutElement>().minHeight = fontSize * 2f;
            var fname = S(b, 0);
            touchedFields.Add(fname);
            var bound = b.Node.Arg(4);
            bool isVar = bound != null && bound.Kind == NodeKind.StateRef;
            var current = isVar ? runtime.GetState(bound.Name) : runtime.Form.TryGetValue(fname, out var typed) ? typed : P(b, 4);
            if (current != null) field.SetTextWithoutNotify(OpenUIRuntime.ToStr(current));
            runtime.Form[fname] = field.text;
            // Typing only records the value; rebuilding on every keystroke would destroy the field being typed in.
            field.onValueChanged.AddListener(v => { runtime.Form[fname] = v; if (isVar) runtime.State[bound.Name] = v; });
            // Delayed so a click on a button that took the focus away is not destroyed before its pointer-up.
            if (isVar) field.onEndEdit.AddListener(_ => RequestRebuild(0.25f));
        }

        // ponytail: a click-to-cycle button instead of a dropdown popup; swap for a real dropdown if long option lists matter.
        void BuildSelect(Bound b, Transform parent)
        {
            var items = Flat(P(b, 1)).Select(o => o is Bound ob ? new[] { S(ob, 0), ob.Node.Items.Count > 1 ? S(ob, 1) : S(ob, 0) } : new[] { OpenUIRuntime.ToStr(o), OpenUIRuntime.ToStr(o) }).ToList();
            var name = S(b, 0);
            touchedFields.Add(name);
            var bound = b.Node.Arg(4);
            bool isVar = bound != null && bound.Kind == NodeKind.StateRef;
            if (items.Count == 0) { Label(S(b, 2), parent, fontSize).color = Color.gray; return; }
            int cur;
            if (isVar) { var sv = OpenUIRuntime.ToStr(runtime.GetState(bound.Name)); cur = items.FindIndex(i => i[0] == sv); }
            else if (runtime.Form.TryGetValue(name, out var fv)) cur = items.FindIndex(i => i[0] == OpenUIRuntime.ToStr(fv));
            else cur = selectChoice.TryGetValue(name, out var sc) ? sc : 0;
            if (cur < 0) cur = 0;
            runtime.Form[name] = items[cur][0];
            var btn = MakeButton(items[cur][1] + "  v", parent, false);
            btn.onClick.AddListener(() =>
            {
                int next = (cur + 1) % items.Count;
                selectChoice[name] = next; runtime.Form[name] = items[next][0];
                if (isVar) runtime.State[bound.Name] = items[next][0];
                RequestRebuild();
            });
        }

        void BuildTable(Bound b, Transform parent)
        {
            var go = NewRect("Table", parent);
            var row = go.AddComponent<HorizontalLayoutGroup>(); row.spacing = 12; row.childForceExpandHeight = false; row.childControlWidth = row.childControlHeight = true;
            go.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            foreach (var col in Comps(b, 0).Where(c => c.Node.Name == "Col"))
            {
                var cg = Group("Col", go.transform, false, 2);
                Label(S(col, 0), cg.transform, fontSize, FontStyle.Bold);
                foreach (var cell in Flat(P(col, 1))) Label(OpenUIRuntime.ToStr(cell), cg.transform, fontSize);
            }
        }

        void BuildTabs(Bound b, Transform parent)
        {
            var items = Comps(b, 0).Where(i => i.Node.Name == "TabItem").ToList();
            if (items.Count == 0) return;
            var go = Group("Tabs", parent, false, 6);
            var bar = Group("TabBar", go.transform, true, 4);
            var key = "tabs#" + tabCounter++; // by position, so the selection survives new tabs streaming in
            tabSelection.TryGetValue(key, out int sel);
            sel = Mathf.Clamp(sel, 0, items.Count - 1);
            var panels = new List<GameObject>();
            for (int i = 0; i < items.Count; i++)
            {
                var panel = Group("TabContent", go.transform, false, 8);
                Children(P(items[i], 2), panel.transform);
                panel.SetActive(i == sel);
                panels.Add(panel);
                int idx = i;
                MakeButton(S(items[i], 1), bar.transform, idx == sel).onClick.AddListener(() =>
                {
                    tabSelection[key] = idx;
                    for (int k = 0; k < panels.Count; k++) panels[k].SetActive(k == idx);
                    var buttons = bar.GetComponentsInChildren<Button>();
                    for (int k = 0; k < buttons.Length; k++) { buttons[k].GetComponent<Image>().color = k == idx ? Blue : new Color(0.85f, 0.85f, 0.88f); buttons[k].GetComponentInChildren<Text>().color = k == idx ? Color.white : Color.black; }
                });
            }
        }

        // Negative and non-finite values are drawn as 0 because the charts have no axis below zero.
        static List<double> Numbers(object v) => Flat(v).Select(OpenUIRuntime.ToNum).Select(d => double.IsNaN(d) || double.IsInfinity(d) || d < 0 ? 0 : d).ToList();

        // Draws one polyline per series; points are normalized to the chart rect.
        sealed class LineGraphic : MaskableGraphic
        {
            public List<List<float>> Lines = new List<List<float>>(); // y values in 0..1
            public Color[] Colors;
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                var r = GetPixelAdjustedRect();
                for (int s = 0; s < Lines.Count; s++)
                {
                    var pts = Lines[s];
                    for (int i = 0; i + 1 < pts.Count; i++)
                    {
                        var a = new Vector2(r.xMin + r.width * (i + 0.5f) / pts.Count, r.yMin + r.height * pts[i]);
                        var b = new Vector2(r.xMin + r.width * (i + 1.5f) / pts.Count, r.yMin + r.height * pts[i + 1]);
                        var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * 1.5f;
                        int v = vh.currentVertCount; var c = Colors[s % Colors.Length];
                        vh.AddVert(a - n, c, Vector2.zero); vh.AddVert(a + n, c, Vector2.zero); vh.AddVert(b + n, c, Vector2.zero); vh.AddVert(b - n, c, Vector2.zero);
                        vh.AddTriangle(v, v + 1, v + 2); vh.AddTriangle(v, v + 2, v + 3);
                    }
                }
            }
        }

        void BuildLineChart(Bound b, Transform parent)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var series = new List<List<double>>(); var names = new List<string>();
            foreach (var s in Flat(P(b, 1)))
                if (s is Bound sb) { names.Add(S(sb, 0)); series.Add(Numbers(P(sb, 1))); }
                else if (s is List<object> arr) { names.Add(""); series.Add(Numbers(arr)); }
            if (labels.Count == 0 || series.Count == 0) return;
            double max = Math.Max(1e-9, series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            var palette = new[] { Blue, new Color(0.95f, 0.55f, 0.15f), new Color(0.25f, 0.7f, 0.45f), new Color(0.75f, 0.3f, 0.7f) };
            var col = Group("LineChart", parent, false, 2);
            var area = NewRect("Plot", col.transform);
            area.AddComponent<CanvasRenderer>();
            var g = area.AddComponent<LineGraphic>(); g.raycastTarget = false; g.Colors = palette;
            g.Lines = series.Select(sr => sr.Select(v => (float)(v / max)).ToList()).ToList();
            area.AddComponent<LayoutElement>().minHeight = 160;
            var axis = NewRect("Labels", col.transform);
            var h = axis.AddComponent<HorizontalLayoutGroup>(); h.childForceExpandWidth = true; h.childControlWidth = h.childControlHeight = true;
            foreach (var l in labels) Label(l, axis.transform, fontSize - 3).alignment = TextAnchor.UpperCenter;
            if (names.Any(x => x.Length > 0))
            {
                var legend = Group("Legend", col.transform, true, 12);
                for (int k = 0; k < names.Count; k++)
                {
                    var sw = NewRect("Swatch", legend.transform); sw.AddComponent<Image>().color = palette[k % palette.Length];
                    var sle = sw.AddComponent<LayoutElement>(); sle.minWidth = sle.preferredWidth = 12; sle.minHeight = sle.preferredHeight = 12;
                    Label(names[k], legend.transform, fontSize - 3);
                }
            }
        }

        void BuildBarChart(Bound b, Transform parent)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var series = new List<List<double>>();
            var names = new List<string>();
            foreach (var s in Flat(P(b, 1)))
            {
                // Series(category, values) or a bare array of numbers
                if (s is Bound sb) { names.Add(S(sb, 0)); series.Add(Numbers(P(sb, 1))); }
                else if (s is double) { }
            }
            if (P(b, 1) is List<object> rawSeries && rawSeries.Count > 0 && rawSeries.All(x => x is List<object>))
                foreach (var arr in rawSeries) { names.Add(""); series.Add(Numbers(arr)); }
            if (labels.Count == 0 || series.Count == 0) return;
            double max = Math.Max(1e-9, series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            var hv = P(b, 5);
            float height = hv is double hd ? (float)hd : 180f;
            var palette = new[] { Blue, new Color(0.95f, 0.55f, 0.15f), new Color(0.25f, 0.7f, 0.45f), new Color(0.75f, 0.3f, 0.7f) };
            var chart = NewRect("BarChart", parent);
            var row = chart.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10; row.childControlWidth = row.childControlHeight = true; row.childForceExpandHeight = true; row.childForceExpandWidth = true;
            chart.AddComponent<LayoutElement>().minHeight = height + fontSize * 2;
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
        }
    }
}
