using System.Globalization;
using System.Text;
using HutongGames.PlayMaker;
using SummerSync.Core.Logging;
using SummerSync.Core.Vehicles;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// A measurement of the local hand at the car: a part held at its own slot's trigger for a while that the trigger does not
    /// take is written down once, with the trigger's state and what the game asks first (a battery goes in only with both cable
    /// shoes loose: "trigger_battery :: Assembly", state "Check shoes", dump of 2026-10-15). A player who could not put a battery
    /// in sent only "cant attach battery" (a session of 2026-11-29), and the log said nothing of the car then.
    /// </summary>
    internal sealed partial class PartSync
    {
        private const string HandPivotPath = "Pivot/AnimPivot/Camera/FPSCamera/1Hand_Assemble/ItemPivot";
        private const double ReachLookSeconds = 0.5;
        private const double ReachSaySeconds = 2.0;

        // The game's triggers are small (a sphere of 2 cm for the battery, decoded level): a part held this near is at it.
        private const float ReachDistance = 0.3f;
        private const int ReachMostLines = 12;

        private Transform handPivot;
        private double nextReachLook;
        private GameObject reachThing;
        private int reachSlot = -1;
        private double reachSince;
        private bool reachSaid;
        private int reachLines;

        private void WatchReach(double now)
        {
            if (now < nextReachLook || reachLines >= ReachMostLines || player == null || car == null || slots == null)
            {
                return;
            }

            nextReachLook = now + ReachLookSeconds;

            // Unity's null check is also true for a destroyed object.
            if (handPivot == null)
            {
                handPivot = player.Find(HandPivotPath);
            }

            GameObject held = null;
            for (int i = 0; handPivot != null && i < handPivot.childCount; i++)
            {
                Transform child = handPivot.GetChild(i);
                if (child.gameObject.activeInHierarchy && child.CompareTag("PART"))
                {
                    held = child.gameObject;
                    break;
                }
            }

            int slotAt = -1;
            int triggerAt = -1;
            float nearest = ReachDistance;
            for (int s = 0; held != null && s < slots.Length; s++)
            {
                Slot slot = slots[s];
                if (!slot.Steps || slot.Entry.Triggers == null || GameInstalled(slot))
                {
                    continue;
                }

                PartTrigger[] triggers = slot.Entry.Triggers;
                for (int t = 0; t < triggers.Length; t++)
                {
                    if (triggers[t].Part != held.name)
                    {
                        continue;
                    }

                    Transform at = Resolve(triggers[t].Place, slot.Corner);
                    float distance = at == null ? float.MaxValue : Vector3.Distance(at.position, held.transform.position);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        slotAt = s;
                        triggerAt = t;
                    }
                }
            }

            if (slotAt < 0 || held != reachThing || slotAt != reachSlot)
            {
                reachThing = slotAt < 0 ? null : held;
                reachSlot = slotAt;
                reachSince = now;
                reachSaid = false;
                return;
            }

            if (reachSaid || now - reachSince < ReachSaySeconds)
            {
                return;
            }

            reachSaid = true;
            reachLines++;
            log.Info(Category, ReachText(slots[slotAt], triggerAt, held, nearest, now - reachSince));
        }

        private string ReachText(Slot slot, int which, GameObject held, float distance, double seconds)
        {
            PartTrigger trigger = slot.Entry.Triggers[which];
            Transform at = Resolve(trigger.Place, slot.Corner);
            PlayMakerFSM assembly = at == null ? null : DoorSync.FindMachine(at, AssemblyMachine);
            var text = new StringBuilder();
            text.Append("Car: the local hand has held '").Append(held.name).Append('\'');
            ushort id = objects.SharedIdOf(held);
            if (id != 0)
            {
                text.Append(" (#").Append(id.ToString(CultureInfo.InvariantCulture)).Append(')');
            }

            text.Append(' ').Append(distance.ToString("0.00", CultureInfo.InvariantCulture)).Append(" m from the trigger of '").Append(slot.Entry.Name)
                .Append("' for ").Append(seconds.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s and it is not in; the trigger ");
            if (assembly == null)
            {
                text.Append("has no machine '").Append(AssemblyMachine).Append('\'');
            }
            else
            {
                text.Append("is in '").Append(assembly.ActiveStateName).Append('\'')
                    .Append(assembly.gameObject.activeInHierarchy ? string.Empty : ", switched off")
                    .Append(assembly.enabled ? string.Empty : ", its machine off");
            }

            PartRequirement[] requires = trigger.Requires;
            for (int r = 0; requires != null && r < requires.Length; r++)
            {
                Slot record = SlotOf(requires[r].Entry);
                FsmBool value = record == null || record.Data == null ? null : record.Data.FsmVariables.FindFsmBool(requires[r].Variable);
                text.Append(r == 0 ? "; the game asks for " : ", ").Append('\'').Append(requires[r].Entry).Append("' ").Append(requires[r].Variable)
                    .Append(' ').Append(requires[r].Value ? "true" : "false").Append(": it is ")
                    .Append(value == null ? "not to be read" : value.Value == requires[r].Value ? (value.Value ? "true" : "false") : (value.Value ? "TRUE" : "FALSE"));
            }

            text.Append("; the car's physics runs ").Append(vehicles.SimulatesRoot(car) ? "here" : "in another game").Append('.');
            return text.ToString();
        }
    }
}
