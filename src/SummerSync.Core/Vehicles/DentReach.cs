using System;

namespace SummerSync.Core.Vehicles
{
    /// <summary>
    /// How many vertices of a mesh a dent can be made on. The game's denting indexes four more arrays by the vertex (the
    /// mesh as it was, its colours and theirs as they were, and the hardness map) and takes each to be as long as the mesh;
    /// where one is shorter (a mesh that did not come from the game) a dent stops there instead of running past it.
    /// </summary>
    public static class DentReach
    {
        /// <param name="vertices">The mesh's vertices.</param>
        /// <param name="baseVertices">The vertices kept from before any dent.</param>
        /// <param name="colors">The mesh's colours; none (0) for a mesh that is not coloured by its dents.</param>
        /// <param name="baseColors">The colours kept from before any dent; only looked at with colours.</param>
        /// <param name="hardness">The entries of the hardness map, or a negative number for a part without one.</param>
        public static int Of(int vertices, int baseVertices, int colors, int baseColors, int hardness)
        {
            int reach = Math.Min(vertices, baseVertices);
            if (colors > 0)
            {
                reach = Math.Min(reach, Math.Min(colors, baseColors));
            }

            if (hardness >= 0)
            {
                reach = Math.Min(reach, hardness);
            }

            return Math.Max(0, reach);
        }
    }
}
