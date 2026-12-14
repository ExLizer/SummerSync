using System;
using System.Globalization;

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

        /// <summary>
        /// Their game's identity for a game that differs, their mod's version for a mod or a protocol that differs; empty
        /// otherwise.
        /// </summary>
        public string Theirs { get; private set; }
    }

    /// <summary>
    /// Why a player could not join, in words for the players, and what to do about it. A game build is the identity of its
    /// main assembly (<c>GameBuild.Identify</c>): it differs when one copy is on a Steam beta branch, is damaged or older, or
    /// has had its files changed. A build of the mod is its tag, the version with the source revision ("v0.2.43-46ec3c02",
    /// <c>UpdateCheck.TagOf</c>); a lobby says only the version ("0.2.43"). Two builds that speak another protocol are turned
    /// away for that before their versions are compared.
    /// </summary>
    public static class JoinRefusalText
    {
        private const string HostGamePrefix = "Host runs game version ";
        private const string HostModPrefix = "Host runs SummerSync ";

        /// <summary>What a host says to a game it turns away for running another build of the mod (and the host's build in it).</summary>
        public static string ModRefusal(string host, string theirs)
        {
            return HostModPrefix + host + ", you run " + theirs + ". Every player needs the same build of the mod.";
        }

        /// <summary>What a host says to a game it turns away for speaking another protocol, with the host's build of the mod.</summary>
        public static string ProtocolRefusal(int host, int theirs, string hostMod)
        {
            return "Host speaks protocol " + host.ToString(CultureInfo.InvariantCulture) + ", you speak " + theirs.ToString(CultureInfo.InvariantCulture)
                + ". " + HostModPrefix + hostMod + ".";
        }

        /// <summary>
        /// The host's build of the mod in what it said turning this game away (<see cref="ModRefusal"/>,
        /// <see cref="ProtocolRefusal"/>); empty if it is not there (a host older than these words says only its protocol).
        /// </summary>
        public static string HostModIn(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            int start = text.IndexOf(HostModPrefix, StringComparison.Ordinal);
            if (start < 0)
            {
                return string.Empty;
            }

            start += HostModPrefix.Length;
            int end = text.IndexOf(", ", start, StringComparison.Ordinal);
            string found = end < 0 ? text.Substring(start) : text.Substring(start, end - start);
            return found.TrimEnd('.', ' ');
        }

        /// <summary>
        /// A build of the mod as the players know it, only its numbers ("v0.2.43-46ec3c02" and "0.2.43+46ec3c02" are
        /// "0.2.43").
        /// </summary>
        public static string ModShort(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                return "?";
            }

            string numbers = version[0] == 'v' || version[0] == 'V' ? version.Substring(1) : version;
            int revision = numbers.IndexOfAny(new[] { '+', '-' });
            numbers = revision >= 0 ? numbers.Substring(0, revision) : numbers;
            return numbers.Length == 0 ? version : numbers;
        }

        /// <summary>
        /// Which of two builds of the mod is the newer by their numbers ("v0.2.41-68177006" against "0.2.43"): below zero if
        /// <paramref name="a"/> is the older, above zero if it is the newer, zero if the numbers are the same or cannot be read.
        /// </summary>
        public static int CompareMod(string a, string b)
        {
            int[] first = Numbers(a);
            int[] second = Numbers(b);
            if (first == null || second == null)
            {
                return 0;
            }

            for (int i = 0; i < Math.Max(first.Length, second.Length); i++)
            {
                int x = i < first.Length ? first[i] : 0;
                int y = i < second.Length ? second[i] : 0;
                if (x != y)
                {
                    return x < y ? -1 : 1;
                }
            }

            return 0;
        }

        /// <summary>
        /// This game was turned away by a host with another build of the mod (<paramref name="host"/>, empty if not known):
        /// which one is behind and what to do.
        /// </summary>
        public static string GuestMod(string host, string mine, bool spanish)
        {
            if (string.IsNullOrEmpty(host))
            {
                return spanish
                    ? "No se pudo entrar: el anfitrión tiene otra versión de SummerSync que la tuya (" + ModShort(mine) + "). Todos necesitan la misma versión: el que esté atrasado actualiza (el menú principal ofrece la más nueva)."
                    : "Could not join: the host has another version of SummerSync than yours (" + ModShort(mine) + "). Everyone needs the same version: whoever is behind updates (the main menu offers the newest).";
            }

            int order = CompareMod(host, mine);
            string theirs = order == 0 ? host : ModShort(host);
            string ours = order == 0 ? mine : ModShort(mine);
            if (spanish)
            {
                return "No se pudo entrar: el anfitrión tiene SummerSync " + theirs + " y vos " + ours + ". "
                    + (order < 0 ? "Todos necesitan la misma versión: el anfitrión tiene que actualizar (el menú principal ofrece la más nueva)."
                        : order > 0 ? "Todos necesitan la misma versión: actualizá la tuya (el menú principal ofrece la más nueva)."
                        : "Todos necesitan la misma compilación del mod: bájenla los dos del mismo lugar.");
            }

            return "Could not join: the host has SummerSync " + theirs + " and you have " + ours + ". "
                + (order < 0 ? "Everyone needs the same version: the host has to update (the main menu offers the newest)."
                    : order > 0 ? "Everyone needs the same version: update yours (the main menu offers the newest)."
                    : "Everyone needs the same build of the mod: both of you, get it from the same place.");
        }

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
                case DisconnectReason.ProtocolMismatch:
                case DisconnectReason.ModVersionMismatch:
                    return HostMod(who, refused.Theirs, mine, spanish);
                default:
                    return null;
            }
        }

        private static string HostMod(string who, string theirs, string mine, bool spanish)
        {
            int order = CompareMod(theirs, mine);
            string other = order == 0 ? theirs : ModShort(theirs);
            string ours = order == 0 ? mine : ModShort(mine);
            if (spanish)
            {
                return who + " no pudo entrar: tiene SummerSync " + other + " y vos " + ours + ". Todos necesitan la misma versión"
                    + (order < 0 ? ": tiene que actualizar" : order > 0 ? ": actualizá la tuya" : string.Empty) + " (el menú principal ofrece la más nueva).";
            }

            return who + " could not join: they have SummerSync " + other + " and you have " + ours + ". Everyone needs the same version"
                + (order < 0 ? ": they have to update" : order > 0 ? ": update yours" : string.Empty) + " (the main menu offers the newest).";
        }

        private static int[] Numbers(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                return null;
            }

            string[] parts = ModShort(version).Split('.');
            var numbers = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                {
                    return null;
                }
            }

            return numbers;
        }

        private static string WhatToDo(bool spanish)
        {
            return spanish
                ? "Los dos: en Steam, en Propiedades de My Summer Car, poné Betas en \"Ninguna\", después Archivos instalados > Verificar integridad de los archivos del juego, y volvé a abrir el juego. Un mod o un parche que cambia los archivos del propio juego también lo causa."
                : "Both of you: in Steam, open My Summer Car's Properties, set Betas to \"None\", then Installed Files > Verify integrity of game files, and start the game again. A mod or patch that changes the game's own files also causes this.";
        }
    }
}
