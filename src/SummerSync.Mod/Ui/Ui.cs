using HutongGames.PlayMaker;
using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>The kinds of the kit's buttons.</summary>
    internal enum UiButton
    {
        /// <summary>On a window's plate: framed, the game's yellow capitals.</summary>
        Plate = 0,

        /// <summary>The main thing of a window: yellow, black capitals.</summary>
        Main = 1,

        /// <summary>On paper: framed in ink.</summary>
        Ink = 2,

        /// <summary>On paper, the main thing: a red rubber stamp.</summary>
        Stamp = 3,
    }

    /// <summary>
    /// The mod's UI kit: everything a window of the mod's draws, in My Summer Car's own look (docs/ESTILO_UI.md). A window
    /// calls <see cref="Begin"/> once at the top of its OnGUI and then only the kit's helpers: plates and papers, titles, rows,
    /// buttons, tabs, fields, the key line, the top left's lines, tags over heads and marks on the map. Sizes are laid out
    /// for 1080 lines (<see cref="U"/>) and text sizes come from its role (<see cref="Px"/>). Nothing allocates per frame
    /// while what is shown stays the same.
    /// </summary>
    internal static partial class Ui
    {
        private static readonly int[] RolePx = new int[(int)UiRole.Big + 1];
        private static int sizedFor = -1;
        private static FsmString gameLine;
        private static int gameLineSerial = -1;
        private static string level;
        private static int levelSerial;

        /// <summary>One pixel at 1080 lines, on this screen.</summary>
        public static float Unit { get; private set; } = 1f;

        /// <summary>How thick the frames are on this screen (the game's tables: two pixels at 1080 lines).</summary>
        public static int Line { get; private set; } = 2;

        /// <summary>The kit's skin, after <see cref="Begin"/>.</summary>
        public static GUISkin Skin { get; private set; }

        /// <summary>
        /// At the top of an OnGUI that draws with the kit: the sizes for this screen, the game's fonts (looked for while
        /// missing) and the kit's skin as <see cref="GUI.skin"/>.
        /// </summary>
        public static void Begin()
        {
            hudTaken = 0;
            Size();
            UiFonts.Look(false);
            Skin = UiSkin.For(Line, RolePx[(int)UiRole.Body]);
            GUI.skin = Skin;
        }

        // The sizes for this screen, worked out again when its height changes.
        private static void Size()
        {
            int height = Screen.height;
            if (height == sizedFor)
            {
                return;
            }

            sizedFor = height;
            Unit = UiScale.Unit(height);
            Line = UiScale.Frame(height);
            for (int i = 0; i < RolePx.Length; i++)
            {
                RolePx[i] = UiScale.Pixels((UiRole)i, height);
            }
        }

        /// <summary>A length laid out for 1080 lines, on this screen, in whole pixels.</summary>
        public static float U(float atReference)
        {
            Size();
            return Mathf.Round(atReference * Unit);
        }

        /// <summary>The text size of a role on this screen.</summary>
        public static int Px(UiRole role)
        {
            Size();
            return RolePx[(int)role];
        }

        /// <summary>How tall a row of that role's text is on this screen.</summary>
        public static float RowOf(UiRole role)
        {
            return Mathf.Round(Px(role) * 1.5f);
        }

        // ---- Flat things

        /// <summary>A flat colour.</summary>
        public static void Fill(Rect area, Color color)
        {
            if (Event.current.type != EventType.Repaint || area.width <= 0f || area.height <= 0f)
            {
                return;
            }

            Color was = GUI.color;
            GUI.color = new Color(color.r * was.r, color.g * was.g, color.b * was.b, color.a * was.a);
            GUI.DrawTexture(area, UiArt.Solid);
            GUI.color = was;
        }

        /// <summary>A frame inside the edge of an area, so thick.</summary>
        public static void Frame(Rect area, Color color, float thickness)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            float t = Mathf.Max(1f, thickness);
            Fill(new Rect(area.x, area.y, area.width, t), color);
            Fill(new Rect(area.x, area.yMax - t, area.width, t), color);
            Fill(new Rect(area.x, area.y + t, t, area.height - (2f * t)), color);
            Fill(new Rect(area.xMax - t, area.y + t, t, area.height - (2f * t)), color);
        }

        /// <summary>The plate of a window: the game's menu, its maroon with a hard black shadow down and right.</summary>
        public static void Plate(Rect area)
        {
            Cover(area);
            float drop = U(7f);
            Fill(new Rect(area.x + drop, area.y + drop, area.width, area.height), new Color(0f, 0f, 0f, 0.55f));
            Fill(area, UiColors.Maroon);
        }

        /// <summary>One of the game's tables on the plate: a white frame, with a fill if given.</summary>
        public static void Table(Rect area, Color fill)
        {
            Fill(area, fill);
            Frame(area, UiColors.White, Line);
        }

        /// <summary>One of the game's tables on the plate: a white frame.</summary>
        public static void Table(Rect area)
        {
            Frame(area, UiColors.White, Line);
        }

        /// <summary>A black box of the game's top left: small things over the world.</summary>
        public static void HudBox(Rect area)
        {
            Fill(area, UiColors.Hud);
        }

        /// <summary>A paper (a fine, a bill, a receipt): the game's paper when it is loaded, with a soft shadow under it.</summary>
        public static void Paper(Rect area)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Cover(area);

            float drop = U(5f);
            Fill(new Rect(area.x + drop, area.y + drop, area.width, area.height), new Color(0f, 0f, 0f, 0.35f));
            Fill(new Rect(area.x + (drop * 0.5f), area.y + (drop * 0.5f), area.width, area.height), new Color(0f, 0f, 0f, 0.25f));
            Texture2D paper = UiArt.Paper;

            // The game's paper once over the card, cut to its shape (never stretched); the kit's, repeated at its own size.
            float tile = UiArt.PaperIsGame ? Mathf.Max(area.width, area.height) : U(256f);
            Color was = GUI.color;
            GUI.color = UiArt.PaperIsGame ? new Color(was.r * 0.98f, was.g * 0.97f, was.b * 0.93f, was.a) : was;
            GUI.DrawTextureWithTexCoords(area, paper, new Rect(0f, 0f, area.width / tile, area.height / tile));
            GUI.color = was;
            Frame(area, UiColors.Alpha(UiColors.Ink, 0.18f), 1f);
        }

        /// <summary>A rule across a paper or a plate.</summary>
        public static void Rule(Rect area, Color color)
        {
            Fill(new Rect(area.x, Mathf.Round(area.y + (area.height * 0.5f)), area.width, Mathf.Max(1f, Line * 0.5f)), color);
        }

        // ---- Windows

        /// <summary>
        /// A window: the plate, and its name in white capitals in a framed header (the game's "SETTINGS MENU"), with a line
        /// of its own at the right of the header if given. Returns the area under the header, inside the margins.
        /// </summary>
        public static Rect Window(Rect area, UiText title, UiText right = null)
        {
            Plate(area);
            float pad = U(12f);
            float head = RowOf(UiRole.Title);
            var header = new Rect(area.x + pad, area.y + pad, area.width - (2f * pad), head);
            Table(header);
            Label(new Rect(header.x + U(14f), header.y, header.width - U(28f), header.height), title, UiFace.Caps, UiRole.Title, UiColors.White, TextAnchor.MiddleLeft, true);
            if (right != null)
            {
                Label(new Rect(header.x + U(14f), header.y, header.width - U(28f), header.height), right, UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleRight, true);
            }

            return new Rect(area.x + pad, header.yMax + pad, area.width - (2f * pad), area.yMax - header.yMax - (2f * pad));
        }

        /// <summary>A part's heading: the game's yellow capitals, shadowed.</summary>
        public static void Heading(Rect area, UiText text, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            Label(area, text, UiFace.Caps, UiRole.Heading, UiColors.Yellow, anchor, true);
        }

        /// <summary>What a window says, in the subtitles' letters.</summary>
        public static void Body(Rect area, UiText text, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            Label(area, text, UiFace.Body, UiRole.Body, color, anchor, false);
        }

        // ---- The game's line for what is looked at

        /// <summary>
        /// The line of what the use key does, where the game writes its own ("ENTER DRIVING MODE", just under the crosshair),
        /// in its white capitals with their shadow, each "[F]" as a key cap; a line lower while the game writes its own. With
        /// an icon, the game's icon at the crosshair.
        /// </summary>
        public static void Prompt(UiText text, UiIcon icon = UiIcon.None)
        {
            if (text == null || text.Text.Length == 0 || Event.current.type != EventType.Repaint || (BigMapOpen && !slipping))
            {
                return;
            }

            int px = Px(UiRole.Prompt);
            float row = Mathf.Round(px * 1.5f);
            int lines = KeyLines(text);
            float top = Mathf.Round((Screen.height * PromptAt) - (row * 0.5f));
            if (GameLineShown())
            {
                top += Mathf.Round(row * 1.1f);
            }

            if (promptFrame == Time.frameCount)
            {
                // Another line of the mod's in this frame already (two stages at once): this one goes under it, not on it.
                top = Mathf.Max(top, promptBelow);
            }

            var area = new Rect(0f, top, Screen.width, row * lines);
            float wide = KeyLineWidth(text, px);
            var drawn = new Rect(Mathf.Round((Screen.width - wide) * 0.5f), area.y, wide, area.height);
            if (promptFrame == Time.frameCount)
            {
                float left = Mathf.Min(promptDrawn.x, drawn.x);
                float right = Mathf.Max(promptDrawn.xMax, drawn.xMax);
                drawn = new Rect(left, promptDrawn.y, right - left, drawn.yMax - promptDrawn.y);
            }

            promptDrawn = drawn;
            promptFrame = Time.frameCount;
            promptBelow = area.yMax + Mathf.Round(row * 0.1f);
            KeyLine(area, text, px, UiColors.White, TextAnchor.MiddleCenter, true);
            if (icon != UiIcon.None)
            {
                float size = U(32f);
                Icon(new Rect(Mathf.Round((Screen.width - size) * 0.5f), Mathf.Round((Screen.height - size) * 0.5f), size, size), icon, UiColors.White);
            }
        }

        /// <summary>
        /// Where the middle of the game's line for what the use key does is (GUI/Indicators/Interaction), as a part of the
        /// screen's height (its camera is orthographic: the same part on any screen).
        /// </summary>
        public static float PromptAt = 0.552f;

        /// <summary>
        /// The frame a slip (<see cref="Slip"/>) was last drawn in: while one is up the use key answers it, so a line that would
        /// say the key does something else (the menu over a player, "[F] Edu") is not drawn.
        /// </summary>
        public static int SlipFrame = -1;

        /// <summary>The frame the big map (F9) was last drawn in: set by the map.</summary>
        public static int BigMapFrame = -1;

        /// <summary>
        /// Whether the big map is open (drawn in this frame or the last): nothing of the mod's that belongs to the world in
        /// front of the player (the line of the use key, the tags over heads, the news) is drawn over it.
        /// </summary>
        public static bool BigMapOpen
        {
            get { return BigMapFrame >= Time.frameCount - 1; }
        }

        // A slip's keys are drawn as the line of the use key: the slip stays over the big map, and its keys with it.
        private static bool slipping;

        // The frame the line of the use key was last drawn in, and below it: a second one goes there. Where its words are (both
        // lines', when two were drawn), for the tags over heads to keep off.
        private static int promptFrame = -1;
        private static float promptBelow;
        private static Rect promptDrawn;

        // The plates and papers drawn in this frame's painting (windows, the menu over a player, papers), for what is drawn
        // after them where they are (a row of the top left, drawn by a stage after another's window): it is left out, as if
        // under the window.
        private static readonly Rect[] Covered = new Rect[8];
        private static int coveredCount;
        private static int coveredFrame = -1;

        // The last frame's, for a row drawn before a window in the painting (the police's under the services' window): a
        // window there last frame is there now (a row comes back a frame late when it closes).
        private static readonly Rect[] LastCovered = new Rect[8];
        private static int lastCoveredCount;
        private static int lastCoveredFrame = -1;

        private static void RollCovered()
        {
            if (coveredFrame == Time.frameCount)
            {
                return;
            }

            System.Array.Copy(Covered, LastCovered, coveredCount);
            lastCoveredCount = coveredCount;
            lastCoveredFrame = coveredFrame;
            coveredFrame = Time.frameCount;
            coveredCount = 0;
        }

        /// <summary>
        /// Something of the mod's over that place in this frame's painting (a window, a paper, the big map): the rows of the top
        /// left that would fall on it are left out (<see cref="Covers"/>).
        /// </summary>
        public static void Cover(Rect area)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            RollCovered();
            if (coveredCount < Covered.Length)
            {
                Covered[coveredCount++] = area;
            }
        }

        /// <summary>
        /// Where a window of that height starts: below the small map at the top right (the top 27 % of the screen) when the
        /// screen has room for it, else in the middle.
        /// </summary>
        public static float WindowTop(float height)
        {
            float top = Mathf.Max((Screen.height - height) * 0.5f, Mathf.Min(Screen.height * 0.28f, Screen.height - height - U(16f)));
            return Mathf.Round(Mathf.Max(0f, top));
        }

        /// <summary>Whether a plate or a paper of the mod's lies over that place: drawn already in this frame's painting, or in the last frame's.</summary>
        public static bool Covers(Rect place)
        {
            RollCovered();
            for (int i = 0; i < coveredCount; i++)
            {
                if (Covered[i].Overlaps(place))
                {
                    return true;
                }
            }

            if (lastCoveredFrame != Time.frameCount - 1)
            {
                return false;
            }

            for (int i = 0; i < lastCoveredCount; i++)
            {
                if (LastCovered[i].Overlaps(place))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether the game writes its own line for what is looked at now (GUIinteraction).</summary>
        public static bool GameLineShown()
        {
            int serial = LevelSerial;
            if (serial != gameLineSerial)
            {
                gameLineSerial = serial;
                gameLine = Level == "GAME" ? FsmVariables.GlobalVariables.FindFsmString("GUIinteraction") : null;
            }

            return gameLine != null && !string.IsNullOrEmpty(gameLine.Value);
        }

        /// <summary>The scene now, read once a scene (Unity makes a new string each time it is asked).</summary>
        public static string Level
        {
            get
            {
                ReadLevel();
                return level;
            }
        }

        /// <summary>Goes up with each scene: what the kit read from a scene is read again from the next.</summary>
        public static int LevelSerial
        {
            get
            {
                ReadLevel();
                return levelSerial;
            }
        }

        private static void ReadLevel()
        {
            if (level == null)
            {
                level = Application.loadedLevelName;
                levelSerial++;
            }
        }

        /// <summary>A scene was loaded (from the driver's OnLevelWasLoaded).</summary>
        public static void LevelLoaded()
        {
            level = null;
            UiFonts.PrepareSystem();
        }

        // ---- The top left, as the game's

        /// <summary>A label of the game's top left: its yellow italic capitals, right aligned and shadowed (THIRST).</summary>
        public static void HudLabel(Rect area, UiText text, TextAnchor anchor = TextAnchor.MiddleRight)
        {
            Label(area, text, UiFace.Caps, UiRole.Hud, UiColors.GameYellow, anchor, true);
        }

        /// <summary>A value of the game's top left: white capitals on a black box (MONEY 2676).</summary>
        public static void HudValue(Rect area, UiText text, Color color)
        {
            HudBox(area);
            Label(new Rect(area.x + U(5f), area.y, area.width - U(10f), area.height), text, UiFace.Caps, UiRole.Hud, color, TextAnchor.MiddleLeft, false);
        }

        /// <summary>A short word on a coloured chip (MONDAY on black; POLICE on blue).</summary>
        public static void Chip(Rect area, UiText text, Color fill, Color color, UiRole role = UiRole.Small)
        {
            Fill(area, fill);
            Label(area, text, UiFace.Caps, role, color, TextAnchor.MiddleCenter, false);
        }

        /// <summary>How wide a chip of these words is.</summary>
        public static float ChipWidth(UiText text, UiRole role = UiRole.Small)
        {
            return Measure(text, UiFace.Caps, role).x + U(12f);
        }

        // ---- Over heads, in the middle, on the map

        /// <summary>
        /// A player's tag over their head: the name in the subtitles' letters, white and shadowed, and over it the role on
        /// its colour's chip. The point is the top of the head on screen; <paramref name="size"/> shrinks it with distance.
        /// </summary>
        public static void Tag(Vector2 point, UiText name, UiText role, Color roleColor, float size = 1f)
        {
            Tag(point, name, role, roleColor, null, UiColors.White, size);
        }

        /// <summary>
        /// A player's tag with up to two chips over the name: the role (the police, a trade, "WANTED" for an officer), and over
        /// it their group ("MY GROUP", "GROUP 3"), each on its colour.
        /// </summary>
        public static void Tag(Vector2 point, UiText name, UiText role, Color roleColor, UiText group, Color groupColor, float size)
        {
            if (Event.current.type != EventType.Repaint || name == null || BigMapOpen)
            {
                return;
            }

            int px = Mathf.Max(10, Mathf.RoundToInt(Px(UiRole.Tag) * size));
            Vector2 extent = Measure(name, UiFace.Body, px);
            var area = ClearOfPrompt(new Rect(Mathf.Round(point.x - (extent.x * 0.5f)), Mathf.Round(point.y - extent.y), extent.x, extent.y));
            Label(area, name, UiFace.Body, px, UiColors.White, TextAnchor.MiddleCenter, true);
            int chipPx = Mathf.Max(9, Mathf.RoundToInt(px * 0.8f));
            float top = TagChip(point.x, area.y, role, roleColor, chipPx);
            TagChip(point.x, top, group, groupColor, chipPx);
        }

        // A tag's name over the line of the use key, not on it: the player looked at from 4 or 5 m has their head about the
        // middle of the screen, and their name lay on the line that says what F does with them ("Edu 4 m" on "[F] EDU -
        // WANTED", seen in the game). The line drawn in this frame, or in the last one for a tag drawn before it.
        private static Rect ClearOfPrompt(Rect area)
        {
            if (promptFrame < Time.frameCount - 1)
            {
                return area;
            }

            float gap = U(4f);
            Rect line = promptDrawn;
            bool across = area.xMax > line.x - gap && area.x < line.xMax + gap;
            bool down = area.yMax > line.y - gap && area.y < line.yMax + gap;
            if (across && down)
            {
                area.y = Mathf.Round(line.y - gap - area.height);
            }

            return area;
        }

        // A chip of a tag, centred over that bottom; where its top is (the bottom itself if there is no word).
        private static float TagChip(float centre, float bottom, UiText word, Color color, int px)
        {
            if (word == null || word.Text.Length == 0)
            {
                return bottom;
            }

            Vector2 extent = Measure(word, UiFace.Caps, px);
            float height = Mathf.Round(extent.y * 0.82f);
            var chip = new Rect(Mathf.Round(centre - (extent.x * 0.5f) - U(5f)), bottom - height - U(2f), extent.x + U(10f), height);
            Fill(chip, UiColors.Alpha(color, 0.9f));
            Label(chip, word, UiFace.Caps, px, UiColors.White, TextAnchor.MiddleCenter, false);
            return chip.y;
        }

        /// <summary>
        /// A slip of paper low on the screen (above the game's own lines there), for what the use key answers now: a fine, a
        /// bill, an offer, an officer's ask. Its heading printed, an amount written by hand at the right (or none), what it is
        /// about typed and wrapped, and the keys as the game's line of the use key ("[F] Pay     [Backspace] Do not pay").
        /// Where the slip is, for what must stay above it (the chat's lines).
        /// </summary>
        public static Rect Slip(UiText title, UiText amount, UiText body, UiText keys)
        {
            SlipFrame = Time.frameCount;
            float width = Mathf.Min(Screen.width - U(40f), U(640f));
            float pad = U(14f);
            float inner = width - (2f * pad);
            float head = RowOf(UiRole.Heading);
            int bodyPx = Px(UiRole.Body);
            float words = body == null ? 0f : Mathf.Max(RowOf(UiRole.Body), ParagraphHeight(body, UiFace.Type, bodyPx, inner));
            float height = pad + head + words + pad;
            float bottom = Mathf.Round(Screen.height * 0.8f);
            var slip = new Rect(Mathf.Round((Screen.width - width) * 0.5f), bottom - height, width, height);
            Paper(slip);
            var top = new Rect(slip.x + pad, slip.y + pad, inner, head);
            float amountWidth = 0f;
            int amountPx = Mathf.RoundToInt(Px(UiRole.Heading) * 1.2f);
            if (amount != null && amount.Text.Length > 0)
            {
                amountWidth = Measure(amount, UiFace.Hand, amountPx).x + U(12f);
                Label(top, amount, UiFace.Hand, amountPx, UiColors.Pen, TextAnchor.MiddleRight, false);
            }

            Label(new Rect(top.x, top.y, Mathf.Max(U(40f), top.width - amountWidth), top.height), title, UiFace.Print, UiRole.Heading, UiColors.Ink);
            if (body != null)
            {
                Paragraph(new Rect(slip.x + pad, top.yMax, inner, words), body, UiFace.Type, bodyPx, UiColors.Ink, TextAnchor.MiddleLeft, false);
            }

            if (keys != null)
            {
                slipping = true;
                Prompt(keys);
                slipping = false;
            }

            return slip;
        }

        /// <summary>A line in the middle of the screen, as the game's subtitles: its letters, wrapped and shadowed.</summary>
        public static float Note(Rect area, UiText text, Color color)
        {
            int px = Px(UiRole.Note);
            float height = ParagraphHeight(text, UiFace.Body, px, area.width);
            Paragraph(new Rect(area.x, area.y, area.width, height), text, UiFace.Body, px, color, TextAnchor.UpperCenter, true);
            return height;
        }

        /// <summary>An icon, tinted.</summary>
        public static void Icon(Rect area, UiIcon icon, Color color)
        {
            Texture2D picture = UiArt.Of(icon);
            if (picture == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Color was = GUI.color;
            GUI.color = new Color(color.r * was.r, color.g * was.g, color.b * was.b, color.a * was.a);
            GUI.DrawTexture(area, picture, ScaleMode.ScaleToFit, true);
            GUI.color = was;
        }

        /// <summary>
        /// A mark on the map: a shape of that size around a point, with a black edge so it reads on any ground; turned so
        /// many degrees (clockwise, 0 up) for the arrow.
        /// </summary>
        public static void Mark(Vector2 centre, float size, UiIcon shape, Color fill, float degrees = 0f, bool edge = true)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Matrix4x4 was = GUI.matrix;
            if (degrees != 0f)
            {
                GUIUtility.RotateAroundPivot(degrees, centre);
            }

            if (edge)
            {
                float outer = size + (2f * Mathf.Max(1f, Line));
                Icon(new Rect(centre.x - (outer * 0.5f), centre.y - (outer * 0.5f), outer, outer), shape, new Color(0f, 0f, 0f, 0.85f * fill.a));
            }

            Icon(new Rect(centre.x - (size * 0.5f), centre.y - (size * 0.5f), size, size), shape, fill);
            GUI.matrix = was;
        }

        /// <summary>A place's name on the map: small, on a dark chip, beside its mark.</summary>
        public static void MapLabel(Vector2 at, UiText text, Color color)
        {
            int px = Px(UiRole.Small);
            Vector2 extent = Measure(text, UiFace.Body, px);
            var area = new Rect(Mathf.Round(at.x), Mathf.Round(at.y - (extent.y * 0.5f)), extent.x + U(8f), extent.y);
            Fill(area, new Color(0f, 0f, 0f, 0.62f));
            Label(area, text, UiFace.Body, px, color, TextAnchor.MiddleCenter, false);
        }
    }
}
