using System;

namespace SummerSync.Core.Net
{
    /// <summary>A player the host turned away: their name, why, and the build of what differs.</summary>
    public sealed class RefusedJoin
    {
        public RefusedJoin(string name, DisconnectReason reason, string theirs)
        {
            Name = name ?? string.Empty;
            Reason = reason;
            Theirs = theirs ?? string.Empty;
        }

        public string Name { get; private set; }

        public DisconnectReason Reason { get; private set; }

        /// <summary>Their game's identity for a game that differs, their mod's version for a mod that differs; empty otherwise.</summary>
        public string Theirs { get; private set; }
    }

    /// <summary>
    /// Why a player could not join, in words for the players, and what to do about it. A game build is the identity of its
    /// main assembly (<c>GameBuild.Identify</c>): it differs when one copy is on a Steam beta branch, is damaged or older, or
    /// has had its files changed.
    /// </summary>
    public static class JoinRefusalText
    {
        private const string HostGamePrefix = "Host runs game version ";

        /// <summary>What a host says to a game it turns away for being another build (and the host's build in it).</summary>
        public static string GameRefusal(string host, string theirs)
        {
            return HostGamePrefix + host + ", you run " + theirs + ".";
        }

        /// <summary>The host's game in what it said turning this game away (<see cref="GameRefusal"/>); empty if it is not there.</summary>
        public static string HostGameIn(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            int start = text.IndexOf(HostGamePrefix, StringComparison.Ordinal);
            if (start < 0)
            {
                return string.Empty;
            }

            start += HostGamePrefix.Length;
            int end = text.IndexOf(", ", start, StringComparison.Ordinal);
            return end < 0 ? string.Empty : text.Substring(start, end - start);
        }

        /// <summary>The part of a game's identity that tells two builds apart ("5.0.0f4/9effc7e6" is "9effc7e6").</summary>
        public static string Short(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                return "?";
            }

            int slash = version.LastIndexOf('/');
            return slash >= 0 && slash < version.Length - 1 ? version.Substring(slash + 1) : version;
        }

        /// <summary>This game was turned away by a host whose game is another build: what it is and what both can do.</summary>
        public static string GuestGame(string host, string mine, bool spanish)
        {
            string builds = spanish
                ? " (la del anfitrión es " + Short(host) + ", la tuya " + Short(mine) + ")"
                : " (the host's is " + Short(host) + ", yours is " + Short(mine) + ")";
            return spanish
                ? "No se pudo entrar: tu My Summer Car no es la misma versión que la del anfitrión" + builds + ". " + WhatToDo(true)
                : "Could not join: your copy of My Summer Car is not the same build as the host's" + builds + ". " + WhatToDo(false);
        }

        /// <summary>A player this host turned away, in words for the host; null for a reason with nothing to do about it here.</summary>
        public static string HostRefused(RefusedJoin refused, string mine, bool spanish)
        {
            if (refused == null)
            {
                return null;
            }

            string who = "'" + refused.Name + "'";
            switch (refused.Reason)
            {
                case DisconnectReason.GameVersionMismatch:
                    return spanish
                        ? who + " no pudo entrar: su My Summer Car no es la misma versión que el tuyo (el suyo es " + Short(refused.Theirs) + ", el tuyo " + Short(mine) + "). " + WhatToDo(true)
                        : who + " could not join: their copy of My Summer Car is not the same build as yours (theirs is " + Short(refused.Theirs) + ", yours is " + Short(mine) + "). " + WhatToDo(false);
                case DisconnectReason.ModVersionMismatch:
                    return spanish
                        ? who + " no pudo entrar: tiene SummerSync " + refused.Theirs + " y vos " + mine + ". Todos necesitan la misma versión (el menú principal ofrece la más nueva)."
                        : who + " could not join: they have SummerSync " + refused.Theirs + " and you have " + mine + ". Everyone needs the same version (the main menu offers the newest).";
                default:
                    return null;
            }
        }

        private static string WhatToDo(bool spanish)
        {
            return spanish
                ? "Los dos: en Steam, en Propiedades de My Summer Car, poné Betas en \"Ninguna\", después Archivos instalados > Verificar integridad de los archivos del juego, y volvé a abrir el juego. Un mod o un parche que cambia los archivos del propio juego también lo causa."
                : "Both of you: in Steam, open My Summer Car's Properties, set Betas to \"None\", then Installed Files > Verify integrity of game files, and start the game again. A mod or patch that changes the game's own files also causes this.";
        }
    }
}
