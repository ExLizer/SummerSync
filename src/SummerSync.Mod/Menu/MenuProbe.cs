using System;
using System.Reflection;
using System.Text;
using HutongGames.PlayMaker;
using UnityEngine;

namespace SummerSync.Unity.Menu
{
    /// <summary>
    /// How the game's main menu is, for the log when it does not do what the mod waits for (CONTINUE not shown, NEW GAME
    /// without its licence). Another mod that changes the menu shows here: its own objects and machines, or the game's
    /// actions replaced by its own.
    /// </summary>
    internal static class MenuProbe
    {
        /// <summary>Each object of the menu's column, whether it is on, and the state of each of its machines.</summary>
        public static string Buttons()
        {
            try
            {
                GameObject buttons = GameObject.Find("Interface/Buttons");
                if (buttons == null)
                {
                    return "'Interface/Buttons' is not there" + (GameObject.Find("Interface") == null ? ", nor 'Interface'" : string.Empty) + ".";
                }

                var text = new StringBuilder("'Interface/Buttons' ").Append(buttons.activeInHierarchy ? "on" : "off").Append(Machines(buttons)).Append(':');
                Transform column = buttons.transform;
                for (int i = 0; i < column.childCount; i++)
                {
                    Transform child = column.GetChild(i);
                    text.Append(i == 0 ? " " : "; ").Append(child.name).Append(child.gameObject.activeSelf ? " on" : " off").Append(Machines(child.gameObject));
                }

                return text.Append('.').ToString();
            }
            catch (Exception exception)
            {
                return "the menu could not be read (" + exception.GetType().Name + ").";
            }
        }

        /// <summary>
        /// A state's actions by their full type names (a namespace other than PlayMaker's is another mod's), and what each
        /// <c>ActivateGameObject</c> switches: whether it names an object, and whether that object is still there.
        /// </summary>
        public static string Actions(FsmState state)
        {
            if (state == null)
            {
                return "no state";
            }

            try
            {
                FsmStateAction[] actions = state.Actions;
                var text = new StringBuilder();
                text.Append(actions.Length).Append(" action(s)");
                for (int i = 0; i < actions.Length; i++)
                {
                    FsmStateAction action = actions[i];
                    text.Append(i == 0 ? ": " : ", ");
                    if (action == null)
                    {
                        text.Append("null");
                        continue;
                    }

                    text.Append(action.GetType().FullName).Append(action.Enabled ? string.Empty : " (off)");
                    if (action.GetType().Name == "ActivateGameObject")
                    {
                        FieldInfo field = action.GetType().GetField("gameObject", BindingFlags.Public | BindingFlags.Instance);
                        var owner = field == null ? null : field.GetValue(action) as FsmOwnerDefault;
                        GameObject target = owner == null || owner.GameObject == null ? null : owner.GameObject.Value;
                        text.Append(owner == null ? " [no object]" : owner.OwnerOption != OwnerDefaultOption.SpecifyGameObject ? " [its owner]"
                            : target == null ? " [an object that is gone or never set]" : " [" + target.name + "]");
                    }
                }

                return text.ToString();
            }
            catch (Exception exception)
            {
                return "the actions could not be read (" + exception.GetType().Name + ")";
            }
        }

        private static string Machines(GameObject obj)
        {
            PlayMakerFSM[] machines = obj.GetComponents<PlayMakerFSM>();
            if (machines.Length == 0)
            {
                return string.Empty;
            }

            var text = new StringBuilder(" (");
            for (int i = 0; i < machines.Length; i++)
            {
                PlayMakerFSM machine = machines[i];
                text.Append(i == 0 ? string.Empty : ", ").Append(machine.FsmName).Append(machine.enabled ? " in '" + machine.ActiveStateName + "'" : " off");
            }

            return text.Append(')').ToString();
        }
    }
}
