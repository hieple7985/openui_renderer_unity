using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace OpenUI.Tests
{
    public class OpenUIRendererTests
    {
        GameObject go;
        OpenUIRenderer r;
        OpenUIEvent last;
        readonly List<OpenUIEvent> events = new List<OpenUIEvent>();

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("R", typeof(RectTransform));
            r = go.AddComponent<OpenUIRenderer>();
            r.OnEvent += e => { last = e; events.Add(e); };
            last = null; events.Clear();
        }

        [TearDown]
        public void TearDown() { Object.DestroyImmediate(go); }

        Text Find(string startsWith) => go.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text.StartsWith(startsWith));
        Button Btn(string label) => go.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>() && b.GetComponentInChildren<Text>().text.StartsWith(label));
        void Click(string label) => Btn(label).onClick.Invoke();
        // Opens a Select and presses one of its options.
        void Choose(string option)
        {
            SelectTrigger().onClick.Invoke();
            Click(option);
        }
        string AllText() => string.Join(" | ", go.GetComponentsInChildren<Text>(true).Select(t => t.text));
        void Stream(string s) { for (int n = 0; n < s.Length; n += 11) r.SetText(s.Substring(0, n)); r.SetText(s, true); }

        const string FormSample =
            "root = Stack([note, form, err, ok])\n" +
            "$title = \"\"\n" +
            "res = Mutation(\"save\", {title: $title})\n" +
            "form = Form(\"create\", Buttons([send, later]), [FormControl(\"Title\", Input(\"title\", \"Type a title\", \"text\", {required: true, minLength: 3}, $title))])\n" +
            "send = Button(\"Create\", Action([@Run(res), @Reset($title)]), \"primary\")\n" +
            "later = Button(\"Later\", @ToAssistant(\"later\"), \"secondary\")\n" +
            "err = res.status == \"error\" ? Callout(\"error\", \"Could not create\", res.error) : null\n" +
            "ok = res.status == \"success\" ? Callout(\"success\", \"Created\", \"Done.\") : null\n" +
            "note = Button(\"Tell me more\")\n";

        const string QuerySample =
            "root = Stack([filter, total, table])\n" +
            "$region = \"EMEA\"\n" +
            "data = Query(\"revenue\", {region: $region}, {rows: []})\n" +
            "filter = FormControl(\"Region\", Select(\"region\", [SelectItem(\"EMEA\", \"EMEA\"), SelectItem(\"APAC\", \"APAC\"), SelectItem(\"AMER\", \"AMER\")], null, null, $region))\n" +
            "total = TextContent(\"Total for \" + $region + \": \" + @Sum(data.rows.amount) + \" across \" + @Count(data.rows) + \" rows\")\n" +
            "table = Table([Col(\"Quarter\", data.rows.quarter), Col(\"Revenue\", data.rows.amount)])\n";

        // The Select trigger is the button inside a "Select" group whose label ends with the dropdown mark.
        Button SelectTrigger() => go.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>().text.EndsWith("v") && b.transform.parent.name == "Select");

        [Test]
        public void SampleStreamsAndRendersEveryComponent()
        {
            Stream(OpenUIDemo.DefaultSample);
            Assert.IsNotNull(Find("Showing last 7 days, total sales 20"), AllText());
            Assert.IsNull(Find("["), "no unsupported-component placeholder expected: " + AllText());
        }

        // D-01: every control the demo asks the viewer to use is inside the visible panel without scrolling.
        // Built through OpenUIDemo so the panel, its scroll view and its 1280x720 scaler are the real ones.
        [Test]
        public void DemoControlsAreInsideTheVisiblePanel()
        {
            var demoGo = new GameObject("Demo");
            var demo = demoGo.AddComponent<OpenUIDemo>();
            try
            {
                var start = typeof(OpenUIDemo).GetMethod("Start", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                start.Invoke(demo, null);
                var canvas = Object.FindObjectOfType<Canvas>();
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; // 1 canvas unit = 1 pixel of the 640x720 panel
                var viewport = canvas.transform.Find("Panel").GetComponent<RectTransform>();
                var content = viewport.Find("Content").GetComponent<RectTransform>();
                var renderer = content.Find("Renderer").GetComponent<OpenUIRenderer>();
                renderer.SetText(OpenUIDemo.DefaultSample, true);
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate(content);

                float visibleHeight = viewport.rect.height;
                // Content is anchored to the top of the viewport, so a block's bottom must not be below -visibleHeight.
                var report = "viewport height " + visibleHeight.ToString("F0") + ", content height " + content.rect.height.ToString("F0") + "\n";
                foreach (Transform block in renderer.transform.GetChild(0))
                {
                    var corners = new Vector3[4];
                    ((RectTransform)block).GetWorldCorners(corners);
                    float bottom = content.InverseTransformPoint(corners[0]).y, top = content.InverseTransformPoint(corners[1]).y;
                    bool inside = bottom > -visibleHeight + 1f;
                    report += block.name + "  top=" + top.ToString("F0") + "  bottom=" + bottom.ToString("F0") + (inside ? "" : "   <-- BELOW THE VISIBLE PANEL") + "\n";
                    Assert.IsTrue(inside, "a block of the sample cannot be seen without scrolling:\n" + report);
                }
                var texts = renderer.GetComponentsInChildren<Text>(true).Select(t => t.text).ToList();
                Assert.IsTrue(texts.Any(t => t.EndsWith("v")), "the Select trigger is on screen:\n" + report);
                Assert.IsTrue(texts.Any(t => t == "Save report"), "the primary button is on screen:\n" + report);
            }
            finally { Object.DestroyImmediate(demoGo); }
        }

        [Test]
        public void DemoSelectChangesTheSummary()
        {
            Stream(OpenUIDemo.DefaultSample);
            SelectTrigger().onClick.Invoke();
            Click("30 days");
            Assert.IsNotNull(Find("Showing last 30 days, total sales 80"), AllText());
        }

        [Test]
        public void DemoSaveShowsTheSuccessCalloutAndClearsTheField()
        {
            int calls = 0;
            r.ToolProvider = (tool, args) => { calls++; Assert.AreEqual("save_report", tool); return new Dictionary<string, object> { { "id", 1042.0 } }; };
            Stream(OpenUIDemo.DefaultSample);
            var field = go.GetComponentInChildren<InputField>(true);
            field.text = "Q4 review";
            Click("Save report");
            Assert.AreEqual(1, calls, "the mutation ran");
            Assert.IsNotNull(Find("Report #1042 created."), AllText());
            Assert.AreEqual("", go.GetComponentInChildren<InputField>(true).text, "@Reset cleared the field");
        }

        [Test]
        public void DemoSaveShowsTheErrorCalloutWhenTheToolFails()
        {
            r.ToolProvider = (tool, args) => { throw new System.Exception("The report title must have at least 4 characters."); };
            Stream(OpenUIDemo.DefaultSample);
            go.GetComponentInChildren<InputField>(true).text = "abc"; // passes minLength 3, fails in the tool
            Click("Save report");
            Assert.IsNotNull(Find("Could not save"), AllText());
            Assert.IsNotNull(Find("The report title must have at least 4 characters."), AllText());
            Assert.AreEqual("abc", go.GetComponentInChildren<InputField>(true).text, "the field is kept so it can be corrected");
        }

        [Test]
        public void SelectBoundToAVariableRefetchesTheQuery()
        {
            var asked = new List<string>();
            r.ToolProvider = (tool, args) =>
            {
                var region = OpenUIRuntime.ToStr(args["region"]); asked.Add(region);
                var rows = new List<object>();
                for (int i = 1; i <= (region == "EMEA" ? 2 : 3); i++) rows.Add(new Dictionary<string, object> { { "quarter", "Q" + i }, { "amount", (double)(i * 10) } });
                return new Dictionary<string, object> { { "rows", rows } };
            };
            Stream(QuerySample);
            Assert.IsNotNull(Find("Total for EMEA: 30 across 2 rows"), AllText());
            SelectTrigger().onClick.Invoke();
            Click("AMER");
            Assert.IsNotNull(Find("Total for AMER: 60 across 3 rows"), AllText());
            Assert.AreEqual(new[] { "EMEA", "AMER" }, asked, "one fetch per argument value");
            Assert.IsNotNull(Find("Q3"), "the table shows the new rows");
        }

        [Test]
        public void SelectUpdatesTheExpressionsThatReadTheVariable()
        {
            // No tool is given, so the Query stays at its default; the Select still drives the expressions that read $region.
            r.SetText(
                "root = Stack([filter, total])\n" +
                "$region = \"EMEA\"\n" +
                "filter = FormControl(\"Region\", Select(\"region\", [SelectItem(\"EMEA\", \"EMEA\"), SelectItem(\"APAC\", \"APAC\")], null, null, $region))\n" +
                "total = TextContent(\"Total for \" + $region + \": \" + ($region == \"APAC\" ? 60 : 30))\n", true);
            Assert.IsNotNull(Find("Total for EMEA: 30"), AllText());
            Choose("APAC");
            Assert.IsNotNull(Find("Total for APAC: 60"), AllText());
        }

        [Test]
        public void ToAssistantCarriesFormNameAndState()
        {
            Stream(FormSample);
            go.GetComponentInChildren<InputField>(true).text = "hello";
            Click("Later");
            Assert.AreEqual("continue_conversation", last.Type);
            Assert.AreEqual("later", last.Message);
            Assert.AreEqual("hello", OpenUIRuntime.ToStr(last.FormState["title"]), "the form's field value at the time of the click");
            Assert.AreEqual("create", last.FormName);
        }

        [Test]
        public void ResetRestoresDefaults()
        {
            Stream(OpenUIDemo.DefaultSample);
            SelectTrigger().onClick.Invoke();
            Click("30 days");
            Assert.IsNotNull(Find("Showing last 30 days"), AllText());
            Click("Start over");
            Assert.IsNotNull(Find("Showing last 7 days"), AllText());
        }

        [Test]
        public void ResetSessionClearsFieldsAndVariablesForANewAnswer()
        {
            Stream(OpenUIDemo.DefaultSample);
            Choose("30 days");
            Assert.IsNotNull(Find("Showing last 30 days"), AllText());
            r.ResetSession();
            r.SetText(OpenUIDemo.DefaultSample, true);
            Assert.IsNotNull(Find("Showing last 7 days"), AllText());
        }

        // An open Select pushes the content below it down instead of being drawn over it.
        [Test]
        public void OpenSelectDoesNotOverlapTheNextBlock()
        {
            var canvasGo = new GameObject("C", typeof(Canvas));
            go.transform.SetParent(canvasGo.transform, false);
            try
            {
                ((RectTransform)go.transform).sizeDelta = new Vector2(400, 600);
                r.SetText(
                    "root = Stack([sel, after])\n" +
                    "sel = Select(\"d\", [SelectItem(\"a\", \"Alpha\"), SelectItem(\"b\", \"Beta\"), SelectItem(\"c\", \"Gamma\")])\n" +
                    "after = TextContent(\"After the select\")\n", true);
                SelectTrigger().onClick.Invoke();
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
                var options = go.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "Options");
                var after = Find("After the select").rectTransform;
                var oc = new Vector3[4]; var ac = new Vector3[4];
                options.GetWorldCorners(oc); after.GetWorldCorners(ac);
                Assert.IsTrue(oc[0].y >= ac[1].y - 0.5f, "options bottom " + oc[0].y + " is below the top of the next text " + ac[1].y);
            }
            finally { go.transform.SetParent(null, false); Object.DestroyImmediate(canvasGo); }
        }

        // Stack justify: the main axis of a row is placed at the start, the end, or spread between the children.
        [Test]
        public void RowJustifyPlacesChildrenAlongTheRow()
        {
            var canvasGo = new GameObject("C", typeof(Canvas));
            go.transform.SetParent(canvasGo.transform, false);
            try
            {
                ((RectTransform)go.transform).sizeDelta = new Vector2(400, 600);
                float LeftOf(string justify, string text, out float rightOfLast)
                {
                    r.SetText("root = Stack([TextContent(\"AAA\"), TextContent(\"BBB\")], \"row\", \"m\", \"start\", \"" + justify + "\")\n", true);
                    Canvas.ForceUpdateCanvases();
                    for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
                    var root = (RectTransform)go.transform;
                    var c = new Vector3[4];
                    Find("BBB").rectTransform.GetWorldCorners(c);
                    rightOfLast = root.InverseTransformPoint(c[2]).x - root.rect.xMin;
                    Find(text).rectTransform.GetWorldCorners(c);
                    return root.InverseTransformPoint(c[0]).x - root.rect.xMin;
                }
                float right;
                float startLeft = LeftOf("start", "AAA", out right);
                float pairWidth = right;
                Assert.Less(pairWidth, 390f, "the pair is narrower than the row, so there is room to move it");
                float endLeft = LeftOf("end", "AAA", out right);
                Assert.AreEqual(400f - pairWidth, endLeft, 1f, "end moves the pair to the right edge");
                Assert.AreEqual(400f, right, 1f);
                float betweenLeft = LeftOf("between", "AAA", out right);
                Assert.AreEqual(startLeft, betweenLeft, 1f, "between keeps the first child at the start");
                Assert.AreEqual(400f, right, 1f, "between puts the last child at the end");
            }
            finally { go.transform.SetParent(null, false); Object.DestroyImmediate(canvasGo); }
        }

        // Cells of one row sit at the same height even when a column is shorter or a cell wraps.
        [Test]
        public void TableRowsStayAlignedWithUnequalColumns()
        {
            var canvasGo = new GameObject("C", typeof(Canvas));
            go.transform.SetParent(canvasGo.transform, false);
            try
            {
                ((RectTransform)go.transform).sizeDelta = new Vector2(300, 600);
                r.SetText(
                    "root = Table([Col(\"Name\", [\"a very long first cell that has to wrap onto a second and third line inside its column\", \"second\"]), Col(\"Value\", [\"1\"])])\n", true);
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
                float Top(string text) { var c = new Vector3[4]; Find(text).rectTransform.GetWorldCorners(c); return c[1].y; }
                Assert.AreEqual(Top("a very long"), Top("1"), 0.5f, "the first row's cells share one top edge");
                Assert.Less(Top("second"), Top("a very long"), "the second row is below the first");
                Assert.IsNotNull(Find("Value"), "header drawn");
            }
            finally { go.transform.SetParent(null, false); Object.DestroyImmediate(canvasGo); }
        }

        [Test]
        public void RowWrapStartsANewLineWhenChildrenDoNotFit()
        {
            var canvasGo = new GameObject("C", typeof(Canvas));
            go.transform.SetParent(canvasGo.transform, false);
            try
            {
                ((RectTransform)go.transform).sizeDelta = new Vector2(150, 600);
                string kids = string.Join(", ", Enumerable.Range(1, 6).Select(i => "Tag(\"item" + i + "\")"));
                float TopOf(string text) { var c = new Vector3[4]; Find(text).rectTransform.GetWorldCorners(c); return c[1].y; }
                r.SetText("root = Stack([" + kids + "], \"row\", \"s\", \"start\", \"start\", true)\n", true);
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
                Assert.AreEqual(TopOf("item1"), TopOf("item2"), 0.5f, "the first two share a line");
                Assert.Less(TopOf("item6"), TopOf("item1") - 1f, "the last one wrapped below the first line");
                r.SetText("root = Stack([" + kids + "], \"row\", \"s\")\n", true); // without wrap: one line
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 3; i++) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)go.transform);
                Assert.AreEqual(TopOf("item1"), TopOf("item6"), 0.5f, "no wrap, one line");
            }
            finally { go.transform.SetParent(null, false); Object.DestroyImmediate(canvasGo); }
        }

        [Test]
        public void TabSelectionSurvivesRebuilds()
        {
            r.SetText(
                "root = Stack([tabs])\n" +
                "tabs = Tabs([TabItem(\"a\", \"Overview\", [TextContent(\"Everything is on track.\")]), TabItem(\"b\", \"Risks\", [TextContent(\"APAC churn is rising.\")])])\n", true);
            Click("Risks");
            r.SetText(
                "root = Stack([tabs, extra])\n" +
                "tabs = Tabs([TabItem(\"a\", \"Overview\", [TextContent(\"Everything is on track.\")]), TabItem(\"b\", \"Risks\", [TextContent(\"APAC churn is rising.\")])])\n" +
                "extra = TextContent(\"x\")\n", true);
            Assert.IsTrue(Find("APAC churn is rising.").gameObject.activeInHierarchy);
            Assert.IsFalse(Find("Everything is on track.").gameObject.activeInHierarchy);
        }

        [Test]
        public void SelfReferencingComponentDoesNotOverflowTheStack()
        {
            r.SetText("root = Stack([root])\n", true);
            Assert.Pass();
        }

        [Test]
        public void NonWebUrlsAreNotOpened()
        {
            r.SetText("root = Button(\"Open\", @OpenUrl(\"file:///etc/passwd\"))\n", true);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("blocked non-http"));
            Click("Open");
            Assert.AreEqual("open_url", last.Type); // still reported to the host
        }

        [Test]
        public void ToolProviderFeedsQueries()
        {
            r.ToolProvider = (tool, args) => new Dictionary<string, object> { { "rows", new List<object> { 1.0, 2.0, 3.0 } } };
            r.SetText("root = TextContent(\"n=\" + @Count(usage.rows))\nusage = Query(\"get\", {}, {rows: []})\n", true);
            Assert.IsNotNull(Find("n=3"), AllText());
        }

        // ---- spec gaps ----

        [Test]
        public void ButtonWithoutActionSendsItsLabel()
        {
            Stream(FormSample);
            Click("Tell me more");
            Assert.AreEqual("continue_conversation", last.Type);
            Assert.AreEqual("Tell me more", last.Message, "the message is the label");
            Assert.AreEqual(0, ((Dictionary<string, object>)last.Params).Count, "params is empty");
            Assert.IsNull(last.FormName, "the button is outside any form");
        }

        [Test]
        public void RequiredFieldBlocksThePrimaryButton()
        {
            Stream(FormSample);
            Click("Create");
            Assert.IsNull(last, "the action must not run");
            Assert.IsNotNull(Find("! This field is required"), AllText());
            Assert.IsNotNull(Find("Title*"), "the label shows the required marker");
        }

        [Test]
        public void SecondaryButtonSkipsValidation()
        {
            Stream(FormSample);
            Click("Later");
            Assert.AreEqual("later", last.Message);
        }

        [Test]
        public void TypingClearsTheErrorAndAValuePasses()
        {
            int saved = 0;
            r.ToolProvider = (tool, args) => { saved++; return new Dictionary<string, object> { { "id", 1.0 } }; };
            Stream(FormSample);
            Click("Create");
            Assert.IsNotNull(Find("! This field is required"), AllText());
            var field = go.GetComponentInChildren<InputField>(true);
            field.text = "ab";                       // change clears the error
            Click("Create");
            Assert.AreEqual(0, saved, "too short: minLength is 3, the mutation must not run");
            Assert.IsNotNull(Find("! Must be at least 3 characters"), AllText());
            field.text = "A title";
            Click("Create");
            Assert.AreEqual(1, saved, "the mutation ran once");
            Assert.AreEqual(0, events.Count, "the plan has no event step");
            Assert.IsNotNull(Find("Created"), AllText());
            Assert.IsNull(Find("! "), "no error left");
        }

        [Test]
        public void FailedMutationShowsTheErrorCallout()
        {
            r.ToolProvider = (tool, args) => { throw new System.Exception("backend down"); };
            Stream(FormSample);
            var field = go.GetComponentInChildren<InputField>(true);
            field.text = "A title";
            Click("Create");
            Assert.IsNotNull(Find("Could not create"), AllText());
            Assert.IsNotNull(Find("backend down"), AllText());
            // The field is kept: the step after the failed mutation did not run.
            Assert.AreEqual("A title", go.GetComponentInChildren<InputField>(true).text);
        }

        [Test]
        public void TwoFormsKeepTheirOwnValues()
        {
            r.SetText(
                "root = Stack([fa, fb])\n" +
                "fa = Form(\"a\", Buttons([ga]), [FormControl(\"Q\", Input(\"q\"))])\n" +
                "fb = Form(\"b\", Buttons([gb]), [FormControl(\"Q\", Input(\"q\"))])\n" +
                "ga = Button(\"Go A\", @ToAssistant(\"a\"), \"primary\")\n" +
                "gb = Button(\"Go B\", @ToAssistant(\"b\"), \"primary\")\n", true);
            var fields = go.GetComponentsInChildren<InputField>(true);
            fields[0].text = "one";
            fields[1].text = "two";
            Click("Go B");
            Assert.AreEqual("b", last.FormName);
            Assert.AreEqual("two", OpenUIRuntime.ToStr(last.FormState["q"]), "only form b's value is sent");
            Click("Go A");
            Assert.AreEqual("one", OpenUIRuntime.ToStr(last.FormState["q"]));
        }

        [Test]
        public void NewComponentsRender()
        {
            r.SetText(
                "root = Stack([a, h, p, s, t])\n" +
                "a = AreaChart([\"Mon\", \"Tue\", \"Wed\"], [Series(\"Views\", [3, 5, 4])])\n" +
                "h = HorizontalBarChart([\"Long label one\", \"Two\"], [Series(\"N\", [10, 4])])\n" +
                "p = PieChart([\"A\", \"B\", \"C\"], [3, 5, 2], \"donut\")\n" +
                "s = Separator()\n" +
                "t = FormControl(\"Notes\", TextArea(\"n\", \"Write here\", 3, {maxLength: 5}))\n", true);
            Assert.IsNull(Find("["), "no placeholder: " + AllText());
            Assert.IsNotNull(go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t2 => t2.name == "PieChart"), "pie chart built");
            Assert.IsTrue(go.GetComponentsInChildren<InputField>(true).First().multiLine, "TextArea is multi-line");
            Assert.IsNotNull(Find("A   30%"), AllText());
        }

        [Test]
        public void StackedBarsAndGapTokens()
        {
            r.SetText("root = Stack([c], \"column\", \"xl\")\nc = BarChart([\"Q1\", \"Q2\"], [Series(\"A\", [1, 2]), Series(\"B\", [3, 1])], \"stacked\")\n", true);
            var bars = go.GetComponentsInChildren<RectTransform>(true).Where(t => t.name == "Bar").Select(t => t.GetComponent<RectTransform>()).ToList();
            Assert.AreEqual(4, bars.Count);
            // Stacked: the second series of a group sits above the first one.
            Assert.Greater(bars[1].anchoredPosition.y, 0f, "B of Q1 sits on top of A of Q1");
            Assert.AreEqual(0f, bars[0].anchoredPosition.y);
            // The outer Stack is the renderer's only child; its spacing follows the "xl" gap token.
            var rootStack = (VerticalLayoutGroup)r.transform.GetChild(0).GetComponent<VerticalLayoutGroup>();
            Assert.AreEqual(OpenUIRuntime.GapPixels("xl"), rootStack.spacing, 0.01f, "gap \"xl\"");
        }

        [Test]
        public void CalloutBoundToAVariableFollowsIt()
        {
            r.SetText(
                "root = Stack([show, hide, c])\n$show = false\n" +
                "show = Button(\"Show\", @Set($show, true))\nhide = Button(\"Hide\", @Set($show, false))\n" +
                "c = Callout(\"success\", \"Saved\", \"Done.\", $show)\n", true);
            Assert.IsNull(Find("Saved"), "hidden while $show is false");
            Click("Show");
            Assert.IsNotNull(Find("Saved"), "visible once $show is true");
            Click("Hide");
            Assert.IsNull(Find("Saved"));
        }

        [Test]
        public void CommentsAndIndexAccessRender()
        {
            r.SetText(
                "root = Stack([t]) # trailing comment\n" +
                "// a full-line comment\n" +
                "rows = [\"first\", \"second\"]\n" +
                "t = TextContent(rows[1] + ' it\\'s here')\n", true);
            Assert.IsNotNull(Find("second it's here"), AllText());
        }
    }
}
