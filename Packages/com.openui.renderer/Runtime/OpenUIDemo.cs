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
@"root = Stack([title, card, tabs, chart, line, filter, summary, tags, form])
$days = ""7""
title = TextContent(""Q4 report"", ""large-heavy"")
card = Card([CardHeader(""Summary"", ""Quarter over quarter""), TextContent(""Revenue is up 18% on last quarter."", ""default""), table])
table = Table([Col(""Region"", [""EMEA"", ""APAC"", ""AMER""]), Col(""Revenue"", [""1.2M"", ""0.9M"", ""2.4M""])])
tabs = Tabs([TabItem(""a"", ""Overview"", [TextContent(""Everything is on track."", ""default"")]), TabItem(""b"", ""Risks"", [TextContent(""APAC churn is rising."", ""default"")])])
chart = BarChart([""Q1"", ""Q2"", ""Q3""], [Series(""Sales"", [4, 7, 9]), Series(""Costs"", [3, 4, 5])], ""grouped"")
line = LineChart([""Mon"", ""Tue"", ""Wed"", ""Thu"", ""Fri""], [Series(""Visits"", [3, 5, 4, 8, 7]), Series(""Signups"", [1, 2, 2, 4, 5])])
filter = FormControl(""Date range"", Select(""days"", [SelectItem(""7"", ""7 days""), SelectItem(""30"", ""30 days"")], null, null, $days))
summary = TextContent(""Showing last "" + $days + "" days, total sales "" + @Sum([4, 7, 9]) * ($days == ""30"" ? 4 : 1))
tags = Stack(@Each([""on track"", ""APAC risk""], ""t"", Tag(t)), ""row"")
form = Form(""ask"", actions, [FormControl(""Question"", Input(""q"", ""Ask a follow-up"", ""text""))])
actions = Buttons([go, reset], ""row"")
go = Button(""Ask"", @ToAssistant(""Tell me more"", {range: $days}), ""primary"")
reset = Button(""Reset"", Action([@Reset($days), @ToAssistant(""Start over"")]), ""secondary"")
";

        void Start()
        {
            var canvasGo = new GameObject("OpenUI Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);

#if UNITY_2023_1_OR_NEWER
            bool hasEventSystem = FindFirstObjectByType<EventSystem>() != null;
#else
            bool hasEventSystem = FindObjectOfType<EventSystem>() != null;
#endif
            if (!hasEventSystem)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
                // Input System only: StandaloneInputModule would throw every frame. Resolved by name so the package has no hard dependency on it.
                es.AddComponent(Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem"));
#else
                es.AddComponent<StandaloneInputModule>();
#endif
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

            panel.AddComponent<RectMask2D>();
            var scroll = panel.AddComponent<ScrollRect>();
            scroll.content = crt; scroll.viewport = rt; scroll.horizontal = false; scroll.scrollSensitivity = 30;

            var holder = new GameObject("Renderer", typeof(RectTransform));
            holder.transform.SetParent(content.transform, false);
            var hv = holder.AddComponent<VerticalLayoutGroup>(); hv.childControlWidth = hv.childControlHeight = true; hv.childForceExpandHeight = false;
            holder.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var renderer = holder.AddComponent<OpenUIRenderer>();
            renderer.OnEvent += e => Debug.Log("[OpenUI] " + e.Type + " " + e.Message + " form={" + string.Join(", ", System.Linq.Enumerable.Select(e.FormState, kv => kv.Key + "=" + kv.Value)) + "}");
            StartCoroutine(Stream(renderer));
        }

        IEnumerator Stream(OpenUIRenderer r)
        {
            var text = sample ?? "";
            int n = 0;
            while (n < text.Length)
            {
                n = Mathf.Min(text.Length, n + Mathf.Max(1, Mathf.RoundToInt(charsPerSecond * 0.05f)));
                r.SetText(text.Substring(0, n), n == text.Length);
                yield return new WaitForSeconds(0.05f);
            }
        }
    }
}
