using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SummerSync.Core.Mods
{
    /// <summary>
    /// A comparison of mods in words: for the players, in their language and with the first few names of each kind, and
    /// for the log, whole and in English.
    /// </summary>
    public static class ModListText
    {
        /// <summary>The names of each kind a player is shown before "and N more".</summary>
        public const int ShownNames = 3;

        /// <summary>What a difference can do, said once under whatever lists the differences.</summary>
        public static string Warning(bool spanish)
        {
            return spanish
                ? "Por eso pueden faltar piezas, objetos o vehículos en uno de los juegos. SummerSync no está probado con otros mods."
                : "Because of that, parts, items or vehicles may be missing in one of the games. SummerSync is not tested with other mods.";
        }

        /// <summary>
        /// The differences as lines for a player: which lists differ, then one line for each kind that has something.
        /// Nothing for two lists that are the same.
        /// </summary>
        /// <param name="name">The other player's name.</param>
        /// <param name="isHost">Whether the other player is the host: then they are "the host" and not their name.</param>
        /// <param name="maxNames">The names of each kind before "and N more".</param>
        /// <param name="versions">Whether a mod in two versions says which each has.</param>
        public static List<string> Lines(ModComparison comparison, string name, bool isHost, bool spanish, int maxNames, bool versions)
        {
            var lines = new List<string>();
            if (comparison == null || comparison.IsSame)
            {
                return lines;
            }

            string who = isHost ? (spanish ? "el anfitrión" : "the host") : name;
            string whose = spanish ? (isHost ? "del anfitrión" : "de " + name) : who + "'s";
            if (spanish)
            {
                lines.Add(isHost ? "Tus mods no son los mismos que los del anfitrión." : "Los mods de " + name + " no son los mismos que los tuyos.");
            }
            else
            {
                lines.Add(isHost ? "Your mods differ from the host's." : name + "'s mods differ from yours.");
            }

            if (comparison.OnlyTheirs.Count > 0)
            {
                lines.Add(Capital(who) + (spanish ? " tiene y vos no: " : " has and you don't: ") + Names(comparison.OnlyTheirs, maxNames, spanish) + ".");
            }

            if (comparison.OnlyMine.Count > 0)
            {
                lines.Add((spanish ? "Vos tenés y " + who + " no: " : "You have and " + who + " doesn't: ") + Names(comparison.OnlyMine, maxNames, spanish) + ".");
            }

            if (comparison.Versions.Count > 0)
            {
                var text = new StringBuilder(spanish ? "Versión distinta: " : "Different version: ");
                int shown = System.Math.Min(comparison.Versions.Count, System.Math.Max(1, maxNames));
                for (int i = 0; i < shown; i++)
                {
                    ModVersionDifference difference = comparison.Versions[i];
                    text.Append(i > 0 ? ", " : string.Empty).Append(difference.Mine.Shown);
                    if (versions)
                    {
                        text.Append(spanish ? " (la tuya " : " (yours ").Append(Version(difference.Mine, spanish))
                            .Append(spanish ? ", la " + whose + " " : ", " + whose + " ").Append(Version(difference.Theirs, spanish)).Append(')');
                    }
                }

                text.Append(More(comparison.Versions.Count - shown, spanish)).Append('.');
                lines.Add(text.ToString());
            }

            return lines;
        }

        /// <summary>The same as <see cref="Lines"/> in one line, names only, with the warning: for the chat.</summary>
        public static string Summary(ModComparison comparison, string name, bool isHost, bool spanish)
        {
            List<string> lines = Lines(comparison, name, isHost, spanish, ShownNames, false);
            if (lines.Count == 0)
            {
                return string.Empty;
            }

            lines.Add(Warning(spanish));
            return string.Join(" ", lines.ToArray());
        }

        /// <summary>The whole comparison in one line of English, every mod with its version and ID: for the log.</summary>
        /// <param name="who">The other player, as the line should name them ("the host", "player 2 'Ana'").</param>
        public static string Full(ModComparison comparison, string who)
        {
            if (comparison == null)
            {
                return "not compared with " + who;
            }

            if (comparison.IsSame)
            {
                return "the same " + comparison.Same.ToString(CultureInfo.InvariantCulture) + " mod(s) as " + who;
            }

            var text = new StringBuilder();
            text.Append(comparison.Differences.ToString(CultureInfo.InvariantCulture)).Append(" difference(s) with ").Append(who)
                .Append(" (").Append(comparison.Same.ToString(CultureInfo.InvariantCulture)).Append(" mod(s) the same)");
            if (comparison.OnlyTheirs.Count > 0)
            {
                text.Append("; ").Append(who).Append(" has and this game has not (").Append(comparison.OnlyTheirs.Count.ToString(CultureInfo.InvariantCulture)).Append("): ")
                    .Append(Describe(comparison.OnlyTheirs));
            }

            if (comparison.OnlyMine.Count > 0)
            {
                text.Append("; this game has and ").Append(who).Append(" has not (").Append(comparison.OnlyMine.Count.ToString(CultureInfo.InvariantCulture)).Append("): ")
                    .Append(Describe(comparison.OnlyMine));
            }

            if (comparison.Versions.Count > 0)
            {
                text.Append("; in another version (").Append(comparison.Versions.Count.ToString(CultureInfo.InvariantCulture)).Append("): ");
                for (int i = 0; i < comparison.Versions.Count; i++)
                {
                    ModVersionDifference difference = comparison.Versions[i];
                    text.Append(i > 0 ? ", " : string.Empty).Append(difference.Mine.Shown).Append(" [").Append(difference.Mine.Id).Append("] ")
                        .Append(Version(difference.Mine, false)).Append(" here and ").Append(Version(difference.Theirs, false)).Append(" there");
                }
            }

            return text.ToString();
        }

        /// <summary>A list of mods in one line of English, each as "name version [ID]": for the log.</summary>
        public static string Describe(IList<ModEntry> mods)
        {
            if (mods == null || mods.Count == 0)
            {
                return "none";
            }

            var text = new StringBuilder();
            for (int i = 0; i < mods.Count; i++)
            {
                text.Append(i > 0 ? ", " : string.Empty).Append(mods[i].Shown).Append(' ').Append(Version(mods[i], false)).Append(" [").Append(mods[i].Id).Append(']');
            }

            return text.ToString();
        }

        private static string Names(IList<ModEntry> mods, int maxNames, bool spanish)
        {
            var text = new StringBuilder();
            int shown = System.Math.Min(mods.Count, System.Math.Max(1, maxNames));
            for (int i = 0; i < shown; i++)
            {
                text.Append(i > 0 ? ", " : string.Empty).Append(mods[i].Shown);
            }

            return text.Append(More(mods.Count - shown, spanish)).ToString();
        }

        private static string More(int count, bool spanish)
        {
            return count <= 0 ? string.Empty : (spanish ? " y " : " and ") + count.ToString(CultureInfo.InvariantCulture) + (spanish ? " más" : " more");
        }

        private static string Version(ModEntry mod, bool spanish)
        {
            return mod.Version.Length > 0 ? mod.Version : (spanish ? "sin versión" : "no version");
        }

        private static string Capital(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : char.ToUpperInvariant(text[0]) + text.Substring(1);
        }
    }
}
