using System;
using System.Collections;
using System.Collections.Generic;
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

        // Written the way a model writes it: root first, then state, then components, so the UI appears top-down while it streams.
        // A title of 3 characters passes the form rule but makes the tool fail, which shows the error callout.
        public const string DefaultSample =
@"root = Stack([header, charts, filter, summary, form, done, failed], ""column"", ""m"")
$days = ""7""
$title = """"
feedback = Mutation(""save_report"", {title: $title, days: $days})
header = Card([CardHeader(""Q4 report"", ""Revenue is up 18% on last quarter.""), table], ""card"", ""row"", ""l"")
table = Table([Col(""Region"", [""EMEA"", ""APAC"", ""AMER""]), Col(""Revenue"", [""1.2M"", ""0.9M"", ""2.4M""])])
charts = Stack([bars, pie], ""row"", ""l"")
bars = BarChart([""Q1"", ""Q2"", ""Q3""], [Series(""Sales"", [4, 7, 9]), Series(""Costs"", [3, 4, 5])], ""grouped"", null, ""$M"", 110)
pie = PieChart([""EMEA"", ""APAC"", ""AMER""], [1.2, 0.9, 2.4], ""donut"")
filter = FormControl(""Date range"", Select(""days"", [SelectItem(""7"", ""7 days""), SelectItem(""30"", ""30 days"")], null, null, $days))
summary = TextContent(""Showing last "" + $days + "" days, total sales "" + @Sum([4, 7, 9]) * ($days == ""30"" ? 4 : 1))
form = Form(""report"", actions, [field])
field = FormControl(""Title"", Input(""title"", ""Name this report"", ""text"", {required: true, minLength: 3}, $title))
actions = Buttons([save, reset], ""row"")
save = Button(""Save report"", Action([@Run(feedback), @Reset($title)]), ""primary"")
reset = Button(""Start over"", Action([@Reset($days, $title), @ToAssistant(""Start over"")]), ""secondary"")
done = feedback.status == ""success"" ? Callout(""success"", ""Saved"", ""Report #"" + feedback.data.id + "" created."") : null
failed = feedback.status == ""error"" ? Callout(""error"", ""Could not save"", feedback.error) : null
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
            // Stands in for the app's backend. A real app calls its API here; the model only wrote the wiring in the sample.
            renderer.ToolProvider = (tool, args) =>
            {
                Debug.Log("[OpenUI] tool " + tool + " " + string.Join(", ", System.Linq.Enumerable.Select(args, kv => kv.Key + "=" + kv.Value)));
                var title = OpenUIRuntime.ToStr(args.TryGetValue("title", out var t) ? t : null);
                if (title.Length < 4) throw new Exception("The report title must have at least 4 characters.");
                return new Dictionary<string, object> { { "id", 1042.0 } };
            };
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
