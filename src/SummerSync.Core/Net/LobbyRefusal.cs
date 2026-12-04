using System;

namespace SummerSync.Core.Net
{
    /// <summary>Why Steam did not make a lobby, as far as the game can tell, for the words the player is given.</summary>
    public enum LobbyRefusalCause
    {
        /// <summary>A result with no known reading: the player gets Steam's own name for it.</summary>
        Unknown,

        /// <summary>Access denied, and Steam says this account has no licence for the game.</summary>
        NotOwned,

        /// <summary>Access denied on a copy that belongs to another account (Family Sharing).</summary>
        Borrowed,

        /// <summary>Access denied on a copy this account owns: Steam does not say more.</summary>
        Denied,

        /// <summary>Steam is not connected to its servers.</summary>
        NoConnection,

        /// <summary>Steam did not answer in time.</summary>
        Timeout,

        /// <summary>Too many lobbies asked for in a short time.</summary>
        TooMany,
    }

    /// <summary>
    /// Reads the result of a lobby that Steam did not create. Steam answers "access denied" when "the client does not have
    /// rights to play the game" (its documentation of LobbyCreated_t): what the game knows about the licence then tells
    /// which of the cases it is.
    /// </summary>
    public static class LobbyRefusal
    {
        /// <param name="result">Steam's result as its enum names it ("k_EResultAccessDenied"), or the mod's words for a failed call.</param>
        /// <param name="licenceKnown">Whether Steam could be asked about the licence at all.</param>
        /// <param name="subscribed">Whether Steam says this account may run the game.</param>
        /// <param name="owner">The account the copy belongs to, or 0 if unknown.</param>
        /// <param name="self">The account that plays.</param>
        public static LobbyRefusalCause Cause(string result, bool licenceKnown, bool subscribed, ulong owner, ulong self)
        {
            string name = result ?? string.Empty;
            if (Is(name, "AccessDenied"))
            {
                if (licenceKnown && !subscribed)
                {
                    return LobbyRefusalCause.NotOwned;
                }

                return licenceKnown && owner != 0 && owner != self ? LobbyRefusalCause.Borrowed : LobbyRefusalCause.Denied;
            }

            if (Is(name, "NoConnection") || Is(name, "ServiceUnavailable") || Is(name, "NotLoggedOn") || name.IndexOf("I/O failure", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return LobbyRefusalCause.NoConnection;
            }

            if (Is(name, "Timeout"))
            {
                return LobbyRefusalCause.Timeout;
            }

            return Is(name, "LimitExceeded") || Is(name, "RateLimitExceeded") ? LobbyRefusalCause.TooMany : LobbyRefusalCause.Unknown;
        }

        private static bool Is(string result, string name)
        {
            return string.Equals(result, "k_EResult" + name, StringComparison.Ordinal);
        }
    }
}
