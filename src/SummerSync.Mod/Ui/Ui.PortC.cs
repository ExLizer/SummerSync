using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// What the jobs, services, races, illegal and groups' drawings needed of the kit: a stepper that moves by more than one
    /// and shows its own words (marks, hours), and a text made of a number or two that is made again only when they change.
    /// </summary>
    internal static partial class Ui
    {
        /// <summary>
        /// A text of a window made of a number or two ("Call a taxi (holds 60.00 mk)"): <see cref="Stale"/> says when it is to
        /// be made again (the number or the language changed), so it is built and laid out only then.
        /// </summary>
        public sealed class Said
        {
            public readonly UiText Text = new UiText();
            private long key = long.MinValue;
            private bool spanish;

            /// <summary>Whether the text must be made again for this number (and remembers it).</summary>
            public bool Stale(long now)
            {
                if (now == key && spanish == Texts.Spanish)
                {
                    return false;
                }

                key = now;
                spanish = Texts.Spanish;
                return true;
            }

            /// <summary>Made again the next time, whatever the number.</summary>
            public void Forget()
            {
                key = long.MinValue;
            }

            /// <summary>Two numbers as one key.</summary>
            public static long Two(int first, int second)
            {
                return ((long)first << 32) | (uint)second;
            }
        }

        /// <summary>
        /// A row of the top left as <see cref="HudRow"/> whose value may be long (a job's name, where it goes): never wider
        /// than the room left of the small map (the map's: <c>U(280)</c> wide, <c>U(12)</c> from the edge). A value that does
        /// not fit there goes on as many rows as it needs, wrapped at its spaces, each line on its own box as the game's rows;
        /// the label on the first. How many rows it took (one at least): the caller takes the rest with <see cref="HudNext"/>.
        /// </summary>
        public static int HudRowWrapped(int row, UiText label, UiText value, Color valueColor)
        {
            Hud();
            int valuePx = Mathf.Max(8, Mathf.RoundToInt(hudBox * 1.12f));
            float pad = Mathf.Max(2f, Mathf.Round(hudBox * 0.3f));
            float room = Mathf.Max(hudBoxRight - hudBoxLeft, Screen.width - U(312f) - hudBoxLeft);
            if (value == null || value.Text.Length == 0 || Measure(value, UiFace.Caps, valuePx).x + (2f * pad) <= room)
            {
                HudRow(row, label, value, valueColor);
                return 1;
            }

            int lines = Mathf.Max(1, ParagraphLines(value, UiFace.Caps, valuePx, room - (2f * pad)));
            for (int i = 0; i < lines; i++)
            {
                HudRow(row + i, i == 0 ? label : null, value.WrapLines[i], valueColor);
            }

            return lines;
        }

        /// <summary>The next free row of the top left (<see cref="HudNext"/>) with a row that may wrap (<see cref="HudRowWrapped"/>), and as many more as it took.</summary>
        public static void HudNextWrapped(UiText label, UiText value, Color valueColor)
        {
            int taken = HudRowWrapped(HudNext(), label, value, valueColor);
            for (int i = 1; i < taken; i++)
            {
                HudNext();
            }
        }

        /// <summary>"- 3.00 mk +": a value between two bounds that moves by <paramref name="step"/>, with the words given.</summary>
        public static int StepperBy(Rect area, int value, int min, int max, int step, UiText shown)
        {
            float side = area.height;
            max = Mathf.Max(min, max);
            if (Button(new Rect(area.x, area.y, side, side), MinusText, value > min))
            {
                value = Mathf.Max(min, value - Mathf.Max(1, step));
            }

            if (Button(new Rect(area.xMax - side, area.y, side, side), PlusText, value < max))
            {
                value = Mathf.Min(max, value + Mathf.Max(1, step));
            }

            value = Mathf.Clamp(value, min, max);
            if (shown != null)
            {
                Label(new Rect(area.x + side, area.y, area.width - (2f * side), area.height), shown, UiFace.Caps, Px(UiRole.Button), UiColors.White, TextAnchor.MiddleCenter, true);
            }

            return value;
        }
    }
}
