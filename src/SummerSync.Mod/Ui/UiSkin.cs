using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// The GUISkin of the mod's screens, made at run time from the kit's own pictures: no texture of Unity's default skin is
    /// left in it. The kit's helpers draw their words themselves (in the game's fonts); the skin's own words (anything still
    /// drawn with GUI.Button, GUI.Label and the like) are Unity's Arial at the body size, in the game's colours. The frames
    /// are as thick as the game's tables at this height, so the skin is made again when the height changes.
    /// </summary>
    internal static class UiSkin
    {
        private static GUISkin skin;
        private static int madeFor = -1;
        private static int madeFont = -1;

        /// <summary>The kit's own backgrounds for its buttons, by <see cref="UiButton"/>; null until the skin is made.</summary>
        internal static GUIStyle[] Buttons { get; private set; }

        /// <summary>A clickable area with nothing drawn (rows, the map).</summary>
        internal static GUIStyle Bare { get; private set; }

        /// <summary>The skin for a screen with frames that thick and words that big (made again only when those change).</summary>
        public static GUISkin For(int frame, int body)
        {
            int key = (frame * 1000) + body;
            if (skin != null && madeFor == key && madeFont == UiFonts.Version)
            {
                return skin;
            }

            if (skin != null && madeFor == key)
            {
                // Only the words' font changed: the textures stay.
                SetFont(skin, body);
                madeFont = UiFonts.Version;
                return skin;
            }

            Destroy();
            madeFor = key;
            madeFont = UiFonts.Version;
            skin = Make(frame, body);
            return skin;
        }

        private static void Destroy()
        {
            if (skin == null)
            {
                return;
            }

            // Every texture of the skin's styles was made here.
            GUIStyle[] styles =
            {
                skin.box, skin.button, skin.toggle, skin.textField, skin.textArea, skin.window, skin.horizontalSlider, skin.horizontalSliderThumb,
                skin.verticalSlider, skin.verticalSliderThumb, skin.horizontalScrollbar, skin.horizontalScrollbarThumb, skin.verticalScrollbar,
                skin.verticalScrollbarThumb,
            };
            for (int i = 0; i < styles.Length; i++)
            {
                Release(styles[i]);
            }

            if (Buttons != null)
            {
                for (int i = 0; i < Buttons.Length; i++)
                {
                    Release(Buttons[i]);
                }
            }

            Object.Destroy(skin);
            skin = null;
        }

        private static void Release(GUIStyle style)
        {
            if (style == null)
            {
                return;
            }

            GUIStyleState[] states = { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused };
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].background != null)
                {
                    Object.Destroy(states[i].background);
                    states[i].background = null;
                }
            }
        }

        private static GUISkin Make(int t, int body)
        {
            GUISkin made = ScriptableObject.CreateInstance<GUISkin>();
            made.name = "SummerSync";
            made.hideFlags = HideFlags.HideAndDontSave;
            Color edge = UiColors.White;
            Color soft = UiColors.Alpha(UiColors.White, 0.55f);

            made.label = Words(UiColors.White, TextAnchor.UpperLeft, true);
            made.label.padding = new RectOffset(2, 2, 2, 2);

            made.box = Framed(UiColors.Alpha(UiColors.Maroon, 0.96f), edge, t);
            Colour(made.box, UiColors.White);
            made.box.alignment = TextAnchor.UpperCenter;
            made.box.padding = new RectOffset(8, 8, 6, 6);

            made.button = Framed(UiColors.MaroonDeep, soft, t);
            made.button.hover.background = Picture(UiColors.MaroonLight, edge, t);
            made.button.active.background = Picture(UiColors.MaroonDark, UiColors.Yellow, t);
            made.button.onNormal.background = Picture(UiColors.Maroon, UiColors.Yellow, t);
            made.button.onHover.background = Picture(UiColors.MaroonLight, UiColors.Yellow, t);
            made.button.onActive.background = Picture(UiColors.MaroonDark, UiColors.Yellow, t);
            Colour(made.button, UiColors.Yellow);
            made.button.hover.textColor = UiColors.White;
            made.button.onHover.textColor = UiColors.White;
            made.button.alignment = TextAnchor.MiddleCenter;
            made.button.padding = new RectOffset(6, 6, 3, 3);
            made.button.margin = new RectOffset(2, 2, 2, 2);

            made.toggle = Framed(UiColors.Alpha(Color.black, 0.4f), edge, t);
            made.toggle.onNormal.background = Picture(UiColors.Yellow, UiColors.Yellow, t);
            made.toggle.onHover.background = Picture(UiColors.Yellow, UiColors.White, t);
            made.toggle.onActive.background = Picture(UiColors.GameYellow, UiColors.Yellow, t);
            made.toggle.hover.background = Picture(UiColors.Alpha(Color.black, 0.5f), UiColors.Yellow, t);
            Colour(made.toggle, UiColors.White);
            made.toggle.onNormal.textColor = Color.black;
            made.toggle.alignment = TextAnchor.MiddleCenter;
            made.toggle.padding = new RectOffset(4, 4, 2, 2);

            made.textField = Field(t, false);
            made.textArea = Field(t, true);

            made.window = Framed(UiColors.Maroon, edge, t);
            made.window.onNormal.background = Picture(UiColors.Maroon, UiColors.Yellow, t);
            Colour(made.window, UiColors.White);
            made.window.alignment = TextAnchor.UpperCenter;
            made.window.padding = new RectOffset(10, 10, 28, 10);
            made.window.fontStyle = FontStyle.Bold;

            int bar = Mathf.Max(6, t * 4);
            made.horizontalScrollbar = Framed(UiColors.Alpha(Color.black, 0.35f), UiColors.Alpha(Color.black, 0.35f), 1);
            made.horizontalScrollbar.fixedHeight = bar;
            made.horizontalScrollbarThumb = Framed(UiColors.Alpha(UiColors.White, 0.55f), UiColors.Alpha(UiColors.White, 0.55f), 1);
            made.horizontalScrollbarThumb.hover.background = Picture(UiColors.Yellow, UiColors.Yellow, 1);
            made.horizontalScrollbarThumb.active.background = Picture(UiColors.Yellow, UiColors.Yellow, 1);
            made.horizontalScrollbarThumb.fixedHeight = bar;
            made.horizontalScrollbarLeftButton = new GUIStyle();
            made.horizontalScrollbarRightButton = new GUIStyle();
            made.verticalScrollbar = Framed(UiColors.Alpha(Color.black, 0.35f), UiColors.Alpha(Color.black, 0.35f), 1);
            made.verticalScrollbar.fixedWidth = bar;
            made.verticalScrollbarThumb = Framed(UiColors.Alpha(UiColors.White, 0.55f), UiColors.Alpha(UiColors.White, 0.55f), 1);
            made.verticalScrollbarThumb.hover.background = Picture(UiColors.Yellow, UiColors.Yellow, 1);
            made.verticalScrollbarThumb.active.background = Picture(UiColors.Yellow, UiColors.Yellow, 1);
            made.verticalScrollbarThumb.fixedWidth = bar;
            made.verticalScrollbarUpButton = new GUIStyle();
            made.verticalScrollbarDownButton = new GUIStyle();

            made.horizontalSlider = Framed(UiColors.Alpha(Color.black, 0.45f), soft, 1);
            made.horizontalSlider.fixedHeight = bar;
            made.horizontalSlider.margin = new RectOffset(4, 4, 6, 6);
            made.horizontalSliderThumb = Framed(UiColors.Yellow, Color.black, 1);
            made.horizontalSliderThumb.fixedWidth = bar * 2;
            made.horizontalSliderThumb.fixedHeight = bar * 2;
            made.horizontalSliderThumb.overflow = new RectOffset(0, 0, bar / 2, bar / 2);
            made.verticalSlider = Framed(UiColors.Alpha(Color.black, 0.45f), soft, 1);
            made.verticalSlider.fixedWidth = bar;
            made.verticalSliderThumb = Framed(UiColors.Yellow, Color.black, 1);
            made.verticalSliderThumb.fixedWidth = bar * 2;
            made.verticalSliderThumb.fixedHeight = bar * 2;
            made.verticalSliderThumb.overflow = new RectOffset(bar / 2, bar / 2, 0, 0);

            made.scrollView = new GUIStyle();
            made.customStyles = new GUIStyle[0];
            made.settings.cursorColor = UiColors.Yellow;
            made.settings.selectionColor = new Color(1f, 1f, 0f, 0.35f);
            made.settings.doubleClickSelectsWord = true;
            made.settings.tripleClickSelectsLine = true;

            // The kit's buttons: on the plate, the main one, and on paper (ink, and a stamp).
            Buttons = new GUIStyle[4];
            Buttons[(int)UiButton.Plate] = made.button;
            GUIStyle main = Framed(UiColors.Yellow, UiColors.Yellow, t);
            main.hover.background = Picture(UiColors.White, UiColors.White, t);
            main.active.background = Picture(UiColors.GameYellow, UiColors.GameYellow, t);
            Buttons[(int)UiButton.Main] = main;
            GUIStyle ink = Framed(UiColors.Alpha(UiColors.Ink, 0.04f), UiColors.Alpha(UiColors.Ink, 0.8f), t);
            ink.hover.background = Picture(UiColors.Alpha(UiColors.Ink, 0.12f), UiColors.Ink, t);
            ink.active.background = Picture(UiColors.Alpha(UiColors.Ink, 0.22f), UiColors.Ink, t);
            Buttons[(int)UiButton.Ink] = ink;
            GUIStyle stamp = Framed(UiColors.Alpha(UiColors.Stamp, 0.06f), UiColors.Stamp, t + 1);
            stamp.hover.background = Picture(UiColors.Alpha(UiColors.Stamp, 0.16f), UiColors.Stamp, t + 1);
            stamp.active.background = Picture(UiColors.Alpha(UiColors.Stamp, 0.3f), UiColors.Stamp, t + 1);
            Buttons[(int)UiButton.Stamp] = stamp;
            Bare = new GUIStyle();

            SetFont(made, body);
            return made;
        }

        // The skin's own words: the stand-in, at the kit's size and bold on buttons when it is a dynamic font; a font of one
        // size takes no size or style (Unity warns for each letter it draws so), and is drawn at its own.
        private static void SetFont(GUISkin made, int body)
        {
            Font font = UiFonts.StandIn;
            bool sized = font != null && font.dynamic;
            made.font = font;
            GUIStyle[] worded = { made.label, made.box, made.button, made.toggle, made.textField, made.textArea, made.window };
            for (int i = 0; i < worded.Length; i++)
            {
                worded[i].font = font;
                worded[i].fontSize = sized ? body : 0;
                worded[i].fontStyle = FontStyle.Normal;
            }

            made.button.fontStyle = sized ? FontStyle.Bold : FontStyle.Normal;
            made.window.fontStyle = sized ? FontStyle.Bold : FontStyle.Normal;
            made.window.fontSize = sized ? body + 2 : 0;
        }

        private static GUIStyle Words(Color colour, TextAnchor anchor, bool wrap)
        {
            var style = new GUIStyle { alignment = anchor, wordWrap = wrap, richText = false, clipping = TextClipping.Clip };
            Colour(style, colour);
            return style;
        }

        private static GUIStyle Field(int t, bool area)
        {
            GUIStyle style = Framed(UiColors.Alpha(Color.black, 0.5f), UiColors.Alpha(UiColors.White, 0.6f), t);
            style.hover.background = Picture(UiColors.Alpha(Color.black, 0.55f), UiColors.White, t);
            style.focused.background = Picture(UiColors.Alpha(Color.black, 0.6f), UiColors.Yellow, t);
            style.onNormal.background = style.normal.background;
            Colour(style, UiColors.White);
            style.alignment = area ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            style.wordWrap = area;
            style.clipping = TextClipping.Clip;
            style.padding = new RectOffset(6, 6, 3, 3);
            style.margin = new RectOffset(2, 2, 2, 2);
            return style;
        }

        // A style with a framed background, cut so the frame keeps its thickness at any size.
        private static GUIStyle Framed(Color fill, Color edge, int t)
        {
            var style = new GUIStyle { border = new RectOffset(t, t, t, t), richText = false };
            style.normal.background = Picture(fill, edge, t);
            return style;
        }

        private static void Colour(GUIStyle style, Color colour)
        {
            style.normal.textColor = colour;
            style.hover.textColor = colour;
            style.active.textColor = colour;
            style.focused.textColor = colour;
            style.onNormal.textColor = colour;
            style.onHover.textColor = colour;
            style.onActive.textColor = colour;
            style.onFocused.textColor = colour;
        }

        // A square of a fill with an edge t pixels thick, sharp at any size (point filtered, cut by its border).
        internal static Texture2D Picture(Color fill, Color edge, int t)
        {
            int size = (t * 2) + 2;
            var texture = new Texture2D(size, size, TextureFormat.ARGB32, false)
            {
                name = "SummerSync ui frame",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x < t || y < t || x >= size - t || y >= size - t;
                    pixels[(y * size) + x] = border ? edge : fill;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }
    }
}
