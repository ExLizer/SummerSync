using SummerSync.Core.Vehicles;

namespace SummerSync.Core.Tests.Vehicles;

public class OwnerSpeedTests
{
    private const double Step = 0.02;

    private static OwnerSpeed From(double x)
    {
        var speed = new OwnerSpeed(150.0);
        speed.Start(x, 0, 0);
        return speed;
    }

    [Fact]
    public void A_jump_in_the_first_step_is_not_a_speed()
    {
        // The parked moped of a report: 0.8 m made up in the first steps after it got its physics, then nothing.
        OwnerSpeed speed = From(0);
        Assert.False(speed.Take(24.4, -23.6, -33.8, Step));
        Assert.Equal(0.0, speed.X);
        Assert.True(speed.Take(0, 0, 0, Step));
        Assert.Equal(0.0, speed.X);
        Assert.Equal(1, speed.Jumps);
    }

    [Fact]
    public void An_owner_who_was_already_driving_is_believed_after_a_few_steps()
    {
        OwnerSpeed speed = From(0);
        Assert.False(speed.Take(20, 0, 0, Step));
        Assert.False(speed.Take(20.3, 0, 0, Step));
        Assert.True(speed.Take(20.5, 0, 0, Step));
        Assert.Equal(20.5, speed.X);
        Assert.True(speed.Take(20.6, 0, 0, Step));
    }

    [Fact]
    public void Jumps_that_do_not_agree_are_never_a_speed()
    {
        OwnerSpeed speed = From(0);
        for (int i = 0; i < 10; i++)
        {
            Assert.False(speed.Take(i % 2 == 0 ? 40 : -40, 0, 0, Step));
        }

        Assert.Equal(0.0, speed.X);
        Assert.Equal(10, speed.Jumps);
    }

    [Fact]
    public void Driving_and_stopping_are_taken_at_once()
    {
        OwnerSpeed speed = From(20);
        Assert.True(speed.Take(20.3, 0, 0, Step));
        Assert.True(speed.Take(0, 0, 0, Step));
        Assert.Equal(0.0, speed.X);
    }

    [Fact]
    public void Too_fast_or_not_a_number_is_never_a_speed()
    {
        OwnerSpeed speed = From(10);
        for (int i = 0; i < 5; i++)
        {
            Assert.False(speed.Take(1176, 0, 0, Step));
            Assert.False(speed.Take(double.NaN, 0, 0, Step));
        }

        Assert.Equal(10.0, speed.X);
    }

    [Fact]
    public void Starting_again_forgets_the_steps_of_before()
    {
        OwnerSpeed speed = From(0);
        speed.Take(20, 0, 0, Step);
        speed.Take(20, 0, 0, Step);
        speed.Start(0, 0, 0);
        Assert.False(speed.Take(20, 0, 0, Step));
        Assert.Equal(1, speed.Jumps);
    }
}
