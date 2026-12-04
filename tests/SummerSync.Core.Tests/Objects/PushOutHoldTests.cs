using SummerSync.Core.Objects;
using Xunit;

namespace SummerSync.Core.Tests.Objects;

public class PushOutHoldTests
{
    [Fact]
    public void A_thing_clear_at_once_keeps_the_limit_for_the_least_time()
    {
        PushOutHold hold = PushOutHold.From(10.0);

        Assert.False(hold.Over(10.0, true));
        Assert.False(hold.Over(11.4, true));
        Assert.True(hold.Over(11.6, true));
    }

    [Fact]
    public void A_thing_still_on_the_vehicle_or_moving_keeps_the_limit_however_long_it_takes()
    {
        // The dashboard across the windscreen crept out for eight seconds and lay in the car: lifting the limit at 1.5 s broke
        // the glass.
        PushOutHold hold = PushOutHold.From(0.0);

        for (double now = 0.0; now < 8.0; now += 0.02)
        {
            Assert.False(hold.Over(now, false));
        }

        // Clear only since a moment ago: not yet.
        Assert.False(hold.Over(8.0, true));
        Assert.False(hold.Over(8.4, true));
        Assert.True(hold.Over(8.6, true));
    }

    [Fact]
    public void Moving_or_riding_again_starts_the_wait_again()
    {
        PushOutHold hold = PushOutHold.From(0.0);

        Assert.False(hold.Over(2.0, true));
        Assert.False(hold.Over(2.3, false));
        Assert.False(hold.Over(2.4, true));
        Assert.False(hold.Over(2.8, true));
        Assert.True(hold.Over(2.95, true));
    }

    [Fact]
    public void Starting_its_physics_on_a_vehicle_again_starts_the_least_time_again()
    {
        PushOutHold hold = PushOutHold.From(0.0);
        Assert.False(hold.Over(1.0, true));

        hold.Again(1.2);

        Assert.False(hold.Over(1.6, true));
        Assert.False(hold.Over(2.6, true));
        Assert.True(hold.Over(2.75, true));
    }
}
