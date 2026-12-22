using System;

namespace SummerSync.Core.Vehicles
{
    /// <summary>
    /// The speed at which another machine moves its vehicle, read off the places it has it at in each step of physics, for a
    /// copy with its own physics that is driven at that speed. A jump of the places (<see cref="OwnerSteps"/>) is not taken as
    /// a speed, from the very first step on: the copy goes on as it went. Only when the places go on at the new speed for
    /// <see cref="AgreeingSteps"/> steps is it one (the copy started while its owner was already driving, or a hitch hid how
    /// it got there); without that, a copy that missed the start stayed behind for good and was put in its place over and over.
    ///
    /// Why: in 26 of the 33 launches of copies in the logs of December 2026 nothing was near the copy. Its first steps had no
    /// speed of before to compare with, and 0.8 m made up after a hitch became 46 m/s.
    /// </summary>
    public sealed class OwnerSpeed
    {
        /// <summary>Steps in a row at about the same new speed that make it a speed.</summary>
        public const int AgreeingSteps = 3;

        private readonly double fastest;
        private double lastX;
        private double lastY;
        private double lastZ;
        private int agreeing;

        /// <param name="fastest">Faster than this, in m/s, is never a speed.</param>
        public OwnerSpeed(double fastest)
        {
            this.fastest = fastest;
        }

        public double X { get; private set; }

        public double Y { get; private set; }

        public double Z { get; private set; }

        /// <summary>Steps whose places jumped, since <see cref="Start"/>.</summary>
        public int Jumps { get; private set; }

        /// <summary>Starts again, from the speed the copy is known to go at (0 when that is not known).</summary>
        public void Start(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
            Jumps = 0;
            agreeing = 0;
        }

        /// <summary>
        /// Takes the speed read off the last two places, <paramref name="step"/> seconds apart. False if it was a jump: the
        /// speed is still the one of before.
        /// </summary>
        public bool Take(double x, double y, double z, double step)
        {
            double speed = Math.Sqrt((x * x) + (y * y) + (z * z));

            // Written so that a speed that is not a number is a jump too.
            if (!(speed <= fastest))
            {
                agreeing = 0;
                Jumps++;
                return false;
            }

            if (OwnerSteps.IsJump(X, Y, Z, x, y, z, step))
            {
                agreeing = agreeing > 0 && Near(x, y, z, step) ? agreeing + 1 : 1;
                lastX = x;
                lastY = y;
                lastZ = z;
                if (agreeing < AgreeingSteps)
                {
                    Jumps++;
                    return false;
                }
            }

            agreeing = 0;
            X = x;
            Y = y;
            Z = z;
            return true;
        }

        private bool Near(double x, double y, double z, double step)
        {
            double dx = x - lastX;
            double dy = y - lastY;
            double dz = z - lastZ;
            return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)) <= OwnerSteps.MostGain * step;
        }
    }
}
