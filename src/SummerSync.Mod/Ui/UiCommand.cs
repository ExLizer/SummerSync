using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// The console's "ss ui": which of the game's fonts and pictures the kit found, the kit drawn with the stand-in instead
    /// (to compare), the fine placing of the accents and lines, and Unity's font warnings heard (a font of one size asked
    /// for a size or a style warns for each letter: the kit must never do it), and the windows in the other language.
    /// </summary>
    internal static class UiCommand
    {
        private const string FontWarning = "Font size and style overrides";

        private static bool listening;
        private static int warnings;
        private static string firstWarning;

        public static string Run(string[] args)
        {
            string verb = args.Length > 1 ? args[1].ToLowerInvariant() : "fonts";
            switch (verb)
            {
                case "fonts":
                    UiFonts.Look(true);
                    return UiFonts.Describe() + "\n" + Metrics() + "\n" + UiArt.Describe();
                case "font":
                    if (args.Length > 2 && (args[2] == "game" || args[2] == "unity"))
                    {
                        UiFonts.UseGame = args[2] == "game";
                    }

                    return UiFonts.UseGame ? "The kit draws with the game's fonts." : "The kit draws with the stand-in (to compare).";
                case "tune":
                    return Tune(args);
                case "warnings":
                    if (!listening)
                    {
                        listening = true;
                        Application.logMessageReceived += Heard;
                        return "Listening for Unity's font warnings from now on: 'ss ui warnings' says how many.";
                    }

                    return warnings + " font warning(s) heard; " + Ui.PlainCount + " plain string(s) laid out." + (firstWarning != null ? "\nThe first came from:\n" + firstWarning : string.Empty);
                case "lang":
                    // A test aid: the windows in the other language until the game closes; the mod's setting is not changed.
                    if (args.Length > 2 && (args[2] == "en" || args[2] == "es"))
                    {
                        Texts.Spanish = args[2] == "es";
                    }

                    return Texts.Spanish ? "The mod's words are in Spanish (until the game closes)." : "The mod's words are in English (until the game closes).";
                default:
                    return "ss ui [fonts|font game|unity|tune <what> <value>|warnings|lang en|es]";
            }
        }

        private static void Heard(string message, string stack, LogType type)
        {
            if (message != null && message.StartsWith(FontWarning, StringComparison.Ordinal))
            {
                warnings++;
                if (firstWarning == null)
                {
                    firstWarning = Environment.StackTrace;
                }
            }
        }

        private static string Tune(string[] args)
        {
            float value;
            if (args.Length < 4 || !float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return "ss ui tune slant|gap|base|nudge.caps|nudge.body|nudge.print|nudge.type|nudge.hand <value>; now slant " + Ui.Slant + ", gap " + Ui.AccentGap
                    + ", base " + Ui.BaseShift + ", nudges " + string.Join(" ", Array.ConvertAll(Ui.Nudge, n => n.ToString(CultureInfo.InvariantCulture)));
            }

            string what = args[2].ToLowerInvariant();
            if (what == "slant")
            {
                Ui.Slant = value;
            }
            else if (what == "gap")
            {
                Ui.AccentGap = value;
            }
            else if (what == "base")
            {
                Ui.BaseShift = value;
            }
            else if (what.StartsWith("nudge.", StringComparison.Ordinal))
            {
                for (int i = 0; i < UiFonts.Faces; i++)
                {
                    if (what.Substring(6) == ((UiFace)i).ToString().ToLowerInvariant())
                    {
                        Ui.Nudge[i] = value;
                    }
                }
            }
            else
            {
                return "Not a setting: " + what + ".";
            }

            // Placed accents are laid out again.
            UiFonts.Relayout();
            return what + " = " + value.ToString(CultureInfo.InvariantCulture);
        }

        // The measures of a capital and of the accent's glyph, as the font gives them, to check where accents go.
        private static string Metrics()
        {
            Font caps = UiFonts.Game(UiFace.Caps);
            if (caps == null)
            {
                return "No capitals font loaded.";
            }

            var text = new StringBuilder("Capitals' measures (minX maxX minY maxY advance):");
            foreach (char c in "HA'~?.")
            {
                CharacterInfo info;
                if (caps.GetCharacterInfo(c, out info))
                {
                    text.Append("  '").Append(c).Append("' ").Append(info.minX).Append(' ').Append(info.maxX).Append(' ').Append(info.minY).Append(' ').Append(info.maxY).Append(' ').Append(info.advance);
                }
            }

            return text.ToString();
        }
    }
}
