using System.Collections.Generic;
using System.Globalization;
using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>The kit's controls: buttons, tabs, ticks, rows and lists, the "- n +" stepper, fields and the key line.</summary>
    internal static partial class Ui
    {
        private static readonly UiText[] Numbers = new UiText[1000];
        private static readonly UiText MinusText = new UiText("-");
        private static readonly UiText PlusText = new UiText("+");
        private static readonly List<PromptRun> RunList = new List<PromptRun>();
        private static readonly int ListBarHash = "SummerSync.Ui.List".GetHashCode();
        private static readonly GUIStyle[] FieldStyles = new GUIStyle[Slots];
        private static readonly GUIContent FieldContent = new GUIContent();
        private static int fieldStylesVersion = -1;
        private static System.Reflection.PropertyInfo copyBuffer;
        private static bool copyBufferLooked;

        /// <summary>
        /// A button: its frame (the game's tables), its words in the game's capitals (yellow on the plate, white under the
        /// mouse, a little bigger as the game's menu does), greyed when it cannot be used. True the frame it is clicked.
        /// </summary>
        public static bool Button(Rect area, UiText text, bool enabled = true, UiButton kind = UiButton.Plate)
        {
            if (UiSkin.Buttons == null)
            {
                Begin();
            }

            bool was = GUI.enabled;
            bool can = was && enabled;
            GUI.enabled = can;
            bool clicked = GUI.Button(area, GUIContent.none, UiSkin.Buttons[(int)kind]);
            GUI.enabled = was;
            if (Event.current.type == EventType.Repaint && text != null)
            {
                bool over = can && area.Contains(Event.current.mousePosition);
                int px = Px(UiRole.Button);
                if (over)
                {
                    px = Mathf.RoundToInt(px * 1.06f);
                }

                Color color;
                switch (kind)
                {
                    case UiButton.Main:
                        color = can ? Color.black : new Color(0f, 0f, 0f, 0.4f);
                        break;
                    case UiButton.Ink:
                        color = can ? UiColors.Ink : UiColors.Alpha(UiColors.Ink, 0.35f);
                        break;
                    case UiButton.Stamp:
                        color = can ? UiColors.Stamp : UiColors.Alpha(UiColors.Stamp, 0.35f);
                        break;
                    default:
                        color = !can ? UiColors.Disabled : over ? UiColors.White : UiColors.Yellow;
                        break;
                }

                float inset = Mathf.Min(U(8f), Mathf.Round(area.width * 0.06f));
                Label(new Rect(area.x + inset, area.y, area.width - (2f * inset), area.height), text, UiFace.Caps, px, color, TextAnchor.MiddleCenter, kind == UiButton.Plate && can);
            }

            return clicked;
        }

        /// <summary>A button of a plain string.</summary>
        public static bool Button(Rect area, string text, bool enabled = true, UiButton kind = UiButton.Plate)
        {
            return Button(area, Of(text), enabled, kind);
        }

        /// <summary>A row of tabs as wide as the area, each a table; the chosen one yellow and underlined. Returns the chosen one.</summary>
        public static int Tabs(Rect area, UiText[] tabs, int chosen)
        {
            if (tabs == null || tabs.Length == 0)
            {
                return chosen;
            }

            float gap = U(6f);
            float width = Mathf.Floor((area.width - (gap * (tabs.Length - 1))) / tabs.Length);
            bool paint = Event.current.type == EventType.Repaint;
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = new Rect(area.x + (i * (width + gap)), area.y, width, area.height);
                if (GUI.Button(tab, GUIContent.none, UiSkin.Bare))
                {
                    chosen = i;
                }

                if (!paint)
                {
                    continue;
                }

                bool on = i == chosen;
                bool over = !on && tab.Contains(Event.current.mousePosition);
                Fill(tab, on ? UiColors.Maroon : over ? UiColors.MaroonLight : UiColors.MaroonDeep);
                Frame(tab, on ? UiColors.White : UiColors.Alpha(UiColors.White, 0.45f), Line);
                if (on)
                {
                    float bar = Mathf.Max(2f, U(4f));
                    Fill(new Rect(tab.x + Line, tab.yMax - Line - bar, tab.width - (2f * Line), bar), UiColors.Yellow);
                }

                Label(tab, tabs[i], UiFace.Caps, Px(UiRole.Button), on ? UiColors.Yellow : over ? UiColors.White : UiColors.Muted, TextAnchor.MiddleCenter, on);
            }

            return chosen;
        }

        /// <summary>
        /// A tick box and its words; on a plate the box is framed in white and ticked in yellow, on a paper framed in ink and
        /// ticked with the blue pen. Returns whether it is ticked.
        /// </summary>
        public static bool Check(Rect area, bool on, UiText text, bool paper = false)
        {
            if (GUI.Button(area, GUIContent.none, UiSkin.Bare))
            {
                on = !on;
            }

            if (Event.current.type != EventType.Repaint)
            {
                return on;
            }

            float size = Mathf.Round(Mathf.Min(area.height, Px(UiRole.Body) * 1.05f));
            var box = new Rect(area.x, Mathf.Round(area.y + ((area.height - size) * 0.5f)), size, size);
            bool over = area.Contains(Event.current.mousePosition);
            if (!paper)
            {
                Fill(box, new Color(0f, 0f, 0f, 0.4f));
            }

            Color edge = paper ? (over ? UiColors.Pen : UiColors.Ink) : (over ? UiColors.Yellow : UiColors.White);
            Frame(box, edge, Line);
            if (on)
            {
                float inset = Mathf.Round(size * 0.12f);
                Icon(new Rect(box.x + inset, box.y - inset, size, size), UiIcon.Check, paper ? UiColors.Pen : UiColors.Yellow);
            }

            var words = new Rect(box.xMax + U(8f), area.y, area.width - size - U(8f), area.height);
            Label(words, text, paper ? UiFace.Type : UiFace.Body, Px(UiRole.Body), paper ? UiColors.Ink : (on ? UiColors.White : UiColors.Muted), TextAnchor.MiddleLeft, false);
            return on;
        }

        /// <summary>The background of a row of a list: every second one shaded, the chosen one dark with a yellow bar.</summary>
        public static void Row(Rect area, int index, bool chosen, bool hover = false)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (chosen)
            {
                Fill(area, UiColors.RowChosen);
                Fill(new Rect(area.x, area.y, Mathf.Max(2f, U(4f)), area.height), UiColors.Yellow);
            }
            else if ((index & 1) == 1)
            {
                Fill(area, UiColors.RowShade);
            }

            if (hover && !chosen && area.Contains(Event.current.mousePosition))
            {
                Fill(area, UiColors.RowHover);
            }
        }

        /// <summary>A row that is clicked whole (with no control of its own inside); true the frame it is clicked.</summary>
        public static bool RowButton(Rect area, int index, bool chosen)
        {
            bool clicked = GUI.Button(area, GUIContent.none, UiSkin.Bare);
            Row(area, index, chosen, true);
            return clicked;
        }

        /// <summary>
        /// A list of rows of one height in an area, scrolled a row at a time by the wheel or the bar at its right (no clipping:
        /// only whole rows are drawn). Updates the first row shown and returns how many to draw from it.
        /// </summary>
        public static int List(Rect area, int count, float row, ref int first)
        {
            int visible = Mathf.Max(1, Mathf.FloorToInt(area.height / Mathf.Max(1f, row)));
            int most = Mathf.Max(0, count - visible);
            Event current = Event.current;
            if (current.type == EventType.ScrollWheel && area.Contains(current.mousePosition) && most > 0)
            {
                first += current.delta.y > 0f ? 1 : -1;
                current.Use();
            }

            first = Mathf.Clamp(first, 0, most);
            if (most > 0)
            {
                float bar = Mathf.Max(6f, Line * 4f);
                var track = new Rect(area.xMax - bar, area.y, bar, visible * row);
                // GUI.Slider, not GUI.VerticalScrollbar: that one looks its thumb up by a name it puts together on each
                // call (it allocates every frame). The kit's bar has no buttons.
                int id = GUIUtility.GetControlID(ListBarHash, FocusType.Passive, track);
                float value = GUI.Slider(track, first, visible, 0f, count, Skin.verticalScrollbar, Skin.verticalScrollbarThumb, false, id);
                first = Mathf.Clamp(Mathf.RoundToInt(value), 0, most);
            }

            return Mathf.Min(visible, count - first);
        }

        /// <summary>The width a list leaves for its rows (less its bar, when it has one).</summary>
        public static float ListWidth(Rect area, int count, float row)
        {
            int visible = Mathf.Max(1, Mathf.FloorToInt(area.height / Mathf.Max(1f, row)));
            return count > visible ? area.width - Mathf.Max(6f, Line * 4f) - U(4f) : area.width;
        }

        /// <summary>"- n +": a count between two bounds; with Shift held, ten at a time.</summary>
        public static int Stepper(Rect area, int value, int min, int max)
        {
            float side = area.height;
            int step = Event.current.shift ? 10 : 1;
            if (Button(new Rect(area.x, area.y, side, side), MinusText, value > min))
            {
                value -= step;
            }

            if (Button(new Rect(area.xMax - side, area.y, side, side), PlusText, value < max))
            {
                value += step;
            }

            value = Mathf.Clamp(value, min, Mathf.Max(min, max));
            Label(new Rect(area.x + side, area.y, area.width - (2f * side), area.height), Number(value), UiFace.Caps, Px(UiRole.Button), UiColors.White, TextAnchor.MiddleCenter, true);
            return value;
        }

        /// <summary>A whole number as a laid out text, kept for 0 to 999 (made once each).</summary>
        public static UiText Number(int value)
        {
            if (value >= 0 && value < Numbers.Length)
            {
                UiText number = Numbers[value];
                if (number == null)
                {
                    number = new UiText(value.ToString(CultureInfo.InvariantCulture));
                    Numbers[value] = number;
                }

                return number;
            }

            return Of(value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// A field to write in: on a plate a dark box framed in white (yellow while written in), the subtitles' letters; on a
        /// paper a line to write on, in the blue pen's handwriting. It takes its own keys: a letter goes at the end, Backspace
        /// takes the last one off (Ctrl+Backspace the last word), Ctrl+V adds what was copied; Return, Escape and Tab are left
        /// to the window. Unity's text editor is not used: under the kit's scaled letters its caret went back to the start
        /// every frame, so each letter went before the others ("hola" came out "aloh", seen in the game). A click on it or
        /// <c>GUI.FocusControl</c> with the name given by <c>GUI.SetNextControlName</c> just before gives it the keys.
        /// </summary>
        public static string Field(Rect area, string text, int max, bool paper = false)
        {
            text = text ?? string.Empty;
            int id = GUIUtility.GetControlID(FocusType.Keyboard, area);
            Event current = Event.current;
            bool focused = GUIUtility.keyboardControl == id;
            if (GUI.enabled)
            {
                switch (current.type)
                {
                    case EventType.MouseDown:
                        if (area.Contains(current.mousePosition))
                        {
                            GUIUtility.keyboardControl = id;
                            focused = true;
                            current.Use();
                        }
                        else if (focused)
                        {
                            GUIUtility.keyboardControl = 0;
                            focused = false;
                        }

                        break;
                    case EventType.KeyDown:
                        if (focused)
                        {
                            string typed = Typed(text, max, current);
                            if (!ReferenceEquals(typed, text))
                            {
                                text = typed;
                                GUI.changed = true;
                            }
                        }

                        break;
                }
            }

            if (current.type != EventType.Repaint)
            {
                return text;
            }

            UiFace face = paper ? UiFace.Hand : UiFace.Body;
            int px = paper ? Mathf.RoundToInt(Px(UiRole.Body) * 1.25f) : Px(UiRole.Body);
            int slot = SlotFor(face);
            float scale = Scale(slot, px);
            GUIStyle style = FieldStyle(slot, px, scale, paper);
            if (paper)
            {
                Fill(new Rect(area.x, area.yMax - Line, area.width, Line), focused ? UiColors.Pen : UiColors.Alpha(UiColors.Ink, 0.6f));
            }
            else
            {
                Fill(area, new Color(0f, 0f, 0f, focused ? 0.6f : 0.5f));
                Frame(area, focused ? UiColors.Yellow : area.Contains(current.mousePosition) ? UiColors.White : UiColors.Alpha(UiColors.White, 0.6f), Line);
            }

            // The words at the field's size (the game's letters drawn small under the scale, as every line of the kit's); a
            // text longer than the field shows its end, where the letters go.
            Rect local = scale == 1f ? area : new Rect(area.x / scale, area.y / scale, area.width / scale, area.height / scale);
            FieldContent.text = text;
            float room = local.width - style.padding.left - style.padding.right;
            float wide = text.Length == 0 ? 0f : style.CalcSize(FieldContent).x - style.padding.left - style.padding.right;
            TextAnchor anchor = wide > room ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            if (style.alignment != anchor)
            {
                style.alignment = anchor;
            }

            Matrix4x4 matrix = GUI.matrix;
            if (scale != 1f)
            {
                GUI.matrix = matrix * Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            }

            Color was = GUI.color;
            GUI.color = paper ? UiColors.Pen : UiColors.White;
            style.Draw(local, FieldContent, false, false, false, false);
            GUI.color = was;
            GUI.matrix = matrix;
            FieldContent.text = string.Empty;

            // The caret: after the last letter (further after the handwriting's, whose last stroke leans past its width: it
            // fell on the "0" of "150" in the game), blinking.
            if (focused && (Time.realtimeSinceStartup % 1f) < 0.6f)
            {
                float x = anchor == TextAnchor.MiddleRight ? area.xMax - (style.padding.right * scale) : area.x + ((style.padding.left + wide) * scale);
                x += paper ? Mathf.Round(px * 0.2f) : Mathf.Max(1f, U(1f));
                x = Mathf.Clamp(x, area.x + U(2f), area.xMax - U(3f));
                float tall = Mathf.Round(area.height * 0.62f);
                Fill(new Rect(Mathf.Round(x), Mathf.Round(area.y + ((area.height - tall) * 0.5f)), Mathf.Max(2f, U(2f)), tall), paper ? UiColors.Pen : UiColors.Yellow);
            }

            return text;
        }

        /// <summary>
        /// A box to write a few lines in, with the keys of <see cref="Field"/> and Return to break the line: the words wrap
        /// within it in the subtitles' letters, and when they no longer fit it shows their end, where the letters go.
        /// <paramref name="laid"/> is the caller's own text for laying the words out, kept between frames so that they are
        /// broken into lines only when they change. <c>GUI.SetNextControlName</c> just before names it, as a field.
        /// </summary>
        public static string TextArea(Rect area, string text, int max, UiText laid)
        {
            text = text ?? string.Empty;
            int id = GUIUtility.GetControlID(FocusType.Keyboard, area);
            Event current = Event.current;
            bool focused = GUIUtility.keyboardControl == id;
            if (GUI.enabled)
            {
                switch (current.type)
                {
                    case EventType.MouseDown:
                        if (area.Contains(current.mousePosition))
                        {
                            GUIUtility.keyboardControl = id;
                            focused = true;
                            current.Use();
                        }
                        else if (focused)
                        {
                            GUIUtility.keyboardControl = 0;
                            focused = false;
                        }

                        break;
                    case EventType.KeyDown:
                        if (focused)
                        {
                            string typed = text;
                            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
                            {
                                current.Use();
                                typed = max >= 0 && text.Length >= max ? text : text + "\n";
                            }
                            else if (current.character == '\n' || current.character == '\r')
                            {
                                // The line break that comes after Return's own key, already taken.
                                current.Use();
                            }
                            else
                            {
                                typed = Typed(text, max, current);
                            }

                            if (!ReferenceEquals(typed, text))
                            {
                                text = typed;
                                GUI.changed = true;
                            }
                        }

                        break;
                }
            }

            if (current.type != EventType.Repaint)
            {
                return text;
            }

            Fill(area, new Color(0f, 0f, 0f, focused ? 0.6f : 0.5f));
            Frame(area, focused ? UiColors.Yellow : area.Contains(current.mousePosition) ? UiColors.White : UiColors.Alpha(UiColors.White, 0.6f), Line);
            int px = Px(UiRole.Body);
            float pad = U(8f);
            var inner = new Rect(area.x + pad, area.y + Mathf.Round(pad * 0.5f), area.width - (2f * pad), area.height - pad);
            // The last lines that fit, each where Paragraph would put it: not in a GUI group, whose place IMGUI scales with the
            // kit's letters (the words came out up and left of the box, seen in the game).
            laid.Set(text);
            float row = Mathf.Round(px * 1.5f);
            float x = 0f;
            float top = 0f;
            if (text.Length > 0 && ParagraphHeight(laid, UiFace.Body, px, inner.width) > 0f && laid.WrapLines != null && laid.WrapLines.Length > 0)
            {
                UiText[] lines = laid.WrapLines;
                row = laid.WrapRow;
                int fit = Mathf.Max(1, Mathf.FloorToInt(inner.height / row));
                int first = Mathf.Max(0, lines.Length - fit);
                for (int i = first; i < lines.Length; i++)
                {
                    if (lines[i].Text.Length > 0)
                    {
                        Put(lines[i], UiFace.Body, px, Mathf.Round(inner.x), Mathf.Round(inner.y + ((i - first) * row) + (Nudge[(int)UiFace.Body] * px)), UiColors.White, false);
                    }
                }

                int last = lines.Length - 1;
                x = Measure(lines[last], UiFace.Body, px).x;
                top = (last - first) * row;
            }

            // The caret, blinking after the last letter of the last line.
            if (focused && (Time.realtimeSinceStartup % 1f) < 0.6f)
            {

                float tall = Mathf.Round(row * 0.8f);
                x = Mathf.Clamp(inner.x + x + Mathf.Max(1f, U(1f)), inner.x, inner.xMax - U(2f));
                float y = Mathf.Clamp(inner.y + top + Mathf.Round((row - tall) * 0.5f), inner.y, inner.yMax - tall);
                Fill(new Rect(Mathf.Round(x), Mathf.Round(y), Mathf.Max(2f, U(2f)), tall), UiColors.Yellow);
            }

            return text;
        }

        // A key on the field being written in: what it makes of the text (the same string when nothing changed).
        private static string Typed(string text, int max, Event key)
        {
            bool command = (key.control || key.command) && !key.alt;
            if (key.keyCode == KeyCode.Backspace)
            {
                key.Use();
                if (text.Length == 0)
                {
                    return text;
                }

                // Ctrl+Backspace: the last word (and the spaces after it).
                int keep = command ? text.TrimEnd(' ').LastIndexOf(' ') + 1 : text.Length - 1;
                return text.Substring(0, keep);
            }

            if (command && key.keyCode == KeyCode.V)
            {
                key.Use();
                return Added(text, Copied(), max);
            }

            char letter = key.character;
            if (letter == '\0' || command)
            {
                return text;
            }

            if (char.IsControl(letter))
            {
                // Backspace's own character after its key (taken above); Return, Escape and Tab are the window's.
                if (letter == '\b')
                {
                    key.Use();
                }

                return text;
            }

            key.Use();
            if (max >= 0 && text.Length >= max)
            {
                return text;
            }

            return text + letter.ToString();
        }

        // Words added at the end, on one line (breaks and tabs left out), up to the field's most.
        private static string Added(string text, string more, int max)
        {
            if (string.IsNullOrEmpty(more))
            {
                return text;
            }

            var kept = new System.Text.StringBuilder(more.Length);
            for (int i = 0; i < more.Length; i++)
            {
                kept.Append(char.IsControl(more[i]) ? ' ' : more[i]);
            }

            int room = max < 0 ? kept.Length : Mathf.Min(kept.Length, max - text.Length);
            return room <= 0 ? text : text + kept.ToString(0, room);
        }

        // What the system's clipboard has (Unity 5.0 keeps it in an internal property), or null.
        private static string Copied()
        {
            if (!copyBufferLooked)
            {
                copyBufferLooked = true;
                copyBuffer = typeof(GUIUtility).GetProperty("systemCopyBuffer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            }

            try
            {
                return copyBuffer == null ? null : copyBuffer.GetValue(null, null) as string;
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        private static GUIStyle FieldStyle(int slot, int px, float scale, bool paper)
        {
            if (fieldStylesVersion != UiFonts.Version)
            {
                fieldStylesVersion = UiFonts.Version;
                for (int i = 0; i < FieldStyles.Length; i++)
                {
                    FieldStyles[i] = null;
                }
            }

            GUIStyle style = FieldStyles[slot];
            if (style == null)
            {
                style = TextStyle(slot, false, TextAnchor.MiddleLeft);
                style.clipping = TextClipping.Clip;
                FieldStyles[slot] = style;
            }

            int pad = Mathf.RoundToInt((paper ? U(2f) : U(8f)) / scale);
            RectOffset padding = style.padding;
            if (padding.left != pad)
            {
                padding.left = pad;
                padding.right = pad;
            }

            return style;
        }

        // ---- Key lines: "[F] Pay     [Backspace] No" with key caps

        /// <summary>How many lines a key line has.</summary>
        public static int KeyLines(UiText text)
        {
            Pieces(text);
            int lines = 1;
            for (int i = 0; i < text.Pieces.Length; i++)
            {
                lines += text.Pieces[i].Kind == PromptRunKind.Break ? 1 : 0;
            }

            return lines;
        }

        /// <summary>
        /// A key line in an area (its lines share its height): each "[F]" a key cap, the words between them in that face,
        /// the choices apart.
        /// </summary>
        public static void KeyLine(Rect area, UiText text, int px, Color color, TextAnchor anchor, bool shadow, UiFace face = UiFace.Caps)
        {
            if (text == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Pieces(text);
            UiText.Piece[] pieces = text.Pieces;
            int lines = KeyLines(text);
            float row = area.height / lines;
            int start = 0;
            for (int line = 0; line < lines; line++)
            {
                int end = start;
                float width = 0f;
                while (end < pieces.Length && pieces[end].Kind != PromptRunKind.Break)
                {
                    width += PieceWidth(pieces[end], px, face) + (end > start ? Spacing(pieces[end - 1], pieces[end], px) : 0f);
                    end++;
                }

                float x = area.x;
                if (anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.LowerCenter)
                {
                    x += (area.width - width) * 0.5f;
                }
                else if (anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight)
                {
                    x += area.width - width;
                }

                x = Mathf.Round(x);
                var band = new Rect(x, area.y + (line * row), width, row);
                for (int i = start; i < end; i++)
                {
                    if (i > start)
                    {
                        x += Spacing(pieces[i - 1], pieces[i], px);
                    }

                    float wide = PieceWidth(pieces[i], px, face);
                    if (pieces[i].Kind == PromptRunKind.Key)
                    {
                        float tall = Mathf.Round(px * 1.2f);
                        Key(new Rect(x, Mathf.Round(band.y + ((band.height - tall) * 0.5f)), wide, tall), pieces[i].Text, px);
                    }
                    else if (pieces[i].Kind == PromptRunKind.Text)
                    {
                        Label(new Rect(x, band.y, wide + 2f, band.height), pieces[i].Text, face, px, color, TextAnchor.MiddleLeft, shadow);
                    }

                    x += wide;
                }

                start = end + 1;
            }
        }

        /// <summary>How wide the widest line of a key line is, in that face.</summary>
        public static float KeyLineWidth(UiText text, int px, UiFace face = UiFace.Caps)
        {
            if (text == null)
            {
                return 0f;
            }

            Pieces(text);
            UiText.Piece[] pieces = text.Pieces;
            float widest = 0f;
            float width = 0f;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Kind == PromptRunKind.Break)
                {
                    widest = Mathf.Max(widest, width);
                    width = 0f;
                    continue;
                }

                bool first = i == 0 || pieces[i - 1].Kind == PromptRunKind.Break;
                width += PieceWidth(pieces[i], px, face) + (first ? 0f : Spacing(pieces[i - 1], pieces[i], px));
            }

            return Mathf.Max(widest, width);
        }

        /// <summary>A key cap: the key's name in white capitals on a black key framed in white.</summary>
        public static void Key(Rect area, UiText key, int px)
        {
            Fill(new Rect(area.x + Line, area.y + Line, area.width, area.height), new Color(0f, 0f, 0f, 0.5f));
            Fill(area, new Color(0.06f, 0.06f, 0.06f, 0.9f));
            Frame(area, UiColors.White, Line);
            Label(area, key, UiFace.Caps, Mathf.RoundToInt(px * 0.78f), UiColors.White, TextAnchor.MiddleCenter, false);
        }

        /// <summary>How wide a key cap of that key is.</summary>
        public static float KeyWidth(UiText key, int px)
        {
            return Mathf.Max(Mathf.Round(px * 1.2f), Measure(key, UiFace.Caps, Mathf.RoundToInt(px * 0.78f)).x + U(12f));
        }

        private static float PieceWidth(UiText.Piece piece, int px, UiFace face)
        {
            switch (piece.Kind)
            {
                case PromptRunKind.Key:
                    return KeyWidth(piece.Text, px);
                case PromptRunKind.Text:
                    return Measure(piece.Text, face, px).x;
                case PromptRunKind.Gap:
                    return Mathf.Round(px * 1.3f);
                default:
                    return 0f;
            }
        }

        private static float Spacing(UiText.Piece before, UiText.Piece after, int px)
        {
            if (before.Kind == PromptRunKind.Gap || after.Kind == PromptRunKind.Gap)
            {
                return 0f;
            }

            // A key in brackets sits close to them ("(F en su panel)"; the full step left a hole after the bracket in the game).
            bool opens = before.Kind == PromptRunKind.Text && before.Text != null && before.Text.Text.Length > 0 && before.Text.Text[before.Text.Text.Length - 1] == '(';
            bool closes = after.Kind == PromptRunKind.Text && after.Text != null && after.Text.Text.Length > 0 && after.Text.Text[0] == ')';
            return Mathf.Round(px * (opens || closes ? 0.12f : 0.4f));
        }

        private static void Pieces(UiText text)
        {
            if (text.Pieces != null)
            {
                return;
            }

            PromptText.Parse(text.Text, RunList);
            var pieces = new UiText.Piece[RunList.Count];
            for (int i = 0; i < RunList.Count; i++)
            {
                PromptRun run = RunList[i];
                pieces[i] = new UiText.Piece { Kind = run.Kind, Text = run.Kind == PromptRunKind.Text || run.Kind == PromptRunKind.Key ? new UiText(run.Text) : null };
            }

            text.Pieces = pieces;
        }
    }
}
