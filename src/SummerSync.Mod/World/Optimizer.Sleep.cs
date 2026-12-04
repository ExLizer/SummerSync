using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SummerSync.Core.Logging;
using SummerSync.Core.Optimize;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// What the optimizer does: the things it may put to sleep, the look that decides it, and what wakes them all.
    ///
    /// Asleep is never "inactive": an object of the game made inactive starts its state machines again when it comes
    /// back, and a session takes what they then write for something a player did. A sleeping thing keeps its object
    /// active; its state machines are paused where they are (<see cref="PausedMachine"/>), and according to its kind its
    /// car physics is off and its body held. All of it goes through the thing's own record (<see cref="SwitchedOff"/>),
    /// which puts it back exactly.
    ///
    /// Everything is awake while the world is being saved, while a player is catching up with the session, and for a
    /// moment after either: what reads the world then finds it whole.
    /// </summary>
    internal sealed partial class Optimizer
    {
        /// <summary>The kinds of things it handles, each with its own switch (the developers' "ss optimize &lt;kind&gt; on|off").</summary>
        internal enum Kind
        {
            Scenery,
            Parked,
            Satsuma,
            Count,
        }

        private static readonly string[] KindNames = { "scenery", "parked", "satsuma" };

        // Which kinds are in use. Static: a choice made in the console lasts until the game closes.
        private static readonly bool[] KindOn = { true, true, true };

        // How often a part of the things is looked at, and how many in one look: the whole list every few seconds.
        private const double PassEvery = 0.25;
        private const int PerPass = 40;

        // How long everything stays awake after a short reason to be (a player who cannot be placed for a moment).
        private const double HoldAfter = 3.0;

        // And after a save was asked for: the game's own takes a while to get from the click to the writing.
        private const double HoldForSave = 20.0;

        // How often the log hears what is asleep, when it changed.
        private const double SayEvery = 120.0;

        /// <summary>One thing that sleeps and wakes as a whole.</summary>
        internal sealed class Sleeper
        {
            public Kind Kind;
            public string Name;
            public Transform Root;

            /// <summary>Where it is when it does not move (scenery); otherwise its root is asked.</summary>
            public bool Fixed;
            public Vector3 At;

            /// <summary>How far from <see cref="At"/> it reaches: taken off a player's distance.</summary>
            public float Radius;
            public NeedReach Reach;

            /// <summary>Whether this game may put it to sleep now, beyond the distance (it stands still, nobody uses it…).</summary>
            public Func<Sleeper, bool> MaySleep;

            /// <summary>Whether the other players count for it: this game runs it for them.</summary>
            public Func<Sleeper, bool> ServesOthers;

            /// <summary>Puts it to sleep through its record.</summary>
            public Action<Sleeper> PutToSleep;
            public readonly SwitchedOff Record = new SwitchedOff();
            public bool Asleep;
        }

        private readonly List<Sleeper> sleepers = new List<Sleeper>();
        private readonly int[] asleep = new int[(int)Kind.Count];
        private readonly int[] known = new int[(int)Kind.Count];
        private double nextPass;
        private double nextBuild;
        private double holdUntil;
        private double nextSay;
        private string lastSaid;
        private string holdWhy;
        private int cursor;
        private bool built;

        // Set by whoever is about to read the whole world (a save): everything wakes at once, and stays awake a while.
        private static string wakeAsked;

        /// <summary>
        /// Everything the optimizer has asleep wakes now, before the caller goes on: for what reads or writes the whole
        /// world (a save). Safe to call when there is no optimizer or nothing asleep.
        /// </summary>
        public static void WakeAllNow(string why)
        {
            Optimizer optimizer = current;
            if (optimizer == null)
            {
                return;
            }

            wakeAsked = why;
            optimizer.WakeAll(why);
        }

        /// <summary>That thing, or what it is part of, wakes now if the optimizer has it asleep: before someone acts on it.</summary>
        public static void Wake(Transform thing)
        {
            Optimizer optimizer = current;
            if (optimizer == null || thing == null || optimizer.AsleepNow == 0)
            {
                return;
            }

            Transform root = thing.root;
            for (int i = 0; i < optimizer.sleepers.Count; i++)
            {
                Sleeper sleeper = optimizer.sleepers[i];
                if (sleeper.Asleep && sleeper.Root != null && (sleeper.Root == thing || sleeper.Root == root || thing.IsChildOf(sleeper.Root)))
                {
                    optimizer.WakeOne(sleeper);
                }
            }
        }

        /// <summary>How many things are asleep now.</summary>
        public int AsleepNow
        {
            get
            {
                int total = 0;
                for (int i = 0; i < asleep.Length; i++)
                {
                    total += asleep[i];
                }

                return total;
            }
        }

        // Once per frame, on or off: what holds everything awake from now on (a session that starts, a player who comes
        // in, a save). Kept up while it is off too, so that switching it on in the middle of a session does not wait.
        private void Hold(double now)
        {
            double seconds;
            string hold = Holding(out seconds);
            if (hold != null || wakeAsked != null)
            {
                holdWhy = hold ?? wakeAsked;
                holdUntil = System.Math.Max(holdUntil, now + (hold != null ? seconds : HoldForSave));
                wakeAsked = null;
            }
        }

        // Once per frame while it is on: a part of the list, unless everything is held awake.
        private void Pass(double now, Transform localPlayer)
        {
            if (now < holdUntil)
            {
                if (AsleepNow > 0)
                {
                    // The vehicles and things may be listed anew meanwhile: found again once it is over.
                    Forget();
                }

                return;
            }

            if (!built || now >= nextBuild)
            {
                built = true;
                nextBuild = now + RebuildEvery;
                Build(localPlayer);
            }

            // What may not sleep any more, or has a player coming near, wakes in the frame it is noticed, whatever its turn:
            // only going to sleep waits for a turn.
            for (int i = 0; i < sleepers.Count; i++)
            {
                Sleeper sleeper = sleepers[i];
                if (sleeper.Asleep && (sleeper.Root == null || !KindOn[(int)sleeper.Kind] || (sleeper.MaySleep != null && !sleeper.MaySleep(sleeper)) || NeededNow(sleeper)))
                {
                    WakeOne(sleeper);
                }
            }

            if (now < nextPass)
            {
                return;
            }

            nextPass = now + PassEvery;
            for (int n = 0; n < PerPass && sleepers.Count > 0; n++)
            {
                cursor = (cursor + 1) % sleepers.Count;
                Decide(sleepers[cursor]);
            }

            Say(now);
        }

        private void Decide(Sleeper sleeper)
        {
            // Unity's null check is also true for a destroyed object.
            if (sleeper.Root == null || !KindOn[(int)sleeper.Kind])
            {
                return;
            }

            bool needed = NeededNow(sleeper);
            if (needed && sleeper.Asleep)
            {
                WakeOne(sleeper);
            }
            else if (!needed && !sleeper.Asleep && (sleeper.MaySleep == null || sleeper.MaySleep(sleeper)))
            {
                sleeper.PutToSleep(sleeper);
                if (sleeper.Record.Count > 0)
                {
                    sleeper.Asleep = true;
                    asleep[(int)sleeper.Kind]++;
                }
            }
        }

        private bool NeededNow(Sleeper sleeper)
        {
            Vector3 at = sleeper.Fixed ? sleeper.At : sleeper.Root.position;
            bool others = sleeper.ServesOthers == null || sleeper.ServesOthers(sleeper);
            return Needed(!sleeper.Asleep, at, sleeper.Radius, sleeper.Reach, others);
        }

        // The rule, for a thing that reaches some way from its middle: a player counts from its edge.
        private bool Needed(bool wasNeeded, Vector3 at, float radius, NeedReach reach, bool servesOthers)
        {
            if (radius <= 0f)
            {
                return NeedRule.Needed(wasNeeded, at.x, at.y, at.z, places, reach, servesOthers);
            }

            return NeedRule.Needed(wasNeeded, at.x, at.y, at.z, places, new NeedReach(reach.On + radius, reach.Off + radius), servesOthers);
        }

        private void WakeOne(Sleeper sleeper)
        {
            if (!sleeper.Asleep)
            {
                return;
            }

            sleeper.Record.RestoreAll();
            sleeper.Asleep = false;
            asleep[(int)sleeper.Kind]--;
        }

        private void WakeAll(string why)
        {
            int woke = 0;
            for (int i = 0; i < sleepers.Count; i++)
            {
                if (sleepers[i].Asleep)
                {
                    WakeOne(sleepers[i]);
                    woke++;
                }
            }

            if (woke > 0)
            {
                log.Info(LogCategory.General, "Optimizer: " + woke.ToString(CultureInfo.InvariantCulture) + " thing(s) woke: " + why + ".");
            }
        }

        // Forgets the list: the things are found again at the next look (the world changed, or it was switched off).
        private void Forget()
        {
            WakeAll("the optimizer lets go");
            sleepers.Clear();
            Array.Clear(known, 0, known.Length);
            built = false;
            cursor = 0;
        }

        private Sleeper Add(Kind kind, string name, Transform root, NeedReach reach, Action<Sleeper> putToSleep)
        {
            var sleeper = new Sleeper { Kind = kind, Name = name, Root = root, Reach = reach, PutToSleep = putToSleep };
            sleepers.Add(sleeper);
            known[(int)kind]++;
            return sleeper;
        }

        private bool Knows(Transform root)
        {
            for (int i = 0; i < sleepers.Count; i++)
            {
                if (sleepers[i].Root == root)
                {
                    return true;
                }
            }

            return false;
        }

        private void AppendAsleep(StringBuilder text)
        {
            for (int i = 0; i < (int)Kind.Count; i++)
            {
                text.Append(i > 0 ? ", " : string.Empty).Append(KindNames[i]).Append(' ').Append(asleep[i].ToString(CultureInfo.InvariantCulture)).Append(" of ")
                    .Append(known[i].ToString(CultureInfo.InvariantCulture)).Append(KindOn[i] ? string.Empty : " (off)");
            }
        }

        private void Say(double now)
        {
            if (now < nextSay)
            {
                return;
            }

            var text = new StringBuilder("Optimizer: asleep now: ");
            AppendAsleep(text);
            string said = text.ToString();
            nextSay = now + (said == lastSaid ? 10.0 : SayEvery);
            if (said != lastSaid)
            {
                lastSaid = said;
                log.Info(LogCategory.General, said + ".");
            }
        }

        // The developers' switch of one kind: "ss optimize scenery off".
        private string SwitchKind(string name, string value)
        {
            int kind = Array.IndexOf(KindNames, name);
            if (value == "on" || value == "off")
            {
                KindOn[kind] = value == "on";
            }

            var names = new StringBuilder();
            var awake = new StringBuilder();
            for (int i = 0; i < sleepers.Count; i++)
            {
                if ((int)sleepers[i].Kind == kind && sleepers[i].Asleep && names.Length < 600)
                {
                    names.Append(names.Length > 0 ? ", " : string.Empty).Append(sleepers[i].Name);
                }
                else if (sleepers[i].Kind == Kind.Parked && kind == (int)Kind.Parked && Vehicles != null && sleepers[i].Root != null && awake.Length < 1500)
                {
                    awake.Append(awake.Length > 0 ? "; " : " Awake: ").Append(sleepers[i].Name).Append(" (").Append(Vehicles.WhyAwake(sleepers[i].Root)).Append(')');
                }
            }

            return "Optimizer: " + name + " is " + (KindOn[kind] ? "on" : "off") + "; asleep " + asleep[kind].ToString(CultureInfo.InvariantCulture) + " of "
                + known[kind].ToString(CultureInfo.InvariantCulture) + (names.Length > 0 ? ": " + names : string.Empty) + "." + awake;
        }
    }
}
