using System;
using System.Collections;
using System.Collections.Generic;
using SummerSync.Core.Hashing;
using SummerSync.Core.Logging;
using SummerSync.Core.Mods;
using SummerSync.Core.Net;
using SummerSync.Core.Net.Wire;

namespace SummerSync.Core.Outfits
{
    /// <summary>The messages of <see cref="ShirtShare"/>, after the list of mods.</summary>
    public static class ShirtWire
    {
        /// <summary>
        /// Reliable, from whoever lacks a shirt to whoever has it: the shirt's number and size, the first part of a stretch, how
        /// long the stretch is and a bit for each part of it that is wanted. Replaces what was asked of that player before.
        /// </summary>
        public const byte MessageWant = ModListWire.MessageList + 1;

        /// <summary>Unreliable, the other way: one part of a shirt (its number, the part's number and its bytes).</summary>
        public const byte MessagePart = ModListWire.MessageList + 2;

        /// <summary>Bytes of a shirt in one part, as the other files.</summary>
        public const int PartSize = 960;
    }

    /// <summary>
    /// Gets the shirts the players drew to everyone. Who wears which shirt the session says elsewhere (a count per player, with
    /// its number and size); this only carries the bytes. The host fetches a guest's shirt from that guest and the guests fetch
    /// every shirt from the host, so a guest who comes late gets them all. A shirt is named by the hash of its bytes: whoever
    /// puts one together checks the hash and that it reads as a shirt (<see cref="ShirtCodec"/>) before keeping it, and the host
    /// never offers one it does not keep. A guest serves only its own shirt, and only to the host.
    /// </summary>
    public sealed class ShirtShare
    {
        private const double RetrySeconds = 1.5;
        private const int MaxFailures = 2;
        private const int PartsPerFlush = 4;
        private const int MaxParts = (ShirtCodec.MaxBytes + ShirtWire.PartSize - 1) / ShirtWire.PartSize;

        private readonly NetSession session;
        private readonly Logger log;
        private readonly PacketWriter writer = new PacketWriter(1100);
        private readonly PacketReader reader = new PacketReader();
        private readonly Dictionary<ulong, byte[]> whole = new Dictionary<ulong, byte[]>();
        private readonly List<Wanted> wanted = new List<Wanted>();
        private readonly List<Request> requests = new List<Request>();
        private readonly Dictionary<ulong, int> failures = new Dictionary<ulong, int>();
        private double clock;
        private bool detached;
        private int turn;

        // The shirt being put together.
        private bool fetching;
        private Wanted fetched;
        private byte fetchedFrom;
        private byte[] buffer;
        private BitArray got;
        private int gotCount;
        private double askAgainAt;

        public ShirtShare(NetSession session, Logger log)
        {
            if (session == null)
            {
                throw new ArgumentNullException("session");
            }

            this.session = session;
            this.log = log ?? new Logger();
            session.MessageReceived += OnMessage;
            session.BeforeFlush += OnBeforeFlush;
            session.PlayerLeft += OnPlayerLeft;
        }

        /// <summary>A shirt arrived whole and was kept: its number.</summary>
        public event Action<ulong> Arrived;

        /// <summary>Parts sent and parts received and kept.</summary>
        public long Parts { get; private set; }

        public int Fetched { get; private set; }

        public long Malformed { get; private set; }

        private bool IsHost
        {
            get { return session.Role == SessionRole.Host; }
        }

        public void Update(double now)
        {
            clock = now;
        }

        /// <summary>A shirt this game has whole (its own, or one it kept from before), to be served. Returns its number; 0 for one that is not a shirt.</summary>
        public ulong Keep(byte[] bytes)
        {
            ShirtCanvas ignored;
            string problem;
            if (!ShirtCodec.TryDecode(bytes, out ignored, out problem))
            {
                return 0;
            }

            ulong id = Fnv1a.Hash64(bytes);
            whole[id] = bytes;
            return id;
        }

        public bool Has(ulong id)
        {
            return whole.ContainsKey(id);
        }

        /// <summary>The bytes of a shirt this game has whole, or null.</summary>
        public byte[] Get(ulong id)
        {
            byte[] bytes;
            return whole.TryGetValue(id, out bytes) ? bytes : null;
        }

        /// <summary>
        /// The session says that player wears that shirt: fetched if it is not here, from that player on the host and from the
        /// host on a guest. A size out of range is not fetched. Saying it again does nothing.
        /// </summary>
        public void Need(byte owner, ulong id, int size)
        {
            if (id == 0 || size <= 0 || size > ShirtCodec.MaxBytes || whole.ContainsKey(id) || owner == session.LocalPlayerId)
            {
                return;
            }

            for (int i = 0; i < wanted.Count; i++)
            {
                if (wanted[i].Id == id)
                {
                    if (wanted[i].Owner != owner && IsHost && !(fetching && fetched.Id == id))
                    {
                        // Worn now by another player who has it: asked of that one.
                        wanted[i] = new Wanted { Owner = owner, Id = id, Size = size };
                    }

                    return;
                }
            }

            wanted.Add(new Wanted { Owner = owner, Id = id, Size = size });
        }

        /// <summary>Whether that shirt was given up on, because what arrived kept not being it.</summary>
        public bool HasFailed(ulong id)
        {
            int failed;
            return failures.TryGetValue(id, out failed) && failed >= MaxFailures;
        }

        public void Detach()
        {
            if (detached)
            {
                return;
            }

            detached = true;
            session.MessageReceived -= OnMessage;
            session.BeforeFlush -= OnBeforeFlush;
            session.PlayerLeft -= OnPlayerLeft;
            requests.Clear();
            wanted.Clear();
            fetching = false;
        }

        private void OnPlayerLeft(PlayerInfo player, DisconnectReason reason)
        {
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                if (requests[i].Client == player.Id)
                {
                    requests.RemoveAt(i);
                }
            }

            for (int i = wanted.Count - 1; i >= 0; i--)
            {
                if (wanted[i].Owner == player.Id)
                {
                    wanted.RemoveAt(i);
                }
            }

            if (fetching && fetchedFrom == player.Id)
            {
                fetching = false;
            }
        }

        private void OnBeforeFlush()
        {
            if (session.State != SessionState.Connected)
            {
                return;
            }

            Serve();
            Fetch();
        }

        private void Serve()
        {
            int skipped = 0;
            for (int sent = 0; sent < PartsPerFlush && requests.Count > 0 && skipped < requests.Count;)
            {
                turn = turn >= requests.Count ? 0 : turn;
                Request request = requests[turn];
                byte[] bytes;
                if (!whole.TryGetValue(request.Id, out bytes))
                {
                    requests.RemoveAt(turn);
                    continue;
                }

                if (session.UnreliableWaiting(request.Client) > 0)
                {
                    skipped++;
                    turn++;
                    continue;
                }

                while (request.Next < request.Count && (request.Bits[request.Next >> 3] & (1 << (request.Next & 7))) == 0)
                {
                    request.Next++;
                }

                if (request.Next >= request.Count)
                {
                    requests.RemoveAt(turn);
                    continue;
                }

                int index = request.First + request.Next;
                int offset = index * ShirtWire.PartSize;
                int count = Math.Min(ShirtWire.PartSize, bytes.Length - offset);
                writer.Reset();
                writer.WriteByte(ShirtWire.MessagePart);
                writer.WriteUInt64(request.Id);
                writer.WriteUInt16((ushort)index);
                writer.WriteBytes(bytes, offset, count);
                session.Send(request.Client, writer.Buffer, 0, writer.Length, false);
                Parts++;
                sent++;
                request.Next++;
                requests[turn] = request;
                turn++;
            }
        }

        private void Fetch()
        {
            if (!fetching && !Choose())
            {
                return;
            }

            if (clock < askAgainAt)
            {
                return;
            }

            int first = -1;
            int last = -1;
            for (int i = 0; i < got.Length; i++)
            {
                if (!got[i])
                {
                    first = first < 0 ? i : first;
                    last = i;
                }
            }

            if (first < 0)
            {
                return;
            }

            int count = last - first + 1;
            var bits = new byte[(count + 7) / 8];
            for (int i = 0; i < count; i++)
            {
                if (!got[first + i])
                {
                    bits[i >> 3] |= (byte)(1 << (i & 7));
                }
            }

            writer.Reset();
            writer.WriteByte(ShirtWire.MessageWant);
            writer.WriteUInt64(fetched.Id);
            writer.WriteUInt32((uint)fetched.Size);
            writer.WriteUInt16((ushort)first);
            writer.WriteUInt16((ushort)count);
            writer.WriteBytes(bits, 0, bits.Length);
            session.Send(fetchedFrom, writer.Buffer, 0, writer.Length, true);
            askAgainAt = clock + RetrySeconds + (count / (30.0 * PartsPerFlush));
        }

        private bool Choose()
        {
            for (int i = 0; i < wanted.Count; i++)
            {
                Wanted candidate = wanted[i];
                if (whole.ContainsKey(candidate.Id) || HasFailed(candidate.Id))
                {
                    continue;
                }

                byte from = IsHost ? candidate.Owner : Protocol.HostPlayerId;
                if (from == session.LocalPlayerId || !IsConnected(from))
                {
                    continue;
                }

                fetched = candidate;
                fetchedFrom = from;
                int parts = (candidate.Size + ShirtWire.PartSize - 1) / ShirtWire.PartSize;
                buffer = new byte[candidate.Size];
                got = new BitArray(parts);
                gotCount = 0;
                askAgainAt = clock;
                fetching = true;
                log.Info(LogCategory.Net, "Fetching the shirt " + SharedName(candidate.Id) + " of player " + candidate.Owner + " (" + candidate.Size + " bytes) from player " + from + ".");
                return true;
            }

            return false;
        }

        private void OnMessage(byte sender, byte[] data, bool reliable)
        {
            byte type = data[0];
            if (type != ShirtWire.MessageWant && type != ShirtWire.MessagePart)
            {
                return;
            }

            try
            {
                reader.SetBuffer(data, 1, data.Length - 1);
                if (type == ShirtWire.MessageWant)
                {
                    HandleWant(sender);
                }
                else
                {
                    HandlePart(sender, data.Length - 1);
                }
            }
            catch (PacketFormatException exception)
            {
                Malformed++;
                if (Malformed == 1)
                {
                    log.Warning(LogCategory.Net, "Dropped a message about shirts from player " + sender + ": " + exception.Message);
                }
            }
        }

        private void HandleWant(byte sender)
        {
            ulong id = reader.ReadUInt64();
            long size = reader.ReadUInt32();
            int first = reader.ReadUInt16();
            int count = reader.ReadUInt16();
            int parts = (int)((size + ShirtWire.PartSize - 1) / ShirtWire.PartSize);
            if (size <= 0 || size > ShirtCodec.MaxBytes || count == 0 || first + count > parts || count > MaxParts)
            {
                throw new PacketFormatException("A request for " + count + " parts from " + first + " of a shirt of " + size + " bytes.");
            }

            byte[] bits = reader.ReadBytes((count + 7) / 8);
            byte[] bytes;
            if (!IsHost && sender != Protocol.HostPlayerId)
            {
                throw new PacketFormatException("A request for a shirt from a player who is not the host.");
            }

            if (!whole.TryGetValue(id, out bytes) || bytes.Length != size)
            {
                // Not here (yet): the other asks again.
                return;
            }

            for (int i = requests.Count - 1; i >= 0; i--)
            {
                if (requests[i].Client == sender)
                {
                    requests.RemoveAt(i);
                }
            }

            requests.Add(new Request { Client = sender, Id = id, First = first, Count = count, Bits = bits });
        }

        private void HandlePart(byte sender, int length)
        {
            ulong id = reader.ReadUInt64();
            int index = reader.ReadUInt16();
            int count = length - 10;
            if (!fetching || id != fetched.Id || sender != fetchedFrom)
            {
                // Late, or for a shirt not asked of that player: not wrong.
                return;
            }

            int offset = index * ShirtWire.PartSize;
            if (index >= got.Length || count != Math.Min(ShirtWire.PartSize, fetched.Size - offset))
            {
                throw new PacketFormatException("Part " + index + " of a shirt of " + got.Length + " parts, with " + count + " bytes.");
            }

            if (got[index])
            {
                return;
            }

            byte[] bytes = reader.ReadBytes(count);
            Buffer.BlockCopy(bytes, 0, buffer, offset, count);
            got[index] = true;
            gotCount++;
            Parts++;
            if (gotCount < got.Length)
            {
                if (index == got.Length - 1)
                {
                    // The last part: whatever is still missing was lost.
                    askAgainAt = clock;
                }

                return;
            }

            fetching = false;
            ShirtCanvas ignored;
            string problem = null;
            if (Fnv1a.Hash64(buffer) == id && ShirtCodec.TryDecode(buffer, out ignored, out problem))
            {
                whole[id] = buffer;
                buffer = null;
                Fetched++;
                log.Info(LogCategory.Net, "The shirt " + SharedName(id) + " of player " + fetched.Owner + " is here (" + fetched.Size + " bytes).");
                Action<ulong> handler = Arrived;
                if (handler != null)
                {
                    handler(id);
                }

                return;
            }

            int failed;
            failures.TryGetValue(id, out failed);
            failures[id] = failed + 1;
            log.Warning(
                LogCategory.Net,
                "What arrived as the shirt " + SharedName(id) + " of player " + fetched.Owner + " is not that shirt ("
                + (problem ?? "its bytes do not hash to its number") + "). " + (failed + 1 >= MaxFailures ? "Given up on it." : "Fetched again."));
        }

        private bool IsConnected(byte id)
        {
            IList<PlayerInfo> players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Id == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static string SharedName(ulong id)
        {
            return id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }

        private struct Wanted
        {
            public byte Owner;
            public ulong Id;
            public int Size;
        }

        private struct Request
        {
            public byte Client;
            public ulong Id;
            public int First;
            public int Count;
            public byte[] Bits;
            public int Next;
        }
    }
}
