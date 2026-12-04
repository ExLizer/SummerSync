using SummerSync.Core.Reports;

namespace SummerSync.Core.Tests.Reports;

/// <summary>Which of the folders beside the game is its last crash.</summary>
public class CrashFoldersTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 5, 0, 0);

    [Fact]
    public void A_crash_folder_is_named_by_its_moment()
    {
        Assert.True(CrashFolders.TryParse("2026-11-12_231958", out DateTime when));
        Assert.Equal(new DateTime(2026, 11, 12, 23, 19, 58), when);
    }

    [Theory]
    [InlineData("Mods")]
    [InlineData("mysummercar_Data")]
    [InlineData("2026-11-12")]
    [InlineData("2026-11-12_2319588")]
    [InlineData("2026-13-40_231958")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_folders_are_not_crashes(string? name)
    {
        Assert.False(CrashFolders.TryParse(name!, out _));
    }

    [Fact]
    public void The_newest_crash_of_the_last_days_is_the_one()
    {
        string[] names = { "Mods", "2026-10-16_233218", "2026-11-30_184028", "2026-11-28_120000", "mysummercar_Data" };

        Assert.Equal("2026-11-30_184028", CrashFolders.Newest(names, Now, 14));
    }

    [Fact]
    public void An_old_crash_or_one_from_the_future_is_not_taken()
    {
        Assert.Null(CrashFolders.Newest(new[] { "2026-10-16_233218", "Mods" }, Now, 14));
        Assert.Null(CrashFolders.Newest(new[] { "2027-01-01_000000" }, Now, 14));
        Assert.Null(CrashFolders.Newest(new string[0], Now, 14));
        Assert.Null(CrashFolders.Newest(null!, Now, 14));
    }
}
