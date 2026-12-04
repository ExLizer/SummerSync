using SummerSync.Core.Mods;
using SummerSync.Core.Optimize;

namespace SummerSync.Core.Tests.Optimize;

public class NeedRuleTests
{
    private static readonly NeedReach Reach = new(on: 70f, off: 80f);

    private static PlayerPlaces Alone(float x)
    {
        var players = new PlayerPlaces();
        players.SetLocal(x, 0f, 0f);
        return players;
    }

    [Fact]
    public void A_thing_goes_off_beyond_the_far_distance_and_comes_back_within_the_near_one()
    {
        Assert.True(NeedRule.Needed(true, 79f, 0f, 0f, Alone(0f), Reach, false));
        Assert.False(NeedRule.Needed(true, 81f, 0f, 0f, Alone(0f), Reach, false));
        Assert.False(NeedRule.Needed(false, 71f, 0f, 0f, Alone(0f), Reach, false));
        Assert.True(NeedRule.Needed(false, 69f, 0f, 0f, Alone(0f), Reach, false));
    }

    [Fact]
    public void A_player_walking_about_the_edge_does_not_make_it_flicker()
    {
        bool needed = true;
        int changes = 0;
        // Back and forth between 72 and 78 m, inside the band: it stays as it was.
        for (int step = 0; step < 40; step++)
        {
            bool now = NeedRule.Needed(needed, 0f, 0f, 0f, Alone(step % 2 == 0 ? 72f : 78f), Reach, false);
            changes += now == needed ? 0 : 1;
            needed = now;
        }

        Assert.Equal(0, changes);

        // Out past the far distance once, and back into the band: one change, and it stays off.
        needed = NeedRule.Needed(needed, 0f, 0f, 0f, Alone(85f), Reach, false);
        Assert.False(needed);
        for (int step = 0; step < 40; step++)
        {
            needed = NeedRule.Needed(needed, 0f, 0f, 0f, Alone(step % 2 == 0 ? 72f : 78f), Reach, false);
            Assert.False(needed);
        }
    }

    [Fact]
    public void Height_counts_as_any_other_direction()
    {
        var players = new PlayerPlaces();
        players.SetLocal(0f, 100f, 0f);
        Assert.False(NeedRule.Needed(true, 0f, 0f, 0f, players, Reach, false));
    }

    [Fact]
    public void Another_player_keeps_on_only_what_this_game_runs_for_them()
    {
        PlayerPlaces players = Alone(0f);
        players.AddOther(1000f, 0f, 0f);

        // The host's traffic by a guest far from the host: needed.
        Assert.True(NeedRule.Needed(true, 1010f, 0f, 0f, players, Reach, true));
        Assert.True(NeedRule.Needed(false, 1010f, 0f, 0f, players, Reach, true));

        // A copy of something another game runs: for this game's player alone.
        Assert.False(NeedRule.Needed(true, 1010f, 0f, 0f, players, Reach, false));
    }

    [Fact]
    public void The_nearest_of_several_players_decides()
    {
        PlayerPlaces players = Alone(0f);
        players.AddOther(500f, 0f, 0f);
        players.AddOther(900f, 0f, 0f);
        Assert.Equal(2, players.Others);
        Assert.True(NeedRule.Needed(true, 560f, 0f, 0f, players, Reach, true));
        Assert.False(NeedRule.Needed(true, 700f, 0f, 0f, players, Reach, true));
        Assert.True(NeedRule.Needed(true, 60f, 0f, 0f, players, Reach, true));
    }

    [Fact]
    public void A_player_who_left_the_world_stops_counting_when_the_places_are_filled_again()
    {
        PlayerPlaces players = Alone(0f);
        players.AddOther(1000f, 0f, 0f);
        Assert.True(NeedRule.Needed(true, 1000f, 0f, 0f, players, Reach, true));

        // The next look: the other one is in the menu, so only the local player is put in.
        players.Clear();
        players.SetLocal(0f, 0f, 0f);
        Assert.Equal(0, players.Others);
        Assert.False(NeedRule.Needed(true, 1000f, 0f, 0f, players, Reach, true));
    }

    [Fact]
    public void Without_a_local_player_in_the_world_everything_is_needed()
    {
        var players = new PlayerPlaces();
        Assert.True(NeedRule.Needed(false, 5000f, 0f, 0f, players, Reach, false));
        Assert.True(NeedRule.Needed(false, 5000f, 0f, 0f, null, Reach, true));

        // Another player's place does not stand in for the local one.
        players.AddOther(0f, 0f, 0f);
        Assert.True(NeedRule.Needed(false, 5000f, 0f, 0f, players, Reach, true));
    }

    [Fact]
    public void Another_player_in_the_world_who_cannot_be_placed_keeps_on_what_is_run_for_them()
    {
        PlayerPlaces players = Alone(0f);
        players.AddUnknownOther();
        Assert.True(NeedRule.Needed(false, 5000f, 0f, 0f, players, Reach, true));
        Assert.False(NeedRule.Needed(true, 5000f, 0f, 0f, players, Reach, false));
    }

    [Fact]
    public void A_reach_needs_the_near_distance_to_be_the_nearer()
    {
        Assert.Throws<ArgumentException>(() => new NeedReach(80f, 70f));
        Assert.Throws<ArgumentException>(() => new NeedReach(-1f, 70f));
        Assert.Throws<ArgumentException>(() => new NeedReach(float.NaN, 70f));

        NeedReach around = NeedReach.Around(75f);
        Assert.Equal(75f, around.Off);
        Assert.Equal(67.5f, around.On);
        Assert.Equal(3f, NeedReach.Around(5f).On);
        Assert.Equal(0f, NeedReach.Around(1f).On);
    }

    [Fact]
    public void The_optimizer_is_off_unless_asked_for_and_blocked_by_another_optimizer()
    {
        var plain = new List<ModEntry> { new("Saker", "Saker", "1.0") };
        var withRevival = new List<ModEntry> { new("Saker", "Saker", "1.0"), new("MOPR", "MOP - Revival", "5.1.1") };

        Assert.Equal(OptimizerState.Off, OptimizerSwitch.Decide(false, plain, out ModEntry? other));
        Assert.Null(other);
        Assert.Equal(OptimizerState.Off, OptimizerSwitch.Decide(false, withRevival, out other));
        Assert.Null(other);
        Assert.Equal(OptimizerState.On, OptimizerSwitch.Decide(true, plain, out other));
        Assert.Null(other);
        Assert.Equal(OptimizerState.On, OptimizerSwitch.Decide(true, null, out other));
        Assert.Equal(OptimizerState.Blocked, OptimizerSwitch.Decide(true, withRevival, out other));
        Assert.Equal("MOPR", other!.Id);
    }
}
