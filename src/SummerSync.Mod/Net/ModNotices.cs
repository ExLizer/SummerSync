using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Mods;
using SummerSync.Core.Net;
using SummerSync.Unity.Players;
using UnityEngine;

namespace SummerSync.Unity.Net
{
    /// <summary>
    /// The mods of this game against the other players', said where a player looks: the lobby's box in the main menu, a
    /// line of the chat on entering the world, the log, and the bug report. A guest is told how its mods differ from the
    /// host's, the host how each guest's differ from its own. It only warns: what another mod makes, or loads from its own
    /// save, exists only in the game that has that mod, and that is the usual reason for a part, an item or a vehicle one
    /// player has and the other does not. Two lists that are the same say nothing but a line of the log.
    ///
    /// One kind of mod has a notice of its own, whether the lists differ or not: another optimizer (MOP - Revival, MOP)
    /// in any game of the session, said by name with whose game has it (<see cref="OtherOptimizers"/>); and so is another
    /// multiplayer mod (Our Summer Car, MSCMP: <see cref="OtherMultiplayer"/>), which is also said in the log without a session.
    ///
    /// This game's list is what the mod loader has loaded and switched on, without the loader's own mods, this mod and its
    /// development aids. Static: a session outlives the mod's instances, which the loader makes again at every main menu.
    /// </summary>
    internal static class ModNotices
    {
        // How long after the world is there the chat says it: its lines fade, and a loading screen would hide them.
        private const float WorldSeconds = 3f;

        private static readonly Color NoticeColor = new Color(1f, 0.78f, 0.35f);

        // This mod and the aids that ship with its development builds: every player of a session has the first, and the
        // others make nothing in the world.
        private static readonly string[] Own = { "SummerSync", "SummerSyncBridge", "SummerSyncDumper" };

        private static readonly Color OptimizerColor = new Color(1f, 0.55f, 0.35f);

        private static readonly Dictionary<byte, PeerMods> unsaid = new Dictionary<byte, PeerMods>();

        // The other players whose game has another optimizer, not yet said in the chat; and this game's own.
        private static readonly Dictionary<byte, PeerMods> optimizersUnsaid = new Dictionary<byte, PeerMods>();
        private static IList<ModEntry> localSeen;
        private static ModEntry localOptimizer;
        private static bool localOptimizerUnsaid;
        private static IList<ModEntry> lobbyTextLocal;
        private static readonly List<PeerMods> arrived = new List<PeerMods>();
        private static readonly Dictionary<string, string> declaredToo = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly List<string> undeclared = new List<string>();
        private static ModListReplication session;
        private static float worldSince = -1f;
        private static ModListReplication lobbyTextOf;
        private static int lobbyTextFor = -1;
        private static bool lobbyTextSpanish;
        private static string lobbyText;
        private static bool ownChecked;

        // What a session is told of first in a list of mods: another optimizer, or else another multiplayer mod.
        private static ModEntry Conflicting(IList<ModEntry> mods)
        {
            return OtherOptimizers.Find(mods) ?? OtherMultiplayer.Find(mods);
        }

        private static string NoticeOf(ModEntry mod, OptimizerOwner owner, string name, bool spanish)
        {
            return OtherMultiplayer.Is(mod) ? OtherMultiplayer.SessionNotice(mod, owner, name, spanish) : OtherOptimizers.SessionNotice(mod, owner, name, spanish);
        }

        private static string LogOf(ModEntry mod, string who)
        {
            return OtherMultiplayer.Is(mod) ? OtherMultiplayer.SessionLog(mod, who) : OtherOptimizers.SessionLog(mod, who);
        }

        /// <summary>The mods this game tells a session it has.</summary>
        public static List<ModEntry> Declared()
        {
            var mods = new List<ModEntry>();
            List<Mod> loaded = ModLoader.LoadedMods;
            if (loaded != null)
            {
                for (int i = 0; i < loaded.Count; i++)
                {
                    try
                    {
                        Mod mod = loaded[i];
                        if (mod == null || mod.isDisabled)
                        {
                            continue;
                        }

                        string id = mod.ID ?? string.Empty;
                        if (id.Length == 0 || id.StartsWith("MSCLoader_", StringComparison.Ordinal) || Array.IndexOf(Own, id) >= 0 || undeclared.Contains(id))
                        {
                            continue;
                        }

                        string version;
                        mods.Add(new ModEntry(id, mod.Name, declaredToo.TryGetValue(id, out version) ? version : mod.Version));
                    }
                    catch (Exception)
                    {
                        // A mod whose own name or version throws: left out, the rest of the list stands.
                    }
                }
            }

            // The developers' test aid: mods this game says it has without having them.
            foreach (KeyValuePair<string, string> pair in declaredToo)
            {
                if (!mods.Exists(mod => mod.Id == pair.Key))
                {
                    mods.Add(new ModEntry(pair.Key, pair.Key, pair.Value));
                }
            }

            bool cut;
            return ModList.Normalize(mods, out cut);
        }

        /// <summary>Call every frame after the network's update. <paramref name="inWorld"/>: the player is in the world.</summary>
        public static void Update(NetworkManager manager, Logger log, bool inWorld)
        {
            ModListReplication mods = manager.Mods;
            if (!ReferenceEquals(mods, session))
            {
                session = mods;
                unsaid.Clear();
                optimizersUnsaid.Clear();
                localSeen = null;
                localOptimizer = null;
                localOptimizerUnsaid = false;
            }

            worldSince = inWorld ? (worldSince < 0f ? Time.realtimeSinceStartup : worldSince) : -1f;

            // Another multiplayer mod does its harm without a session too: said in the log once, for whoever reads it later.
            if (!ownChecked)
            {
                ownChecked = true;
                ModEntry other = OtherMultiplayer.Find(Declared());
                if (other != null)
                {
                    log.Warning(LogCategory.Net, OtherMultiplayer.SessionLog(other, "this game"));
                }
            }

            if (mods == null)
            {
                return;
            }

            // This game's own list, when the session starts and whenever it changes: another optimizer in it is said once.
            if (!ReferenceEquals(mods.Local, localSeen))
            {
                localSeen = mods.Local;
                ModEntry found = Conflicting(localSeen);
                if (found != null && (localOptimizer == null || localOptimizer.Id != found.Id))
                {
                    log.Warning(LogCategory.Net, LogOf(found, "this game"));
                    localOptimizerUnsaid = true;
                }

                localOptimizer = found;
                localOptimizerUnsaid &= found != null;
            }

            arrived.Clear();
            if (mods.Take(arrived) > 0)
            {
                for (int i = 0; i < arrived.Count; i++)
                {
                    PeerMods peer = arrived[i];
                    Log(log, peer);
                    ModEntry theirs = Conflicting(peer.Mods);
                    if (theirs != null)
                    {
                        log.Warning(LogCategory.Net, LogOf(theirs, Who(peer)));
                        optimizersUnsaid[peer.PlayerId] = peer;
                    }
                    else
                    {
                        optimizersUnsaid.Remove(peer.PlayerId);
                    }

                    if (peer.Comparison.IsSame)
                    {
                        unsaid.Remove(peer.PlayerId);
                    }
                    else
                    {
                        unsaid[peer.PlayerId] = peer;
                    }
                }
            }

            if (unsaid.Count == 0 && optimizersUnsaid.Count == 0 && !localOptimizerUnsaid)
            {
                return;
            }

            // Someone who left before it was said.
            arrived.Clear();
            arrived.AddRange(unsaid.Values);
            arrived.AddRange(optimizersUnsaid.Values);
            for (int i = 0; i < arrived.Count; i++)
            {
                if (!ReferenceEquals(mods.Of(arrived[i].PlayerId), arrived[i]))
                {
                    unsaid.Remove(arrived[i].PlayerId);
                    optimizersUnsaid.Remove(arrived[i].PlayerId);
                }
            }

            if (worldSince < 0f || Time.realtimeSinceStartup - worldSince < WorldSeconds)
            {
                return;
            }

            // The optimizers first: what they do to a session is worse than a part that is missing.
            if (localOptimizerUnsaid)
            {
                ChatBox.Notice(NoticeOf(localOptimizer, OptimizerOwner.Local, null, Texts.Spanish), OptimizerColor);
                localOptimizerUnsaid = false;
            }

            foreach (PeerMods peer in optimizersUnsaid.Values)
            {
                ChatBox.Notice(NoticeOf(Conflicting(peer.Mods), OwnerOf(peer), peer.Name, Texts.Spanish), OptimizerColor);
            }

            optimizersUnsaid.Clear();
            foreach (PeerMods peer in unsaid.Values)
            {
                ChatBox.Notice(ModListText.Summary(peer.Comparison, peer.Name, peer.PlayerId == Protocol.HostPlayerId, Texts.Spanish), NoticeColor);
            }

            unsaid.Clear();
        }

        /// <summary>
        /// What the lobby's box says of the mods, in the player's language: each difference and, once, what it can do.
        /// Null when there is nothing to say.
        /// </summary>
        public static string LobbyText(NetworkManager manager)
        {
            ModListReplication mods = manager.Mods;
            int changes = mods == null ? 0 : mods.Changes;
            IList<ModEntry> local = mods == null ? null : mods.Local;
            if (ReferenceEquals(lobbyTextOf, mods) && lobbyTextFor == changes && lobbyTextSpanish == Texts.Spanish && ReferenceEquals(lobbyTextLocal, local))
            {
                return lobbyText;
            }

            lobbyTextOf = mods;
            lobbyTextFor = changes;
            lobbyTextSpanish = Texts.Spanish;
            lobbyTextLocal = local;
            lobbyText = null;
            if (mods == null)
            {
                return null;
            }

            var text = new StringBuilder();
            IList<PeerMods> peers = mods.Peers;

            // Another optimizer in any game of the session, by name, before the lists: said even when the lists are the same.
            ModEntry own = Conflicting(local);
            if (own != null)
            {
                text.Append(NoticeOf(own, OptimizerOwner.Local, null, Texts.Spanish)).Append('\n');
            }

            for (int i = 0; i < peers.Count; i++)
            {
                ModEntry theirs = Conflicting(peers[i].Mods);
                if (theirs != null)
                {
                    text.Append(NoticeOf(theirs, OwnerOf(peers[i]), peers[i].Name, Texts.Spanish)).Append('\n');
                }
            }

            int optimizers = text.Length;
            int differing = 0;
            for (int i = 0; i < peers.Count; i++)
            {
                differing += peers[i].Comparison.IsSame ? 0 : 1;
            }

            // A host with several guests whose mods differ: fewer names of each, so that the box stays over the menu.
            bool roomy = differing <= 1;
            for (int i = 0; i < peers.Count; i++)
            {
                List<string> lines = ModListText.Lines(peers[i].Comparison, peers[i].Name, peers[i].PlayerId == Protocol.HostPlayerId, Texts.Spanish, roomy ? ModListText.ShownNames : 2, roomy);
                for (int line = 0; line < lines.Count; line++)
                {
                    text.Append(lines[line]).Append('\n');
                }
            }

            if (text.Length > optimizers)
            {
                lobbyText = text.Append(ModListText.Warning(Texts.Spanish)).ToString();
            }
            else if (optimizers > 0)
            {
                lobbyText = text.ToString(0, optimizers - 1);
            }

            return lobbyText;
        }

        /// <summary>For the bug report's snapshot: this game's mods, and how each known player's compare.</summary>
        public static void AppendSnapshot(StringBuilder text, NetworkManager manager)
        {
            List<ModEntry> own = Declared();
            text.Append("Mods (the mod loader's, loaded and on, besides SummerSync): ").Append(own.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            for (int i = 0; i < own.Count; i++)
            {
                text.Append("  ").Append(own[i].Shown).Append(' ').Append(own[i].Version).Append(" [").Append(own[i].Id).Append("]\n");
            }

            ModEntry optimizer = Conflicting(own);
            if (optimizer != null)
            {
                text.Append("  ").Append(LogOf(optimizer, "this game")).Append('\n');
            }

            ModListReplication mods = manager.Mods;
            if (mods == null)
            {
                text.Append("  No session: compared with nobody.\n");
                return;
            }

            IList<PeerMods> peers = mods.Peers;
            if (peers.Count == 0)
            {
                text.Append("  No other player's mods are known here").Append(manager.Mode == NetworkMode.Client ? " (the host's list has not come)" : string.Empty).Append(".\n");
            }

            for (int i = 0; i < peers.Count; i++)
            {
                text.Append("  Compared: ").Append(ModListText.Full(peers[i].Comparison, Who(peers[i]))).Append(peers[i].Cut ? " (their list was cut)" : string.Empty).Append(".\n");
                optimizer = Conflicting(peers[i].Mods);
                if (optimizer != null)
                {
                    text.Append("  ").Append(LogOf(optimizer, Who(peers[i]))).Append('\n');
                }
            }
        }

        /// <summary>
        /// The "ss mods" console command: this game's mods and how the other players' compare. In the developers' build,
        /// test aids: "declare &lt;id&gt; [version]" says this game has that mod, or has it in that version; "hide &lt;id&gt;"
        /// leaves one out; "reset" undoes both.
        /// </summary>
        public static string Command(NetworkManager manager, string[] args)
        {
            string verb = args.Length > 1 ? args[1].ToLowerInvariant() : string.Empty;
            if (verb == "declare" || verb == "hide" || verb == "reset")
            {
                if (!Edition.Developer)
                {
                    return "Only the developers' build can say it has other mods than it has.";
                }

                if (verb == "reset")
                {
                    declaredToo.Clear();
                    undeclared.Clear();
                }
                else if (args.Length < 3)
                {
                    return "ss mods " + verb + " <id>" + (verb == "declare" ? " [version]" : string.Empty);
                }
                else if (verb == "declare")
                {
                    undeclared.Remove(args[2]);
                    declaredToo[args[2]] = args.Length > 3 ? string.Join(" ", args, 3, args.Length - 3) : "1.0";
                }
                else
                {
                    declaredToo.Remove(args[2]);
                    if (!undeclared.Contains(args[2]))
                    {
                        undeclared.Add(args[2]);
                    }
                }

                List<ModEntry> now = Declared();
                manager.LocalMods = now;
                if (manager.Mods != null)
                {
                    manager.Mods.SetLocal(now);
                }
            }
            else if (verb.Length > 0)
            {
                return "ss mods [declare <id> [version]|hide <id>|reset]";
            }

            List<ModEntry> own = Declared();
            var text = new StringBuilder();
            text.Append("Mods: this game has ").Append(own.Count.ToString(CultureInfo.InvariantCulture)).Append(" besides SummerSync: ").Append(ModListText.Describe(own)).Append('.');
            ModEntry optimizer = Conflicting(own);
            if (optimizer != null)
            {
                text.Append("\n ").Append(LogOf(optimizer, "this game"));
            }

            ModListReplication mods = manager.Mods;
            if (mods == null)
            {
                return text.Append(" No session: compared with nobody.").ToString();
            }

            IList<PeerMods> peers = mods.Peers;
            if (peers.Count == 0)
            {
                text.Append(" No other player's mods are known here.");
            }

            for (int i = 0; i < peers.Count; i++)
            {
                text.Append("\n Compared: ").Append(ModListText.Full(peers[i].Comparison, Who(peers[i]))).Append('.');
                ModEntry theirs = Conflicting(peers[i].Mods);
                if (theirs != null)
                {
                    text.Append("\n ").Append(LogOf(theirs, Who(peers[i])));
                }
            }

            return text.ToString();
        }

        private static void Log(Logger log, PeerMods peer)
        {
            // Two lists that are the same take one line; two that differ, the differences and both lists whole.
            string who = Who(peer);
            if (peer.Comparison.IsSame)
            {
                log.Info(LogCategory.Net, "Mods: " + ModListText.Full(peer.Comparison, who) + ".");
                return;
            }

            log.Warning(LogCategory.Net, "Mods: " + ModListText.Full(peer.Comparison, who) + ". " + ModListText.Warning(false));
            IList<ModEntry> own = session == null ? null : session.Local;
            log.Info(LogCategory.Net, "Mods: this game has " + (own == null ? 0 : own.Count).ToString(CultureInfo.InvariantCulture) + ": " + ModListText.Describe(own) + "; " + who + " has "
                + peer.Mods.Count.ToString(CultureInfo.InvariantCulture) + (peer.Cut ? " (the first of more)" : string.Empty) + ": " + ModListText.Describe(peer.Mods) + ".");
        }

        private static OptimizerOwner OwnerOf(PeerMods peer)
        {
            return peer.PlayerId == Protocol.HostPlayerId ? OptimizerOwner.Host : OptimizerOwner.Guest;
        }

        private static string Who(PeerMods peer)
        {
            return peer.PlayerId == Protocol.HostPlayerId ? "the host" : "player " + peer.PlayerId.ToString(CultureInfo.InvariantCulture) + " '" + peer.Name + "'";
        }
    }
}
