using SummerSync.Core.Mods;

namespace SummerSync.Core.Tests.Mods;

public class OtherMultiplayerTests
{
    // As a player's game declared them (R-JM8N39): CheatBox and Our Summer Car next to this mod.
    private static readonly List<ModEntry> Declared = new()
    {
        new ModEntry("CheatBox", "CheatBox", "1.3.0"),
        new ModEntry("OSC", "Our Summer Car", "0.2"),
    };

    [Fact]
    public void Our_summer_car_and_mscmp_are_found_and_an_optimizer_is_not_one_of_them()
    {
        Assert.Equal("OSC", OtherMultiplayer.Find(Declared)!.Id);
        Assert.True(OtherMultiplayer.Is(new ModEntry("mscmp", "Multiplayer", "0.4")));
        Assert.True(OtherMultiplayer.Is(new ModEntry("Coop", "MSCMP fork", "1.0")));
        Assert.False(OtherMultiplayer.Is(new ModEntry("MOPR", "MOP - Revival", "1.0")));
        Assert.Null(OtherMultiplayer.Find(new List<ModEntry> { new("CheatBox", "CheatBox", "1.3.0") }));
        Assert.Null(OtherMultiplayer.Find(null!));

        // The optimizer's own refusal goes by the optimizers only: another multiplayer mod does not stop it.
        Assert.Null(OtherOptimizers.Find(Declared));
    }

    [Fact]
    public void The_notice_says_whose_game_what_it_does_and_what_to_do_in_both_languages()
    {
        ModEntry osc = Declared[1];
        Assert.Equal(
            "You have Our Summer Car switched on: it is another multiplayer mod. With SummerSync both change the same machines of the game and send the world each their own way, which gives errors and things that do not match. Switch it off to play with SummerSync.",
            OtherMultiplayer.SessionNotice(osc, OptimizerOwner.Local, null!, false));
        Assert.StartsWith("The host has Our Summer Car switched on", OtherMultiplayer.SessionNotice(osc, OptimizerOwner.Host, null!, false));
        Assert.StartsWith("Shulius tiene Our Summer Car activo: es otro mod multijugador.", OtherMultiplayer.SessionNotice(osc, OptimizerOwner.Guest, "Shulius", true));
        Assert.EndsWith("Conviene que lo desactive para jugar con SummerSync.", OtherMultiplayer.SessionNotice(osc, OptimizerOwner.Guest, "Shulius", true));

        string log = OtherMultiplayer.SessionLog(osc, "this game");
        Assert.StartsWith("Mods: this game has Our Summer Car 0.2 [OSC] loaded and switched on: another multiplayer mod, built on MSCMP.", log);
    }
}
