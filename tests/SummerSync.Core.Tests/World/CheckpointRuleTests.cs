using SummerSync.Core.World;

namespace SummerSync.Core.Tests.World;

/// <summary>What a client does for its police checkpoint to be the host's.</summary>
public class CheckpointRuleTests
{
    private const int Places = 3;

    [Fact]
    public void A_checkpoint_of_the_host_s_takes_the_police_to_its_place()
    {
        Assert.Equal(CheckpointStep.ToPlace, CheckpointRule.Step(3, true, 0, false, Places));
        Assert.Equal(CheckpointStep.ToPlace, CheckpointRule.Step(3, true, 1, true, Places));
    }

    [Fact]
    public void Police_at_the_place_with_the_checkpoint_off_are_switched_on()
    {
        // The game's own machine went on by night and closed it in the same step.
        Assert.Equal(CheckpointStep.SwitchOn, CheckpointRule.Step(3, true, 3, false, Places));
    }

    [Fact]
    public void A_checkpoint_as_the_host_has_it_is_left_alone()
    {
        Assert.Equal(CheckpointStep.None, CheckpointRule.Step(2, true, 2, true, Places));
        Assert.Equal(CheckpointStep.None, CheckpointRule.Step(0, false, 2, false, Places));
        Assert.Equal(CheckpointStep.None, CheckpointRule.Step(2, false, 0, false, Places));
    }

    [Fact]
    public void No_checkpoint_in_the_host_s_game_closes_this_one()
    {
        Assert.Equal(CheckpointStep.ToOff, CheckpointRule.Step(0, false, 1, true, Places));
        Assert.Equal(CheckpointStep.ToOff, CheckpointRule.Step(2, false, 2, true, Places));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(-1)]
    [InlineData(200)]
    public void A_place_that_does_not_exist_is_no_checkpoint(int place)
    {
        Assert.Equal(CheckpointStep.ToOff, CheckpointRule.Step(place, true, 1, true, Places));
        Assert.Equal(CheckpointStep.None, CheckpointRule.Step(place, true, 0, false, Places));
    }
}
