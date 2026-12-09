using SummerSync.Core.Hashing;
using SummerSync.Core.Mods;
using SummerSync.Core.Net;
using SummerSync.Core.Outfits;
using SummerSync.Core.Tests.Net;

namespace SummerSync.Core.Tests.Outfits;

public class OutfitTests
{
    [Fact]
    public void An_outfit_from_another_player_keeps_only_what_fits_its_slot()
    {
        int cap = OutfitCatalog.Parse("uncle_cap", OutfitSlot.Head);
        int glasses = OutfitCatalog.Parse("glasses", OutfitSlot.Face);
        Assert.Equal(Outfit.FirstPiece, cap);
        Assert.True(glasses > cap);

        Outfit worn = Outfit.FromValues(new[] { cap, glasses });
        Assert.Equal(cap, worn.Head);
        Assert.Equal(glasses, worn.Face);
        Assert.Equal(new[] { cap, glasses }, worn.ToValues());

        // A piece for the face on the head, a number past the list, too few values: the person's own.
        Assert.Equal(Outfit.Own, Outfit.FromValues(new[] { glasses, glasses }).Head);
        Assert.Equal(Outfit.Own, Outfit.FromValues(new[] { 999, -5 }).Head);
        Assert.Equal(Outfit.Own, Outfit.FromValues(new[] { 999, -5 }).Face);
        Assert.Equal(Outfit.Own, Outfit.FromValues(new[] { cap }).Head);
        Assert.Equal(Outfit.Bare, Outfit.FromValues(new[] { Outfit.Bare, Outfit.Bare }).Face);
        Assert.Equal(glasses, default(Outfit).With(OutfitSlot.Face, glasses).Face);
        Assert.Equal("head uncle_cap, face none", new Outfit(cap, Outfit.Bare).ToString());
    }

    [Fact]
    public void The_catalog_has_unique_keys_a_head_and_a_face_and_names_in_both_languages()
    {
        Assert.Equal(OutfitCatalog.Pieces.Length, OutfitCatalog.Pieces.Select(piece => piece.Key).Distinct().Count());
        Assert.All(OutfitCatalog.Pieces, piece =>
        {
            Assert.False(string.IsNullOrEmpty(piece.English));
            Assert.False(string.IsNullOrEmpty(piece.Spanish));
            Assert.NotEmpty(piece.Paths);
            Assert.InRange(piece.Look, -1, 12);
        });
        Assert.All(OutfitCatalog.Native, piece => Assert.InRange(piece.Look, 0, 12));

        int[] heads = OutfitCatalog.Choices(OutfitSlot.Head);
        int[] faces = OutfitCatalog.Choices(OutfitSlot.Face);
        Assert.Equal(new[] { Outfit.Own, Outfit.Bare }, heads.Take(2));
        Assert.True(heads.Length >= 5 && faces.Length >= 5);
        Assert.Equal(heads.Length + faces.Length - 4, OutfitCatalog.Pieces.Length);
        Assert.Equal(heads[2], OutfitCatalog.Parse("1", OutfitSlot.Head));
        Assert.Equal(Outfit.Bare, OutfitCatalog.Parse("none", OutfitSlot.Face));
        Assert.Equal(Outfit.Own, OutfitCatalog.Parse("OWN", OutfitSlot.Face));
        Assert.Equal(-1, OutfitCatalog.Parse("uncle_cap", OutfitSlot.Face));
        Assert.Equal(-1, OutfitCatalog.Parse("99", OutfitSlot.Head));
        Assert.Equal("Nada", OutfitCatalog.Name(Outfit.Bare, true));
        Assert.Equal("Glasses", OutfitCatalog.Name(OutfitCatalog.Parse("glasses", OutfitSlot.Face), false));
    }

    [Fact]
    public void A_guests_shirt_goes_up_to_the_host_and_down_to_the_other_guests_and_to_one_who_comes_late()
    {
        Assert.Equal(120, ShirtWire.MessageWant);
        Assert.Equal(121, ShirtWire.MessagePart);
        Assert.Equal(ModListWire.MessageList + 1, ShirtWire.MessageWant);

        var net = new SessionNet(new NetworkConditions { LatencyMs = 40, LossPercent = 10 });
        Peer host = new(net.Host);
        Peer ana = new(net.AddClient("Ana"));
        Peer bea = new(net.AddClient("Bea"));
        net.Run(1);

        byte[] shirt = Drawn(3);
        ulong id = ana.Share.Keep(shirt);
        Assert.Equal(Fnv1a.Hash64(shirt), id);
        byte owner = ana.Node.Session.LocalPlayerId;

        // What the session's counts would say to each: Ana wears that shirt.
        host.Share.Need(owner, id, shirt.Length);
        bea.Share.Need(owner, id, shirt.Length);
        ana.Share.Need(owner, id, shirt.Length);
        net.Run(10);

        Assert.Equal(shirt, host.Share.Get(id));
        Assert.Equal(shirt, bea.Share.Get(id));
        Assert.Single(host.Arrived);
        Assert.Single(bea.Arrived);
        Assert.Empty(ana.Arrived);

        Peer late = new(net.AddClient("Cai"));
        net.Run(1);
        late.Share.Need(owner, id, shirt.Length);
        net.Run(6);
        Assert.Equal(shirt, late.Share.Get(id));
        Assert.Equal(0, host.Share.Malformed + ana.Share.Malformed + bea.Share.Malformed + late.Share.Malformed);
    }

    [Fact]
    public void The_hosts_own_shirt_goes_down_and_a_size_out_of_range_is_never_asked_for()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 30 });
        Peer host = new(net.Host);
        Peer ana = new(net.AddClient("Ana"));
        net.Run(1);

        byte[] shirt = Drawn(5);
        ulong id = host.Share.Keep(shirt);
        ana.Share.Need(Protocol.HostPlayerId, id, shirt.Length);
        ana.Share.Need(Protocol.HostPlayerId, 77, ShirtCodec.MaxBytes + 1);
        ana.Share.Need(Protocol.HostPlayerId, 78, 0);
        net.Run(6);

        Assert.Equal(shirt, ana.Share.Get(id));
        Assert.False(ana.Share.Has(77));
        Assert.Equal(0, host.Share.Malformed);
        Assert.Equal(0UL, host.Share.Keep(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public void Bytes_that_hash_right_but_are_not_a_shirt_are_never_kept_nor_passed_on()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 20 });
        Peer host = new(net.Host);
        SessionNet.Node liar = net.AddClient("Liar");
        Peer bea = new(net.AddClient("Bea"));
        net.Run(1);

        // A guest that answers every request with parts of bytes that are not a shirt, named by their own hash.
        byte[] junk = new byte[5000];
        new Random(1).NextBytes(junk);
        ulong id = Fnv1a.Hash64(junk);
        liar.Session.MessageReceived += (sender, data, reliable) =>
        {
            if (data[0] != ShirtWire.MessageWant)
            {
                return;
            }

            for (int part = 0; part * ShirtWire.PartSize < junk.Length; part++)
            {
                int count = Math.Min(ShirtWire.PartSize, junk.Length - (part * ShirtWire.PartSize));
                var message = new byte[1 + 8 + 2 + count];
                message[0] = ShirtWire.MessagePart;
                BitConverter.GetBytes(id).CopyTo(message, 1);
                BitConverter.GetBytes((ushort)part).CopyTo(message, 9);
                Array.Copy(junk, part * ShirtWire.PartSize, message, 11, count);
                liar.Session.Send(Protocol.HostPlayerId, message, 0, message.Length, false);
            }
        };

        host.Share.Need(liar.Session.LocalPlayerId, id, junk.Length);
        bea.Share.Need(liar.Session.LocalPlayerId, id, junk.Length);
        net.Run(10);

        Assert.False(host.Share.Has(id));
        Assert.True(host.Share.HasFailed(id));
        Assert.False(bea.Share.Has(id));
        Assert.Empty(host.Arrived);
    }

    [Fact]
    public void A_shirt_asked_of_a_guest_who_left_is_forgotten_and_a_bad_request_is_dropped()
    {
        var net = new SessionNet(new NetworkConditions { LatencyMs = 20 });
        Peer host = new(net.Host);
        Peer ana = new(net.AddClient("Ana"));
        net.Run(1);
        byte[] shirt = Drawn(9);
        ulong id = Fnv1a.Hash64(shirt);
        byte owner = ana.Node.Session.LocalPlayerId;
        host.Share.Need(owner, id, shirt.Length);
        net.Kill(ana.Node);
        net.Run(20);
        Assert.False(host.Share.Has(id));

        Peer bea = new(net.AddClient("Bea"));
        net.Run(1);
        var bad = new byte[] { ShirtWire.MessageWant, 1, 2, 3, 4, 5, 6, 7, 8, 0, 0, 0, 0, 0, 0, 1, 0, 1 };
        bea.Node.Session.Send(Protocol.HostPlayerId, bad, 0, bad.Length, true);
        net.Run(1);
        Assert.Equal(1, host.Share.Malformed);
    }

    private static byte[] Drawn(int seed)
    {
        var canvas = new ShirtCanvas();
        var random = new Random(seed);
        canvas.BeginStroke(ShirtCanvas.Front);
        for (int i = 0; i < 400; i++)
        {
            canvas.Dab(i % 2, random.Next(256), random.Next(256), random.Next(1, 20), ShirtCanvas.Rgba((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255));
        }

        byte[] bytes = ShirtCodec.Encode(canvas);
        Assert.True(bytes.Length > 20 * ShirtWire.PartSize, bytes.Length + " bytes");
        return bytes;
    }

    private sealed class Peer
    {
        public Peer(SessionNet.Node node)
        {
            Node = node;
            Share = new ShirtShare(node.Session, node.Logger);
            Share.Arrived += id => Arrived.Add(id);
            Action<double>? earlier = node.BeforeUpdate;
            node.BeforeUpdate = time =>
            {
                earlier?.Invoke(time);
                Share.Update(time);
            };
        }

        public SessionNet.Node Node { get; }

        public ShirtShare Share { get; }

        public List<ulong> Arrived { get; } = new();
    }
}
