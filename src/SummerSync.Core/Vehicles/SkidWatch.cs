using System.Globalization;

namespace SummerSync.Core.Vehicles
{
    /// <summary>What the wheels of a followed vehicle slid in a window of time, as <see cref="SkidWatch"/> counted it.</summary>
    public struct SkidReport
    {
        /// <summary>Steps of physics in the window, and those in which the vehicle was moved unlike the step before.</summary>
        public int Steps;

        public int Uneven;

        /// <summary>Steps in which a wheel slid faster than <see cref="SkidWatch.Slide"/> just after an uneven one, and the fastest.</summary>
        public int SlidAfterUneven;

        public float FastestAfterUneven;

        /// <summary>The same in every other step: a slide of the vehicle's own, or one this watch does not explain.</summary>
        public int SlidOtherwise;

        public float FastestOtherwise;

        /// <summary>Whether there is anything to write down.</summary>
        public bool Worth
        {
            get { return SlidAfterUneven > 0 || SlidOtherwise > 0; }
        }

        public string Describe()
        {
            CultureInfo plain = CultureInfo.InvariantCulture;
            return Steps.ToString(plain) + " step(s), " + Uneven.ToString(plain) + " of them unlike the one before; a wheel slid faster than "
                + SkidWatch.Slide.ToString("0", plain) + " m/s in " + SlidAfterUneven.ToString(plain) + " step(s) just after one of those (up to "
                + FastestAfterUneven.ToString("0.0", plain) + " m/s: how it is shown here, not sounded) and in " + SlidOtherwise.ToString(plain)
                + " other step(s) (up to " + FastestOtherwise.ToString("0.0", plain) + " m/s: sounded as the game does)";
        }
    }

    /// <summary>
    /// Which steps of a followed vehicle its tyres' squeal is silent in, and what its wheels slid.
    ///
    /// The game makes the squeal of each wheel from how fast its tyre slides over the road, which it works out from the
    /// speed of the vehicle's body at the wheel and the turn of the wheel. A copy that another machine runs has the speed
    /// this machine moves it at, step by step, and its wheels are turned by that speed a frame later: a step unlike the
    /// one before (the copy put somewhere by its transform, or catching up after a hitch of either game) leaves the two
    /// apart, and the difference counts as sliding. For that step and the next few the slide is how the copy is shown,
    /// not what its tyres do. No car's own speed changes that much in a step: brakes take 0.2 m/s off in one.
    /// </summary>
    public sealed class SkidWatch
    {
        /// <summary>
        /// Steps of physics, from an uneven one, in which the squeal is silent: the step itself, the one after (the body's
        /// speed is read before or after the move, by the order of the scripts), and three more for the wheel to turn at
        /// the new speed.
        /// </summary>
        public const int QuietSteps = 5;

        /// <summary>
        /// Metres per second the speed a copy is shown at changes from one step to the next from which the step is uneven:
        /// 50 m/s², five times what a car's brakes or a crash into something soft do.
        /// </summary>
        public const float UnevenSpeed = 1f;

        /// <summary>Metres per second a tyre slides from which the game draws a skid mark: slower is not counted.</summary>
        public const float Slide = 4f;

        private int quietLeft;
        private SkidReport window;

        /// <summary>
        /// Whether a step is uneven: the copy was put somewhere in it, or was moved that much further or less far than in
        /// the step before (<paramref name="stepChange"/>, in metres, over a step of <paramref name="seconds"/>).
        /// </summary>
        public static bool IsUneven(bool put, float stepChange, float seconds)
        {
            return put || (seconds > 0f && stepChange > UnevenSpeed * seconds);
        }

        /// <summary>
        /// A step of physics: whether it was uneven, and the fastest any of the vehicle's wheels slides. Returns whether
        /// the squeal is to be silent now.
        /// </summary>
        public bool Step(bool uneven, float slip)
        {
            if (uneven)
            {
                quietLeft = QuietSteps;
                window.Uneven++;
            }

            bool quiet = quietLeft > 0;
            if (quiet)
            {
                quietLeft--;
            }

            window.Steps++;
            if (slip > Slide)
            {
                if (quiet)
                {
                    window.SlidAfterUneven++;
                }
                else
                {
                    window.SlidOtherwise++;
                }
            }

            if (quiet)
            {
                if (slip > window.FastestAfterUneven)
                {
                    window.FastestAfterUneven = slip;
                }
            }
            else if (slip > window.FastestOtherwise)
            {
                window.FastestOtherwise = slip;
            }

            return quiet;
        }

        /// <summary>Ends the window: what was counted in it.</summary>
        public SkidReport Close()
        {
            SkidReport report = window;
            window = default(SkidReport);
            return report;
        }

        /// <summary>The vehicle is no longer followed: nothing is silent, nothing counted.</summary>
        public void Forget()
        {
            quietLeft = 0;
            window = default(SkidReport);
        }
    }
}
