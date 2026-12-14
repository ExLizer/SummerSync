using SummerSync.Core.Net;

namespace SummerSync.Core.Tests.Net;

public class JoinRefusalTextTests
{
    [Fact]
    public void A_host_that_turns_another_build_of_the_game_away_says_so_on_both_sides_with_what_to_do()
    {
        var net = new SessionNet();
        var refused = new List<RefusedJoin>();
        net.Host.Session.Refused += refused.Add;
        SessionNet.Node client = net.AddClient("hay fay", configure: config => config.GameVersion = "5.0.0f4/9effc7e6");

        net.Run(1);

        // The host: who, why, and their build; its log says what the other side was told.
        RefusedJoin first = refused.First();
        Assert.Equal("hay fay", first.Name);
        Assert.Equal(DisconnectReason.GameVersionMismatch, first.Reason);
        Assert.Equal("5.0.0f4/9effc7e6", first.Theirs);
        Assert.Contains(net.Host.Log, entry => entry.Message.Contains("Rejected 'hay fay'") && entry.Message.Contains("Told them: Host runs game version"));

        // The one turned away gets the host's build in its text, and the words for the player come out of it.
        string host = JoinRefusalText.HostGameIn(client.LastDisconnectText);
        Assert.Equal("5.0.0f4/1", host);
        string words = JoinRefusalText.GuestGame(host, "5.0.0f4/9effc7e6", false);
        Assert.Contains("not the same build as the host's", words);
        Assert.Contains("yours is 9effc7e6", words);
        Assert.Contains("Verify integrity of game files", words);
        Assert.Contains("Betas", words);

        string hostWords = JoinRefusalText.HostRefused(first, "5.0.0f4/e30ef95a", false)!;
        Assert.StartsWith("'hay fay' could not join", hostWords);
        Assert.Contains("theirs is 9effc7e6, yours is e30ef95a", hostWords);
    }

    [Fact]
    public void The_words_come_in_spanish_too()
    {
        string guest = JoinRefusalText.GuestGame("5.0.0f4/e30ef95a", "5.0.0f4/9effc7e6", true);
        Assert.StartsWith("No se pudo entrar: tu My Summer Car no es la misma versión", guest);
        Assert.Contains("la del anfitrión es e30ef95a, la tuya 9effc7e6", guest);
        Assert.Contains("Verificar integridad de los archivos del juego", guest);

        string host = JoinRefusalText.HostRefused(new RefusedJoin("Shulius", DisconnectReason.ModVersionMismatch, "0.2.40+fb2da1ec"), "0.2.41+68177006", true)!;
        Assert.Equal("'Shulius' no pudo entrar: tiene SummerSync 0.2.40 y vos 0.2.41. Todos necesitan la misma versión: tiene que actualizar (el menú principal ofrece la más nueva).", host);

        string mod = JoinRefusalText.GuestMod("0.2.41", "v0.2.43-46ec3c02", true);
        Assert.Equal("No se pudo entrar: el anfitrión tiene SummerSync 0.2.41 y vos 0.2.43. Todos necesitan la misma versión: el anfitrión tiene que actualizar (el menú principal ofrece la más nueva).", mod);
    }

    [Fact]
    public void A_host_with_another_build_of_the_mod_says_its_build_and_the_guest_is_told_who_is_behind()
    {
        var net = new SessionNet();
        var refused = new List<RefusedJoin>();
        net.Host.Session.Refused += refused.Add;
        SessionNet.Node client = net.AddClient("Shulius", configure: config => config.ModVersion = "0.2.0+0badc0de");

        net.Run(1);

        // The host runs 0.1.0: the one turned away reads it from the host's words, and is the newer one.
        Assert.Equal("0.1.0", JoinRefusalText.HostModIn(client.LastDisconnectText));
        string words = JoinRefusalText.GuestMod(JoinRefusalText.HostModIn(client.LastDisconnectText), "0.2.0+0badc0de", false);
        Assert.Equal("Could not join: the host has SummerSync 0.1.0 and you have 0.2.0. Everyone needs the same version: the host has to update (the main menu offers the newest).", words);

        string hostWords = JoinRefusalText.HostRefused(refused.Single(), "0.1.0", false)!;
        Assert.Equal("'Shulius' could not join: they have SummerSync 0.2.0 and you have 0.1.0. Everyone needs the same version: update yours (the main menu offers the newest).", hostWords);
    }

    [Fact]
    public void A_host_that_speaks_another_protocol_says_its_build_too()
    {
        string text = JoinRefusalText.ProtocolRefusal(43, 42, "v0.2.43-46ec3c02");
        Assert.Equal("Host speaks protocol 43, you speak 42. Host runs SummerSync v0.2.43-46ec3c02.", text);
        Assert.Equal("v0.2.43-46ec3c02", JoinRefusalText.HostModIn(text));

        // What hosts before these words said: no build in it, so the guest takes the one of the lobby.
        Assert.Equal(string.Empty, JoinRefusalText.HostModIn("Host speaks protocol 42, you speak 43."));
        Assert.Equal(string.Empty, JoinRefusalText.HostModIn(null!));

        // A guest behind, and one whose host is not known.
        Assert.Equal(
            "Could not join: the host has SummerSync 0.2.43 and you have 0.2.42. Everyone needs the same version: update yours (the main menu offers the newest).",
            JoinRefusalText.GuestMod(JoinRefusalText.HostModIn(text), "v0.2.42-1a2b3c4d", false));
        Assert.Equal(
            "Could not join: the host has another version of SummerSync than yours (0.2.43). Everyone needs the same version: whoever is behind updates (the main menu offers the newest).",
            JoinRefusalText.GuestMod(string.Empty, "v0.2.43-46ec3c02", false));

        // The host is told of the one it turned away for the protocol as for the build.
        string host = JoinRefusalText.HostRefused(new RefusedJoin("Shulius", DisconnectReason.ProtocolMismatch, "v0.2.42-1a2b3c4d"), "v0.2.43-46ec3c02", false)!;
        Assert.Equal("'Shulius' could not join: they have SummerSync 0.2.42 and you have 0.2.43. Everyone needs the same version: they have to update (the main menu offers the newest).", host);
    }

    [Fact]
    public void Builds_are_told_apart_by_their_numbers_and_the_same_numbers_keep_the_revision()
    {
        Assert.True(JoinRefusalText.CompareMod("v0.2.41-68177006", "0.2.43") < 0);
        Assert.True(JoinRefusalText.CompareMod("0.2.41+68177006", "v0.2.43-46ec3c02") < 0);
        Assert.True(JoinRefusalText.CompareMod("0.2.43", "0.2.41+68177006") > 0);
        Assert.True(JoinRefusalText.CompareMod("0.2.9", "0.2.10") < 0);
        Assert.True(JoinRefusalText.CompareMod("0.3", "0.2.43") > 0);
        Assert.Equal(0, JoinRefusalText.CompareMod("v0.2.43-aaaaaaaa", "v0.2.43-bbbbbbbb"));
        Assert.Equal(0, JoinRefusalText.CompareMod("dev", "0.2.43"));
        Assert.Equal(0, JoinRefusalText.CompareMod(null!, "0.2.43"));
        Assert.Equal("0.2.43", JoinRefusalText.ModShort("0.2.43+46ec3c02"));
        Assert.Equal("0.2.43", JoinRefusalText.ModShort("v0.2.43-46ec3c02"));
        Assert.Equal("v", JoinRefusalText.ModShort("v"));
        Assert.Equal("?", JoinRefusalText.ModShort(string.Empty));

        Assert.Equal(
            "Could not join: the host has SummerSync v0.2.43-aaaaaaaa and you have v0.2.43-bbbbbbbb. Everyone needs the same build of the mod: both of you, get it from the same place.",
            JoinRefusalText.GuestMod("v0.2.43-aaaaaaaa", "v0.2.43-bbbbbbbb", false));
    }

    [Fact]
    public void Only_what_the_players_can_do_something_about_is_put_in_words()
    {
        Assert.Null(JoinRefusalText.HostRefused(new RefusedJoin("Shulius", DisconnectReason.ServerFull, string.Empty), "x", false));
        Assert.Null(JoinRefusalText.HostRefused(null!, "x", false));
        Assert.Equal(string.Empty, JoinRefusalText.HostGameIn("Host runs SummerSync 0.2.41, you run 0.2.40."));
        Assert.Equal(string.Empty, JoinRefusalText.HostGameIn(null!));
        Assert.Equal("?", JoinRefusalText.Short(string.Empty));
        Assert.Equal("unknown", JoinRefusalText.Short("5.0.0f4/unknown"));
    }
}
