using System;
using System.Collections.Generic;
using System.Text;
using SummerSync.Core.Net;

namespace SummerSync.Core.Mods
{
    /// <summary>One mod a game has loaded, as the mod loader names it: what the players of a session compare.</summary>
    public sealed class ModEntry
    {
        /// <summary>The texts are cleaned and cut (<see cref="ModList.Clean"/>): they may come from the network.</summary>
        public ModEntry(string id, string name, string version)
        {
            Id = ModList.Clean(id, ModList.MaxIdBytes);
            Name = ModList.Clean(name, ModList.MaxNameBytes);
            Version = ModList.Clean(version, ModList.MaxVersionBytes);
        }

        /// <summary>What tells one mod from another: the same mod has the same ID in every game.</summary>
        public string Id { get; private set; }

        /// <summary>The name its author gave it; may be empty.</summary>
        public string Name { get; private set; }

        public string Version { get; private set; }

        /// <summary>The name to show: the mod's own, or its ID when it has none.</summary>
        public string Shown
        {
            get { return Name.Length > 0 ? Name : Id; }
        }
    }

    /// <summary>The limits and the order of a game's list of mods.</summary>
    public static class ModList
    {
        /// <summary>The most mods a list carries; what goes over is left out and the list says it was cut.</summary>
        public const int MaxMods = 200;

        public const int MaxIdBytes = 64;

        public const int MaxNameBytes = 64;

        public const int MaxVersionBytes = 32;

        /// <summary>
        /// One line of plain text that fits in <paramref name="maxBytes"/> of UTF-8: nothing that does not print, no
        /// spaces at its ends, and no angle brackets, which the game's console and labels would read as formatting.
        /// </summary>
        public static string Clean(string text, int maxBytes)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var cleaned = new StringBuilder(Math.Min(text.Length, maxBytes));
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\t' || c == '\r' || c == '\n' || c == '\u2028' || c == '\u2029')
                {
                    cleaned.Append(' ');
                }
                else if (c == '<')
                {
                    cleaned.Append('(');
                }
                else if (c == '>')
                {
                    cleaned.Append(')');
                }
                else if (!char.IsControl(c) && c != '\uFEFF')
                {
                    cleaned.Append(c);
                }
            }

            return Protocol.LimitText(cleaned.ToString().Trim(), maxBytes).TrimEnd();
        }

        /// <summary>
        /// The list as it is compared and sent: no mod without an ID, each ID once (the first one stays), in the order of
        /// the IDs, and at most <see cref="MaxMods"/>.
        /// </summary>
        /// <param name="cut">Whether mods were left out for being over the limit.</param>
        public static List<ModEntry> Normalize(IEnumerable<ModEntry> mods, out bool cut)
        {
            var list = new List<ModEntry>();
            var seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (mods != null)
            {
                foreach (ModEntry mod in mods)
                {
                    if (mod != null && mod.Id.Length > 0 && !seen.ContainsKey(mod.Id))
                    {
                        seen[mod.Id] = true;
                        list.Add(mod);
                    }
                }
            }

            list.Sort(Order);
            cut = list.Count > MaxMods;
            if (cut)
            {
                list.RemoveRange(MaxMods, list.Count - MaxMods);
            }

            return list;
        }

        private static int Order(ModEntry a, ModEntry b)
        {
            int order = string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            return order != 0 ? order : string.CompareOrdinal(a.Id, b.Id);
        }
    }
}
