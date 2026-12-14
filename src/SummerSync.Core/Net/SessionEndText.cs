using System;

namespace SummerSync.Core.Net
{
    /// <summary>
    /// What a player is told, in words and in their language, when a session ends on its own or a join does not get through:
    /// the log keeps the technical line, the player gets what happened and what to do. The other builds and game versions
    /// are put in words by <see cref="JoinRefusalText"/>.
    /// </summary>
    public static class SessionEndText
    {
        private const string EnterPrefix = "k_EChatRoomEnterResponse";

        /// <summary>
        /// This game, a guest, lost its session for <paramref name="reason"/>; null for a reason told elsewhere (closed by this
        /// player, another build of the mod or of the game).
        /// </summary>
        public static string Guest(DisconnectReason reason, bool spanish)
        {
            switch (reason)
            {
                case DisconnectReason.HostClosed:
                    return spanish
                        ? "El anfitrión cerró la sesión."
                        : "The host closed the session.";
                case DisconnectReason.Timeout:
                case DisconnectReason.ReliableOverflow:
                    return spanish
                        ? "Se perdió la conexión con el anfitrión: no llegó nada de su juego por varios segundos (se trabó o se cerró, o se cortó la conexión por Steam). Para seguir juntos, volvé al menú y conectate de nuevo."
                        : "The connection to the host was lost: nothing came from their game for several seconds (it froze or closed, or the connection over Steam broke). To go on together, go back to the menu and join again.";
                case DisconnectReason.ConnectFailed:
                    return spanish
                        ? "No se pudo entrar: el juego del anfitrión no contestó por Steam. Pedile que te invite de nuevo; si sigue, reinicien Steam los dos."
                        : "Could not join: the host's game did not answer over Steam. Ask them to invite you again; if it goes on, both of you restart Steam.";
                case DisconnectReason.ServerFull:
                    return spanish
                        ? "No se pudo entrar: la sesión del anfitrión está llena."
                        : "Could not join: the host's session is full.";
                case DisconnectReason.ProtocolError:
                    return spanish
                        ? "La sesión se cerró: llegó del anfitrión algo que este juego no pudo leer. Si vuelve a pasar, mandá un reporte de bug desde el menú."
                        : "The session closed: something came from the host that this game could not read. If it happens again, send a bug report from the menu.";
                default:
                    return null;
            }
        }

        /// <summary>Whether a player who went away for <paramref name="reason"/> dropped out (their connection broke) instead of leaving.</summary>
        public static bool DroppedOut(DisconnectReason reason)
        {
            return reason == DisconnectReason.Timeout || reason == DisconnectReason.ReliableOverflow;
        }

        /// <summary>The host's words for a guest who dropped out (<see cref="DroppedOut"/>) instead of leaving.</summary>
        public static string Lost(string name, bool spanish)
        {
            return spanish
                ? name + " perdió la conexión (no llegó nada de su juego por varios segundos)."
                : name + " lost the connection (nothing came from their game for several seconds).";
        }

        /// <summary>
        /// Steam did not let this game into a friend's lobby: <paramref name="response"/> is its answer as its enum names it
        /// ("k_EChatRoomEnterResponseDoesntExist"), or the mod's words for a call that failed.
        /// </summary>
        public static string LobbyEntry(string response, bool spanish)
        {
            switch (EnterResponse(response))
            {
                case "DoesntExist":
                    return spanish
                        ? "No se pudo entrar al lobby: ya no existe (el anfitrión lo cerró o salió del juego). Pedile una invitación nueva."
                        : "Could not enter the lobby: it no longer exists (the host closed it or left the game). Ask them for a new invite.";
                case "NotAllowed":
                    return spanish
                        ? "No se pudo entrar al lobby: Steam no te deja (es solo para amigos del anfitrión en Steam)."
                        : "Could not enter the lobby: Steam does not let you in (it is only for the host's friends on Steam).";
                case "Full":
                    return spanish
                        ? "No se pudo entrar al lobby: está lleno."
                        : "Could not enter the lobby: it is full.";
                case "Banned":
                case "CommunityBan":
                    return spanish
                        ? "No se pudo entrar al lobby: Steam dice que esta cuenta tiene prohibido entrar."
                        : "Could not enter the lobby: Steam says this account is banned from it.";
                case "Limited":
                    return spanish
                        ? "No se pudo entrar al lobby: Steam dice que esta cuenta es limitada y no puede entrar a lobbies."
                        : "Could not enter the lobby: Steam says this account is limited and may not join lobbies.";
                case "MemberBlockedYou":
                    return spanish
                        ? "No se pudo entrar al lobby: alguien que está adentro te bloqueó en Steam."
                        : "Could not enter the lobby: someone in it has blocked you on Steam.";
                case "YouBlockedMember":
                    return spanish
                        ? "No se pudo entrar al lobby: bloqueaste en Steam a alguien que está adentro. Desbloquealo y probá de nuevo."
                        : "Could not enter the lobby: you have blocked someone in it on Steam. Unblock them and try again.";
                default:
                    string said = string.IsNullOrEmpty(response) ? "?" : response;
                    return spanish
                        ? "No se pudo entrar al lobby: Steam dio un error (" + said + "). Pedile al anfitrión una invitación nueva; si sigue, reinicien Steam los dos."
                        : "Could not enter the lobby: Steam gave an error (" + said + "). Ask the host for a new invite; if it goes on, both of you restart Steam.";
            }
        }

        /// <summary>A Steam invite this game did not take, because it is in a session already (its own lobby or a friend's).</summary>
        public static string InviteIgnored(bool spanish)
        {
            return spanish
                ? "No se tomó la invitación de Steam: ya estás en una sesión (tu propio lobby o el de un amigo). Salí primero (CLOSE LOBBY o LEAVE LOBBY en el menú principal) y aceptala de nuevo."
                : "The Steam invite was not taken: you are in a session already (your own lobby or a friend's). Leave it first (CLOSE LOBBY or LEAVE LOBBY in the main menu), then accept it again.";
        }

        private static string EnterResponse(string response)
        {
            return response != null && response.StartsWith(EnterPrefix, StringComparison.Ordinal) ? response.Substring(EnterPrefix.Length) : string.Empty;
        }
    }
}
