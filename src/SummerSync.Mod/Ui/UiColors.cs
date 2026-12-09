using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// The colours of the mod's screens: the game's own, read off its screens (its menu, its top left, its texts and
    /// papers), and a few for what the game has no colour for (good news, a warning, the police). docs/ESTILO_UI.md says
    /// what each is for.
    /// </summary>
    internal static class UiColors
    {
        /// <summary>The words of the game's menu (RESUME, QUIT TO MENU): what can be clicked.</summary>
        public static readonly Color Yellow = new Color32(255, 255, 0, 255);

        /// <summary>The game's top left (THIRST, MONEY), what is looked at and the subtitles: what the game says.</summary>
        public static readonly Color GameYellow = new Color32(216, 216, 0, 255);

        public static readonly Color White = new Color32(255, 255, 255, 255);

        /// <summary>The game's shadow under its words: black, a step down and right.</summary>
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.85f);

        /// <summary>Words of less weight: a second line, a count.</summary>
        public static readonly Color Muted = new Color(1f, 1f, 1f, 0.62f);

        /// <summary>A button or a row that cannot be used now.</summary>
        public static readonly Color Disabled = new Color(1f, 1f, 1f, 0.32f);

        /// <summary>The plate of the game's menu (its settings menu): the mod's windows.</summary>
        public static readonly Color Maroon = new Color32(101, 34, 18, 255);

        /// <summary>A button on the plate, a tab not chosen.</summary>
        public static readonly Color MaroonDeep = new Color32(70, 22, 10, 255);

        /// <summary>A button under the mouse.</summary>
        public static readonly Color MaroonLight = new Color32(138, 50, 26, 255);

        /// <summary>A button held down.</summary>
        public static readonly Color MaroonDark = new Color32(42, 13, 6, 255);

        /// <summary>The black boxes of the game's top left (the bars, the day, the money): small boxes over the world.</summary>
        public static readonly Color Hud = new Color(0f, 0f, 0f, 0.78f);

        /// <summary>Every second row of a list, over the plate.</summary>
        public static readonly Color RowShade = new Color(0f, 0f, 0f, 0.2f);

        /// <summary>A row under the mouse.</summary>
        public static readonly Color RowHover = new Color(1f, 1f, 1f, 0.07f);

        /// <summary>A chosen row.</summary>
        public static readonly Color RowChosen = new Color(0f, 0f, 0f, 0.42f);

        /// <summary>Money that came, something done.</summary>
        public static readonly Color Good = new Color32(130, 226, 80, 255);

        /// <summary>Something about to be lost, something to look at.</summary>
        public static readonly Color Warning = new Color32(255, 178, 52, 255);

        /// <summary>Wanted, refused, lost.</summary>
        public static readonly Color Bad = new Color32(255, 70, 48, 255);

        /// <summary>The police on duty.</summary>
        public static readonly Color Police = new Color32(80, 160, 255, 255);

        /// <summary>A paper (a fine, a bill, a receipt) when the game's paper is not loaded.</summary>
        public static readonly Color Paper = new Color32(236, 230, 214, 255);

        /// <summary>What is printed on a paper.</summary>
        public static readonly Color Ink = new Color32(30, 30, 32, 255);

        /// <summary>What is written by hand on a paper: the blue of the magazine's order form.</summary>
        public static readonly Color Pen = new Color32(42, 70, 186, 255);

        /// <summary>A rubber stamp on a paper.</summary>
        public static readonly Color Stamp = new Color32(180, 34, 28, 255);

        /// <summary>The same colour, so much as seen.</summary>
        public static Color Alpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, color.a * alpha);
        }
    }
}
