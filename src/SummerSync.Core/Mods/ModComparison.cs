using System;
using System.Collections.Generic;

namespace SummerSync.Core.Mods
{
    /// <summary>A mod both games have, in two versions.</summary>
    public sealed class ModVersionDifference
    {
        public ModVersionDifference(ModEntry mine, ModEntry theirs)
        {
            Mine = mine;
            Theirs = theirs;
        }

        /// <summary>The mod as this game has it.</summary>
        public ModEntry Mine { get; private set; }

        /// <summary>The mod as the other game has it.</summary>
        public ModEntry Theirs { get; private set; }
    }

    /// <summary>
    /// This game's mods against another player's, by ID: what only the other has, what only this game has, and what both
    /// have in different versions. What another mod makes, or loads from its own save, exists only in the game that has
    /// that mod, so a difference here is the usual reason for a part, an item or a vehicle that one player sees and the
    /// other does not.
    /// </summary>
    public sealed class ModComparison
    {
        private ModComparison(List<ModEntry> onlyTheirs, List<ModEntry> onlyMine, List<ModVersionDifference> versions, int same)
        {
            OnlyTheirs = onlyTheirs;
            OnlyMine = onlyMine;
            Versions = versions;
            Same = same;
        }

        /// <summary>Mods the other game has and this one does not, in the order of their IDs.</summary>
        public IList<ModEntry> OnlyTheirs { get; private set; }

        /// <summary>Mods this game has and the other does not.</summary>
        public IList<ModEntry> OnlyMine { get; private set; }

        /// <summary>Mods both have, in different versions.</summary>
        public IList<ModVersionDifference> Versions { get; private set; }

        /// <summary>How many mods both have in the same version.</summary>
        public int Same { get; private set; }

        /// <summary>How many mods differ, of the three kinds together.</summary>
        public int Differences
        {
            get { return OnlyTheirs.Count + OnlyMine.Count + Versions.Count; }
        }

        public bool IsSame
        {
            get { return Differences == 0; }
        }

        public static ModComparison Compare(IEnumerable<ModEntry> mine, IEnumerable<ModEntry> theirs)
        {
            bool cut;
            List<ModEntry> own = ModList.Normalize(mine, out cut);
            List<ModEntry> other = ModList.Normalize(theirs, out cut);
            var otherById = new Dictionary<string, ModEntry>(StringComparer.Ordinal);
            for (int i = 0; i < other.Count; i++)
            {
                otherById[other[i].Id] = other[i];
            }

            var onlyMine = new List<ModEntry>();
            var versions = new List<ModVersionDifference>();
            int same = 0;
            for (int i = 0; i < own.Count; i++)
            {
                ModEntry match;
                if (!otherById.TryGetValue(own[i].Id, out match))
                {
                    onlyMine.Add(own[i]);
                    continue;
                }

                otherById.Remove(own[i].Id);
                if (string.Equals(own[i].Version, match.Version, StringComparison.Ordinal))
                {
                    same++;
                }
                else
                {
                    versions.Add(new ModVersionDifference(own[i], match));
                }
            }

            // What is left is the other's alone; "other" keeps the order.
            var onlyTheirs = new List<ModEntry>();
            for (int i = 0; i < other.Count; i++)
            {
                if (otherById.ContainsKey(other[i].Id))
                {
                    onlyTheirs.Add(other[i]);
                }
            }

            return new ModComparison(onlyTheirs, onlyMine, versions, same);
        }
    }
}
