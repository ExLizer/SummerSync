namespace SummerSync.Core.World
{
    /// <summary>
    /// When the host reads its saved world from disk again to offer it (<see cref="WorldShare"/>). The game side reads the
    /// files and says how they are (a stamp: every file's size and time); this class says when to look and when to read.
    ///
    /// The files change when the game saves. The game's own save ends in the main menu, so there they are looked at every
    /// few seconds. In the world they change when the mod saves it where it is (the toilets in a session, "ss save"):
    /// right after that save they are read and offered, so that whoever goes into the host's world from then on gets that
    /// save and not the one the session began with, and they are looked at for a while longer in case something else
    /// wrote them a moment later. A world offered empty is looked at in the world too: a new one is written by the licence
    /// just before the world loads.
    ///
    /// Files seen to change by themselves are read only once they have stayed the same for a moment (the game may still be
    /// writing them); the mod's own save has ended when it says so. A read during which they changed is not offered: they
    /// are read again at the next look.
    /// </summary>
    public sealed class WorldRescan
    {
        /// <summary>How often the files are looked at, when they are.</summary>
        public const double LookSeconds = 2.0;

        /// <summary>How long files that changed by themselves have to stay the same before they are read.</summary>
        public const double SettleSeconds = 1.5;

        /// <summary>How long after the mod's save in the world the files are still looked at there.</summary>
        public const double AfterSaveSeconds = 30.0;

        private string offered;
        private string seen;
        private double seenSince;
        private double nextLook = double.NegativeInfinity;
        private double lookUntil = double.NegativeInfinity;
        private bool saved;

        /// <summary>Whether a world has been offered since the last <see cref="Forget"/>.</summary>
        public bool HasOffered
        {
            get { return offered != null; }
        }

        /// <summary>Whether the mod has just saved the world where it is, and that save is not offered yet.</summary>
        public bool SavedHere
        {
            get { return saved; }
        }

        /// <summary>
        /// The mod saved the world where it is, and the save has been written: it is read at the next look, in the world
        /// too, and the files are looked at there for <see cref="AfterSaveSeconds"/>.
        /// </summary>
        public void Saved(double now)
        {
            saved = true;
            lookUntil = now + AfterSaveSeconds;
            nextLook = now;
        }

        /// <summary>
        /// Whether to look at the files now: before anything is offered, in the main menu, with a world offered empty, and in
        /// the world for a while after the mod's save; and then every <see cref="LookSeconds"/>.
        /// </summary>
        public bool Due(double now, bool inMenu, bool offeredEmpty)
        {
            if (offered != null && !inMenu && !offeredEmpty && now >= lookUntil)
            {
                // Out of the time after a save in the world: a save that changed nothing is not waited for any more.
                saved = false;
                return false;
            }

            if (now < nextLook)
            {
                return false;
            }

            nextLook = now + LookSeconds;
            return true;
        }

        /// <summary>
        /// With how the files are now (<paramref name="stamp"/>), at a look: whether to read them and offer what is read.
        /// </summary>
        public bool ShouldRead(double now, string stamp)
        {
            if (offered == null)
            {
                return true;
            }

            if (stamp == offered)
            {
                // Nothing new on disk: what is offered is what is there.
                saved = false;
                return false;
            }

            if (saved)
            {
                // The mod's own save, which has ended.
                return true;
            }

            if (stamp != seen)
            {
                seen = stamp;
                seenSince = now;
                return false;
            }

            return now - seenSince >= SettleSeconds;
        }

        /// <summary>What was read is offered; <paramref name="stamp"/> is how the files were when the read began.</summary>
        public void Offered(string stamp)
        {
            offered = stamp;
            seen = stamp;
            saved = false;
        }

        /// <summary>The files changed while they were being read: nothing is offered, and they are read again at the next look.</summary>
        public void Torn()
        {
            seen = null;
        }

        /// <summary>Another world is in use, or another session began: it is read and offered at once.</summary>
        public void Forget()
        {
            offered = null;
            seen = null;
            saved = false;
            nextLook = double.NegativeInfinity;
            lookUntil = double.NegativeInfinity;
        }
    }
}
