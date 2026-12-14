using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OpenUI.Tests
{
    /// <summary>Runs the demo in Play mode, where rebuilds are deferred to LateUpdate and the sample streams over time.</summary>
    public class OpenUIPlayModeTests
    {
        static Text Find(Component c, string startsWith) => c.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.text.StartsWith(startsWith));

        [UnityTest]
        public IEnumerator DemoStreamsAndAControlWorks()
        {
            var demoGo = new GameObject("Demo");
            demoGo.AddComponent<OpenUIDemo>();
            try
            {
                OpenUIRenderer r = null;
                float deadline = Time.realtimeSinceStartup + 30f;
                // The sample streams in over a few seconds; wait for its last block (the form's primary button).
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    r = Object.FindObjectOfType<OpenUIRenderer>();
                    if (r != null && Find(r, "Save report") != null) break;
                }
                Assert.IsNotNull(r, "the demo created a renderer");
                Assert.IsNotNull(Find(r, "Save report"), "the sample finished streaming");
                Assert.IsNotNull(Find(r, "Showing last 7 days"));

                var trigger = r.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>().text.EndsWith("v") && b.transform.parent.name == "Select");
                trigger.onClick.Invoke();
                var option = r.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>().text.StartsWith("30 days"));
                option.onClick.Invoke();
                yield return null; yield return null; // the rebuild runs in LateUpdate
                Assert.IsNotNull(Find(r, "Showing last 30 days"), "the Select changed the summary after the deferred rebuild");
            }
            finally { Object.Destroy(demoGo); }
        }
    }
}
