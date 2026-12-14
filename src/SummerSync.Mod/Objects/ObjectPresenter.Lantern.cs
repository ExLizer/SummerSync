using System;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Objects;
using SummerSync.Unity.World;

namespace SummerSync.Unity.Objects
{
    /// <summary>
    /// The oil lantern, lit or not, as part of the thing's news (ObjectPresenter.Items).
    ///
    /// What is assumed about the game (decoded level of 2026-10-18, "ITEMS/lantern(itemx) :: Use"; docs/GAME_NOTES.md): lit
    /// or not is the machine's state, not a variable. "LIGHT UP" goes to "ON", which sets "Burning" to 0, rolls "Burntime"
    /// between 60 and 240 s and switches its child "light" on, then waits in "Wait player 2" (counting "Burning" up while
    /// the mouse is off it) and "Wait button 2" ("SET LIGHT OFF"). It goes to "OFF", which switches the light off, when
    /// clicked, past "Burntime", or lower than -4.5; "OFF" goes on to "Wait player".
    ///
    /// Each game rolls its own "Burntime" and counts its own "Burning", so those are not news. Lit or not is: whichever game
    /// lights it or puts it out says so, and the others go to the same state the game's way. A copy lit because another
    /// game said so burns until that game says it is out: it is that game's "Burntime" that counts.
    /// </summary>
    internal sealed partial class ObjectPresenter
    {
        private const string LanternName = "lantern(itemx)";
        private const string LanternPrefix = "State:";
        private const string LitValue = LanternPrefix + "Lit";
        private const string LanternOnState = "ON";
        private const string LanternOffState = "OFF";
        private const string LanternOnEvent = "SUMMERSYNC LANTERN ON";
        private const string LanternOffEvent = "SUMMERSYNC LANTERN OFF";
        private const string BurntimeVariable = "Burntime";

        // Far longer than a session: the game that lit it puts it out.
        private const float BurnsUntilTold = 1000000f;

        private static readonly string[] LitStates = { "ON", "Wait player 2", "Wait button 2" };

        // Whether the thing is the lantern: its name is read once (Unity makes a new text each time it is read).
        private static bool IsLantern(Tracked item)
        {
            if (!item.LanternSearched)
            {
                item.LanternSearched = true;
                item.Lantern = item.Transform.name == LanternName;
            }

            return item.Lantern;
        }

        private static bool Lit(PlayMakerFSM use)
        {
            return Array.IndexOf(LitStates, use.ActiveStateName) >= 0;
        }

        // Lit or not, added to the thing's text and values.
        private void ReadLantern(PlayMakerFSM use, List<ItemValue> values)
        {
            bool lit = Lit(use);
            itemText.Append('|').Append(LitValue).Append(lit ? "=1" : "=0");
            if (values != null)
            {
                values.Add(ItemValue.Bool(LitValue, lit));
            }
        }

        // Another game's lantern: lit or put out here too, through the game's own states.
        private void ApplyLantern(Tracked item, PlayMakerFSM use, IList<ItemValue> values)
        {
            if (use == null || !IsLantern(item))
            {
                return;
            }

            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].Name == LitValue && values[i].Kind == ItemWire.KindBool)
                {
                    TurnLantern(item, use, values[i].Whole != 0);
                    return;
                }
            }
        }

        private void TurnLantern(Tracked item, PlayMakerFSM use, bool wanted)
        {
            if (Lit(use) == wanted)
            {
                return;
            }

            if (use.enabled && use.gameObject.activeInHierarchy)
            {
                try
                {
                    if (!item.LanternHooked)
                    {
                        item.LanternHooked = true;
                        if (DoorSync.HasState(use, LanternOnState) && !DoorSync.HasGlobalTransition(use, LanternOnEvent))
                        {
                            use.AddGlobalTransition(LanternOnEvent, LanternOnState);
                        }

                        if (DoorSync.HasState(use, LanternOffState) && !DoorSync.HasGlobalTransition(use, LanternOffEvent))
                        {
                            use.AddGlobalTransition(LanternOffEvent, LanternOffState);
                        }
                    }

                    use.SendEvent(wanted ? LanternOnEvent : LanternOffEvent);
                }
                catch (Exception exception)
                {
                    if (!item.LanternComplained)
                    {
                        item.LanternComplained = true;
                        log.Warning(LogCategory.Fsm, "Could not turn the lantern " + (wanted ? "on" : "off") + ": " + exception.Message);
                    }
                }
            }

            if (wanted && Lit(use))
            {
                FsmFloat burntime = use.FsmVariables.FindFsmFloat(BurntimeVariable);
                if (burntime != null)
                {
                    burntime.Value = BurnsUntilTold;
                }
            }

            if (Lit(use) != wanted && !item.LanternComplained)
            {
                item.LanternComplained = true;
                log.Warning(LogCategory.Fsm, "The lantern did not go " + (wanted ? "on" : "off") + " when told to (state '" + use.ActiveStateName + "', " + (use.enabled ? "on" : "off") + "); it stays as it is here.");
            }
        }
    }
}
