using System;
using System.Collections.Generic;
using System.Globalization;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Net.Wire;
using SummerSync.Core.Reports;

namespace SummerSync.Core.Mods
{
    /// <summary>The message of <see cref="ModListReplication"/>, after the bug reports'.</summary>
    public static class ModListWire
    {
        /// <summary>
        /// Reliable, a client to the host and the host to a client: a part of the sender's list of mods. The part's number
        /// from 0, how many parts the list takes, whether the list was cut, how many mods the part has, and each mod's ID,
        /// name and version.
        /// </summary>
        public const byte MessageList = ReportWire.MessageNotice + 1;
    }

    /// <summary>Another player's mods, as they sent them, against this game's.</summary>
    public sealed class PeerMods
    {
        public PeerMods(byte playerId, string name, IList<ModEntry> mods, bool cut, ModComparison comparison)
        {
            PlayerId = playerId;
            Name = name ?? string.Empty;
            Mods = mods;
            Cut = cut;
            Comparison = comparison;
        }

        public byte PlayerId { get; private set; }

        /// <summary>The player's name as the session had it when the list came.</summary>
        public string Name { get; private set; }

        public IList<ModEntry> Mods { get; private set; }

        /// <summary>Whether the player has more mods than a list carries.</summary>
        public bool Cut { get; private set; }

        /// <summary>This game's mods against theirs.</summary>
        public ModComparison Comparison { get; private set; }
    }

    /// <summary>
    /// Tells the host which mods each guest has, and each guest which mods the host has, so that both can be warned when
    /// they differ: nothing is refused. A client sends its list when it connects and the host answers with its own. A list
    /// goes in as many reliable messages as it takes (they arrive in order), and whoever receives one compares it with
    /// its own (<see cref="ModComparison"/>).
    ///
    /// What arrives is not trusted: at most <see cref="ModList.MaxMods"/> mods, texts no longer than the limits of
    /// <see cref="ModList"/> and cleaned, and at most <see cref="MaxListsPerPlayer"/> lists from one player.
    /// </summary>
    public sealed class ModListReplication
    {
        /// <summary>The most bytes of one part; a part ends when the next mod might not fit.</summary>
        public const int PartBytes = 700;

        /// <summary>The most parts a list is taken in.</summary>
        public const int MaxParts = 100;

        /// <summary>Lists accepted from one player while they are in the session; a list sent again replaces the one before.</summary>
        public const int MaxListsPerPlayer = 16;

        private const int HeaderBytes = 5;
        private const int MaxModBytes = ModList.MaxIdBytes + ModList.MaxNameBytes + ModList.MaxVersionBytes + 6;

        private readonly NetSession session;
        private readonly Logger log;
        private readonly PacketWriter writer = new PacketWriter(PartBytes + MaxModBytes);
        private readonly PacketReader reader = new PacketReader();
        private readonly Dictionary<byte, PeerMods> peers = new Dictionary<byte, PeerMods>();
        private readonly Dictionary<byte, Arriving> arriving = new Dictionary<byte, Arriving>();
        private readonly Dictionary<byte, int> accepted = new Dictionary<byte, int>();
        private readonly List<byte> told = new List<byte>();
        private readonly List<PeerMods> waiting = new List<PeerMods>();
        private List<ModEntry> local;
        private bool localCut;
        private bool detached;

        public ModListReplication(NetSession session, Logger log, IEnumerable<ModEntry> localMods)
        {
            if (session == null)
            {
                throw new ArgumentNullException("session");
            }

            this.session = session;
            this.log = log ?? new Logger();
            local = ModList.Normalize(localMods, out localCut);
            session.MessageReceived += OnMessage;
            session.PlayerLeft += OnLeft;
        }

        /// <summary>This game's mods, as the others are told.</summary>
        public IList<ModEntry> Local
        {
            get { return local; }
        }

        /// <summary>Whether this game has more mods than a list carries.</summary>
        public bool LocalCut
        {
            get { return localCut; }
        }

        /// <summary>Lists of this game's mods sent.</summary>
        public long Sent { get; private set; }

        /// <summary>Whole lists of other players that arrived.</summary>
        public long Heard { get; private set; }

        public long Malformed { get; private set; }

        /// <summary>Goes up whenever <see cref="Peers"/> changes: a list came or was compared again, or a player left.</summary>
        public int Changes { get; private set; }

        /// <summary>The other players whose mods are known here: on a client the host, on the host each guest who sent theirs.</summary>
        public IList<PeerMods> Peers
        {
            get
            {
                var list = new List<PeerMods>(peers.Values);
                list.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
                return list;
            }
        }

        /// <summary>That player's mods against this game's, or null while their list has not come.</summary>
        public PeerMods Of(byte playerId)
        {
            PeerMods peer;
            return peers.TryGetValue(playerId, out peer) ? peer : null;
        }

        /// <summary>
        /// This game's mods are these from now on: the comparisons are made again and the others are told again.
        /// </summary>
        public void SetLocal(IEnumerable<ModEntry> mods)
        {
            local = ModList.Normalize(mods, out localCut);
            told.Clear();
            var again = new List<PeerMods>(peers.Values);
            for (int i = 0; i < again.Count; i++)
            {
                Keep(again[i].PlayerId, again[i].Mods, again[i].Cut);
            }
        }

        /// <summary>Call once per frame, before the session's update: sends this game's list to whoever has not got it.</summary>
        public void Update(double time)
        {
            if (detached || session.State != SessionState.Connected)
            {
                return;
            }

            if (session.Role == SessionRole.Client)
            {
                Tell(Protocol.HostPlayerId);
                return;
            }

            IList<PlayerInfo> players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Id != session.LocalPlayerId)
                {
                    Tell(players[i].Id);
                }
            }
        }

        /// <summary>Moves the lists that came, or were compared again, since the last call into <paramref name="into"/>.</summary>
        public int Take(List<PeerMods> into)
        {
            int count = waiting.Count;
            into.AddRange(waiting);
            waiting.Clear();
            return count;
        }

        public void Detach()
        {
            if (detached)
            {
                return;
            }

            detached = true;
            session.MessageReceived -= OnMessage;
            session.PlayerLeft -= OnLeft;
            if (Malformed > 0)
            {
                log.Info(LogCategory.Net, "Mods: " + Sent + " list(s) sent, " + Heard + " heard, " + Malformed + " unreadable.");
            }
        }

        private void Tell(byte player)
        {
            if (told.Contains(player))
            {
                return;
            }

            told.Add(player);
            int parts = 1;
            int bytes = HeaderBytes;
            for (int i = 0; i < local.Count; i++)
            {
                int size = Size(local[i]);
                if (bytes + size > PartBytes)
                {
                    parts++;
                    bytes = HeaderBytes;
                }

                bytes += size;
            }

            int next = 0;
            for (int part = 0; part < parts; part++)
            {
                int count = 0;
                bytes = HeaderBytes;
                while (next + count < local.Count && count < byte.MaxValue && bytes + Size(local[next + count]) <= PartBytes)
                {
                    bytes += Size(local[next + count]);
                    count++;
                }

                writer.Reset();
                writer.WriteByte(ModListWire.MessageList);
                writer.WriteByte((byte)part);
                writer.WriteByte((byte)parts);
                writer.WriteBool(localCut);
                writer.WriteByte((byte)count);
                for (int i = 0; i < count; i++)
                {
                    ModEntry mod = local[next + i];
                    writer.WriteString(mod.Id);
                    writer.WriteString(mod.Name);
                    writer.WriteString(mod.Version);
                }

                next += count;
                session.Send(player, writer.Buffer, 0, writer.Length, true);
            }

            Sent++;
            log.Debug(LogCategory.Net, "Mods: player " + player + " is told this game's " + local.Count.ToString(CultureInfo.InvariantCulture) + " mod(s) in "
                + parts.ToString(CultureInfo.InvariantCulture) + " part(s).");
        }

        private static int Size(ModEntry mod)
        {
            return 3 + System.Text.Encoding.UTF8.GetByteCount(mod.Id) + System.Text.Encoding.UTF8.GetByteCount(mod.Name) + System.Text.Encoding.UTF8.GetByteCount(mod.Version);
        }

        private void OnMessage(byte sender, byte[] data, bool reliable)
        {
            if (data[0] != ModListWire.MessageList)
            {
                return;
            }

            try
            {
                if (session.Role == SessionRole.Client && sender != Protocol.HostPlayerId)
                {
                    throw new PacketFormatException("A list of mods from player " + sender + ", who is not the host.");
                }

                reader.SetBuffer(data, 1, data.Length - 1);
                int part = reader.ReadByte();
                int parts = reader.ReadByte();
                bool cut = reader.ReadBool();
                int count = reader.ReadByte();
                if (parts < 1 || parts > MaxParts || part >= parts)
                {
                    throw new PacketFormatException("Part " + part + " of " + parts + ".");
                }

                Arriving list;
                if (part == 0)
                {
                    int lists;
                    accepted.TryGetValue(sender, out lists);
                    if (lists >= MaxListsPerPlayer)
                    {
                        throw new PacketFormatException("More than " + MaxListsPerPlayer + " lists from one player.");
                    }

                    accepted[sender] = lists + 1;
                    list = new Arriving { Parts = parts };
                    arriving[sender] = list;
                }
                else if (!arriving.TryGetValue(sender, out list) || list.Parts != parts || list.Next != part)
                {
                    arriving.Remove(sender);
                    throw new PacketFormatException("Part " + part + " of " + parts + " out of turn.");
                }

                if (list.Mods.Count + count > ModList.MaxMods)
                {
                    arriving.Remove(sender);
                    throw new PacketFormatException("More than " + ModList.MaxMods + " mods.");
                }

                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        string id = reader.ReadString(ModList.MaxIdBytes);
                        string name = reader.ReadString(ModList.MaxNameBytes);
                        string version = reader.ReadString(ModList.MaxVersionBytes);
                        list.Mods.Add(new ModEntry(id, name, version));
                    }
                }
                catch (PacketFormatException)
                {
                    arriving.Remove(sender);
                    throw;
                }

                list.Next = part + 1;
                list.Cut |= cut;
                if (list.Next == parts)
                {
                    arriving.Remove(sender);
                    Heard++;
                    Keep(sender, list.Mods, list.Cut);
                }
            }
            catch (PacketFormatException exception)
            {
                Malformed++;
                if (Malformed == 1)
                {
                    log.Warning(LogCategory.Net, "Player " + sender + " sent a list of mods that cannot be read: " + exception.Message);
                }
            }
        }

        private void Keep(byte player, IList<ModEntry> mods, bool cut)
        {
            bool cutHere;
            List<ModEntry> theirs = ModList.Normalize(mods, out cutHere);
            var peer = new PeerMods(player, NameOf(player), theirs, cut || cutHere, ModComparison.Compare(local, theirs));
            peers[player] = peer;
            waiting.Add(peer);
            Changes++;
        }

        private void OnLeft(PlayerInfo player, DisconnectReason reason)
        {
            if (peers.Remove(player.Id))
            {
                Changes++;
            }

            arriving.Remove(player.Id);
            accepted.Remove(player.Id);
            told.Remove(player.Id);
            waiting.RemoveAll(peer => peer.PlayerId == player.Id);
        }

        private string NameOf(byte id)
        {
            IList<PlayerInfo> players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Id == id)
                {
                    return players[i].Name;
                }
            }

            return "Player " + id;
        }

        private sealed class Arriving
        {
            public readonly List<ModEntry> Mods = new List<ModEntry>();

            public int Parts;

            public int Next;

            public bool Cut;
        }
    }
}
