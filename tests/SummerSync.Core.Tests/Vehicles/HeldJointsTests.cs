using SummerSync.Core.Vehicles;

namespace SummerSync.Core.Tests.Vehicles;

public class HeldJointsTests
{
    private const float Held = HeldJoints.Held;

    [Fact]
    public void A_joint_read_the_first_time_keeps_what_the_game_made_it_with()
    {
        var holds = new HeldJoints();
        int at = holds.Read(7, 1100f, 1100f);

        Assert.Equal(0, at);
        Assert.Equal(1, holds.Count);
        Assert.Equal(1100f, holds.Force(at));
        Assert.Equal(1100f, holds.Torque(at));
    }

    [Fact]
    public void What_the_game_sets_while_the_joint_is_held_is_what_it_gives_back()
    {
        // A door put in while another machine runs the car (1,100 N), held, and then bolted: its "BoltCheck" writes the
        // tightness × 1000 in every frame, and the mod writes the hold back after it (2026-11-28, the guest's door).
        var holds = new HeldJoints();
        int at = holds.Read(7, 1100f, 1100f);
        for (int tightness = 1; tightness <= 32; tightness++)
        {
            Assert.Equal(at, holds.Read(7, tightness * 1000f, tightness * 1000f));
            Assert.Equal(at, holds.Read(7, Held, Held));
        }

        Assert.Equal(32000f, holds.Force(at));
        Assert.Equal(32000f, holds.Torque(at));
    }

    [Fact]
    public void The_hold_itself_is_never_taken_for_the_game_s()
    {
        var holds = new HeldJoints();
        int at = holds.Read(3, 12000f, 12000f);
        holds.Read(3, Held, Held);
        holds.Read(3, Held, Held);

        Assert.Equal(12000f, holds.Force(at));
        Assert.Equal(12000f, holds.Torque(at));
        Assert.False(HeldJoints.IsGames(Held));
        Assert.True(HeldJoints.IsGames(float.PositiveInfinity));
        Assert.True(HeldJoints.IsGames(0f));
    }

    [Fact]
    public void The_game_may_set_one_of_the_two()
    {
        // The latch of a door held open: the game sets only its break torque (the van's "Set lock 2", 100), its force is
        // the joint's default; later only the force changes.
        var holds = new HeldJoints();
        int at = holds.Read(5, float.PositiveInfinity, 140f);
        holds.Read(5, Held, 100f);
        Assert.Equal(float.PositiveInfinity, holds.Force(at));
        Assert.Equal(100f, holds.Torque(at));

        holds.Read(5, 500f, Held);
        Assert.Equal(500f, holds.Force(at));
        Assert.Equal(100f, holds.Torque(at));
    }

    [Fact]
    public void Joints_are_told_apart_by_their_number_and_forgotten_together()
    {
        var holds = new HeldJoints();
        int hinge = holds.Read(10, 1100f, 1100f);
        int latch = holds.Read(11, 12000f, 12000f);
        holds.Read(10, 28000f, 28000f);

        Assert.Equal(28000f, holds.Force(hinge));
        Assert.Equal(12000f, holds.Force(latch));
        Assert.Equal(latch, holds.IndexOf(11));
        Assert.Equal(-1, holds.IndexOf(12));

        holds.Clear();
        Assert.Equal(0, holds.Count);
        Assert.Equal(-1, holds.IndexOf(10));
    }

    [Fact]
    public void A_shoved_part_s_latch_gives_and_its_hinge_holds()
    {
        Assert.True(HeldJoints.GivesWhenShoved(holdsThePart: false));
        Assert.False(HeldJoints.GivesWhenShoved(holdsThePart: true));
    }
}
