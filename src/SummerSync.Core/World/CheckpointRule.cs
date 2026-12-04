namespace SummerSync.Core.World
{
    /// <summary>What a client's game has to do for its police checkpoint to be as the host says.</summary>
    public enum CheckpointStep
    {
        /// <summary>It is as the host says.</summary>
        None,

        /// <summary>The game's machine goes to the state of the host's place, which moves the police there.</summary>
        ToPlace,

        /// <summary>The police are at the host's place and the checkpoint is off: it is switched on.</summary>
        SwitchOn,

        /// <summary>The game's machine goes to the state that switches the checkpoint off.</summary>
        ToOff,
    }

    /// <summary>
    /// The host's game draws the day's police checkpoint, and a client shows it by taking its own machine through the same
    /// states. That machine has a gate of its own after the place's state: by night it goes on, and with its player near
    /// home it switches the checkpoint off again, all in the step that was meant to show it. The host draws at dawn, when
    /// the client's night may not be over yet. So what the client shows is compared with what the host said, when it is
    /// said and now and then after, and the difference is what is done.
    /// </summary>
    public static class CheckpointRule
    {
        /// <param name="hostPlace">The host's place, 1 up; 0 for none.</param>
        /// <param name="hostOn">Whether the host's checkpoint is on.</param>
        /// <param name="placeHere">Where this game's police are, 1 up; 0 if nowhere known.</param>
        /// <param name="onHere">Whether this game's checkpoint is on.</param>
        /// <param name="places">How many places there are.</param>
        public static CheckpointStep Step(int hostPlace, bool hostOn, int placeHere, bool onHere, int places)
        {
            if (!hostOn || hostPlace < 1 || hostPlace > places)
            {
                return onHere ? CheckpointStep.ToOff : CheckpointStep.None;
            }

            if (placeHere != hostPlace)
            {
                return CheckpointStep.ToPlace;
            }

            return onHere ? CheckpointStep.None : CheckpointStep.SwitchOn;
        }
    }
}
