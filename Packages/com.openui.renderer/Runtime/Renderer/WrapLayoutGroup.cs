using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenUI
{
    /// <summary>Lays children out left to right and starts a new line when the next one does not fit. Used for a Stack with wrap in a row.</summary>
    public sealed class WrapLayoutGroup : LayoutGroup
    {
        public float spacing = 8f;

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            float widest = 0f, total = padding.horizontal;
            foreach (var c in rectChildren)
            {
                widest = Mathf.Max(widest, LayoutUtility.GetPreferredWidth(c));
                total += LayoutUtility.GetPreferredWidth(c) + spacing;
            }
            // Smallest width: the widest child alone on a line. Preferred width: all in one line.
            SetLayoutInputForAxis(widest + padding.horizontal, Mathf.Max(widest + padding.horizontal, total - spacing), -1, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            float h = Flow(false);
            SetLayoutInputForAxis(h, h, -1, 1);
        }

        public override void SetLayoutHorizontal() { }
        public override void SetLayoutVertical() { Flow(true); }

        // Places the children when `place` is true; returns the height the lines need at the current width.
        float Flow(bool place)
        {
            float width = rectTransform.rect.width - padding.horizontal;
            float x = 0f, y = 0f, lineHeight = 0f;
            var line = new List<RectTransform>();
            var lineWidths = new List<float>();
            float height = padding.vertical;
            void FlushLine()
            {
                if (line.Count == 0) return;
                if (place)
                {
                    float lx = padding.left;
                    for (int i = 0; i < line.Count; i++)
                    {
                        SetChildAlongAxis(line[i], 0, lx, lineWidths[i]);
                        SetChildAlongAxis(line[i], 1, padding.top + y, LayoutUtility.GetPreferredHeight(line[i]));
                        lx += lineWidths[i] + spacing;
                    }
                }
                y += lineHeight + spacing; line.Clear(); lineWidths.Clear(); x = 0f; lineHeight = 0f;
            }
            foreach (var c in rectChildren)
            {
                float w = Mathf.Min(LayoutUtility.GetPreferredWidth(c), Mathf.Max(width, 1f)), h = LayoutUtility.GetPreferredHeight(c);
                if (x > 0f && x + w > width) FlushLine();
                line.Add(c); lineWidths.Add(w); x += w + spacing; lineHeight = Mathf.Max(lineHeight, h);
            }
            FlushLine();
            return height + Mathf.Max(0f, y - spacing);
        }
    }
}
