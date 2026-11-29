using System.Collections.Generic;

namespace SummerSync.Core.Vehicles
{
    /// <summary>
    /// How hard each joint of a vehicle's parts holds as its game has it, while another machine runs the vehicle and the mod
    /// holds those joints so that none breaks here (whether a part comes off is the word of the game that runs it). A joint
    /// is known by a number (its instance id on the game side) and holds at <see cref="Held"/> while held.
    ///
    /// The game goes on setting how hard they hold: a part's "BoltCheck" writes its bolts' tightness × 1000 to its joint in
    /// every frame while it is bolted (a door's hinge: 1,100 N as it goes in, 32,000 N with its four bolts in). What it set
    /// last is what the joint holds at again once this machine runs the vehicle, and what a latch gives at while the local
    /// player shoves the part.
    ///
    /// Why (docs/GAME_NOTES.md, "La puerta del Satsuma que no entra y se cae sola", 2026-11-28): a guest's copy of the Satsuma
    /// had a door put in and bolted while the host ran the car; what the mod kept of its hinge was the 1,100 N it went in
    /// with, the guest opened the door, and the hinge was given those 1,100 N for the shove and broke.
    /// </summary>
    public sealed class HeldJoints
    {
        /// <summary>How hard a joint holds while held: what the mod writes, never a value of the game's.</summary>
        public const float Held = float.MaxValue;

        private readonly List<int> ids = new List<int>();
        private readonly List<float> forces = new List<float>();
        private readonly List<float> torques = new List<float>();

        /// <summary>How many joints are known.</summary>
        public int Count
        {
            get { return ids.Count; }
        }

        /// <summary>Whether a joint's break force or torque, read now, is the game's own (not what the mod wrote to hold it).</summary>
        public static bool IsGames(float value)
        {
            return value != Held;
        }

        /// <summary>
        /// Whether a joint of a part the local player shoves gives as the game made it, here where the vehicle is followed.
        /// A latch does (a door held open is shut by pushing it until its latch gives), the hinge that holds the part to the
        /// vehicle does not: whether a shove tears a part off is the word of the game that runs the vehicle, which opens and
        /// shuts the door its own way when told.
        /// </summary>
        public static bool GivesWhenShoved(bool holdsThePart)
        {
            return !holdsThePart;
        }

        /// <summary>The place of the joint <paramref name="id"/> among those known, or -1.</summary>
        public int IndexOf(int id)
        {
            return ids.IndexOf(id);
        }

        /// <summary>
        /// The joint <paramref name="id"/> read now, with its break force and torque as they stand: what the game set since
        /// it was last held is kept as the game's. Returns its place among those known; the caller then holds it at
        /// <see cref="Held"/>. A joint read for the first time keeps what it has (what the game made it with).
        /// </summary>
        public int Read(int id, float force, float torque)
        {
            int at = ids.IndexOf(id);
            if (at < 0)
            {
                ids.Add(id);
                forces.Add(force);
                torques.Add(torque);
                return ids.Count - 1;
            }

            if (IsGames(force))
            {
                forces[at] = force;
            }

            if (IsGames(torque))
            {
                torques[at] = torque;
            }

            return at;
        }

        /// <summary>The break force the game last set on the joint at that place.</summary>
        public float Force(int at)
        {
            return forces[at];
        }

        /// <summary>The break torque the game last set on the joint at that place.</summary>
        public float Torque(int at)
        {
            return torques[at];
        }

        /// <summary>Forgets every joint: they hold as the game has them again.</summary>
        public void Clear()
        {
            ids.Clear();
            forces.Clear();
            torques.Clear();
        }
    }
}
