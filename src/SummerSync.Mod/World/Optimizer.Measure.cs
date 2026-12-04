using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SummerSync.Core.Logging;
using SummerSync.Core.Optimize;
using SummerSync.Core.Vehicles;
using SummerSync.Unity.Vehicles;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The developers' measuring aids of the optimizer: "ss optimize measure" (where a frame's time goes) and
    /// "ss optimize ablate" (the frames with one group of objects switched off, between two stretches with everything on).
    ///
    /// The groups are what a general optimizer for this game switches off, by the objects' names in the game (each is
    /// looked up when asked; one that is not there is said). They are rough on purpose: an upper bound of what a group
    /// costs, found by making it inactive whole. Nothing here is how the optimizer will switch a group off for players:
    /// several of these come back changed (a state machine made inactive starts again from its first state), which is
    /// fine for a test world and not for a game.
    /// </summary>
    internal sealed partial class Optimizer
    {
        /// <summary>The groups "ss optimize ablate" knows.</summary>
        public static readonly string[] Groups = { "none", "traffic", "train", "humans", "scenery", "places", "items", "vehicles", "vehphys", "satsuma", "all" };

        private const double DefaultSeconds = 5.0;
        private const double SettleOn = 2.5;
        private const double SettleOff = 2.0;
        private const string SatsumaRoot = "SATSUMA(557kg, 248)";
        private const string PlayerRoot = "PLAYER";
        private const int PickableLayer = 19;

        // The game's own traffic, its train and the people who walk about: roots of the scene.
        private static readonly string[] Traffic = { "TRAFFIC", "NPC_CARS" };
        private static readonly string[] Train = { "TRAIN" };
        private static readonly string[] Humans = { "HUMANS" };

        // Buildings and landmarks away from the house, by name; each goes off whole when all of it is far, and otherwise
        // its direct children that are.
        private static readonly string[] Scenery =
        {
            "Buildings", "TrafficSigns", "StreetLights", "TRACKFIELD", "SkijumpHill", "Factory", "WHEAT", "RAILROAD", "AIRPORT", "RAILROAD_TUNNEL",
            "PierDancehall", "PierRiver", "PierStore", "BRIDGE_dirt", "BRIDGE_highway", "RYKIPOHJA", "CABIN", "COTTAGE", "DANCEHALL", "PERAJARVI",
            "SOCCER", "WATERFACILITY", "StrawberryField", "LakeSmallBottom1", "machine", "BirdTower", "LogwallLarge",
        };

        private const float SceneryFar = 400f;

        // The places where things happen, and how far from one its insides stop mattering to a player.
        private static readonly string[] Places = { "YARD", "STORE", "REPAIRSHOP", "INSPECTION", "Farm" };
        private static readonly float[] PlacesFar = { 200f, 200f, 250f, 200f, 300f };

        private static readonly NeedReach ItemsReach = NeedReach.Around(75f);
        private static readonly NeedReach VehiclesReach = NeedReach.Around(125f);
        private static readonly NeedReach PhysicsReach = new NeedReach(5f, 5f);
        private const float AtRest = 0.5f;

        private string Measure(string verb, string[] args, Transform localPlayer)
        {
            if (verb == "groups")
            {
                return "Groups: " + string.Join(", ", Groups) + ".";
            }

            if (verb == "restore")
            {
                return off.RestoreAll().ToString(CultureInfo.InvariantCulture) + " thing(s) switched back on.";
            }

            int next = 2;
            string group = null;
            if (verb == "ablate")
            {
                group = args.Length > next ? args[next].ToLowerInvariant() : null;
                next++;
                if (group == null || Array.IndexOf(Groups, group) < 0)
                {
                    return "ss optimize ablate <" + string.Join("|", Groups) + "> [seconds] [label] [hooks]";
                }
            }

            double seconds = DefaultSeconds;
            double parsed;
            if (args.Length > next && double.TryParse(args[next], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                seconds = Math.Max(1.0, Math.Min(120.0, parsed));
                next++;
            }

            bool hooks = false;
            var label = new StringBuilder();
            for (int i = next; i < args.Length; i++)
            {
                if (verb == "ablate" && string.Equals(args[i], "hooks", StringComparison.OrdinalIgnoreCase))
                {
                    hooks = true;
                    continue;
                }

                label.Append(label.Length > 0 ? " " : string.Empty).Append(args[i]);
            }

            Vector3 at = localPlayer.position;
            string about = (group == null ? string.Empty : "group " + group + "; ") + "mode " + manager.Mode + "; player at (" + Format(at.x) + ", " + Format(at.y) + ", " + Format(at.z) + "); "
                + places.Others.ToString(CultureInfo.InvariantCulture) + " other player(s) in the world";
            var windows = new List<FrameProbe.Window>();
            if (group == null)
            {
                windows.Add(new FrameProbe.Window("plain", seconds, false, 0.5, null));
                windows.Add(new FrameProbe.Window("timed", seconds, true, 0.5, null));
            }
            else
            {
                if (state == OptimizerState.On)
                {
                    return "Switching a group off by hand is for measuring against a game with everything on: 'ss optimize off' first.";
                }

                if (off.Count > 0)
                {
                    return "Something is switched off already (" + off.Count.ToString(CultureInfo.InvariantCulture) + "): 'ss optimize restore' first.";
                }

                string name = group;
                windows.Add(new FrameProbe.Window("on", seconds, hooks, 0.5, null));
                windows.Add(new FrameProbe.Window("off", seconds, hooks, SettleOff, () => SwitchOff(name)));
                windows.Add(new FrameProbe.Window("on again", seconds, hooks, SettleOn, () => off.RestoreAll().ToString(CultureInfo.InvariantCulture) + " thing(s) switched back on"));
            }

            return FrameProbe.Start(log, verb, label.Length > 0 ? label.ToString() : (group ?? "frames"), about, windows);
        }

        // Switches a group off through the record, and says what went off and what was not found.
        private string SwitchOff(string group)
        {
            Transform player = FindPlayer();
            if (player != null)
            {
                Vector3 at = player.position;
                places.SetLocal(at.x, at.y, at.z);
            }

            // "none" switches nothing off: what the same three stretches differ by when nothing changed.
            var said = new StringBuilder(group == "none" ? "nothing, to see how much two stretches differ by themselves" : string.Empty);
            int before = off.Count;
            if (group == "traffic" || group == "all")
            {
                Roots(Traffic, said);
            }

            if (group == "train" || group == "all")
            {
                Roots(Train, said);
            }

            if (group == "humans" || group == "all")
            {
                Roots(Humans, said);
            }

            if (group == "scenery" || group == "all")
            {
                FarScenery(said);
            }

            if (group == "places" || group == "all")
            {
                FarPlaces(said);
            }

            if (group == "items" || group == "all")
            {
                FarItems(said);
            }

            if (group == "vehicles" || group == "all")
            {
                FarVehicles(said);
            }

            if (group == "vehphys" || group == "all")
            {
                VehiclePhysics(said);
            }

            if (group == "satsuma" || group == "all")
            {
                FarSatsuma(said);
            }

            string text = (off.Count - before).ToString(CultureInfo.InvariantCulture) + " thing(s) switched off: " + said;
            log.Info(LogCategory.General, "Optimize: ablate " + group + ": " + text);
            return text;
        }

        private static Transform FindPlayer()
        {
            GameObject player = GameObject.Find("/" + PlayerRoot);
            return player == null ? null : player.transform;
        }

        private void Roots(string[] names, StringBuilder said)
        {
            for (int i = 0; i < names.Length; i++)
            {
                GameObject root = GameObject.Find("/" + names[i]);
                if (root == null)
                {
                    root = GameObject.Find(names[i]);
                }

                said.Append(said.Length > 0 ? "; " : string.Empty).Append(names[i]).Append(root == null ? " not found (or off already)" : off.TurnOff(root) ? " off" : " was off");
            }
        }

        // The nearest a player who counts comes to anything the object draws: the square of it. Infinity when it draws nothing.
        private float NearestDrawnSquared(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < renderers.Length; i++)
            {
                Vector3 at = renderers[i].bounds.center;
                float reach = renderers[i].bounds.extents.magnitude;
                float distance = Mathf.Max(0f, Mathf.Sqrt(places.NearestSquared(at.x, at.y, at.z, true)) - reach);
                nearest = Mathf.Min(nearest, distance * distance);
            }

            return nearest;
        }

        private void FarScenery(StringBuilder said)
        {
            int whole = 0;
            int children = 0;
            int missing = 0;
            float far = SceneryFar * SceneryFar;
            for (int i = 0; i < Scenery.Length; i++)
            {
                GameObject root = GameObject.Find(Scenery[i]);
                if (root == null)
                {
                    missing++;
                    said.Append(said.Length > 0 ? "; " : string.Empty).Append(Scenery[i]).Append(" not found");
                    continue;
                }

                if (NearestDrawnSquared(root.transform) > far)
                {
                    whole += off.TurnOff(root) ? 1 : 0;
                    continue;
                }

                for (int c = 0; c < root.transform.childCount; c++)
                {
                    Transform child = root.transform.GetChild(c);
                    if (child.gameObject.activeSelf && NearestDrawnSquared(child) > far)
                    {
                        children += off.TurnOff(child.gameObject) ? 1 : 0;
                    }
                }
            }

            said.Append(said.Length > 0 ? "; " : string.Empty).Append("scenery beyond ").Append(Format(SceneryFar)).Append(" m: ").Append(whole).Append(" of ")
                .Append(Scenery.Length - missing).Append(" whole and ").Append(children).Append(" part(s) of the near ones");
        }

        private void FarPlaces(StringBuilder said)
        {
            for (int i = 0; i < Places.Length; i++)
            {
                GameObject root = GameObject.Find("/" + Places[i]);
                if (root == null)
                {
                    root = GameObject.Find(Places[i]);
                }

                said.Append(said.Length > 0 ? "; " : string.Empty).Append(Places[i]);
                if (root == null)
                {
                    said.Append(" not found");
                    continue;
                }

                float nearest = Mathf.Sqrt(NearestDrawnSquared(root.transform));
                if (nearest > PlacesFar[i])
                {
                    said.Append(off.TurnOff(root) ? " off" : " was off").Append(" (").Append(Format(nearest)).Append(" m)");
                }
                else
                {
                    said.Append(" near (").Append(Format(nearest)).Append(" m)");
                }
            }
        }

        // What a hand picks up, lying in the world: a body on the layer of such things, tagged as one, that is not a
        // vehicle, not part of one, and not on the player.
        private void FarItems(StringBuilder said)
        {
            Rigidbody[] bodies = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
            int found = 0;
            int gone = 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                GameObject thing = bodies[i].gameObject;
                if (thing.layer != PickableLayer || !(thing.CompareTag("PART") || thing.CompareTag("ITEM")))
                {
                    continue;
                }

                Transform root = thing.transform.root;
                if (VehiclePresenter.IsVehicle(thing.transform) || VehiclePresenter.IsVehicle(root) || root.name == PlayerRoot)
                {
                    continue;
                }

                found++;
                Vector3 at = thing.transform.position;
                if (!NeedRule.Needed(true, at.x, at.y, at.z, places, ItemsReach, true))
                {
                    gone += off.TurnOff(thing) ? 1 : 0;
                }
            }

            said.Append(said.Length > 0 ? "; " : string.Empty).Append("loose things beyond ").Append(Format(ItemsReach.Off)).Append(" m of every player: ").Append(gone).Append(" of ").Append(found);
        }

        private static List<Transform> VehicleRoots(bool withSatsuma)
        {
            var found = new List<Transform>();
            VehicleDefinition[] known = VehiclePresenter.Catalog;
            CarDynamics[] cars = UnityEngine.Object.FindObjectsOfType<CarDynamics>();
            for (int i = 0; i < cars.Length; i++)
            {
                Transform car = cars[i].transform;
                if (car.parent == null && (withSatsuma || car.name != SatsumaRoot) && !found.Contains(car))
                {
                    found.Add(car);
                }
            }

            // The ones without car physics (the boat, a trailer).
            for (int i = 0; i < known.Length; i++)
            {
                GameObject root = GameObject.Find("/" + known[i].RootName);
                if (root != null && (withSatsuma || root.name != SatsumaRoot) && !found.Contains(root.transform))
                {
                    found.Add(root.transform);
                }
            }

            return found;
        }

        private void FarVehicles(StringBuilder said)
        {
            List<Transform> vehicles = VehicleRoots(false);
            said.Append(said.Length > 0 ? "; " : string.Empty).Append("vehicles beyond ").Append(Format(VehiclesReach.Off)).Append(" m of every player:");
            int gone = 0;
            for (int i = 0; i < vehicles.Count; i++)
            {
                Vector3 at = vehicles[i].position;
                if (!NeedRule.Needed(true, at.x, at.y, at.z, places, VehiclesReach, true) && off.TurnOff(vehicles[i].gameObject))
                {
                    gone++;
                    said.Append(' ').Append(vehicles[i].name);
                }
            }

            said.Append(gone == 0 ? " none" : string.Empty).Append(" (").Append(gone).Append(" of ").Append(vehicles.Count).Append(')');
        }

        // A vehicle standing with no player next to it: its car physics off and its body held, the wheels left alone.
        private void VehiclePhysics(StringBuilder said)
        {
            List<Transform> vehicles = VehicleRoots(true);
            said.Append(said.Length > 0 ? "; " : string.Empty).Append("physics of vehicles at rest beyond ").Append(Format(PhysicsReach.Off)).Append(" m:");
            int gone = 0;
            for (int i = 0; i < vehicles.Count; i++)
            {
                Rigidbody body = vehicles[i].GetComponent<Rigidbody>();
                Vector3 at = vehicles[i].position;
                if (!vehicles[i].gameObject.activeInHierarchy || body == null || body.isKinematic || body.velocity.magnitude > AtRest || NeedRule.Needed(true, at.x, at.y, at.z, places, PhysicsReach, true))
                {
                    continue;
                }

                off.Disable(vehicles[i].GetComponent<CarDynamics>());
                off.Disable(vehicles[i].GetComponent<Axles>());
                off.Freeze(body);
                gone++;
                said.Append(' ').Append(vehicles[i].name);
            }

            said.Append(gone == 0 ? " none" : string.Empty).Append(" (").Append(gone).Append(" of ").Append(vehicles.Count).Append(')');
        }

        // The Satsuma far from everyone: nothing of it drawn, its car physics off and its body held. Its root stays active:
        // the state machines of its parts start again when they are made active, and the car would come back changed.
        private void FarSatsuma(StringBuilder said)
        {
            said.Append(said.Length > 0 ? "; " : string.Empty).Append("the Satsuma");
            Transform car = VehiclePresenter.FindRoot(SatsumaRoot);
            if (car == null)
            {
                said.Append(" not found");
                return;
            }

            Vector3 at = car.position;
            if (NeedRule.Needed(true, at.x, at.y, at.z, places, VehiclesReach, true))
            {
                said.Append(" near a player: left alone");
                return;
            }

            Renderer[] renderers = car.GetComponentsInChildren<Renderer>();
            int hidden = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                hidden += off.Hide(renderers[i]) ? 1 : 0;
            }

            Rigidbody body = car.GetComponent<Rigidbody>();
            bool held = body != null && !body.isKinematic && body.velocity.magnitude <= AtRest;
            if (held)
            {
                off.Disable(car.GetComponent<CarDynamics>());
                off.Disable(car.GetComponent<Axles>());
                off.Freeze(body);
            }

            said.Append(": ").Append(hidden).Append(" renderer(s) hidden").Append(held ? ", its physics held" : ", its physics left (kinematic already, or moving)");
        }

        private static string Format(float value)
        {
            return value.ToString("0", CultureInfo.InvariantCulture);
        }
    }
}
