using System;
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
    /// The police of the host's game: whether there is a checkpoint today and where is
    /// what the host's game drew. What the police do with a player (stop them, test them, fine them, chase them) is done
    /// by that player's own game, with its own cops at the same place; a fine is paid out of the money everyone shares,
    /// and being wanted is each player's own.
    ///
    /// What is assumed about the game, from the dump of 2026-10-14 (docs/GAME_NOTES.md, "La policía"): the state machine
    /// "TRAFFIC/Police :: Police" draws each day, by day (in the week one in ten, at the weekend one in two), whether there
    /// is a checkpoint and at which of three places ("Airport", "Skihill", "Fields"; "RatsiaCurrent" is then
    /// "Checkpoints/Ratsia1Airport", "Ratsia2Skihill" or "Ratsia3Fields"); "Parenting" moves the cops and their two cars
    /// there, "Cop1" switches "TRAFFIC/Police/Checkpoints" on, and at night, once the player is near home, "State 3"
    /// switches it off.
    ///
    /// The host says ("police/checkpoint": place, on) what its game has. A client's machine is paused for the session and
    /// taken, the game's way, through the same states: to the place's state (which moves the cops there and switches the
    /// checkpoint on) or to "State 3" (which switches it off).
    ///
    /// The place's state does not stop at "Cop1": when it is night in this game "Cop1" finishes at once, and with this
    /// player within 1200 m of home "State 2" does too, so the same step that opened the checkpoint closes it in "State 3".
    /// The host draws when its night ends, and a client's sun can be a moment behind: its checkpoint was then announced and
    /// never seen. So what this game shows is compared with what the host said (<see cref="CheckpointRule"/>), when it is
    /// said and every couple of seconds after, and a checkpoint the game closed by itself is switched on again where the
    /// state left the police.
    /// </summary>
    internal sealed class PoliceSync
    {
        private const string PolicePath = "TRAFFIC/Police";
        private const string Key = "police/checkpoint";
        private const string DriveEvent = "SSYNC POLICE";
        private const string OffState = "State 3";
        private const double SearchInterval = 2.0;
        private const double CheckInterval = 2.0;

        // The three places, by their state and by the name of the object "RatsiaCurrent" points to, 1 up.
        private static readonly string[] Places = { "Airport", "Skihill", "Fields" };
        private static readonly string[] PlaceObjects = { "Ratsia1Airport", "Ratsia2Skihill", "Ratsia3Fields" };

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly List<int[]> heard = new List<int[]>();
        private TallyReplication current;
        private bool host;
        private bool found;
        private bool searchReported;
        private double nextSearch;
        private PlayMakerFSM police;
        private FsmGameObject place;
        private GameObject checkpoints;
        private PausedMachine paused;
        private int toldPlace = -1;
        private int toldOn = -1;
        private int wantedPlace = -1;
        private bool wantedOn;
        private double nextCheck;
        private int setRight;

        public PoliceSync(Logger log, NetworkManager manager)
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
                }

                Release();
                current = tallies;
                host = manager.Mode == NetworkMode.Host;
                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
                }

                heard.Clear();
                found = false;
                toldPlace = -1;
                toldOn = -1;
                wantedPlace = -1;
                wantedOn = false;
                setRight = 0;
                nextSearch = now;
            }

            if (current == null)
            {
                return;
            }

            if (!found && now >= nextSearch)
            {
                nextSearch = now + SearchInterval;
                Search();
            }

            // Unity's null check is also true for a destroyed object.
            if (!found || police == null || checkpoints == null)
            {
                return;
            }

            if (host)
            {
                Tell();
                return;
            }

            for (int i = 0; i < heard.Count; i++)
            {
                wantedPlace = heard[i][0];
                wantedOn = heard[i][1] != 0;
                nextCheck = now + CheckInterval;
                Show(true);
            }

            heard.Clear();
            if (wantedPlace >= 0 && now >= nextCheck)
            {
                nextCheck = now + CheckInterval;
                Show(false);
            }
        }

        /// <summary>A client's machine goes on as its own, from where it is.</summary>
        public void Release()
        {
            if (paused != null)
            {
                paused.Resume();
                paused = null;
            }

            found = false;
        }

        private void Search()
        {
            int slash = PolicePath.IndexOf('/');
            GameObject root = GameObject.Find("/" + PolicePath.Substring(0, slash));
            Transform at = root == null ? null : root.transform.Find(PolicePath.Substring(slash + 1));
            police = at == null ? null : DoorSync.FindMachine(at, "Police");
            place = police == null ? null : police.FsmVariables.FindFsmGameObject("RatsiaCurrent");
            Transform checkpointsAt = at == null ? null : at.Find("Checkpoints");
            checkpoints = checkpointsAt == null ? null : checkpointsAt.gameObject;
            bool states = police != null && DoorSync.HasState(police, OffState);
            for (int i = 0; states && i < Places.Length; i++)
            {
                states = DoorSync.HasState(police, Places[i]);
            }

            if (police == null || place == null || checkpoints == null || !states)
            {
                if (!searchReported)
                {
                    searchReported = true;
                    log.Warning(LogCategory.Fsm, "Police: '" + PolicePath + " :: Police' (its places, 'RatsiaCurrent', 'Checkpoints') is not as this build expects: each game draws its own checkpoints.");
                }

                police = null;
                return;
            }

            found = true;
            if (!host)
            {
                paused = new PausedMachine(police);
            }

            log.Info(LogCategory.Fsm, "Police: " + (host ? "this game draws the checkpoints for everyone." : "the host's game draws the checkpoints; this game's draw is off for the session."));
        }

        private void OnStateWanted(string key, int[] values)
        {
            if (key == Key && values.Length >= 2)
            {
                heard.Add(values);
            }
        }

        // The host: where its checkpoint is, and whether it is on.
        private void Tell()
        {
            int at = PlaceHere();
            int on = checkpoints.activeSelf ? 1 : 0;
            if ((at != toldPlace || on != toldOn) && manager.Session.State == SessionState.Connected)
            {
                toldPlace = at;
                toldOn = on;
                current.Set(Key, new[] { at, on });
                log.Info(LogCategory.Fsm, "Police: " + (on == 1 && at > 0 ? "a checkpoint at " + Places[at - 1] : "no checkpoint") + " in this game (its machine in '" + police.ActiveStateName + "'); told.");
            }
        }

        // A client: its machine through the host's states, then paused again where they leave it; and what the game's own
        // gates undid on the way, done. "told": the host just said it; otherwise this is the look every couple of seconds.
        private void Show(bool told)
        {
            CheckpointStep step = CheckpointRule.Step(wantedPlace, wantedOn, PlaceHere(), checkpoints.activeSelf, Places.Length);
            if (step == CheckpointStep.None)
            {
                return;
            }

            string was = "the machine in '" + police.ActiveStateName + "', the police at " + PlaceName(PlaceHere()) + ", the checkpoint " + (checkpoints.activeSelf ? "on" : "off");
            string how;
            if (step == CheckpointStep.ToOff)
            {
                Drive(OffState);
                how = "no checkpoint in the host's game; none here";
            }
            else
            {
                how = "the host's checkpoint is at " + Places[wantedPlace - 1] + "; here too";
                if (step == CheckpointStep.ToPlace)
                {
                    Drive(Places[wantedPlace - 1]);
                }

                if (!checkpoints.activeSelf)
                {
                    // Where the place's state left the police, as "Cop1" switches it on.
                    checkpoints.SetActive(true);
                    how += step == CheckpointStep.ToPlace
                        ? " (this game's machine went on to '" + police.ActiveStateName + "' by its own night and closed it in the same step: switched on again)"
                        : " (it was off here, the machine in '" + police.ActiveStateName + "': switched on)";
                }
            }

            if (told)
            {
                log.Info(LogCategory.Fsm, "Police: " + how + ".");
                return;
            }

            // Not said by the host now: something in this game undid it. Said the first times and then now and then.
            setRight++;
            if (setRight <= 3 || setRight % 30 == 0)
            {
                log.Warning(
                    LogCategory.Fsm,
                    "Police: this game's checkpoint was not as the host has it (" + was + "); " + how + ". " + setRight + " time(s) so far.");
            }
        }

        // Where this game's police are, 1 up, by the object its machine points to; 0 if none.
        private int PlaceHere()
        {
            GameObject placeObject = place.Value;

            // Unity's null check is also true for a destroyed object.
            return placeObject == null ? 0 : Array.IndexOf(PlaceObjects, placeObject.name) + 1;
        }

        private static string PlaceName(int at)
        {
            return at >= 1 && at <= Places.Length ? Places[at - 1] : "no place";
        }

        private void Drive(string state)
        {
            if (paused != null)
            {
                paused.Resume();
            }

            if (!DoorSync.HasGlobalTransition(police, DriveEvent + " " + state))
            {
                police.AddGlobalTransition(DriveEvent + " " + state, state);
            }

            police.SendEvent(DriveEvent + " " + state);
            paused = new PausedMachine(police);
        }
    }
}
