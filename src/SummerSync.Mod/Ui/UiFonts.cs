using System.Text;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>The kinds of letters the mod's screens use, each one of the game's own fonts.</summary>
    internal enum UiFace
    {
        /// <summary>The game's capitals (FugazOne): "ENTER DRIVING MODE", the top left, the menu. Titles, buttons, the key line.</summary>
        Caps = 0,

        /// <summary>The game's subtitles (Dosis SemiBold): what a window says, its lists, the lines in the middle.</summary>
        Body = 1,

        /// <summary>A printed heading (Heebo Black, the game's credits): the head of a paper.</summary>
        Print = 2,

        /// <summary>A typewriter (Courier 10 Bold, the game's traffic ticket and bills): what is printed on a paper.</summary>
        Type = 3,

        /// <summary>Handwriting (Rage Italic, the name on the magazine's order form): what is written on a paper by hand.</summary>
        Hand = 4,
    }

    /// <summary>
    /// The game's fonts, found in the running game by the names its files give them (they are never copied into the mod),
    /// and what stands in for one that is not loaded: the system's sans-serif opened as a dynamic font (any size, bold and
    /// italic), in a style close to it. Unity 5.0's built-in Arial is not dynamic (one size, no bold: a size or a style asked
    /// of it makes Unity warn, "Font size and style overrides are only supported for dynamic fonts", once a letter), so it
    /// only stands in when the system has none, and is then drawn scaled like the game's. In the main menu the subtitles'
    /// font is not loaded; the others come with the world and stay (the mod holds them). The event signs letter with the same
    /// system font (<see cref="System"/>): one loader.
    /// </summary>
    internal static class UiFonts
    {
        /// <summary>How many faces there are; a face's slot for its stand-in is this plus the face.</summary>
        public const int Faces = 5;

        // The names of the fonts in the game's files (FINDINGS, "La interfaz del mod").
        private static readonly string[] Names = { "FugazOne-Regular", "Dosis-SemiBold", "Heebo-Black", "Cour10Bd", "RAGE" };

        // How the stand-in draws each face.
        private static readonly FontStyle[] StandInStyles = { FontStyle.BoldAndItalic, FontStyle.Normal, FontStyle.Bold, FontStyle.Bold, FontStyle.Italic };

        // The system fonts tried, in order, for the stand-in and the event signs.
        private static readonly string[] SystemNames = { "Arial", "Liberation Sans", "DejaVu Sans", "Verdana" };

        private static readonly Font[] Found = new Font[Faces];
        private static Font standIn;
        private static Font system;
        private static bool systemLooked;
        private static bool useGame = true;
        private static float nextLook;
        private static int looks;

        /// <summary>Goes up whenever what a face draws with changes: the styles and the laid out texts are made again.</summary>
        public static int Version { get; private set; }

        /// <summary>Whether the game's fonts are used (the stand-in for all when not: <c>ss ui font unity</c>, to compare).</summary>
        public static bool UseGame
        {
            get
            {
                return useGame;
            }

            set
            {
                if (useGame != value)
                {
                    useGame = value;
                    Version++;
                }
            }
        }

        /// <summary>Every text is laid out again on its next draw (after a setting of the accents changed).</summary>
        public static void Relayout()
        {
            Version++;
        }

        /// <summary>
        /// The stand-in for every face and the font of the skin's own words: the system's font (dynamic), or Unity's built-in
        /// Arial if the system has none (not dynamic: <see cref="StandInDynamic"/>).
        /// </summary>
        public static Font StandIn
        {
            get
            {
                Font open = System;
                if (open != null)
                {
                    return open;
                }

                if (standIn == null)
                {
                    standIn = Resources.GetBuiltinResource(typeof(Font), "Arial.ttf") as Font;
                }

                return standIn;
            }
        }

        /// <summary>Whether the stand-in takes a size and a style (a dynamic font); if not, it is drawn scaled.</summary>
        public static bool StandInDynamic
        {
            get
            {
                Font font = StandIn;
                return font != null && font.dynamic;
            }
        }

        /// <summary>
        /// The system's sans-serif as a dynamic font, opened once (a few hundred milliseconds: <see cref="PrepareSystem"/> at a
        /// level load) and kept across scenes; null if the system has none. The kit's stand-in and the event signs' letters.
        /// </summary>
        public static Font System
        {
            get
            {
                if (!ReferenceEquals(system, null) && system == null)
                {
                    // Destroyed (an unload of unused assets): opened again.
                    system = null;
                    systemLooked = false;
                }

                if (system == null && !systemLooked)
                {
                    systemLooked = true;
                    try
                    {
                        system = Font.CreateDynamicFontFromOSFont(SystemNames, 48);
                    }
                    catch (global::System.Exception)
                    {
                        system = null;
                    }

                    if (system != null && !system.dynamic)
                    {
                        system = null;
                    }

                    if (system != null)
                    {
                        system.name = "SummerSync letters";
                        system.hideFlags = HideFlags.HideAndDontSave;
                    }

                    Version++;
                }

                return system;
            }
        }

        /// <summary>Opens the system's font now (at a level load, where its few hundred milliseconds are not seen).</summary>
        public static void PrepareSystem()
        {
            Font font = System;
            if (font == null)
            {
                return;
            }

            // Its letters asked for now, in each face's style, at its own size (the only one the kit asks of it): its texture
            // grows here, at the load, and not in the middle of play, where each growth brought a burst of Unity's font
            // warnings (seen in the game with the stand-in asked for each size).
            for (int i = 0; i < StandInStyles.Length; i++)
            {
                font.RequestCharactersInTexture(Letters, 0, StandInStyles[i]);
            }
        }

        // The letters asked of the stand-in at a load: printable ASCII and what Spanish and the game's names add.
        private static readonly string Letters = MakeLetters();

        private static string MakeLetters()
        {
            var letters = new StringBuilder();
            for (char c = ' '; c <= '~'; c++)
            {
                letters.Append(c);
            }

            return letters.Append("\u00e1\u00e9\u00ed\u00f3\u00fa\u00fc\u00f1\u00c1\u00c9\u00cd\u00d3\u00da\u00dc\u00d1\u00bf\u00a1\u00e4\u00f6\u00e5\u00c4\u00d6\u00c5\u00b7\u00b0\u2030\u2026").ToString();
        }

        /// <summary>The style the stand-in draws that face in.</summary>
        public static FontStyle StandInStyle(UiFace face)
        {
            return StandInStyles[(int)face];
        }

        /// <summary>The game's font of that face, or null while it is not loaded (or the game's fonts are off).</summary>
        public static Font Game(UiFace face)
        {
            Font font = useGame ? Found[(int)face] : null;

            // Unity's null check is also true for a destroyed font.
            return font != null ? font : null;
        }

        /// <summary>
        /// Looks for the game's fonts that are still missing: at once when asked, otherwise at most every few seconds and
        /// only while one is missing. Allocates (the list of loaded fonts) only when it looks.
        /// </summary>
        public static void Look(bool now)
        {
            bool missing = false;
            for (int i = 0; i < Faces; i++)
            {
                if (Found[i] == null)
                {
                    if (!ReferenceEquals(Found[i], null))
                    {
                        // Destroyed with a scene: what drew with it draws with the stand-in until it is found again.
                        Found[i] = null;
                        Version++;
                    }

                    missing = true;
                }
            }

            float time = Time.realtimeSinceStartup;
            if (!now && (!missing || time < nextLook))
            {
                return;
            }

            nextLook = time + 3f;
            looks++;
            Object[] fonts = Resources.FindObjectsOfTypeAll(typeof(Font));
            for (int i = 0; i < fonts.Length; i++)
            {
                var font = fonts[i] as Font;
                if (font == null || font.dynamic)
                {
                    continue;
                }

                for (int face = 0; face < Faces; face++)
                {
                    if (Found[face] == null && font.name == Names[face] && font.material != null)
                    {
                        Found[face] = font;
                        Version++;
                    }
                }
            }
        }

        /// <summary>What was found, for <c>ss ui fonts</c>.</summary>
        public static string Describe()
        {
            var text = new StringBuilder("The game's fonts").Append(useGame ? string.Empty : " (off: everything draws with Unity's Arial)").Append(", looked for ").Append(looks).Append(" time(s):");
            for (int i = 0; i < Faces; i++)
            {
                Font font = Found[i];
                text.Append("\n  ").Append(((UiFace)i).ToString()).Append(": ");
                if (font == null)
                {
                    text.Append(Names[i]).Append(" not loaded (the stand-in, ").Append(StandInStyles[i].ToString()).Append(", draws it)");
                    continue;
                }

                text.Append(font.name).Append(", ").Append(font.fontSize).Append(" px, line ").Append(font.lineHeight).Append(", ascent ").Append(font.ascent)
                    .Append(", ").Append(font.characterInfo.Length).Append(" letters, texture ")
                    .Append(font.material.mainTexture == null ? "none" : font.material.mainTexture.width + "x" + font.material.mainTexture.height);
            }

            Font stand = StandIn;
            text.Append("\n  Stand-in: ").Append(stand == null ? "none" : stand.name + (stand.dynamic ? " (dynamic)" : " (one size, drawn scaled)"));
            return text.ToString();
        }
    }
}
