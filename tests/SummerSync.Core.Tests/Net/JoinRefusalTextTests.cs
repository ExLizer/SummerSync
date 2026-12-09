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
        Assert.Equal("'Shulius' no pudo entrar: tiene SummerSync 0.2.40+fb2da1ec y vos 0.2.41+68177006. Todos necesitan la misma versión (el menú principal ofrece la más nueva).", host);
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
