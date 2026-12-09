using System;

namespace SummerSync.Core.Ui
{
    /// <summary>The parts text plays on the mod's screens; each has its own size (<see cref="UiScale.Pixels"/>).</summary>
    public enum UiRole
    {
        /// <summary>A window's name, in its header.</summary>
        Title,

        /// <summary>A part of a window: "SELLS", "WHY".</summary>
        Heading,

        /// <summary>The words on a button or a tab.</summary>
        Button,

        /// <summary>What a window says: rows of a list, descriptions.</summary>
        Body,

        /// <summary>The fine print: keys at the foot, notes under a list.</summary>
        Small,

        /// <summary>The line of what the use key does ("[F] SEARCH EDU"), as the game's own ENTER DRIVING MODE under the crosshair.</summary>
        Prompt,

        /// <summary>A name over a player's head.</summary>
        Tag,

        /// <summary>A line of the top left, as the game's own (THIRST, MONEY).</summary>
        Hud,

        /// <summary>A short line in the middle of the screen, as the game's subtitles.</summary>
        Note,

        /// <summary>A count in the middle of the screen: 3, 2, 1, GO.</summary>
        Big,
    }

    /// <summary>
    /// How big the mod's screens draw on a screen of so many lines: everything is laid out for 1080 lines and grows or
    /// shrinks with the height, within bounds; text has a smallest size it does not go under, so that it stays readable
    /// on a small screen.
    /// </summary>
    public static class UiScale
    {
        /// <summary>The height everything is laid out for.</summary>
        public const float ReferenceHeight = 1080f;

        /// <summary>The smallest a unit goes (a screen of 670 lines or fewer).</summary>
        public const float SmallestUnit = 0.62f;

        /// <summary>The largest a unit goes (a screen of 2590 lines or more).</summary>
        public const float LargestUnit = 2.4f;

        // At 1080 lines and the smallest, in pixels, by role (the order of UiRole).
        private static readonly int[] AtReference = { 32, 24, 22, 22, 18, 20, 18, 19, 24, 56 };
        private static readonly int[] Smallest = { 19, 15, 14, 14, 12, 13, 12, 12, 15, 30 };

        /// <summary>One pixel at 1080 lines, on a screen of that height.</summary>
        public static float Unit(int screenHeight)
        {
            float unit = screenHeight / ReferenceHeight;
            return unit < SmallestUnit ? SmallestUnit : unit > LargestUnit ? LargestUnit : unit;
        }

        /// <summary>The size of that role's text, in pixels (the font's em), on a screen of that height.</summary>
        public static int Pixels(UiRole role, int screenHeight)
        {
            int index = (int)role;
            if (index < 0 || index >= AtReference.Length)
            {
                throw new ArgumentOutOfRangeException("role");
            }

            int size = (int)Math.Round(AtReference[index] * Unit(screenHeight), MidpointRounding.AwayFromZero);
            return Math.Max(Smallest[index], size);
        }

        /// <summary>A length laid out for 1080 lines, on a screen of that height: whole pixels, never under one.</summary>
        public static float Space(float atReference, int screenHeight)
        {
            if (atReference <= 0f)
            {
                return 0f;
            }

            return Math.Max(1f, (float)Math.Round(atReference * Unit(screenHeight), MidpointRounding.AwayFromZero));
        }

        /// <summary>How tall a row of that role's text is: its size and some air, in whole pixels.</summary>
        public static float Row(UiRole role, int screenHeight)
        {
            return (float)Math.Round(Pixels(role, screenHeight) * 1.5f, MidpointRounding.AwayFromZero);
        }

        /// <summary>How thick the frames of the game's tables are: two pixels at 1080 lines, one at the least.</summary>
        public static int Frame(int screenHeight)
        {
            return Math.Max(1, (int)Math.Round(2f * Unit(screenHeight), MidpointRounding.AwayFromZero));
        }
    }
}
