using System;
using System.Collections.Generic;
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

        string lastText;

        public void SetText(string text)
        {
            if (text == lastText) return;
            lastText = text;
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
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
                        btn.onClick.AddListener(() => OnAssistantMessage?.Invoke(msg));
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
                    go.AddComponent<Image>().color = Color.white;
                    var field = go.AddComponent<InputField>();
                    var ph = Label(Text(n.Arg(1), defs), go.transform, fontSize); ph.color = Color.gray; ph.fontStyle = FontStyle.Italic;
                    var tx = Label("", go.transform, fontSize);
                    foreach (var t in new[] { ph, tx }) { var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(6, 2); r.offsetMax = new Vector2(-6, -2); }
                    field.textComponent = tx; field.placeholder = ph;
                    go.AddComponent<LayoutElement>().minHeight = fontSize * 2f;
                    break;
                }
                case "Table":
                    BuildTable(n, defs, parent);
                    break;
                default:
                    Label("[" + n.Name + "]", parent, fontSize - 2).color = Color.red; // component not supported yet
                    break;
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
