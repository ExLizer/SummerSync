using SummerSync.Core.Mods;
using SummerSync.Core.Net;
using SummerSync.Core.Reports;
using SummerSync.Core.Tests.Net;

namespace SummerSync.Core.Tests.Mods;

public class ModListTests
{
    private static ModEntry Mod(string id, string version = "1.0", string? name = null) => new(id, name ?? id, version);

    private sealed class Player
    {
        private readonly List<PeerMods> taken = new();

        public Player(SessionNet.Node node, params ModEntry[] mods)
        {
            Node = node;
            Mods = new ModListReplication(node.Session, node.Logger, mods);
            node.BeforeUpdate = time => Mods.Update(time);
        }

        public SessionNet.Node Node { get; }

        public ModListReplication Mods { get; }

        /// <summary>Every list that came since the last look, as "name: how it compares".</summary>
        public List<string> Came
        {
            get
            {
                taken.Clear();
                Mods.Take(taken);
                return taken.Select(p => p.Name + ": " + ModListText.Full(p.Comparison, "them")).ToList();
            }
        }
    }

    [Fact]
    public void The_comparison_says_what_only_one_has_and_what_differs_in_version()
    {
        ModEntry[] mine = { Mod("Saker", "1.1"), Mod("GromAZ250"), Mod("Common", "2.0"), Mod("zeta") };
        ModEntry[] theirs = { Mod("Common", "2.0"), Mod("SatsumaCoupe", "1.2"), Mod("Saker", "1.3"), Mod("DrivableOrca", "0.4"), Mod("zeta") };

        ModComparison comparison = ModComparison.Compare(mine, theirs);

        Assert.Equal(new[] { "DrivableOrca", "SatsumaCoupe" }, comparison.OnlyTheirs.Select(m => m.Id));
        Assert.Equal(new[] { "GromAZ250" }, comparison.OnlyMine.Select(m => m.Id));
        ModVersionDifference version = Assert.Single(comparison.Versions);
        Assert.Equal("1.1", version.Mine.Version);
        Assert.Equal("1.3", version.Theirs.Version);
        Assert.Equal(2, comparison.Same);
        Assert.Equal(4, comparison.Differences);
        Assert.False(comparison.IsSame);
    }

    [Fact]
    public void Two_lists_with_the_same_mods_in_any_order_are_the_same()
    {
        ModComparison comparison = ModComparison.Compare(new[] { Mod("b"), Mod("a") }, new[] { Mod("a"), Mod("b"), Mod("a", "9") });

        Assert.True(comparison.IsSame);
        Assert.Equal(2, comparison.Same);
        Assert.True(ModComparison.Compare(null, new ModEntry[0]).IsSame);
        Assert.Equal("the same 2 mod(s) as the host", ModListText.Full(comparison, "the host"));
    }

    [Fact]
    public void An_id_is_compared_as_written_and_a_name_does_not_count()
    {
        ModComparison comparison = ModComparison.Compare(new[] { Mod("Saker", "1.0", "Saker turbo") }, new[] { Mod("saker", "1.0"), Mod("Saker", "1.0", "Another name") });

        Assert.Equal(new[] { "saker" }, comparison.OnlyTheirs.Select(m => m.Id));
        Assert.Empty(comparison.OnlyMine);
        Assert.Empty(comparison.Versions);
    }

    [Fact]
    public void What_a_mod_calls_itself_is_cleaned_and_cut()
    {
        var mod = new ModEntry("  my\tmod\r\n", "<color=red><size=300>BIG</size></color>\u0007", new string('9', 100));

        Assert.Equal("my mod", mod.Id);
        Assert.Equal("(color=red)(size=300)BIG(/size)(/color)", mod.Name);
        Assert.Equal(ModList.MaxVersionBytes, mod.Version.Length);
        Assert.Equal(new string('ñ', 32), new ModEntry("x", new string('ñ', 40), "1").Name);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(new ModEntry("x", new string('€', 40), "1").Name) <= ModList.MaxNameBytes);
        Assert.Equal("id", new ModEntry("id", "", "").Shown);
    }

    [Fact]
    public void A_list_has_each_id_once_in_order_and_no_more_than_the_limit()
    {
        var many = new List<ModEntry> { Mod(""), Mod("b"), Mod("B"), Mod("a"), Mod("b", "2") };
        List<ModEntry> list = ModList.Normalize(many, out bool cut);
        Assert.Equal(new[] { "a", "B", "b" }, list.Select(m => m.Id));
        Assert.Equal("1.0", list[2].Version);
        Assert.False(cut);

        for (int i = 0; i < ModList.MaxMods + 5; i++)
        {
            many.Add(Mod("mod" + i.ToString("000")));
        }

        Assert.Equal(ModList.MaxMods, ModList.Normalize(many, out cut).Count);
        Assert.True(cut);
    }

    [Fact]
    public void A_player_reads_the_first_names_and_how_many_more()
    {
        ModEntry[] mine = { Mod("m1"), Mod("v", "1.0", "Versioned") };
        ModEntry[] theirs = { Mod("t1"), Mod("t2"), Mod("t3"), Mod("t4"), Mod("t5"), Mod("v", "1.2", "Versioned") };
        ModComparison comparison = ModComparison.Compare(mine, theirs);

        Assert.Equal(
            new[]
            {
                "Your mods differ from the host's.",
                "The host has and you don't: t1, t2, t3 and 2 more.",
                "You have and the host doesn't: m1.",
                "Different version: Versioned (yours 1.0, the host's 1.2).",
            },
            ModListText.Lines(comparison, "Julian", true, false, 3, true));
        Assert.Equal(
            new[]
            {
                "Los mods de Edu no son los mismos que los tuyos.",
                "Edu tiene y vos no: t1, t2 y 3 más.",
                "Vos tenés y Edu no: m1.",
                "Versión distinta: Versioned (la tuya 1.0, la de Edu 1.2).",
            },
            ModListText.Lines(comparison, "Edu", false, true, 2, true));
        Assert.Equal(
            "Edu's mods differ from yours. Edu has and you don't: t1, t2, t3 and 2 more. You have and Edu doesn't: m1. Different version: Versioned. "
            + "Because of that, parts, items or vehicles may be missing in one of the games. SummerSync is not tested with other mods.",
            ModListText.Summary(comparison, "Edu", false, false));
        Assert.StartsWith("Tus mods no son los mismos que los del anfitrión. El anfitrión tiene y vos no: t1, t2, t3 y 2 más.", ModListText.Summary(comparison, "x", true, true));
        Assert.Equal(
            "7 difference(s) with the host (0 mod(s) the same); the host has and this game has not (5): t1 1.0 [t1], t2 1.0 [t2], t3 1.0 [t3], t4 1.0 [t4], t5 1.0 [t5]; "
            + "this game has and the host has not (1): m1 1.0 [m1]; in another version (1): Versioned [v] 1.0 here and 1.2 there",
            ModListText.Full(comparison, "the host"));
    }

    [Fact]
    public void Nothing_is_said_of_two_lists_that_are_the_same()
    {
        ModComparison same = ModComparison.Compare(new[] { Mod("a") }, new[] { Mod("a") });

        Assert.Empty(ModListText.Lines(same, "Edu", false, false, 3, true));
        Assert.Equal(string.Empty, ModListText.Summary(same, "Edu", false, true));
    }

    [Fact]
    public void A_guest_tells_the_host_its_mods_and_gets_the_hosts()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 60, JitterMs = 20, LossPercent = 10 });
        var host = new Player(net.Host, Mod("SatsumaCoupe", "1.2"), Mod("Saker", "1.3"));
        var ana = new Player(net.AddClient("Ana"), Mod("Saker", "1.1"), Mod("GromAZ250"));
        var beto = new Player(net.AddClient("Beto"), Mod("Saker", "1.3"), Mod("SatsumaCoupe", "1.2"));
        net.Run(3);

        Assert.Equal(
            new[]
            {
                "Ana: 3 difference(s) with them (0 mod(s) the same); them has and this game has not (1): GromAZ250 1.0 [GromAZ250]; "
                + "this game has and them has not (1): SatsumaCoupe 1.2 [SatsumaCoupe]; in another version (1): Saker [Saker] 1.3 here and 1.1 there",
                "Beto: the same 2 mod(s) as them",
            },
            host.Came.OrderBy(line => line));
        Assert.Equal(
            new[]
            {
                "Host: 3 difference(s) with them (0 mod(s) the same); them has and this game has not (1): SatsumaCoupe 1.2 [SatsumaCoupe]; "
                + "this game has and them has not (1): GromAZ250 1.0 [GromAZ250]; in another version (1): Saker [Saker] 1.1 here and 1.3 there",
            },
            ana.Came);
        Assert.Equal(new[] { "Host: the same 2 mod(s) as them" }, beto.Came);

        // A guest knows the host's mods only, the host every guest's.
        Assert.Equal(new byte[] { 0 }, ana.Mods.Peers.Select(p => p.PlayerId));
        Assert.Equal(2, host.Mods.Peers.Count);
        Assert.Null(ana.Mods.Of(beto.Node.Session.LocalPlayerId));
        Assert.Equal(0, host.Mods.Malformed + ana.Mods.Malformed + beto.Mods.Malformed);
        Assert.Empty(host.Came);
    }

    [Fact]
    public void A_game_without_mods_says_so_and_a_long_list_goes_in_parts()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 40, JitterMs = 30, LossPercent = 15 });
        var many = new ModEntry[ModList.MaxMods + 20];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = new ModEntry("mod-" + i.ToString("000") + new string('x', 50), new string('ñ', 32), new string('7', 32));
        }

        var host = new Player(net.Host);
        var ana = new Player(net.AddClient("Ana"), many);
        net.Run(6);

        PeerMods fromAna = host.Mods.Of(ana.Node.Session.LocalPlayerId);
        Assert.NotNull(fromAna);
        Assert.Equal(ModList.MaxMods, fromAna.Mods.Count);
        Assert.True(fromAna.Cut);
        Assert.Equal(many[199].Id, fromAna.Mods[199].Id);
        Assert.Equal(many[0].Name, fromAna.Mods[0].Name);
        Assert.Equal(ModList.MaxMods, fromAna.Comparison.OnlyTheirs.Count);

        PeerMods fromHost = ana.Mods.Of(Protocol.HostPlayerId);
        Assert.NotNull(fromHost);
        Assert.Empty(fromHost.Mods);
        Assert.Equal(ModList.MaxMods, fromHost.Comparison.OnlyMine.Count);
    }

    [Fact]
    public void A_list_that_changes_is_told_and_compared_again()
    {
        var net = new SessionNet();
        var host = new Player(net.Host, Mod("a"));
        var ana = new Player(net.AddClient("Ana"), Mod("a"));
        net.Run(2);
        Assert.Equal(new[] { "Ana: the same 1 mod(s) as them" }, host.Came);
        Assert.Equal(new[] { "Host: the same 1 mod(s) as them" }, ana.Came);

        ana.Mods.SetLocal(new[] { Mod("a", "2.0"), Mod("extra") });
        Assert.Equal(new[] { "Host: 2 difference(s) with them (0 mod(s) the same); this game has and them has not (1): extra 1.0 [extra]; in another version (1): a [a] 2.0 here and 1.0 there" }, ana.Came);
        net.Run(1);

        Assert.Equal(new[] { "Ana: 2 difference(s) with them (0 mod(s) the same); them has and this game has not (1): extra 1.0 [extra]; in another version (1): a [a] 1.0 here and 2.0 there" }, host.Came);
    }

    [Fact]
    public void A_player_who_leaves_is_forgotten_and_the_next_one_is_told()
    {
        var net = new SessionNet();
        var host = new Player(net.Host, Mod("a"));
        var ana = new Player(net.AddClient("Ana"), Mod("b"));
        net.Run(2);
        Assert.Single(host.Mods.Peers);

        ana.Node.Session.Close();
        ana.Mods.Detach();
        net.Kill(ana.Node);
        net.Run(2);
        Assert.Empty(host.Mods.Peers);

        var beto = new Player(net.AddClient("Beto"), Mod("a"));
        net.Run(2);
        Assert.True(Assert.Single(host.Mods.Peers).Comparison.IsSame);
        Assert.True(beto.Mods.Of(Protocol.HostPlayerId).Comparison.IsSame);
    }

    [Fact]
    public void What_cannot_be_a_list_is_refused()
    {
        var net = new SessionNet();
        var host = new Player(net.Host, Mod("a"));
        var ana = new Player(net.AddClient("Ana"), Mod("a"));
        var beto = new Player(net.AddClient("Beto"), Mod("a"));
        net.Run(2);
        _ = host.Came;
        byte anaId = ana.Node.Session.LocalPlayerId;

        // An ID longer than the limit.
        var tooLong = new List<byte> { ModListWire.MessageList, 0, 1, 0, 1, 80 };
        tooLong.AddRange(Enumerable.Repeat((byte)'a', 80));
        tooLong.AddRange(new byte[] { 0, 0 });
        Send(ana, tooLong.ToArray());

        // A part out of turn, a part that says more mods than it has, and no parts at all.
        Send(ana, new byte[] { ModListWire.MessageList, 3, 5, 0, 0 });
        Send(ana, new byte[] { ModListWire.MessageList, 0, 1, 0, 9, 1, (byte)'x', 0, 0 });
        Send(ana, new byte[] { ModListWire.MessageList, 0, 0, 0, 0 });
        net.Run(1);

        Assert.Equal(4, host.Mods.Malformed);
        Assert.Empty(host.Came);
        Assert.True(host.Mods.Of(anaId).Comparison.IsSame);

        // More mods than a list carries, in parts that are each fine.
        for (int part = 0; part < 3; part++)
        {
            var bytes = new List<byte> { ModListWire.MessageList, (byte)part, 3, 0, 100 };
            for (int i = 0; i < 100; i++)
            {
                bytes.AddRange(new byte[] { 2, (byte)('a' + part), (byte)(i + 1), 0, 0 });
            }

            Send(ana, bytes.ToArray());
        }

        net.Run(1);
        Assert.Equal(5, host.Mods.Malformed);
        Assert.Empty(host.Came);

        // None of it reached the other guest, who knows the host's mods only.
        Assert.Equal(0, beto.Mods.Malformed);
        Assert.Single(beto.Mods.Peers);
    }

    [Fact]
    public void A_player_cannot_send_lists_without_end()
    {
        var net = new SessionNet();
        var host = new Player(net.Host, Mod("a"));
        var ana = new Player(net.AddClient("Ana"), Mod("a"));
        net.Run(2);
        _ = host.Came;

        for (int i = 0; i < ModListReplication.MaxListsPerPlayer + 10; i++)
        {
            Send(ana, new byte[] { ModListWire.MessageList, 0, 1, 0, 1, 1, (byte)('b' + i), 0, 0 });
        }

        net.Run(2);

        // The one it sent by itself counts.
        Assert.Equal(ModListReplication.MaxListsPerPlayer - 1, host.Came.Count);
        Assert.Equal(11, host.Mods.Malformed);
    }

    [Fact]
    public void The_message_follows_the_reports()
    {
        Assert.Equal(ReportWire.MessageNotice + 1, ModListWire.MessageList);
        Assert.Equal(119, ModListWire.MessageList);
    }

    private static void Send(Player from, byte[] message)
    {
        from.Node.Session.Send(Protocol.HostPlayerId, message, 0, message.Length, true);
    }
}
