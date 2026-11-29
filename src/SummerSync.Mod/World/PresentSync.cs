using System.Collections.Generic;
using HutongGames.PlayMaker;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.World;
using SummerSync.Unity.Objects;
using UnityEngine;

namespace SummerSync.Unity.World
{
    /// <summary>
    /// The holiday present at the house: opened in one game, opened in every game, and the gift money in it taken once
    /// (<see cref="SharedOnce"/>).
    ///
    /// What is assumed about the game (decoded level of 2026-10-18, and in the game on 2026-11-29; docs/GAME_NOTES.md, "La
    /// trampa de peces y el regalo"): the present is a loose thing, "MISC/holiday present(Clon2)", whose record
    /// "Database/DatabaseOrders/Holiday Present :: Data" keeps whether it was opened ("Purchased", in the save) and the present
    /// itself ("Package"); a save with it opened loads without it. Its "Use", clicked, goes to "State 1": a sound, "Purchased"
    /// true, its "Parts" let go of (they were switched off inside it) and the present destroyed. Out come a turbo sticker for
    /// the boot lid ("turbo(Clone)", a loose part), the gift money ("Money", loose too, whose "Use" in "State 1" pays 200 to
    /// 1000 at random and switches it off) and a bottle maker ("Booze :: Create"), which makes a bottle of booze as soon as it
    /// is out, numbered by the repair shop's maker of bottles.
    ///
    /// The game where the present is opened says so, and the others take theirs to "State 1" too: their sticker and their
    /// money come out where the present was and pair with the opener's, the loose things' way. Their bottle maker is taken out
    /// first: the bottle comes from the game that opened the present, by the repair shop's maker with the same number
    /// (<see cref="SpawnSync"/>), and theirs would make a second one. The money is one for everyone: once taken in one game,
    /// it is switched off in the others, without paying there.
    ///
    /// Offline and in the loopback test nothing here touches the game.
    /// </summary>
    internal sealed class PresentSync
    {
        private const string RecordPath = "/Database/DatabaseOrders/Holiday Present";
        private const string RecordMachine = "Data";
        private const string OpenedVariable = "Purchased";
        private const string PackageVariable = "Package";
        private const string UseMachine = "Use";
        private const string OpenState = "State 1";
        private const string TakenState = "State 1";
        private const string PartsPath = "Parts";
        private const string MoneyPath = "Parts/Money";
        private const string BottlePath = "Parts/Booze";
        private const string OpenEvent = "SUMMERSYNC PRESENT OPEN";

        /// <summary>The tally a game says the present opened in: 1.</summary>
        public const string OpenTally = "present/open";

        /// <summary>The tally a game says the gift money was taken in: 1.</summary>
        public const string MoneyTally = "present/money";

        private const double SearchInterval = 3.0;

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly ObjectPresenter objects;
        private readonly List<KeyValuePair<string, int>> heard = new List<KeyValuePair<string, int>>();
        private TallyReplication current;
        private bool host;
        private bool found;
        private bool looked;
        private bool missingReported;
        private double nextSearch;
        private FsmBool opened;
        private FsmGameObject packageVariable;
        private GameObject package;
        private Transform parts;
        private Transform money;
        private PlayMakerFSM moneyUse;
        private SharedOnce openedOnce;
        private SharedOnce moneyOnce;
        private bool moneyPaid;
        private int openAtFrame = -1;

        // The money's machines given a listener: it stays in them for the run of the game, and calls whichever sync is current.
        private static readonly HashSet<int> Hooked = new HashSet<int>();
        private static PresentSync listening;

        public PresentSync(Logger log, NetworkManager manager, ObjectPresenter objects)
        {
            this.log = log;
            this.manager = manager;
            this.objects = objects;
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
                }

                current = tallies;
                listening = current == null ? null : this;
                host = manager.Mode == NetworkMode.Host;
                found = false;
                looked = false;
                moneyPaid = false;
                missingReported = false;
                heard.Clear();
                openAtFrame = -1;
                nextSearch = now + SearchInterval;
                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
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

            for (int i = 0; i < heard.Count; i++)
            {
                (heard[i].Key == OpenTally ? openedOnce : moneyOnce).Hear(heard[i].Value != 0);
            }

            heard.Clear();
            HookMoney();
            bool first = !looked;
            looked = true;
            if (openedOnce.Observe(opened.Value))
            {
                current.Set(OpenTally, new[] { 1 });
                log.Info(LogCategory.Fsm, "Holiday present: " + (first ? "opened in this world already" : "opened in this game") + "; the others are told.");
            }

            if (moneyOnce.Observe(MoneyTaken(first)))
            {
                current.Set(MoneyTally, new[] { 1 });
                log.Info(LogCategory.Fsm, "Holiday present: its gift money " + (first ? "is gone in this world already" : "was taken in this game") + "; the others are told.");
            }

            if (moneyOnce.Wanted)
            {
                TakeMoneyHere();
            }

            if (openedOnce.Wanted)
            {
                OpenHere(now);
            }
        }

        private void Search()
        {
            GameObject recordAt = GameObject.Find(RecordPath);
            PlayMakerFSM record = recordAt == null ? null : DoorSync.FindMachine(recordAt.transform, RecordMachine);
            opened = record == null ? null : record.FsmVariables.FindFsmBool(OpenedVariable);
            packageVariable = record == null ? null : record.FsmVariables.FindFsmGameObject(PackageVariable);
            if (opened == null || packageVariable == null)
            {
                if (!missingReported)
                {
                    missingReported = true;
                    log.Warning(LogCategory.Fsm, "Holiday present: its record is not as this build expects it; a present opened in one game stays shut in the others.");
                }

                return;
            }

            // Unity's null check is also true for a destroyed object: opened in the save, the present was destroyed on loading.
            package = packageVariable.Value;
            parts = package == null ? null : package.transform.Find(PartsPath);
            money = package == null ? null : package.transform.Find(MoneyPath);
            moneyUse = money == null ? null : DoorSync.FindMachine(money, UseMachine);
            openedOnce = new SharedOnce(host);
            moneyOnce = new SharedOnce(host);
            found = true;
            log.Info(
                LogCategory.Fsm,
                "Holiday present: shared; " + (opened.Value ? "opened in this world" : package == null ? "not opened, and nowhere in this world" : "not opened yet, at '" + PathOf(package.transform) + "'") + ".");
        }

        // The gift money is taken in this game: its own machine went to the state that pays (heard from there, as the machine
        // leaves no trace of it once it has switched its money off), or, on first looking, it is gone with a present opened in
        // the save or was taken before. Switched off by the mod (taken in another game, or the copy of the host's put away when
        // the host's went) it is not taken here.
        private bool MoneyTaken(bool first)
        {
            if (moneyPaid)
            {
                return true;
            }

            // Unity's null check is also true for a destroyed object.
            return first && opened.Value && (money == null || !money.gameObject.activeSelf);
        }

        // Once the money is out of the present and its machine runs, it tells this class when it pays.
        private void HookMoney()
        {
            // Unity's null check is also true for a destroyed object.
            if (moneyUse == null || !money.gameObject.activeInHierarchy || Hooked.Contains(moneyUse.GetInstanceID()))
            {
                return;
            }

            Hooked.Add(moneyUse.GetInstanceID());
            if (!moneyUse.FsmInject(TakenState, OnMoneyPaid, false, 0, false))
            {
                log.Warning(LogCategory.Fsm, "Holiday present: its gift money's machine would not take a listener in '" + TakenState + "'; taken here, it is not switched off in the others.");
            }
        }

        // From the game's machine, as it pays the gift money.
        private static void OnMoneyPaid()
        {
            PresentSync told = listening;
            if (told != null)
            {
                told.moneyPaid = true;
            }
        }

        // Taken in another game: switched off here as its machine does it, without paying (the money is one for everyone). Still
        // inside a present not opened here, it stays off when it comes out.
        private void TakeMoneyHere()
        {
            moneyOnce.DoneByWord();

            // Unity's null check is also true for a destroyed object.
            if (money == null || !money.gameObject.activeSelf)
            {
                return;
            }

            bool inside = parts != null && money.parent == parts;
            money.gameObject.SetActive(false);
            log.Info(LogCategory.Fsm, "Holiday present: its gift money was taken in another game; " + (inside ? "it stays off here when the present opens." : "switched off here, nothing paid."));
        }

        // Opened in another game: opened here too, the game's way, once the present is there to open.
        private void OpenHere(double now)
        {
            if (opened.Value)
            {
                openedOnce.DoneByWord();
                return;
            }

            // Unity's null check is also true for a destroyed object.
            if (package == null)
            {
                package = packageVariable.Value;
            }

            if (package == null)
            {
                openedOnce.DoneByWord();
                log.Warning(LogCategory.Fsm, "Holiday present: opened in another game, and this world has none to open.");
                return;
            }

            if (!package.activeInHierarchy)
            {
                // The loose things' copy, put away when the other game's present went: given back to this game, and opened in
                // the next frame, once its machine runs again.
                if (openAtFrame < 0)
                {
                    objects.GiveBack(package);
                    if (!package.activeSelf)
                    {
                        package.SetActive(true);
                    }

                    openAtFrame = Time.frameCount + 1;
                }

                if (!package.activeInHierarchy)
                {
                    openedOnce.DoneByWord();
                    log.Warning(LogCategory.Fsm, "Holiday present: opened in another game; here it is switched off under '" + PathOf(package.transform.parent) + "' and stays shut.");
                    return;
                }
            }

            if (openAtFrame >= 0 && Time.frameCount < openAtFrame)
            {
                return;
            }

            PlayMakerFSM use = DoorSync.FindMachine(package.transform, UseMachine);
            if (use == null || !use.enabled || !DoorSync.HasState(use, OpenState))
            {
                openedOnce.DoneByWord();
                log.Warning(LogCategory.Fsm, "Holiday present: opened in another game; here its machine is not as this build expects it, and it stays shut.");
                return;
            }

            // The bottle comes from the game that opened it, by the repair shop's maker and the same number: this one's maker
            // would make a second. Switched off first, it stays so when the present lets go of it.
            Transform bottle = package.transform.Find(BottlePath);
            if (bottle != null)
            {
                bottle.gameObject.SetActive(false);
                Object.Destroy(bottle.gameObject);
            }

            if (moneyOnce.Here || moneyOnce.Wanted)
            {
                TakeMoneyHere();
            }

            if (!DoorSync.HasGlobalTransition(use, OpenEvent))
            {
                use.AddGlobalTransition(OpenEvent, OpenState);
            }

            openedOnce.DoneByWord();
            openAtFrame = -1;
            use.SendEvent(OpenEvent);
            objects.ScanSoon(now);
            log.Info(
                LogCategory.Fsm,
                "Holiday present: opened in another game; opened here too" + (opened.Value ? string.Empty : ", and its record still says shut")
                + (money != null && money.gameObject.activeSelf ? ", its gift money out" : string.Empty) + ".");
        }

        private void OnStateWanted(string key, int[] values)
        {
            if ((key == OpenTally || key == MoneyTally) && values.Length > 0)
            {
                heard.Add(new KeyValuePair<string, int>(key, values[0]));
            }
        }

        private static string PathOf(Transform at)
        {
            if (at == null)
            {
                return "the top of the scene";
            }

            string path = at.name;
            for (Transform up = at.parent; up != null; up = up.parent)
            {
                path = up.name + "/" + path;
            }

            return path;
        }
    }
}
