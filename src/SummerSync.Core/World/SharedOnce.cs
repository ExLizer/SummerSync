namespace SummerSync.Core.World
{
    /// <summary>
    /// Something of the world that happens once and then stays so (the holiday present opened, the gift money in it taken),
    /// the same in every game: whichever game it happens in says so, and every other game makes it happen in its own world,
    /// the game's way. What the mod makes happen here because another game said so is not said again, and what was so in
    /// the host's world before the session (or since its last save) is said by the host as soon as it looks: a world that
    /// joins loaded that save, and would not have it otherwise.
    ///
    /// This class only decides; reading the game and making it happen there is the game side's.
    /// </summary>
    public sealed class SharedOnce
    {
        private readonly bool host;
        private bool looked;
        private bool byWord;

        public SharedOnce(bool host)
        {
            this.host = host;
        }

        /// <summary>Whether it has happened in this game, by itself or because another game said so.</summary>
        public bool Here { get; private set; }

        /// <summary>Whether another game said it happened, and it has not happened here yet.</summary>
        public bool Wanted { get; private set; }

        /// <summary>Whether it happened here because another game said so.</summary>
        public bool ByWord
        {
            get { return byWord; }
        }

        /// <summary>
        /// How this game has it now. True when this game is to say that it happened: it has just happened here by itself, or,
        /// on the host, it was so when it first looked.
        /// </summary>
        public bool Observe(bool happened)
        {
            if (!looked)
            {
                looked = true;
                Here = happened;
                if (happened)
                {
                    Wanted = false;
                }

                return happened && host;
            }

            if (!happened || Here)
            {
                return false;
            }

            Here = true;
            Wanted = false;
            return true;
        }

        /// <summary>Another game says it happened (or not: nothing to do, it does not unhappen).</summary>
        public void Hear(bool happened)
        {
            if (happened && !Here)
            {
                Wanted = true;
            }
        }

        /// <summary>The game side made it happen here because another game said so.</summary>
        public void DoneByWord()
        {
            looked = true;
            Here = true;
            Wanted = false;
            byWord = true;
        }
    }
}
