using SummerSync.Core.Net;

namespace SummerSync.Core.Tests.Net;

public class SessionEndTextTests
{
    [Fact]
    public void A_guest_whose_session_ends_on_its_own_is_told_why_and_what_to_do()
    {
        string lost = SessionEndText.Guest(DisconnectReason.Timeout, false)!;
        Assert.StartsWith("The connection to the host was lost", lost);
        Assert.Contains("go back to the menu and join again", lost);
        Assert.Equal(lost, SessionEndText.Guest(DisconnectReason.ReliableOverflow, false));
        Assert.Equal("The host closed the session.", SessionEndText.Guest(DisconnectReason.HostClosed, false));
        Assert.Equal("Could not join: the host's session is full.", SessionEndText.Guest(DisconnectReason.ServerFull, false));
        Assert.Contains("did not answer over Steam", SessionEndText.Guest(DisconnectReason.ConnectFailed, false));
        Assert.Contains("could not read", SessionEndText.Guest(DisconnectReason.ProtocolError, false));
        Assert.StartsWith("Se perdió la conexión con el anfitrión", SessionEndText.Guest(DisconnectReason.Timeout, true));
        Assert.Equal("El anfitrión cerró la sesión.", SessionEndText.Guest(DisconnectReason.HostClosed, true));
    }

    [Theory]
    [InlineData(DisconnectReason.ClosedByUser)]
    [InlineData(DisconnectReason.None)]
    [InlineData(DisconnectReason.ProtocolMismatch)]
    [InlineData(DisconnectReason.ModVersionMismatch)]
    [InlineData(DisconnectReason.GameVersionMismatch)]
    public void What_the_player_did_or_what_is_told_elsewhere_has_no_words_here(DisconnectReason reason)
    {
        Assert.Null(SessionEndText.Guest(reason, false));
    }

    [Fact]
    public void A_guest_who_drops_out_is_told_apart_from_one_who_leaves()
    {
        Assert.True(SessionEndText.DroppedOut(DisconnectReason.Timeout));
        Assert.True(SessionEndText.DroppedOut(DisconnectReason.ReliableOverflow));
        Assert.False(SessionEndText.DroppedOut(DisconnectReason.ClosedByUser));
        Assert.False(SessionEndText.DroppedOut(DisconnectReason.None));
        Assert.Equal("Shulius lost the connection (nothing came from their game for several seconds).", SessionEndText.Lost("Shulius", false));
        Assert.Equal("Shulius perdió la conexión (no llegó nada de su juego por varios segundos).", SessionEndText.Lost("Shulius", true));
    }

    [Fact]
    public void Steams_answers_to_entering_a_lobby_are_put_in_words()
    {
        Assert.Equal(
            "Could not enter the lobby: it no longer exists (the host closed it or left the game). Ask them for a new invite.",
            SessionEndText.LobbyEntry("k_EChatRoomEnterResponseDoesntExist", false));
        Assert.Contains("only for the host's friends", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseNotAllowed", false));
        Assert.Equal("Could not enter the lobby: it is full.", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseFull", false));
        Assert.Contains("banned", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseBanned", false));
        Assert.Contains("banned", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseCommunityBan", false));
        Assert.Contains("limited", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseLimited", false));
        Assert.Contains("has blocked you", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseMemberBlockedYou", false));
        Assert.Contains("Unblock them", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseYouBlockedMember", false));
        Assert.StartsWith("No se pudo entrar al lobby: ya no existe", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseDoesntExist", true));
    }

    [Fact]
    public void An_answer_with_no_reading_is_named_as_steam_names_it()
    {
        string error = SessionEndText.LobbyEntry("k_EChatRoomEnterResponseError", false);
        Assert.Equal("Could not enter the lobby: Steam gave an error (k_EChatRoomEnterResponseError). Ask the host for a new invite; if it goes on, both of you restart Steam.", error);
        Assert.Contains("(Steam I/O failure)", SessionEndText.LobbyEntry("Steam I/O failure", false));
        Assert.Contains("(?)", SessionEndText.LobbyEntry(null!, false));
        Assert.Contains("(k_EChatRoomEnterResponseClanDisabled)", SessionEndText.LobbyEntry("k_EChatRoomEnterResponseClanDisabled", true));
    }

    [Fact]
    public void An_invite_taken_while_in_a_session_says_how_to_take_it()
    {
        Assert.Contains("Leave it first (CLOSE LOBBY or LEAVE LOBBY in the main menu)", SessionEndText.InviteIgnored(false));
        Assert.StartsWith("No se tomó la invitación de Steam", SessionEndText.InviteIgnored(true));
    }
}
