using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenUI
{
    /// <summary>Add to an empty GameObject and press Play: builds a Canvas and streams a sample answer into the renderer.</summary>
    public class OpenUIDemo : MonoBehaviour
    {
        public float charsPerSecond = 120f;
        [TextArea(8, 30)] public string sample = DefaultSample;

        public const string DefaultSample =
@"root = Stack([title, card, tabs, chart, form])
title = TextContent(""Q4 report"", ""large-heavy"")
card = Card([CardHeader(""Summary"", ""Quarter over quarter""), TextContent(""Revenue is up 18% on last quarter."", ""default""), table])
table = Table([Col(""Region"", [""EMEA"", ""APAC"", ""AMER""]), Col(""Revenue"", [""1.2M"", ""0.9M"", ""2.4M""])])
tabs = Tabs([TabItem(""a"", ""Overview"", [TextContent(""Everything is on track."", ""default"")]), TabItem(""b"", ""Risks"", [TextContent(""APAC churn is rising."", ""default"")])])
chart = BarChart([""Q1"", ""Q2"", ""Q3""], [Series(""Sales"", [4, 7, 9]), Series(""Costs"", [3, 4, 5])], ""grouped"")
form = Form(""ask"", actions, [FormControl(""Region"", Select(""region"", [""EMEA"", ""APAC"", ""AMER""], ""Pick one"")), FormControl(""Question"", Input(""q"", ""Ask a follow-up"", ""text""))])
actions = Buttons([go, reset], ""row"")
go = Button(""Ask"", @ToAssistant(""Tell me more""), ""primary"")
reset = Button(""Reset"", @ToAssistant(""Start over""), ""secondary"")
";

        void Start()
        {
            var canvasGo = new GameObject("OpenUI Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);

            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                // The new Input System needs its own module; resolve it by name so this package has no hard dependency on it.
                var type = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
                es.AddComponent(type ?? typeof(StandaloneInputModule));
            }

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasGo.transform, false);
            panel.GetComponent<Image>().color = Color.white;
            var rt = panel.GetComponent<RectTransform>(); rt.anchorMin = new Vector2(0.5f, 0); rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(640, 0); rt.offsetMin = new Vector2(-320, 0); rt.offsetMax = new Vector2(320, 0);

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(panel.transform, false);
            var crt = content.GetComponent<RectTransform>(); crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1); crt.pivot = new Vector2(0.5f, 1); crt.offsetMin = new Vector2(16, 0); crt.offsetMax = new Vector2(-16, -16);
            var v = content.AddComponent<VerticalLayoutGroup>(); v.childControlWidth = v.childControlHeight = true; v.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var holder = new GameObject("Renderer", typeof(RectTransform));
            holder.transform.SetParent(content.transform, false);
            var hv = holder.AddComponent<VerticalLayoutGroup>(); hv.childControlWidth = hv.childControlHeight = true; hv.childForceExpandHeight = false;
            holder.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var renderer = holder.AddComponent<OpenUIRenderer>();
            renderer.OnAction += (m, v) => Debug.Log("[OpenUI] " + m + " " + string.Join(", ", System.Linq.Enumerable.Select(v, kv => kv.Key + "=" + kv.Value)));
            StartCoroutine(Stream(renderer));
        }

        IEnumerator Stream(OpenUIRenderer r)
        {
            int n = 0;
            while (n < sample.Length)
            {
                n = Mathf.Min(sample.Length, n + Mathf.Max(1, Mathf.RoundToInt(charsPerSecond * 0.05f)));
                r.SetText(sample.Substring(0, n));
                yield return new WaitForSeconds(0.05f);
            }
        }
    }
}
