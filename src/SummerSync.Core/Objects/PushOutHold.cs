namespace SummerSync.Core.Objects
{
    /// <summary>
    /// For how long a thing that starts its physics on a vehicle is pushed out of what it overlaps slowly.
    ///
    /// A thing that another machine left inside a vehicle starts its physics here where that machine had it, which may be
    /// across something of the vehicle: the two games do not hold a part in a hand the same way. Unity separates what
    /// overlaps as fast as it takes unless told a limit, so the thing is given one. The limit used to be lifted after a
    /// fixed time, and a thing still wedged in then was thrown out at once: a dashboard a guest let go of at its place
    /// in the Satsuma broke the windscreen (its joint gives at 6,000 N) 1.5 s after the host's game took it (a report of
    /// 2026-11-30, repeated on 2026-12-04: no break while the limit held, the break in the step after it was lifted,
    /// and none with the limit kept, the dashboard asleep across the glass for 51 s).
    ///
    /// So the limit is kept for at least <see cref="Seconds"/> and until the thing has been clear for
    /// <see cref="RestSeconds"/>: at rest and off every vehicle. At rest alone is not enough: a body that barely moves
    /// falls asleep where it is, still across what it was being pushed out of, and is thrown the next time something
    /// wakes it. On board, the limit stays; it only makes what overlaps come apart slowly.
    /// </summary>
    public struct PushOutHold
    {
        /// <summary>The least time the limit is kept, as a vehicle's after a hand-over.</summary>
        public const double Seconds = 1.5;

        /// <summary>How long the thing has to have been at rest off every vehicle before the limit is lifted.</summary>
        public const double RestSeconds = 0.5;

        private double until;
        private double restingSince;
        private bool resting;

        /// <summary>A hold that starts at <paramref name="now"/>.</summary>
        public static PushOutHold From(double now)
        {
            return new PushOutHold { until = now + Seconds };
        }

        /// <summary>Starts the least time again: the thing started its physics on a vehicle once more.</summary>
        public void Again(double now)
        {
            until = now + Seconds;
            resting = false;
        }

        /// <summary>
        /// Once a frame: whether the thing is clear now (at rest, and on no vehicle). Returns whether the limit can be
        /// lifted.
        /// </summary>
        public bool Over(double now, bool clear)
        {
            if (!clear)
            {
                resting = false;
                return false;
            }

            if (!resting)
            {
                resting = true;
                restingSince = now;
            }

            return now >= until && now - restingSince >= RestSeconds;
        }
    }
}
