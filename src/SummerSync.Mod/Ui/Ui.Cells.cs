using SummerSync.Core.Ui;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>The text of a row of a list (a stall's, a stock's): one line, or two smaller ones when one does not fit.</summary>
    internal static partial class Ui
    {
        /// <summary>
        /// A row's words in the subtitles' letters: on one line, made smaller down to <see cref="FitLeast"/> if they are long;
        /// longer still, on two lines in the small letters. Several things in one row (a name, a price, what is left) fit so.
        /// </summary>
        public static void Cell(Rect area, UiText text, Color color)
        {
            if (text == null || text.Text.Length == 0)
            {
                return;
            }

            int px = Px(UiRole.Body);
            if (Measure(text, UiFace.Body, px).x * FitLeast <= area.width)
            {
                Label(area, text, UiFace.Body, px, color, TextAnchor.MiddleLeft, false);
            }
            else
            {
                Paragraph(area, text, UiFace.Body, Px(UiRole.Small), color, TextAnchor.MiddleLeft, false);
            }
        }
    }
}
