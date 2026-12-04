using SummerSync.Core.Net;

namespace SummerSync.Core.Tests.Net;

/// <summary>What a lobby that Steam did not create is taken for.</summary>
public class LobbyRefusalTests
{
    private const ulong Self = 76561190000000001;
    private const ulong Other = 76561190000000002;

    [Fact]
    public void Access_denied_without_a_licence_is_a_game_this_account_does_not_own()
    {
        Assert.Equal(LobbyRefusalCause.NotOwned, LobbyRefusal.Cause("k_EResultAccessDenied", true, false, Self, Self));
        Assert.Equal(LobbyRefusalCause.NotOwned, LobbyRefusal.Cause("k_EResultAccessDenied", true, false, 0, Self));
    }

    [Fact]
    public void Access_denied_on_another_account_s_copy_is_a_borrowed_game()
    {
        Assert.Equal(LobbyRefusalCause.Borrowed, LobbyRefusal.Cause("k_EResultAccessDenied", true, true, Other, Self));
    }

    [Fact]
    public void Access_denied_on_an_owned_copy_or_with_nothing_known_is_only_that()
    {
        Assert.Equal(LobbyRefusalCause.Denied, LobbyRefusal.Cause("k_EResultAccessDenied", true, true, Self, Self));
        Assert.Equal(LobbyRefusalCause.Denied, LobbyRefusal.Cause("k_EResultAccessDenied", true, true, 0, Self));

        // Steam could not be asked: what it would have said is not guessed.
        Assert.Equal(LobbyRefusalCause.Denied, LobbyRefusal.Cause("k_EResultAccessDenied", false, false, 0, Self));
    }

    [Theory]
    [InlineData("k_EResultNoConnection", LobbyRefusalCause.NoConnection)]
    [InlineData("k_EResultServiceUnavailable", LobbyRefusalCause.NoConnection)]
    [InlineData("Steam I/O failure", LobbyRefusalCause.NoConnection)]
    [InlineData("k_EResultTimeout", LobbyRefusalCause.Timeout)]
    [InlineData("k_EResultLimitExceeded", LobbyRefusalCause.TooMany)]
    [InlineData("k_EResultFail", LobbyRefusalCause.Unknown)]
    [InlineData("", LobbyRefusalCause.Unknown)]
    [InlineData(null, LobbyRefusalCause.Unknown)]
    public void Other_results_are_read_by_their_name(string? result, LobbyRefusalCause cause)
    {
        // The licence does not change them.
        Assert.Equal(cause, LobbyRefusal.Cause(result!, true, false, Other, Self));
        Assert.Equal(cause, LobbyRefusal.Cause(result!, true, true, Self, Self));
    }
}
