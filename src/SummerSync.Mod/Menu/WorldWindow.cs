using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Ui;
using SummerSync.Core.World;
using SummerSync.Unity.Net;
using SummerSync.Unity.Ui;
using SummerSync.Unity.World;
using UnityEngine;

namespace SummerSync.Unity.Menu
{
    /// <summary>
    /// The main menu's windows for saved worlds, and the bar of a host in the menu.
    ///
    /// "LOAD SAVE": a card for each world (<see cref="SaveWorlds"/>), with the photo of its Satsuma, the player's name, the day
    /// and money of its save and when it was saved; a click loads it, as "Continue" does. Each card has its copies (the last
    /// three, to go back to one) and, for a world of the mod's, a way to delete it.
    ///
    /// "HOST": the same cards and "+ PARTIDA NUEVA" first; with one chosen, "Hostear" opens a Steam lobby (unless this game
    /// already hosts a session), offers the invite of Steam, and makes that world the one the guests get. A new world is the
    /// game's own licence, with its intro skipped (<see cref="NewWorld"/>). While hosting in the menu, a bar says which world
    /// it is, and has "Invitar amigos", "Jugar", "Cambiar partida" and "Cerrar lobby".
    ///
    /// What is assumed about the game (docs/GAME_NOTES.md, "Los botones del menú"): "Continue" is
    /// "Interface/Buttons/ButtonContinue", whose machine "SetSize" loads the world from "Reset globals 2" on (the globals of
    /// the player, the save's permanent death, Steam, then "GAME"). Loading a world is sending that machine there, once the
    /// menu's own check has shown the button for the folder chosen.
    /// </summary>
    internal sealed class WorldWindow
    {
        private const string ContinuePath = "Interface/Buttons/ButtonContinue";
        private const string ContinueMachine = "SetSize";
        private const string ContinueState = "Reset globals 2";
        private const string ContinueEvent = "SUMMERSYNC LOAD WORLD";
        private const double ContinueWaitSeconds = 4.0;
        private const double InviteWaitSeconds = 30.0;

        private readonly Logger log;
        private readonly NetworkController network;
        private readonly NewWorld creating;
        private readonly Dictionary<string, Texture2D> photos = new Dictionary<string, Texture2D>();
        private Mode mode;
        private Panel panel;
        private List<SavedWorld> worlds = new List<SavedWorld>();
        private int selected = -1;
        private SavedWorld focus;
        private List<WorldCopy> copies = new List<WorldCopy>();
        private ulong focusHash;
        private WorldCopy restoring;
        private string messageEnglish;
        private string messageSpanish;
        private bool messageBad;
        private double now;
        private bool continuing;
        private double continueUntil;
        private bool inviteWanted;
        private double inviteUntil;
        private bool inMenu;
        private bool spanishShown;
        private int firstRow;
        private int firstCopy;

        // What the window shows, made once while it shows it (not each frame).
        private readonly Dictionary<object, string> factsShown = new Dictionary<object, string>();
        private readonly Dictionary<object, string> savedShown = new Dictionary<object, string>();
        private readonly Dictionary<SavedWorld, string> copiesShown = new Dictionary<SavedWorld, string>();
        private readonly UiText titleText = new UiText();
        private readonly UiText subtitleText = new UiText();
        private readonly UiText messageText = new UiText();
        private readonly UiText questionText = new UiText();
        private SavedWorld subtitleFor;
        private string subtitleShown;
        private Panel questionPanel;
        private SavedWorld questionFocus;
        private WorldCopy questionCopy;
        private string questionShown;

        // The lobby's box.
        private readonly UiText countText = new UiText();
        private readonly UiText worldText = new UiText();
        private readonly UiText savedText = new UiText();
        private readonly UiText statusText = new UiText();
        private readonly UiText modsText = new UiText();
        private int countShown = -1;
        private int maxShown = -1;
        private bool worldShown;
        private string worldTitle;
        private string worldHost;

        public WorldWindow(Logger log, NetworkController network)
        {
            this.log = log;
            this.network = network;
            creating = new NewWorld(log);
        }

        private enum Mode
        {
            Closed,
            Load,
            Host,
        }

        private enum Panel
        {
            Cards,
            Copies,
            Delete,
            Restore,
        }

        /// <summary>Whether the lobby's box was drawn in the last frame: it says what the host's banner would.</summary>
        public static bool LobbyShown { get; private set; }

        /// <summary>Where the lobby's box was last drawn, for what is drawn next to it (the players' names) to keep clear of.</summary>
        public static Rect LobbyArea { get; private set; }

        /// <summary>Whether a window is open (the menu's buttons are held meanwhile).</summary>
        public bool IsOpen
        {
            get { return mode != Mode.Closed; }
        }

        /// <summary>Whether the licence of a new world is up.</summary>
        public bool Creating
        {
            get { return creating.Active; }
        }

        public void OpenLoad()
        {
            Open(Mode.Load);
        }

        public void OpenHost()
        {
            Open(Mode.Host);
        }

        public void Close()
        {
            if (mode == Mode.Closed)
            {
                return;
            }

            mode = Mode.Closed;
            panel = Panel.Cards;
            focus = null;
            restoring = null;
            Hush();
            ClearPhotos();
        }

        /// <summary>Once per frame.</summary>
        public void Update(double clock, bool menu)
        {
            now = clock;
            inMenu = menu;
            creating.Update(menu);
            if (!menu)
            {
                Close();
                continuing = false;
                inviteWanted = false;
                return;
            }

            if (continuing)
            {
                TryContinue();
            }

            if (inviteWanted)
            {
                if (network.SteamLobbyReady)
                {
                    inviteWanted = false;
                    network.InviteFriend();
                }
                else if (now >= inviteUntil || network.Manager.Mode != NetworkMode.Host)
                {
                    inviteWanted = false;
                }
            }
        }

        // ---- Opening and choosing ----

        private void Open(Mode which)
        {
            mode = which;
            panel = Panel.Cards;
            Hush();
            firstRow = 0;
            Refresh();
            selected = -1;
            if (which == Mode.Host)
            {
                // The world in use is chosen already when hosting it.
                for (int i = 0; i < worlds.Count && network.Manager.Mode == NetworkMode.Host; i++)
                {
                    if (SaveWorlds.IsCurrent(worlds[i]))
                    {
                        selected = i + 1;
                    }
                }
            }

            log.Info(LogCategory.General, "Main menu: '" + (which == Mode.Load ? "LOAD SAVE" : "HOST") + "' open with " + worlds.Count + " saved world(s).");
        }

        private void Refresh()
        {
            try
            {
                worlds = SaveWorlds.List();
            }
            catch (Exception exception)
            {
                worlds = new List<SavedWorld>();
                Say("The saves could not be read: " + exception.Message, "No se pudieron leer las partidas: " + exception.Message, true);
                log.Warning(LogCategory.General, "Main menu: the saved worlds could not be listed. " + exception);
            }

            ClearPhotos();
            Forget();
            for (int i = 0; i < worlds.Count; i++)
            {
                LoadPhoto(worlds[i].Photo);
            }
        }

        /// <summary>A card of "LOAD SAVE": that world, now.</summary>
        private void Load(SavedWorld world)
        {
            if (!world.HasSave)
            {
                Say(
                    "\"" + world.Title + "\" has nothing saved. If you died in it, try one of its copies.",
                    "\"" + world.Title + "\" no tiene nada guardado. Si murió, probá con una de sus copias.",
                    true);
                return;
            }

            string problem;
            if (!SaveWorlds.Use(world, out problem))
            {
                Say("\"" + world.Title + "\" could not be loaded: " + problem + ".", "No se pudo cargar \"" + world.Title + "\": " + problem + ".", true);
                return;
            }

            log.Info(LogCategory.General, "Main menu: loading '" + world.Title + "' (" + (world.IsGame ? "the game's own save" : world.Id) + ").");
            Close();
            Play();
        }

        /// <summary>"Hostear": a lobby, if there is none, with the world chosen (or a new one).</summary>
        private void Host()
        {
            bool fresh = selected == 0;
            SavedWorld world = selected > 0 && selected <= worlds.Count ? worlds[selected - 1] : null;
            if (!fresh && world == null)
            {
                Say("Choose a save, or \"New game\".", "Elegí una partida, o \"Partida nueva\".", true);
                return;
            }

            if (!fresh && !world.HasSave)
            {
                Say(
                    "\"" + world.Title + "\" has nothing saved: choose another, or restore a copy from LOAD SAVE.",
                    "\"" + world.Title + "\" no tiene nada guardado: elegí otra, o restaurá una copia desde LOAD SAVE.",
                    true);
                return;
            }

            NetworkManager manager = network.Manager;
            if (manager.Mode != NetworkMode.Host)
            {
                if (manager.IsActive)
                {
                    Say("You are in someone else's session already: leave it to host.", "Ya estás en una sesión de otro: salí de ella para hostear.", true);
                    return;
                }

                // A new world needs the game's licence: without it nothing is hosted, so no lobby is opened for it either.
                string missing;
                if (fresh && !creating.LicenceThere(out missing))
                {
                    Say("A new game could not be started: " + missing + ".", "No se pudo empezar una partida nueva: " + missing + ".", true);
                    return;
                }

                network.HostSteam();
                if (manager.Mode != NetworkMode.Host)
                {
                    Say(
                        "The Steam lobby could not be opened. See the console (F12 of MSCLoader) for why.",
                        "No se pudo abrir el lobby de Steam. Mirá la consola (F12 de MSCLoader) para ver por qué.",
                        true);
                    return;
                }

                inviteWanted = true;
                inviteUntil = now + InviteWaitSeconds;
            }

            string problem;
            if (fresh)
            {
                SavedWorld previous = SaveWorlds.Current;
                if (!creating.Begin(previous, out problem))
                {
                    Say("A new game could not be started: " + problem + ".", "No se pudo empezar una partida nueva: " + problem + ".", true);
                    return;
                }

                log.Info(LogCategory.General, "Main menu: hosting a new world.");
                Close();
                return;
            }

            if (!SaveWorlds.Use(world, out problem))
            {
                Say("\"" + world.Title + "\" could not be used: " + problem + ".", "No se pudo usar \"" + world.Title + "\": " + problem + ".", true);
                return;
            }

            log.Info(LogCategory.General, "Main menu: hosting '" + world.Title + "' (" + (world.IsGame ? "the game's own save" : world.Id) + ").");
            Close();
        }

        // Into the world chosen, the way "Continue" goes: once the menu's own check shows it for that folder.
        private void Play()
        {
            continuing = true;
            continueUntil = now + ContinueWaitSeconds;
        }

        /// <summary>
        /// Back into the world after a death without permanent death, as the player would click "Continue": once the menu
        /// shows it (a guest's once the host's world is here), within a minute.
        /// </summary>
        public void ReturnAfterDeath()
        {
            continuing = true;
            continueUntil = now + 60.0;
            log.Info(LogCategory.General, "Main menu: back into the world after a death without permanent death, as 'Continue' would.");
        }

        private void TryContinue()
        {
            GameObject buttons = GameObject.Find("Interface/Buttons");
            Transform button = buttons == null ? null : buttons.transform.Find("ButtonContinue");
            PlayMakerFSM machine = button == null || !button.gameObject.activeInHierarchy ? null : DoorSync.FindMachine(button, ContinueMachine);
            if (machine != null && machine.enabled && !string.IsNullOrEmpty(machine.ActiveStateName))
            {
                continuing = false;
                if (!DoorSync.HasGlobalTransition(machine, ContinueEvent))
                {
                    machine.AddGlobalTransition(ContinueEvent, ContinueState);
                }

                machine.SendEvent(ContinueEvent);
                log.Info(LogCategory.General, "Main menu: '" + ContinuePath + "' sent to '" + ContinueState + "' (now '" + machine.ActiveStateName + "') for the world chosen.");
                return;
            }

            if (now >= continueUntil)
            {
                continuing = false;
                Say("The game did not offer CONTINUE for that save. Try again.", "El juego no ofreció CONTINUE para esa partida. Probá de nuevo.", true);
                log.Warning(
                    LogCategory.General,
                    "Main menu: the game did not show '" + ContinuePath + "' for the world chosen within " + ContinueWaitSeconds + " s; nothing loaded. The menu: "
                        + MenuProbe.Buttons());
            }
        }

        // What the window says, in the player's language; null for nothing.
        private string Message
        {
            get { return Texts.Pick(messageEnglish, messageSpanish); }
        }

        private void Say(string english, string spanish, bool bad)
        {
            messageEnglish = english;
            messageSpanish = spanish;
            messageBad = bad;
        }

        private void Hush()
        {
            messageEnglish = null;
            messageSpanish = null;
        }

        // ---- Drawing ----

        /// <summary>The window, or the lobby's box. Only from OnGUI, with the UI kit begun.</summary>
        public void OnGUI(bool menuShown, bool pickerOpen)
        {
            if (!inMenu)
            {
                return;
            }

            if (Event.current.type == EventType.Layout)
            {
                LobbyShown = false;
            }

            if (spanishShown != Texts.Spanish)
            {
                spanishShown = Texts.Spanish;
                Forget();
            }

            if (mode == Mode.Closed)
            {
                bool lobby = menuShown && !pickerOpen && !creating.Active && MenuColumn.LobbyMode;
                if (lobby)
                {
                    LobbyShown = true;
                    LobbyBox();
                }

                // With the lobby's box, a word goes in it.
                if (Message != null && menuShown && !pickerOpen && !lobby)
                {
                    MessageBar();
                }

                return;
            }

            // The kit's window: its plate hides what is behind (the game's own words of the menu).
            float width = Mathf.Min(Screen.width - Ui.Ui.U(40f), Ui.Ui.U(1180f));
            float height = Mathf.Min(Screen.height - Ui.Ui.U(40f), WindowHeight(width));
            var window = new Rect(Mathf.Round((Screen.width - width) * 0.5f), Mathf.Round((Screen.height - height) * 0.5f), width, height);
            titleText.Set(mode == Mode.Load ? Texts.Pick("Load save", "Cargar partida")
                : (network.Manager.Mode == NetworkMode.Host ? Texts.Pick("Change save", "Cambiar partida") : Texts.Pick("Host", "Hostear")));
            Rect body = Ui.Ui.Window(window, titleText);

            float line = Ui.Ui.RowOf(UiRole.Body);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float gap = Ui.Ui.U(8f);
            subtitleText.Set(Subtitle());
            Ui.Ui.Body(new Rect(body.x, body.y, body.width, line), subtitleText, UiColors.Muted);

            // The foot, from the bottom up: the keys and the buttons, and over them what the window says.
            float footY = body.yMax - control;
            float said = Ui.Ui.U(48f);
            float saidY = footY - gap - said;
            float top = body.y + line + gap;
            var area = new Rect(body.x, top, body.width, saidY - gap - top);
            switch (panel)
            {
                case Panel.Copies:
                    DrawCopies(area);
                    break;
                case Panel.Delete:
                case Panel.Restore:
                    DrawConfirm(area);
                    break;
                default:
                    DrawCards(area);
                    break;
            }

            if (mode == Mode.Closed)
            {
                // Something drawn above closed it (a world loading).
                return;
            }

            if (Message != null)
            {
                messageText.Set(Message);
                Ui.Ui.Cell(new Rect(body.x, saidY, body.width, said), messageText, messageBad ? UiColors.Warning : UiColors.Good);
            }

            float buttonWidth = Ui.Ui.U(260f);
            float right = body.xMax;
            if (mode == Mode.Host && panel == Panel.Cards)
            {
                var cancel = new Rect(right - buttonWidth, footY, buttonWidth, control);
                var go = new Rect(cancel.x - gap - buttonWidth, footY, buttonWidth, control);
                bool hosting = network.Manager.Mode == NetworkMode.Host;
                string going = selected == 0
                    ? (hosting ? Texts.Pick("Start a new game", "Empezar partida nueva") : Texts.Pick("Host a new game", "Hostear partida nueva"))
                    : (hosting ? Texts.Pick("Use this save", "Usar esta partida") : Texts.Pick("Host this save", "Hostear esta partida"));
                if (Ui.Ui.Button(go, going, selected >= 0, UiButton.Main))
                {
                    Host();
                }

                if (mode != Mode.Closed && Ui.Ui.Button(cancel, Texts.Pick("Cancel", "Cancelar")))
                {
                    Close();
                }

                right = go.x - gap;
            }
            else if (panel == Panel.Copies)
            {
                if (Ui.Ui.Button(new Rect(right - buttonWidth, footY, buttonWidth, control), Texts.Pick("Back", "Volver")))
                {
                    panel = Panel.Cards;
                    Refresh();
                }

                right -= buttonWidth + gap;
            }
            else if (panel == Panel.Cards)
            {
                if (Ui.Ui.Button(new Rect(right - buttonWidth, footY, buttonWidth, control), Texts.Pick("Close", "Cerrar")))
                {
                    Close();
                }

                right -= buttonWidth + gap;
            }

            UiText keys = Ui.Ui.Of(panel == Panel.Cards ? Texts.Pick("[Esc] close", "[Esc] cerrar") : Texts.Pick("[Esc] back", "[Esc] volver"));
            Ui.Ui.KeyLine(new Rect(body.x, footY, right - body.x, control), keys, Ui.Ui.Px(UiRole.Small), UiColors.Muted, TextAnchor.MiddleLeft, false, UiFace.Body);

            if (mode != Mode.Closed && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                Event.current.Use();
                if (panel == Panel.Cards)
                {
                    Close();
                }
                else
                {
                    panel = panel == Panel.Restore ? Panel.Copies : Panel.Cards;
                }
            }

            // Last: a click no control of the window took stays in the window.
            if (mode != Mode.Closed)
            {
                GUI.Button(new Rect(0f, 0f, Screen.width, Screen.height), GUIContent.none, UiSkin.Bare);
            }
        }

        // A word left from a window that closed (loading failed), without the lobby's box: on a plate of its own.
        private void MessageBar()
        {
            messageText.Set(Message);
            float pad = Ui.Ui.U(12f);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float width = Mathf.Min(Screen.width - Ui.Ui.U(40f), Ui.Ui.U(720f));
            int px = Ui.Ui.Px(UiRole.Body);
            float textWidth = width - (3f * pad) - control;
            float textHeight = Mathf.Max(control, Ui.Ui.ParagraphHeight(messageText, UiFace.Body, px, textWidth));
            var area = new Rect(Mathf.Round((Screen.width - width) * 0.5f), Mathf.Round(Screen.height * 0.2f), width, textHeight + (2f * pad));
            Ui.Ui.Plate(area);
            Ui.Ui.Paragraph(new Rect(area.x + pad, area.y + pad, textWidth, textHeight), messageText, UiFace.Body, px, messageBad ? UiColors.Warning : UiColors.White, TextAnchor.MiddleLeft);
            if (Ui.Ui.Button(new Rect(area.xMax - pad - control, area.y + pad, control, control), "X"))
            {
                Hush();
            }
        }

        private string Subtitle()
        {
            bool hosting = network.Manager.Mode == NetworkMode.Host;
            if (panel == Panel.Copies && focus != null)
            {
                if (!ReferenceEquals(subtitleFor, focus) || subtitleShown == null)
                {
                    subtitleFor = focus;
                    subtitleShown = Texts.Spanish
                        ? "Copias de \"" + focus.Title + "\": se guarda una cada vez que la cargás (quedan las últimas " + WorldCopies.Kept + ")."
                        : "Copies of \"" + focus.Title + "\": one is kept each time you load it (the last " + WorldCopies.Kept + " stay).";
                }

                return subtitleShown;
            }

            if (mode == Mode.Load)
            {
                return hosting
                    ? Texts.Pick(
                        "Choose a save to play it now. You are hosting: your guests will play the one you load.",
                        "Elegí una partida para jugarla ya. Estás hosteando: tus invitados van a jugar la que cargues.")
                    : Texts.Pick("Choose a save to play it now.", "Elegí una partida para jugarla ya.");
            }

            return Texts.Pick(
                "Choose which save to play with your friends, or start a new one (without the intro).",
                "Elegí con qué partida jugar con tus amigos, o empezá una nueva (sin la intro).");
        }

        // A card's parts, from its top: the photo, the name, the facts, when it was saved and a row of buttons.
        private static float PhotoHeight(float cardWidth)
        {
            return Mathf.Round((cardWidth - Ui.Ui.U(16f)) * 9f / 16f);
        }

        private static float CardHeight(float cardWidth)
        {
            return Ui.Ui.U(8f) + PhotoHeight(cardWidth) + Ui.Ui.U(6f) + Ui.Ui.RowOf(UiRole.Heading) + Ui.Ui.RowOf(UiRole.Body) + Ui.Ui.RowOf(UiRole.Small)
                + Ui.Ui.U(6f) + Ui.Ui.RowOf(UiRole.Button) + Ui.Ui.U(10f);
        }

        // A card's back: dark on the plate, lighter under the mouse, framed in yellow when chosen.
        private static void CardBack(Rect card, bool chosen)
        {
            bool hot = card.Contains(Event.current.mousePosition);
            Ui.Ui.Fill(card, chosen ? UiColors.RowChosen : (hot ? UiColors.MaroonLight : UiColors.MaroonDeep));
            Color edge = chosen ? UiColors.Yellow : (hot ? UiColors.White : UiColors.Alpha(UiColors.White, 0.5f));
            Ui.Ui.Frame(card, edge, chosen ? Ui.Ui.Line * 2f : Ui.Ui.Line);
        }

        private static void DrawPhoto(Rect photo, Texture2D picture)
        {
            if (picture == null)
            {
                Ui.Ui.Fill(photo, new Color(0f, 0f, 0f, 0.35f));
            }
            else if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(photo, picture, ScaleMode.ScaleAndCrop);
            }
        }

        // As tall as the cards it has (no empty plate under one row of them), up to two rows and a half on a big screen; the
        // copies and the questions take the tallest.
        private float WindowHeight(float width)
        {
            float most = Ui.Ui.U(900f);
            if (panel != Panel.Cards)
            {
                return most;
            }

            float pad = Ui.Ui.U(12f);
            float gap = Ui.Ui.U(8f);
            float fixedPart = (3f * pad) + Ui.Ui.RowOf(UiRole.Title) + Ui.Ui.RowOf(UiRole.Body) + gap + gap + Ui.Ui.U(48f) + gap + Ui.Ui.RowOf(UiRole.Button);
            int count = worlds.Count + (mode == Mode.Host ? 1 : 0);
            if (count == 0)
            {
                return fixedPart + Ui.Ui.U(120f);
            }

            float cardGap = Ui.Ui.U(16f);
            float cardWidth = Ui.Ui.U(300f);
            int columns = ColumnsFor(width - (2f * pad), count, cardWidth, cardGap);
            int rows = (count + columns - 1) / columns;
            return Mathf.Min(most, fixedPart + (rows * (CardHeight(cardWidth) + cardGap)));
        }

        private static int ColumnsFor(float width, int count, float cardWidth, float gap)
        {
            float bar = Ui.Ui.U(14f);
            return Mathf.Max(1, Mathf.Min(count, Mathf.FloorToInt((width - bar + gap) / (cardWidth + gap))));
        }

        private void DrawCards(Rect area)
        {
            float gap = Ui.Ui.U(16f);
            float cardWidth = Ui.Ui.U(300f);
            float cardHeight = CardHeight(cardWidth);
            int count = worlds.Count + (mode == Mode.Host ? 1 : 0);
            if (count == 0)
            {
                Ui.Ui.Body(
                    new Rect(area.x, area.y + Ui.Ui.U(40f), area.width, Ui.Ui.RowOf(UiRole.Body)),
                    Ui.Ui.Of(Texts.Pick("There are no saves yet. Start one with NEW GAME, or from HOST.", "Todavía no hay partidas guardadas. Empezá una con NEW GAME, o desde HOST.")),
                    UiColors.Muted,
                    TextAnchor.MiddleCenter);
                return;
            }

            // Whole rows of cards, moved by the wheel or the bar at the right (the kit's list).
            int columns = ColumnsFor(area.width, count, cardWidth, gap);
            int rows = (count + columns - 1) / columns;
            float row = cardHeight + gap;
            int shown = Ui.Ui.List(area, rows, row, ref firstRow);
            float listWidth = Ui.Ui.ListWidth(area, rows, row);
            float gridWidth = (columns * cardWidth) + ((columns - 1) * gap);
            float left = Mathf.Round(area.x + ((listWidth - gridWidth) * 0.5f));
            for (int r = 0; r < shown && mode != Mode.Closed; r++)
            {
                for (int c = 0; c < columns && mode != Mode.Closed; c++)
                {
                    int i = ((firstRow + r) * columns) + c;
                    if (i >= count)
                    {
                        break;
                    }

                    var card = new Rect(left + (c * (cardWidth + gap)), area.y + (r * row), cardWidth, cardHeight);
                    if (mode == Mode.Host && i == 0)
                    {
                        DrawNewCard(card);
                    }
                    else
                    {
                        DrawCard(worlds[i - (mode == Mode.Host ? 1 : 0)], i, card);
                    }
                }
            }
        }

        private void DrawNewCard(Rect card)
        {
            CardBack(card, selected == 0);
            float pad = Ui.Ui.U(8f);
            var photo = new Rect(card.x + pad, card.y + pad, card.width - (2f * pad), PhotoHeight(card.width));
            DrawPhoto(photo, null);
            Ui.Ui.Label(photo, Ui.Ui.Of("+"), UiFace.Caps, Mathf.RoundToInt(Ui.Ui.Px(UiRole.Big) * 1.8f), UiColors.Yellow, TextAnchor.MiddleCenter, true);
            float x = card.x + Ui.Ui.U(12f);
            float inner = card.width - Ui.Ui.U(24f);
            float y = photo.yMax + Ui.Ui.U(6f);
            float head = Ui.Ui.RowOf(UiRole.Heading);
            Ui.Ui.Label(new Rect(x, y, inner, head), Ui.Ui.Of(Texts.Pick("New game", "Partida nueva")), UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleLeft, true);
            y += head;
            Ui.Ui.Paragraph(
                new Rect(x, y, inner, card.yMax - y - Ui.Ui.U(10f)),
                Ui.Ui.Of(Texts.Pick("Fill in the licence and start at home, without the intro.", "Pone nombre en la licencia y empieza en casa, sin la intro.")),
                UiFace.Body,
                Ui.Ui.Px(UiRole.Body),
                UiColors.Muted);
            if (GUI.Button(card, GUIContent.none, UiSkin.Bare))
            {
                selected = 0;
                Hush();
            }
        }

        private void DrawCard(SavedWorld world, int index, Rect card)
        {
            bool chosen = mode == Mode.Host && selected == index;
            bool current = SaveWorlds.IsCurrent(world) && network.Manager.Mode == NetworkMode.Host;
            CardBack(card, chosen);
            float pad = Ui.Ui.U(8f);
            var photo = new Rect(card.x + pad, card.y + pad, card.width - (2f * pad), PhotoHeight(card.width));
            Texture2D picture = Photo(world.Photo);
            DrawPhoto(photo, picture);
            if (picture == null)
            {
                Ui.Ui.Paragraph(
                    new Rect(photo.x + pad, photo.y, photo.width - (2f * pad), photo.height),
                    Ui.Ui.Of(Texts.Pick("No photo yet:\nit is taken when saving", "Sin foto todavía:\nse saca al guardar")),
                    UiFace.Body,
                    Ui.Ui.Px(UiRole.Small),
                    UiColors.Muted,
                    TextAnchor.MiddleCenter);
            }

            // What the card is, on chips over its photo.
            float chipLeft = photo.x + Ui.Ui.U(6f);
            float chipX = chipLeft;
            float chipY = photo.y + Ui.Ui.U(6f);
            float chipHeight = Ui.Ui.U(24f);
            if (current || world.IsGame)
            {
                UiText tag = Ui.Ui.Of(current ? Texts.Pick("In the lobby", "La del lobby") : Texts.Pick("The game's save", "Partida del juego"));
                float wide = Ui.Ui.ChipWidth(tag);
                Ui.Ui.Chip(new Rect(chipX, chipY, wide, chipHeight), tag, UiColors.Hud, current ? UiColors.Good : UiColors.Yellow);
                chipX += wide + Ui.Ui.U(4f);
            }

            if (world.PermaDeath)
            {
                UiText tag = Ui.Ui.Of(Texts.Pick("Permanent death", "Muerte permanente"));
                float wide = Ui.Ui.ChipWidth(tag);
                if (chipX + wide > photo.xMax - Ui.Ui.U(6f))
                {
                    chipX = chipLeft;
                    chipY += chipHeight + Ui.Ui.U(4f);
                }

                Ui.Ui.Chip(new Rect(chipX, chipY, wide, chipHeight), tag, UiColors.Bad, UiColors.White);
            }

            float x = card.x + Ui.Ui.U(12f);
            float inner = card.width - Ui.Ui.U(24f);
            float y = photo.yMax + Ui.Ui.U(6f);
            float head = Ui.Ui.RowOf(UiRole.Heading);
            Ui.Ui.Label(new Rect(x, y, inner, head), Ui.Ui.Of(world.Title), UiFace.Caps, UiRole.Heading, UiColors.White, TextAnchor.MiddleLeft, true);
            y += head;
            float line = Ui.Ui.RowOf(UiRole.Body);
            Ui.Ui.Body(new Rect(x, y, inner, line), Ui.Ui.Of(FactsOf(world)), UiColors.White);
            y += line;
            float small = Ui.Ui.RowOf(UiRole.Small);
            Ui.Ui.Label(new Rect(x, y, inner, small), Ui.Ui.Of(SavedOf(world, world.SavedAt, world.HasSave)), UiFace.Body, UiRole.Small, UiColors.Muted);
            y += small + Ui.Ui.U(6f);
            float clickable = y - card.y;
            float control = Ui.Ui.RowOf(UiRole.Button);
            if (mode == Mode.Load)
            {
                // The game's own save is not the mod's to delete: its card has only its copies.
                float gap = Ui.Ui.U(8f);
                float half = world.IsGame ? inner : Mathf.Floor((inner - gap) * 0.5f);
                if (Ui.Ui.Button(new Rect(x, y, half, control), Ui.Ui.Of(CopiesOf(world)), world.Copies.Count > 0))
                {
                    ShowCopies(world);
                }

                if (!world.IsGame && panel == Panel.Cards && Ui.Ui.Button(new Rect(x + inner - half, y, half, control), Texts.Pick("Delete", "Borrar")))
                {
                    focus = world;
                    panel = Panel.Delete;
                    Hush();
                }
            }
            else if (world.HasSave)
            {
                // The game's own switch, as its licence leaves it in the save: with it a death deletes the world; without
                // it the player comes back at home.
                string text = world.PermaDeath ? Texts.Pick("Permanent death: yes", "Muerte permanente: sí") : Texts.Pick("Permanent death: no", "Muerte permanente: no");
                if (Ui.Ui.Button(new Rect(x, y, inner, control), text))
                {
                    string problem;
                    if (SaveWorlds.SetPermaDeath(world, !world.PermaDeath, out problem))
                    {
                        log.Info(LogCategory.General, "Main menu: '" + world.Title + "' now has " + (world.PermaDeath ? "permanent death." : "no permanent death: a player who dies comes back at home."));
                    }
                    else
                    {
                        Say(
                            "The permanent death of \"" + world.Title + "\" could not be changed: " + problem + ".",
                            "No se pudo cambiar la muerte permanente de \"" + world.Title + "\": " + problem + ".",
                            true);
                    }
                }
            }

            if (GUI.Button(new Rect(card.x, card.y, card.width, clickable), GUIContent.none, UiSkin.Bare))
            {
                Hush();
                if (mode == Mode.Load)
                {
                    Load(world);
                }
                else
                {
                    selected = index;
                }
            }
        }

        private void ShowCopies(SavedWorld world)
        {
            focus = world;
            panel = Panel.Copies;
            Hush();
            firstCopy = 0;
            Forget();
            try
            {
                copies = SaveWorlds.Copies(world);
                focusHash = SaveWorlds.HashNow(world);
            }
            catch (Exception exception)
            {
                copies = new List<WorldCopy>();
                Say("The copies could not be read: " + exception.Message, "No se pudieron leer las copias: " + exception.Message, true);
            }

            for (int i = 0; i < copies.Count; i++)
            {
                LoadPhoto(copies[i].Photo);
            }
        }

        private void DrawCopies(Rect area)
        {
            if (copies.Count == 0)
            {
                Ui.Ui.Body(
                    new Rect(area.x, area.y + Ui.Ui.U(20f), area.width, Ui.Ui.RowOf(UiRole.Body)),
                    Ui.Ui.Of(Texts.Pick("This save has no copies yet.", "Esta partida no tiene copias todavía.")),
                    UiColors.Muted,
                    TextAnchor.MiddleCenter);
                return;
            }

            Ui.Ui.Table(area, UiColors.Alpha(Color.black, 0.18f));
            float edge = Ui.Ui.Line;
            var inside = new Rect(area.x + edge, area.y + edge, area.width - (2f * edge), area.height - (2f * edge));
            float row = Ui.Ui.U(112f);
            int shown = Ui.Ui.List(inside, copies.Count, row, ref firstCopy);
            float width = Ui.Ui.ListWidth(inside, copies.Count, row);
            float pad = Ui.Ui.U(10f);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float buttonWidth = Ui.Ui.U(220f);
            float head = Ui.Ui.RowOf(UiRole.Heading);
            float line = Ui.Ui.RowOf(UiRole.Body);
            float small = Ui.Ui.RowOf(UiRole.Small);
            for (int n = 0; n < shown && panel == Panel.Copies; n++)
            {
                int i = firstCopy + n;
                WorldCopy copy = copies[i];
                var each = new Rect(inside.x, inside.y + (n * row), width, row);
                Ui.Ui.Row(each, i, false);
                var photo = new Rect(each.x + pad, Mathf.Round(each.y + ((row - Ui.Ui.U(90f)) * 0.5f)), Ui.Ui.U(160f), Ui.Ui.U(90f));
                DrawPhoto(photo, Photo(copy.Photo));
                float x = photo.xMax + Ui.Ui.U(16f);
                float words = each.xMax - pad - buttonWidth - pad - x;
                SavedWorld summary = copy.Summary;
                float y = each.y + Ui.Ui.U(8f);
                Ui.Ui.Label(new Rect(x, y, words, head), Ui.Ui.Of(summary == null ? copy.Name : summary.Title), UiFace.Caps, UiRole.Heading, UiColors.White, TextAnchor.MiddleLeft, true);
                y += head;
                if (summary != null)
                {
                    Ui.Ui.Body(new Rect(x, y, words, line), Ui.Ui.Of(FactsOf(summary)), UiColors.White);
                }

                y += line;
                Ui.Ui.Label(new Rect(x, y, words, small), Ui.Ui.Of(SavedOf(copy, copy.SavedAt, true)), UiFace.Body, UiRole.Small, UiColors.Muted);
                var button = new Rect(each.xMax - pad - buttonWidth, Mathf.Round(each.y + ((row - control) * 0.5f)), buttonWidth, control);
                if (copy.Hash == focusHash)
                {
                    Ui.Ui.Body(button, Ui.Ui.Of(Texts.Pick("Same as now", "Es la de ahora")), UiColors.Muted, TextAnchor.MiddleCenter);
                }
                else if (Ui.Ui.Button(button, Texts.Pick("Restore", "Restaurar")))
                {
                    restoring = copy;
                    panel = Panel.Restore;
                    Hush();
                }
            }
        }

        private void DrawConfirm(Rect area)
        {
            if (focus == null || (panel == Panel.Restore && restoring == null))
            {
                panel = Panel.Cards;
                return;
            }

            questionText.Set(Question());
            float pad = Ui.Ui.U(20f);
            float width = Mathf.Round(area.width * 0.7f);
            int px = Ui.Ui.Px(UiRole.Body);
            float textHeight = Ui.Ui.ParagraphHeight(questionText, UiFace.Body, px, width - (2f * pad));
            float control = Ui.Ui.RowOf(UiRole.Button);
            float height = pad + textHeight + pad + control + pad;
            var box = new Rect(Mathf.Round(area.center.x - (width * 0.5f)), Mathf.Round(area.y + ((area.height - height) * 0.4f)), width, height);
            Ui.Ui.Table(box, UiColors.MaroonDeep);
            Ui.Ui.Paragraph(new Rect(box.x + pad, box.y + pad, box.width - (2f * pad), textHeight), questionText, UiFace.Body, px, UiColors.White);
            float buttonWidth = Ui.Ui.U(220f);
            float gap = Ui.Ui.U(8f);
            float buttonY = box.yMax - pad - control;
            string confirm = panel == Panel.Delete ? Texts.Pick("Delete", "Borrar") : Texts.Pick("Restore", "Restaurar");
            if (Ui.Ui.Button(new Rect(box.center.x - gap - buttonWidth, buttonY, buttonWidth, control), confirm, true, UiButton.Main))
            {
                string problem;
                if (panel == Panel.Delete)
                {
                    if (SaveWorlds.Delete(focus, out problem))
                    {
                        Say("\"" + focus.Title + "\" was deleted.", "\"" + focus.Title + "\" se borró.", false);
                    }
                    else
                    {
                        Say("It could not be deleted: " + problem, "No se pudo borrar: " + problem, true);
                    }

                    panel = Panel.Cards;
                    focus = null;
                    Refresh();
                }
                else
                {
                    if (SaveWorlds.Restore(focus, restoring, out problem))
                    {
                        Say(
                            "\"" + focus.Title + "\" is back to how it was when " + Saved(restoring.SavedAt, true, false).ToLowerInvariant() + ".",
                            "\"" + focus.Title + "\" volvió a como estaba " + Saved(restoring.SavedAt, true, true).ToLowerInvariant() + ".",
                            false);
                    }
                    else
                    {
                        Say("It could not be restored: " + problem, "No se pudo restaurar: " + problem, true);
                    }

                    restoring = null;
                    panel = Panel.Cards;
                    focus = null;
                    Refresh();
                }

                return;
            }

            if (Ui.Ui.Button(new Rect(box.center.x + gap, buttonY, buttonWidth, control), Texts.Pick("Cancel", "Cancelar")))
            {
                panel = panel == Panel.Restore ? Panel.Copies : Panel.Cards;
            }
        }

        // What the confirmation asks, made once for what it asks about.
        private string Question()
        {
            if (questionShown != null && questionPanel == panel && ReferenceEquals(questionFocus, focus) && ReferenceEquals(questionCopy, restoring))
            {
                return questionShown;
            }

            questionPanel = panel;
            questionFocus = focus;
            questionCopy = restoring;
            if (panel == Panel.Delete)
            {
                questionShown = Texts.Spanish
                    ? "¿Borrar \"" + focus.Title + "\"?\nSe borra con su foto y sus copias, y no se puede deshacer."
                    : "Delete \"" + focus.Title + "\"?\nIt goes with its photo and its copies, and it cannot be undone.";
            }
            else
            {
                questionShown = Texts.Spanish
                    ? "¿Volver \"" + focus.Title + "\" a como estaba " + Saved(restoring.SavedAt, true).ToLowerInvariant() + "?\nLo que tiene ahora queda como una copia más."
                    : "Restore \"" + focus.Title + "\" to how it was when " + Saved(restoring.SavedAt, true).ToLowerInvariant() + "?\nWhat it has now is kept as one more copy.";
            }

            return questionShown;
        }

        private string FactsOf(SavedWorld world)
        {
            string text;
            if (!factsShown.TryGetValue(world, out text))
            {
                text = Facts(world);
                factsShown[world] = text;
            }

            return text;
        }

        private string SavedOf(object key, DateTime at, bool has)
        {
            string text;
            if (!savedShown.TryGetValue(key, out text))
            {
                text = Saved(at, has);
                savedShown[key] = text;
            }

            return text;
        }

        private string CopiesOf(SavedWorld world)
        {
            string text;
            if (!copiesShown.TryGetValue(world, out text))
            {
                text = Texts.Pick("Copies (", "Copias (") + world.Copies.Count + ")";
                copiesShown[world] = text;
            }

            return text;
        }

        // What was made to show is made again (the language changed, the list was read again).
        private void Forget()
        {
            factsShown.Clear();
            savedShown.Clear();
            copiesShown.Clear();
            subtitleShown = null;
            questionShown = null;
            worldShown = false;
            countShown = -1;
        }

        /// <summary>INVITE: Steam's invite, if this game has a Steam lobby.</summary>
        public void Invite()
        {
            if (network.SteamLobbyReady)
            {
                Hush();
                network.InviteFriend();
            }
            else
            {
                if (inviteWanted)
                {
                    Say("The Steam lobby is still being made: try again in a moment.", "El lobby de Steam todavía se está creando: probá en un momento.", true);
                }
                else
                {
                    Say("This session has no Steam lobby: there is no one to invite.", "Esta sesión no tiene lobby de Steam: no hay a quién invitar.", true);
                }
            }
        }

        /// <summary>LEAVE LOBBY: a guest leaves the host's session; its own save is the menu's again.</summary>
        public void LeaveLobby()
        {
            log.Info(LogCategory.General, "Main menu: this guest left the lobby.");
            Hush();
            network.Leave();
        }

        /// <summary>CLOSE LOBBY: the session ends, and the menu is the game's own save's again.</summary>
        public void CloseLobby()
        {
            log.Info(LogCategory.General, "Main menu: the host closed the lobby.");
            Hush();
            inviteWanted = false;
            network.Leave();
        }

        // The lobby's box, over the column: which world the guests get and from when, who is in, and what is going on.
        private void LobbyBox()
        {
            Rect column = MenuColumn.ColumnArea;
            if (column.width <= 0f)
            {
                return;
            }

            NetworkManager manager = network.Manager;
            NetSession session = manager.Session;
            IList<PlayerInfo> players = session == null ? null : session.Players;
            int count = players == null ? 0 : players.Count;
            bool guest = MenuColumn.GuestLobby;

            // A guest says the host's world (its name once it is here) and how it is coming along.
            string title = guest ? HostWorld.GuestWorldTitle : SaveWorlds.CurrentTitle;
            string saved = guest ? HostWorld.GuestSaved() : HostWorld.HostSaved();
            string status = Message;
            if (status == null)
            {
                status = guest ? HostWorld.GuestStatus()
                    : (string.IsNullOrEmpty(title) ? Texts.Pick("This save is empty: choose another in LOBBY SETTINGS.", "Esta partida está vacía: elegí otra en LOBBY SETTINGS.")
                        : (network.SteamLobbyReady ? null
                            : (inviteWanted ? Texts.Pick("Making the Steam lobby...", "Creando el lobby de Steam...")
                                : Texts.Pick("A session without a Steam lobby: no one can be invited.", "Sesión sin lobby de Steam: no se puede invitar."))));
            }

            // How the players' mods differ, if they do.
            string mods = ModNotices.LobbyText(manager);
            if (count != countShown || manager.MaxPlayers != maxShown)
            {
                countShown = count;
                maxShown = manager.MaxPlayers;
                countText.Set(count + " / " + maxShown + Texts.Pick(" players", " jugadores"));
            }

            WorldLine(title, guest);
            savedText.Set(saved);
            statusText.Set(status);
            modsText.Set(mods);

            float pad = Ui.Ui.U(12f);
            float width = Mathf.Min(Screen.width - Ui.Ui.U(32f), Ui.Ui.U(460f));
            float inner = width - (2f * pad);
            float line = Ui.Ui.RowOf(UiRole.Body);
            float small = Ui.Ui.RowOf(UiRole.Small);
            float gap = Ui.Ui.U(8f);
            int smallPx = Ui.Ui.Px(UiRole.Small);
            float statusHeight = status == null ? 0f : Ui.Ui.ParagraphHeight(statusText, UiFace.Body, smallPx, inner);
            float modsHeight = mods == null ? 0f : Ui.Ui.ParagraphHeight(modsText, UiFace.Body, smallPx, inner);
            float height = pad + Ui.Ui.RowOf(UiRole.Title) + pad + line + (saved != null ? small : 0f) + gap + (count * line)
                + (status != null ? gap + statusHeight : 0f) + (mods != null ? gap + modsHeight : 0f) + pad;
            float right = Mathf.Min(Screen.width - Ui.Ui.U(16f), column.xMax + Ui.Ui.U(6f));
            var box = new Rect(Mathf.Round(right - width), Mathf.Round(Mathf.Max(Ui.Ui.U(16f), column.y - Ui.Ui.U(18f) - height)), width, Mathf.Round(height));
            LobbyArea = box;
            Rect body = Ui.Ui.Window(box, Ui.Ui.Of("Lobby"), countText);

            float y = body.y;
            Ui.Ui.Body(new Rect(body.x, y, body.width, line), worldText, UiColors.White);
            y += line;
            if (saved != null)
            {
                Ui.Ui.Label(new Rect(body.x, y, body.width, small), savedText, UiFace.Body, UiRole.Small, UiColors.Muted);
                y += small;
            }

            // Who is in, a row each, the host with its chip.
            y += gap;
            float inset = Ui.Ui.U(10f);
            float chipHeight = Ui.Ui.U(22f);
            for (int i = 0; i < count; i++)
            {
                PlayerInfo player = players[i];
                var each = new Rect(body.x, y, body.width, line);
                Ui.Ui.Row(each, i, false);
                float chip = 0f;
                if (player.IsHost)
                {
                    UiText host = Ui.Ui.Of(Texts.Pick("Host", "Anfitrión"));
                    chip = Ui.Ui.ChipWidth(host);
                    Ui.Ui.Chip(new Rect(each.xMax - inset - chip, Mathf.Round(each.y + ((line - chipHeight) * 0.5f)), chip, chipHeight), host, UiColors.Yellow, Color.black);
                    chip += Ui.Ui.U(8f);
                }

                Ui.Ui.Body(new Rect(each.x + inset, each.y, each.width - (2f * inset) - chip, line), Ui.Ui.Of(player.Name), UiColors.White);
                y += line;
            }

            if (status != null)
            {
                y += gap;
                Color color = Message != null ? (messageBad ? UiColors.Warning : UiColors.Good) : UiColors.Muted;
                Ui.Ui.Paragraph(new Rect(body.x, y, body.width, statusHeight), statusText, UiFace.Body, smallPx, color);
                y += statusHeight;
            }

            if (mods != null)
            {
                y += gap;
                Ui.Ui.Paragraph(new Rect(body.x, y, body.width, modsHeight), modsText, UiFace.Body, smallPx, UiColors.Warning);
            }
        }

        // The box's line of the world: its name, or whose it is, made again only when that changes.
        private void WorldLine(string title, bool guest)
        {
            string host = guest && string.IsNullOrEmpty(title) ? HostWorld.HostNameShown : null;
            if (worldShown && title == worldTitle && host == worldHost)
            {
                return;
            }

            worldShown = true;
            worldTitle = title;
            worldHost = host;
            string world;
            if (!string.IsNullOrEmpty(title))
            {
                world = Texts.Pick("Save: \"", "Partida: \"") + title + "\"";
            }
            else if (guest)
            {
                world = Texts.Spanish ? "Partida de " + host : host + "'s save";
            }
            else
            {
                world = Texts.Pick("Empty save", "Partida vacía");
            }

            worldText.Set(world);
        }

        private static string Facts(SavedWorld world)
        {
            return Facts(world, Texts.Spanish);
        }

        private static string Facts(SavedWorld world, bool spanish)
        {
            if (!world.HasSave)
            {
                return spanish ? "Sin nada guardado" : "Nothing saved";
            }

            string when = SavedWorldText.When(world.Day, world.Hour, spanish);
            string money = float.IsNaN(world.Money) ? string.Empty : SavedWorldText.Money(world.Money);
            return when.Length > 0 && money.Length > 0 ? when + "  ·  " + money : when + money;
        }

        private static string Saved(DateTime at, bool has)
        {
            return Saved(at, has, Texts.Spanish);
        }

        private static string Saved(DateTime at, bool has, bool spanish)
        {
            if (!has || at == DateTime.MinValue)
            {
                return spanish ? "Nunca guardada" : "Never saved";
            }

            DateTime today = DateTime.Today;
            string time = at.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (at.Date == today)
            {
                return (spanish ? "Guardada hoy a las " : "Saved today at ") + time;
            }

            if (at.Date == today.AddDays(-1))
            {
                return (spanish ? "Guardada ayer a las " : "Saved yesterday at ") + time;
            }

            string day = at.ToString("dd/MM", CultureInfo.InvariantCulture);
            return spanish ? "Guardada el " + day + " a las " + time : "Saved on " + day + " at " + time;
        }

        // ---- Photos ----

        private void LoadPhoto(string path)
        {
            if (path == null || photos.ContainsKey(path))
            {
                return;
            }

            Texture2D texture = null;
            try
            {
                texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!texture.LoadImage(File.ReadAllBytes(path)))
                {
                    UnityEngine.Object.Destroy(texture);
                    texture = null;
                }
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.General, "Main menu: the photo '" + path + "' could not be read: " + exception.Message);
                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                texture = null;
            }

            photos[path] = texture;
        }

        private Texture2D Photo(string path)
        {
            Texture2D texture;
            return path != null && photos.TryGetValue(path, out texture) ? texture : null;
        }

        private void ClearPhotos()
        {
            foreach (Texture2D texture in photos.Values)
            {
                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }

            photos.Clear();
        }

        // ---- The console ----

        /// <summary>
        /// "ss worlds": the saved worlds, and what the windows do, by number (1 is the first card of "LOAD SAVE").
        /// </summary>
        public string Command(string[] args)
        {
            string verb = args.Length > 1 ? args[1].ToLowerInvariant() : "list";
            if (verb == "photo")
            {
                return WorldPhoto.Tune(args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null);
            }

            if (!inMenu)
            {
                return "Saved worlds: only from the main menu (and 'ss worlds photo [around up]' in a world).";
            }

            List<SavedWorld> list = SaveWorlds.List();
            int number;
            SavedWorld world = args.Length > 2 && int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= list.Count
                ? list[number - 1] : null;
            switch (verb)
            {
                case "list":
                    return Describe(list);
                case "open":
                    string opened = args.Length > 2 ? args[2].ToLowerInvariant() : "load";
                    if (opened == "host")
                    {
                        OpenHost();
                        return "Saved worlds: the window is open.";
                    }

                    OpenLoad();
                    SavedWorld shown = args.Length > 3 && int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= worlds.Count
                        ? worlds[number - 1] : null;
                    if (opened == "copies" && shown != null)
                    {
                        ShowCopies(shown);
                    }
                    else if (opened == "delete" && shown != null && !shown.IsGame)
                    {
                        focus = shown;
                        panel = Panel.Delete;
                    }

                    return "Saved worlds: the window is open.";
                case "load":
                    if (world == null)
                    {
                        return "Saved worlds: 'ss worlds load <n>', n from 'ss worlds'.";
                    }

                    worlds = list;
                    Load(world);
                    return "Saved worlds: " + (messageEnglish ?? "loading '" + world.Title + "'.");
                case "host":
                    if (args.Length > 2 && args[2].ToLowerInvariant() == "new")
                    {
                        worlds = list;
                        selected = 0;
                    }
                    else if (world != null)
                    {
                        worlds = list;
                        selected = list.IndexOf(world) + 1;
                    }
                    else
                    {
                        return "Saved worlds: 'ss worlds host <n|new>'.";
                    }

                    mode = Mode.Host;
                    Host();
                    string said = messageEnglish;
                    Close();
                    return "Saved worlds: " + (said ?? "hosting " + (selected == 0 ? "a new world" : "'" + world.Title + "'") + ".");
                case "play":
                    Play();
                    return "Saved worlds: into '" + SaveWorlds.CurrentTitle + "'.";
                case "copies":
                    if (world == null)
                    {
                        return "Saved worlds: 'ss worlds copies <n>'.";
                    }

                    return DescribeCopies(world, SaveWorlds.Copies(world));
                case "restore":
                    int which;
                    List<WorldCopy> kept = world == null ? null : SaveWorlds.Copies(world);
                    if (kept == null || args.Length < 4 || !int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out which) || which < 1 || which > kept.Count)
                    {
                        return "Saved worlds: 'ss worlds restore <n> <copy>', the copy's number from 'ss worlds copies <n>'.";
                    }

                    string problem;
                    return SaveWorlds.Restore(world, kept[which - 1], out problem) ? "Saved worlds: '" + world.Title + "' restored from " + kept[which - 1].Name + "." : "Saved worlds: " + problem;
                case "delete":
                    if (world == null)
                    {
                        return "Saved worlds: 'ss worlds delete <n>'.";
                    }

                    string why;
                    return SaveWorlds.Delete(world, out why) ? "Saved worlds: '" + world.Title + "' deleted." : "Saved worlds: " + why;
                case "close":
                    Close();
                    return "Saved worlds: the window is closed.";
                case "permadeath":
                    string onOff = args.Length > 3 ? args[3].ToLowerInvariant() : null;
                    if (world == null || (onOff != "on" && onOff != "off"))
                    {
                        return "Saved worlds: 'ss worlds permadeath <n> on|off'.";
                    }

                    string notWritten;
                    return SaveWorlds.SetPermaDeath(world, onOff == "on", out notWritten)
                        ? "Saved worlds: '" + world.Title + "' now has " + (world.PermaDeath ? "permanent death." : "no permanent death.")
                        : "Saved worlds: " + notWritten;
                default:
                    return "ss worlds [list|open [load|host|copies <n>|delete <n>]|load <n>|host <n|new>|play|copies <n>|restore <n> <copy>|delete <n>|close|permadeath <n> on|off|photo [around up]]";
            }
        }

        private static string Describe(List<SavedWorld> list)
        {
            var text = new StringBuilder("Saved worlds (" + list.Count + "), in use: " + (SaveWorlds.UsesModWorld ? SaveWorlds.Current.Id : "the game's own save") + ".");
            for (int i = 0; i < list.Count; i++)
            {
                SavedWorld world = list[i];
                text.Append("\n").Append(i + 1).Append(". ").Append(world.Title).Append(world.IsGame ? " (the game's own save)" : " (" + world.Id + ")")
                    .Append(" - ").Append(Facts(world, false)).Append(" - ").Append(Saved(world.SavedAt, world.HasSave, false)).Append(" - ")
                    .Append(world.Copies.Count).Append(" copies").Append(world.Photo != null ? ", photo" : ", no photo")
                    .Append(world.PermaDeath ? ", permanent death" : ", no permanent death")
                    .Append(SaveWorlds.IsCurrent(world) ? " [in use]" : string.Empty);
            }

            return text.ToString();
        }

        private static string DescribeCopies(SavedWorld world, List<WorldCopy> kept)
        {
            ulong now = SaveWorlds.HashNow(world);
            var text = new StringBuilder("Copies of '" + world.Title + "' (" + kept.Count + "):");
            for (int i = 0; i < kept.Count; i++)
            {
                text.Append("\n").Append(i + 1).Append(". ").Append(kept[i].Name).Append(" - ")
                    .Append(kept[i].Summary == null ? string.Empty : kept[i].Summary.Title + ", " + Facts(kept[i].Summary, false))
                    .Append(kept[i].Hash == now ? " [same as now]" : string.Empty);
            }

            return text.ToString();
        }
    }
}
