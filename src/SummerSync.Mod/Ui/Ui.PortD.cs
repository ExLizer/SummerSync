using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>The kit's helpers added with the map, the list of servers, the saves panel and the welcome window.</summary>
    internal static partial class Ui
    {
        private const int CircleSize = 128;
        private static Texture2D circle;

        /// <summary>
        /// An area on the map (a tip's circle): a translucent disc of its colour with a thin edge, of any size (the kit's
        /// ring is a mark, as thick as a fifth of its size).
        /// </summary>
        public static void Area(Rect area, Color color, float fill = 0.22f)
        {
            if (Event.current.type != EventType.Repaint || area.width <= 0f || area.height <= 0f)
            {
                return;
            }

            Icon(area, UiIcon.Disc, new Color(color.r, color.g, color.b, color.a * fill));
            if (circle == null)
            {
                circle = MakeCircle();
            }

            Color was = GUI.color;
            GUI.color = new Color(color.r * was.r, color.g * was.g, color.b * was.b, color.a * was.a);
            GUI.DrawTexture(area, circle, ScaleMode.StretchToFill, true);
            GUI.color = was;
        }

        /// <summary>
        /// A long text in a box: wrapped in the subtitles' letters from the box's top and cut at its edges, moved by the wheel
        /// over it (two lines at a time), with a thin bar at its right while it does not fit. <paramref name="offset"/> is how
        /// far it is moved, kept by the caller; returns the most it can move (0: it fits).
        /// </summary>
        public static float Scrolled(Rect area, UiText text, int px, Color color, ref float offset)
        {
            float bar = Mathf.Max(2f, Line * 2f);
            float width = area.width - bar - U(6f);
            float height = ParagraphHeight(text, UiFace.Body, px, area.width);
            if (height > area.height)
            {
                height = ParagraphHeight(text, UiFace.Body, px, width);
            }
            else
            {
                width = area.width;
            }

            float most = Mathf.Max(0f, height - area.height);
            Event current = Event.current;
            if (current.type == EventType.ScrollWheel && area.Contains(current.mousePosition) && most > 0f)
            {
                offset += (current.delta.y > 0f ? 1f : -1f) * Mathf.Round(px * 1.3f) * 2f;
                current.Use();
            }

            offset = Mathf.Clamp(offset, 0f, most);
            if (current.type == EventType.Repaint)
            {
                GUI.BeginGroup(area);
                Paragraph(new Rect(0f, -offset, width, height), text, UiFace.Body, px, color);
                GUI.EndGroup();
                if (most > 0f)
                {
                    var track = new Rect(area.xMax - bar, area.y, bar, area.height);
                    Fill(track, UiColors.RowShade);
                    float thumb = Mathf.Max(U(16f), Mathf.Round(area.height * area.height / height));
                    Fill(new Rect(track.x, Mathf.Round(track.y + ((area.height - thumb) * offset / most)), bar, thumb), UiColors.Muted);
                }
            }

            return most;
        }

        // A thin white circle edge, soft on both sides, made once.
        private static Texture2D MakeCircle()
        {
            var texture = new Texture2D(CircleSize, CircleSize, TextureFormat.ARGB32, false)
            {
                name = "SummerSync ui circle",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[CircleSize * CircleSize];
            float middle = (CircleSize - 1) * 0.5f;
            float radius = (CircleSize * 0.5f) - 2f;
            for (int y = 0; y < CircleSize; y++)
            {
                for (int x = 0; x < CircleSize; x++)
                {
                    float dx = x - middle;
                    float dy = y - middle;
                    float off = Mathf.Abs(radius - Mathf.Sqrt((dx * dx) + (dy * dy)));
                    pixels[(y * CircleSize) + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(1.6f - off) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
