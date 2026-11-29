using System.Collections.Generic;
using HutongGames.PlayMaker;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.World;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The fish trap: its catch is the host's, a fish taken out in one game is taken out in all of them, and its hatch is
    /// open or shut alike (<see cref="FishTrap"/>). The pike the fish becomes is made in every game by the trap's own maker
    /// (<see cref="SpawnSync"/>).
    ///
    /// What is assumed about the game (decoded level of 2026-10-18; docs/GAME_NOTES.md, "La trampa de peces y el regalo"): the
    /// trap is a loose thing, "ITEMS/fish trap(itemx)" until a hand lets go of it at the top of the scene. Its "Logic :: Logic"
    /// keeps the fish in "Fishes" (up to "MaxFish", 12) and, while the trap is under water near the lake's fishing grounds and
    /// its hatch shut, waits 1200 to 3600 s at random and, by a draw for the poorer grounds, catches one ("Trap fish": one more,
    /// and one of the fish under "HiddenFish" moved to "Fishes", where it shows). "PickFish :: Use", switched on only with the
    /// hatch open, takes one out ("Bool test": a fish of "Fishes" back to "HiddenFish", one less in "Fishes" and in "Index", and
    /// SPAWNITEM to the trap's maker, which makes the pike). The hatch is "HatchPivot/Trigger :: Use": "Bool test" plays its
    /// sound and turns "Open" over, and goes to "Open" or "Close", which play the hatch's animation and go back to "Wait player",
    /// where "PickFish" is switched on or off as "Open" says.
    ///
    /// In a client the trap's "Logic" is paused for the session, so that it catches nothing by itself, and its trap shows the
    /// host's number of fish. A fish taken out in a client's game is taken out by that game as it always is; the change is
    /// told, and the host's game takes one out of its own trap the way "PickFish" does, without the pike. Someone else's hatch
    /// is opened or shut here through its "Bool test", with its sound; on joining, straight to "Open" or "Close".
    ///
    /// Offline and in the loopback test nothing here touches the game.
    /// </summary>
    internal sealed class FishTrapSync
    {
        private static readonly string[] TrapPlaces = { "/ITEMS/fish trap(itemx)", "/fish trap(itemx)" };
        private const string LogicPath = "Logic";
        private const string LogicMachine = "Logic";
        private const string FishVariable = "Fishes";
        private const string IndexVariable = "Index";
        private const string MostVariable = "MaxFish";
        private const string ShownPath = "Fishes";
        private const string HiddenPath = "HiddenFish";
        private const string HatchPath = "HatchPivot/Trigger";
        private const string HatchMachine = "Use";
        private const string OpenVariable = "Open";
        private const string FlipState = "Bool test";
        private const string OpenState = "Open";
        private const string CloseState = "Close";
        private const string EventPrefix = "SUMMERSYNC TRAP ";
        private const double SearchInterval = 3.0;

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly List<Heard> heard = new List<Heard>();
        private TallyReplication current;
        private bool host;
        private bool found;
        private bool missingReported;
        private double nextSearch;
        private PausedMachine paused;
        private PlayMakerFSM logic;
        private PlayMakerFSM hatch;
        private FsmInt fish;
        private FsmInt index;
        private FsmInt most;
        private FsmBool open;
        private Transform shown;
        private Transform hidden;
        private int knownFish;
        private bool knownOpen;

        public FishTrapSync(Logger log, NetworkManager manager)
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
            TallyReplication tallies = localPlayer == null ? null : manager.Tallies;
            if (tallies != current)
            {
                if (current != null)
                {
                    current.StateWanted -= OnStateWanted;
                    current.ChangeWanted -= OnChangeWanted;
                }

                Release();
                current = tallies;
                host = manager.Mode == NetworkMode.Host;
                found = false;
                missingReported = false;
                nextSearch = now + SearchInterval;
                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
                    current.ChangeWanted += OnChangeWanted;
                }
            }

            if (current == null)
            {
                return;
            }

            if (!found)
            {
                if (now < nextSearch)
                {
                    return;
                }

                nextSearch = now + SearchInterval;
                Search();
                if (!found)
                {
                    return;
                }
            }

            // Unity's null check is also true for a destroyed object.
            if (logic == null || hatch == null)
            {
                return;
            }

            // This game's own first: a fish taken out here in the frame in which an older word of the host's comes is told,
            // not lost under it (the host's answer to it comes after).
            Watch();
            for (int i = 0; i < heard.Count; i++)
            {
                Hear(heard[i]);
            }

            heard.Clear();
        }

        /// <summary>The trap's machine goes back to the game, where it was.</summary>
        public void Release()
        {
            if (paused != null)
            {
                paused.Resume();
                paused = null;
            }

            heard.Clear();
            logic = null;
            hatch = null;
            fish = null;
            index = null;
            most = null;
            open = null;
            shown = null;
            hidden = null;
        }

        private void Search()
        {
            Transform trap = null;
            for (int i = 0; i < TrapPlaces.Length && trap == null; i++)
            {
                GameObject at = GameObject.Find(TrapPlaces[i]);
                trap = at == null ? null : at.transform;
            }

            Transform logicAt = trap == null ? null : trap.Find(LogicPath);
            Transform hatchAt = trap == null ? null : trap.Find(HatchPath);
            logic = logicAt == null ? null : DoorSync.FindMachine(logicAt, LogicMachine);
            hatch = hatchAt == null ? null : DoorSync.FindMachine(hatchAt, HatchMachine);
            fish = logic == null ? null : logic.FsmVariables.FindFsmInt(FishVariable);
            index = logic == null ? null : logic.FsmVariables.FindFsmInt(IndexVariable);
            most = logic == null ? null : logic.FsmVariables.FindFsmInt(MostVariable);
            open = hatch == null ? null : hatch.FsmVariables.FindFsmBool(OpenVariable);
            shown = trap == null ? null : trap.Find(ShownPath);
            hidden = trap == null ? null : trap.Find(HiddenPath);
            if (fish == null || open == null || shown == null || hidden == null
                || !DoorSync.HasState(hatch, FlipState) || !DoorSync.HasState(hatch, OpenState) || !DoorSync.HasState(hatch, CloseState))
            {
                if (!missingReported)
                {
                    missingReported = true;
                    string what = trap == null
                        ? "no trap"
                        : "the trap at '" + PathOf(trap) + "', " + (logic == null ? "no Logic" : "its Logic") + ", " + (hatch == null ? "no hatch" : "its hatch");
                    log.Warning(LogCategory.Fsm, "Fish trap: not found as this build expects it (" + what + "); each game keeps its own catch. Looked for again now and then.");
                }

                logic = null;
                hatch = null;
                return;
            }

            found = true;
            knownFish = fish.Value;
            knownOpen = open.Value;
            if (host)
            {
                // What the host's world has is the trap's, also what changed since the save a world that joins loads.
                current.Tell(FishTrap.FishTally, null, new[] { knownFish });
                current.Set(FishTrap.HatchTally, new[] { knownOpen ? 1 : 0 });
            }
            else if (logic.enabled)
            {
                paused = new PausedMachine(logic);
            }

            log.Info(
                LogCategory.Fsm,
                "Fish trap: shared, at '" + PathOf(trap) + "' with " + knownFish + " fish and its hatch " + (knownOpen ? "open" : "shut") + "; "
                + (host ? "this game catches the fish." : "the host's game catches the fish; here its machine is paused (in '" + logic.ActiveStateName + "')."));
        }

        // What this game's player did to the trap, or, on the host, what the trap caught.
        private void Watch()
        {
            int now = fish.Value;
            if (now != knownFish)
            {
                int before = knownFish;
                knownFish = now;
                current.Tell(FishTrap.FishTally, new[] { before }, new[] { now });
                log.Info(LogCategory.Fsm, "Fish trap: " + Fish(now) + " in it now in this game (" + Fish(before) + " before); the others are told.");
            }

            bool openNow = open.Value;
            if (openNow != knownOpen)
            {
                knownOpen = openNow;
                current.Set(FishTrap.HatchTally, new[] { openNow ? 1 : 0 });
                log.Info(LogCategory.Fsm, "Fish trap: its hatch " + (openNow ? "opened" : "shut") + " in this game; the others are told.");
            }
        }

        private void OnStateWanted(string key, int[] values)
        {
            if ((key == FishTrap.FishTally || key == FishTrap.HatchTally) && values.Length > 0)
            {
                heard.Add(new Heard { Key = key, Value = values[0], CatchUp = current != null && current.CatchingUp });
            }
        }

        private void OnChangeWanted(string key, int[] change, byte player)
        {
            if (key == FishTrap.FishTally && change.Length > 0)
            {
                heard.Add(new Heard { Key = key, Value = change[0], IsChange = true, Player = player });
            }
        }

        private void Hear(Heard news)
        {
            if (news.Key == FishTrap.HatchTally)
            {
                ShowHatch(news.Value != 0, news.CatchUp);
                return;
            }

            if (news.IsChange)
            {
                // The host: a fish taken out of the trap in a client's game comes out of this one, and everyone hears what is left.
                int before = fish.Value;
                int after = FishTrap.Apply(before, news.Value, most == null ? int.MaxValue : most.Value);
                ShowFish(after);
                if (index != null)
                {
                    index.Value += after - before;
                }

                knownFish = after;
                current.Tell(FishTrap.FishTally, new[] { before }, new[] { after });
                log.Info(LogCategory.Fsm, "Fish trap: player " + news.Player + "'s game took " + (before - after) + " fish out of the trap; " + Fish(after) + " left here, and the others are told.");
                return;
            }

            if (host)
            {
                return;
            }

            if (fish.Value != news.Value)
            {
                int had = fish.Value;
                ShowFish(news.Value);
                log.Info(LogCategory.Fsm, "Fish trap: " + Fish(news.Value) + " in the host's trap" + (news.CatchUp ? " (on joining)" : string.Empty) + "; here too (" + had + " before).");
            }

            knownFish = fish.Value;
        }

        // The trap here shows that many fish, the way the game shows the ones it catches and takes out: fish moved between
        // the fish in it and the ones it keeps out of sight.
        private void ShowFish(int wanted)
        {
            int moves = FishTrap.Moves(shown.childCount, hidden.childCount, wanted);
            for (int i = 0; i < moves; i++)
            {
                hidden.GetChild(Random.Range(0, hidden.childCount)).parent = shown;
            }

            for (int i = 0; i < -moves; i++)
            {
                shown.GetChild(Random.Range(0, shown.childCount)).parent = hidden;
            }

            fish.Value = Mathf.Max(0, wanted);
        }

        // Someone else opened or shut the hatch: the same here, through the game's own states.
        private void ShowHatch(bool wanted, bool catchUp)
        {
            if (open.Value == wanted)
            {
                knownOpen = wanted;
                return;
            }

            knownOpen = wanted;
            if (catchUp)
            {
                // How it is, not something that happens now: no sound.
                open.Value = wanted;
                ToState(wanted ? OpenState : CloseState);
            }
            else
            {
                // Its sound, and "Open" turned over to what it is in the other game.
                ToState(FlipState);
            }

            if (open.Value != wanted)
            {
                open.Value = wanted;
                log.Warning(LogCategory.Fsm, "Fish trap: its hatch did not follow the other game's here (state '" + hatch.ActiveStateName + "'); set " + (wanted ? "open" : "shut") + ".");
                return;
            }

            log.Info(LogCategory.Fsm, "Fish trap: its hatch " + (wanted ? "opened" : "shut") + " in another game" + (catchUp ? " (on joining)" : string.Empty) + "; here too.");
        }

        private void ToState(string state)
        {
            string eventName = EventPrefix + state;
            if (!DoorSync.HasGlobalTransition(hatch, eventName))
            {
                hatch.AddGlobalTransition(eventName, state);
            }

            hatch.SendEvent(eventName);
        }

        private static string Fish(int count)
        {
            return count == 1 ? "1 fish" : count + " fish";
        }

        private static string PathOf(Transform at)
        {
            string path = at.name;
            for (Transform up = at.parent; up != null; up = up.parent)
            {
                path = up.name + "/" + path;
            }

            return path;
        }

        private sealed class Heard
        {
            public string Key;
            public int Value;
            public bool IsChange;
            public bool CatchUp;
            public byte Player;
        }
    }
}
