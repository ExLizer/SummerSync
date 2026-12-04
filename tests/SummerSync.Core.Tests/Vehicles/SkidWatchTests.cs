using SummerSync.Core.Vehicles;
using Xunit;

namespace SummerSync.Core.Tests.Vehicles;

public class SkidWatchTests
{
    [Fact]
    public void A_copy_moved_evenly_sounds_as_the_game_makes_it()
    {
        var watch = new SkidWatch();

        for (int step = 0; step < 500; step++)
        {
            Assert.False(watch.Step(false, 1.2f));
        }

        SkidReport report = watch.Close();
        Assert.Equal(500, report.Steps);
        Assert.Equal(0, report.Uneven);
        Assert.False(report.Worth);
    }

    [Fact]
    public void A_step_is_uneven_if_the_copy_was_put_somewhere_or_its_speed_changed_as_no_cars_does()
    {
        // Brakes: 10 m/s², 4 mm less in a step of a fiftieth of a second.
        Assert.False(SkidWatch.IsUneven(false, 0.004f, 0.02f));
        Assert.False(SkidWatch.IsUneven(false, 0.02f, 0.02f));

        // Catching up after a hitch: 6 cm more than the step before is 3 m/s gained in one step.
        Assert.True(SkidWatch.IsUneven(false, 0.06f, 0.02f));
        Assert.True(SkidWatch.IsUneven(true, 0f, 0.02f));
        Assert.False(SkidWatch.IsUneven(false, 0.06f, 0f));
    }

    [Fact]
    public void A_copy_moved_unevenly_is_silent_for_that_step_and_a_few_more()
    {
        var watch = new SkidWatch();
        Assert.False(watch.Step(false, 1f));

        // Put by its transform at 15 m/s: the whole speed counts as sliding, in that step or the next.
        Assert.True(watch.Step(true, 1f));
        Assert.True(watch.Step(false, 15f));
        for (int step = 2; step < SkidWatch.QuietSteps; step++)
        {
            Assert.True(watch.Step(false, 6f));
        }

        Assert.False(watch.Step(false, 1f));

        SkidReport report = watch.Close();
        Assert.Equal(1, report.Uneven);
        Assert.Equal(SkidWatch.QuietSteps - 1, report.SlidAfterUneven);
        Assert.Equal(15f, report.FastestAfterUneven);
        Assert.Equal(0, report.SlidOtherwise);
        Assert.True(report.Worth);
        Assert.Contains("1 of them unlike the one before", report.Describe());
        Assert.Contains("up to 15.0 m/s", report.Describe());
    }

    [Fact]
    public void A_slide_of_the_vehicles_own_still_sounds_and_is_counted_apart()
    {
        var watch = new SkidWatch();

        // A drift: the copy moves sideways evenly, and its wheels read it.
        for (int step = 0; step < 30; step++)
        {
            Assert.False(watch.Step(false, 9f));
        }

        SkidReport report = watch.Close();
        Assert.Equal(30, report.SlidOtherwise);
        Assert.Equal(9f, report.FastestOtherwise);
        Assert.Equal(0, report.SlidAfterUneven);
    }

    [Fact]
    public void An_uneven_step_in_the_quiet_ones_starts_them_again_and_a_window_or_a_vehicle_let_go_starts_clean()
    {
        var watch = new SkidWatch();
        Assert.True(watch.Step(true, 0f));
        Assert.True(watch.Step(false, 0f));
        Assert.True(watch.Step(true, 0f));
        for (int step = 1; step < SkidWatch.QuietSteps; step++)
        {
            Assert.True(watch.Step(false, 0f));
        }

        Assert.False(watch.Step(false, 0f));
        Assert.Equal(2, watch.Close().Uneven);
        Assert.Equal(0, watch.Close().Steps);

        Assert.True(watch.Step(true, 20f));
        watch.Forget();
        Assert.False(watch.Step(false, 20f));
        Assert.Equal(1, watch.Close().SlidOtherwise);
    }
}
