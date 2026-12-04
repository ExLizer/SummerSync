using System;
using System.Collections.Generic;
using SummerSync.Core.Mods;

namespace SummerSync.Core.Optimize
{
    /// <summary>
    /// The two distances of something the optimizer may switch off: it goes off when nobody who counts is within
    /// <see cref="Off"/> and comes back when someone is within <see cref="On"/>. On is the nearer of the two, so that a
    /// player standing at the edge does not make it flicker.
    /// </summary>
    public struct NeedReach
    {
        private readonly float on;
        private readonly float off;

        public NeedReach(float on, float off)
        {
            if (float.IsNaN(on) || float.IsNaN(off) || on < 0f || off < on)
            {
                throw new ArgumentException("The distance to switch on (" + on + ") must be 0 or more and no more than the distance to switch off (" + off + ").");
            }

            this.on = on;
            this.off = off;
        }

        /// <summary>Someone nearer than this switches it on, in metres.</summary>
        public float On
        {
            get { return on; }
        }

        /// <summary>Nobody within this switches it off, in metres.</summary>
        public float Off
        {
            get { return off; }
        }

        /// <summary>A reach that switches off at <paramref name="off"/> and back on a tenth nearer (at least 2 m nearer).</summary>
        public static NeedReach Around(float off)
        {
            return new NeedReach(Math.Max(0f, off - Math.Max(2f, off * 0.1f)), off);
        }
    }

    /// <summary>
    /// Where the players who are in the world are, as this game has them: its own, and the others of a session (those
    /// whose state says they have a body in the world, <c>RemotePlayer.InWorld</c>). Without a session the only player is
    /// the local one. Filled again whenever the optimizer looks.
    /// </summary>
    public sealed class PlayerPlaces
    {
        private readonly List<float> others = new List<float>();
        private float localX;
        private float localY;
        private float localZ;

        /// <summary>Whether this game's player is in the world.</summary>
        public bool HasLocal { get; private set; }

        /// <summary>The other players in the world whose place is known here.</summary>
        public int Others
        {
            get { return others.Count / 3; }
        }

        /// <summary>
        /// The other players who are in the world and cannot be placed here (no state yet, or riding something this game
        /// does not have): while there is one, whatever this game runs for the others is needed, wherever it is.
        /// </summary>
        public int OthersUnknown { get; private set; }

        public void Clear()
        {
            HasLocal = false;
            others.Clear();
            OthersUnknown = 0;
        }

        public void SetLocal(float x, float y, float z)
        {
            HasLocal = true;
            localX = x;
            localY = y;
            localZ = z;
        }

        public void AddOther(float x, float y, float z)
        {
            others.Add(x);
            others.Add(y);
            others.Add(z);
        }

        public void AddUnknownOther()
        {
            OthersUnknown++;
        }

        /// <summary>
        /// The square of the distance from a point to the nearest player: the local one, and with
        /// <paramref name="withOthers"/> the others too. Infinity when there is none.
        /// </summary>
        public float NearestSquared(float x, float y, float z, bool withOthers)
        {
            float nearest = float.PositiveInfinity;
            if (HasLocal)
            {
                nearest = Squared(x - localX, y - localY, z - localZ);
            }

            if (withOthers)
            {
                for (int i = 0; i < others.Count; i += 3)
                {
                    float distance = Squared(x - others[i], y - others[i + 1], z - others[i + 2]);
                    if (distance < nearest)
                    {
                        nearest = distance;
                    }
                }
            }

            return nearest;
        }

        private static float Squared(float x, float y, float z)
        {
            return (x * x) + (y * y) + (z * z);
        }
    }

    /// <summary>
    /// Whether someone of this game needs a thing that the optimizer may switch off: the one rule every group goes by.
    ///
    /// A thing at a place is needed while a player who counts is near it. This game's own player always counts. The
    /// other players of a session count only for what this game runs for them: the host's traffic and people, a vehicle
    /// or a loose thing this game simulates, a machine of the world only the host moves. What this game merely shows of
    /// another game's (a copy that follows its owner) is for its own player alone: the others see their own.
    ///
    /// Nothing is decided without knowing where the players are: with no player of this game in the world (a loading
    /// screen), or with another player in the world who cannot be placed while the thing is run for them, it is needed.
    /// </summary>
    public static class NeedRule
    {
        /// <param name="wasNeeded">What the rule said last time (true for something never looked at: things start on).</param>
        /// <param name="servesOthers">Whether this game runs the thing for the other players too.</param>
        public static bool Needed(bool wasNeeded, float x, float y, float z, PlayerPlaces players, NeedReach reach, bool servesOthers)
        {
            if (players == null || !players.HasLocal)
            {
                return true;
            }

            if (servesOthers && players.OthersUnknown > 0)
            {
                return true;
            }

            float nearest = players.NearestSquared(x, y, z, servesOthers);
            return wasNeeded ? nearest <= reach.Off * reach.Off : nearest < reach.On * reach.On;
        }
    }

    /// <summary>How this mod's optimizer stands.</summary>
    public enum OptimizerState
    {
        /// <summary>Not asked for: the game is as without it.</summary>
        Off,

        /// <summary>Asked for and working.</summary>
        On,

        /// <summary>Asked for, and kept off because the game has another optimizer.</summary>
        Blocked,
    }

    /// <summary>Whether the optimizer may work: asked for by the player, and no other optimizer in this game.</summary>
    public static class OptimizerSwitch
    {
        /// <param name="wanted">The player's setting.</param>
        /// <param name="mods">This game's mods, loaded and switched on.</param>
        /// <param name="other">The other optimizer found, when the answer is <see cref="OptimizerState.Blocked"/>.</param>
        public static OptimizerState Decide(bool wanted, IList<ModEntry> mods, out ModEntry other)
        {
            other = null;
            if (!wanted)
            {
                return OptimizerState.Off;
            }

            other = OtherOptimizers.Find(mods);
            return other == null ? OptimizerState.On : OptimizerState.Blocked;
        }
    }
}
