using System;
using System.Collections.Generic;
using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// The kit's words. The game's fonts are bitmap fonts of one size (64 pixels): IMGUI draws them only at that size, so
    /// each line is drawn at it under a scaled <see cref="GUI.matrix"/> (as the game draws its own words smaller with a
    /// small TextMesh). A line is laid out once (<see cref="UiText"/>): for the capitals, folded to the letters the font has,
    /// with the accents (and ¿ ¡ upside down) placed over them from the font's own measures. Nothing here allocates while
    /// the words stay the same.
    /// </summary>
    internal static partial class Ui
    {
        private const int Slots = UiFonts.Faces * 2;

        // The glyph of each mark (CapsMark's order) and its size against the letters.
        private static readonly string[] MarkGlyphs = { " ", "'", "`", "^", "~", ".", "O", ",", "?", "!" };
        private static readonly float[] MarkSizes = { 0f, 0.62f, 0.62f, 0.7f, 0.72f, 1f, 0.34f, 0.8f, 1f, 1f };
        private static readonly GUIContent[] MarkContents = new GUIContent[MarkGlyphs.Length];
        private static readonly Matrix4x4 HalfTurn = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, 0f, 180f), Vector3.one);

        /// <summary>How much an accent leans with the capitals (they are italic): sideways per pixel up.</summary>
        public static float Slant = 0.18f;

        /// <summary>The gap between a capital and its accent, in the font's own pixels.</summary>
        public static float AccentGap = 3f;

        /// <summary>Where the baseline is against the font's ascent, in its own pixels (tuned in the game).</summary>
        public static float BaseShift;

        /// <summary>How much smaller a line too long for its box may draw, as a part of its size, before it runs over.</summary>
        public const float FitLeast = TextWrap.FitLeast;

        /// <summary>Per face, how much lower than the middle of its box a line sits, as a part of its size (tuned in the game).</summary>
        public static readonly float[] Nudge = new float[UiFonts.Faces];

        private static readonly GUIStyle[] LineStyles = new GUIStyle[Slots];
        private static int stylesVersion = -1;

        // Wrapping: the lines found, and what the advance of a letter is measured with while a text is wrapped.
        private static readonly List<TextLine> WrapList = new List<TextLine>();
        private static readonly Func<char, float> AdvanceOf = AdvanceNow;
        private static readonly UiText[] RowProbes = { new UiText("AG"), new UiText("Ag"), new UiText("Ag"), new UiText("Ag"), new UiText("Ag") };
        private static Font wrapFont;
        private static bool wrapDynamic;
        private static bool wrapUpper;
        private static bool wrapFold;
        private static int wrapPx;
        private static FontStyle wrapStyle;
        private static float wrapScale;
        private static readonly List<CapsMarkAt> FoldMarks = new List<CapsMarkAt>();
        private static readonly List<UiText.Mark> MarkList = new List<UiText.Mark>();
        private static readonly GUIContent Probe = new GUIContent();
        private static readonly Rect Wide = new Rect(0f, 0f, 100000f, 10000f);

        // Plain strings drawn through the kit, by their words: the same literal each frame is the same laid out text, with
        // nothing allocated, and so is a string made anew each frame with the same words (a window's line with a name or an
        // amount in it: laid out once, not every frame; only the caller's string is new). Words not drawn lately are swept.
        private static readonly Dictionary<string, UiText> Plain = new Dictionary<string, UiText>(256, StringComparer.Ordinal);
        private static readonly List<string> Stale = new List<string>();
        private const int PlainMost = 400;

        /// <summary>The kit's laid out text for that string (the same one while it is the same string).</summary>
        public static UiText Of(string text)
        {
            text = text ?? string.Empty;
            UiText laid;
            if (!Plain.TryGetValue(text, out laid))
            {
                if (Plain.Count >= PlainMost)
                {
                    Sweep();
                }

                laid = new UiText(text);
                Plain[text] = laid;
            }

            laid.Used = Time.frameCount;
            return laid;
        }

        /// <summary>One line of words in a box, at the size of that role.</summary>
        public static void Label(Rect area, UiText text, UiFace face, UiRole role, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = false)
        {
            Label(area, text, face, Px(role), color, anchor, shadow);
        }

        /// <summary>One line of words in a box, at the size of that role.</summary>
        public static void Label(Rect area, string text, UiFace face, UiRole role, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = false)
        {
            Label(area, Of(text), face, Px(role), color, anchor, shadow);
        }

        /// <summary>One line of words in a box, at a size in pixels (the font's em). Drawn only when the GUI paints.</summary>
        public static void Label(Rect area, UiText text, UiFace face, int px, Color color, TextAnchor anchor, bool shadow)
        {
            if (text == null || text.Text.Length == 0 || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Vector2 size = Measure(text, face, px);

            // Too long for its box (a longer translation, a long name): smaller, down to FitLeast of its size.
            int fit = TextWrap.Fit(px, size.x, area.width, FitLeast);
            if (fit < px)
            {
                size *= fit / (float)px;
                px = fit;
            }

            float x = area.x;
            float y = area.y;
            switch (anchor)
            {
                case TextAnchor.UpperCenter:
                case TextAnchor.MiddleCenter:
                case TextAnchor.LowerCenter:
                    x += (area.width - size.x) * 0.5f;
                    break;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    x += area.width - size.x;
                    break;
            }

            switch (anchor)
            {
                case TextAnchor.MiddleLeft:
                case TextAnchor.MiddleCenter:
                case TextAnchor.MiddleRight:
                    y += (area.height - size.y) * 0.5f;
                    break;
                case TextAnchor.LowerLeft:
                case TextAnchor.LowerCenter:
                case TextAnchor.LowerRight:
                    y += area.height - size.y;
                    break;
            }

            Put(text, face, px, Mathf.Round(x), Mathf.Round(y + (Nudge[(int)face] * px)), color, shadow);
        }

        /// <summary>How big one line of these words draws at that size.</summary>
        public static Vector2 Measure(UiText text, UiFace face, int px)
        {
            if (text == null || text.Text.Length == 0)
            {
                return Vector2.zero;
            }

            Layout(text, face);
            float scale = Scale(text.Slot, px);
            return new Vector2(Mathf.Ceil(text.Width * scale), Mathf.Ceil(text.Height * scale));
        }

        /// <summary>How big one line of these words draws at the size of that role.</summary>
        public static Vector2 Measure(UiText text, UiFace face, UiRole role)
        {
            return Measure(text, face, Px(role));
        }

        /// <summary>
        /// Words that wrap within a box, from its top (or its middle, or its foot). Broken into lines at the spaces by the
        /// letters' own advances (<see cref="TextWrap.Wrap"/>), each line drawn as a line of its own: capitals keep their
        /// accents, and nothing is asked of IMGUI's own wrapping.
        /// </summary>
        public static void Paragraph(Rect area, UiText text, UiFace face, int px, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool shadow = false)
        {
            if (text == null || text.Text.Length == 0 || Event.current.type != EventType.Repaint)
            {
                return;
            }

            float height = ParagraphHeight(text, face, px, area.width);
            float y = area.y;
            int row = (int)anchor / 3;
            int column = (int)anchor % 3;
            if (row == 1)
            {
                y += Mathf.Round((area.height - height) * 0.5f);
            }
            else if (row == 2)
            {
                y += area.height - height;
            }

            UiText[] lines = text.WrapLines;
            float step = text.WrapRow;
            for (int i = 0; i < lines.Length; i++)
            {
                UiText line = lines[i];
                if (line.Text.Length == 0)
                {
                    continue;
                }

                float x = area.x;
                if (column != 0)
                {
                    float wide = Measure(line, face, px).x;
                    x += column == 1 ? (area.width - wide) * 0.5f : area.width - wide;
                }

                Put(line, face, px, Mathf.Round(x), Mathf.Round(y + (i * step) + (Nudge[(int)face] * px)), color, shadow);
            }
        }

        /// <summary>How tall words that wrap within that width are (worked out once for each width and size).</summary>
        public static float ParagraphHeight(UiText text, UiFace face, int px, float width)
        {
            if (text == null || text.Text.Length == 0)
            {
                return 0f;
            }

            Layout(text, face);
            if (text.WrapWidth != width || text.WrapPx != px || text.WrapLines == null)
            {
                Wrap(text, face, px, width);
            }

            return text.WrapHeight;
        }

        /// <summary>How wide the widest line of words that wrap within that width is (0 or less: broken only at line breaks).</summary>
        public static float ParagraphWidest(UiText text, UiFace face, int px, float width)
        {
            if (ParagraphHeight(text, face, px, width) <= 0f)
            {
                return 0f;
            }

            float widest = 0f;
            UiText[] lines = text.WrapLines;
            for (int i = 0; i < lines.Length; i++)
            {
                widest = Mathf.Max(widest, Measure(lines[i], face, px).x);
            }

            return widest;
        }

        /// <summary>How many lines words that wrap within that width take.</summary>
        public static int ParagraphLines(UiText text, UiFace face, int px, float width)
        {
            return ParagraphHeight(text, face, px, width) <= 0f ? 0 : text.WrapLines.Length;
        }

        // Breaks a text into its lines for that width and size: each a text of its own (the same ones again when only the
        // width changes and a line stays the same), the text itself when it is one line.
        private static void Wrap(UiText text, UiFace face, int px, float width)
        {
            int slot = text.Slot;
            wrapFont = FontOf(slot);
            wrapDynamic = wrapFont != null && wrapFont.dynamic;
            wrapPx = px;
            wrapStyle = StyleOf(slot);
            wrapScale = Scale(slot, px);
            wrapUpper = face == UiFace.Caps;
            wrapFold = wrapUpper && slot < UiFonts.Faces;
            if (wrapDynamic)
            {
                // At its own size, as it draws: letters it already has add nothing to its texture.
                wrapFont.RequestCharactersInTexture(wrapUpper ? text.Text.ToUpperInvariant() : text.Text, 0, wrapStyle);
            }

            int count = TextWrap.Wrap(text.Text, width, AdvanceOf, WrapList);
            UiText[] old = text.WrapLines;
            UiText[] lines;
            if (count == 1 && WrapList[0].Start == 0 && WrapList[0].Length == text.Text.Length)
            {
                lines = old != null && old.Length == 1 && ReferenceEquals(old[0], text) ? old : new[] { text };
            }
            else
            {
                lines = new UiText[count];
                for (int i = 0; i < count; i++)
                {
                    UiText line = old != null && i < old.Length && !ReferenceEquals(old[i], text) ? old[i] : new UiText();
                    TextLine at = WrapList[i];
                    string words = text.Text.Substring(at.Start, at.Length);
                    if (line.Text != words)
                    {
                        line.Set(words);
                    }

                    lines[i] = line;
                }
            }

            // Every line as tall as the tallest (a line in another alphabet draws with the stand-in).
            float step = Measure(RowProbes[(int)face], face, px).y;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Text.Length > 0)
                {
                    step = Mathf.Max(step, Measure(lines[i], face, px).y);
                }
            }

            WrapList.Clear();
            text.WrapLines = lines;
            text.WrapRow = step;
            text.WrapHeight = Mathf.Ceil(step * lines.Length);
            text.WrapWidth = width;
            text.WrapPx = px;
        }

        // A letter's advance in the font and size being wrapped: the capitals font measures the plain letters it draws.
        private static float AdvanceNow(char c)
        {
            if (wrapFont == null)
            {
                return wrapPx * 0.5f;
            }

            if (c == '\t')
            {
                c = ' ';
            }

            if (wrapFold)
            {
                string letters = CapsText.Letters(c);
                float sum = 0f;
                for (int i = 0; i < letters.Length; i++)
                {
                    sum += Glyph(letters[i]);
                }

                return sum;
            }

            return Glyph(wrapUpper ? char.ToUpperInvariant(c) : c);
        }

        private static float Glyph(char c)
        {
            CharacterInfo info;
            if (wrapDynamic)
            {
                return wrapFont.GetCharacterInfo(c, out info, 0, wrapStyle) ? info.advance * wrapScale : wrapPx * 0.5f;
            }

            if (wrapFont.GetCharacterInfo(c, out info) || wrapFont.GetCharacterInfo('n', out info))
            {
                return info.advance * wrapScale;
            }

            return wrapPx * 0.5f;
        }

        /// <summary>The shadow under words of that size: a step down and right, as the game's.</summary>
        public static float ShadowOffset(int px)
        {
            return Mathf.Max(1f, Mathf.Round(px * 0.075f));
        }

        // The colour to draw with under what GUI.color already is (a window fading out fades its words).
        private static Color Tint(Color color, Color under, float alpha)
        {
            return new Color(color.r * under.r, color.g * under.g, color.b * under.b, color.a * under.a * alpha);
        }

        // How much a slot's words are scaled to draw at that size: every font is drawn at its own size under a scaled matrix.
        // The game's are of one size; the stand-in is asked for one too (UiFonts.PrepareSystem): each size asked of a
        // dynamic font grows its texture in the middle of play, and each growth brought a burst of Unity's font warnings.
        private static float Scale(int slot, int px)
        {
            Font font = FontOf(slot);
            return font == null || font.fontSize <= 0 ? 1f : px / (float)font.fontSize;
        }

        // The style a slot's letters are asked in: the stand-in's face's (bold capitals, the pen's italic) when it is dynamic;
        // a font of one size takes none (Unity warns for each letter asked so).
        private static FontStyle StyleOf(int slot)
        {
            return slot >= UiFonts.Faces && UiFonts.StandInDynamic ? UiFonts.StandInStyle((UiFace)(slot - UiFonts.Faces)) : FontStyle.Normal;
        }

        // A laid out line at that place: its pieces, its accents and its shadow.
        private static void Put(UiText text, UiFace face, int px, float x, float y, Color color, bool shadow)
        {
            Layout(text, face);
            GUIStyle style = LineStyle(text.Slot);
            float scale = Scale(text.Slot, px);
            Color was = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            if (shadow)
            {
                float offset = ShadowOffset(px);
                GUI.color = Tint(UiColors.Shadow, was, color.a);
                PutRuns(text, style, x + offset, y + offset, scale, matrix);
            }

            GUI.color = Tint(color, was, 1f);
            PutRuns(text, style, x, y, scale, matrix);
            GUI.color = was;
            GUI.matrix = matrix;
        }

        private static void PutRuns(UiText text, GUIStyle style, float x, float y, float scale, Matrix4x4 matrix)
        {
            var box = new Rect(0f, 0f, text.Width + 8f, text.Height + 4f);
            var size = new Vector3(scale, scale, 1f);
            for (int i = 0; i < text.Runs.Length; i++)
            {
                GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(x + (text.RunX[i] * scale), y, 0f), Quaternion.identity, size);
                GUI.Label(box, text.Runs[i], style);
            }

            UiText.Mark[] marks = text.Marks;
            if (marks == null)
            {
                return;
            }

            var glyphBox = new Rect(0f, 0f, text.Height * 2f, text.Height + 4f);
            for (int i = 0; i < marks.Length; i++)
            {
                UiText.Mark mark = marks[i];
                if (mark.Turned)
                {
                    GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(x + (mark.X * scale), y, 0f), Quaternion.identity, size)
                        * Matrix4x4.TRS(new Vector3(mark.PivotX, mark.PivotY, 0f), Quaternion.identity, Vector3.one) * HalfTurn
                        * Matrix4x4.TRS(new Vector3(-mark.PivotX, -mark.PivotY, 0f), Quaternion.identity, Vector3.one);
                }
                else
                {
                    float k = scale * mark.Size;
                    GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(x + (mark.X * scale), y + (mark.Y * scale), 0f), Quaternion.identity, new Vector3(k, k, 1f));
                }

                GUI.Label(glyphBox, mark.Glyph, style);
            }
        }

        // The slot a face draws in now: the game's font while it is loaded, else its stand-in.
        private static int SlotFor(UiFace face)
        {
            return UiFonts.Game(face) != null ? (int)face : UiFonts.Faces + (int)face;
        }

        private static Font FontOf(int slot)
        {
            return slot < UiFonts.Faces ? UiFonts.Game((UiFace)slot) : UiFonts.StandIn;
        }

        private static void CheckStyles()
        {
            if (stylesVersion == UiFonts.Version)
            {
                return;
            }

            stylesVersion = UiFonts.Version;
            for (int i = 0; i < LineStyles.Length; i++)
            {
                LineStyles[i] = null;
            }
        }

        private static GUIStyle LineStyle(int slot)
        {
            CheckStyles();
            GUIStyle style = LineStyles[slot];
            if (style == null)
            {
                style = TextStyle(slot, false, TextAnchor.UpperLeft);
                LineStyles[slot] = style;
            }

            return style;
        }

        // A style that only draws words: no picture behind, no padding, no clipping, no rich text.
        private static GUIStyle TextStyle(int slot, bool wrap, TextAnchor anchor)
        {
            var style = new GUIStyle
            {
                font = FontOf(slot),
                fontSize = 0,
                fontStyle = StyleOf(slot),
                alignment = anchor,
                wordWrap = wrap,
                clipping = TextClipping.Overflow,
                richText = false,
                imagePosition = ImagePosition.TextOnly,
                padding = new RectOffset(),
                margin = new RectOffset(),
                border = new RectOffset(),
                overflow = new RectOffset(),
            };
            style.normal.textColor = Color.white;
            return style;
        }

        // Lays a text out for a face, once for each face and each change of the fonts.
        private static void Layout(UiText text, UiFace face)
        {
            if (text.LaidVersion == UiFonts.Version && text.LaidFace == face && text.Runs != null)
            {
                return;
            }

            CheckStyles();
            text.LaidVersion = UiFonts.Version;
            text.LaidFace = face;
            text.WrapWidth = -1f;
            text.Marks = null;
            int slot = SlotFor(face);
            string shown;
            FoldMarks.Clear();
            if (face == UiFace.Caps && slot < UiFonts.Faces)
            {
                shown = CapsText.Fold(text.Text, FoldMarks);
            }
            else if (face == UiFace.Caps)
            {
                shown = text.Text.ToUpperInvariant();
            }
            else
            {
                shown = text.Text;
                if (slot < UiFonts.Faces && !Covers(FontOf(slot), shown))
                {
                    // A letter the game's font has not (a name in another alphabet): this text draws with the stand-in.
                    slot = UiFonts.Faces + (int)face;
                }
            }

            text.Slot = slot;

            // Measured once at the font's own size (no size asked of it), drawn scaled.
            GUIStyle style = LineStyle(slot);
            Probe.text = shown;
            Vector2 size = style.CalcSize(Probe);
            text.Width = size.x;
            text.Height = size.y;
            if (FoldMarks.Count == 0 || slot >= UiFonts.Faces)
            {
                text.Runs = new[] { new GUIContent(shown) };
                text.RunX = new[] { 0f };
                return;
            }

            LayoutMarks(text, shown, style, FontOf(slot));
        }

        // The pieces of a line between its upside-down signs, and every sign over or under its letter.
        private static void LayoutMarks(UiText text, string shown, GUIStyle style, Font font)
        {
            int turned = 0;
            for (int i = 0; i < FoldMarks.Count; i++)
            {
                turned += FoldMarks[i].Mark >= CapsMark.InvertedQuestion ? 1 : 0;
            }

            var runs = new List<GUIContent>(turned + 1);
            var runX = new List<float>(turned + 1);
            float baseline = font.ascent + BaseShift;
            int start = 0;
            MarkList.Clear();
            for (int m = 0; m < FoldMarks.Count; m++)
            {
                CapsMarkAt at = FoldMarks[m];
                float pen = style.GetCursorPixelPosition(Wide, Probe, at.Index).x;
                CharacterInfo letter;
                if (!font.GetCharacterInfo(shown[at.Index], out letter))
                {
                    continue;
                }

                if (at.Mark >= CapsMark.InvertedQuestion)
                {
                    if (at.Index > start)
                    {
                        runs.Add(new GUIContent(shown.Substring(start, at.Index - start)));
                        runX.Add(start == 0 ? 0f : style.GetCursorPixelPosition(Wide, Probe, start).x);
                    }

                    start = at.Index + 1;
                    MarkList.Add(new UiText.Mark
                    {
                        Kind = at.Mark,
                        Glyph = MarkContent(at.Mark),
                        X = pen,
                        Size = 1f,
                        Turned = true,
                        PivotX = (letter.minX + letter.maxX) * 0.5f,
                        PivotY = baseline - ((letter.minY + letter.maxY) * 0.5f),
                    });
                    continue;
                }

                // An accent: its glyph made smaller, over the letter (under it, the cedilla), leaning with the letters. The
                // measures are the font's: y up from the baseline, which IMGUI puts the font's ascent below the line's top (seen
                // in the game). A glyph drawn k times smaller from y has its baseline at y + k * baseline.
                CharacterInfo glyph;
                if (!font.GetCharacterInfo(MarkGlyphs[(int)at.Mark][0], out glyph))
                {
                    continue;
                }

                float k = MarkSizes[(int)at.Mark];
                float y = at.Mark == CapsMark.Cedilla
                    ? baseline - letter.minY + (AccentGap * 0.5f) - (k * (baseline - glyph.maxY))
                    : baseline - letter.maxY - AccentGap - (k * (baseline - glyph.minY));
                float letterMiddle = baseline - ((letter.maxY + letter.minY) * 0.5f);
                float markMiddle = y + (k * (baseline - ((glyph.maxY + glyph.minY) * 0.5f)));
                float centre = pen + ((letter.minX + letter.maxX) * 0.5f) + (Slant * (letterMiddle - markMiddle));
                float x = centre - (k * (glyph.minX + glyph.maxX) * 0.5f);
                if (at.Mark == CapsMark.Diaeresis)
                {
                    float apart = (letter.maxX - letter.minX) * 0.22f;
                    MarkList.Add(new UiText.Mark { Kind = at.Mark, Glyph = MarkContent(at.Mark), X = x - apart, Y = y, Size = k });
                    MarkList.Add(new UiText.Mark { Kind = at.Mark, Glyph = MarkContent(at.Mark), X = x + apart, Y = y, Size = k });
                }
                else
                {
                    MarkList.Add(new UiText.Mark { Kind = at.Mark, Glyph = MarkContent(at.Mark), X = x, Y = y, Size = k });
                }
            }

            if (start < shown.Length)
            {
                runs.Add(start == 0 ? new GUIContent(shown) : new GUIContent(shown.Substring(start)));
                runX.Add(start == 0 ? 0f : style.GetCursorPixelPosition(Wide, Probe, start).x);
            }

            text.Runs = runs.ToArray();
            text.RunX = runX.ToArray();
            text.Marks = MarkList.Count == 0 ? null : MarkList.ToArray();
        }

        private static GUIContent MarkContent(CapsMark mark)
        {
            int index = (int)mark;
            if (MarkContents[index] == null)
            {
                MarkContents[index] = new GUIContent(MarkGlyphs[index]);
            }

            return MarkContents[index];
        }

        // Whether a bitmap font has every letter of a text.
        private static bool Covers(Font font, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c != '\n' && c != '\r' && c != '\t' && !font.HasCharacter(c))
                {
                    return false;
                }
            }

            return true;
        }

        private static void Sweep()
        {
            int old = Time.frameCount - 120;
            Stale.Clear();
            foreach (KeyValuePair<string, UiText> pair in Plain)
            {
                if (pair.Value.Used < old)
                {
                    Stale.Add(pair.Key);
                }
            }

            for (int i = 0; i < Stale.Count; i++)
            {
                Plain.Remove(Stale[i]);
            }

            Stale.Clear();
            if (Plain.Count >= PlainMost)
            {
                Plain.Clear();
            }
        }

        /// <summary>How many plain strings the kit keeps laid out (for <c>ss ui cost</c>).</summary>
        public static int PlainCount
        {
            get { return Plain.Count; }
        }
    }
}
