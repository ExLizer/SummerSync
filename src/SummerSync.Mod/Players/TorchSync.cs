using System;
using System.Globalization;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.World;
using UnityEngine;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// The flashlight a player has in use lights in every game, from their head to where they look.
    ///
    /// What is assumed about the game (docs/GAME_NOTES.md): the flashlight in use is not the one on the floor (that one is put
    /// away under the player) but "Flashlight/Light" on the player's camera, a spot light whose machine "Charge" sets how bright
    /// it is from the batteries' charge, 0 without any. Each game has only its own player's.
    ///
    /// Each game tells how bright its player's is, in steps, and the others show a copy of the game's light on that player.
    /// </summary>
    internal sealed class TorchSync
    {
        private const string Key = "torch/";
        private const string LightPath = "Pivot/AnimPivot/Camera/FPSCamera/Flashlight/Light";
        private const int Steps = 20;
        private const int MostPlayers = 16;
        private const double TellSeconds = 0.2;
        private const double SearchSeconds = 3.0;

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly PlayerPresenter players;
        private readonly int[] wanted = new int[MostPlayers];
        private TallyReplication current;
        private Transform player;
        private Light own;
        private int told = -1;
        private double tellAt;
        private double searchAt;
        private bool missingReported;
        private bool toldOnce;
        private bool shownOnce;

        public TorchSync(Logger log, NetworkManager manager, PlayerPresenter players)
        {
            this.log = log;
            this.manager = manager;
            this.players = players;
        }

        /// <summary>Once per frame, after the players are placed. <paramref name="localPlayer"/> is the player's root object, or null without a world.</summary>
        public void LateUpdate(double now, Transform localPlayer)
        {
            TallyReplication tallies = localPlayer == null ? null : manager.Tallies;
            if (tallies != current || localPlayer != player)
            {
                if (current != null)
                {
                    current.StateWanted -= OnStateWanted;
                }

                current = tallies;
                player = localPlayer;
                own = null;
                told = -1;
                tellAt = now;
                searchAt = now;
                Array.Clear(wanted, 0, wanted.Length);
                if (current != null)
                {
                    current.StateWanted += OnStateWanted;
                }
            }

            NetSession session = manager.Session;
            if (current == null || session == null || session.State != SessionState.Connected)
            {
                return;
            }

            // Unity's null check is also true for a destroyed component.
            if (own == null)
            {
                if (now < searchAt)
                {
                    return;
                }

                searchAt = now + SearchSeconds;
                Transform at = player.Find(LightPath);
                own = at == null ? null : at.GetComponent<Light>();
                if (own == null)
                {
                    if (!missingReported)
                    {
                        missingReported = true;
                        log.Warning(LogCategory.Player, "Flashlight: the player has no light at '" + LightPath + "': the flashlights in use are not shown on the players.");
                    }

                    return;
                }
            }

            int bright = own.enabled && own.gameObject.activeInHierarchy ? Mathf.Clamp(Mathf.CeilToInt(own.intensity * Steps), 0, 8 * Steps) : 0;
            if (bright != told && (now >= tellAt || bright == 0))
            {
                told = bright;
                tellAt = now + TellSeconds;
                current.Set(Key + session.LocalPlayerId.ToString(CultureInfo.InvariantCulture), new[] { bright });
                if (bright > 0 && !toldOnce)
                {
                    toldOnce = true;
                    log.Info(LogCategory.Player, "Flashlight: this player's is on; the others are told, now and from here on.");
                }
            }

            for (int i = 0; i < wanted.Length; i++)
            {
                if (i != session.LocalPlayerId)
                {
                    players.SetTorch((byte)i, (float)wanted[i] / Steps, own);
                }
            }
        }

        private void OnStateWanted(string key, int[] values)
        {
            byte who;
            if (values.Length == 0 || !key.StartsWith(Key, StringComparison.Ordinal)
                || !byte.TryParse(key.Substring(Key.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out who) || who >= wanted.Length)
            {
                return;
            }

            wanted[who] = Mathf.Clamp(values[0], 0, 8 * Steps);
            if (wanted[who] > 0 && !shownOnce)
            {
                shownOnce = true;
                log.Info(LogCategory.Player, "Flashlight: player " + who + " has one on, shown on them, now and from here on.");
            }
        }
    }
}
