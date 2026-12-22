using System.Collections.Generic;
using System.Globalization;
using HutongGames.PlayMaker;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Objects;
using SummerSync.Core.Vehicles;
using SummerSync.Unity.Vehicles;
using UnityEngine;

namespace SummerSync.Unity.Objects
{
    /// <summary>Where a helmet goes on that player's figure, and how it is turned; false if they wear none or are not shown.</summary>
    internal delegate bool HelmetPlace(byte player, out Vector3 at, out Quaternion turn);

    /// <summary>
    /// The loose objects, as far as Unity is concerned: it finds the rigidbodies the player can pick up, hands
    /// them to the replication, and then does with each what the replication says. One it simulates is left
    /// to the game's physics and reported; one it follows is made kinematic and put where its owner has it.
    ///
    /// What is assumed about the game, from the dump of 2026-10-12 (docs/GAME_NOTES.md): things that can be
    /// picked up are non-kinematic rigidbodies on layer 19 tagged PART or ITEM; the hand holds one through a
    /// joint on the object "Hand" under the camera, whose connected body is the thing in hand. What is found is
    /// written to the log.
    ///
    /// On a client, an object that another machine simulates is kinematic here: it does not give way to
    /// anything. So a client asks the host for the objects close to its player, or to the vehicle its player
    /// drives, and runs their physics itself while they are close.
    ///
    /// An object inside a vehicle (in the box that the vehicle's file calls its interior) is reported, and
    /// shown, where it lies on the vehicle. Its place in the world and the vehicle's would otherwise arrive by
    /// two paths with slightly different delays, and at speed that is the object sinking into the floor.
    ///
    /// An object that another machine simulates must not push what this machine simulates: being kinematic, it
    /// would win against anything, a vehicle included (seen on 2026-10-13: a torch in the guest's hand shoved
    /// the host's van around, and dropped on its floor it stopped the van dead). So while someone else holds
    /// it, and while it rides a vehicle whose physics runs here, it is put on the layer the game itself uses
    /// for what is in the hand, which the game has made pass through vehicles. And a client that lets something
    /// go inside a vehicle it does not drive hands it to the host at once, for the driver's machine to simulate.
    ///
    /// That layer still collides with a few others, and a thing can be near a vehicle without being in its
    /// interior or in anyone's hand (seen on 2026-10-13: a remote control thrown inside the van at speed, and
    /// the driver died as in a crash; the driver's head hangs from a joint that breaks at 300 N). So whatever
    /// another machine simulates has its collisions switched off while it is within reach of a vehicle whose
    /// physics runs here. The machine that simulates the thing is the one that makes it give way.
    ///
    /// The hand can put away what it holds and show a tool of its own instead: a torch, an axe, a spray can
    /// (the "Use" key; state machine "PickUp", dump of 2026-10-12). The game does that by switching off the
    /// object the thing hangs from. The thing is still in the hand, and goes on being shared as held.
    ///
    /// What rides a vehicle changes hands with the motion it has relative to the vehicle, and starts on its new
    /// machine from that machine's copy of the vehicle and at its speed. The vehicle is not at the same place,
    /// nor at the same speed, on two machines at the same moment.
    /// </summary>
    internal sealed partial class ObjectPresenter
    {
        private const double ScanInterval = 3.0;
        private const double FirstScanDelay = 1.0;
        private const int PickableLayer = 19;

        // The other layers the hand picks things up on (dump of 2026-10-12, "PickUp": layers 19, 15 and 9).
        private const int ToolLayer = 15;
        private const int WreckLayer = 21;
        private const int OtherPickLayer = 9;

        // What the game sends a thing to eat it up or throw it away (dump of 2026-10-12: the global transition of the
        // state machine "Use" of 83 things, sent by the bins, the compost, the dump, the fires and an emptied bag).
        private const string UseMachine = "Use";
        private const string GarbageEvent = "GARBAGE";

        // What a fire destroys whole when it burns it (dump of 2026-10-14, "WoodTrigger"): burnt, not built in.
        private const string Firewood = "firewood(Clone)";

        // A flyer of Teimo's job, as the pile makes it and the mailboxes look for it in the hand ("HandChild" of their "WaitAd").
        private const string Flyer = "teimo advert(Clone)";

        // Something made for another player is theirs if it is found within this many seconds.
        private const double BornSeconds = 20.0;

        // The layer the game's hand puts a thing on while it holds it (dump of 2026-10-12, state machine "PickUp").
        private const int HeldLayer = 16;
        private const string PartTag = "PART";
        private const string ItemTag = "ITEM";
        private const string HandPath = "Pivot/AnimPivot/Camera/FPSCamera/1Hand_Assemble/Hand";
        private const float LabelDistance = 10f;
        private const int QuietEvery = 8;

        // Lying still this far from the local player, a thing this machine simulates is held where it lies, kinematic, and
        // gets its physics back within the nearer distance or in a hand. Far from its player a game switches off what is
        // under the "LOD" of places and vehicles (a shop's counter, a boat it does not follow): a thing left there by a
        // player who is near it, and handed back to the host who is not, fell through to the ground or into the lake
        // (seen on 2026-10-18: the bags in the boat at the island).
        private const float FreezeFar = 100f;
        private const float ThawNear = 80f;
        private const float FreezeRest = 0.01f;
        private const int FreezesLogged = 5;

        // MOP and MOP - Revival put this component on the loose things they switch off (SetActive(false)) far from the player
        // and back on near it (75 m by default, 50 or 20 in their performance mode).
        private const string OtherOptimizerThing = "MOP.Items.ItemBehaviour";

        // Nearer than this to the local player, a thing switched off is the game's doing (eaten, drunk), whatever it carries.
        private const float OffElsewhereBeyond = 15f;
        private const int OffElsewhereLogged = 3;
        private const int SwitchedOffLogged = 30;

        // The measurements of what this game simulates (Watch): how fast up, relative to a vehicle it is in, is a launch; how
        // far and how fast from one look to the next is a move that no physics makes; how long between looks still counts.
        private const float LaunchUp = 8f;
        private const float MovedFar = 10f;
        private const float MovedFast = 150f;
        private const double WatchGap = 1.0;
        private const double LaunchSaidEvery = 10.0;
        private const int WatchLinesLogged = 30;

        // A thing the mod puts more than this far from where this game showed it, in one go, is named in the log with what
        // put it there ("Jump:"), so that a thing seen to jump back somewhere can be told from the log; so many a session, and
        // then only counted.
        private const float JumpLogged = 1f;
        private const int JumpsLogged = 40;

        // How often, in frames, each object is asked whether it is near; and what near is: within arm's reach
        // of the player, or within this many metres of the vehicle they drive plus what it covers in two seconds.
        private const int NearEvery = 6;
        private const float NearPlayer = 2.5f;
        private const float NearVehicle = 5f;
        private const float NearVehicleSeconds = 2f;

        // Loose things are root objects, or children of one of these containers ("MISC": the holiday things, like the
        // fireworks bag and the Christmas lights).
        private static readonly string[] Containers = { "ITEMS", "CARPARTS", "MISC" };

        // Or children of a place where the game puts what was paid for, to be picked up there: the repair shop's till moves
        // each new part it sells onto its bench ("REPAIRSHOP/LOD/Store/ShopCashRegister/Register :: Data", states "Spawn" to
        // "Spawn 15": SetParent to its "_SpawnPoint"; level file decoded on 2026-10-18). It is the one part of that name in
        // the world, wherever it was until then; hanging there, it was no longer shared, and only the buyer saw it on the
        // bench until they picked it up (2026-11-08). And the shop's: its maker leaves a car battery it sells hanging from
        // "STORE/SpawnItemStore" in the game that bought it, while the others make theirs loose (SpawnSync). Left out there,
        // it was shared only once its buyer's player picked it up, and a copy that another player took first was a battery
        // only that game had: put into the car, the others put in the nearest battery of theirs (2026-11-28).
        private static readonly string[][] PlacedSpots =
        {
            new[] { "REPAIRSHOP", "LOD", "Store", "PartSpawn" },
            new[] { "STORE", "SpawnItemStore" },
        };

        // Or children of where the game switches on the envelope of a mail order: on the parts magazine ("ITEMS/parts
        // magazine(itemx)/EnvelopeSpawn") and in the house's mailbox ("YARD/PlayerMailBox/EnvelopeComputerSpawn"); it hangs
        // there, with its own body, until a hand takes it (in the game on 2026-11-11).
        private static readonly string[] LetterSpots = { "EnvelopeSpawn", "EnvelopeComputerSpawn" };

        // Or children of a shelf of this container: the Satsuma's parts that nobody has moved yet lie on
        // "CARPARTS/PartsCar", "PartsMotor", "PartsGT" and "PartsExtra" (in the game on 2026-10-15: 122 of them).
        // Picked up and let go, the hand leaves them at the root.
        private const string ShelvesContainer = "CARPARTS";

        // Things of the jobs that players carry or push are the children of the containers the job files name ("loose" in
        // data/jobs, World.JobSync.LooseContainers): shared whatever their layer and tag (the hay bales are on a layer of
        // their own, and the drunk's furniture is not tagged as a part or an item; the septic wells' covers are lifted off
        // to pump them).

        // What the game tears loose from the world, under a name of its own at the root, shared whatever its layer and tag (the
        // video poker pulled out of the pub with a rope: "machine"; its machine sets the tag "RAGDOLL" and the layer 19, and in the
        // game with the bridge on 2026-10-17 it was left on 0, untagged).
        private static readonly string[] TornLoose = { "machine" };

        // The wrecks that are towed to the repair shop for money ("REPAIRSHOP/JunkCar1" to "JunkCar4", layer 21, untagged): no hand
        // takes them, a rope does (RopeSync has the game of the towing vehicle hold them). Each game's own, the one a guest
        // towed never moved in the host's game, and was back where it had been once the host's world was loaded again.
        private const string WreckContainer = "REPAIRSHOP";
        private const string WreckName = "JunkCar";

        // The tools the hand drags by a joint, on a layer of their own (in the game on 2026-10-15: the motor hoist and the
        // floor jack, layer 15, tag "TOOL"; the hand does not take them up nor put them on its layer).
        private const string ToolTag = "TOOL";

        // What starts its physics here on a vehicle is pushed out of an overlap slowly (HoldDepenetration) until it is clear
        // (PushOutHold): slower than this, and not turning faster, it is at rest.
        private const float PushedRest = 0.01f;

        // The longest a thing stayed with that limit, for the log, and how many lines say one that stayed long.
        private const double PushedLongSeconds = 5.0;
        private const int PushedLongLogged = 10;

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly VehiclePresenter vehicles;
        private readonly List<Tracked> tracked = new List<Tracked>();
        private readonly Dictionary<int, Tracked> byBody = new Dictionary<int, Tracked>();

        // What another player's game made and this one made after it, by name: who made it, and until when that
        // is worth remembering.
        // What was made here because another player's game made it, by the object when it is known, and otherwise by name
        // (each expected once, in the order expected): two players can throw an empty bottle at the same moment, and the
        // game's own and the other's both turn up in one look (seen in a review on 2026-10-15).
        private readonly Dictionary<int, Born> bornThings = new Dictionary<int, Born>();
        private readonly List<Born> born = new List<Born>();
        private readonly List<Rigidbody> hungFound = new List<Rigidbody>();

        // The shared number a thing had when it stopped being loose (built into something, mounted), and the other way.
        private readonly Dictionary<int, ushort> forgottenIds = new Dictionary<int, ushort>();
        private readonly Dictionary<ushort, GameObject> forgottenThings = new Dictionary<ushort, GameObject>();

        // What other games ate or threw away, to be done to the copies here in the next frame.
        private readonly List<Gone> gone = new List<Gone>();

        // What started its physics here on a vehicle a moment ago (HoldDepenetration).
        private readonly List<Pushed> pushed = new List<Pushed>();
        private readonly GUIContent label = new GUIContent();
        private ObjectReplication current;
        private Transform player;
        private Joint hand;
        private Transform handAt;
        private bool handSearched;
        private double nextScan = double.NaN;
        private bool firstScanDone;
        private int frame;
        private int freezes;
        private int offElsewhere;
        private int switchedOff;
        private int watchLines;
        private int pushedLongSaid;
        private int jumps;

        // What the local hand took last, when and where, and who simulated it then: a thing that leaves the hand within
        // HandLostSeconds is named in the log ("Hand:"), with how far it is from where it was taken (a measurement: a host
        // whose things went back where they first were the moment he picked them up, 2026-11-23).
        private const double HandLostSeconds = 3.0;
        private const int HandLostLogged = 20;
        private Tracked handTook;
        private double handTookAt;
        private Vector3 handTookFrom;
        private string handTookWhose;
        private int handLost;

        // The vehicles' count of hand-overs as of the last frame: a new one thaws what rides it at once.
        private int handOversSeen;
        private GUIStyle labelStyle;
        private Camera camera;
        private bool asksForNear;
        private bool heldLayerReported;
        private bool ghostReported;
        private Tracked lastInHand;
        private HashSet<string> carParts;
        private double frameNow;

        // For how long a thing that hangs here may be loose in the game that has it (the news of both are on their way).
        private const double UnhookSeconds = 1.5;
        private Vector3 nearPlayer;
        private bool drivesVehicle;
        private Vector3 nearVehicle;
        private float vehicleReach;

        // What this machine tows, as (x, y, z, reach): things around it go with it as with the vehicle driven.
        private readonly List<Vector4> towed = new List<Vector4>();

        public ObjectPresenter(Logger log, NetworkManager manager, VehiclePresenter vehicles)
        {
            this.log = log;
            this.manager = manager;
            this.vehicles = vehicles;
        }

        /// <summary>Whether to draw, over each nearby shared object, who is simulating it.</summary>
        public bool ShowOwners { get; set; }

        /// <summary>
        /// Where a helmet goes on another player's figure, when they wear one (PlayerPresenter.TryHelmetPlace); null shows
        /// a worn helmet where its wearer's game has it.
        /// </summary>
        public HelmetPlace HelmetHeads { get; set; }

        /// <summary>
        /// Once per frame, after the game has moved everything. <paramref name="localPlayer"/> is the player's
        /// root object, or null while there is no game world.
        /// </summary>
        public void LateUpdate(double now, Transform localPlayer)
        {
            ObjectReplication objects = localPlayer == null ? null : manager.Objects;
            if (objects != current || localPlayer != player)
            {
                // Another session, another world, or none: everything goes back to how the game had it.
                ReleaseAll();
                if (current != null)
                {
                    current.GoneWanted -= OnGoneWanted;
                    current.Subscribed -= OnSubscribed;
                    current.RunsVehicle = null;
                }

                current = objects;
                if (current != null)
                {
                    current.GoneWanted += OnGoneWanted;
                    current.Subscribed += OnSubscribed;
                    current.RunsVehicle = RunsHere;
                }

                AttachItems(objects == null ? null : manager.Items);

                player = localPlayer;
                nextScan = now + FirstScanDelay;
                firstScanDone = false;
                hand = null;
                handAt = null;
                handSearched = false;
                lastInHand = null;
                handTook = null;
                handLost = 0;
            }

            if (current == null)
            {
                return;
            }

            frame++;
            frameNow = now;
            FrameMeter.Mark("objects: before");
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                Scan();
                if (firstScanDone && !current.WorldReady)
                {
                    // What this world has is all handed over: on the host, a list is now the whole of its world.
                    current.SetWorldReady();
                }
            }

            FrameMeter.Mark("objects: Scan");
            TakeFromSave();

            // Only a client asks: the host has everything that nobody else has.
            asksForNear = manager.Mode == NetworkMode.Client;
            if (asksForNear)
            {
                float speed;
                nearPlayer = player.position;
                drivesVehicle = vehicles.TryGetDriven(out nearVehicle, out speed);
                vehicleReach = NearVehicle + (speed * NearVehicleSeconds);
                towed.Clear();
                vehicles.CollectTowed(towed, NearVehicle, NearVehicleSeconds);
            }

            FrameMeter.Mark("objects: TakeFromSave and the near");
            ThrowAway();
            SharedBody inHand = InHand();
            WatchHand(inHand);
            current.SetHeld(inHand);

            // Unity's null check is also true for a destroyed object.
            vehicles.SetInHand(hand == null ? null : hand.connectedBody);
            FrameMeter.Mark("objects: ThrowAway and the hand");
            current.Sample(now);
            FrameMeter.Mark("objects: Sample");
            ApplyItemNews();
            FrameMeter.Mark("objects: ApplyItemNews");
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                Drive(tracked[i], i);
            }

            FrameMeter.Mark("objects: Drive");
            handOversSeen = vehicles.HandOvers;
            ReleaseDepenetration(now);
            KeepWiringTool();
            FrameMeter.Mark("objects: KeepWiringTool");
            WatchItems();
            FrameMeter.Mark("objects: WatchItems");
            TellJoined();

            camera = Camera.main;
        }

        /// <summary>Draws who simulates each nearby object. Only from OnGUI.</summary>
        public void OnGUI()
        {
            if (!ShowOwners || current == null || camera == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = false, richText = false };
            }

            Vector3 eye = camera.transform.position;
            for (int i = 0; i < tracked.Count; i++)
            {
                Tracked item = tracked[i];
                if (!item.Shared.HasId || item.Body == null)
                {
                    continue;
                }

                Vector3 position = item.Transform.position;
                if ((position - eye).sqrMagnitude > LabelDistance * LabelDistance)
                {
                    continue;
                }

                Vector3 screen = camera.WorldToScreenPoint(position);
                if (screen.z <= 0f)
                {
                    continue;
                }

                label.text = item.Describe();
                Vector2 size = labelStyle.CalcSize(label);
                var area = new Rect(screen.x - (size.x * 0.5f), Screen.height - screen.y - (size.y * 0.5f), size.x, size.y);
                labelStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(area.x + 1f, area.y + 1f, area.width, area.height), label, labelStyle);
                labelStyle.normal.textColor = item.Shared.Role == BodyRole.Simulate ? Color.green : Color.yellow;
                GUI.Label(area, label, labelStyle);
            }
        }

        /// <summary>Looks for new loose objects in the next frame instead of waiting for the usual scan.</summary>
        public void ScanSoon(double now)
        {
            if (current != null && !(nextScan <= now))
            {
                nextScan = now;
            }
        }

        /// <summary>
        /// An object called <paramref name="name"/> was made here because player <paramref name="player"/>'s
        /// game had just made it. On the host, when it is found it starts as that player's to simulate. When the object
        /// itself is known, the other overload says which.
        /// </summary>
        public void Expect(string name, byte player, double now)
        {
            Forget(now);
            born.Add(new Born { Name = name, Player = player, Until = now + BornSeconds });
        }

        /// <summary>That object was made here because player <paramref name="player"/>'s game had just made it.</summary>
        public void Expect(GameObject thing, byte player, double now)
        {
            if (thing == null)
            {
                return;
            }

            Forget(now);
            bornThings[thing.GetInstanceID()] = new Born { Name = thing.name, Player = player, Until = now + BornSeconds };
        }

        // What was expected and never turned up.
        private void Forget(double now)
        {
            for (int i = born.Count - 1; i >= 0; i--)
            {
                if (born[i].Until < now)
                {
                    born.RemoveAt(i);
                }
            }

            if (bornThings.Count == 0)
            {
                return;
            }

            List<int> old = null;
            foreach (KeyValuePair<int, Born> entry in bornThings)
            {
                if (entry.Value.Until < now)
                {
                    old = old ?? new List<int>();
                    old.Add(entry.Key);
                }
            }

            for (int i = 0; old != null && i < old.Count; i++)
            {
                bornThings.Remove(old[i]);
            }
        }

        private void OnGoneWanted(SharedBody body, byte player)
        {
            gone.Add(new Gone { Body = body, Player = player });
        }

        // The copies here of what other games ate or threw away go the same way: the game's own, if the thing has
        // one, so that the save of this machine says it is gone; otherwise it is switched off.
        private void ThrowAway()
        {
            for (int g = 0; g < gone.Count; g++)
            {
                Tracked item = null;
                for (int i = 0; i < tracked.Count; i++)
                {
                    if (tracked[i].Shared == gone[g].Body)
                    {
                        item = tracked[i];
                        break;
                    }
                }

                // Unity's null check is also true for a destroyed object.
                if (item == null || item.Transform == null)
                {
                    continue;
                }

                GameObject thing = item.Transform.gameObject;
                Restore(item);
                item.ThrownAway = true;
                PlayMakerFSM use = GarbageMachine(thing);
                if (use != null)
                {
                    use.SendEvent(GarbageEvent);
                }
                else
                {
                    thing.SetActive(false);
                }

                log.Info(
                    LogCategory.Authority,
                    "'" + thing.name + "' was eaten or thrown away in player " + gone[g].Player + "'s game: "
                    + (use != null ? "thrown away here the game's way (" + GarbageEvent + ")." : "it has no way of its own to go, so it is switched off here."));
            }

            gone.Clear();
        }

        private static PlayMakerFSM GarbageMachine(GameObject thing)
        {
            PlayMakerFSM[] machines = thing.GetComponents<PlayMakerFSM>();
            for (int i = 0; i < machines.Length; i++)
            {
                if (machines[i].FsmName != UseMachine)
                {
                    continue;
                }

                FsmTransition[] global = machines[i].Fsm.GlobalTransitions;
                for (int j = 0; global != null && j < global.Length; j++)
                {
                    if (global[j].EventName == GarbageEvent)
                    {
                        return machines[i];
                    }
                }
            }

            return null;
        }

        /// <summary>Gives every object back to the game, as it was.</summary>
        public void ReleaseAll()
        {
            ReleaseWiringTool();
            ReleaseDepenetration(double.PositiveInfinity);
            for (int i = 0; i < tracked.Count; i++)
            {
                Restore(tracked[i]);
            }

            tracked.Clear();
            byBody.Clear();
            born.Clear();
            bornThings.Clear();
            forgottenIds.Clear();
            forgottenThings.Clear();
            gone.Clear();
            joined.Clear();
            fromSave.Clear();
            fromSaveTaken = false;
            lastInHand = null;
            if (current != null)
            {
                current.ClearWorld();
            }
        }

        // Looks for things that can be picked up and are not known yet.
        private void Scan()
        {
            Rigidbody[] bodies = Object.FindObjectsOfType<Rigidbody>();
            int added = 0;
            int wrongLayer = 0;
            int wrongTag = 0;
            int notLoose = 0;
            int kinematic = 0;
            int driven = 0;

            // On the first look, where the left-out ones hang and what else the hand can take: for the log.
            Dictionary<string, int> hangers = firstScanDone ? null : new Dictionary<string, int>();
            Dictionary<string, int> otherLayers = firstScanDone ? null : new Dictionary<string, int>();
            hungFound.Clear();
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                if (byBody.ContainsKey(body.GetInstanceID()))
                {
                    continue;
                }

                // In the local player's hand already: on the hand's layer, hanging from the player.
                GameObject go = body.gameObject;
                bool inHand = go.layer == HeldLayer && body.transform.IsChildOf(player);
                bool ofJob = !inHand && InJobContainer(body.transform);
                // Tags compared, not read: Unity makes a new text for each read, and this goes through every body in the world
                // every three seconds. A name is read only for a body at the root that is not shared yet (a few).
                bool tool = !inHand && !ofJob && go.layer == ToolLayer && go.CompareTag(ToolTag);
                bool torn = !inHand && ((body.transform.parent == null && System.Array.IndexOf(TornLoose, go.name) >= 0) || (go.layer == WreckLayer && IsWreck(body.transform)));
                if (go.layer != PickableLayer && !inHand && !ofJob && !tool && !torn)
                {
                    wrongLayer++;
                    if (otherLayers != null && !body.isKinematic && (go.layer == ToolLayer || go.layer == OtherPickLayer))
                    {
                        Count(otherLayers, "layer " + go.layer + " '" + go.tag + "' " + go.name);
                    }

                    continue;
                }

                if (body.isKinematic)
                {
                    kinematic++;
                    continue;
                }

                if (!ofJob && !tool && !torn && !go.CompareTag(PartTag) && !go.CompareTag(ItemTag))
                {
                    wrongTag++;
                    continue;
                }

                // The moped is on the layer of things the hand picks up, and tagged like one. It is shared as a
                // vehicle: shared twice, each side would be put where the other one has it (seen on 2026-10-13).
                Transform transform = body.transform;
                if (VehiclePresenter.IsVehicle(transform))
                {
                    driven++;
                    continue;
                }

                if (!inHand && !ofJob && !IsLoose(transform))
                {
                    if (body.GetComponent<Joint>() != null)
                    {
                        // Maybe hung from something loose: once this look knows all of those.
                        hungFound.Add(body);
                        continue;
                    }

                    notLoose++;
                    if (hangers != null)
                    {
                        Count(hangers, Hanger(transform));
                    }

                    continue;
                }

                Track(body, ofJob);
                added++;
            }

            // Hung by a joint from something loose, as the engine block from the hoist: as loose as that, held by the
            // game it hangs in (a saved game brings the block hanging, in every game; seen in a review on 2026-10-15).
            for (int i = 0; i < hungFound.Count; i++)
            {
                Rigidbody body = hungFound[i];
                if (HangsFromShared(body.transform))
                {
                    Track(body, false);
                    added++;
                    continue;
                }

                notLoose++;
                if (hangers != null)
                {
                    Count(hangers, Hanger(body.transform));
                }
            }

            hungFound.Clear();

            if (!firstScanDone || added > 0)
            {
                log.Info(
                    LogCategory.Authority,
                    (firstScanDone ? "Found " + added + " more loose object(s)" : "Found " + added + " loose object(s)") + ", " + tracked.Count
                    + " in all. Of " + bodies.Length + " active rigidbodies: " + wrongLayer + " not on layer " + PickableLayer + ", " + kinematic
                    + " kinematic, " + wrongTag + " tagged neither " + PartTag + " nor " + ItemTag + ", " + notLoose + " part of something else, "
                    + driven + " a vehicle.");
                if (hangers != null)
                {
                    log.Info(LogCategory.Authority, "Left out as part of something else, by what they hang from: " + Tally(hangers) + ".");
                    log.Info(LogCategory.Authority, "Bodies the hand can also reach on layers " + ToolLayer + " and " + OtherPickLayer + ", not shared as loose: " + Tally(otherLayers) + ".");
                }

                firstScanDone = true;
            }
        }

        private static void Count(Dictionary<string, int> counts, string key)
        {
            int count;
            counts.TryGetValue(key, out count);
            counts[key] = count + 1;
        }

        private static string Tally(Dictionary<string, int> counts)
        {
            if (counts.Count == 0)
            {
                return "none";
            }

            var text = new System.Text.StringBuilder();
            foreach (KeyValuePair<string, int> entry in counts)
            {
                text.Append(text.Length == 0 ? string.Empty : ", ").Append(entry.Key).Append(' ').Append(entry.Value);
            }

            return text.ToString();
        }

        // The first two levels of what a thing hangs from: "CARPARTS/PartsMotor", "SATSUMA(557kg, 248)/Body".
        private static string Hanger(Transform transform)
        {
            Transform parent = transform.parent;
            Transform top = parent;
            Transform below = null;
            while (top.parent != null)
            {
                below = top;
                top = top.parent;
            }

            return below == null ? top.name : top.name + "/" + below.name;
        }

        private void Track(Rigidbody body, bool ofJob)
        {
            GameObject go = body.gameObject;
            string name = go.name;
            byte bornWith = BornWith(go, name);
            if (bornWith != Protocol.HostPlayerId)
            {
                Vector3 at = body.transform.position;
                log.Info(
                    LogCategory.Authority,
                    "'" + name + "' at (" + at.x.ToString("0.0", CultureInfo.InvariantCulture) + ", " + at.y.ToString("0.0", CultureInfo.InvariantCulture) + ", "
                    + at.z.ToString("0.0", CultureInfo.InvariantCulture) + ") was made here because player " + bornWith + "'s game made it.");
            }

            var item = new Tracked(body, current.AddLocal(name, PoseOf(body.transform), bornWith, KeyOf(go)));
            item.OfJob = ofJob;
            item.OfVehicle = ofJob && vehicles.RootOf(body.transform) != null;
            item.KeepWhenGone = IsCarPart(name) || World.MountSync.IsMountable(name, log);
            tracked.Add(item);
            byBody[body.GetInstanceID()] = item;
            NoteWiringMess(item);
        }

        // Whether something above it is a shared loose thing.
        private bool HangsFromShared(Transform transform)
        {
            for (Transform up = transform.parent; up != null; up = up.parent)
            {
                Rigidbody body = up.GetComponent<Rigidbody>();
                if (body != null && byBody.ContainsKey(body.GetInstanceID()))
                {
                    return true;
                }
            }

            return false;
        }

        // The player whose game made the object, if it was made here after theirs; the host otherwise. The object itself
        // first (or the root of what it is part of), then the oldest of that name expected by name only.
        private byte BornWith(GameObject thing, string name)
        {
            Born entry;
            int id = thing.GetInstanceID();
            int root = thing.transform.root.gameObject.GetInstanceID();
            if (bornThings.TryGetValue(id, out entry) || (root != id && bornThings.TryGetValue(root, out entry)))
            {
                bornThings.Remove(bornThings.ContainsKey(id) ? id : root);
                return frameNow <= entry.Until ? entry.Player : Protocol.HostPlayerId;
            }

            for (int i = 0; i < born.Count; i++)
            {
                if (born[i].Name == name)
                {
                    entry = born[i];
                    born.RemoveAt(i);
                    return frameNow <= entry.Until ? entry.Player : Protocol.HostPlayerId;
                }
            }

            return Protocol.HostPlayerId;
        }

        // Whether its parent is one of the jobs' containers. Run only when the scan finds a body it does not know.
        private static bool InJobContainer(Transform transform)
        {
            Transform parent = transform.parent;
            if (parent == null || parent.parent == null)
            {
                return false;
            }

            string[] containers = World.JobSync.LooseContainers;
            for (int i = 0; i < containers.Length; i++)
            {
                string path = containers[i];
                if (!path.EndsWith("/" + parent.name, System.StringComparison.Ordinal))
                {
                    continue;
                }

                // The whole path, from the parent up.
                string built = parent.name;
                for (Transform up = parent.parent; up != null; up = up.parent)
                {
                    built = up.name + "/" + built;
                }

                if (built == path)
                {
                    return true;
                }
            }

            return false;
        }

        // Whether it is one of the wrecks that are towed to the repair shop.
        private static bool IsWreck(Transform transform)
        {
            Transform parent = transform.parent;
            return parent != null && parent.parent == null && parent.name == WreckContainer && transform.name.StartsWith(WreckName, System.StringComparison.Ordinal);
        }

        private static bool IsLoose(Transform transform)
        {
            Transform parent = transform.parent;
            if (parent == null || IsPlacedSpot(parent) || IsWreck(transform))
            {
                return true;
            }

            // The envelope of a mail order lies where the game switches it on until someone takes it.
            if (System.Array.IndexOf(LetterSpots, parent.name) >= 0)
            {
                return true;
            }

            if (parent.parent != null)
            {
                // On a shelf of the car parts' container.
                Transform container = parent.parent;
                return container.parent == null && container.name == ShelvesContainer;
            }

            string name = parent.name;
            for (int i = 0; i < Containers.Length; i++)
            {
                if (name == Containers[i])
                {
                    return true;
                }
            }

            return false;
        }

        // The shared object the local player has in hand, or null.
        private SharedBody InHand()
        {
            if (hand == null)
            {
                if (!handSearched)
                {
                    handSearched = true;
                    handAt = player.Find(HandPath);
                    hand = handAt == null ? null : handAt.GetComponent<Joint>();
                    if (hand == null)
                    {
                        log.Warning(
                            LogCategory.Authority,
                            handAt == null
                                ? "The player has no '" + HandPath + "': picking things up will not be shared."
                                : "The player's hand has no joint yet: picking things up is not shared until it has one.");
                        return null;
                    }

                    log.Info(LogCategory.Authority, "The player's hand holds things with a " + hand.GetType().Name + " on '" + handAt.name + "'.");
                }
                else if (handAt != null)
                {
                    // The game destroys the hand's joint when it breaks (a body dragged by the hand that snags: "PickUp",
                    // "Ragdoll picked") and adds a new one ("Check joint", "State 2"). Unity's null check is also true
                    // for a destroyed object.
                    hand = handAt.GetComponent<Joint>();
                    if (hand == null)
                    {
                        lastInHand = null;
                        return null;
                    }

                    log.Info(LogCategory.Authority, "The player's hand has a new " + hand.GetType().Name + " (the game made it again).");
                }
                else
                {
                    return null;
                }
            }

            // Unity's null check is also true for a destroyed object.
            Rigidbody body = hand.connectedBody;
            if (body != null)
            {
                Tracked item;
                lastInHand = byBody.TryGetValue(body.GetInstanceID(), out item) ? item : null;
                return lastInHand == null ? null : lastInHand.Shared;
            }

            // Put away to be used as a tool, it is still in the hand, whatever the joint says meanwhile.
            if (lastInHand != null && IsPutAway(lastInHand))
            {
                return lastInHand.Shared;
            }

            lastInHand = null;
            return null;
        }

        // The block hangs from the hoist in this game because it did in another's (or in the saved world this game loaded), and
        // that game has it: it is taken off this hook too once that game no longer has it on its own. Asked for instead, it
        // went back up in the air in every game, held there by a game whose player had nothing to do with it, and nobody could
        // take it down (seen in a report). False when this game is the one to say.
        private bool HangsAsAnother(Tracked item)
        {
            SharedBody shared = item.Shared;
            if (!shared.HasId)
            {
                return item.HungAsAnother;
            }

            if (shared.Role == BodyRole.Simulate)
            {
                // Handed over to this game while it hangs here.
                item.HungAsAnother = false;
                return false;
            }

            if (shared.Held)
            {
                item.HungAsAnother = true;
                item.LetGoSince = double.NaN;
                return true;
            }

            if (!item.HungAsAnother)
            {
                return false;
            }

            if (double.IsNaN(item.LetGoSince))
            {
                item.LetGoSince = frameNow;
            }
            else if (frameNow - item.LetGoSince > UnhookSeconds)
            {
                // The hoist's machine sees the joint gone and lets go of it, the game's way.
                Joint[] joints = item.Body.GetComponents<Joint>();
                for (int i = 0; i < joints.Length; i++)
                {
                    UnityEngine.Object.Destroy(joints[i]);
                }

                item.LetGoSince = double.NaN;
                log.Info(
                    LogCategory.Authority,
                    "'" + shared.Name + "' (object " + shared.Id + ") hangs from '" + item.HungFrom.Shared.Name + "' only in this game; player " + shared.Owner + "'s has it loose: taken off the hook here.");
            }

            return true;
        }

        // Whether the game has switched the thing off under the local player: the hand does that with what it
        // holds while the player uses it as a tool.
        private bool IsPutAway(Tracked item)
        {
            return item.Body != null && !item.Hidden && !item.Body.gameObject.activeInHierarchy && item.Transform.IsChildOf(player);
        }

        private void Drive(Tracked item, int index)
        {
            // Unity's null check is also true for a destroyed object.
            if (item.Body == null)
            {
                // The game eats a thing up or throws it away by taking its body, collider and looks off and moving
                // it out of sight, loose. Destroyed whole, or built into something, it is not that; but for firewood burnt
                // and a flyer put in a mailbox (the box's "Open" destroys it): used up, in every game.
                if ((item.Transform != null && !IsBuiltIn(item)) || (item.Transform == null && (item.Shared.Name == Firewood || item.Shared.Name == Flyer)))
                {
                    current.Consume(item.Shared);
                }

                Forget(item, index);
                return;
            }

            NoticePlaced(item);
            Tracked hanger = null;
            if (IsBuiltIn(item))
            {
                hanger = HangerOf(item);
                if (hanger == null)
                {
                    // Built into a car, the game has made it kinematic or not as it wants it there (the engine block
                    // bolted to its mounts is kinematic; a door on its hinge is not): that is left as it is.
                    if (vehicles.RootOf(item.Transform) != null)
                    {
                        item.MadeKinematic = false;
                    }

                    Forget(item, index);
                    return;
                }
            }

            if (hanger != item.HungFrom)
            {
                // The engine block on the hoist: still loose, but this machine holds it while it hangs.
                log.Info(
                    LogCategory.Authority,
                    hanger != null
                        ? "'" + item.Shared.Name + "' hangs from '" + hanger.Shared.Name + "' in this game: shared as held here while it does."
                        : "'" + item.Shared.Name + "' no longer hangs from '" + item.HungFrom.Shared.Name + "' in this game.");
                item.HungFrom = hanger;

                // Hanging as a client's world loaded, not hung by anyone since: how it is, is the host's to say.
                item.HungAsAnother = hanger != null && !item.Looked && manager.Session != null && manager.Session.LocalPlayerId != Protocol.HostPlayerId;
                item.LetGoSince = double.NaN;
                if (!item.HungAsAnother)
                {
                    current.SetHung(item.Shared, hanger != null);
                }
            }

            item.Looked = true;
            if (hanger != null && !HangsAsAnother(item))
            {
                current.SetHung(item.Shared, true);
            }

            bool putAway = false;
            if (!item.Hidden && !item.Body.gameObject.activeInHierarchy)
            {
                if (World.Optimizer.Holds(item.Body.gameObject) || item.OffElsewhere)
                {
                    // Switched off by the mod's optimizer, or by another mod's, not by the game: it is still there, and stays
                    // shared as it was.
                    return;
                }

                if (!item.Transform.IsChildOf(player))
                {
                    if (!item.ThrownAway && SwitchedOffElsewhere(item))
                    {
                        // Forgotten, the other games were told it was gone and hid their copies, and switched back on it was
                        // shared again under a new number: toolboxes left at home vanished for a guest each time the host drove
                        // off with MOP (seen in a report).
                        item.OffElsewhere = true;
                        if (offElsewhere++ < OffElsewhereLogged)
                        {
                            log.Info(
                                LogCategory.Authority,
                                "'" + item.Shared.Name + "' (object " + item.Shared.Id + ") was switched off " + Format((item.Transform.position - player.position).magnitude)
                                + " m from this game's player by another mod (MOP's or MOP - Revival's '" + OtherOptimizerThing + "'): it is still there, so it stays shared as it was"
                                + (offElsewhere == OffElsewhereLogged ? " (no more of these lines this session)." : "."));
                        }

                        return;
                    }

                    // Switched off by the game: eaten, drunk, used up.
                    if (switchedOff++ < SwitchedOffLogged)
                    {
                        log.Info(
                            LogCategory.Authority,
                            "'" + item.Shared.Name + "' (object " + item.Shared.Id + ") was switched off by this game " + Format((item.Transform.position - player.position).magnitude)
                            + " m from its player (eaten, drunk, used up): no longer shared" + (switchedOff == SwitchedOffLogged ? " (no more of these lines this session)." : "."));
                    }

                    Forget(item, index);
                    return;
                }

                putAway = true;
            }
            else if (item.OffElsewhere)
            {
                item.OffElsewhere = false;
            }

            if (putAway != item.PutAway)
            {
                item.PutAway = putAway;
                log.Info(
                    LogCategory.Authority,
                    putAway
                        ? "'" + item.Shared.Name + "' is switched off under the local player (a tool in use, or the helmet worn): held here while it is, "
                          + "and the others see it where this game has it."
                        : "'" + item.Shared.Name + "' is no longer put away.");

                // Let go of as the hand lets go: this machine's until it has come to rest.
                if (!putAway && hanger == null)
                {
                    current.SetHung(item.Shared, false);
                }
            }

            // Put away under the local player, it is this machine's to hold, whether the hand took it first or not: a helmet is
            // put on by looking at it on the ground, and stayed there in the other games, the host's to simulate, while a guest
            // wore it (2026-11-13). Held here, its place is told as it is in this game, on the player's head.
            if (putAway && hanger == null)
            {
                current.SetHung(item.Shared, true);
            }

            SharedBody shared = item.Shared;
            if (asksForNear && (frame + item.Stagger) % NearEvery == 0)
            {
                ushort carrier;
                Transform carrierRoot;
                Vector3 at = item.Transform.position;
                ushort ridden = shared.Role == BodyRole.Follow && shared.HasTarget ? shared.Target.Parent : (ushort)0;
                if (ridden != 0 && !RunsHere(ridden))
                {
                    // Its owner has it on a vehicle that moves on another machine: theirs, wherever this machine shows it for
                    // a frame. Shown a frame behind this copy of the vehicle, or left behind when the copy is put where its
                    // owner has it, it can look just out of the vehicle, next to what this player drives, and was asked for:
                    // a jerrycan on a tractor driven by the host jolted through it in the host's game while a guest rode a
                    // moped beside it (2026-11-09).
                }
                else if (vehicles.TryGetCarrier(at, out carrier, out carrierRoot) && !RunsHere(carrier))
                {
                    // In a vehicle someone else moves: theirs to simulate, not this machine's.
                    current.GiveBack(shared);
                }
                else
                {
                    // Something another machine has on its way somewhere is left to it until it has settled:
                    // taken in flight, it would start again from where it is shown here, standing still.
                    bool near = IsNear(at);
                    current.SetNear(shared, near && (shared.Role != BodyRole.Follow || item.Shown.Settled(frameNow)));
                }
            }

            switch (shared.Role)
            {
                case BodyRole.Simulate:
                    Simulate(item, shared);
                    break;

                case BodyRole.Follow:
                    // Put where its owner has it: a look from before does not say what this game did to it.
                    item.WatchedAt = 0.0;
                    Follow(item, shared);
                    break;

                default:
                    item.WatchedAt = 0.0;
                    Restore(item);
                    break;
            }
        }

        // A measurement of the local hand: what it takes, and what leaves it soon after, how far from where it was taken.
        private void WatchHand(SharedBody inHand)
        {
            Tracked taken = inHand == null ? null : lastInHand;
            if (taken == handTook)
            {
                return;
            }

            Tracked was = handTook;

            // Unity's null check is also true for a destroyed object.
            if (was != null && was.Transform != null && frameNow - handTookAt < HandLostSeconds && handLost < HandLostLogged)
            {
                handLost++;
                SharedBody shared = was.Shared;
                Vector3 at = was.Transform.position;
                log.Info(
                    LogCategory.Authority,
                    "Hand: '" + shared.Name + "' (object " + shared.Id + ") left the local hand " + Format((float)(frameNow - handTookAt)) + " s after it was taken, "
                    + Format((at - handTookFrom).magnitude) + " m from where it was taken and " + (player == null ? "?" : Format((at - player.position).magnitude)) + " m from the player; "
                    + "when taken it was " + handTookWhose + ", now " + Whose(shared) + (handLost == HandLostLogged ? " (no more of these lines this session)." : "."));
            }

            handTook = taken;
            if (taken != null && taken.Transform != null)
            {
                handTookAt = frameNow;
                handTookFrom = taken.Transform.position;
                handTookWhose = Whose(taken.Shared);
            }
        }

        private static string Whose(SharedBody shared)
        {
            return !shared.HasId ? "not shared yet" : shared.Role == BodyRole.Simulate ? "simulated here" : "player " + shared.Owner + "'s" + (shared.Held ? ", in hand there" : string.Empty);
        }

        // Whether another optimizer switched the thing off: far from the local player, and with its component on it.
        private bool SwitchedOffElsewhere(Tracked item)
        {
            if (!Farther(item, OffElsewhereBeyond))
            {
                return false;
            }

            MonoBehaviour[] parts = item.Body.GetComponents<MonoBehaviour>();
            for (int i = 0; i < parts.Length; i++)
            {
                // Unity's null check is also true for a script whose class is missing.
                if (parts[i] != null && parts[i].GetType().FullName == OtherOptimizerThing)
                {
                    return true;
                }
            }

            return false;
        }

        // Measurements of a thing this game simulates, for reports with no line to say why: one its physics sends up fast with
        // no hand on it (things flew around a host who rode a moped as a passenger), and one that is far from where it was a
        // moment ago without a hand-over having put it there (a beer case bought at the counter was gone two minutes later).
        private void Watch(Tracked item, SharedBody shared, Vector3 at, Vector3 velocity)
        {
            double since = frameNow - item.WatchedAt;
            if (watchLines < WatchLinesLogged && item.WatchedAt > 0.0 && since > 0.0 && since <= WatchGap)
            {
                float moved = (at - item.WatchedFrom).magnitude;
                if (moved > MovedFar && moved / since > MovedFast)
                {
                    watchLines++;
                    log.Info(
                        LogCategory.Authority,
                        "Moved: '" + shared.Name + "' (object " + shared.Id + "), simulated here, is " + Format(moved) + " m from where it was "
                        + Format((float)since) + " s before: from (" + Format(item.WatchedFrom.x) + ", " + Format(item.WatchedFrom.y) + ", " + Format(item.WatchedFrom.z)
                        + ") to (" + Format(at.x) + ", " + Format(at.y) + ", " + Format(at.z) + "), " + (player == null ? "?" : Format((at - player.position).magnitude)) + " m from the player; nearest vehicle: "
                        + vehicles.NearestFor(at) + (watchLines == WatchLinesLogged ? " (no more of these lines this session)." : "."));
                }
            }

            if (watchLines < WatchLinesLogged && !shared.Held && velocity.y > LaunchUp && frameNow >= item.LaunchSaidAt + LaunchSaidEvery)
            {
                ushort carrier;
                Transform carrierRoot;
                Vector3 relative = vehicles.TryGetCarrier(at, out carrier, out carrierRoot) ? velocity - vehicles.VelocityAt(carrier, at) : velocity;
                if (relative.y > LaunchUp)
                {
                    watchLines++;
                    item.LaunchSaidAt = frameNow;
                    log.Info(
                        LogCategory.Authority,
                        "Launched: '" + shared.Name + "' (object " + shared.Id + "), simulated here and in no hand, goes up at " + Format(relative.y) + " m/s ("
                        + Format(relative.magnitude) + " m/s in all" + (carrierRoot == null ? string.Empty : ", relative to '" + carrierRoot.name + "' it is in") + ") at ("
                        + Format(at.x) + ", " + Format(at.y) + ", " + Format(at.z) + "), " + (player == null ? "?" : Format((at - player.position).magnitude)) + " m from the player; nearest vehicle: "
                        + vehicles.NearestFor(at) + (watchLines == WatchLinesLogged ? " (no more of these lines this session)." : "."));
                }
            }

            item.WatchedFrom = at;
            item.WatchedAt = frameNow;
        }

        // Whether the thing is farther than that from the local player (never, without one).
        private bool Farther(Tracked item, float distance)
        {
            return player != null && (item.Transform.position - player.position).sqrMagnitude > distance * distance;
        }

        // The mod is about to put a thing at <paramref name="to"/>: named in the log if that is a jump from where this game
        // shows it (a measurement: what put a thing back somewhere it had left).
        private void NoteJump(Tracked item, Vector3 to, string why)
        {
            Vector3 from = item.Transform.position;
            float far = (to - from).magnitude;
            if (far <= JumpLogged)
            {
                return;
            }

            jumps++;
            if (jumps > JumpsLogged)
            {
                if (jumps % 50 == 0)
                {
                    log.Info(LogCategory.Authority, "Jump: " + jumps + " things put more than " + Format(JumpLogged) + " m from where they were shown here so far (not named after the first " + JumpsLogged + ").");
                }

                return;
            }

            SharedBody shared = item.Shared;
            log.Info(
                LogCategory.Authority,
                "Jump: '" + shared.Name + "' (object " + shared.Id + ", " + (shared.Role == BodyRole.Simulate ? "simulated here" : "player " + shared.Owner + "'s") + ") put "
                + Format(far) + " m from where it was shown here, from (" + Format(from.x) + ", " + Format(from.y) + ", " + Format(from.z) + ") to (" + Format(to.x) + ", "
                + Format(to.y) + ", " + Format(to.z) + "): " + why + ". This game's player is " + (player == null ? "nowhere" : Format((to - player.position).magnitude) + " m from it") + "."
                + (jumps == JumpsLogged ? " (No more of these named this session.)" : string.Empty));
        }

        private void Simulate(Tracked item, SharedBody shared)
        {
            Unhide(item);
            PassThroughVehicles(item, false);
            Solid(item);
            Rigidbody body = item.Body;
            bool thawed = false;
            if (item.FrozenFar)
            {
                // A vehicle it rides started its physics here (handed over) or moves: it rides along instead of being a wall in it.
                bool rides = (handOversSeen != vehicles.HandOvers || (frame + item.Stagger) % QuietEvery == 0) && vehicles.RidesAwake(item.Transform.position);
                if (!shared.Held && !shared.Hung && !rides && Farther(item, ThawNear))
                {
                    // Still far: it lies where it is, said to be at rest now and then.
                    if ((frame + item.Stagger) % QuietEvery == 0)
                    {
                        shared.Report(PoseOf(item.Transform), default(BodyMotion), false);
                    }

                    if (shared.HandOffWaiting && !item.HandOffNoted)
                    {
                        // A measurement: handed over to this game while it is held here, it is still told to be where it lies.
                        item.HandOffNoted = true;
                        Vector3 lying = item.Transform.position;
                        log.Info(
                            LogCategory.Authority,
                            "Jump: '" + shared.Name + "' (object " + shared.Id + ") was handed over to this game while held where it lies far from this game's player, at ("
                            + Format(lying.x) + ", " + Format(lying.y) + ", " + Format(lying.z) + "): it goes where it was handed over when the player comes near.");
                    }

                    return;
                }

                item.HandOffNoted = false;

                // Its physics back, below, as for a thing this machine takes over.
                item.FrozenFar = false;
                thawed = true;
            }

            // Switched off by the hand, its body is not in the physics: only its place is read.
            bool live = !item.PutAway;
            bool started = item.MadeKinematic;
            ushort rode = item.ShownOn;
            if (started)
            {
                item.MadeKinematic = false;
                body.isKinematic = false;
            }

            item.ShownOn = 0;
            item.Shown.Forget();
            BodyPose pose;
            BodyMotion motion;
            if (shared.TakeHandOff(out pose, out motion))
            {
                var position = new Vector3(pose.X, pose.Y, pose.Z);
                var rotation = new Quaternion(pose.QX, pose.QY, pose.QZ, pose.QW);
                var velocity = new Vector3(motion.VX, motion.VY, motion.VZ);
                var spin = new Vector3(motion.AX, motion.AY, motion.AZ);
                bool placed = pose.Parent == 0;
                Transform handedOn = placed ? null : vehicles.RootOf(pose.Parent);
                if (handedOn != null)
                {
                    // Handed over on a vehicle: it goes on from that place on this machine's copy of it, moving
                    // as it moved relative to it.
                    Quaternion heading = handedOn.rotation;
                    position = handedOn.TransformPoint(position);
                    rotation = heading * rotation;
                    Vector3 carried = vehicles.VelocityAt(pose.Parent, position);
                    log.Info(
                        LogCategory.Authority,
                        "Took over '" + shared.Name + "' on vehicle " + pose.Parent + ", at (" + Format(pose.X) + ", " + Format(pose.Y) + ", " + Format(pose.Z)
                        + ") of it, moving at " + Format(velocity.magnitude) + " m/s relative to it; the vehicle does " + Format(carried.magnitude) + " m/s here.");
                    velocity = (heading * velocity) + carried;
                    spin = heading * spin;
                    placed = true;
                }

                if (placed && live)
                {
                    NoteJump(
                        item,
                        position,
                        thawed
                            ? "handed over to this game while it was held where it lay far from this game's player, who has just come near"
                            : "handed over to this game where the game that had it left it");
                    item.Transform.position = position;
                    item.Transform.rotation = rotation;
                    if (!body.isKinematic)
                    {
                        body.velocity = velocity;
                        body.angularVelocity = spin;
                        body.WakeUp();
                    }

                    if (handedOn != null)
                    {
                        HoldDepenetration(item);
                    }
                }

                item.Quiet = false;
                item.WatchedAt = 0.0;
            }
            else if (started && live && rode != 0)
            {
                // Taken without being handed over, and shown riding a vehicle until now: it starts at the
                // vehicle's speed, not standing still in the world with the vehicle driving into it.
                Vector3 carried = vehicles.VelocityAt(rode, item.Transform.position);
                body.velocity = carried;
                HoldDepenetration(item);
                string solid = vehicles.SolidAround(rode, body);
                log.Info(
                    LogCategory.Authority,
                    "'" + shared.Name + "' was riding vehicle " + rode + " and is simulated here from now on: it starts at the vehicle's "
                    + Format(carried.magnitude) + " m/s" + (solid == null ? "." : ", inside its '" + solid + "'."));
            }

            // Lying still far from the local player (handed back just now, or left there): held where it lies.
            if (live && !shared.Held && !shared.Hung && !body.isKinematic && body.velocity.sqrMagnitude < FreezeRest
                && body.angularVelocity.sqrMagnitude < FreezeRest && Farther(item, FreezeFar) && !vehicles.RidesAwake(item.Transform.position))
            {
                body.isKinematic = true;
                item.MadeKinematic = true;
                item.FrozenFar = true;
                shared.Report(PoseOf(item.Transform), default(BodyMotion), false);
                if (freezes++ < FreezesLogged)
                {
                    Vector3 lying = item.Transform.position;
                    log.Info(
                        LogCategory.Authority,
                        "'" + shared.Name + "' lies still at (" + Format(lying.x) + ", " + Format(lying.y) + ", " + Format(lying.z) + "), more than "
                        + FreezeFar.ToString("0", CultureInfo.InvariantCulture) + " m from this game's player: held where it lies until someone comes near"
                        + (freezes == FreezesLogged ? " (no more of these lines this session)." : "."));
                }

                return;
            }

            // Something lying still is looked at now and then, not on every frame: there are hundreds of them.
            if (item.Quiet && !shared.Held && (frame + item.Stagger) % QuietEvery != 0)
            {
                return;
            }

            bool awake = live && !body.isKinematic && !body.IsSleeping();
            if (awake)
            {
                Vector3 velocity = body.velocity;
                Vector3 spin = body.angularVelocity;
                motion.VX = velocity.x;
                motion.VY = velocity.y;
                motion.VZ = velocity.z;
                motion.AX = spin.x;
                motion.AY = spin.y;
                motion.AZ = spin.z;
            }
            else
            {
                motion = default(BodyMotion);
            }

            ushort carrier;
            Transform carrierRoot;
            Vector3 at = item.Transform.position;
            Watch(item, shared, at, new Vector3(motion.VX, motion.VY, motion.VZ));
            if ((awake || shared.Held) && vehicles.TryGetCarrier(at, out carrier, out carrierRoot))
            {
                Quaternion toVehicle = Quaternion.Inverse(carrierRoot.rotation);
                Vector3 place = carrierRoot.InverseTransformPoint(at);
                Quaternion turned = toVehicle * item.Transform.rotation;
                if (awake)
                {
                    // Relative to the vehicle and in its axes, like the place: it is what the thing is handed
                    // over with.
                    Vector3 moving = toVehicle * (new Vector3(motion.VX, motion.VY, motion.VZ) - vehicles.VelocityAt(carrier, at));
                    Vector3 spinning = toVehicle * new Vector3(motion.AX, motion.AY, motion.AZ);
                    motion.VX = moving.x;
                    motion.VY = moving.y;
                    motion.VZ = moving.z;
                    motion.AX = spinning.x;
                    motion.AY = spinning.y;
                    motion.AZ = spinning.z;
                }

                shared.ReportCarried(
                    PoseOf(item.Transform), carrier, new BodyPose(place.x, place.y, place.z, turned.x, turned.y, turned.z, turned.w), motion, awake);
            }
            else
            {
                shared.Report(PoseOf(item.Transform), motion, awake);
            }

            item.Quiet = !awake && !shared.Held;
            item.AtRest = false;
        }

        private void Follow(Tracked item, SharedBody shared)
        {
            Rigidbody body = item.Body;
            if (!shared.Present)
            {
                // The host's world no longer has it. A part of the car is left where it was last shown: the host's
                // game has built it in, and this one builds it in too (the assembly), where it is.
                if (!item.Hidden && !item.KeepWhenGone)
                {
                    item.Hidden = true;
                    body.gameObject.SetActive(false);
                }

                return;
            }

            // Put away under the local player (the helmet just put on) while it is still another machine's: the game holds it
            // there, and this machine asks for it (SetHung). Moved to where its owner has it, it would hang from the player's
            // camera that far away, and be taken off there.
            if (item.PutAway)
            {
                return;
            }

            Unhide(item);
            item.FrozenFar = false;
            if (!body.isKinematic)
            {
                item.MadeKinematic = true;
                body.isKinematic = true;
            }

            if (!shared.HasTarget)
            {
                return;
            }

            item.Shown.Note(shared.Target, shared.Held, frameNow);

            // A helmet held by a player who wears one is on their head: on the head of their figure here, which its clips
            // move. Where their game has it is their camera, 0.1 to 0.2 m from where their figure's head is drawn, and a
            // moment behind it (seen with two copies, 2026-11-13).
            Vector3 headAt;
            Quaternion headTurn;
            if (shared.Held && IsHelmet(shared.Name) && HelmetHeads != null && HelmetHeads(shared.Owner, out headAt, out headTurn))
            {
                PassThroughVehicles(item, true);
                item.ShownOn = 0;
                item.Transform.position = headAt;
                item.Transform.rotation = headTurn;
                item.AtRest = false;
                item.Quiet = false;
                return;
            }

            PassThroughVehicles(item, shared.Held || (shared.Target.Parent != 0 && vehicles.Simulates(shared.Target.Parent)));
            item.ShownOn = 0;
            if (shared.Target.Parent != 0)
            {
                // It rides a vehicle: every frame it goes where this machine's copy of the vehicle is.
                Transform carrier = vehicles.RootOf(shared.Target.Parent);
                if (carrier != null)
                {
                    BodyPose place = shared.Target;
                    item.Transform.position = carrier.TransformPoint(new Vector3(place.X, place.Y, place.Z));
                    item.Transform.rotation = carrier.rotation * new Quaternion(place.QX, place.QY, place.QZ, place.QW);
                    shared.NoteWorldPose(PoseOf(item.Transform));
                    item.ShownOn = shared.Target.Parent;
                    item.AtRest = false;
                    item.Quiet = false;
                }
            }
            else
            {
                // Once it is at rest where its owner left it, it is not touched again until it moves.
                bool atRest = shared.AtRest;
                if (!atRest || !item.AtRest)
                {
                    BodyPose target = shared.Target;
                    var to = new Vector3(target.X, target.Y, target.Z);
                    if (item.PutBackByCheck || (item.Transform.position - to).sqrMagnitude > JumpLogged * JumpLogged)
                    {
                        NoteJump(
                            item,
                            to,
                            item.PutBackByCheck
                                ? "put back where the host's game has it at rest (the checksums found it elsewhere here)"
                                : (shared.Held ? "in player " + shared.Owner + "'s hand there" : "player " + shared.Owner + "'s game has it there" + (atRest ? ", at rest" : string.Empty)));
                        item.PutBackByCheck = false;
                    }

                    item.Transform.position = to;
                    item.Transform.rotation = new Quaternion(target.QX, target.QY, target.QZ, target.QW);
                    item.AtRest = atRest;
                    item.Quiet = false;
                }
            }

            // Kinematic here, it would win against anything this machine simulates: a vehicle must not find it
            // in its way, wherever its owner's machine has it. Looked at on every frame, at rest too: it is the
            // vehicle that comes to it.
            // A job's thing that hangs from a vehicle by joints (the septic truck's hose end) is part of it: within its reach
            // always, and the wells' triggers have to see it in the game that simulates the truck, where its pump runs (with no
            // collisions, the end lay in a well in that game and the well never knew; 2026-11-23).
            bool ghost = !item.OfVehicle && vehicles.SimulatesAny && vehicles.TouchesSimulated(item.Transform.position);
            if (ghost != item.Ghost)
            {
                item.Ghost = ghost;
                body.detectCollisions = !ghost;
                if (ghost && !ghostReported)
                {
                    ghostReported = true;
                    log.Info(
                        LogCategory.Authority,
                        "'" + shared.Name + "', which another machine simulates, is within reach of a vehicle simulated here: it touches nothing here "
                        + "until it is away from it. The same goes for every such thing from now on, without another line in the log.");
                }
            }
        }

        // What starts its physics here on a vehicle (handed over riding it, or taken as the vehicle's physics comes here) is
        // pushed out of what it overlaps no faster than the vehicle after a hand-over (VehiclePresenter.StartDepenetration), for
        // as long. Unity's default, which the game keeps, has no limit: a beer case and four empty bottles that started theirs
        // inside a guest's Satsuma in the frame the car's own started threw the car away at 592,953 m/s (2026-11-13).
        private void HoldDepenetration(Tracked item)
        {
            if (!VehiclePresenter.LimitPushOut)
            {
                return;
            }

            Rigidbody body = item.Body;
            for (int i = 0; i < pushed.Count; i++)
            {
                if (pushed[i].Body == body)
                {
                    Pushed again = pushed[i];
                    again.Hold.Again(frameNow);
                    pushed[i] = again;
                    return;
                }
            }

            pushed.Add(new Pushed { Body = body, Name = item.Shared == null ? body.name : item.Shared.Name, Before = body.maxDepenetrationVelocity, Since = frameNow, Hold = PushOutHold.From(frameNow) });
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, VehiclePresenter.StartDepenetration);
        }

        // Each limit back to what it was once its thing is clear: at rest and on no vehicle for a moment, or no longer a body
        // of this game's physics (all of them at once for an infinite time). On board it stays: lifted after a fixed time, a
        // dashboard still wedged across the Satsuma's windscreen broke it in the next step (a report of 2026-11-30).
        private void ReleaseDepenetration(double now)
        {
            for (int i = pushed.Count - 1; i >= 0; i--)
            {
                Pushed held = pushed[i];
                Rigidbody body = held.Body;

                // Unity's null check is also true for a destroyed object.
                if (body != null && !double.IsPositiveInfinity(now) && !body.isKinematic && body.gameObject.activeInHierarchy)
                {
                    ushort carrier;
                    Transform carrierRoot;
                    bool clear = (body.IsSleeping() || (body.velocity.sqrMagnitude < PushedRest * PushedRest && body.angularVelocity.sqrMagnitude < PushedRest * PushedRest))
                        && !vehicles.TryGetCarrier(body.position, out carrier, out carrierRoot);
                    bool over = held.Hold.Over(now, clear);
                    pushed[i] = held;
                    if (!over)
                    {
                        continue;
                    }
                }

                if (body != null)
                {
                    body.maxDepenetrationVelocity = held.Before;
                    if (now - held.Since >= PushedLongSeconds && pushedLongSaid < PushedLongLogged)
                    {
                        pushedLongSaid++;
                        log.Info(
                            LogCategory.Authority,
                            "'" + held.Name + "', which started its physics here on a vehicle, was pushed out of what it overlapped no faster than "
                            + VehiclePresenter.StartDepenetration.ToString("0", CultureInfo.InvariantCulture) + " m/s for "
                            + (now - held.Since).ToString("0.0", CultureInfo.InvariantCulture) + " s: until it lay still off every vehicle, or this game no longer ran it"
                            + (pushedLongSaid == PushedLongLogged ? " (no more of these lines this session)." : "."));
                    }
                }

                pushed.RemoveAt(i);
            }
        }

        // The game's helmet, or one of the copies made for each player (PerPlayerThings).
        private static bool IsHelmet(string name)
        {
            return name == PerPlayerThings.HelmetName || name.StartsWith(PerPlayerThings.HelmetName + " ", System.StringComparison.Ordinal);
        }

        // Whether a client should be the one to run the physics of something at that place.
        private bool IsNear(Vector3 position)
        {
            // What lies in a vehicle goes with whoever moves the vehicle, however close anyone else stands.
            ushort carrier;
            Transform carrierRoot;
            if (vehicles.TryGetCarrier(position, out carrier, out carrierRoot))
            {
                return RunsHere(carrier);
            }

            if ((position - nearPlayer).sqrMagnitude <= NearPlayer * NearPlayer)
            {
                return true;
            }

            if (drivesVehicle && (position - nearVehicle).sqrMagnitude <= vehicleReach * vehicleReach)
            {
                return true;
            }

            // What a towed car has in its boot, on its roof or next to it is as far from the towing vehicle as the rope is
            // long: left to the host, it rode a copy of the car there that does not carry it, and fell off (2026-11-12).
            for (int i = 0; i < towed.Count; i++)
            {
                Vector4 car = towed[i];
                float x = position.x - car.x;
                float y = position.y - car.y;
                float z = position.z - car.z;
                if ((x * x) + (y * y) + (z * z) <= car.w * car.w)
                {
                    return true;
                }
            }

            return false;
        }

        // Whether the physics of the vehicle with that number runs here: driven from here, or simulated here without anyone
        // at the wheel (pushed by this player, or nearest to this one; VehiclePresenter.Nearest). What lies in it goes with
        // that. Taken only by whoever drives, a boat pushed from a client floated off from under what it carried in the
        // host's game, where the boat followed and the things in it did not; and a car parked next to a client kept what
        // was in it on the host's, on the layer of what someone holds, which no hand picks things from (2026-11-08).
        private bool RunsHere(ushort vehicle)
        {
            return vehicles.Drives(vehicle) || vehicles.Simulates(vehicle);
        }

        // The game of this machine has just put the thing on one of the places where it puts what is paid for: this machine
        // simulates it from there (ObjectReplication.Place). Otherwise, where the owner has it, the copy here would go back
        // there in the next frame, and the other games would never see it on the bench.
        private void NoticePlaced(Tracked item)
        {
            Transform parent = item.Transform.parent;
            if (item.ParentSeen && parent == item.LastParent)
            {
                return;
            }

            bool before = item.ParentSeen;
            item.ParentSeen = true;
            item.LastParent = parent;
            if (!before || parent == null || !item.Shared.HasId || !IsPlacedSpot(parent))
            {
                return;
            }

            current.Place(item.Shared, PoseOf(item.Transform));
            Vector3 at = item.Transform.position;
            log.Info(
                LogCategory.Authority,
                "This game put '" + item.Shared.Name + "' on '" + parent.name + "' at (" + Format(at.x) + ", " + Format(at.y) + ", " + Format(at.z) + "): simulated here from there, "
                + "and seen there in the other games.");
        }

        // Whether a thing that hangs from that object is put there to be picked up (PlacedSpots).
        private static bool IsPlacedSpot(Transform spot)
        {
            for (int i = 0; i < PlacedSpots.Length; i++)
            {
                string[] path = PlacedSpots[i];
                Transform at = spot;
                int n = path.Length - 1;
                while (n >= 0 && at != null && at.name == path[n])
                {
                    at = at.parent;
                    n--;
                }

                if (n < 0 && at == null)
                {
                    return true;
                }
            }

            return false;
        }

        // Bolted onto a car, put in a box: no longer something lying around. In the local player's hand it hangs
        // from the player, and that is still loose.
        private bool IsBuiltIn(Tracked item)
        {
            // The player may be a child of a vehicle they ride: what they carry still hangs from them.
            Transform parent = item.Transform.parent;
            if (parent == null || item.Transform.IsChildOf(player))
            {
                return false;
            }

            // A job's thing hangs from its job's container, and is loose there; if the game moves it elsewhere, as loose
            // as anything else. Unity's comparison is also true for a destroyed parent.
            if (parent != item.CheckedParent)
            {
                item.CheckedParent = parent;
                item.BuiltInThere = !(item.OfJob && parent == item.JobParent) && !IsLoose(item.Transform);
            }

            return item.BuiltInThere;
        }

        // The loose thing that a thing hangs from by a joint, as the game hangs the engine block from the hoist (dump of
        // 2026-10-14, "motor hoist(itemx)/Hoist :: Hook": the block is made a child of the hook, "Hoist", and given a
        // FixedJoint to it); null if it does not. Asked only of what the game has made a child of something.
        private Tracked HangerOf(Tracked item)
        {
            if (item.Body.GetComponent<Joint>() == null)
            {
                return null;
            }

            for (Transform up = item.Transform.parent; up != null; up = up.parent)
            {
                Rigidbody body = up.GetComponent<Rigidbody>();
                Tracked hanger;
                if (body != null && byBody.TryGetValue(body.GetInstanceID(), out hanger))
                {
                    return hanger;
                }
            }

            return null;
        }

        // Whether things of that name are parts of the Satsuma (data/satsuma/parts.json): the loose part, the one the game
        // makes when one comes off, and what each slot takes.
        private bool IsCarPart(string name)
        {
            if (carParts == null)
            {
                carParts = new HashSet<string>();
                SatsumaCatalog catalog = SatsumaParts.Load(log);
                PartEntry[] entries = catalog == null ? null : catalog.Entries;
                for (int i = 0; entries != null && i < entries.Length; i++)
                {
                    AddName(entries[i].Part);
                    AddName(entries[i].Spawn);
                    PartTrigger[] triggers = entries[i].Triggers;
                    for (int t = 0; triggers != null && t < triggers.Length; t++)
                    {
                        AddName(triggers[t].Part);
                    }
                }
            }

            return carParts.Contains(name);
        }

        private void AddName(string name)
        {
            if (!string.IsNullOrEmpty(name))
            {
                carParts.Add(name);
            }
        }

        private void Forget(Tracked item, int index)
        {
            // Unity's null check is also true for a destroyed object.
            if (item.Shared.HasId && item.Transform != null)
            {
                GameObject thing = item.Transform.gameObject;
                forgottenIds[thing.GetInstanceID()] = item.Shared.Id;
                forgottenThings[item.Shared.Id] = thing;
            }

            Restore(item);
            if (lastInHand == item)
            {
                lastInHand = null;
            }

            if (wiringMess == item)
            {
                ReleaseWiringTool();
            }

            byBody.Remove(item.BodyId);
            tracked.RemoveAt(index);
            current.RemoveLocal(item.Shared);
        }

        // Puts a thing that another machine simulates on the layer of things in the hand, or back on its own.
        private void PassThroughVehicles(Tracked item, bool pass)
        {
            if (pass == item.OnHeldLayer)
            {
                return;
            }

            GameObject thing = item.Body.gameObject;
            if (pass)
            {
                // On the hand's layer already, it was in the local hand a moment ago (two grabbed it at once and the host
                // gave it to the other): back on the layer the hand picks things from, not that one, or no hand could
                // take it again (seen in a review on 2026-10-15).
                item.LayerBefore = thing.layer != HeldLayer ? thing.layer : thing.CompareTag(ToolTag) ? ToolLayer : PickableLayer;
                item.OnHeldLayer = true;
                thing.layer = HeldLayer;
                if (!heldLayerReported)
                {
                    heldLayerReported = true;
                    var ignored = new System.Text.StringBuilder();
                    for (int layer = 0; layer < 32; layer++)
                    {
                        if (Physics.GetIgnoreLayerCollision(HeldLayer, layer))
                        {
                            ignored.Append(ignored.Length == 0 ? string.Empty : ", ").Append(layer);
                        }
                    }

                    log.Info(
                        LogCategory.Authority,
                        "What someone else holds is put on layer " + HeldLayer + ", like what the local hand holds. The game makes that layer pass through layers: "
                        + (ignored.Length == 0 ? "none" : ignored.ToString()) + ".");
                }
            }
            else
            {
                item.OnHeldLayer = false;
                thing.layer = item.LayerBefore;
            }
        }

        private static void Restore(Tracked item)
        {
            if (item.Body == null)
            {
                return;
            }

            if (item.OnHeldLayer)
            {
                item.OnHeldLayer = false;
                item.Body.gameObject.layer = item.LayerBefore;
            }

            Unhide(item);
            Solid(item);
            item.ShownOn = 0;
            item.FrozenFar = false;
            if (item.MadeKinematic)
            {
                item.MadeKinematic = false;
                item.Body.isKinematic = false;
                if (item.Body.gameObject.activeInHierarchy)
                {
                    item.Body.WakeUp();
                }
            }
        }

        private static void Unhide(Tracked item)
        {
            if (item.Hidden)
            {
                item.Hidden = false;
                item.Body.gameObject.SetActive(true);

                // Unity builds the body again when its object is switched on: whatever was asked of the old one
                // is asked again by the next frame that wants it.
                Solid(item);
            }
        }

        // Gives a thing its collisions back, if the mod took them away.
        private static void Solid(Tracked item)
        {
            if (item.Ghost)
            {
                item.Ghost = false;
                item.Body.detectCollisions = true;
            }
        }

        private static string Format(float value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static BodyPose PoseOf(Transform transform)
        {
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            return new BodyPose(position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, rotation.w);
        }

        private struct Gone
        {
            public SharedBody Body;
            public byte Player;
        }

        private struct Pushed
        {
            public Rigidbody Body;
            public string Name;
            public float Before;
            public double Since;
            public PushOutHold Hold;
        }

        private struct Born
        {
            public string Name;
            public byte Player;
            public double Until;
        }

        private sealed class Tracked
        {
            private string description;

            /// <summary>The thing's own state machine "Use", once looked for; null if it has none.</summary>
            public PlayMakerFSM Use;

            // A can's fluid: the machine "Data" of its child "FluidTrigger" (or the like: ContentsChildren).
            public PlayMakerFSM Contents;

            public bool ContentsSearched;

            public bool UseSearched;

            // The coffee pan's own: its machine "Data", and its lid's "Use" (ObjectPresenter.Coffee).
            public PlayMakerFSM Pan;

            public PlayMakerFSM Cap;

            public bool PanSearched;

            public bool CapHooked;

            public bool CapComplained;

            // The oil lantern's own (ObjectPresenter.Lantern): whether this is it, and its machine's hooks.
            public bool LanternSearched;

            public bool Lantern;

            public bool LanternHooked;

            public bool LanternComplained;

            /// <summary>
            /// One of the jobs' things (a hay bale, the drunk's furniture), found in its job's container
            /// (<see cref="JobParent"/>): loose there whatever its layer and tag.
            /// </summary>
            public bool OfJob
            {
                get { return JobParent != null; }
                set { JobParent = value ? Transform.parent : null; }
            }

            public Transform JobParent { get; private set; }

            /// <summary>A part of the car: left where it is shown when the host's world no longer has it loose.</summary>
            public bool KeepWhenGone { get; set; }

            /// <summary>The loose thing this one hangs from in this game (the hoist, for the engine block), or null.</summary>
            public Tracked HungFrom { get; set; }

            /// <summary>It hangs here because another game has it so (or the world loaded so): theirs to say when it no longer does.</summary>
            public bool HungAsAnother { get; set; }

            /// <summary>Since when the game that has it no longer holds it while it hangs here; NaN while it does.</summary>
            public double LetGoSince = double.NaN;

            /// <summary>Its first look since it is shared is over.</summary>
            public bool Looked { get; set; }

            /// <summary>
            /// The parent it had when last asked whether that builds it into something, and the answer: asked in every
            /// frame, and a name read from Unity is a new string.
            /// </summary>
            public Transform CheckedParent;

            public bool BuiltInThere;

            /// <summary>The parent it had at the last look, to see the game put it somewhere (<see cref="ParentSeen"/>: looked once).</summary>
            public Transform LastParent;

            public bool ParentSeen;

            /// <summary>Its name and values as last told or heard, to see what changed; null before the first look.</summary>
            public string Signature;

            /// <summary>The number that changes with <see cref="Signature"/>, made without making anything (ItemPrint); 0 to read it again.</summary>
            public long Print;

            /// <summary>Its name's part of <see cref="Print"/>, as last read.</summary>
            public long NamePrint;

            /// <summary>How many times its values were looked at.</summary>
            public int Looks;

            public double LastTold = double.NegativeInfinity;
            private byte describedOwner = byte.MaxValue;
            private bool describedHeld;
            private BodyRole describedRole;

            public Tracked(Rigidbody body, SharedBody shared)
            {
                Body = body;
                BodyId = body.GetInstanceID();
                Transform = body.transform;
                Shared = shared;
                Shown = new Stillness();
                Stagger = BodyId & 0x7FFF;
            }

            public Rigidbody Body { get; private set; }

            public int BodyId { get; private set; }

            public Transform Transform { get; private set; }

            public SharedBody Shared { get; private set; }

            /// <summary>Spreads the occasional look at resting objects over the frames.</summary>
            public int Stagger { get; private set; }

            /// <summary>Made kinematic by the mod, not by the game: to be undone.</summary>
            public bool MadeKinematic { get; set; }

            /// <summary>Whether the mod moved it to the layer of things in the hand, and from which layer.</summary>
            public bool OnHeldLayer { get; set; }

            public int LayerBefore { get; set; }

            /// <summary>Switched off by the mod because the host's world no longer has it.</summary>
            public bool Hidden { get; set; }

            /// <summary>Whether the mod switched its collisions off, near a vehicle simulated here.</summary>
            public bool Ghost { get; set; }

            /// <summary>Switched off by the game under the local player: put away by the hand to be used as a tool.</summary>
            public bool PutAway { get; set; }

            /// <summary>While following: the vehicle it is shown riding, as the vehicles' replication numbers it, or 0.</summary>
            public ushort ShownOn { get; set; }

            /// <summary>While following: for how long it has been shown standing still.</summary>
            public Stillness Shown { get; private set; }

            public bool Quiet { get; set; }

            /// <summary>Held where it lies, kinematic, because it lies far from the local player (FreezeFar).</summary>
            public bool FrozenFar { get; set; }

            /// <summary>A job's thing that hangs from a vehicle by joints (the septic truck's hose end): never without collisions.</summary>
            public bool OfVehicle { get; set; }

            /// <summary>To be put back where the host has it at rest, because the checksums found it elsewhere here.</summary>
            public bool PutBackByCheck { get; set; }

            /// <summary>A take-over that waits while it is held far away has been named in the log.</summary>
            public bool HandOffNoted { get; set; }

            /// <summary>Switched off far from the local player by another optimizer (MOP): still there, still shared as it was.</summary>
            public bool OffElsewhere { get; set; }

            /// <summary>Eaten or thrown away in another game, and sent the game's way here: switched off, it is gone.</summary>
            public bool ThrownAway { get; set; }

            /// <summary>Where and when the watch of what this game simulates last looked at it (0: not since a hand-over).</summary>
            public Vector3 WatchedFrom { get; set; }

            public double WatchedAt { get; set; }

            public double LaunchSaidAt { get; set; } = double.NegativeInfinity;

            public bool AtRest { get; set; }

            /// <summary>"#12 beer case(itemx): you, in hand". Rebuilt only when it changes.</summary>
            public string Describe()
            {
                if (description == null || describedOwner != Shared.Owner || describedHeld != Shared.Held || describedRole != Shared.Role)
                {
                    describedOwner = Shared.Owner;
                    describedHeld = Shared.Held;
                    describedRole = Shared.Role;
                    string owner = Shared.Role == BodyRole.Simulate ? "you" : Shared.Owner == Protocol.HostPlayerId ? "host" : "player " + Shared.Owner.ToString(CultureInfo.InvariantCulture);
                    description = "#" + Shared.Id.ToString(CultureInfo.InvariantCulture) + " " + Shared.Name + ": " + owner + (Shared.Held ? ", in hand" : string.Empty);
                }

                return description;
            }
        }
    }
}
