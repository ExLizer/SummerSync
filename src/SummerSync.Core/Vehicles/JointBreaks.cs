using System;

namespace SummerSync.Core.Vehicles
{
    /// <summary>
    /// What the game's Unity says when a joint breaks. Its "OnJointBreak" message carries the joint's break force (how hard it
    /// was set to hold, not how hard it was pulled), and in this Unity the number arrives as the bits of that float read as an
    /// integer: a door's hinge set to 1,100 N arrives as 1,149,861,888, the driver's head at 300 N as 1,133,903,872, and a
    /// joint without a limit on its force (the game's default, or the mod's hold) as 2,139,095,040.
    ///
    /// Why (docs/GAME_NOTES.md, the vehicles section of 2026-12-14): every break line of the players' logs said one of a
    /// dozen numbers around a billion newtons, and each one is the bits of a round break force the game or the mod sets
    /// (200, 300, 400, 500, 800, 900, 1,000, 1,100, 4,000, 7,500, 12,000, 30,000, 250,000).
    /// </summary>
    public static class JointBreaks
    {
        // The bits of the smallest float that is not a denormal: below it the bits would stand for no break force anybody
        // sets, so such a number is taken as the force itself (0 is 0 either way).
        private const float SmallestBits = 8388608f;

        /// <summary>
        /// The break force the joint had, from what the message carried. Read back as the bits of a float; a number that
        /// cannot be such bits (negative, not whole, below the bits of the smallest normal float or past the integers) is
        /// taken as it came.
        /// </summary>
        public static float Limit(float reported)
        {
            if (float.IsNaN(reported) || reported < SmallestBits || reported > int.MaxValue || reported != (float)Math.Floor(reported))
            {
                return reported;
            }

            // The nearest integer the float stands for; past int.MaxValue it was caught above.
            double whole = Math.Floor((double)reported);
            int bits = whole >= int.MaxValue ? int.MaxValue : (int)whole;
            float limit = BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
            return float.IsNaN(limit) ? float.PositiveInfinity : limit;
        }

        /// <summary>Whether a break force sets no limit on the force (infinite, or the mod's hold): such a joint gave to a twist.</summary>
        public static bool Unlimited(float limit)
        {
            return float.IsInfinity(limit) || limit >= HeldJoints.Held;
        }
    }
}
