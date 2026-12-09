using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Net.Wire;
using SummerSync.Core.Objects;
using SummerSync.Core.Players;
using SummerSync.Core.Tests.Net;
using SummerSync.Core.Vehicles;
using SummerSync.Core.World;

namespace SummerSync.Core.Tests.Objects;

/// <summary>
/// A thing that fell out of the world keeps falling for ever in its game, and is saved where it is: after an hour it is
/// a hundred thousand kilometres down at 35000 m/s (a host's beer case in a report of 2026-12-08). No reader takes a place
/// that far, and one such entry used to cost the whole message it went in: the host's states, every flush, so that nothing
/// the host moved moved for its guest.
/// </summary>
public class OutOfWorldTests
{
    private static readonly BodyPose Bottle = new(1, 0.9f, 1, 0, 0.7071068f, 0, 0.7071068f);

    // Where the report's beer case was: its place in the save, and in the host's game an hour later.
    private static readonly BodyPose Saved = BodyPose.At(-614.2f, -37453500f, -2049.5f);
    private static readonly BodyPose AnHourOn = BodyPose.At(-614.2f, -100181200f, -2049.5f);

    private static (string, BodyPose)[] Yard() =>
        new[] { ("beer case(itemx)", BodyPose.At(0, 0, 0)), ("beer case(itemx)", BodyPose.At(5, 0, 0)), ("booze(itemx)", Bottle) };

    // A pose as an older build wrote it: its height as it was.
    private static void WriteUnclamped(PacketWriter writer, float x, float y, float z)
    {
        writer.WriteSingle(x);
        writer.WriteSingle(y);
        writer.WriteSingle(z);
        writer.WriteUInt16(0);
        writer.WriteUInt16(0);
        writer.WriteUInt16(0);
        writer.WriteUInt16(32767);
        writer.WriteUInt16(0);
    }

    private static Func<double, BodyPose> Falling(BodyPose from, double since)
    {
        return time =>
        {
            double t = Math.Max(0.0, time - since);
            return BodyPose.At(from.X, (float)(from.Y - (0.5 * 9.81 * t * t)), from.Z);
        };
    }

    [Fact]
    public void A_pose_beyond_the_limit_is_written_within_it_and_one_that_comes_beyond_is_passed_over_to_its_end()
    {
        var writer = new PacketWriter(64);
        new BodyPose(4738927f, -1002999000f, float.NaN, 0, 0, 0, 1).Write(writer);
        Assert.Equal(BodyPose.Size, writer.Length);
        BodyPose read = BodyPose.Read(new PacketReader(writer.Buffer, 0, writer.Length));
        Assert.Equal(BodyPose.MaxCoordinate, read.X);
        Assert.Equal(-BodyPose.MaxCoordinate, read.Y);
        Assert.Equal(0f, read.Z);
        Assert.True(read.InRange);

        writer.Reset();
        WriteUnclamped(writer, AnHourOn.X, AnHourOn.Y, AnHourOn.Z);
        writer.WriteByte(0xAB);
        Assert.Throws<PacketFormatException>(() => BodyPose.Read(new PacketReader(writer.Buffer, 0, writer.Length)));
        var reader = new PacketReader(writer.Buffer, 0, writer.Length);
        Assert.False(BodyPose.TryRead(reader, out BodyPose far));
        Assert.Equal(AnHourOn.Y, far.Y);
        Assert.Equal(1, reader.Remaining);
        Assert.Equal(0xAB, reader.ReadByte());
    }

    [Fact]
    public void Out_of_the_world_is_below_a_hundred_metres_or_out_of_range_and_on_a_vehicle_only_out_of_range()
    {
        Assert.False(ObjectReplication.OutOfWorld(BodyPose.At(-1500, -12, 1300)));
        Assert.True(ObjectReplication.OutOfWorld(BodyPose.At(0, -100.5f, 0)));
        Assert.True(ObjectReplication.OutOfWorld(BodyPose.At(float.NaN, 0, 0)));
        Assert.True(ObjectReplication.OutOfWorld(BodyPose.At(200000, 0, 0)));

        BodyPose onBoard = BodyPose.At(0, -150, 0);
        onBoard.Parent = 3;
        Assert.False(ObjectReplication.OutOfWorld(onBoard));
    }

    [Fact]
    public void The_hosts_thing_fallen_out_of_the_world_takes_nothing_with_it_and_the_client_keeps_its_own_copy()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, Yard());
        FakeWorld.Thing fallen = host.AddKeyed("beer case(itemx)", AnHourOn, "beercase3");
        fallen.Path = Falling(AnHourOn, 0);
        fallen.Awake = true;

        var client = new FakeWorld(net.AddClient("Julian"), Yard());
        FakeWorld.Thing copy = client.AddKeyed("beer case(itemx)", Saved, "beercase3");
        net.Run(2);

        // Every part of the list got there: the fallen one is paired by its key, shown far down, and kept.
        Assert.Equal(4, client.Replication.Shared);
        Assert.Equal(0, client.Replication.MissingHere);
        Assert.Equal(0, client.Replication.OnlyHere);
        Assert.True(client.Replication.HostHasKey("beercase3"));
        Assert.Equal(fallen.Shared.Id, copy.Shared.Id);
        Assert.Equal(-BodyPose.MaxCoordinate, copy.Pose.Y);
        Assert.Contains(host.Log, m => m.StartsWith("Object " + fallen.Shared.Id + " 'beer case(itemx)' fell out of the world here: at (-614.2, -10018"));
        Assert.True(fallen.Shared.OutOfWorldHere);
        Assert.Equal(1, host.Replication.FellOutHere);

        // The host knocks the bottle about: its guest sees it move, all the way, and nothing of the beer case.
        long sentBefore = host.Replication.StatesSent;
        var heard = new List<ushort>();
        client.Replication.StateHeard += (body, time, pose) => heard.Add(body.Id);
        host.Push(host[2], 2);
        net.Run(3);

        Assert.Contains(host[2].Shared.Id, heard);
        Assert.DoesNotContain(fallen.Shared.Id, heard);
        Assert.InRange(host.Replication.StatesSent - sentBefore, 40, 90);
        Assert.True(host[2].Pose.DistanceTo(client[2].Pose) < 0.01, host[2].Pose.DistanceTo(client[2].Pose) + " m apart");
        Assert.Equal(0, host.Replication.Malformed + client.Replication.Malformed);
        Assert.Equal(0, client.Replication.OutOfRangeHeard);
        Assert.Single(host.Node.Log, e => e.Message.Contains("fell out of the world"));
    }

    [Fact]
    public void A_thing_that_falls_through_the_ground_is_told_until_a_hundred_metres_down_and_then_once_at_rest()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, Yard());
        var client = new FakeWorld(net.AddClient("Julian"), Yard());
        net.Run(2);

        FakeWorld.Thing crate = host[0];
        crate.Path = Falling(crate.Pose, host.Time);
        crate.Awake = true;
        net.Run(2.5);

        // Down 30 m in two and a half seconds: followed all the way.
        Assert.False(crate.Shared.OutOfWorldHere);
        Assert.InRange(client[0].Pose.Y, -31f, -25f);

        net.Run(3);
        Assert.True(crate.Shared.OutOfWorldHere);
        Assert.True(crate.Pose.Y < -140f);

        // The others had the last place above a hundred metres down and then the place it was told at rest in.
        Assert.InRange(client[0].Pose.Y, -110f, -100f);
        Assert.True(client[0].Shared.AtRest);
        Assert.Contains(host.Log, m => m.Contains("fell out of the world here") && m.Contains("last seen on the ground here at (0.0, "));

        // Something puts it back (the game, or a mod): it is told again from there.
        crate.Path = null;
        crate.Pose = BodyPose.At(2, 0.5f, 2);
        host.Push(crate, 1);
        net.Run(2);
        Assert.False(crate.Shared.OutOfWorldHere);
        Assert.True(crate.Pose.DistanceTo(client[0].Pose) < 0.01);
        Assert.Contains(host.Log, m => m.StartsWith("Object " + crate.Shared.Id + " 'beer case(itemx)' is back in the world here"));
        Assert.Equal(0, host.Replication.Malformed + client.Replication.Malformed);
    }

    [Fact]
    public void What_a_client_drops_out_of_the_world_goes_back_to_the_host_at_a_place_and_speed_it_takes()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, Yard());
        var client = new FakeWorld(net.AddClient("Julian"), Yard());
        net.Run(2);

        FakeWorld.Thing bottle = client[2];
        client.Grab(bottle);
        net.Run(1);
        client.LetGo();
        bottle.SettleAt = double.NaN;
        bottle.Path = Falling(bottle.Pose, client.Time);
        bottle.Motion = new BodyMotion { VY = -5000f };
        net.Run(ObjectReplication.ReleaseAfterSeconds + 2);

        Assert.Equal(Protocol.HostPlayerId, host[2].Shared.Owner);
        Assert.Equal(BodyRole.Simulate, host[2].Shared.Role);
        Assert.Equal(BodyRole.Follow, bottle.Shared.Role);
        Assert.Equal(-BodyMotion.MaxSpeed, host[2].LastHandOffMotion.VY);
        Assert.True(host[2].Pose.Y < ObjectReplication.LostBelow);
        Assert.Equal(0, host.Replication.Malformed + client.Replication.Malformed);
    }

    [Fact]
    public void States_from_an_older_build_with_one_place_out_of_range_move_all_the_others()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, Yard());
        var client = new FakeWorld(net.AddClient("Julian"), Yard());
        net.Run(2);
        var heard = new List<(ushort Id, float X)>();
        client.Replication.StateHeard += (body, time, pose) => heard.Add((body.Id, pose.X));

        // The host's states, as the report's host sent them every flush: one thing a hundred thousand kilometres down.
        var writer = new PacketWriter(256);
        writer.WriteByte(ObjectWire.MessageStatesDown);
        writer.WriteByte(Protocol.HostPlayerId);
        writer.WriteUInt32(1000);
        writer.WriteByte(3);
        writer.WriteUInt16(host[0].Shared.Id);
        WriteUnclamped(writer, 1.5f, 0, 0);
        writer.WriteUInt16(host[1].Shared.Id);
        WriteUnclamped(writer, AnHourOn.X, AnHourOn.Y, AnHourOn.Z);
        writer.WriteUInt16(host[2].Shared.Id);
        WriteUnclamped(writer, 2.5f, 0.9f, 1);
        host.Node.Session.Send(client.Node.Session.LocalPlayerId, writer.Buffer, 0, writer.Length, false);
        net.Run(0.5);

        Assert.Equal(new[] { (host[0].Shared.Id, 1.5f), (host[2].Shared.Id, 2.5f) }, heard);
        Assert.Equal(1, client.Replication.OutOfRangeHeard);
        Assert.Equal(0, client.Replication.Malformed);
        Assert.Single(client.Node.Log, e => e.Level == LogLevel.Warning && e.Message.StartsWith("Passed over a place out of range from player 0 (1 so far), of object " + host[1].Shared.Id));

        // A client's states: what it simulates goes on to the host, the entry out of range is not passed on.
        client.Grab(client[2]);
        net.Run(1);
        var heardOnHost = new List<(ushort Id, double Time)>();
        host.Replication.StateHeard += (body, time, pose) => heardOnHost.Add((body.Id, time));
        writer.Reset();
        writer.WriteByte(ObjectWire.MessageStatesUp);
        writer.WriteUInt32(4321);
        writer.WriteByte(2);
        writer.WriteUInt16(client[2].Shared.Id);
        WriteUnclamped(writer, float.NaN, 1, 1);
        writer.WriteUInt16(client[2].Shared.Id);
        WriteUnclamped(writer, 1, 1.2f, 1);
        client.Node.Session.Send(Protocol.HostPlayerId, writer.Buffer, 0, writer.Length, false);
        net.Run(0.2);

        Assert.Contains((client[2].Shared.Id, 4.321), heardOnHost);
        Assert.Equal(1, host.Replication.OutOfRangeHeard);
        Assert.Equal(0, host.Replication.Malformed);
    }

    [Fact]
    public void A_list_from_an_older_build_with_one_place_out_of_range_lists_the_others_and_keeps_its_key()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, Yard());
        var client = new FakeWorld(net.AddClient("Julian"), Yard());
        net.Run(2);

        var writer = new PacketWriter(512);
        writer.WriteByte(ObjectWire.MessageList);
        writer.WriteUInt32(1000);
        writer.WriteByte(0);
        writer.WriteByte(2);
        writer.WriteUInt16(90);
        writer.WriteByte(Protocol.HostPlayerId);
        writer.WriteByte(ObjectWire.FlagPresent);
        writer.WriteString("beer case(itemx)");
        writer.WriteString("beercase3");
        WriteUnclamped(writer, Saved.X, Saved.Y, Saved.Z);
        writer.WriteUInt16(91);
        writer.WriteByte(Protocol.HostPlayerId);
        writer.WriteByte(ObjectWire.FlagPresent);
        writer.WriteString("sausages(itemx)");
        writer.WriteString("sausagesx10");
        WriteUnclamped(writer, -10f, 0.3f, 6f);
        host.Node.Session.Send(client.Node.Session.LocalPlayerId, writer.Buffer, 0, writer.Length, true);
        net.Run(0.5);

        // The sausages are listed (and missing in this world); the beer case is in the host's world, nowhere to be shown.
        Assert.Equal(1, client.Replication.MissingHere);
        Assert.Equal("sausages(itemx)", client.Replication.Missing.Single().Key);
        Assert.True(client.Replication.HostHasKey("beercase3"));
        Assert.True(client.Replication.HostHasKey("sausagesx10"));
        Assert.Equal(1, client.Replication.OutOfRangeHeard);
        Assert.Equal(0, client.Replication.Malformed);
    }

    [Fact]
    public void A_vehicle_thrown_out_of_the_world_in_one_step_is_not_told_and_the_others_keep_it_where_it_was()
    {
        var net = new SessionNet();
        var host = new FakeWorld(net.Host, VehicleWire.FirstBodyMessage, "Vehicles", ("SATSUMA(557kg, 248)", BodyPose.At(0, 0, 0)));
        var client = new FakeWorld(net.AddClient("Julian"), VehicleWire.FirstBodyMessage, "Vehicles", ("SATSUMA(557kg, 248)", BodyPose.At(0, 0, 0)));
        net.Run(2);

        // Thrown out of the world in one step, as a car whose parts burst out of each other is.
        FakeWorld.Thing car = host[0];
        car.Path = time => BodyPose.At(592953f, 40f, -30000f);
        car.Awake = true;
        net.Run(1);

        Assert.True(car.Shared.OutOfWorldHere);
        Assert.Equal(0f, client[0].Pose.X);
        Assert.Contains(host.Log, m => m.StartsWith("Vehicles: Object 1 'SATSUMA(557kg, 248)' fell out of the world here"));
        Assert.Equal(0, host.Replication.Malformed + client.Replication.Malformed + client.Replication.OutOfRangeHeard);
    }

    [Fact]
    public void A_list_of_player_states_from_an_older_build_with_one_place_out_of_range_shows_the_others()
    {
        var net = new SessionNet();
        SessionNet.Node client = net.AddClient("Julian");
        var replication = new PlayerReplication(client.Session, client.Logger);
        client.BeforeUpdate = time =>
        {
            replication.SetLocal(true, new PlayerPose(0, 0, 0, 0, 0, 1.6f));
            replication.Update(time);
            replication.Sample(time);
        };
        net.Run(1);

        var state = new PacketWriter(64);
        var writer = new PacketWriter(128);
        writer.WriteByte(PlayerWire.MessageStates);
        writer.WriteByte(2);
        writer.WriteByte(7);
        PlayerWire.WriteState(state, 1000, 1, true, new PlayerPose(3, 1, 3, 0, 0, 1.6f));
        byte[] fallen = state.Buffer.Take(state.Length).ToArray();
        BitConverter.GetBytes(-1e9f).CopyTo(fallen, 4 + 2 + 1 + 4);
        writer.WriteBytes(fallen, 0, fallen.Length);
        writer.WriteByte(8);
        state.Reset();
        PlayerWire.WriteState(state, 1000, 1, true, new PlayerPose(4, 1, 4, 0, 0, 1.6f));
        writer.WriteBytes(state.Buffer, 0, state.Length);
        net.Host.Session.Send(client.Session.LocalPlayerId, writer.Buffer, 0, writer.Length, false);
        net.Run(0.5);

        Assert.Null(replication.Find(7));
        Assert.NotNull(replication.Find(8));
        Assert.Equal(1, replication.Find(8)!.StatesReceived);
        Assert.Equal(1, replication.OutOfRangeHeard);
        Assert.Equal(0, replication.Malformed);
    }

    [Fact]
    public void A_traffic_car_out_of_the_world_is_sent_within_range_and_one_from_an_older_build_is_passed_over()
    {
        var net = new SessionNet();
        var host = new TrafficReplication(net.Host.Session, net.Host.Logger);
        SessionNet.Node guestNode = net.AddClient("Julian");
        var guest = new TrafficReplication(guestNode.Session, guestNode.Logger);
        host.Define(12, 0x7AFF1C);
        guest.Define(12, 0x7AFF1C);
        var cars = new TrafficCar[12];
        net.Host.BeforeUpdate = time =>
        {
            host.Update(time);
            cars[3] = new TrafficCar { Active = true, Pose = BodyPose.At(100f, 2f, (float)(time * 20.0)), Speed = 20f };
            cars[7] = new TrafficCar { Active = true, Pose = BodyPose.At(-50f, -1e9f, 5f) };
            host.Report(time, TrafficWire.GroupHighway, cars);
        };
        guestNode.BeforeUpdate = time => guest.Update(time);
        net.Run(2);

        Assert.True(guest.IsActive(3) && guest.IsActive(7));
        Assert.Equal(-BodyPose.MaxCoordinate, guest.Latest(7).Pose.Y);
        Assert.Equal(0, guest.Malformed + guest.OutOfRange);

        // An older host's message: car 7 as it was, car 3 a little further on.
        net.Host.BeforeUpdate = time => host.Update(time);
        var writer = new PacketWriter(256);
        writer.WriteByte(TrafficWire.MessageState);
        writer.WriteUInt32(0x7AFF1C);
        writer.WriteDouble(100.0);
        writer.WriteByte(TrafficWire.GroupHighway);
        writer.WriteUInt32((1u << 3) | (1u << 7));
        writer.WriteByte(2);
        writer.WriteByte(3);
        writer.WriteByte(0);
        writer.WriteByte(0);
        WriteUnclamped(writer, 100f, 2f, 999f);
        writer.WriteUInt16(2000);
        writer.WriteUInt16(3000);
        writer.WriteByte(7);
        writer.WriteByte(0);
        writer.WriteByte(0);
        WriteUnclamped(writer, -50f, -1e9f, 5f);
        writer.WriteUInt16(0);
        writer.WriteUInt16(0);
        net.Host.Session.Send(Protocol.Broadcast, writer.Buffer, 0, writer.Length, false);
        net.Run(0.2);

        Assert.Equal(999f, guest.Latest(3).Pose.Z);
        Assert.Equal(-BodyPose.MaxCoordinate, guest.Latest(7).Pose.Y);
        Assert.Equal(1, guest.OutOfRange);
        Assert.Equal(0, guest.Malformed);
    }
}
