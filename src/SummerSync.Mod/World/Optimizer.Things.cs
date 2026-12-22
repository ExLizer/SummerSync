using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SummerSync.Core.Net;
using SummerSync.Core.Logging;
using SummerSync.Core.Optimize;
using SummerSync.Unity.Vehicles;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The things the optimizer knows how to put to sleep, kind by kind, with the distances of each. A distance is where a
    /// thing goes to sleep; it wakes a tenth nearer (<see cref="NeedReach.Around"/>), and what wakes a thing wakes it
    /// whole in one frame, so the distances only have to be further than anything a player can see change or reach
    /// before the next look (a quarter of a second for a part of the list, a few seconds for all of it).
    /// </summary>
    internal sealed partial class Optimizer
    {
        // The list is made again this often: things are made and destroyed while the game runs.
        private const double RebuildEvery = 20.0;

        // Buildings and landmarks: only their state machines pause, nothing stops being drawn, so the distance is about
        // what they do, not what is seen. 300 m is past the reach of every zone the game switches them by.
        private const float SceneryAsleepFar = 300f;

        // The same names the measurements used: places away from the house that nobody saves, shares or works at.
        private static readonly string[] SceneryRoots =
        {
            "Buildings", "TrafficSigns", "StreetLights", "TRACKFIELD", "SkijumpHill", "Factory", "WHEAT", "RAILROAD", "AIRPORT", "RAILROAD_TUNNEL",
            "PierDancehall", "PierRiver", "PierStore", "BRIDGE_dirt", "BRIDGE_highway", "RYKIPOHJA", "CABIN", "COTTAGE", "DANCEHALL", "PERAJARVI",
            "SOCCER", "WATERFACILITY", "LakeSmallBottom1", "BirdTower",
        };

        // A parked vehicle sleeps with every player further than this. Nothing of it stops being drawn; the distance is
        // for what a player can do to it (the hand reaches 1 m, a car covers 60 m in the two seconds a whole look takes)
        // and for what its state machines show from afar (lights, a beacon), with room to spare.
        private const float ParkedFar = 150f;

        // How long everything stays awake after a session starts or ends, or a player comes into the world: the time a
        // game takes to catch up with the session (lists, what was made and eaten, the car's assembly).
        private const double HoldForJoin = 90.0;

        private NetSession sessionSeen;
        private int othersSeen = -1;

        /// <summary>The vehicles, for which of them may sleep. Set by the driver.</summary>
        public VehiclePresenter Vehicles { get; set; }

        // What keeps everything awake from now for a while, or null: a session that starts or ends (the vehicles and
        // things are matched and listed then), and a player coming into the world, who catches up with the session.
        private string Holding(out double seconds)
        {
            seconds = HoldForJoin;
            NetworkManager net = manager;
            if (!ReferenceEquals(net.Session, sessionSeen))
            {
                sessionSeen = net.Session;
                othersSeen = -1;
                return net.Session == null ? "the session ended" : "a session started";
            }

            int others = places.Others + places.OthersUnknown;
            bool more = others > othersSeen && othersSeen >= 0;
            othersSeen = others;
            if (more)
            {
                return "a player came into the world";
            }

            if (places.OthersUnknown > 0)
            {
                seconds = HoldAfter;
                return "a player in the world cannot be placed yet";
            }

            return null;
        }

        private void Build(Transform localPlayer)
        {
            BuildScenery();
            BuildParked();
        }

        // Every vehicle the mod knows; the Satsuma in a way of its own.
        private void BuildParked()
        {
            if (Vehicles == null)
            {
                return;
            }

            List<Transform> found = VehicleRoots(true);
            for (int i = 0; i < found.Count; i++)
            {
                if (Knows(found[i]))
                {
                    continue;
                }

                bool satsuma = found[i].name == SatsumaRoot;
                Sleeper sleeper = satsuma
                    ? Add(Kind.Satsuma, found[i].name, found[i], NeedReach.Around(ParkedFar), SleepSatsuma)
                    : Add(Kind.Parked, found[i].name, found[i], NeedReach.Around(ParkedFar), SleepParked);
                sleeper.MaySleep = MayParkedSleep;
                sleeper.ServesOthers = EveryPlayerCounts;
            }
        }

        // A copy of another game's vehicle counts every player too: what a player next to it does to it comes here as
        // news for its state machines, which have to be running to take it.
        private static bool EveryPlayerCounts(Sleeper sleeper)
        {
            return true;
        }

        private bool MayParkedSleep(Sleeper sleeper)
        {
            bool simulated;
            return Vehicles != null && Vehicles.MaySleep(sleeper.Root, out simulated);
        }

        private void SleepParked(Sleeper sleeper)
        {
            bool simulated;
            if (Vehicles == null || !Vehicles.MaySleep(sleeper.Root, out simulated))
            {
                return;
            }

            PauseParked(sleeper);
            if (simulated)
            {
                // Its car physics off and its body held where it stands; a copy is held by whoever follows it already.
                sleeper.Record.Disable(sleeper.Root.GetComponent<CarDynamics>());
                sleeper.Record.Disable(sleeper.Root.GetComponent<Axles>());
                sleeper.Record.Freeze(sleeper.Root.GetComponent<Rigidbody>());
            }
        }

        // The Satsuma sleeps by its physics alone, and only where this game runs it: its car physics off and its body
        // held where it stands. None of its state machines is paused. They are what the assembly, the wear and the
        // numbers of the car are read from and written to all the time, some are paused already by whoever shares the
        // car's luck, and its oil, its battery and its brake fluid go on by the clock with the engine off.
        private void SleepSatsuma(Sleeper sleeper)
        {
            bool simulated;
            if (Vehicles == null || !Vehicles.MaySleep(sleeper.Root, out simulated) || !simulated)
            {
                return;
            }

            sleeper.Record.Disable(sleeper.Root.GetComponent<CarDynamics>());
            sleeper.Record.Disable(sleeper.Root.GetComponent<Axles>());
            sleeper.Record.Freeze(sleeper.Root.GetComponent<Rigidbody>());
        }

        // Of a parked vehicle's machines, the ones that go on by themselves with the engine off (the truck's air leaks
        // away and is saved, an engine cools down, an open valve empties the tank) and the ones the game's options switch
        // on and off whatever the vehicle does: they keep running in a sleeping vehicle. So does the truck's brake valve:
        // a machine switched back on runs after the others in a frame, and this one then read the parking brake's hold
        // on the pedal as a foot on it (seen in the game: "Brake ON" after every wake, and the air let out on the way back).
        private static readonly string[] ParkedKeepRunning = { "Air Pressure", "ActivateBrake", "Cooling", "SpillPump", "SteerLimit", "AutoClutch" };

        // And everything under these: the radio's stations hang from the vehicle whose radio plays and choose the songs
        // for the whole world, and the wasps of a nest go by the hour.
        private static readonly string[] ParkedKeepUnder = { "RadioChannels", "WaspHive" };

        private static void PauseParked(Sleeper sleeper)
        {
            PlayMakerFSM[] machines = sleeper.Root.GetComponentsInChildren<PlayMakerFSM>();
            for (int i = 0; i < machines.Length; i++)
            {
                PlayMakerFSM machine = machines[i];
                if (machine.enabled && System.Array.IndexOf(ParkedKeepRunning, machine.FsmName) < 0 && !Under(machine.transform, sleeper.Root, ParkedKeepUnder))
                {
                    sleeper.Record.Pause(machine);
                }
            }
        }

        // Whether a part hangs, below that root, from something with one of those names (or has one itself).
        private static bool Under(Transform part, Transform root, string[] names)
        {
            for (Transform at = part; at != null && at != root; at = at.parent)
            {
                if (System.Array.IndexOf(names, at.name) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private void BuildScenery()
        {
            for (int i = 0; i < SceneryRoots.Length; i++)
            {
                GameObject root = GameObject.Find(SceneryRoots[i]);
                if (root == null)
                {
                    continue;
                }

                // Each part by itself: a group of buildings spreads over kilometres.
                Transform group = root.transform;
                if (group.childCount == 0)
                {
                    AddScenery(SceneryRoots[i], group);
                }

                for (int c = 0; c < group.childCount; c++)
                {
                    AddScenery(SceneryRoots[i] + "/" + group.GetChild(c).name, group.GetChild(c));
                }
            }
        }

        private void AddScenery(string name, Transform part)
        {
            if (Knows(part) || !HasWaiting(part))
            {
                return;
            }

            // Where it is and how far it reaches, from everything it draws; without anything drawn, its own place.
            Renderer[] renderers = part.GetComponentsInChildren<Renderer>(true);
            Vector3 at = part.position;
            float radius = 0f;
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }

                at = bounds.center;
                radius = bounds.extents.magnitude;
            }

            // A place or a size that is no number (a broken mesh, seen with other mods) says nothing of who is near: that
            // part stays awake. Taken as a distance, it stopped the whole optimizer.
            float sum = at.x + at.y + at.z + radius;
            if (float.IsNaN(sum) || float.IsInfinity(sum))
            {
                log.Info(LogCategory.General, "Optimizer: '" + name + "' has no size or place that is a number in this game: it is left awake.");
                return;
            }

            Sleeper sleeper = Add(Kind.Scenery, name, part, NeedReach.Around(SceneryAsleepFar), PauseWaiting);
            sleeper.Fixed = true;
            sleeper.At = at;
            sleeper.Radius = radius;
        }

        // Of what a building has running, only what does nothing but wait for a player to come near sleeps: the machines
        // that switch its parts by distance and the triggers a player walks into. The rest goes by the clock (street
        // lights, opening hours, bells, a sauna's heat) or is shared (mailboxes), and a paused machine misses its events.
        private static readonly string[] WaitingMachines = { "LOD", "PlayerTrigger" };

        private static bool Waits(PlayMakerFSM machine)
        {
            return System.Array.IndexOf(WaitingMachines, machine.FsmName) >= 0;
        }

        private static bool HasWaiting(Transform part)
        {
            PlayMakerFSM[] machines = part.GetComponentsInChildren<PlayMakerFSM>();
            for (int i = 0; i < machines.Length; i++)
            {
                if (Waits(machines[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void PauseWaiting(Sleeper sleeper)
        {
            PlayMakerFSM[] machines = sleeper.Root.GetComponentsInChildren<PlayMakerFSM>();
            for (int i = 0; i < machines.Length; i++)
            {
                if (Waits(machines[i]))
                {
                    sleeper.Record.Pause(machines[i]);
                }
            }
        }

        // The developers' look at what a root has running: "ss optimize fsms <name>".
        private static string DescribeMachines(string name)
        {
            GameObject root = GameObject.Find(name);
            if (root == null)
            {
                return "No active object named '" + name + "'.";
            }

            PlayMakerFSM[] machines = root.GetComponentsInChildren<PlayMakerFSM>();
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < machines.Length; i++)
            {
                string key = machines[i].FsmName + " in '" + machines[i].ActiveStateName + "'" + (machines[i].enabled ? string.Empty : " (off)");
                int had;
                counts.TryGetValue(key, out had);
                counts[key] = had + 1;
            }

            var text = new StringBuilder(name + ": " + machines.Length.ToString(CultureInfo.InvariantCulture) + " state machine(s) on active objects");
            foreach (KeyValuePair<string, int> pair in counts)
            {
                text.Append("; ").Append(pair.Value.ToString(CultureInfo.InvariantCulture)).Append(" x ").Append(pair.Key);
            }

            return text.ToString();
        }
    }
}
