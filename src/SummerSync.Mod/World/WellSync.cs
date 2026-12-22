using System.Collections.Generic;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.World;
using SummerSync.Unity.Players;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The hand pumps of the wells: pumped in one game, pumped in every game, so that everyone sees the lever move, hears it and
    /// can drink from the water that comes out.
    ///
    /// What is assumed about the game (docs/GAME_NOTES.md): each well is ".../WaterWell/Functions/Trigger" with a machine "Use".
    /// A click takes it to "Move lever", which plays the sound and the lever's animation and adds to the time the water runs;
    /// after a few of them the water object is switched on, and each game's own player drinks from it by standing in it.
    ///
    /// Each stroke is told, and the others take their machine to the same state. A well whose surroundings the game has switched
    /// off (its player is far) has nothing to show, and strokes from before a player joined are not repeated.
    /// </summary>
    internal sealed class WellSync
    {
        private const string Key = "well/";
        private const string Below = "/WaterWell/Functions/Trigger";
        private const string PumpMachine = "Use";
        private const string PumpState = "Move lever";
        private const string PumpEvent = "SUMMERSYNC PUMP";
        private const double SearchInterval = 2.0;

        private static readonly string[] Places =
        {
            "MAP", "RYKIPOHJA", "COTTAGE/LOD", "CABIN/LOD", "MAP/Buildings/DINGONBIISI/autiotalo/LOD",
            "JOBS/HouseShit1/LOD", "JOBS/HouseShit2/LOD", "JOBS/HouseShit3/LOD", "JOBS/HouseShit4/LOD", "JOBS/HouseShit5/LOD",
            "JOBS/Mummola/LOD", "JOBS/HouseDrunk/LOD", "JOBS/Farm/LOD",
        };

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly List<Well> wells = new List<Well>();
        private TallyReplication current;
        private double nextSearch;
        private int told;
        private int shown;

        public WellSync(Logger log, NetworkManager manager)
        {
            this.log = log;
            this.manager = manager;
            for (int i = 0; i < Places.Length; i++)
            {
                wells.Add(new Well { Place = Places[i] });
            }
        }

        /// <summary>Once per frame, after the game's machines. <paramref name="localPlayer"/> is the player's root object, or null without a world.</summary>
        public void LateUpdate(double now, Transform localPlayer)
        {
            TallyReplication tallies = localPlayer == null ? null : manager.Tallies;
            if (tallies != current)
            {
                if (current != null)
                {
                    current.StateWanted -= OnStateWanted;
                }

                current = tallies;
                nextSearch = now;
                told = 0;
                shown = 0;
                for (int i = 0; i < wells.Count; i++)
                {
                    wells[i].Strokes = 0;
                }

                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
                }
            }

            if (current == null)
            {
                return;
            }

            if (now >= nextSearch)
            {
                nextSearch = now + SearchInterval;
                Search();
            }

            for (int i = 0; i < wells.Count; i++)
            {
                Well well = wells[i];
                if (well.Strokes == 0)
                {
                    continue;
                }

                well.Strokes = 0;
                current.Set(Key + well.Place, new[] { (int)((long)(now * 1000.0) & 0x7FFFFFFF) });
                if (told++ == 0)
                {
                    log.Info(LogCategory.Fsm, "Wells: this player pumps the well of '" + well.Place + "'; the others are told, now and from here on.");
                }
            }
        }

        // A machine is only listened to once the game has it running: one that never ran is not ready to take a listener.
        private void Search()
        {
            for (int i = 0; i < wells.Count; i++)
            {
                Well well = wells[i];

                // Unity's null check is also true for a destroyed object.
                if (well.Machine != null || well.Unlike)
                {
                    continue;
                }

                Transform trigger = Characters.Find(well.Place + Below);
                if (trigger == null || !trigger.gameObject.activeInHierarchy)
                {
                    continue;
                }

                PlayMakerFSM machine = DoorSync.FindMachine(trigger, PumpMachine);
                if (machine == null || !machine.enabled || string.IsNullOrEmpty(machine.ActiveStateName))
                {
                    continue;
                }

                if (!DoorSync.HasState(machine, PumpState) || !machine.FsmInject(PumpState, () => OnStroke(well), false, 0, false))
                {
                    well.Unlike = true;
                    log.Warning(LogCategory.Fsm, "Wells: the pump of '" + well.Place + "' has no state '" + PumpState + "' to listen to: it is not shared.");
                    continue;
                }

                if (!DoorSync.HasGlobalTransition(machine, PumpEvent))
                {
                    machine.AddGlobalTransition(PumpEvent, PumpState);
                }

                well.Machine = machine;
            }
        }

        // From the game's machine, as the lever starts to move.
        private void OnStroke(Well well)
        {
            if (current != null && !well.ByAnother)
            {
                well.Strokes++;
            }
        }

        private void OnStateWanted(string key, int[] values)
        {
            if (values.Length == 0 || current.CatchingUp || !key.StartsWith(Key, System.StringComparison.Ordinal))
            {
                return;
            }

            for (int i = 0; i < wells.Count; i++)
            {
                Well well = wells[i];
                if (key != Key + well.Place)
                {
                    continue;
                }

                if (well.Machine == null || !well.Machine.enabled || !well.Machine.gameObject.activeInHierarchy)
                {
                    return;
                }

                // The state is entered inside the call.
                well.ByAnother = true;
                try
                {
                    well.Machine.SendEvent(PumpEvent);
                }
                finally
                {
                    well.ByAnother = false;
                }

                if (shown++ == 0)
                {
                    log.Info(LogCategory.Fsm, "Wells: another player pumps the well of '" + well.Place + "'; it is pumped here too, now and from here on.");
                }

                return;
            }
        }

        private sealed class Well
        {
            public string Place;
            public PlayMakerFSM Machine;

            /// <summary>Not made as expected: left alone.</summary>
            public bool Unlike;

            /// <summary>Strokes of the local player not told yet.</summary>
            public int Strokes;

            /// <summary>The stroke now is another player's.</summary>
            public bool ByAnother;
        }
    }
}
