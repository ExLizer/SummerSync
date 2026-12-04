using System;

namespace SummerSync.Core.Vehicles
{
    /// <summary>Why a passenger who asks to get up stays seated.</summary>
    public enum SeatRefusal
    {
        /// <summary>Nothing keeps them: they get up.</summary>
        None,

        /// <summary>The belt is on.</summary>
        Belt,

        /// <summary>The vehicle moves.</summary>
        Speed,
    }

    /// <summary>
    /// Whether a passenger may get up, as the game lets a driver out of driving mode: not with the belt on, and not while
    /// the vehicle moves faster than its own limit along any axis of the world. The limit is each vehicle's (the variable
    /// "MinimumRequiredVelocity" of its drive trigger's machine: 0.15 m/s for the moped, 0.3 for the boat, read in the game
    /// on 2026-12-04); the mod held every passenger to 0.15.
    /// </summary>
    public static class SeatExit
    {
        /// <summary>The limit of a vehicle whose machine does not say one.</summary>
        public const float DefaultSpeed = 0.15f;

        /// <summary>The limit to hold a passenger to, given what the vehicle's machine says (0 or less, or not a number: nothing).</summary>
        public static float Limit(float games)
        {
            return games > 0f && !float.IsInfinity(games) ? games : DefaultSpeed;
        }

        /// <summary>What keeps a passenger seated, if anything, with the vehicle moving at that velocity.</summary>
        public static SeatRefusal Refused(bool belted, float vx, float vy, float vz, float limit)
        {
            if (belted)
            {
                return SeatRefusal.Belt;
            }

            return Math.Abs(vx) > limit || Math.Abs(vy) > limit || Math.Abs(vz) > limit ? SeatRefusal.Speed : SeatRefusal.None;
        }
    }
}
