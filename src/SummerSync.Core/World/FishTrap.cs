using System;

namespace SummerSync.Core.World
{
    /// <summary>
    /// The fish trap's fish, the same in every game. What is caught is the host's: its game's trap catches them, at random
    /// times, and the other games show as many in theirs. A fish taken out in any game is taken out of every trap: the game
    /// that took it says by how much its trap changed (<see cref="FishTally"/>), the host's game takes that many out of its
    /// own and says what it has left. The pike a fish becomes is made in every game by the trap's own maker. Whether the hatch
    /// is open is whatever the game that opened or shut it last says (<see cref="HatchTally"/>).
    ///
    /// This class only counts; reading and writing the game's trap is the game side's.
    /// </summary>
    public static class FishTrap
    {
        /// <summary>The fish in the trap: the host's number; from a client, by how much its game changed it.</summary>
        public const string FishTally = "fishtrap/fish";

        /// <summary>The trap's hatch: 1 open, 0 shut.</summary>
        public const string HatchTally = "fishtrap/hatch";

        /// <summary>What the trap has after a change, as the game keeps it: from none to as many as it holds.</summary>
        public static int Apply(int fish, int change, int most)
        {
            long after = (long)fish + change;
            return (int)Math.Max(0, Math.Min(Math.Max(0, most), after));
        }

        /// <summary>
        /// How many fish to show more in the trap (positive) or fewer (negative), so that the <paramref name="shown"/> it
        /// shows become <paramref name="wanted"/>, with <paramref name="hidden"/> more there to show.
        /// </summary>
        public static int Moves(int shown, int hidden, int wanted)
        {
            if (wanted > shown)
            {
                return Math.Min(wanted - shown, Math.Max(0, hidden));
            }

            return -Math.Min(shown - Math.Max(0, wanted), Math.Max(0, shown));
        }
    }
}
