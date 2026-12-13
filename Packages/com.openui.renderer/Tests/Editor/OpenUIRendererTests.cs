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
        // A Select opens a list: press the trigger, then press the option.
        void Choose(string option)
        {
            var trigger = go.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>().text.EndsWith("v") && b.transform.parent.name == "Select");
            trigger.onClick.Invoke();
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

        [Test]
        public void SampleStreamsAndRendersEveryComponent()
        {
            Stream(OpenUIDemo.DefaultSample);
            Assert.IsNotNull(Find("Showing last 7 days, total sales 20"), AllText());
            Assert.IsNull(Find("["), "no unsupported-component placeholder expected: " + AllText());
        }

        [Test]
        public void SelectUpdatesStateAndKeepsTypedInput()
        {
            Stream(OpenUIDemo.DefaultSample);
            go.GetComponentInChildren<InputField>(true).text = "hello";
            Choose("30 days");
            Assert.IsNotNull(Find("Showing last 30 days, total sales 80"), AllText());
            Assert.AreEqual("hello", go.GetComponentInChildren<InputField>(true).text);
        }

        [Test]
        public void ToAssistantCarriesContextAndFormState()
        {
            Stream(OpenUIDemo.DefaultSample);
            go.GetComponentInChildren<InputField>(true).text = "hello";
            Choose("30 days");
            Click("Ask");
            Assert.AreEqual("continue_conversation", last.Type);
            Assert.AreEqual("Tell me more", last.Message);
            Assert.AreEqual("30", OpenUIRuntime.ToStr(((Dictionary<string, object>)last.Params)["range"]));
            // The event is scoped to the form "ask": that form's field, and the page-level Select under its qualified key.
            Assert.AreEqual("hello", OpenUIRuntime.ToStr(last.FormState["q"]));
            Assert.AreEqual("ask", last.FormName);
        }

        [Test]
        public void ResetRestoresDefaults()
        {
            Stream(OpenUIDemo.DefaultSample);
            Choose("30 days");
            Click("Reset");
            Assert.IsNotNull(Find("Showing last 7 days"), AllText());
        }

        [Test]
        public void TabSelectionSurvivesRebuilds()
        {
            Stream(OpenUIDemo.DefaultSample);
            Click("Risks");
            r.SetText(OpenUIDemo.DefaultSample + "extra = TextContent(\"x\")\n", true);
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
