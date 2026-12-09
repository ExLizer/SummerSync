using SummerSync.Core.Net;
using SummerSync.Core.Objects;
using SummerSync.Core.Tests.Net;

namespace SummerSync.Core.Tests.Objects;

/// <summary>
/// A thing that turns up in a client's world long after an entry of the host began to wait for its counterpart there:
/// most likely another thing of the same name, whose own entry is on its way.
/// </summary>
public class ObjectLateMatchTests
{
    private static readonly BodyPose Kitchen = BodyPose.At(-12.7f, -0.5f, 5.9f);
    private static readonly BodyPose Yard = BodyPose.At(-9.4f, 0.4f, 8.2f);
    private static readonly BodyPose Crate = BodyPose.At(0, 0, 0);
    private const string Bottle = "empty bottle(Clone)";

    [Fact]
    public void A_bottle_thrown_on_a_client_pairs_with_its_own_entry_and_not_with_one_this_world_never_had()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 50 });

        // The host threw a bottle before the client loaded: only the host has it.
        var host = new FakeWorld(net.Host, ("beer case(itemx)", Crate), (Bottle, Kitchen));
        var client = new FakeWorld(net.AddClient("Shulius"), ("beer case(itemx)", Crate));
        net.Run(10);
        Assert.Equal(1, client.Replication.MissingHere);
        byte clientId = client.Node.Session.LocalPlayerId;

        // The client drinks and throws its bottle 4.6 m away; the host's game makes its copy when it hears of it.
        FakeWorld.Thing thrown = client.Add(Bottle, Yard);
        net.Run(0.05);
        FakeWorld.Thing copy = host.AddBorn(Bottle, Yard, clientId);
        net.Run(1);

        Assert.True(thrown.Shared.HasId);
        Assert.Equal(copy.Shared.Id, thrown.Shared.Id);
        Assert.NotEqual(host[1].Shared.Id, thrown.Shared.Id);
        Assert.True(thrown.Pose.DistanceTo(Yard) < 0.01);
        Assert.Equal(1, client.Replication.MissingHere);

        // And it stays that way, where it was thrown: the grace ending pairs nothing else.
        net.Run(4);
        Assert.Equal(copy.Shared.Id, thrown.Shared.Id);
        Assert.True(thrown.Pose.DistanceTo(Yard) < 0.01);
        Assert.DoesNotContain(client.Log, line => line.Contains("this world does not have it; handed back to the host"));
        Assert.Equal(0, host.Replication.Malformed + client.Replication.Malformed);
    }

    [Fact]
    public void A_thing_that_turns_up_late_and_far_still_takes_the_waiting_entry_once_its_own_has_had_time_to_come()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 50 });
        var host = new FakeWorld(net.Host, ("beer case(itemx)", Crate), ("spark plug(Clone)", Kitchen));
        var client = new FakeWorld(net.AddClient("Shulius"), ("beer case(itemx)", Crate));
        net.Run(10);

        // A part taken off the car here, far from where the host has its own loose.
        FakeWorld.Thing part = client.Add("spark plug(Clone)", Yard);
        net.Run(1);
        Assert.False(part.Shared.HasId);
        Assert.Equal(1, client.Replication.MissingHere);

        net.Run(3);
        Assert.Equal(host[1].Shared.Id, part.Shared.Id);
        Assert.Equal(BodyRole.Follow, part.Shared.Role);
        Assert.Equal(0, client.Replication.MissingHere);
        Assert.Equal(0, client.Replication.OnlyHere);
    }

    [Fact]
    public void A_thing_that_turns_up_late_close_to_the_waiting_entry_takes_it_at_once()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 50 });
        var host = new FakeWorld(net.Host, ("beer case(itemx)", Crate), ("spark plug(Clone)", Kitchen));
        var client = new FakeWorld(net.AddClient("Shulius"), ("beer case(itemx)", Crate));
        net.Run(10);

        FakeWorld.Thing part = client.Add("spark plug(Clone)", Kitchen.Moved(1, 0, 0));
        net.Run(0.1);
        Assert.Equal(host[1].Shared.Id, part.Shared.Id);
    }
}
