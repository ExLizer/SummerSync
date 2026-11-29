using SummerSync.Core.World;

namespace SummerSync.Core.Tests.World;

public class WorldRescanTests
{
    private const string First = "100@1;-;";
    private const string Second = "120@2;-;";
    private const string Third = "130@3;-;";

    // A look at the files as the host's game side makes it: true if they were read and offered.
    private static bool Look(WorldRescan rescan, double now, bool inMenu, string stamp, bool torn = false)
    {
        if (!rescan.Due(now, inMenu, false) || !rescan.ShouldRead(now, stamp))
        {
            return false;
        }

        if (torn)
        {
            rescan.Torn();
            return false;
        }

        rescan.Offered(stamp);
        return true;
    }

    private static WorldRescan OfferedAt(double now, bool inMenu, string stamp)
    {
        var rescan = new WorldRescan();
        Assert.True(Look(rescan, now, inMenu, stamp));
        return rescan;
    }

    [Fact]
    public void The_world_is_read_at_once_the_first_time_in_the_menu_or_in_the_world()
    {
        Assert.True(Look(new WorldRescan(), 0, true, First));
        Assert.True(Look(new WorldRescan(), 0, false, First));
    }

    [Fact]
    public void In_the_menu_a_world_saved_again_is_offered_once_it_stays_the_same()
    {
        WorldRescan rescan = OfferedAt(0, true, First);

        Assert.False(Look(rescan, 2, true, First));
        Assert.False(Look(rescan, 4, true, Second));
        Assert.False(Look(rescan, 5, true, Second));
        Assert.True(Look(rescan, 6, true, Second));
        Assert.False(Look(rescan, 8, true, Second));
    }

    [Fact]
    public void In_the_menu_files_still_changing_are_not_read()
    {
        WorldRescan rescan = OfferedAt(0, true, First);

        Assert.False(Look(rescan, 2, true, Second));
        Assert.False(Look(rescan, 4, true, Third));
        Assert.True(Look(rescan, 6, true, Third));
    }

    [Fact]
    public void In_the_world_the_files_are_not_looked_at_without_a_save_of_the_mods()
    {
        WorldRescan rescan = OfferedAt(0, false, First);

        Assert.False(rescan.Due(2, false, false));
        Assert.False(rescan.Due(60, false, false));
        Assert.False(Look(rescan, 120, false, Second));
    }

    [Fact]
    public void A_world_offered_empty_is_looked_at_in_the_world_too()
    {
        WorldRescan rescan = OfferedAt(0, true, "-;-;");

        Assert.True(rescan.Due(2, false, true));
    }

    [Fact]
    public void The_mods_save_in_the_world_is_offered_at_once()
    {
        // The report R-FZYRPW: the host saved at a toilet in the session, and whoever went into its world after that still
        // got the save the session began with.
        WorldRescan rescan = OfferedAt(0, false, First);

        rescan.Saved(300);
        Assert.True(rescan.SavedHere);
        Assert.True(Look(rescan, 300, false, Second));
        Assert.False(rescan.SavedHere);
    }

    [Fact]
    public void After_the_mods_save_the_world_is_looked_at_for_a_while_and_then_not()
    {
        WorldRescan rescan = OfferedAt(0, false, First);
        rescan.Saved(300);
        Assert.True(Look(rescan, 300, false, Second));

        // Something writes the files a moment later: offered too, once it stays the same.
        Assert.False(Look(rescan, 302, false, Third));
        Assert.True(Look(rescan, 304, false, Third));

        // Out of that time, the world is not looked at again until the next save or the menu.
        Assert.False(rescan.Due(300 + WorldRescan.AfterSaveSeconds, false, false));
        Assert.False(Look(rescan, 400, false, First));
        Assert.False(Look(rescan, 402, true, First));
        Assert.True(Look(rescan, 404, true, First));
    }

    [Fact]
    public void A_save_written_while_it_was_read_is_read_again()
    {
        WorldRescan rescan = OfferedAt(0, false, First);
        rescan.Saved(300);

        Assert.False(Look(rescan, 300, false, Second, torn: true));
        Assert.True(rescan.SavedHere);
        Assert.False(rescan.Due(301, false, false));
        Assert.True(Look(rescan, 302, false, Third));
    }

    [Fact]
    public void A_first_read_written_while_it_was_read_is_tried_again()
    {
        var rescan = new WorldRescan();

        Assert.False(Look(rescan, 0, false, First, torn: true));
        Assert.False(rescan.HasOffered);
        Assert.True(Look(rescan, 2, false, Second));
        Assert.True(rescan.HasOffered);
    }

    [Fact]
    public void A_save_that_changed_nothing_is_not_waited_for()
    {
        WorldRescan rescan = OfferedAt(0, false, First);
        rescan.Saved(300);

        Assert.False(Look(rescan, 300, false, First));
        Assert.False(rescan.SavedHere);
    }

    [Fact]
    public void A_second_save_before_the_first_is_offered_is_the_one_offered()
    {
        WorldRescan rescan = OfferedAt(0, false, First);
        rescan.Saved(300);
        rescan.Saved(300.1);

        Assert.True(Look(rescan, 300.1, false, Third));
        Assert.False(Look(rescan, 302.1, false, Third));
    }

    [Fact]
    public void Another_world_in_use_is_read_and_offered_at_once()
    {
        WorldRescan rescan = OfferedAt(0, true, First);
        rescan.Saved(1);

        rescan.Forget();

        Assert.False(rescan.HasOffered);
        Assert.False(rescan.SavedHere);
        Assert.True(Look(rescan, 1, true, Second));
    }
}
