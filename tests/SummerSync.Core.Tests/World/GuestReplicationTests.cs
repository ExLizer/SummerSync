using SummerSync.Core.Tests.Net;
using SummerSync.Core.World;

namespace SummerSync.Core.Tests.World;

/// <summary>The guests' own state, kept by the host with its save (Fase 8).</summary>
public class GuestReplicationTests
{
    private static GuestRecord Record(string key, float hunger, float x)
    {
        var record = new GuestRecord { Key = key, Name = "Julian", HasPlace = true, X = x, Y = 0.5f, Z = -3.25f, Yaw = 90f };
        record.Values["PlayerHunger"] = hunger;
        record.Values["PlayerThirst"] = 12.5f;
        record.Values["PlayerKeyHome"] = 1f;
        return record;
    }

    private sealed class Machine
    {
        public Machine(SessionNet.Node node)
        {
            Node = node;
            Guests = new GuestReplication(node.Session, node.Logger);
            Guests.RestoreWanted += record =>
            {
                Restores++;
                Restored = record;
            };
            Action<double>? earlier = node.BeforeUpdate;
            node.BeforeUpdate = time =>
            {
                earlier?.Invoke(time);
                Guests.Update(time);
            };
        }

        public SessionNet.Node Node { get; }

        public GuestReplication Guests { get; }

        public int Restores { get; private set; }

        public GuestRecord? Restored { get; private set; }
    }

    [Fact]
    public void The_book_reads_what_it_writes()
    {
        var first = Record("76561198000000001", 33.25f, 12f);
        var second = new GuestRecord { Key = "D0C", Name = "a|friend;with=odd" };
        second.Values["PlayerUrine"] = 0.5f;

        List<GuestRecord> read = GuestBook.Read(GuestBook.Write(new[] { first, second }));

        Assert.Equal(2, read.Count);
        Assert.Equal("76561198000000001", read[0].Key);
        Assert.True(read[0].HasPlace);
        Assert.Equal(12f, read[0].X);
        Assert.Equal(-3.25f, read[0].Z);
        Assert.Equal(33.25f, read[0].Values["PlayerHunger"]);
        Assert.Equal(3, read[0].Values.Count);
        Assert.False(read[1].HasPlace);
        Assert.Equal("a friend with odd", read[1].Name);
        Assert.Equal(0.5f, read[1].Values["PlayerUrine"]);
    }

    [Fact]
    public void A_line_that_does_not_read_is_left_out()
    {
        List<GuestRecord> read = GuestBook.Read("# comment\nnot a record\n|nokey|||||\nk|n|1|2|3|4|PlayerHunger=x;PlayerThirst=2\n");

        GuestRecord only = Assert.Single(read);
        Assert.Equal("k", only.Key);
        Assert.False(only.Values.ContainsKey("PlayerHunger"));
        Assert.Equal(2f, only.Values["PlayerThirst"]);
    }

    [Fact]
    public void A_guest_coming_into_the_hosts_world_takes_up_what_the_save_has_of_it()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        host.Guests.LoadSaved(new[] { Record("guest", 40f, 7f) });
        var client = new Machine(net.AddClient("Julian"));
        net.Run(1);

        // Its world was loaded from the save: it comes with the save's player's needs.
        client.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);

        Assert.Equal(1, client.Restores);
        Assert.Equal(40f, client.Restored!.Values["PlayerHunger"]);
        Assert.Equal(7f, client.Restored.X);

        // That first word is not taken as the guest's: the save keeps what it had until the guest says more.
        Assert.Equal(40f, host.Guests.Snapshot().Single().Values["PlayerHunger"]);
    }

    [Fact]
    public void What_a_guest_says_is_saved_with_the_hosts_game()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        host.Guests.LoadSaved(Array.Empty<GuestRecord>());
        var client = new Machine(net.AddClient("Julian"));
        net.Run(1);
        client.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);
        Assert.Null(client.Restored);
        Assert.Equal(1, client.Restores);

        client.Guests.Report(Record("guest", 55f, 21f), false);
        net.Run(1);
        client.Guests.Report(Record("guest", 56f, 22f), false);
        net.Run(1);

        GuestRecord saved = host.Guests.Snapshot().Single();
        Assert.Equal(56f, saved.Values["PlayerHunger"]);
        Assert.Equal(22f, saved.X);

        // It loads the host's world again in the same session (from the save, as the host's player): it asks again and
        // takes up its last word, not the save's player's.
        client.Guests.Report(Record("guest", 1f, 1f), true);
        net.Run(1);
        Assert.Equal(2, client.Restores);
        Assert.Equal(56f, client.Restored!.Values["PlayerHunger"]);
        Assert.Equal(56f, host.Guests.Snapshot().Single().Values["PlayerHunger"]);
    }

    [Fact]
    public void A_guest_who_comes_in_before_the_host_has_read_its_book_waits_for_it()
    {
        // The guests went into the world from the lobby while the host was still in the menu (a report of 2026-11-28).
        var net = new SessionNet();
        var host = new Machine(net.Host);
        var client = new Machine(net.AddClient("Julian"));
        net.Run(1);
        client.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);

        Assert.Equal(0, client.Restores);
        Assert.False(host.Guests.HasBook);
        Assert.Equal(1, host.Guests.Waiting);

        host.Guests.LoadSaved(new[] { Record("guest", 40f, 7f) });
        net.Run(1);

        Assert.Equal(1, client.Restores);
        Assert.Equal(40f, client.Restored!.Values["PlayerHunger"]);
        Assert.Equal(0, host.Guests.Waiting);
    }

    [Fact]
    public void A_book_with_nothing_of_the_guest_answers_the_waiting_guest_with_nothing()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        var client = new Machine(net.AddClient("Julian"));
        net.Run(1);
        client.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);

        host.Guests.LoadSaved(new[] { Record("someone else", 40f, 7f) });
        net.Run(1);

        Assert.Equal(1, client.Restores);
        Assert.Null(client.Restored);
    }

    [Fact]
    public void A_guest_who_leaves_while_waiting_is_not_answered_later()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        SessionNet.Node node = net.AddClient("Julian");
        var client = new Machine(node);
        net.Run(1);
        client.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);
        node.Session.Close();
        net.Run(1);

        Assert.Equal(0, host.Guests.Waiting);
        host.Guests.LoadSaved(new[] { Record("guest", 40f, 7f) });
        net.Run(1);
        Assert.Equal(0, client.Restores);
    }

    [Fact]
    public void A_whole_record_of_a_guest_travels_in_one_message()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        host.Guests.LoadSaved(Array.Empty<GuestRecord>());
        var client = new Machine(net.AddClient("Julian"));
        net.Run(1);

        // Everything a guest says: its own values, what it is wanted for (WantedSync) and a death.
        var record = new GuestRecord { Key = "76561198000000001", Name = new string('n', 64), HasPlace = true, X = 1f, Y = 2f, Z = 3f };
        foreach (KeyValuePair<string, float> value in GuestNeeds.NewPlayer())
        {
            record.Values[value.Key] = value.Value + 1.5f;
        }

        foreach (string wanted in new[] { "ManSlaughter", "PoliceEvasion", "TrafficFatality", "AttemptedManslaughter", "DaysInJail", "PlayerFines", "PlayerFinesDay", "PlayerWanted" })
        {
            record.Values["Wanted." + wanted] = 1f;
        }

        record.Values["Died"] = 1f;
        client.Guests.Report(Record("guest", 3f, -8f), true);
        client.Guests.Report(record, false);
        net.Run(1);

        GuestRecord saved = host.Guests.Snapshot().Single();
        Assert.Equal(record.Values.Count, saved.Values.Count);
        Assert.Equal(1f, saved.Values["Died"]);
        Assert.Equal(80.5f, saved.Values[GuestNeeds.Weight]);
    }

    [Fact]
    public void A_new_player_starts_as_a_new_game_does()
    {
        Dictionary<string, float> values = GuestNeeds.NewPlayer();

        Assert.Equal(0f, values["PlayerHunger"]);
        Assert.Equal(0f, values["PlayerThirst"]);
        Assert.Equal(0f, values["PlayerStress"]);
        Assert.Equal(0f, values[GuestNeeds.DrunkAdjusted]);
        Assert.Equal(0f, values[GuestNeeds.HangoverLeft]);
        Assert.Equal(79f, values[GuestNeeds.Weight]);
        Assert.False(values.ContainsKey(GuestNeeds.DerivedDrunk));
        foreach (string global in GuestNeeds.Globals)
        {
            Assert.True(values.ContainsKey(global), global);
        }
    }

    [Fact]
    public void A_guest_takes_up_its_own_values_and_a_new_players_for_what_its_record_lacks()
    {
        var record = new Dictionary<string, float>
        {
            ["PlayerThirst"] = 11.5f,
            [GuestNeeds.DrunkAdjusted] = 0.25f,
            ["PlayerKeyHome"] = 1f,
        };

        Dictionary<string, float> values = GuestNeeds.TakenUp(record);

        Assert.Equal(11.5f, values["PlayerThirst"]);
        Assert.Equal(0.25f, values[GuestNeeds.DrunkAdjusted]);
        Assert.Equal(0f, values["PlayerStress"]);
        Assert.Equal(79f, values[GuestNeeds.Weight]);
        Assert.False(values.ContainsKey("PlayerKeyHome"));
    }

    [Fact]
    public void An_older_book_has_how_drunk_the_guest_was_as_the_game_showed_it()
    {
        // Books written before PlayerDrunkAdjusted was kept have the global the game works out from it.
        var record = new Dictionary<string, float> { [GuestNeeds.DerivedDrunk] = 3f, [GuestNeeds.Weight] = 83f };

        Dictionary<string, float> values = GuestNeeds.TakenUp(record);

        Assert.Equal(3f, values[GuestNeeds.DrunkAdjusted], 4);
        Assert.Equal(3f, GuestNeeds.DrunkShown(values), 4);
        Assert.False(values.ContainsKey(GuestNeeds.DerivedDrunk));
    }

    [Fact]
    public void How_drunk_the_game_shows_a_player_depends_on_its_weight()
    {
        // Measured in the game: PlayerDrunkAdjusted 2.995 with weight 79 showed PlayerDrunk 3.146.
        var values = new Dictionary<string, float> { [GuestNeeds.DrunkAdjusted] = 2.995f, [GuestNeeds.Weight] = 79f };

        Assert.Equal(3.146f, GuestNeeds.DrunkShown(values), 2);
        Assert.Equal(0f, GuestNeeds.DrunkShown(GuestNeeds.TakenUp(null)));
    }

    [Fact]
    public void A_guest_who_leaves_and_comes_back_takes_up_its_last_word()
    {
        var net = new SessionNet();
        var host = new Machine(net.Host);
        host.Guests.LoadSaved(Array.Empty<GuestRecord>());
        SessionNet.Node node = net.AddClient("Julian");
        var client = new Machine(node);
        net.Run(1);
        client.Guests.Report(Record("guest", 3f, -8f), true);
        client.Guests.Report(Record("guest", 70f, 30f), false);
        net.Run(1);
        node.Session.Close();
        net.Run(1);

        SessionNet.Node again = net.AddClient("Julian");
        var back = new Machine(again);
        net.Run(1);
        back.Guests.Report(Record("guest", 3f, -8f), true);
        net.Run(1);

        Assert.Equal(70f, back.Restored!.Values["PlayerHunger"]);
    }
}
