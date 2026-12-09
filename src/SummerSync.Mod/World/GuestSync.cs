using System;
using System.Collections.Generic;
using System.IO;
using HutongGames.PlayMaker;
using MSCLoader;
using Steamworks;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.World;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// What is a guest's own in the host's world, kept by the host with its save (Fase 8, docs/DECISIONS.md): its needs,
    /// how drunk it is and its hangover, what it carries of its own (cigarettes) and where it stands (<see cref="GuestNeeds"/>).
    /// A guest says it every few seconds; the host writes everyone's last word to "guests.txt" in the mod's folder of the
    /// world it plays (<see cref="SaveWorlds"/>) when its game saves (the bills' "Save game", which every SAVEGAME reaches),
    /// and reads it as soon as it hosts, in the main menu too: a guest can go into the world before the host does, and the
    /// host answers only once it has read it. A guest that comes into a copy of the host's world starts as the save's player
    /// (the host's), and takes up what the host's save has of it; one the save has nothing of starts as a new game's player.
    /// The keys are everyone's (data/jobs/keys.json, <see cref="JobSync"/>): a guest's saved ones are not taken up.
    ///
    /// What is assumed about the game (dump of 2026-10-15, docs/GAME_NOTES.md "Las necesidades de cada jugador"): the
    /// player's needs, rates and weight are global floats and its cigarettes a global int; how drunk it is is the global
    /// "PlayerDrunkAdjusted" (the global "PlayerDrunk" is worked out from it every frame); the hangover is two variables of
    /// "FPSCamera :: Hangover", whose "State 3" is where the game decides, after loading, whether the player shakes.
    /// </summary>
    internal sealed class GuestSync
    {
        private const string SavePath = "/Systems/ElectricityBills";
        private const string SaveMachine = "Data";
        private const string SaveState = "Save game";
        private const string VehicleGlobal = "PlayerCurrentVehicle";
        private const double FirstLookSeconds = 4.0;
        private const double ReportSeconds = 10.0;
        private const LogCategory Category = LogCategory.Player;

        private const string CameraPath = "Pivot/AnimPivot/Camera/FPSCamera/FPSCamera";
        private const string HangoverMachine = "Hangover";
        private const string HangoverStrength = "HangoverStrenght";
        private const string HangoverLeft = "TimeLeft";
        private const string HangoverIdle = "State 1";
        private const string HangoverStart = "Calculate strenght";
        private const string HangoverEvent = "SUMMERSYNC HANGOVER";

        // Above this much left the game shakes the player after loading ("Hangover :: State 3").
        private const float HangoverShakes = 10f;

        private static readonly HashSet<int> Hooked = new HashSet<int>();
        private static GuestSync active;

        /// <summary>
        /// Whether this player is what it is in this world: always on the host and in a world of its own; a guest in the
        /// host's world once it has taken up what the host's save has of it (until then it is the save's player, the host).
        /// </summary>
        public static bool Settled { get; private set; }

        // A guest that died without permanent death comes back at home when it is next in the host's world, whatever
        // the host's save says of it. Lives with the process, as the main menu makes the mod anew.
        private static bool comesBack;

        // The needs the game sets a player who comes back from a death to (Systems/Death, "Mute audio"), with urine and
        // dirtiness at nothing as at the start. The place is home (DeathSync.PutAtHome).
        private const string DiedValue = "Died";
        private static readonly string[] ComeBackNeeds = { "PlayerFatigue", "PlayerHunger", "PlayerThirst", "PlayerStress", "PlayerDrunk", "PlayerDrunkAdjusted", "PlayerUrine", "PlayerDirtiness" };
        private static readonly float[] ComeBackValues = { 10f, 12f, 8f, 0f, 0f, 0f, 0f, 0f };

        private readonly Logger log;
        private readonly NetworkManager manager;
        private GuestReplication current;
        private Transform player;
        private bool host;
        private bool started;
        private bool asked;
        private bool restored;
        private double startAt;
        private double nextReport;
        private GuestRecord lastOnFoot;
        private GuestRecord wanted;
        private bool restoreHeard;

        // The host: the session whose replication has the book read, and from where.
        private GuestReplication bookFor;
        private string bookFrom;

        // The save's folder of things the book was last looked for under: the same folder is the same book.
        private string bookInfo;

        public GuestSync(Logger log, NetworkManager manager)
        {
            this.log = log;
            this.manager = manager;
        }

        /// <summary>Once per frame, in the menu too. <paramref name="localPlayer"/> is the player's root object, or null without a world.</summary>
        public void LateUpdate(double now, Transform localPlayer)
        {
            if (manager.Mode == NetworkMode.Host)
            {
                KeepBook(manager.Guests, localPlayer != null);
            }

            GuestReplication guests = localPlayer == null ? null : manager.Guests;
            if (guests != current)
            {
                if (current != null)
                {
                    current.RestoreWanted -= OnRestoreWanted;
                }

                current = guests;
                player = localPlayer;
                host = manager.Mode == NetworkMode.Host;
                Settled = false;
                started = false;
                asked = false;
                restored = false;
                restoreHeard = false;
                wanted = null;
                lastOnFoot = null;
                startAt = now + FirstLookSeconds;
                active = current == null ? null : this;
                if (current != null)
                {
                    current.RestoreWanted += OnRestoreWanted;
                }
            }

            if (current == null || now < startAt || manager.Session == null || manager.Session.State != SessionState.Connected)
            {
                return;
            }

            if (!started)
            {
                started = true;
                if (host)
                {
                    HookSave();
                }
            }

            if (host)
            {
                Settled = true;
                return;
            }

            if (!HostWorld.PlaysHostWorld)
            {
                // Its own world: what it is there is its own save's.
                Settled = true;
                return;
            }

            if (!asked)
            {
                asked = true;
                current.Report(Read(), true);
                return;
            }

            if (restoreHeard && !restored)
            {
                restored = true;
                Apply(wanted);
                Settled = true;
            }

            if (restored && now >= nextReport)
            {
                nextReport = now + ReportSeconds;
                current.Report(Read(), false);
            }
        }

        /// <summary>
        /// The local player died. A guest in the host's world tells the host at once: to come back at home
        /// (<paramref name="comingBack"/>), or, with permanent death, that what the host keeps of it is over; it then
        /// starts as a new player.
        /// </summary>
        public static void LocalPlayerDied(bool comingBack)
        {
            GuestSync sync = active;
            if (sync == null || sync.host || !HostWorld.PlaysHostWorld || sync.current == null)
            {
                return;
            }

            comesBack = comingBack;
            GuestRecord record = sync.Read();
            record.Values[DiedValue] = comingBack ? 1f : 2f;
            sync.current.Report(record, false);
            sync.log.Info(Category, comingBack
                ? "Guests: told the host this player died, and comes back at home."
                : "Guests: told the host this player died for good; next time it starts as a new player.");
        }

        private void OnRestoreWanted(GuestRecord record)
        {
            wanted = record;
            restoreHeard = true;
        }

        // What this player is now. In a vehicle, the place is the last one on foot: put back there it is not inside a car.
        private GuestRecord Read()
        {
            var record = new GuestRecord { Key = KeyOfThisPlayer(), Name = LocalName() };
            FsmVariables globals = FsmVariables.GlobalVariables;
            for (int i = 0; i < GuestNeeds.Globals.Length; i++)
            {
                string name = GuestNeeds.Globals[i];
                FsmFloat number = globals.FindFsmFloat(name);
                if (number != null)
                {
                    record.Values[name] = number.Value;
                    continue;
                }

                FsmInt whole = globals.FindFsmInt(name);
                if (whole != null)
                {
                    record.Values[name] = whole.Value;
                }
            }

            PlayMakerFSM hangover = Hangover();
            FsmFloat strength = hangover == null ? null : hangover.FsmVariables.FindFsmFloat(HangoverStrength);
            FsmFloat left = hangover == null ? null : hangover.FsmVariables.FindFsmFloat(HangoverLeft);
            if (strength != null && left != null)
            {
                record.Values[GuestNeeds.HangoverStrength] = strength.Value;
                record.Values[GuestNeeds.HangoverLeft] = left.Value;
            }

            // What it is wanted for is its own too (WantedSync).
            WantedSync.ReadInto(record.Values);
            FsmString vehicle = globals.FindFsmString(VehicleGlobal);
            bool onFoot = vehicle == null || string.IsNullOrEmpty(vehicle.Value);
            if (onFoot && player != null)
            {
                record.HasPlace = true;
                record.X = player.position.x;
                record.Y = player.position.y;
                record.Z = player.position.z;
                record.Yaw = player.eulerAngles.y;
                lastOnFoot = record;
            }
            else if (lastOnFoot != null)
            {
                record.HasPlace = true;
                record.X = lastOnFoot.X;
                record.Y = lastOnFoot.Y;
                record.Z = lastOnFoot.Z;
                record.Yaw = lastOnFoot.Yaw;
            }

            return record;
        }

        // A guest: what the host's save has of it, taken up; and back at home if it died since.
        private void Apply(GuestRecord record)
        {
            float died;
            if (record != null && record.Values.TryGetValue(DiedValue, out died) && died >= 2f)
            {
                int reset = SetOwn(GuestNeeds.NewPlayer());
                log.Info(Category, "Guests: this player died for good last time; it starts as a new game's player (" + reset + " value(s)), where the save's player is.");
                comesBack = false;
                WantedSync.ApplyGuest(null, log);
                return;
            }

            bool backFromDeath = comesBack || (record != null && record.Values.TryGetValue(DiedValue, out died) && died >= 1f);
            comesBack = false;
            if (record == null)
            {
                // Its first time in this world: not the host's needs and drink, which the save's player has.
                int reset = SetOwn(GuestNeeds.NewPlayer());
                log.Info(Category, "Guests: the host's save has nothing of this player yet; it starts as a new game's player (" + reset + " value(s)), where the save's player is.");
                WantedSync.ApplyGuest(null, log);
                if (backFromDeath)
                {
                    ComeBack();
                }

                return;
            }

            ApplyRecord(record);
            WantedSync.ApplyGuest(record.Values, log);
            if (backFromDeath)
            {
                ComeBack();
            }
        }

        // As the mod puts back a player who died without permanent death: at home, with the needs the game sets.
        private void ComeBack()
        {
            FsmVariables globals = FsmVariables.GlobalVariables;
            for (int i = 0; i < ComeBackNeeds.Length; i++)
            {
                FsmFloat need = globals.FindFsmFloat(ComeBackNeeds[i]);
                if (need != null)
                {
                    need.Value = ComeBackValues[i];
                }
            }

            if (player != null)
            {
                DeathSync.PutAtHome(player);
            }

            log.Info(Category, "Guests: this player died last time, and comes back at home, where a new game starts, with the needs the game gives a dead player.");
        }

        private void ApplyRecord(GuestRecord record)
        {
            int set = SetOwn(GuestNeeds.TakenUp(record.Values));
            FsmVariables globals = FsmVariables.GlobalVariables;
            bool moved = false;
            FsmString vehicle = globals.FindFsmString(VehicleGlobal);
            if (record.HasPlace && player != null && (vehicle == null || string.IsNullOrEmpty(vehicle.Value)))
            {
                // A character controller that is on keeps its own idea of where it is for a frame.
                CharacterController controller = player.GetComponent<CharacterController>();
                bool wasOn = controller != null && controller.enabled;
                if (wasOn)
                {
                    controller.enabled = false;
                }

                player.position = new Vector3(record.X, record.Y, record.Z);
                player.rotation = Quaternion.Euler(0f, record.Yaw, 0f);
                if (wasOn)
                {
                    controller.enabled = true;
                }

                moved = true;
            }

            log.Info(
                Category,
                "Guests: this player takes up what the host's save has of it: " + set + " value(s) (needs, drink, hangover, cigarettes)"
                + (moved ? ", at (" + record.X.ToString("0.0") + ", " + record.Y.ToString("0.0") + ", " + record.Z.ToString("0.0") + ")" : string.Empty) + ".");
        }

        // The player's own values into the game: the globals, the drink the game shows worked out the game's way, and the
        // hangover. How many were set.
        private int SetOwn(Dictionary<string, float> values)
        {
            FsmVariables globals = FsmVariables.GlobalVariables;
            int set = 0;
            for (int i = 0; i < GuestNeeds.Globals.Length; i++)
            {
                string name = GuestNeeds.Globals[i];
                float value;
                if (!values.TryGetValue(name, out value))
                {
                    continue;
                }

                FsmFloat number = globals.FindFsmFloat(name);
                if (number != null)
                {
                    number.Value = value;
                    set++;
                    continue;
                }

                FsmInt whole = globals.FindFsmInt(name);
                if (whole != null)
                {
                    whole.Value = Mathf.RoundToInt(value);
                    set++;
                }
            }

            // "Drunk Mode" works it out again every frame; set here, it is right from this frame on.
            FsmFloat shown = globals.FindFsmFloat(GuestNeeds.DerivedDrunk);
            if (shown != null)
            {
                shown.Value = GuestNeeds.DrunkShown(values);
            }

            float strength;
            float left;
            if (values.TryGetValue(GuestNeeds.HangoverStrength, out strength) && values.TryGetValue(GuestNeeds.HangoverLeft, out left) && SetHangover(strength, left))
            {
                set += 2;
            }

            return set;
        }

        // The hangover as the game would have loaded it: its two numbers, and the shaking started (or its strength worked out
        // again) where the game's way after loading would have it shake. A shaking that has nothing left stops by itself.
        private bool SetHangover(float strength, float left)
        {
            PlayMakerFSM machine = Hangover();
            FsmFloat strengthVar = machine == null ? null : machine.FsmVariables.FindFsmFloat(HangoverStrength);
            FsmFloat leftVar = machine == null ? null : machine.FsmVariables.FindFsmFloat(HangoverLeft);
            if (strengthVar == null || leftVar == null)
            {
                return false;
            }

            strengthVar.Value = strength;
            leftVar.Value = left;
            string state = machine.ActiveStateName;
            bool idle = state == HangoverIdle;
            if (left > HangoverShakes || (!idle && left > 0f))
            {
                if (!DoorSync.HasGlobalTransition(machine, HangoverEvent))
                {
                    machine.AddGlobalTransition(HangoverEvent, HangoverStart);
                }

                machine.SendEvent(HangoverEvent);
            }

            return true;
        }

        private PlayMakerFSM Hangover()
        {
            Transform camera = player == null ? null : player.Find(CameraPath);
            return camera == null ? null : DoorSync.FindMachine(camera, HangoverMachine);
        }

        private static string KeyOfThisPlayer()
        {
            try
            {
                return SteamUser.GetSteamID().m_SteamID.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                // Without Steam: the player's name.
                return "name:" + LocalName();
            }
        }

        private static string LocalName()
        {
            NetSession session = ModRuntime.Network.Manager.Session;
            IList<PlayerInfo> players = session == null ? null : session.Players;
            for (int i = 0; players != null && i < players.Count; i++)
            {
                if (players[i].IsLocal)
                {
                    return players[i].Name ?? string.Empty;
                }
            }

            return string.Empty;
        }

        private static string BookPath
        {
            get
            {
                string info = SaveWorlds.CurrentInfo;
                return info == null ? null : Path.Combine(info, SaveWorlds.GuestsFile);
            }
        }

        // The host: its save's guests read once per session, as soon as it is known where they are: in the menu, the world
        // it hosts (again if another is picked before going in); in the world, the one loaded. A world with nowhere to keep
        // them has none, and the guests waiting are told so.
        private void KeepBook(GuestReplication guests, bool inWorld)
        {
            if (guests == null)
            {
                bookFor = null;
                bookFrom = null;
                bookInfo = null;
                return;
            }

            // Every frame, the menu too: nothing is worked out (or made for the collector) until the session or the world
            // hosted changes. Working the path out each frame cost about 5 kB a frame on a host of the game's own save.
            if (guests == bookFor && inWorld)
            {
                return;
            }

            string info = SaveWorlds.CurrentInfo;
            if (guests == bookFor && string.Equals(info, bookInfo, StringComparison.Ordinal))
            {
                return;
            }

            string path = info == null ? null : Path.Combine(info, SaveWorlds.GuestsFile);
            if (path == null && !inWorld)
            {
                return;
            }

            bookFor = guests;
            bookFrom = path;
            bookInfo = info;
            LoadBook(guests, path, inWorld);
        }

        private void LoadBook(GuestReplication guests, string path, bool inWorld)
        {
            string where = inWorld ? "this world's save" : "the save this game hosts";
            if (path == null || !File.Exists(path))
            {
                guests.LoadSaved(new GuestRecord[0]);
                log.Info(Category, "Guests: " + where + " has no guests yet.");
                return;
            }

            try
            {
                List<GuestRecord> records = GuestBook.Read(File.ReadAllText(path));
                guests.LoadSaved(records);
                log.Info(Category, "Guests: " + where + " has " + records.Count + " guest(s).");
            }
            catch (Exception exception)
            {
                guests.LoadSaved(new GuestRecord[0]);
                log.Warning(Category, "Guests: '" + path + "' could not be read; the guests start as new players. " + exception.Message);
            }
        }

        // The host: the guests are saved with the game, when it saves.
        private void HookSave()
        {
            GameObject bills = GameObject.Find(SavePath);
            PlayMakerFSM machine = bills == null ? null : DoorSync.FindMachine(bills.transform, SaveMachine);
            if (machine == null || !DoorSync.HasState(machine, SaveState))
            {
                log.Warning(Category, "Guests: no '" + SavePath + " :: " + SaveMachine + "' with '" + SaveState + "' here; the guests are not saved with the game.");
                return;
            }

            if (Hooked.Add(machine.GetInstanceID()))
            {
                machine.FsmInject(SaveState, Saved, false, 0, false);
            }
        }

        private static void Saved()
        {
            GuestSync sync = active;
            if (sync != null)
            {
                sync.OnSaved();
            }
        }

        private void OnSaved()
        {
            if (!host || current == null)
            {
                return;
            }

            string path = BookPath;
            if (path == null)
            {
                return;
            }

            try
            {
                List<GuestRecord> records = current.Snapshot();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, GuestBook.Write(records));
                log.Info(Category, "Guests: saved with the game: " + records.Count + " guest(s), " + current.LiveCount + " of them here this session.");
            }
            catch (Exception exception)
            {
                log.Warning(Category, "Guests: '" + path + "' could not be written; the guests' needs and places are not saved this time. " + exception.Message);
            }
        }
    }
}
