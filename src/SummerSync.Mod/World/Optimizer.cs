using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SummerSync.Core.Logging;
using SummerSync.Core.Mods;
using SummerSync.Core.Net;
using SummerSync.Core.Optimize;
using SummerSync.Unity.Net;
using SummerSync.Unity.Players;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The mod's own optimizer: switches off what is far and nobody of this game needs, alone or in a session. Off unless
    /// the player asks for it (a setting of the mod, "ss optimize on"); local to each game. Switched off, everything it
    /// had off is back on and the game is as without it.
    ///
    /// It knows the session, which a general optimizer does not: what this game runs for the others stays on while any
    /// player in the world is near it, not only this game's (<see cref="NeedRule"/>). And it does not start in a game that
    /// has another optimizer loaded and switched on (<see cref="OtherOptimizers"/>): two of them over the same objects undo
    /// each other.
    ///
    /// This is its frame: the state, where the players are, and the record of everything switched off, which is what
    /// puts it all back (<see cref="SwitchedOff"/>). **It switches nothing off by itself yet**: which groups are worth it
    /// is being measured first (<see cref="FrameProbe"/>, and the developers' "ss optimize ablate", which switches one
    /// group off for a few seconds through the same record).
    /// </summary>
    internal sealed partial class Optimizer
    {
        // How often the setting and the game's other mods are looked at.
        private const double LookEvery = 2.0;

        private static Optimizer current;

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly PlayerPlaces places = new PlayerPlaces();
        private readonly SwitchedOff off = new SwitchedOff();
        private OptimizerState state = OptimizerState.Off;
        private ModEntry blockedBy;
        private double nextLook;
        private bool looked;
        private PlayerPresenter players;

        public Optimizer(Logger log, NetworkManager manager)
        {
            this.log = log;
            this.manager = manager;
            current = this;
        }

        /// <summary>Whether the build offers the optimizer to its player (the setting and "ss optimize on"): every build does.</summary>
        public static bool Offered
        {
            get { return true; }
        }

        /// <summary>How it stands.</summary>
        public OptimizerState State
        {
            get { return state; }
        }

        /// <summary>
        /// Whether that object is off because the optimizer switched it, or something above it, off: then the game did
        /// not use it up, and whoever shares it leaves it as it is until it is back.
        /// </summary>
        public static bool Holds(GameObject thing)
        {
            Optimizer optimizer = current;
            return optimizer != null && optimizer.off.Count > 0 && optimizer.off.Holds(thing);
        }

        /// <summary>Once per frame, after the players were read and placed. Does nothing outside the world.</summary>
        public void LateUpdate(double now, Transform localPlayer, PlayerPresenter players)
        {
            if (localPlayer == null)
            {
                return;
            }

            if (!looked || now >= nextLook)
            {
                looked = true;
                nextLook = now + LookEvery;
                Look(false);
            }

            // A few numbers a frame: kept up whether it is on or not, so that what it says of the players is never stale.
            Place(localPlayer, players);
            Hold(now);
            if (state == OptimizerState.On)
            {
                this.players = players;
                Pass(now, localPlayer);
            }
            else if (sleepers.Count > 0)
            {
                // Off or kept off: nothing of its own stays asleep.
                Forget();
            }
        }

        /// <summary>The world is left, or the optimizer failed: everything it had off is back on.</summary>
        public void Release()
        {
            FrameProbe.Abort("the world was left");
            Forget();
            int back = off.RestoreAll();
            if (back > 0)
            {
                log.Info(LogCategory.General, "Optimizer: " + back.ToString(CultureInfo.InvariantCulture) + " thing(s) it had switched off are back on.");
            }

            if (current == this)
            {
                current = null;
            }
        }

        /// <summary>The "ss optimize" console command.</summary>
        public string Command(string[] args, Transform localPlayer, PlayerPresenter players)
        {
            string verb = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
            switch (verb)
            {
                case "status":
                    return Status(localPlayer);
                case "on":
                case "off":
                    if (!Offered)
                    {
                        return "The optimizer is not in this build yet.";
                    }

                    ModRuntime.OptimizerWanted = verb == "on";
                    if (localPlayer == null)
                    {
                        return "The optimizer will be " + verb + " in the world (set, and remembered).";
                    }

                    Look(true);
                    return Status(localPlayer);
                case "measure":
                case "ablate":
                case "restore":
                case "groups":
                    if (!Edition.Developer)
                    {
                        return "Only the developers' build measures.";
                    }

                    if (localPlayer == null)
                    {
                        return "There is no game world yet.";
                    }

                    Place(localPlayer, players);
                    return Measure(verb, args, localPlayer);
                case "fsms":
                    return Edition.Developer && args.Length > 2 ? DescribeMachines(string.Join(" ", args, 2, args.Length - 2)) : "ss optimize fsms <object's name> (developers' build)";
                default:
                    if (Array.IndexOf(KindNames, verb) >= 0)
                    {
                        return Edition.Developer ? SwitchKind(verb, args.Length > 2 ? args[2].ToLowerInvariant() : string.Empty) : "Only the developers' build switches one kind.";
                    }

                    return Usage;
            }
        }

        public const string Usage = "ss optimize [on|off|status]   The mod's own optimizer (off unless switched on; it does not start with MOP - Revival or MOP in the game). "
            + "Developers' build: 'measure <seconds> [label]' times the frames and what they go on; 'ablate <group> [seconds] [label] [hooks]' times them with a group of objects "
            + "switched off in between; 'groups' lists the groups; 'restore' switches back on whatever is off";

        /// <summary>For the bug report's snapshot.</summary>
        public void AppendSnapshot(StringBuilder text, Transform localPlayer)
        {
            text.Append(Status(localPlayer)).Append('\n');
        }

        private string Status(Transform localPlayer)
        {
            var text = new StringBuilder("Optimizer: ");
            switch (state)
            {
                case OptimizerState.On:
                    text.Append("on. Asleep now: ");
                    AppendAsleep(text);
                    text.Append(holdWhy != null && ModRuntime.Network.Now < holdUntil ? ". Everything is held awake: " + holdWhy : string.Empty).Append('.');
                    break;
                case OptimizerState.Blocked:
                    text.Append("asked for, and off: ").Append(OtherOptimizers.RefusalNotice(blockedBy, false));
                    break;
                default:
                    text.Append(ModRuntime.OptimizerWanted && localPlayer == null ? "asked for; it starts in the world."
                        : "off (the default; 'ss optimize on' or the mod's setting switches it on).");
                    break;
            }

            if (localPlayer != null)
            {
                text.Append(" Players in the world, as this game has them: its own").Append(places.Others > 0 || places.OthersUnknown > 0 ? " and " + places.Others.ToString(CultureInfo.InvariantCulture) + " more" : string.Empty)
                    .Append(places.OthersUnknown > 0 ? " (and " + places.OthersUnknown.ToString(CultureInfo.InvariantCulture) + " it cannot place)" : string.Empty)
                    .Append(manager.Session == null ? "; no session." : ".");
            }

            text.Append(" Switched off by it now: ").Append(off.Count.ToString(CultureInfo.InvariantCulture)).Append('.');
            return text.ToString();
        }

        // The setting against the game's other mods: on, off, or kept off by another optimizer. A change is said once.
        private void Look(bool asked)
        {
            bool wanted = Offered && ModRuntime.OptimizerWanted;
            ModEntry other;
            OptimizerState next = OptimizerSwitch.Decide(wanted, wanted ? ModNotices.Declared() : null, out other);
            if (next == state && !(asked && next == OptimizerState.Blocked))
            {
                blockedBy = other;
                return;
            }

            bool changed = next != state;
            state = next;
            blockedBy = other;
            switch (next)
            {
                case OptimizerState.On:
                    log.Info(LogCategory.General, "Optimizer: on. What is far from every player who needs it goes to sleep, and wakes before anyone gets there.");
                    break;
                case OptimizerState.Blocked:
                    Forget();
                    log.Warning(LogCategory.General, OtherOptimizers.RefusalLog(other));
                    ChatBox.Notice(OtherOptimizers.RefusalNotice(other, Texts.Spanish), NoticeColor);
                    break;
                default:
                    int woke = AsleepNow;
                    Forget();
                    int back = off.RestoreAll() + woke;
                    if (changed)
                    {
                        log.Info(LogCategory.General, "Optimizer: off; " + back.ToString(CultureInfo.InvariantCulture) + " thing(s) switched back on. The game is as without it.");
                    }

                    break;
            }
        }

        private static readonly Color NoticeColor = new Color(1f, 0.55f, 0.35f);

        // Where the players in the world are, for the rule: this game's, and the others of a session.
        private void Place(Transform localPlayer, PlayerPresenter players)
        {
            places.Clear();
            Vector3 at = localPlayer.position;
            places.SetLocal(at.x, at.y, at.z);
            if (players != null && manager.Session != null)
            {
                players.PlaceOthers(places);
            }
        }
    }

    /// <summary>
    /// Everything the optimizer switched off, in the order it did, so that all of it can be put back as it was: objects
    /// made inactive, components disabled, renderers hidden, bodies made kinematic. Only what was on is switched off and
    /// written down; what the game had off already is not touched and stays off when the rest comes back.
    /// </summary>
    internal sealed class SwitchedOff
    {
        private enum Kind
        {
            Object,
            Component,
            Renderer,
            Body,
            Machine,
        }

        private struct Entry
        {
            public Kind Kind;
            public UnityEngine.Object Target;
            public bool Gravity;
            public bool Collisions;
            public PausedMachine Paused;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<int, bool> objects = new Dictionary<int, bool>();

        /// <summary>How many things are off by it now.</summary>
        public int Count
        {
            get { return entries.Count; }
        }

        /// <summary>Makes an active object inactive. False if it was not active (then it is not this record's).</summary>
        public bool TurnOff(GameObject thing)
        {
            if (thing == null || !thing.activeSelf)
            {
                return false;
            }

            // Written down first: whoever watches the object must find it here the moment it goes off.
            objects[thing.GetInstanceID()] = true;
            entries.Add(new Entry { Kind = Kind.Object, Target = thing });
            thing.SetActive(false);
            return true;
        }

        public bool Disable(Behaviour component)
        {
            if (component == null || !component.enabled)
            {
                return false;
            }

            entries.Add(new Entry { Kind = Kind.Component, Target = component });
            component.enabled = false;
            return true;
        }

        public bool Hide(Renderer renderer)
        {
            if (renderer == null || !renderer.enabled)
            {
                return false;
            }

            entries.Add(new Entry { Kind = Kind.Renderer, Target = renderer });
            renderer.enabled = false;
            return true;
        }

        /// <summary>Pauses a running state machine where it is. False if it was not running.</summary>
        public bool Pause(PlayMakerFSM machine)
        {
            if (machine == null || !machine.enabled)
            {
                return false;
            }

            entries.Add(new Entry { Kind = Kind.Machine, Target = machine, Paused = new PausedMachine(machine) });
            return true;
        }

        /// <summary>Holds a body where it is: kinematic, as it was otherwise.</summary>
        public bool Freeze(Rigidbody body)
        {
            if (body == null || body.isKinematic)
            {
                return false;
            }

            entries.Add(new Entry { Kind = Kind.Body, Target = body, Gravity = body.useGravity, Collisions = body.detectCollisions });
            body.isKinematic = true;
            return true;
        }

        /// <summary>Whether that object, or one above it, was made inactive by this record.</summary>
        public bool Holds(GameObject thing)
        {
            if (thing == null || objects.Count == 0)
            {
                return false;
            }

            for (Transform at = thing.transform; at != null; at = at.parent)
            {
                if (objects.ContainsKey(at.gameObject.GetInstanceID()))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Puts everything back, last first. What the game destroyed meanwhile is skipped. Returns how many came back.</summary>
        public int RestoreAll()
        {
            int back = 0;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry entry = entries[i];

                // Unity's null check is also true for a destroyed object.
                if (entry.Target == null)
                {
                    continue;
                }

                try
                {
                    switch (entry.Kind)
                    {
                        case Kind.Object:
                            ((GameObject)entry.Target).SetActive(true);
                            break;
                        case Kind.Component:
                            ((Behaviour)entry.Target).enabled = true;
                            break;
                        case Kind.Renderer:
                            ((Renderer)entry.Target).enabled = true;
                            break;
                        case Kind.Machine:
                            entry.Paused.Resume();
                            break;
                        default:
                            var body = (Rigidbody)entry.Target;
                            body.isKinematic = false;
                            body.useGravity = entry.Gravity;
                            body.detectCollisions = entry.Collisions;
                            break;
                    }

                    back++;
                }
                catch (Exception)
                {
                    // One that cannot be put back must not keep the rest off.
                }
            }

            entries.Clear();
            objects.Clear();
            return back;
        }
    }
}
