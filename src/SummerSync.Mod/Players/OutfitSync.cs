using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SummerSync.Core.Hashing;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Outfits;
using SummerSync.Core.World;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// What each player wears over their look: the pieces on the head and the face (the count "wear/(player)") and the shirt
    /// they drew (the count "shirt/(player)": its size and number; the bytes go by <see cref="ShirtShare"/>). This game's own are
    /// kept in the mod's folder ("outfit.txt", "shirt.ssshirt"), and the others' shirts in "ShirtCache", by number, so that a
    /// shirt seen once is not fetched again.
    /// </summary>
    internal sealed class OutfitSync
    {
        public const string ImportFolderName = "Shirts";

        private const string WearPrefix = "wear/";
        private const string ShirtPrefix = "shirt/";
        private const string OutfitFile = "outfit.txt";
        private const string ShirtFile = "shirt.ssshirt";
        private const string CacheFolderName = "ShirtCache";

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly string folder;
        private readonly Dictionary<byte, Outfit> outfits = new Dictionary<byte, Outfit>();
        private readonly Dictionary<byte, ulong> shirtIds = new Dictionary<byte, ulong>();
        private readonly Dictionary<byte, int> shirtSizes = new Dictionary<byte, int>();
        private readonly Dictionary<ulong, ShirtCanvas> decoded = new Dictionary<ulong, ShirtCanvas>();
        private TallyReplication current;
        private ShirtShare share;
        private Outfit mine;
        private ShirtCanvas myShirt;
        private byte[] myBytes;
        private ulong myId;
        private bool wearShirt;
        private bool told;
        private bool hideOthers;

        public OutfitSync(Logger log, NetworkManager manager, string settingsFolder)
        {
            this.log = log;
            this.manager = manager;
            folder = settingsFolder;
            LoadOutfit();
            LoadShirt();
        }

        /// <summary>Counts up whenever something any player wears changes here, or a shirt arrives.</summary>
        public int Serial { get; private set; }

        public Outfit Mine
        {
            get { return mine; }
        }

        /// <summary>The shirt this player drew, or null if none was ever kept.</summary>
        public ShirtCanvas MyShirt
        {
            get { return myShirt; }
        }

        /// <summary>Whether this player wears the shirt they drew.</summary>
        public bool WearsShirt
        {
            get { return wearShirt && myShirt != null; }
        }

        /// <summary>What the character window shows as this player's while it is open in the main menu, for the lobby; null otherwise.</summary>
        public Outfit? Previewing { get; set; }

        /// <summary>The drawing shown on the local player while it is being drawn, for the lobby; null for the kept one.</summary>
        public ShirtCanvas PreviewingShirt { get; set; }

        /// <summary>Whether the local player is shown with the drawn shirt while the window is open; null to follow what is kept.</summary>
        public bool? PreviewingWear { get; set; }

        /// <summary>Where the player puts pictures to import as a shirt.</summary>
        public string ImportFolder
        {
            get { return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, ImportFolderName); }
        }

        /// <summary>The players' shirts are not shown here (the mod's setting): the others look as their person's own shirt.</summary>
        public bool HideOthers
        {
            get
            {
                return hideOthers;
            }

            set
            {
                if (hideOthers == value)
                {
                    return;
                }

                hideOthers = value;
                Serial++;
                if (hideOthers || share == null)
                {
                    return;
                }

                // Shown again: what was not fetched while hidden is fetched now.
                foreach (KeyValuePair<byte, ulong> pair in shirtIds)
                {
                    int size;
                    if (pair.Value != 0 && shirtSizes.TryGetValue(pair.Key, out size))
                    {
                        share.Need(pair.Key, pair.Value, size);
                    }
                }
            }
        }

        public Outfit OutfitOf(byte player)
        {
            NetSession session = manager.Session;
            if (session == null || player == session.LocalPlayerId)
            {
                return Previewing ?? mine;
            }

            Outfit outfit;
            return outfits.TryGetValue(player, out outfit) ? outfit : default(Outfit);
        }

        /// <summary>The shirt a player wears, as it is here: null for none, one not here yet, or the others' when they are hidden.</summary>
        public ShirtCanvas ShirtOf(byte player)
        {
            NetSession session = manager.Session;
            if (session == null || player == session.LocalPlayerId)
            {
                ShirtCanvas canvas = PreviewingShirt ?? myShirt;
                return (PreviewingWear ?? wearShirt) && canvas != null ? canvas : null;
            }

            ulong id;
            if (hideOthers || !shirtIds.TryGetValue(player, out id) || id == 0)
            {
                return null;
            }

            return Decoded(id);
        }

        public void Choose(Outfit outfit)
        {
            mine = outfit;
            told = false;
            Serial++;
            SaveOutfit();
            log.Info(LogCategory.Player, "The local player wears " + outfit + " from now on.");
        }

        /// <summary>The player's drawn shirt from now on (null to have none), and whether they wear it. Kept in the mod's folder.</summary>
        public void SetShirt(ShirtCanvas shirt, bool wear)
        {
            myShirt = shirt == null || shirt.IsEmpty ? null : shirt.Clone();
            wearShirt = wear;
            myBytes = myShirt == null ? null : ShirtCodec.Encode(myShirt);
            myId = myBytes == null ? 0 : Fnv1a.Hash64(myBytes);
            told = false;
            Serial++;
            SaveShirt();
            if (share != null && myBytes != null)
            {
                share.Keep(myBytes);
            }

            log.Info(
                LogCategory.Player,
                myShirt == null
                    ? "The local player has no drawn shirt now."
                    : "The local player's drawn shirt is kept (" + myBytes.Length + " bytes, " + SharedFile.Name(myId) + ")" + (wear ? " and worn." : ", not worn."));
        }

        /// <summary>Whether the local player wears the drawn shirt; kept with it.</summary>
        public void Wear(bool wear)
        {
            if (wearShirt == wear)
            {
                return;
            }

            wearShirt = wear;
            told = false;
            Serial++;
            SaveShirt();
        }

        public void LateUpdate(bool inMenu, bool inWorld)
        {
            TallyReplication tallies = manager.Tallies;
            if (tallies != current)
            {
                if (current != null)
                {
                    current.StateWanted -= OnStateWanted;
                }

                current = tallies;
                outfits.Clear();
                shirtIds.Clear();
                shirtSizes.Clear();
                told = false;
                Serial++;
                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
                }
            }

            ShirtShare shirts = manager.Shirts;
            if (shirts != share)
            {
                if (share != null)
                {
                    share.Arrived -= OnArrived;
                }

                share = shirts;
                if (share != null)
                {
                    share.Arrived += OnArrived;
                    if (myBytes != null)
                    {
                        share.Keep(myBytes);
                    }
                }
            }

            NetSession session = manager.Session;
            if (current == null || session == null || session.State != SessionState.Connected || told)
            {
                return;
            }

            told = true;
            string me = session.LocalPlayerId.ToString(CultureInfo.InvariantCulture);
            current.Set(WearPrefix + me, mine.ToValues());
            current.Set(ShirtPrefix + me, WearsShirt ? new[] { myBytes.Length, (int)(uint)myId, (int)(uint)(myId >> 32) } : new[] { 0 });
        }

        /// <summary>One line for the console and the log.</summary>
        public string Describe()
        {
            string text = "You wear " + mine + "; drawn shirt: " + (myShirt == null ? "none" : (WearsShirt ? "worn" : "kept, not worn") + " (" + myBytes.Length + " bytes)")
                + (hideOthers ? "; the others' drawings are hidden here" : string.Empty) + ".";
            NetSession session = manager.Session;
            int me = session == null ? -1 : session.LocalPlayerId;
            foreach (KeyValuePair<byte, Outfit> pair in outfits)
            {
                if (pair.Key != me)
                {
                    text += " Player " + pair.Key + ": " + pair.Value + ".";
                }
            }

            foreach (KeyValuePair<byte, ulong> pair in shirtIds)
            {
                if (pair.Value != 0 && pair.Key != me)
                {
                    text += " Player " + pair.Key + "'s shirt " + SharedFile.Name(pair.Value).Substring(0, 6) + (share != null && share.Has(pair.Value) ? " is here." : share != null && share.HasFailed(pair.Value) ? " was given up on." : " is on its way.");
                }
            }

            return text;
        }

        private void OnStateWanted(string key, int[] values)
        {
            byte player;
            if (key.StartsWith(WearPrefix, StringComparison.Ordinal) && Player(key, WearPrefix, out player))
            {
                outfits[player] = Outfit.FromValues(values);
                Serial++;
                return;
            }

            if (!key.StartsWith(ShirtPrefix, StringComparison.Ordinal) || !Player(key, ShirtPrefix, out player))
            {
                return;
            }

            ulong id = values.Length >= 3 ? (uint)values[1] | ((ulong)(uint)values[2] << 32) : 0;
            int size = values.Length >= 3 ? values[0] : 0;
            if (size <= 0 || size > ShirtCodec.MaxBytes)
            {
                id = 0;
            }

            shirtIds[player] = id;
            shirtSizes[player] = size;
            Serial++;
            Forget();
            NetSession session = manager.Session;
            if (id == 0 || share == null || session == null || player == session.LocalPlayerId)
            {
                return;
            }

            // Kept from an earlier session: no need to fetch it. The host fetches even when it hides them: the others need it.
            if (!share.Has(id))
            {
                byte[] kept = ReadCached(id, size);
                if (kept != null)
                {
                    share.Keep(kept);
                }
            }

            if (!share.Has(id) && (!hideOthers || manager.Mode == NetworkMode.Host))
            {
                share.Need(player, id, size);
            }
        }

        private void OnArrived(ulong id)
        {
            Serial++;
            byte[] bytes = share == null ? null : share.Get(id);
            if (bytes == null || string.IsNullOrEmpty(folder))
            {
                return;
            }

            try
            {
                string cache = Path.Combine(folder, CacheFolderName);
                Directory.CreateDirectory(cache);
                File.WriteAllBytes(Path.Combine(cache, SharedFile.Name(id) + ".ssshirt"), bytes);
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "A shirt that arrived could not be kept for later: " + exception.Message);
            }
        }

        // The drawings no one wears any more go (each is half a megabyte decoded).
        private void Forget()
        {
            if (decoded.Count == 0)
            {
                return;
            }

            var gone = new List<ulong>();
            foreach (ulong id in decoded.Keys)
            {
                if (!shirtIds.ContainsValue(id))
                {
                    gone.Add(id);
                }
            }

            for (int i = 0; i < gone.Count; i++)
            {
                decoded.Remove(gone[i]);
            }
        }

        private ShirtCanvas Decoded(ulong id)
        {
            ShirtCanvas canvas;
            if (decoded.TryGetValue(id, out canvas))
            {
                return canvas;
            }

            byte[] bytes = share == null ? null : share.Get(id);
            string problem;
            if (bytes == null || !ShirtCodec.TryDecode(bytes, out canvas, out problem))
            {
                return null;
            }

            decoded[id] = canvas;
            return canvas;
        }

        // A shirt kept from another session, if its bytes are still that shirt.
        private byte[] ReadCached(ulong id, int size)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return null;
            }

            try
            {
                string path = Path.Combine(Path.Combine(folder, CacheFolderName), SharedFile.Name(id) + ".ssshirt");
                if (!File.Exists(path) || new FileInfo(path).Length != size)
                {
                    return null;
                }

                byte[] bytes = File.ReadAllBytes(path);
                return Fnv1a.Hash64(bytes) == id ? bytes : null;
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "A kept shirt could not be read: " + exception.Message);
                return null;
            }
        }

        private static bool Player(string key, string prefix, out byte player)
        {
            return byte.TryParse(key.Substring(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out player);
        }

        private void LoadOutfit()
        {
            try
            {
                string path = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, OutfitFile);
                if (path == null || !File.Exists(path))
                {
                    return;
                }

                int head = Outfit.Own;
                int face = Outfit.Own;
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] parts = line.Split(new[] { '=' }, 2);
                    if (parts.Length != 2)
                    {
                        continue;
                    }

                    string name = parts[0].Trim();
                    if (name == "head")
                    {
                        head = Math.Max(Outfit.Own, OutfitCatalog.Parse(parts[1], OutfitSlot.Head));
                    }
                    else if (name == "face")
                    {
                        face = Math.Max(Outfit.Own, OutfitCatalog.Parse(parts[1], OutfitSlot.Face));
                    }
                    else if (name == "shirt")
                    {
                        wearShirt = parts[1].Trim() == "on";
                    }
                }

                mine = new Outfit(head, face);
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Could not read what the player wears: " + exception.Message);
            }
        }

        private void SaveOutfit()
        {
            try
            {
                if (!string.IsNullOrEmpty(folder))
                {
                    File.WriteAllText(
                        Path.Combine(folder, OutfitFile),
                        "head=" + OutfitCatalog.Key(mine.Head) + "\r\nface=" + OutfitCatalog.Key(mine.Face) + "\r\nshirt=" + (wearShirt ? "on" : "off") + "\r\n");
                }
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Could not keep what the player wears: " + exception.Message);
            }
        }

        private void LoadShirt()
        {
            try
            {
                string path = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, ShirtFile);
                if (path == null || !File.Exists(path) || new FileInfo(path).Length > ShirtCodec.MaxBytes)
                {
                    return;
                }

                byte[] bytes = File.ReadAllBytes(path);
                ShirtCanvas canvas;
                string problem;
                if (!ShirtCodec.TryDecode(bytes, out canvas, out problem))
                {
                    log.Warning(LogCategory.Player, "The kept shirt '" + path + "' could not be read: " + problem + ".");
                    return;
                }

                myShirt = canvas;
                myBytes = bytes;
                myId = Fnv1a.Hash64(bytes);
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Could not read the player's drawn shirt: " + exception.Message);
            }
        }

        private void SaveShirt()
        {
            SaveOutfit();
            try
            {
                if (string.IsNullOrEmpty(folder))
                {
                    return;
                }

                string path = Path.Combine(folder, ShirtFile);
                if (myBytes == null)
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }

                    return;
                }

                File.WriteAllBytes(path, myBytes);
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Could not keep the player's drawn shirt: " + exception.Message);
            }
        }
    }
}
