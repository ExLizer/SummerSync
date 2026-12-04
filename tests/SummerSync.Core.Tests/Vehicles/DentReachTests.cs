using SummerSync.Core.Vehicles;

namespace SummerSync.Core.Tests.Vehicles;

/// <summary>How far a dent goes on a mesh whose arrays are not all as long as it.</summary>
public class DentReachTests
{
    [Fact]
    public void A_mesh_as_the_game_makes_it_is_dented_whole()
    {
        Assert.Equal(1200, DentReach.Of(1200, 1200, 1200, 1200, 1200));
    }

    [Fact]
    public void A_mesh_without_colours_or_hardness_map_is_dented_whole()
    {
        // No colours: the game does not look at the base colours either.
        Assert.Equal(900, DentReach.Of(900, 900, 0, 0, -1));
        Assert.Equal(900, DentReach.Of(900, 900, 0, 5, -1));
    }

    [Theory]
    [InlineData(1200, 800, 1200, 1200, 1200, 800)]
    [InlineData(1200, 1200, 700, 1200, 1200, 700)]
    [InlineData(1200, 1200, 1200, 600, 1200, 600)]
    [InlineData(1200, 1200, 1200, 1200, 500, 500)]
    [InlineData(1200, 1200, 1200, 1200, 0, 0)]
    public void A_dent_stops_at_the_shortest_array(int vertices, int baseVertices, int colors, int baseColors, int hardness, int reach)
    {
        Assert.Equal(reach, DentReach.Of(vertices, baseVertices, colors, baseColors, hardness));
    }
}
