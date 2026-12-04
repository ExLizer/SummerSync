using System;
using System.Collections.Generic;

namespace SummerSync.Core.Mods
{
    /// <summary>Whose game has another optimizer, as a notice names them.</summary>
    public enum OptimizerOwner
    {
        /// <summary>This game.</summary>
        Local,

        /// <summary>The host of the session, said to a guest.</summary>
        Host,

        /// <summary>A guest, said to the host by the guest's name.</summary>
        Guest,
    }

    /// <summary>
    /// The mods that switch off what is far from the local player: MOP - Revival and the MOP it comes from. They measure
    /// every distance to the player of their own game and know nothing of a session, so in one they can switch off what
    /// another player needs (the host's traffic, a vehicle this game simulates for someone else), make dynamic the copies
    /// this mod keeps kinematic, and read and write the save in the game's own folder instead of the session's world.
    /// And two optimizers over the same objects undo each other, so this mod's own does not start next to one.
    ///
    /// Here: which mods those are, and what a player and the log are told. Pure text; who has what comes from the lists
    /// of mods the session already carries (<see cref="ModListReplication"/>).
    /// </summary>
    public static class OtherOptimizers
    {
        /// <summary>The mod loader's ID of MOP - Revival.</summary>
        public const string Revival = "MOPR";

        /// <summary>The mod loader's ID of the original MOP.</summary>
        public const string Original = "MOP";

        private static readonly string[] Ids = { Revival, Original };

        /// <summary>Whether a mod with that ID is one of them. IDs are compared as the mod loader does, case and all.</summary>
        public static bool Is(string id)
        {
            return Array.IndexOf(Ids, id) >= 0;
        }

        /// <summary>The first of them in a list of mods (MOP - Revival before the original), or null.</summary>
        public static ModEntry Find(IList<ModEntry> mods)
        {
            if (mods == null)
            {
                return null;
            }

            for (int id = 0; id < Ids.Length; id++)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] != null && mods[i].Id == Ids[id])
                    {
                        return mods[i];
                    }
                }
            }

            return null;
        }

        /// <summary>The mod as players know it, whatever name its build gives itself.</summary>
        public static string Product(ModEntry mod)
        {
            return mod != null && mod.Id == Original ? "MOP" : "MOP - Revival";
        }

        /// <summary>
        /// What a player in a session is told when a game of it has one of them: whose, that it is not compatible and
        /// why, and what to do. One line, for the lobby's box and the chat.
        /// </summary>
        /// <param name="name">The guest's name, for <see cref="OptimizerOwner.Guest"/>.</param>
        public static string SessionNotice(ModEntry mod, OptimizerOwner owner, string name, bool spanish)
        {
            string product = Product(mod);
            if (spanish)
            {
                string who = owner == OptimizerOwner.Local ? "Tenés " + product + " activo"
                    : owner == OptimizerOwner.Host ? "El anfitrión tiene " + product + " activo"
                    : name + " tiene " + product + " activo";
                string what = owner == OptimizerOwner.Local ? "Conviene desactivarlo para jugar en sesión." : "Conviene que lo desactive para jugar en sesión.";
                return who + ": no es compatible con una sesión de SummerSync. Puede apagar cosas que otro jugador necesita y tocar el guardado. " + what;
            }

            string has = owner == OptimizerOwner.Local ? "You have " + product + " switched on"
                : owner == OptimizerOwner.Host ? "The host has " + product + " switched on"
                : name + " has " + product + " switched on";
            string todo = owner == OptimizerOwner.Local ? "Switch it off to play in a session." : "They should switch it off to play in a session.";
            return has + ": it is not compatible with a SummerSync session. It can switch off things another player needs and touch the save. " + todo;
        }

        /// <summary>The same for the log, in English, with the mod's version and ID.</summary>
        /// <param name="who">Whose game, as the line should name it ("this game", "the host", "player 2 'Ana'").</param>
        public static string SessionLog(ModEntry mod, string who)
        {
            return "Mods: " + who + " has " + Describe(mod) + " loaded and switched on. It is not compatible with a session: it measures every distance to its own game's player, "
                + "so it can switch off what another player needs, make this mod's kinematic copies dynamic, and read and write the save in the game's own folder. "
                + "It should be switched off to play in a session.";
        }

        /// <summary>What a player is told when this mod's own optimizer is asked for with one of them in the game.</summary>
        public static string RefusalNotice(ModEntry mod, bool spanish)
        {
            string product = Product(mod);
            return spanish
                ? "El optimizador de SummerSync no arranca con " + product + " activo: dos optimizadores sobre los mismos objetos se pisan. Desactivá uno de los dos."
                : "SummerSync's optimizer does not start with " + product + " switched on: two optimizers over the same objects undo each other. Switch one of them off.";
        }

        /// <summary>The same for the log.</summary>
        public static string RefusalLog(ModEntry mod)
        {
            return "Optimizer: asked for, but " + Describe(mod) + " is loaded and switched on, and two optimizers over the same objects undo each other. It stays off.";
        }

        private static string Describe(ModEntry mod)
        {
            return Product(mod) + (mod != null && mod.Version.Length > 0 ? " " + mod.Version : string.Empty) + " [" + (mod == null ? Revival : mod.Id) + "]";
        }
    }
}
