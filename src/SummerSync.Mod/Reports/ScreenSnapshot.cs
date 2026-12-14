using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HutongGames.PlayMaker;
using MSCLoader;
using SummerSync.Unity.Players;
using UnityEngine;

namespace SummerSync.Unity.Reports
{
    /// <summary>
    /// What is on the screen and who has the keyboard when a bug report is made, for the reports that say only "the screen
    /// is black" or "a window does not close": the cameras that draw, the effects on the player's camera that can cover the
    /// picture, the canvases that are on (another mod's loading screen is one), the game's own flags of a player who cannot
    /// act, whether MSCLoader's console is open and which key closes it, and whether the mod holds the keyboard.
    ///
    /// Only reads. MSCLoader keeps its console in internal members, read by reflection; what cannot be read is said so.
    /// </summary>
    internal static class ScreenSnapshot
    {
        private const int Most = 12;

        private static readonly string[] Flags =
        {
            "PlayerSleeps", "PlayerInMenu", "PlayerStop", "PlayerComputer", "PlayerDead", "PlayerInCar", "PlayerSeated", "OptionsMenu",
        };

        public static void Append(StringBuilder text)
        {
            text.Append("Screen and keyboard:\n");
            Cameras(text);
            Effects(text);
            Canvases(text);
            Game(text);
            Console(text);
            text.Append("  The mod: chat ").Append(ChatInput.Holding ? "open, the game's keyboard held" : "closed")
                .Append("; a window of the mod's typed in ").Append(ChatInput.WindowHolding ? "open, the game's keyboard held" : "not open")
                .Append("; the character window ").Append(ChatInput.PickerHolding ? "open, the game's keyboard held" : "not open in the world")
                .Append("; cursor ").Append(Cursor.visible ? "shown" : "hidden").Append(", ").Append(Cursor.lockState).Append('\n');
        }

        private static void Cameras(StringBuilder text)
        {
            Camera[] cameras = Camera.allCameras;
            Array.Sort(cameras, (a, b) => a.depth.CompareTo(b.depth));
            text.Append("  Cameras drawing: ").Append(cameras.Length);
            for (int i = 0; i < cameras.Length && i < Most; i++)
            {
                Camera camera = cameras[i];
                text.Append(i == 0 ? ": " : "; ").Append('\'').Append(camera.name).Append("' depth ").Append(camera.depth.ToString("0.#", CultureInfo.InvariantCulture))
                    .Append(' ').Append(camera.clearFlags).Append(" mask ").Append(camera.cullingMask.ToString("X8", CultureInfo.InvariantCulture));
                if (camera.targetTexture != null)
                {
                    text.Append(" into a texture");
                }

                if (camera.farClipPlane < 10f)
                {
                    text.Append(" far ").Append(camera.farClipPlane.ToString("0.##", CultureInfo.InvariantCulture));
                }
            }

            Camera main = Camera.main;
            text.Append(main == null ? ". No main camera.\n" : ". The main one is '" + main.name + "'.\n");
        }

        // The effects of the main camera that are on, with the numbers of the ones that can hide everything.
        private static void Effects(StringBuilder text)
        {
            Camera main = Camera.main;
            if (main == null)
            {
                return;
            }

            Behaviour[] all = main.GetComponents<Behaviour>();
            var on = new List<string>();
            for (int i = 0; i < all.Length; i++)
            {
                Behaviour effect = all[i];
                if (effect == null || !effect.enabled || effect is Camera || effect is PlayMakerFSM || effect is AudioListener || effect is GUILayer || effect is FlareLayer)
                {
                    continue;
                }

                string name = effect.GetType().Name;
                string number = Number(effect, "intensity") ?? Number(effect, "blurAmount") ?? Number(effect, "strengthX");
                on.Add(number == null ? name : name + " (" + number + ")");
            }

            text.Append("  Its effects that are on: ").Append(on.Count == 0 ? "none" : string.Join(", ", on.ToArray())).Append('\n');
        }

        private static string Number(Behaviour effect, string field)
        {
            FieldInfo info = effect.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public);
            if (info == null || info.FieldType != typeof(float))
            {
                return null;
            }

            return field + " " + ((float)info.GetValue(effect)).ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static void Canvases(StringBuilder text)
        {
            Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
            int shown = 0;
            text.Append("  Canvases on: ");
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas canvas = canvases[i];
                if (canvas == null || !canvas.enabled || !canvas.isRootCanvas)
                {
                    continue;
                }

                if (shown < Most)
                {
                    text.Append(shown == 0 ? string.Empty : "; ").Append('\'').Append(canvas.name).Append("' ").Append(canvas.renderMode).Append(" order ").Append(canvas.sortingOrder)
                        .Append(", ").Append(ActiveChildren(canvas.transform)).Append(" child(ren) on");
                }

                shown++;
            }

            text.Append(shown == 0 ? "none" : shown > Most ? "; and " + (shown - Most) + " more" : string.Empty).Append('\n');
        }

        private static int ActiveChildren(Transform at)
        {
            int count = 0;
            for (int i = 0; i < at.childCount; i++)
            {
                if (at.GetChild(i).gameObject.activeSelf)
                {
                    count++;
                }
            }

            return count;
        }

        private static void Game(StringBuilder text)
        {
            text.Append("  The game: time scale ").Append(Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture)).Append("; of its flags of a player who cannot act, set: ");
            int set = 0;
            for (int i = 0; i < Flags.Length; i++)
            {
                FsmBool flag = FsmVariables.GlobalVariables.FindFsmBool(Flags[i]);
                if (flag != null && flag.Value)
                {
                    text.Append(set++ == 0 ? string.Empty : ", ").Append(Flags[i]);
                }
            }

            text.Append(set == 0 ? "none\n" : "\n");
        }

        private static void Console(StringBuilder text)
        {
            text.Append("  MSCLoader's console: ");
            try
            {
                const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo view = typeof(ModConsole).GetField("console", Any);
                object console = view == null ? null : view.GetValue(null);
                FieldInfo containerField = console == null ? null : console.GetType().GetField("viewContainer", Any);
                var container = containerField == null ? null : containerField.GetValue(console) as GameObject;
                text.Append(container == null ? "not found" : container.activeInHierarchy ? "OPEN" : "closed");

                Mod owner = null;
                List<Mod> mods = ModLoader.LoadedMods;
                for (int i = 0; mods != null && i < mods.Count; i++)
                {
                    if (mods[i] != null && mods[i].ID == "MSCLoader_Console")
                    {
                        owner = mods[i];
                    }
                }

                FieldInfo keyField = owner == null ? null : owner.GetType().GetField("consoleKey", Any);
                var key = keyField == null ? null : keyField.GetValue(owner) as SettingsKeybind;
                if (key == null)
                {
                    text.Append("; its key could not be read");
                }
                else
                {
                    text.Append("; the key that opens and closes it: ").Append(key.GetModifierValue == KeyCode.None ? string.Empty : key.GetModifierValue + " + ").Append(key.GetKeyValue);
                }
            }
            catch (Exception exception)
            {
                text.Append("could not be read (").Append(exception.GetType().Name).Append(')');
            }

            text.Append('\n');
        }
    }
}
