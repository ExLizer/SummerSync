using System;
using SummerSync.Core.Vehicles;

namespace SummerSync.Core.Tests.Vehicles;

public class JointBreaksTests
{
    private static float AsUnitySendsIt(float breakForce)
    {
        return BitConverter.ToInt32(BitConverter.GetBytes(breakForce), 0);
    }

    [Theory]
    [InlineData(1149862000f, 1100f)]
    [InlineData(1133904000f, 300f)]
    [InlineData(1178305000f, 12000f)]
    [InlineData(1128792000f, 200f)]
    [InlineData(1215571000f, 250000f)]
    public void The_numbers_of_the_players_logs_are_round_break_forces(float logged, float limit)
    {
        // As the logs printed them ("0" format): a few newtons off at most, from the float the message is.
        Assert.Equal(limit, JointBreaks.Limit(logged), 0);
    }

    [Theory]
    [InlineData(1100f)]
    [InlineData(300f)]
    [InlineData(32000f)]
    [InlineData(0.5f)]
    public void A_break_force_comes_back_from_its_bits(float breakForce)
    {
        Assert.Equal(breakForce, JointBreaks.Limit(AsUnitySendsIt(breakForce)), 3);
    }

    [Fact]
    public void A_joint_without_a_limit_on_its_force_is_unlimited()
    {
        float infinite = JointBreaks.Limit(AsUnitySendsIt(float.PositiveInfinity));
        float held = JointBreaks.Limit(AsUnitySendsIt(HeldJoints.Held));

        Assert.True(JointBreaks.Unlimited(infinite));
        Assert.True(JointBreaks.Unlimited(held));
        Assert.True(JointBreaks.Unlimited(JointBreaks.Limit(2139095000f)));
        Assert.False(JointBreaks.Unlimited(JointBreaks.Limit(1149862000f)));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1100f)]
    [InlineData(-5f)]
    [InlineData(1100.5f)]
    [InlineData(3e9f)]
    public void A_number_that_cannot_be_such_bits_is_taken_as_it_came(float reported)
    {
        Assert.Equal(reported, JointBreaks.Limit(reported));
    }
}
