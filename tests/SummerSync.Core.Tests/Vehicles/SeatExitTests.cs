using SummerSync.Core.Vehicles;
using Xunit;

namespace SummerSync.Core.Tests.Vehicles;

public class SeatExitTests
{
    [Fact]
    public void A_passenger_gets_up_from_a_vehicle_that_stands()
    {
        Assert.Equal(SeatRefusal.None, SeatExit.Refused(false, 0f, 0f, 0f, 0.15f));
        Assert.Equal(SeatRefusal.None, SeatExit.Refused(false, 0.15f, -0.15f, 0.1f, 0.15f));
    }

    [Fact]
    public void Not_with_the_belt_on_and_not_while_it_moves_along_any_axis()
    {
        Assert.Equal(SeatRefusal.Belt, SeatExit.Refused(true, 0f, 0f, 0f, 0.15f));
        Assert.Equal(SeatRefusal.Speed, SeatExit.Refused(false, 0.2f, 0f, 0f, 0.15f));
        Assert.Equal(SeatRefusal.Speed, SeatExit.Refused(false, 0f, -0.2f, 0f, 0.15f));
        Assert.Equal(SeatRefusal.Speed, SeatExit.Refused(false, 0f, 0f, 3f, 0.15f));
    }

    [Fact]
    public void Each_vehicle_holds_its_passengers_to_its_own_limit()
    {
        // The boat's machine lets its driver out below 0.3 m/s: at 0.22, the cars' 0.15 keeps a passenger and its own does not.
        Assert.Equal(SeatRefusal.Speed, SeatExit.Refused(false, 0.22f, 0f, -0.11f, SeatExit.Limit(0f)));
        Assert.Equal(SeatRefusal.None, SeatExit.Refused(false, 0.22f, 0f, -0.11f, SeatExit.Limit(0.3f)));

        Assert.Equal(0.3f, SeatExit.Limit(0.3f));
        Assert.Equal(SeatExit.DefaultSpeed, SeatExit.Limit(0f));
        Assert.Equal(SeatExit.DefaultSpeed, SeatExit.Limit(-1f));
        Assert.Equal(SeatExit.DefaultSpeed, SeatExit.Limit(float.NaN));
        Assert.Equal(SeatExit.DefaultSpeed, SeatExit.Limit(float.PositiveInfinity));
    }
}
