using System;
using System.Collections.Generic;

namespace SummerSync.Core.Mods
{
    /// <summary>
    /// The other multiplayer mods: Our Summer Car (its client is built on MSCMP's code) and MSCMP itself. Each adds its own
    /// actions to the game's PlayMaker machines and sends the world its own way; next to this mod both change the same
    /// machines, and Our Summer Car's actions throw in every state they run in when its own session is not there (thousands
    /// of NullReferenceExceptions in a player's output_log). Said like the other optimizers (<see cref="OtherOptimizers"/>):
    /// whose game has it and what to do.
    /// </summary>
    public static class OtherMultiplayer
    {
        /// <summary>The mod loader's ID of Our Summer Car.</summary>
        public const string OurSummerCar = "OSC";

        private const string Mscmp = "MSCMP";

        /// <summary>Whether that mod is one of them: by its ID, or by a name that says MSCMP.</summary>
        public static bool Is(ModEntry mod)
        {
            return mod != null
                && (mod.Id == OurSummerCar || string.Equals(mod.Id, Mscmp, StringComparison.OrdinalIgnoreCase)
                    || (mod.Name ?? string.Empty).IndexOf(Mscmp, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>The first of them in a list of mods, or null.</summary>
        public static ModEntry Find(IList<ModEntry> mods)
        {
            if (mods == null)
            {
                return null;
            }

            for (int i = 0; i < mods.Count; i++)
            {
                if (Is(mods[i]))
                {
                    return mods[i];
                }
            }

            return null;
        }

        /// <summary>The mod as players know it.</summary>
        public static string Product(ModEntry mod)
        {
            if (mod == null || mod.Id == OurSummerCar)
            {
                return "Our Summer Car";
            }

            return mod.Name.Length > 0 ? mod.Name : mod.Id;
        }

        /// <summary>What a player is told when a game of the session has one: whose, why it does not go with this mod, what to do.</summary>
        /// <param name="name">The guest's name, for <see cref="OptimizerOwner.Guest"/>.</param>
        public static string SessionNotice(ModEntry mod, OptimizerOwner owner, string name, bool spanish)
        {
            string product = Product(mod);
            if (spanish)
            {
                string who = owner == OptimizerOwner.Local ? "Tenés " + product + " activo"
                    : owner == OptimizerOwner.Host ? "El anfitrión tiene " + product + " activo"
                    : name + " tiene " + product + " activo";
                string what = owner == OptimizerOwner.Local ? "Desactivalo para jugar con SummerSync." : "Conviene que lo desactive para jugar con SummerSync.";
                return who + ": es otro mod multijugador. Con SummerSync los dos cambian las mismas máquinas del juego y mandan el mundo cada uno a su manera, y da errores y cosas que no coinciden. " + what;
            }

            string has = owner == OptimizerOwner.Local ? "You have " + product + " switched on"
                : owner == OptimizerOwner.Host ? "The host has " + product + " switched on"
                : name + " has " + product + " switched on";
            string todo = owner == OptimizerOwner.Local ? "Switch it off to play with SummerSync." : "They should switch it off to play with SummerSync.";
            return has + ": it is another multiplayer mod. With SummerSync both change the same machines of the game and send the world each their own way, which gives errors and things that do not match. " + todo;
        }

        /// <summary>The same for the log, in English, with the mod's version and ID.</summary>
        /// <param name="who">Whose game ("this game", "the host", "player 2 'Ana'").</param>
        public static string SessionLog(ModEntry mod, string who)
        {
            string described = Product(mod) + (mod != null && mod.Version.Length > 0 ? " " + mod.Version : string.Empty) + " [" + (mod == null ? OurSummerCar : mod.Id) + "]";
            return "Mods: " + who + " has " + described + " loaded and switched on: another multiplayer mod, built on MSCMP. It adds its own actions to the game's "
                + "PlayMaker machines (MSCMP.Game.EventHook) and sends the world its own way; with this mod both change the same machines. It should be switched off to "
                + "play with SummerSync.";
        }
    }
}
