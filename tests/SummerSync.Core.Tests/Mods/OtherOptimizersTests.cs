using SummerSync.Core.Mods;

namespace SummerSync.Core.Tests.Mods;

public class OtherOptimizersTests
{
    private static ModEntry Mod(string id, string version = "1.0", string? name = null) => new(id, name ?? id, version);

    [Fact]
    public void MOP_Revival_and_the_original_MOP_are_found_by_their_exact_ID()
    {
        Assert.Equal("MOPR", OtherOptimizers.Find(new List<ModEntry> { Mod("Saker"), Mod("MOPR", "5.1.1") })!.Id);
        Assert.Equal("MOP", OtherOptimizers.Find(new List<ModEntry> { Mod("MOP", "3.10.4"), Mod("Saker") })!.Id);
        Assert.Null(OtherOptimizers.Find(new List<ModEntry> { Mod("Saker"), Mod("MOPPER"), Mod("mopr"), Mod("MOP2") }));
        Assert.Null(OtherOptimizers.Find(new List<ModEntry>()));
        Assert.Null(OtherOptimizers.Find(null));
        Assert.True(OtherOptimizers.Is("MOPR"));
        Assert.True(OtherOptimizers.Is("MOP"));
        Assert.False(OtherOptimizers.Is("SummerSync"));
    }

    [Fact]
    public void With_both_the_revival_is_the_one_named()
    {
        ModEntry found = OtherOptimizers.Find(new List<ModEntry> { Mod("MOP", "3.10.4"), Mod("MOPR", "5.1.1") })!;
        Assert.Equal("MOPR", found.Id);
        Assert.Equal("MOP - Revival", OtherOptimizers.Product(found));
        Assert.Equal("MOP", OtherOptimizers.Product(Mod("MOP")));
    }

    [Fact]
    public void The_notice_says_whose_game_has_it_in_English()
    {
        ModEntry mod = Mod("MOPR", "5.1.1", "MOP");
        string own = OtherOptimizers.SessionNotice(mod, OptimizerOwner.Local, null!, false);
        Assert.StartsWith("You have MOP - Revival switched on: it is not compatible with a SummerSync session.", own);
        Assert.Contains("switch off things another player needs and touch the save", own);
        Assert.EndsWith("Switch it off to play in a session.", own);

        Assert.StartsWith("The host has MOP - Revival switched on:", OtherOptimizers.SessionNotice(mod, OptimizerOwner.Host, "Ana", false));
        string guest = OtherOptimizers.SessionNotice(mod, OptimizerOwner.Guest, "Ana", false);
        Assert.StartsWith("Ana has MOP - Revival switched on:", guest);
        Assert.EndsWith("They should switch it off to play in a session.", guest);
    }

    [Fact]
    public void The_notice_says_whose_game_has_it_in_Spanish()
    {
        ModEntry mod = Mod("MOPR", "5.1.1");
        string own = OtherOptimizers.SessionNotice(mod, OptimizerOwner.Local, null!, true);
        Assert.StartsWith("Tenés MOP - Revival activo: no es compatible con una sesión de SummerSync.", own);
        Assert.Contains("Puede apagar cosas que otro jugador necesita y tocar el guardado.", own);
        Assert.EndsWith("Conviene desactivarlo para jugar en sesión.", own);

        Assert.StartsWith("El anfitrión tiene MOP - Revival activo:", OtherOptimizers.SessionNotice(mod, OptimizerOwner.Host, "Ana", true));
        string guest = OtherOptimizers.SessionNotice(mod, OptimizerOwner.Guest, "Ana", true);
        Assert.StartsWith("Ana tiene MOP - Revival activo:", guest);
        Assert.EndsWith("Conviene que lo desactive para jugar en sesión.", guest);
    }

    [Fact]
    public void The_original_MOP_is_named_as_such()
    {
        Assert.StartsWith("You have MOP switched on:", OtherOptimizers.SessionNotice(Mod("MOP", "3.10.4"), OptimizerOwner.Local, null!, false));
        Assert.Contains("MOP 3.10.4 [MOP]", OtherOptimizers.SessionLog(Mod("MOP", "3.10.4"), "the host"));
    }

    [Fact]
    public void The_log_names_the_game_the_version_and_the_ID()
    {
        string line = OtherOptimizers.SessionLog(Mod("MOPR", "5.1.1"), "player 2 'Ana'");
        Assert.StartsWith("Mods: player 2 'Ana' has MOP - Revival 5.1.1 [MOPR] loaded and switched on. It is not compatible with a session", line);
        Assert.Contains("MOP - Revival [MOPR]", OtherOptimizers.SessionLog(Mod("MOPR", string.Empty), "this game"));
    }

    [Fact]
    public void The_optimizer_s_refusal_says_why_in_both_languages_and_in_the_log()
    {
        ModEntry mod = Mod("MOPR", "5.1.1");
        Assert.Equal(
            "SummerSync's optimizer does not start with MOP - Revival switched on: two optimizers over the same objects undo each other. Switch one of them off.",
            OtherOptimizers.RefusalNotice(mod, false));
        Assert.Equal(
            "El optimizador de SummerSync no arranca con MOP - Revival activo: dos optimizadores sobre los mismos objetos se pisan. Desactivá uno de los dos.",
            OtherOptimizers.RefusalNotice(mod, true));
        Assert.StartsWith("Optimizer: asked for, but MOP - Revival 5.1.1 [MOPR] is loaded and switched on", OtherOptimizers.RefusalLog(mod));
    }
}
