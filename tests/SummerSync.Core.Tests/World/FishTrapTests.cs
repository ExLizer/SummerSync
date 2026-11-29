using SummerSync.Core.World;

namespace SummerSync.Core.Tests.World;

public class FishTrapTests
{
    [Theory]
    [InlineData(2, -1, 12, 1)]
    [InlineData(0, -1, 12, 0)]
    [InlineData(1, -3, 12, 0)]
    [InlineData(11, 1, 12, 12)]
    [InlineData(12, 1, 12, 12)]
    [InlineData(5, 0, 12, 5)]
    [InlineData(5, 0, 3, 3)]
    [InlineData(5, 2, -1, 0)]
    public void AChangeLeavesTheTrapBetweenNoneAndFull(int fish, int change, int most, int after)
    {
        Assert.Equal(after, FishTrap.Apply(fish, change, most));
    }

    [Fact]
    public void AChangeAsLargeAsAnIntDoesNotWrapAround()
    {
        Assert.Equal(12, FishTrap.Apply(int.MaxValue, int.MaxValue, 12));
        Assert.Equal(0, FishTrap.Apply(int.MinValue, int.MinValue, 12));
    }

    [Theory]
    [InlineData(0, 12, 2, 2)]
    [InlineData(2, 10, 0, -2)]
    [InlineData(3, 9, 3, 0)]
    [InlineData(0, 1, 3, 1)]
    [InlineData(2, 0, 5, 0)]
    [InlineData(2, 10, -4, -2)]
    [InlineData(0, 0, 0, 0)]
    public void TheFishShownFollowTheNumberAsFarAsThereAreFish(int shown, int hidden, int wanted, int moves)
    {
        Assert.Equal(moves, FishTrap.Moves(shown, hidden, wanted));
    }

    [Fact]
    public void TheTalliesHaveTheirOwnNames()
    {
        Assert.NotEqual(FishTrap.FishTally, FishTrap.HatchTally);
        Assert.StartsWith("fishtrap/", FishTrap.FishTally);
        Assert.StartsWith("fishtrap/", FishTrap.HatchTally);
    }
}
