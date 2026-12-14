using System;
using System.Collections;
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

        /// <summary>Clears user input and results (fields, $variable changes, tabs, selects, errors). Call it before SetText when a new assistant message replaces the old one. SetText does not guess, because a host may also re-send an edited version of the same message.</summary>
        public void ResetSession()
        {
            runtime.ResetSession();
            tabSelection.Clear(); selectChoice.Clear(); errors.Clear(); liveErrors.Clear();
            lastText = null; // the next SetText parses again even if the text is identical
            if (rootId != null) RequestRebuild();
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
            // A Query with a refresh interval (fourth argument, seconds) calls its tool again when the interval has passed.
            if (refreshAt >= 0 && rebuildAt < 0 && Time.unscaledTime >= refreshAt) { runtime.RefreshQueries(); Rebuild(); }
        }

        float refreshAt = -1;

        /// <summary>
        /// The blocks are laid out by the renderer's own GameObject. A host that did not add a layout group gets a vertical one that fills the width
        /// and grows with the content (put the renderer inside a ScrollRect's content to scroll it). An existing layout group is left alone.
        /// </summary>
        void EnsureLayout()
        {
            if (GetComponent<LayoutGroup>() == null)
            {
                var v = gameObject.AddComponent<VerticalLayoutGroup>();
                v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            }
            if (GetComponent<ContentSizeFitter>() == null)
                gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        void Rebuild()
        {
            rebuildAt = -1;
            EnsureLayout();
            runtime.QueryRefreshSeconds = 0;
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
            tabCounter = 0; buildDepth = 0; touchedFields.Clear(); currentForm = null;
            fieldRules.Clear(); // the FieldInfo components of the previous build are destroyed with it
            try { Build(root, transform); }
            catch (Exception e) { Debug.LogException(e); }
            refreshAt = runtime.QueryRefreshSeconds > 0 && Application.isPlaying ? Time.unscaledTime + (float)Math.Max(1.0, runtime.QueryRefreshSeconds) : -1;
            runtime.PruneFields(touchedFields); // fields that are no longer on screen
            // Errors from editing belong to a field on screen; drop the ones whose field is gone or no longer has rules.
            foreach (var k in liveErrors.Keys.Where(k => !fieldRules.ContainsKey(k)).ToList()) liveErrors.Remove(k);
            // Keep the flat Form map that hosts read in step with the scoped store.
            runtime.Form.Clear();
            foreach (var k in touchedFields)
            {
                var parts = k.Split(new[] { '\u0001' }, 2);
                var v = runtime.Field(parts[0], parts[1]);
                if (v != null) runtime.Form[parts[0].Length == 0 ? parts[1] : parts[0] + "." + parts[1]] = v;
            }
        }

        /// <summary>Name of the Form being built, or null outside a Form. Children of a Form belong to it.</summary>
        string currentForm;
        /// <summary>Validation errors of the last click, by field key ("form\u0001field"); cleared by the next rebuild.</summary>
        readonly Dictionary<string, string> errors = new Dictionary<string, string>();
        /// <summary>Live validation errors, by field key, from editing a field. Survives rebuilds so a rebuild does not hide them.</summary>
        readonly Dictionary<string, string> liveErrors = new Dictionary<string, string>();

        string FKey(string form, string field) => (form ?? "") + "\u0001" + field;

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

        /// <summary>
        /// Maps Stack/Card `align` (cross axis) and `justify` (main axis). Only set when given, so a component without them keeps the default layout.
        /// between, around and evenly add flexible spacers, which only have an effect when the container is wider/taller than its content (a row usually is).
        /// </summary>
        void ApplyAlignment(GameObject go, bool row, string align, string justify)
        {
            if (align.Length == 0 && justify.Length == 0) return;
            var g = go.GetComponent<HorizontalOrVerticalLayoutGroup>();
            int Pos(string v) => v == "center" ? 1 : v == "end" ? 2 : 0;   // start, center, end
            int main = Pos(justify), cross = Pos(align);
            bool stretch = align == "stretch";
            // TextAnchor is laid out row-major: 0..2 upper left/center/right, 3..5 middle, 6..8 lower.
            int col = row ? main : cross, rw = row ? cross : main;
            if (!stretch || justify.Length > 0 || row) g.childAlignment = (TextAnchor)(rw * 3 + col);
            if (stretch) { if (row) g.childForceExpandHeight = true; else g.childForceExpandWidth = true; }
            else if (align.Length > 0) { if (row) g.childForceExpandHeight = false; else g.childForceExpandWidth = false; }
            if (justify == "between" || justify == "around" || justify == "evenly")
            {
                var kids = new List<Transform>();
                foreach (Transform t in go.transform) kids.Add(t);
                if (kids.Count < 2 && justify == "between") return;
                float edge = justify == "between" ? 0f : justify == "around" ? 0.5f : 1f;
                for (int i = kids.Count; i >= 0; i--)
                {
                    bool atEdge = i == 0 || i == kids.Count;
                    float flex = atEdge ? edge : 1f;
                    if (flex <= 0f) continue;
                    var sp = NewRect("Spacer", go.transform);
                    var le = sp.AddComponent<LayoutElement>();
                    if (row) le.flexibleWidth = flex; else le.flexibleHeight = flex;
                    sp.transform.SetSiblingIndex(i);
                }
            }
        }

        // wrap: swap the row's layout group for a flow layout that starts a new line when a child does not fit.
        void UseWrap(GameObject go, float gap)
        {
            var old = go.GetComponent<HorizontalLayoutGroup>();
            var padding = old.padding;
            DestroyImmediate(old);
            var w = go.AddComponent<WrapLayoutGroup>();
            w.spacing = gap; w.padding = padding;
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

        // variant: true = primary. destructive gives a red tint.
        Button MakeButton(string label, Transform parent, bool primary, bool destructive = false)
        {
            var go = NewRect("Button", parent);
            var fill = destructive ? new Color(0.85f, 0.2f, 0.2f) : primary ? Blue : new Color(0.85f, 0.85f, 0.88f);
            go.AddComponent<Image>().color = fill;
            var btn = go.AddComponent<Button>();
            var lt = Label(label, go.transform, fontSize);
            lt.color = primary || destructive ? Color.white : Color.black; lt.alignment = TextAnchor.MiddleCenter;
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
                    var go = Group(n.Name, parent, row, OpenUIRuntime.GapPixels(S(b, card ? 3 : 2)));
                    if (card) { go.AddComponent<Image>().color = S(b, 1) == "clear" ? Color.clear : new Color(0.95f, 0.95f, 0.97f); go.GetComponent<HorizontalOrVerticalLayoutGroup>().padding = new RectOffset(12, 12, 12, 12); }
                    Children(P(b, 0), go.transform);
                    ApplyAlignment(go, row, S(b, card ? 4 : 3), S(b, card ? 5 : 4));
                    if (row && OpenUIRuntime.Truthy(P(b, card ? 6 : 5))) UseWrap(go, OpenUIRuntime.GapPixels(S(b, card ? 3 : 2)));
                    break;
                }
                case "Separator":
                {
                    var go = NewRect("Separator", parent);
                    go.AddComponent<Image>().color = new Color(0.85f, 0.85f, 0.88f);
                    go.AddComponent<LayoutElement>().minHeight = 1;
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
                    var visible = P(b, 3);
                    // Callout(variant, title, description, visible?): hidden while a bound $variable is false; auto-hides 3s after it turns true.
                    if (visible is bool vb && !vb)
                    {
                        // Hidden again: whatever timer was pending for this variable no longer applies.
                        if (n.Arg(3) != null && n.Arg(3).Kind == NodeKind.StateRef) StopAutoHide(n.Arg(3).Name);
                        break;
                    }
                    var go = Group("Callout", parent, false, 2);
                    var kind = S(b, 0);
                    go.AddComponent<Image>().color = kind == "error" ? new Color(1f, 0.88f, 0.88f) : kind == "warning" ? new Color(1f, 0.95f, 0.8f) : kind == "success" ? new Color(0.87f, 0.97f, 0.88f) : kind == "neutral" ? new Color(0.93f, 0.93f, 0.95f) : new Color(0.88f, 0.93f, 1f);
                    go.GetComponent<HorizontalOrVerticalLayoutGroup>().padding = new RectOffset(10, 10, 8, 8);
                    Label(S(b, 1), go.transform, fontSize, FontStyle.Bold);
                    Label(S(b, 2), go.transform, fontSize - 1);
                    if (visible is bool && n.Arg(3) != null && n.Arg(3).Kind == NodeKind.StateRef) StartAutoHide(n.Arg(3).Name);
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
                    var outer = currentForm;
                    currentForm = S(b, 0);
                    Children(P(b, 2), go.transform);
                    Build(P(b, 1), go.transform);
                    currentForm = outer;
                    break;
                }
                case "FormControl":
                {
                    var go = Group("FormControl", parent, false, 2);
                    Build(P(b, 1), go.transform);
                    // The label is added after the input so the field it belongs to is known; sibling order puts it back on top.
                    var labelText = S(b, 0);
                    var input = go.transform.childCount > 0 ? go.transform.GetChild(0) : null;
                    string fieldKey = null, fieldForm = null;
                    if (input && input.GetComponent<InputField>()) { var fc = input.GetComponent<FieldInfo>(); if (fc != null) { fieldKey = fc.key; fieldForm = fc.form; } }
                    var required = fieldKey != null && input.GetComponent<FieldInfo>().required;
                    var lab = Label(required ? labelText + "*" : labelText, go.transform, fontSize - 2, FontStyle.Bold);
                    lab.transform.SetAsFirstSibling();
                    var hint = S(b, 2);
                    string err = fieldKey != null && errors.TryGetValue(fieldKey, out var e1) ? e1 : fieldKey != null && liveErrors.TryGetValue(fieldKey, out var e2) ? e2 : null;
                    if (err != null) { var t = Label("! " + err, go.transform, fontSize - 3); t.color = new Color(0.8f, 0.15f, 0.15f); }
                    else if (hint.Length > 0) Label(hint, go.transform, fontSize - 3).color = Color.gray;
                    break;
                }
                case "TextArea": BuildInput(b, parent, true); break;
                case "Input": BuildInput(b, parent); break;
                case "Select": BuildSelect(b, parent); break;
                case "Table": BuildTable(b, parent); break;
                case "Tabs": BuildTabs(b, parent); break;
                case "BarChart": BuildBarChart(b, parent); break;
                case "LineChart": BuildLineChart(b, parent); break;
                case "AreaChart": BuildLineChart(b, parent, true); break;
                case "HorizontalBarChart": BuildHorizontalBars(b, parent); break;
                case "PieChart": BuildPieChart(b, parent); break;
                default:
                    Label("[" + n.Name + "]", parent, fontSize - 2).color = Color.red; // component not supported yet
                    break;
            }
        }

        void BuildButton(Bound b, Transform parent)
        {
            var variant = S(b, 2);                 // "primary" (also when omitted), "secondary", "tertiary"
            bool primary = variant.Length == 0 || variant == "primary";
            var btn = MakeButton(S(b, 0), parent, primary, S(b, 3) == "destructive");
            var actionNode = b.Node.Arg(1);
            var form = b.Scope != null ? b.Scope.FormName : currentForm; // inside @Each the scope carries the form
            if (form == null) form = currentForm;
            btn.onClick.AddListener(() =>
            {
                // Like the reference: a primary button inside a form validates the form first and does not run when it is invalid.
                if (primary && form != null && !ValidateForm(form)) { RequestRebuild(); return; }
                var scope = form != null ? Scope.Form(form) : b.Scope;
                if (runtime.Run(actionNode, scope, Dispatch, S(b, 0))) RequestRebuild();
            });
        }

        // Validates every field of a form that has rules. Records the errors so the next build shows them.
        bool ValidateForm(string form)
        {
            errors.Clear();
            foreach (var f in fieldRules.Values)
            {
                if (f.form != form || f.rules == null) continue;
                var message = OpenUIRuntime.Validate(f.rules, OpenUIRuntime.ToStr(runtime.Field(form, f.field)));
                if (message != null) errors[FKey(form, f.field)] = message;
            }
            return errors.Count == 0;
        }

        /// <summary>A field on screen: its form, name, validation rules, and how to read its current value.</summary>
        sealed class FieldInfo : MonoBehaviour
        {
            public string form, field, key;
            public Dictionary<string, object> rules;
            public bool required;
        }
        readonly Dictionary<string, FieldInfo> fieldRules = new Dictionary<string, FieldInfo>();

        void Dispatch(OpenUIEvent e)
        {
            OnEvent?.Invoke(e);
            if (e.Type == "continue_conversation")
            {
                OnAssistantMessage?.Invoke(e.Message);
                OnAction?.Invoke(e.Message, e.FormState.ToDictionary(kv => kv.Key, kv => OpenUIRuntime.ToStr(kv.Value)));
            }
            else if (e.Type == "open_url")
            {
                // The URL text comes from the model, so only web links are opened; the host can handle other schemes through OnEvent.
                var url = OpenUIRuntime.ToStr(e.Params);
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) Application.OpenURL(url);
                else Debug.LogWarning("[OpenUI] blocked non-http(s) URL: " + url);
            }
        }

        // Input and TextArea share one implementation; `rows` only makes the box taller.
        void BuildInput(Bound b, Transform parent, bool multiLine = false)
        {
            var go = NewRect("Input", parent);
            go.AddComponent<Image>().color = new Color(0.9f, 0.9f, 0.93f);
            var field = go.AddComponent<InputField>();
            if (!multiLine)
            {
                var type = S(b, 2);
                if (type == "password") field.contentType = InputField.ContentType.Password;
                else if (type == "number") field.contentType = InputField.ContentType.DecimalNumber;
            }
            if (multiLine) field.lineType = InputField.LineType.MultiLineNewline;
            // Input(name, placeholder, type, rules, value) and TextArea(name, placeholder, rows, rules, value): rules is 3 and value is 4 in both.
            const int rulesIndex = 3, valueIndex = 4;
            var ph = Label(S(b, 1), go.transform, fontSize); ph.color = Color.gray; ph.fontStyle = FontStyle.Italic;
            var tx = Label("", go.transform, fontSize);
            if (multiLine) { tx.alignment = TextAnchor.UpperLeft; tx.horizontalOverflow = HorizontalWrapMode.Wrap; }
            foreach (var t in new[] { ph, tx }) { var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(6, 2); r.offsetMax = new Vector2(-6, -2); }
            field.textComponent = tx; field.placeholder = ph;
            float lines = multiLine ? Mathf.Max(2f, (float)OpenUIRuntime.ToNum(P(b, 2))) : 1f;
            go.AddComponent<LayoutElement>().minHeight = fontSize * 1.6f * lines;
            var fname = S(b, 0);
            var form = currentForm;            // captured for the closures below: the field's form never changes
            var key = FKey(form, fname);
            touchedFields.Add(key);
            var rulesNode = b.Node.Arg(rulesIndex);
            var rules = rulesNode != null && rulesNode.Kind == NodeKind.Object
                ? rulesNode.Fields.Where(f => !(P2(b, f.Value) is bool pb && !pb) && P2(b, f.Value) != null).ToDictionary(f => f.Key, f => P2(b, f.Value))
                : null;
            var info = go.AddComponent<FieldInfo>();
            info.form = form; info.field = fname; info.key = key; info.rules = rules; info.required = rules != null && rules.ContainsKey("required");
            fieldRules[key] = info;

            var bound = b.Node.Arg(valueIndex);
            bool isVar = bound != null && bound.Kind == NodeKind.StateRef;
            var current = isVar ? runtime.GetState(bound.Name) : runtime.Field(form, fname) ?? P(b, valueIndex);
            if (current != null) field.SetTextWithoutNotify(OpenUIRuntime.ToStr(current));
            runtime.SetField(form, fname, field.text);
            // Typing only records the value; rebuilding on every keystroke would destroy the field being typed in.
            field.onValueChanged.AddListener(v =>
            {
                runtime.SetField(form, fname, v);
                if (isVar) runtime.State[bound.Name] = v;
                if (rules != null) liveErrors.Remove(key); // a change clears the error, as in the reference
            });
            // Text fields validate when they lose focus.
            if (rules != null) field.onEndEdit.AddListener(v =>
            {
                var message = OpenUIRuntime.Validate(rules, v);
                if (message != null) liveErrors[key] = message; else liveErrors.Remove(key);
                if (isVar || message != null) RequestRebuild(0.25f);
            });
            // Delayed so a click on a button that took the focus away is not destroyed before its pointer-up.
            else if (isVar) field.onEndEdit.AddListener(_ => RequestRebuild(0.25f));
        }

        object P2(Bound b, Node n) => runtime.Eval(n, b.Scope);

        // ponytail: the option list opens below the button inside the renderer's own hierarchy, so it is clipped by a ScrollRect
        // around the renderer; a list that reaches past the bottom edge needs a canvas-level popup.
        void BuildSelect(Bound b, Transform parent)
        {
            var items = Flat(P(b, 1)).Select(o => o is Bound ob ? new[] { S(ob, 0), ob.Node.Items.Count > 1 ? S(ob, 1) : S(ob, 0) } : new[] { OpenUIRuntime.ToStr(o), OpenUIRuntime.ToStr(o) }).ToList();
            var name = S(b, 0);
            var form = currentForm;
            var key = FKey(form, name);
            touchedFields.Add(key);
            var rulesNode = b.Node.Arg(3);
            var rules = rulesNode != null && rulesNode.Kind == NodeKind.Object
                ? rulesNode.Fields.Where(f => !(P2(b, f.Value) is bool pb && !pb) && P2(b, f.Value) != null).ToDictionary(f => f.Key, f => P2(b, f.Value))
                : null;
            // The group carries the field info itself: a plain wrapper rect has no preferred height, so the open list would overlap what follows.
            var box = Group("Select", parent, false, 0);
            var info = box.AddComponent<FieldInfo>();
            info.form = form; info.field = name; info.key = key; info.rules = rules; info.required = rules != null && rules.ContainsKey("required");
            fieldRules[key] = info;

            var bound = b.Node.Arg(4);
            bool isVar = bound != null && bound.Kind == NodeKind.StateRef;
            if (items.Count == 0) { Label(S(b, 2), box.transform, fontSize).color = Color.gray; return; }
            int cur;
            if (isVar) cur = items.FindIndex(i => i[0] == OpenUIRuntime.ToStr(runtime.GetState(bound.Name)));
            else if (runtime.Field(form, name) != null) cur = items.FindIndex(i => i[0] == OpenUIRuntime.ToStr(runtime.Field(form, name)));
            else cur = selectChoice.TryGetValue(key, out var sc) ? sc : -1;
            if (cur < 0) cur = items.FindIndex(i => i[0] == OpenUIRuntime.ToStr(P(b, 4)));
            if (cur < 0) cur = 0;
            runtime.SetField(form, name, items[cur][0]);

            var btn = MakeButton(items[cur][1] + "   v", box.transform, false);
            btn.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var list = Group("Options", box.transform, false, 0);
            list.AddComponent<Image>().color = Color.white;
            list.SetActive(false);
            for (int i = 0; i < items.Count; i++)
            {
                int idx = i;
                var opt = MakeButton(items[i][1], list.transform, false);
                opt.GetComponent<Image>().color = idx == cur ? new Color(0.8f, 0.87f, 1f) : Color.white;
                var t = opt.GetComponentInChildren<Text>(); t.alignment = TextAnchor.MiddleLeft; t.color = Color.black;
                opt.GetComponent<LayoutElement>().preferredWidth = -1; opt.GetComponent<LayoutElement>().flexibleWidth = 1f;
                opt.onClick.AddListener(() =>
                {
                    list.SetActive(false);
                    selectChoice[key] = idx;
                    runtime.SetField(form, name, items[idx][0]);
                    if (isVar) runtime.State[bound.Name] = items[idx][0];
                    if (rules != null) liveErrors.Remove(key);
                    RequestRebuild();
                });
            }
            btn.onClick.AddListener(() => list.SetActive(!list.activeSelf));
        }

        // Drawn as rows of equal-width cells, so a cell that wraps to two lines, or a column shorter than the others, does not shift the rows below it.
        void BuildTable(Bound b, Transform parent)
        {
            var cols = Comps(b, 0).Where(c => c.Node.Name == "Col").ToList();
            if (cols.Count == 0) return;
            var cells = cols.Select(c => Flat(P(c, 1))).ToList();
            int rows = cells.Max(c => c.Count);
            var table = Group("Table", parent, false, 4);
            for (int r = -1; r < rows; r++) // -1 is the header row
            {
                var row = Group(r < 0 ? "Header" : "Row", table.transform, true, 12);
                var rg = row.GetComponent<HorizontalLayoutGroup>();
                rg.childForceExpandWidth = false; rg.childAlignment = TextAnchor.UpperLeft;
                for (int c = 0; c < cols.Count; c++)
                {
                    var text = r < 0 ? S(cols[c], 0) : r < cells[c].Count ? OpenUIRuntime.ToStr(cells[c][r]) : "";
                    var label = Label(text, row.transform, fontSize, r < 0 ? FontStyle.Bold : FontStyle.Normal);
                    var le = label.gameObject.AddComponent<LayoutElement>();
                    le.flexibleWidth = 1; le.preferredWidth = 0; // equal columns; the text wraps inside its cell
                }
                if (r < 0)
                {
                    var line = NewRect("HeaderLine", table.transform);
                    line.AddComponent<Image>().color = new Color(0.85f, 0.85f, 0.88f);
                    line.AddComponent<LayoutElement>().minHeight = 1;
                }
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

        // ---- charts ----
        static readonly Color[] Palette = { Blue, new Color(0.95f, 0.55f, 0.15f), new Color(0.25f, 0.7f, 0.45f), new Color(0.75f, 0.3f, 0.7f), new Color(0.55f, 0.55f, 0.6f) };

        // Negative and non-finite values are drawn as 0 because the charts have no axis below zero.
        static List<double> Numbers(object v) => Flat(v).Select(OpenUIRuntime.ToNum).Select(d => double.IsNaN(d) || double.IsInfinity(d) || d < 0 ? 0 : d).ToList();

        // The second argument of every chart: Series(name, values) calls, or bare arrays of numbers.
        void ReadSeries(object v, List<string> names, List<List<double>> series)
        {
            foreach (var s in (v as List<object>) ?? new List<object>())
            {
                if (s is Bound sb) { names.Add(S(sb, 0)); series.Add(Numbers(P(sb, 1))); }
                else if (s is List<object>) { names.Add(""); series.Add(Numbers(s)); }
            }
        }

        float Height(Bound b, int index, float fallback)
        {
            var h = P(b, index);
            return h is double d && d > 0 && !double.IsInfinity(d) ? Mathf.Clamp((float)d, 40f, 2000f) : fallback;
        }

        void AxisLabels(Transform parent, List<string> labels, int size)
        {
            var axis = NewRect("Labels", parent);
            var h = axis.AddComponent<HorizontalLayoutGroup>(); h.childForceExpandWidth = true; h.childControlWidth = h.childControlHeight = true;
            foreach (var l in labels) Label(l, axis.transform, size).alignment = TextAnchor.UpperCenter;
        }

        void Legend(Transform parent, List<string> names)
        {
            if (!names.Any(x => x.Length > 0)) return;
            var legend = Group("Legend", parent, true, 12);
            for (int k = 0; k < names.Count; k++)
            {
                if (names[k].Length == 0) continue;
                var sw = NewRect("Swatch", legend.transform); sw.AddComponent<Image>().color = Palette[k % Palette.Length];
                var sle = sw.AddComponent<LayoutElement>(); sle.minWidth = sle.preferredWidth = 12; sle.minHeight = sle.preferredHeight = 12;
                Label(names[k], legend.transform, fontSize - 3);
            }
        }

        // A filled shape per series, drawn from points normalised to the rect. `fill` closes the shape down to the baseline.
        // A Graphic draws through a CanvasRenderer on its own object. RequireComponent adds it whoever creates the object.
        [RequireComponent(typeof(CanvasRenderer))]
        sealed class LineGraphic : MaskableGraphic
        {
            public List<List<float>> Lines = new List<List<float>>(); // y values in 0..1
            public Color[] Colors;
            public bool Fill;
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                var r = GetPixelAdjustedRect();
                for (int s = 0; s < Lines.Count; s++)
                {
                    var pts = Lines[s];
                    if (pts.Count == 0) continue;
                    var c = Colors[s % Colors.Length];
                    if (Fill)
                    {
                        c.a = 0.35f;
                        int first = vh.currentVertCount;
                        vh.AddVert(new Vector2(r.xMin, r.yMin), c, Vector2.zero);
                        for (int i = 0; i < pts.Count; i++) vh.AddVert(new Vector2(r.xMin + r.width * (i + 0.5f) / pts.Count, r.yMin + r.height * pts[i]), c, Vector2.zero);
                        vh.AddVert(new Vector2(r.xMax, r.yMin), c, Vector2.zero);
                        for (int i = 0; i < pts.Count; i++) vh.AddTriangle(first, first + 1 + i, first + 2 + i);
                        c.a = 1f;
                    }
                    for (int i = 0; i + 1 < pts.Count; i++)
                    {
                        var a = new Vector2(r.xMin + r.width * (i + 0.5f) / pts.Count, r.yMin + r.height * pts[i]);
                        var b = new Vector2(r.xMin + r.width * (i + 1.5f) / pts.Count, r.yMin + r.height * pts[i + 1]);
                        var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * 1.5f;
                        int v = vh.currentVertCount;
                        vh.AddVert(a - n, c, Vector2.zero); vh.AddVert(a + n, c, Vector2.zero); vh.AddVert(b + n, c, Vector2.zero); vh.AddVert(b - n, c, Vector2.zero);
                        vh.AddTriangle(v, v + 1, v + 2); vh.AddTriangle(v, v + 2, v + 3);
                    }
                }
            }
        }

        // LineChart(labels, series, variant?, xLabel?, yLabel?, height?) and AreaChart with the same shape.
        void BuildLineChart(Bound b, Transform parent, bool area = false)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var series = new List<List<double>>(); var names = new List<string>();
            ReadSeries(P(b, 1), names, series);
            if (labels.Count == 0 || series.Count == 0) return;
            double max = Math.Max(1e-9, series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            var col = Group(area ? "AreaChart" : "LineChart", parent, false, 2);
            var plot = NewRect("Plot", col.transform);
            plot.AddComponent<CanvasRenderer>();
            var g = plot.AddComponent<LineGraphic>(); g.raycastTarget = false; g.Colors = Palette; g.Fill = area;
            g.Lines = series.Select(sr => sr.Select(v => (float)(v / max)).ToList()).ToList();
            plot.AddComponent<LayoutElement>().minHeight = Height(b, 5, 160);
            AxisLabels(col.transform, labels, fontSize - 3);
            Legend(col.transform, names);
        }

        void BuildBarChart(Bound b, Transform parent)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var series = new List<List<double>>(); var names = new List<string>();
            ReadSeries(P(b, 1), names, series);
            if (labels.Count == 0 || series.Count == 0) return;
            bool stacked = S(b, 2) == "stacked";
            var totals = labels.Select((_, i) => series.Sum(sr => i < sr.Count ? sr[i] : 0)).ToList();
            double max = Math.Max(1e-9, stacked ? totals.Max() : series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            float height = Height(b, 5, 120);
            // The chart is a column: bars, axis labels, then its own legend, so it stays one block wherever it is placed.
            var wrap = Group("BarChart", parent, false, 4);
            var chart = NewRect("Plot", wrap.transform);
            var row = chart.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10; row.childControlWidth = row.childControlHeight = true; row.childForceExpandHeight = true; row.childForceExpandWidth = true;
            chart.AddComponent<LayoutElement>().minHeight = height + fontSize * 2;
            for (int i = 0; i < labels.Count; i++)
            {
                var col = NewRect("Group", chart.transform);
                var v = col.AddComponent<VerticalLayoutGroup>(); v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false; v.childForceExpandWidth = true;
                var bars = NewRect("Bars", col.transform);
                var h = bars.AddComponent<HorizontalLayoutGroup>(); h.childAlignment = TextAnchor.LowerCenter; h.spacing = 2;
                h.childControlWidth = h.childControlHeight = false; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
                bars.AddComponent<LayoutElement>().minHeight = height;
                for (int k = 0; k < series.Count; k++)
                {
                    double val = i < series[k].Count ? series[k][i] : 0;
                    var bar = NewRect("Bar", bars.transform);
                    bar.AddComponent<Image>().color = Palette[k % Palette.Length];
                    if (stacked)
                    {
                        // Stack upwards: the bar sits on the sum of the series below it.
                        double below = 0; for (int m = 0; m < k; m++) below += i < series[m].Count ? series[m][i] : 0;
                        var rt = bar.GetComponent<RectTransform>();
                        rt.sizeDelta = new Vector2(36, (float)(val / max) * height);
                        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.pivot = new Vector2(0.5f, 0);
                        rt.anchoredPosition = new Vector2(0, (float)(below / max) * height);
                    }
                    else bar.GetComponent<RectTransform>().sizeDelta = new Vector2(24, Mathf.Max(1f, (float)(val / max) * height));
                }
                var lt = Label(labels[i], col.transform, fontSize - 3); lt.alignment = TextAnchor.UpperCenter;
            }
            Legend(wrap.transform, names);
        }

        // HorizontalBarChart(labels, series, variant?, xLabel?, yLabel?): one row per label, bars growing to the right.
        void BuildHorizontalBars(Bound b, Transform parent)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var series = new List<List<double>>(); var names = new List<string>();
            ReadSeries(P(b, 1), names, series);
            if (labels.Count == 0 || series.Count == 0) return;
            bool stacked = S(b, 2) == "stacked";
            var totals = labels.Select((_, i) => series.Sum(sr => i < sr.Count ? sr[i] : 0)).ToList();
            double max = Math.Max(1e-9, stacked ? totals.Max() : series.SelectMany(x => x).DefaultIfEmpty(0).Max());
            float rowHeight = 22f;
            var chart = Group("HorizontalBarChart", parent, false, 4);
            var grid = NewRect("Rows", chart.transform);
            var rows = grid.AddComponent<VerticalLayoutGroup>(); rows.spacing = 6; rows.childControlWidth = rows.childControlHeight = true; rows.childForceExpandHeight = false;
            for (int i = 0; i < labels.Count; i++)
            {
                var line = NewRect("Row", grid.transform);
                var lr = line.AddComponent<HorizontalLayoutGroup>(); lr.spacing = 8; lr.childControlHeight = true; lr.childForceExpandHeight = false;
                var lt = Label(labels[i], line.transform, fontSize - 3); lt.alignment = TextAnchor.MiddleLeft;
                lt.rectTransform.sizeDelta = new Vector2(110, rowHeight);
                var track = NewRect("Track", line.transform);
                var tr = track.AddComponent<HorizontalLayoutGroup>(); tr.spacing = 2; tr.childAlignment = TextAnchor.MiddleLeft; tr.childControlWidth = tr.childControlHeight = false; tr.childForceExpandWidth = false;
                track.AddComponent<LayoutElement>().minHeight = rowHeight;
                float width = 420f;
                for (int k = 0; k < series.Count; k++)
                {
                    double val = i < series[k].Count ? series[k][i] : 0;
                    var bar = NewRect("Bar", track.transform);
                    bar.AddComponent<Image>().color = Palette[k % Palette.Length];
                    bar.GetComponent<RectTransform>().sizeDelta = new Vector2(Mathf.Max(1f, (float)(val / max) * width), rowHeight);
                }
                var valText = Label(OpenUIRuntime.ToStr(totals[i]), line.transform, fontSize - 4); valText.alignment = TextAnchor.MiddleLeft;
            }
            Legend(chart.transform, names);
        }

        // One wedge of a pie, or one ring segment for a donut. Built from triangles so it needs no sprite.
        [RequireComponent(typeof(CanvasRenderer))]
        sealed class WedgeGraphic : MaskableGraphic
        {
            public float FromDegrees, ToDegrees;   // clockwise from the top
            public float InnerRadius;              // as a fraction of the radius: 0 for a pie, > 0 for a donut ring
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                var r = GetPixelAdjustedRect(); var c = r.center; float radius = Mathf.Min(r.width, r.height) * 0.5f;
                float sweep = ToDegrees - FromDegrees;
                if (sweep <= 0f || radius <= 0f) return;
                int steps = Mathf.Max(1, Mathf.CeilToInt(48f * sweep / 360f));
                for (int s = 0; s < steps; s++)
                {
                    float a0 = Mathf.Deg2Rad * (FromDegrees + sweep * s / steps), a1 = Mathf.Deg2Rad * (FromDegrees + sweep * (s + 1) / steps);
                    int v = vh.currentVertCount; var col = color;
                    Vector2 P(float ang, float rad) => c + new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * rad;
                    if (InnerRadius <= 0f)
                    {
                        vh.AddVert(c, col, Vector2.zero); vh.AddVert(P(a0, radius), col, Vector2.zero); vh.AddVert(P(a1, radius), col, Vector2.zero);
                        vh.AddTriangle(v, v + 1, v + 2);
                    }
                    else
                    {
                        vh.AddVert(P(a0, radius), col, Vector2.zero); vh.AddVert(P(a1, radius), col, Vector2.zero);
                        vh.AddVert(P(a1, radius * InnerRadius), col, Vector2.zero); vh.AddVert(P(a0, radius * InnerRadius), col, Vector2.zero);
                        vh.AddTriangle(v, v + 1, v + 2); vh.AddTriangle(v, v + 2, v + 3);
                    }
                }
            }
        }

        // PieChart(labels, values, variant?, appearance?): one wedge per value; "donut" draws a ring.
        void BuildPieChart(Bound b, Transform parent)
        {
            var labels = Flat(P(b, 0)).Select(OpenUIRuntime.ToStr).ToList();
            var values = Flat(P(b, 1)).Select(OpenUIRuntime.ToNum).Select(d => double.IsNaN(d) || double.IsInfinity(d) || d < 0 ? 0 : d).ToList();
            if (labels.Count == 0 || values.Count == 0 || values.All(v => v <= 0)) return;
            bool donut = S(b, 2) == "donut";
            const float size = 150f;
            double total = values.Sum();
            var body = Group("PieChart", parent, true, 16);
            var pie = NewRect("Pie", body.transform);
            var pieLe = pie.AddComponent<LayoutElement>(); pieLe.minWidth = pieLe.preferredWidth = size; pieLe.minHeight = pieLe.preferredHeight = size;
            pieLe.flexibleWidth = pieLe.flexibleHeight = 0;
            float turn = 0f; // degrees already used, clockwise from the top
            for (int i = 0; i < labels.Count && i < values.Count; i++)
            {
                if (values[i] <= 0) continue;
                float share = (float)(values[i] / total);
                var slice = NewRect("Slice", pie.transform);
                var srt = slice.GetComponent<RectTransform>();
                srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = srt.offsetMax = Vector2.zero;
                var g = slice.AddComponent<WedgeGraphic>(); g.color = Palette[i % Palette.Length]; g.raycastTarget = false;
                g.FromDegrees = turn; g.ToDegrees = turn + share * 360f; g.InnerRadius = donut ? 0.56f : 0f;
                turn += share * 360f;
            }
            var legend = Group("Legend", body.transform, false, 3);
            for (int i = 0; i < labels.Count && i < values.Count; i++)
            {
                var entry = Group("Entry", legend.transform, true, 6);
                var sw = NewRect("Swatch", entry.transform); sw.AddComponent<Image>().color = Palette[i % Palette.Length];
                var sle = sw.AddComponent<LayoutElement>(); sle.minWidth = sle.preferredWidth = 10; sle.minHeight = sle.preferredHeight = 10;
                Label(labels[i] + "   " + Mathf.RoundToInt((float)(values[i] / total) * 100) + "%", entry.transform, fontSize - 3);
            }
        }

        // One auto-hide timer per $variable. The UI is rebuilt many times while a callout is visible (every streamed chunk), so the
        // timer must start once per false -> true change, not once per build; a new change replaces the pending timer.
        readonly Dictionary<string, Coroutine> autoHideTimers = new Dictionary<string, Coroutine>();

        void StartAutoHide(string stateName)
        {
            if (autoHideTimers.ContainsKey(stateName)) return;
            if (!Application.isPlaying) return; // edit-mode tests have no frame loop; the callout then stays until the variable changes
            autoHideTimers[stateName] = StartCoroutine(AutoHide(stateName, 3f));
        }

        void StopAutoHide(string stateName)
        {
            if (!autoHideTimers.TryGetValue(stateName, out var timer)) return;
            StopCoroutine(timer);
            autoHideTimers.Remove(stateName);
        }

        IEnumerator AutoHide(string stateName, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            autoHideTimers.Remove(stateName);
            if (runtime.GetState(stateName) is bool v && v) { runtime.State[stateName] = false; RequestRebuild(); }
        }
    }
}
