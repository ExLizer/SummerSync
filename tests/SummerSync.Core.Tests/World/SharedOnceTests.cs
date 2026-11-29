using SummerSync.Core.World;

namespace SummerSync.Core.Tests.World;

public class SharedOnceTests
{
    [Fact]
    public void TheHostSaysWhatWasSoWhenItFirstLooks()
    {
        var host = new SharedOnce(true);

        Assert.True(host.Observe(true));
        Assert.True(host.Here);
        Assert.False(host.Observe(true));
    }

    [Fact]
    public void AClientDoesNotSayWhatItsWorldLoadedWith()
    {
        var client = new SharedOnce(false);

        Assert.False(client.Observe(true));
        Assert.True(client.Here);
        Assert.False(client.Observe(true));
    }

    [Fact]
    public void WhatHappensHereIsSaidOnce()
    {
        var client = new SharedOnce(false);
        Assert.False(client.Observe(false));

        Assert.True(client.Observe(true));
        Assert.False(client.Observe(true));
        Assert.False(client.ByWord);
    }

    [Fact]
    public void WhatAnotherGameSaysIsWantedUntilDoneAndNotSaidAgain()
    {
        var game = new SharedOnce(true);
        Assert.False(game.Observe(false));

        game.Hear(true);
        Assert.True(game.Wanted);

        game.DoneByWord();
        Assert.False(game.Wanted);
        Assert.True(game.ByWord);
        Assert.False(game.Observe(true));
    }

    [Fact]
    public void HeardBeforeTheFirstLookIsStillWanted()
    {
        // A world that joins hears the host's answer before it finds the thing.
        var client = new SharedOnce(false);
        client.Hear(true);

        Assert.False(client.Observe(false));
        Assert.True(client.Wanted);
    }

    [Fact]
    public void HeardWhenItHappenedHereAlreadyIsNothingToDo()
    {
        var client = new SharedOnce(false);
        client.Observe(false);
        Assert.True(client.Observe(true));

        client.Hear(true);
        Assert.False(client.Wanted);
    }

    [Fact]
    public void ItDoesNotUnhappen()
    {
        var client = new SharedOnce(false);
        client.Observe(false);
        client.Hear(true);
        client.Hear(false);
        Assert.True(client.Wanted);

        client.DoneByWord();
        client.Hear(false);
        Assert.True(client.Here);
        Assert.False(client.Wanted);
    }

    [Fact]
    public void LoadedSoMeansNothingIsWanted()
    {
        var client = new SharedOnce(false);
        client.Hear(true);

        Assert.False(client.Observe(true));
        Assert.False(client.Wanted);
    }
}
