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

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("R", typeof(RectTransform));
            r = go.AddComponent<OpenUIRenderer>();
            r.OnEvent += e => last = e;
            last = null;
        }

        [TearDown]
        public void TearDown() { Object.DestroyImmediate(go); }

        Text Find(string startsWith) => go.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text.StartsWith(startsWith));
        void Click(string label) => go.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>().text.StartsWith(label)).onClick.Invoke();
        string AllText() => string.Join(" | ", go.GetComponentsInChildren<Text>(true).Select(t => t.text));

        void Stream(string s) { for (int n = 0; n < s.Length; n += 11) r.SetText(s.Substring(0, n)); r.SetText(s, true); }

        [Test]
        public void SampleStreamsAndRendersEveryComponent()
        {
            Stream(OpenUIDemo.DefaultSample);
            Assert.IsNotNull(Find("Showing last 7 days, total sales 20"), AllText());
            Assert.IsNull(Find("["), "no unsupported-component placeholder expected: " + AllText());
            Assert.AreEqual(2, go.GetComponentsInChildren<Text>(true).Count(t => t.text == "on track" || t.text == "APAC risk"), "@Each tags");
        }

        [Test]
        public void SelectUpdatesStateAndKeepsTypedInput()
        {
            Stream(OpenUIDemo.DefaultSample);
            go.GetComponentInChildren<InputField>(true).text = "hello";
            Click("7 days");
            Assert.IsNotNull(Find("Showing last 30 days, total sales 80"), AllText());
            Assert.AreEqual("hello", go.GetComponentInChildren<InputField>(true).text);
        }

        [Test]
        public void ToAssistantCarriesContextAndFormState()
        {
            Stream(OpenUIDemo.DefaultSample);
            go.GetComponentInChildren<InputField>(true).text = "hello";
            Click("7 days");
            Click("Ask");
            Assert.AreEqual("continue_conversation", last.Type);
            Assert.AreEqual("Tell me more", last.Message);
            Assert.AreEqual("30", ((Dictionary<string, object>)last.Params)["range"]);
            Assert.AreEqual("hello", last.FormState["q"]);
            Assert.AreEqual("30", last.FormState["days"]);
        }

        [Test]
        public void ResetRestoresDefaults()
        {
            Stream(OpenUIDemo.DefaultSample);
            Click("7 days");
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
    }
}
