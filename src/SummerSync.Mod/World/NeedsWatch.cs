using System.Globalization;
using System.Text;
using HutongGames.PlayMaker;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Unity.Players;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The local player's needs, looked at: what they are now and how much they changed, in the log every ten minutes
    /// and in a bug report's snapshot; and a save the game could not read to the end, said to the player.
    ///
    /// What is assumed about the game (decoded level of 2026-10-18, "Database/PlayerDatabase :: Simulation";
    /// docs/GAME_NOTES.md): the needs are the globals "PlayerHunger", "PlayerThirst", "PlayerFatigue", "PlayerUrine",
    /// "PlayerStress", "PlayerDirtiness" and "PlayerDrunk". "Simulation" reads the save in its state "Load" (floats, then
    /// the player's names as strings, then two truth values), which it passes through when the world starts and after
    /// each save, and only then goes on to "Run simulation", which adds to them every 45 s. An action that throws leaves
    /// the state there for good: with a save whose names cannot be read (Easy Save: "Failed to read past end of
    /// stream"), the needs never change and the money is never counted as read.
    ///
    /// It only reads: nothing here writes to the game.
    /// </summary>
    internal sealed class NeedsWatch
    {
        private const string DatabasePath = "Database/PlayerDatabase";
        private const string DatabaseMachine = "Simulation";
        private const string LoadState = "Load";

        private const double SearchInterval = 2.0;

        // A state passed through in one frame: this long in it is the game stuck there.
        private const double StuckAfter = 20.0;

        // The first line once the save has been read, then every ten minutes.
        private const double FirstLogAfter = 60.0;
        private const double LogEvery = 600.0;

        private static readonly string[] Needs = { "PlayerHunger", "PlayerThirst", "PlayerFatigue", "PlayerUrine", "PlayerStress", "PlayerDirtiness", "PlayerDrunk" };
        private static readonly string[] Words = { "hunger", "thirst", "fatigue", "urine", "stress", "dirtiness", "drunk" };

        private static readonly Color NoticeColor = new Color(1f, 0.55f, 0.45f);

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly FsmFloat[] values = new FsmFloat[Needs.Length];
        private readonly float[] before = new float[Needs.Length];
        private readonly StringBuilder text = new StringBuilder(256);
        private bool inWorld;
        private PlayMakerFSM database;
        private double nextSearch;
        private double loadingSince;
        private bool stuckSaid;
        private double nextLog;
        private bool haveBefore;

        public NeedsWatch(Logger log, NetworkManager manager)
        {
            this.log = log;
            this.manager = manager;
        }

        /// <summary>
        /// Once per frame, after the game has moved everything. <paramref name="localPlayer"/> is the player's root object,
        /// or null while there is no game world.
        /// </summary>
        public void LateUpdate(double now, Transform localPlayer)
        {
            if (localPlayer == null)
            {
                inWorld = false;
                return;
            }

            if (!inWorld)
            {
                inWorld = true;
                database = null;
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = null;
                }

                nextSearch = now;
                loadingSince = -1.0;
                stuckSaid = false;
                haveBefore = false;
                nextLog = now + FirstLogAfter;
            }

            // Unity's null check is also true for a destroyed component.
            if ((database == null || values[0] == null) && now >= nextSearch)
            {
                nextSearch = now + SearchInterval;
                Search();
            }

            WatchLoad(now);
            if (now >= nextLog)
            {
                nextLog = now + LogEvery;
                LogNeeds();
            }
        }

        /// <summary>The local player's needs and the database's state, for a bug report's snapshot.</summary>
        public static void AppendSnapshot(StringBuilder text)
        {
            text.Append("Needs (this player):");
            FsmVariables globals = FsmVariables.GlobalVariables;
            for (int i = 0; i < Needs.Length; i++)
            {
                FsmFloat value = globals.FindFsmFloat(Needs[i]);
                text.Append(i == 0 ? " " : ", ").Append(Words[i]).Append(' ').Append(value == null ? "?" : value.Value.ToString("0.0", CultureInfo.InvariantCulture));
            }

            GameObject owner = GameObject.Find(DatabasePath);
            PlayMakerFSM machine = owner == null ? null : DoorSync.FindMachine(owner.transform, DatabaseMachine);
            text.Append("; the player database (").Append(DatabaseMachine).Append(") ").Append(machine == null ? "not found" : "in state '" + machine.ActiveStateName + "'").Append('\n');
        }

        private void Search()
        {
            FsmVariables globals = FsmVariables.GlobalVariables;
            for (int i = 0; i < Needs.Length; i++)
            {
                values[i] = globals.FindFsmFloat(Needs[i]);
            }

            GameObject owner = GameObject.Find(DatabasePath);
            database = owner == null ? null : DoorSync.FindMachine(owner.transform, DatabaseMachine);
        }

        // The save is read in one frame; a database that stays in "Load" could not read it to the end.
        private void WatchLoad(double now)
        {
            // Unity's null check is also true for a destroyed component.
            if (database == null || stuckSaid)
            {
                return;
            }

            if (database.ActiveStateName != LoadState)
            {
                loadingSince = -1.0;
                return;
            }

            if (loadingSince < 0.0)
            {
                loadingSince = now;
                return;
            }

            if (now - loadingSince < StuckAfter)
            {
                return;
            }

            stuckSaid = true;
            bool guest = manager.Mode == NetworkMode.Client;
            log.Warning(
                LogCategory.Fsm,
                "Needs: the game's player database ('" + DatabasePath + " :: " + DatabaseMachine + "') has been in '" + LoadState + "' for " + StuckAfter.ToString("0", CultureInfo.InvariantCulture)
                + " s: it could not read " + (guest ? "the host's" : "this world's") + " save to the end (the game's output_log.txt says which action threw). "
                + "The needs do not change in this game, and the money is not counted as read.");
            ChatBox.Notice(
                guest
                    ? Texts.Pick(
                        "The host's save could not be read to the end (its file is damaged): hunger, thirst and the other needs do not change in this game.",
                        "La partida del host no se pudo leer hasta el final (el archivo está dañado): el hambre, la sed y las demás necesidades no cambian en este juego.")
                    : Texts.Pick(
                        "This world's save could not be read to the end (its file is damaged): hunger, thirst and the other needs do not change in this game. Try an older copy from LOAD SAVE, or a new world.",
                        "La partida de este mundo no se pudo leer hasta el final (el archivo está dañado): el hambre, la sed y las demás necesidades no cambian en este juego. Probá con una copia anterior desde LOAD SAVE, o con un mundo nuevo."),
                NoticeColor);
        }

        // What the needs are, and how much each changed since the last line: the game's own simulation adds 1.42 to hunger
        // and 1.83 to thirst every 45 s of real time (18.9 and 24.4 in ten minutes); sleeping adds a fifth of the fatigue to
        // hunger, thirst and urine, eating and drinking take from them. With these lines, a report of needs that go up too
        // fast has the numbers.
        private void LogNeeds()
        {
            if (values[0] == null)
            {
                return;
            }

            text.Length = 0;
            text.Append("Needs: ");
            for (int i = 0; i < values.Length; i++)
            {
                float now = values[i] == null ? 0f : values[i].Value;
                text.Append(i == 0 ? string.Empty : ", ").Append(Words[i]).Append(' ').Append(now.ToString("0.0", CultureInfo.InvariantCulture));
                if (haveBefore)
                {
                    float change = now - before[i];
                    text.Append(" (").Append(change >= 0f ? "+" : string.Empty).Append(change.ToString("0.0", CultureInfo.InvariantCulture)).Append(')');
                }

                before[i] = now;
            }

            text.Append(haveBefore ? " in the last " + LogEvery.ToString("0", CultureInfo.InvariantCulture) + " s" : string.Empty)
                .Append("; the player database in '").Append(database == null ? "?" : database.ActiveStateName).Append("'.");
            haveBefore = true;
            log.Info(LogCategory.Player, text.ToString());
        }
    }
}
