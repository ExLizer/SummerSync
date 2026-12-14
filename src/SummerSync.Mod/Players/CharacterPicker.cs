using System;
using System.Globalization;
using HutongGames.PlayMaker;
using SummerSync.Core.Logging;
using SummerSync.Core.Outfits;
using SummerSync.Core.Players;
using SummerSync.Core.Ui;
using SummerSync.Unity.Ui;
using UnityEngine;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// The window where the local player chooses which of the game's people they look like to the others
    /// (<see cref="Wardrobe"/>: the person turning slowly, and a grid of everyone's faces). It opens by itself the first
    /// time the player is in the game world in a session, once the people of that world are kept (<see cref="LookCapture"/>),
    /// with F7 at any time, and in the main menu with CHARACTER in the menu's column (there, the player's figure in a lobby
    /// changes as the choice moves).
    ///
    /// Its second page dresses the person: a piece of the catalog on the head and on the face (<see cref="OutfitCatalog"/>),
    /// and the shirt the player draws (<see cref="ShirtPainter"/>), seen on the turning person as they are chosen.
    ///
    /// Its third page tunes how the people move and where their heads look (<see cref="CharacterTuning"/>): the
    /// person in the picture does what is chosen (crouch, run, lie down...) while the values are moved, and the
    /// head of each person can be set straight.
    ///
    /// The picture is a copy of the person far above the player, on a layer of its own that only a camera of its
    /// own looks at, drawn into a texture. While the window is open the cursor is free, and the game's mouse look
    /// (the components "MouseLook" of the player and of the camera, docs/GAME_NOTES.md) and its keyboard
    /// (<see cref="ChatInput"/>) are held.
    /// </summary>
    internal sealed class CharacterPicker
    {
        public const KeyCode Key = KeyCode.F7;

        private const float Above = 400f;
        private const int TextureSize = 512;
        private const float SpinPerSecond = 35f;
        private const string LookComponent = "MouseLook";

        private static readonly string[] KindNames = { "Standing", "Walking", "Running", "Crouching", "Crouch walking", "Lying down", "Sitting" };
        private static readonly string[] KindNamesSpanish = { "De pie", "Caminando", "Corriendo", "Agachado", "Agachado caminando", "Acostado", "Sentado" };
        private static readonly PoseKind[] Kinds = { PoseKind.Stand, PoseKind.Walk, PoseKind.Run, PoseKind.Crouch, PoseKind.CrouchWalk, PoseKind.Prone, PoseKind.Sit };
        private static readonly string[] ViewNames = { "View: turning", "View: from the front", "View: from the side" };
        private static readonly string[] ViewNamesSpanish = { "Vista: girando", "Vista: de frente", "Vista: de costado" };
        private static readonly string[] HeadNames = { "Head: turn (°)", "Head: up / down (°)", "Head: tilt (°)" };
        private static readonly string[] HeadNamesSpanish = { "Cabeza: giro (°)", "Cabeza: arriba / abajo (°)", "Cabeza: ladeo (°)" };

        private readonly Logger log;
        private readonly LookSync looks;
        private readonly OutfitSync outfits;
        private readonly Wardrobe wardrobe = new Wardrobe();
        private readonly ShirtPainter painter;
        private bool menuMode;
        private readonly UiText titleText = new UiText();
        private readonly UiText[] tabTexts = { new UiText(), new UiText() };
        private readonly UiText[] allTabTexts = { new UiText(), new UiText(), new UiText() };
        private readonly int[] firstRow = new int[2];
        private bool dressing;
        private Outfit editing;
        private bool editingWear;
        private readonly string[] valueTexts = new string[16];
        private readonly float[] valueShown = new float[16];
        private bool open;
        private bool tuning;
        private int index;
        private int kind;
        private int view;
        private string status;
        private bool defaulted;
        private Transform player;
        private CharacterModel preview;
        private GameObject rig;
        private Camera camera;
        private RenderTexture picture;
        private int layer = -1;
        private int mainMaskBefore;
        private Camera mainCamera;
        private float spin;
        private Behaviour[] held = new Behaviour[0];
        private FsmBool inMenu;
        private bool inMenuBefore;
        private string countText;
        private int countIndex = -1;
        private bool countMissing;
        private bool countSpanish;
        public CharacterPicker(Logger log, LookSync looks, OutfitSync outfits)
        {
            this.log = log;
            this.looks = looks;
            this.outfits = outfits;
            painter = new ShirtPainter(log, outfits, wardrobe);
        }

        /// <summary>The window where the shirt is drawn, open over this one; null-safe to ask while closed.</summary>
        public ShirtPainter Painter
        {
            get { return painter; }
        }

        /// <summary>The page's turning person (and what it wears).</summary>
        public Wardrobe Wardrobe
        {
            get { return wardrobe; }
        }

        /// <summary>What the clothes page has chosen so far (kept on "Choose").</summary>
        public Outfit Editing
        {
            get { return editing; }
        }

        /// <summary>Opens the window on its clothes page; with <paramref name="draw"/>, the shirt window over it too.</summary>
        public bool OpenClothes(Transform localPlayer, bool draw)
        {
            if (!Open(localPlayer))
            {
                return false;
            }

            dressing = true;
            tuning = false;
            if (draw)
            {
                painter.Open();
            }

            return true;
        }

        public bool IsOpen
        {
            get { return open; }
        }

        /// <summary>
        /// Opens the window, on the person the player looks like now: in the game world, or in the main menu (with no
        /// page to tune how they move). False if there is neither.
        /// </summary>
        public bool Open(Transform localPlayer)
        {
            if (open)
            {
                return true;
            }

            menuMode = localPlayer == null;
            if (menuMode && !World.HostWorld.InMenu)
            {
                return false;
            }

            player = localPlayer;
            index = looks.Mine >= 0 ? looks.Mine : 0;
            open = true;
            status = null;
            defaulted = false;
            tuning = false;
            dressing = false;
            editing = outfits.Mine;
            editingWear = outfits.WearsShirt;
            wardrobe.Begin(looks.HasChosen ? looks.Mine : 0);
            Dress();
            if (!menuMode)
            {
                layer = FreeLayer();
                BuildRig();
                ShowPerson();
                HoldTheGame(true);
            }

            // The window reads Esc, Enter and the arrows itself; the game must not read them too: in the world the Esc that
            // closes the window would open the game's Esc menu, and in the main menu the game's Esc closes the game.
            ChatInput.PickerHolding = true;

            log.Info(LogCategory.Player, "The character window is open " + (menuMode ? "in the main menu" : "(picture on layer " + layer + ")") + ".");
            return true;
        }

        /// <summary>Closes the window; with <paramref name="choose"/>, the person on it is the player's from now on.</summary>
        public void Close(bool choose)
        {
            if (!open)
            {
                return;
            }

            open = false;

            // Let go at once: the keys that close it (Esc, Enter) are read late in the frame, after the game's own reading of
            // them, which was still held.
            ChatInput.PickerHolding = false;
            painter.Close();
            if (choose)
            {
                looks.Choose(wardrobe.Selected);
                if (!editing.Equals(outfits.Mine))
                {
                    outfits.Choose(editing);
                }

                outfits.Wear(editingWear);
            }

            looks.Previewing = null;
            outfits.Previewing = null;
            outfits.PreviewingWear = null;
            wardrobe.End();

            if (preview != null)
            {
                preview.Destroy();
                preview = null;
            }

            if (rig != null)
            {
                UnityEngine.Object.Destroy(rig);
            }

            if (picture != null)
            {
                picture.Release();
                UnityEngine.Object.Destroy(picture);
                picture = null;
            }

            if (!menuMode)
            {
                HoldTheGame(false);
            }
        }

        /// <summary>Once per frame: the picture follows the player, turns, and the keys are read.</summary>
        public void LateUpdate(Transform localPlayer)
        {
            if (!open)
            {
                return;
            }

            if (menuMode ? !World.HostWorld.InMenu : (localPlayer == null || localPlayer != player))
            {
                Close(false);
                return;
            }

            if (painter.IsOpen)
            {
                // While drawing, the keys are the drawing's; Esc goes back to the clothes.
                painter.LateUpdate();
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    painter.Escape();
                }
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                Step(-1);
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                Step(1);
            }
            else if (!tuning && !dressing && Input.GetKeyDown(KeyCode.UpArrow))
            {
                Step(-Wardrobe.Columns);
            }
            else if (!tuning && !dressing && Input.GetKeyDown(KeyCode.DownArrow))
            {
                Step(Wardrobe.Columns);
            }
            else if (!tuning && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            {
                Close(true);
                return;
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close(false);
                return;
            }

            Dress();
            wardrobe.Update(Time.deltaTime);
            if (index != wardrobe.Selected && wardrobe.Selected >= 0)
            {
                // The page to tune shows the one chosen on the other.
                index = wardrobe.Selected;
                if (!menuMode)
                {
                    ShowPerson();
                }
            }

            if (menuMode)
            {
                looks.Previewing = wardrobe.Selected;
                outfits.Previewing = editing;
                outfits.PreviewingWear = editingWear;
                return;
            }

            // The game takes the cursor back every frame it is not in a menu of its own.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Vector3 stage = player.position + (Vector3.up * Above);
            spin = (spin + (SpinPerSecond * Time.deltaTime)) % 360f;
            float facing = !tuning || view == 0 ? spin : (view == 1 ? 0f : 90f);
            if (preview != null)
            {
                PoseKind shown = tuning ? Kinds[kind] : PoseKind.Stand;
                preview.Forced = shown;
                float eyes = shown == PoseKind.Prone ? 0.55f : shown == PoseKind.Sit ? 0.85f : shown == PoseKind.Crouch || shown == PoseKind.CrouchWalk ? 1.1f : 1.65f;
                preview.Place(new PlayerPose(stage.x, stage.y, stage.z, facing, 0f, eyes), Vector3.zero, Time.deltaTime, float.NaN, null);
            }

            // The whole person, from the soles to above the cap.
            rig.transform.position = stage + new Vector3(0f, 1.0f, 3.1f);
            rig.transform.LookAt(stage + (Vector3.up * 0.9f));
            if (mainCamera != null && mainCamera != Camera.main)
            {
                mainCamera.cullingMask = mainMaskBefore;
                mainCamera = null;
            }

            if (mainCamera == null && Camera.main != null)
            {
                mainCamera = Camera.main;
                mainMaskBefore = mainCamera.cullingMask;
                mainCamera.cullingMask &= ~(1 << layer);
            }
        }

        /// <summary>Draws the window. Only from OnGUI, with the UI kit begun.</summary>
        public void OnGUI()
        {
            if (!open)
            {
                return;
            }

            if (painter.IsOpen)
            {
                float paintWidth = Mathf.Min(Screen.width - Ui.Ui.U(40f), Ui.Ui.U(1280f));
                float paintHeight = Mathf.Min(Screen.height - Ui.Ui.U(40f), Ui.Ui.U(860f));
                painter.OnGUI(new Rect(Mathf.Round((Screen.width - paintWidth) * 0.5f), Mathf.Round((Screen.height - paintHeight) * 0.5f), paintWidth, paintHeight));
                Block();
                return;
            }

            float width = Mathf.Min(Screen.width - Ui.Ui.U(40f), Ui.Ui.U(tuning ? 1040f : 1100f));
            float height = Mathf.Min(Screen.height - Ui.Ui.U(40f), Ui.Ui.U(tuning ? 820f : 760f));
            var window = new Rect(Mathf.Round((Screen.width - width) * 0.5f), Mathf.Round((Screen.height - height) * 0.5f), width, height);
            titleText.Set(tuning ? Texts.Pick("Adjust how they move", "Ajustar cómo se mueven") : dressing ? Texts.Pick("Clothes", "Ropa") : Texts.Pick("Change character", "Cambiar personaje"));
            Rect body = Ui.Ui.Window(window, titleText);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float line = Ui.Ui.RowOf(UiRole.Heading);
            float small = Ui.Ui.RowOf(UiRole.Small);
            float gap = Ui.Ui.U(8f);
            float y = body.y;

            // The page that tunes how the people move is the developers' (Edition).
            bool adjust = !menuMode && Edition.Developer;
            UiText[] tabs = adjust ? allTabTexts : tabTexts;
            tabs[0].Set(Texts.Pick("Character", "Personaje"));
            tabs[1].Set(Texts.Pick("Clothes", "Ropa"));
            if (adjust)
            {
                tabs[2].Set(Texts.Pick("Adjust", "Ajustar"));
            }

            int was = tuning ? 2 : dressing ? 1 : 0;
            int page = Ui.Ui.Tabs(new Rect(body.x, y, Ui.Ui.U(adjust ? 540f : 360f), control), tabs, was);
            if (page != was)
            {
                tuning = page == 2;
                dressing = page == 1;
                status = null;
                defaulted = false;
            }

            y += control + gap;

            float footY = body.yMax - control;
            if (!tuning)
            {
                if (dressing)
                {
                    DrawClothes(new Rect(body.x, y, body.width, footY - gap - y));
                }
                else
                {
                    wardrobe.Draw(new Rect(body.x, y, body.width, footY - gap - y));
                }

                float buttonWidth = Ui.Ui.U(220f);
                var cancel = new Rect(body.xMax - buttonWidth, footY, buttonWidth, control);
                var choose = new Rect(cancel.x - gap - buttonWidth, footY, buttonWidth, control);
                if (Ui.Ui.Button(choose, Texts.Pick("Choose", "Elegir"), true, UiButton.Main))
                {
                    Close(true);
                    return;
                }

                if (Ui.Ui.Button(cancel, Texts.Pick("Cancel", "Cancelar")))
                {
                    Close(false);
                    return;
                }

                UiText keys = Ui.Ui.Of(Texts.Pick("Click or the arrows to choose   [Enter] keep it   [Esc] cancel", "Clic o las flechas para elegir   [Enter] quedártelo   [Esc] cancelar"));
                Ui.Ui.KeyLine(new Rect(body.x, footY, choose.x - gap - body.x, control), keys, Ui.Ui.Px(UiRole.Small), UiColors.Muted, TextAnchor.MiddleLeft, false, UiFace.Body);
                Block();
                return;
            }

            // The person on the left, with a way to the one before and after; the values on the right.
            float arrow = Ui.Ui.U(44f);
            float side = Mathf.Round(Mathf.Min(body.width * 0.42f, footY - gap - y - line - small - gap));
            var frame = new Rect(body.x + arrow + gap, y, side, side);
            Ui.Ui.Fill(frame, UiColors.MaroonDark);
            if (picture != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(frame, picture, ScaleMode.ScaleToFit, false);
            }

            Ui.Ui.Frame(frame, UiColors.White, Ui.Ui.Line);
            float arrowHeight = Ui.Ui.U(64f);
            float arrowY = Mathf.Round(frame.y + ((side - arrowHeight) * 0.5f));
            if (Ui.Ui.Button(new Rect(frame.x - gap - arrow, arrowY, arrow, arrowHeight), "<"))
            {
                Step(-1);
            }

            if (Ui.Ui.Button(new Rect(frame.xMax + gap, arrowY, arrow, arrowHeight), ">"))
            {
                Step(1);
            }

            float under = frame.yMax + gap;
            Characters.Look look = Characters.At(index);
            Ui.Ui.Label(new Rect(frame.x, under, side, line), Ui.Ui.Of(look == null ? Texts.Pick("Capsule", "Cápsula") : look.Shown), UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleCenter, true);
            under += line;
            bool missing = preview == null && look != null;
            if (countText == null || countIndex != index || countMissing != missing || countSpanish != Texts.Spanish)
            {
                countIndex = index;
                countMissing = missing;
                countSpanish = Texts.Spanish;
                countText = (index + 1).ToString(CultureInfo.InvariantCulture) + Texts.Pick(" of ", " de ") + Characters.All.Length
                    + (missing ? Texts.Pick("  ·  not in this world", "  ·  no está en este mundo") : string.Empty);
            }

            Ui.Ui.Label(new Rect(frame.x, under, side, small), Ui.Ui.Of(countText), UiFace.Body, UiRole.Small, UiColors.Muted, TextAnchor.MiddleCenter);

            float right = frame.xMax + gap + arrow + Ui.Ui.U(28f);
            DrawTuning(new Rect(right, y, body.xMax - right, footY - gap - y), look);

            float closeWidth = Ui.Ui.U(200f);
            if (Ui.Ui.Button(new Rect(body.xMax - closeWidth, footY, closeWidth, control), Texts.Pick("Close", "Cerrar")))
            {
                Close(false);
                return;
            }

            string said = status;
            if (said == null)
            {
                said = defaulted
                    ? Texts.Pick("Default values for what is shown (press Save to keep them).", "Valores de fábrica para lo que se ve (falta Guardar para que quede).")
                    : Texts.Pick(
                        "Changes show in the view and on the other players. \"Save\" keeps them for next time.",
                        "Los cambios se ven en la vista y en los demás jugadores. \"Guardar\" los deja para la próxima vez.");
            }

            Ui.Ui.Cell(new Rect(body.x, footY, body.width - closeWidth - gap, control), Ui.Ui.Of(said), UiColors.Muted);
            Block();
        }

        // Last of all: a click no control of the window took is taken here, so that it does not reach what else the GUI draws.
        // The game's own menu does not look at the GUI (its buttons take the mouse by a ray): in the menu its buttons are
        // switched off while the window is open (Menu.MenuClicks).
        private static void Block()
        {
            GUI.Button(new Rect(0f, 0f, Screen.width, Screen.height), GUIContent.none, UiSkin.Bare);
        }

        // The values of what is being shown, and the head of the person on the picture.
        private void DrawTuning(Rect area, Characters.Look look)
        {
            PoseSettings settings = CharacterTuning.Settings;
            float control = Ui.Ui.RowOf(UiRole.Button);
            float gap = Ui.Ui.U(8f);
            float arrow = Ui.Ui.U(44f);
            float row = Ui.Ui.U(50f);
            float y = area.y;
            if (Ui.Ui.Button(new Rect(area.x, y, arrow, control), "<"))
            {
                kind = (kind + Kinds.Length - 1) % Kinds.Length;
            }

            Ui.Ui.Label(new Rect(area.x + arrow, y, area.width - (2f * arrow), control), Ui.Ui.Of((Texts.Spanish ? KindNamesSpanish : KindNames)[kind]), UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleCenter, true);
            if (Ui.Ui.Button(new Rect(area.xMax - arrow, y, arrow, control), ">"))
            {
                kind = (kind + 1) % Kinds.Length;
            }

            y += control + gap;
            if (Ui.Ui.Button(new Rect(area.x, y, area.width, control), (Texts.Spanish ? ViewNamesSpanish : ViewNames)[view]))
            {
                view = (view + 1) % ViewNames.Length;
            }

            y += control + gap;
            PoseValue[] group = GroupOf(Kinds[kind]);
            int slot = 0;
            for (int i = 0; group != null && i < group.Length; i++, slot++)
            {
                PoseValue value = group[i];
                float now = settings[value];
                float moved = Slider(new Rect(area.x, y, area.width, row), value.Label, now, value.Least, value.Most, slot);
                if (moved != now)
                {
                    settings.Set(value, moved);
                    status = null;
                    defaulted = false;
                }

                y += row;
            }

            if (group == null)
            {
                Ui.Ui.Paragraph(
                    new Rect(area.x, y, area.width, row),
                    Ui.Ui.Of(Texts.Pick("This animation is the game's: it has no values of its own.", "Esta animación es del juego: no tiene valores propios.")),
                    UiFace.Body,
                    Ui.Ui.Px(UiRole.Small),
                    UiColors.Muted);
                y += row;
            }

            y += gap;
            if (look != null)
            {
                for (int axis = 0; axis < 3; axis++, slot++)
                {
                    float now = settings.Head(look.Index, axis);
                    float moved = Slider(new Rect(area.x, y, area.width, row), (Texts.Spanish ? HeadNamesSpanish : HeadNames)[axis], now, -PoseSettings.HeadTune, PoseSettings.HeadTune, slot);
                    if (moved != now)
                    {
                        settings.SetHead(look.Index, axis, Mathf.Round(moved * 2f) * 0.5f);
                        status = null;
                        defaulted = false;
                    }

                    y += row;
                }
            }

            y += gap;
            float half = Mathf.Floor((area.width - gap) * 0.5f);
            if (Ui.Ui.Button(new Rect(area.x, y, half, control), Texts.Pick("Save", "Guardar"), true, UiButton.Main))
            {
                status = CharacterTuning.Save();
                defaulted = false;
            }

            if (Ui.Ui.Button(new Rect(area.xMax - half, y, half, control), Texts.Pick("Defaults", "De fábrica")))
            {
                if (group != null)
                {
                    settings.Reset(group);
                }

                if (look != null)
                {
                    settings.ResetHead(look.Index);
                }

                status = null;
                defaulted = true;
            }
        }

        private float Slider(Rect area, string label, float value, float least, float most, int slot)
        {
            // The number is written again only when it changes: OnGUI runs several times a frame.
            if (valueTexts[slot] == null || valueShown[slot] != value)
            {
                valueShown[slot] = value;
                valueTexts[slot] = value.ToString(Mathf.Abs(most - least) <= 2f ? "0.00" : "0.#", CultureInfo.InvariantCulture);
            }

            float small = Ui.Ui.RowOf(UiRole.Small);
            float number = Ui.Ui.U(70f);
            Ui.Ui.Label(new Rect(area.x, area.y, area.width - number, small), Ui.Ui.Of(label), UiFace.Body, UiRole.Small, UiColors.White);
            Ui.Ui.Label(new Rect(area.xMax - number, area.y, number, small), Ui.Ui.Of(valueTexts[slot]), UiFace.Body, UiRole.Small, UiColors.Yellow, TextAnchor.MiddleRight);
            return GUI.HorizontalSlider(new Rect(area.x, area.y + small + Ui.Ui.U(2f), area.width, Ui.Ui.U(14f)), value, least, most);
        }

        private static PoseValue[] GroupOf(PoseKind shown)
        {
            switch (shown)
            {
                case PoseKind.Crouch:
                    return PoseSettings.Groups[0];
                case PoseKind.CrouchWalk:
                    return PoseSettings.Groups[1];
                case PoseKind.Run:
                    return PoseSettings.Groups[2];
                case PoseKind.Prone:
                    return PoseSettings.Groups[3];
                case PoseKind.Walk:
                case PoseKind.Stand:
                    return PoseSettings.Groups[4];
                default:
                    return null;
            }
        }

        private void Step(int by)
        {
            wardrobe.Step(by);
        }

        // What the turning person wears: the clothes chosen on the page, and the drawing while it is drawn.
        private void Dress()
        {
            wardrobe.Outfit = editing;
            if (!painter.IsOpen)
            {
                wardrobe.Shirt = editingWear ? outfits.MyShirt : null;
            }
        }

        // The clothes page: the person turning on the left; on the right a list for the head and one for the face, and the shirt.
        private void DrawClothes(Rect area)
        {
            float gap = Ui.Ui.U(20f);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float heading = Ui.Ui.RowOf(UiRole.Heading);
            float row = Ui.Ui.RowOf(UiRole.Body);
            float side = Mathf.Round(Mathf.Min(area.height - heading - Ui.Ui.U(60f), area.width * 0.4f));
            var frame = new Rect(area.x, area.y, side, side);
            wardrobe.DrawPicture(frame);
            Characters.Look look = Characters.At(wardrobe.Selected);
            Ui.Ui.Label(new Rect(frame.x, frame.yMax + Ui.Ui.U(6f), side, heading), Ui.Ui.Of(look == null ? Texts.Pick("Capsule", "Cápsula") : look.Shown), UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleCenter, true);
            string note = look == null
                ? Texts.Pick("A capsule wears nothing: choose a person on the first page.", "Una cápsula no lleva nada: elegí una persona en la primera página.")
                : wardrobe.ShirtProblem != null
                    ? Texts.Pick("This person's clothes cannot take a drawing.", "La ropa de esta persona no admite un dibujo.")
                    : null;
            if (note != null)
            {
                Ui.Ui.Paragraph(new Rect(frame.x, frame.yMax + Ui.Ui.U(6f) + heading, side, area.yMax - frame.yMax - heading), Ui.Ui.Of(note), UiFace.Body, Ui.Ui.Px(UiRole.Small), UiColors.Warning, TextAnchor.UpperCenter);
            }

            float right = frame.xMax + gap;
            float width = area.xMax - right;
            float column = Mathf.Floor((width - gap) * 0.5f);
            float listTop = area.y + heading;
            float shirtHeight = (2f * control) + (3f * Ui.Ui.U(8f)) + heading;
            float listHeight = area.yMax - listTop - shirtHeight - Ui.Ui.U(8f);
            for (int slot = 0; slot < 2; slot++)
            {
                var slotKind = (OutfitSlot)slot;
                float x = right + (slot * (column + gap));
                Ui.Ui.Label(new Rect(x, area.y, column, heading), Ui.Ui.Of(slotKind == OutfitSlot.Head ? Texts.Pick("Head", "Cabeza") : Texts.Pick("Face", "Cara")), UiFace.Caps, UiRole.Heading, UiColors.Yellow);
                int[] choices = OutfitCatalog.Choices(slotKind);
                var list = new Rect(x, listTop, column, listHeight);
                int first = firstRow[slot];
                int shown = Ui.Ui.List(list, choices.Length, row, ref first);
                firstRow[slot] = first;
                float rowWidth = Ui.Ui.ListWidth(list, choices.Length, row);
                for (int i = 0; i < shown; i++)
                {
                    int choice = choices[first + i];
                    bool chosen = editing[slotKind] == choice;
                    bool kept = Available(choice);
                    var place = new Rect(list.x, list.y + (i * row), rowWidth, row);
                    if (Ui.Ui.RowButton(place, first + i, chosen) && kept)
                    {
                        editing = editing.With(slotKind, choice);
                    }

                    Ui.Ui.Label(
                        new Rect(place.x + Ui.Ui.U(10f), place.y, place.width - Ui.Ui.U(14f), row),
                        Ui.Ui.Of(OutfitCatalog.Name(choice, Texts.Spanish)),
                        UiFace.Body,
                        UiRole.Body,
                        kept ? (chosen ? UiColors.Yellow : UiColors.White) : UiColors.Disabled);
                }
            }

            // The drawn shirt: wear it or not, and the window to draw it.
            float y = area.yMax - shirtHeight + Ui.Ui.U(8f);
            Ui.Ui.Label(new Rect(right, y, width, heading), Ui.Ui.Of(Texts.Pick("Shirt", "Remera")), UiFace.Caps, UiRole.Heading, UiColors.Yellow);
            y += heading + Ui.Ui.U(8f);
            bool has = outfits.MyShirt != null;
            bool wear = Ui.Ui.Check(new Rect(right, y, width, control), editingWear && has, Ui.Ui.Of(has ? Texts.Pick("Wear my drawing", "Llevar mi dibujo") : Texts.Pick("Wear my drawing (draw one first)", "Llevar mi dibujo (primero dibujá uno)")));
            if (has && wear != editingWear)
            {
                editingWear = wear;
            }

            y += control + Ui.Ui.U(8f);
            if (Ui.Ui.Button(new Rect(right, y, Ui.Ui.U(260f), control), has ? Texts.Pick("Draw the shirt…", "Dibujar la remera…") : Texts.Pick("Draw a shirt…", "Dibujar una remera…")))
            {
                painter.Open();
            }

            Ui.Ui.Label(
                new Rect(right + Ui.Ui.U(276f), y, width - Ui.Ui.U(276f), control),
                Ui.Ui.Of(Texts.Pick("Others see what you draw unless they hide it in the mod's settings.", "Los demás ven lo que dibujás, salvo que lo oculten en los ajustes del mod.")),
                UiFace.Body,
                UiRole.Small,
                UiColors.Muted);
        }

        // A piece this machine has kept from a world (the person's own and nothing always are).
        private static bool Available(int choice)
        {
            if (choice < Outfit.FirstPiece)
            {
                return true;
            }

            LookCache cache = LookStore.Current;
            return cache != null && cache.FindAccessory(choice - Outfit.FirstPiece) != null;
        }

        private void ShowPerson()
        {
            if (preview != null)
            {
                preview.Destroy();
                preview = null;
            }

            Characters.Look look = Characters.At(index);
            if (look != null)
            {
                preview = CharacterModel.Build(look, null, "Character window: " + look.Name, layer, CharacterTuning.Settings);
                if (preview == null)
                {
                    log.Warning(LogCategory.Player, "The character window could not find " + look.Name + " in this world (" + look.Where + ").");
                }
                else
                {
                    log.Info(LogCategory.Player, "The character window shows " + look.Name + " " + preview.Describe() + ".");
                }
            }
        }

        private void BuildRig()
        {
            rig = new GameObject("SummerSync character window");
            rig.transform.position = player.position;
            picture = new RenderTexture(TextureSize, TextureSize, 16);
            camera = rig.AddComponent<Camera>();
            camera.targetTexture = picture;
            camera.cullingMask = 1 << layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = UiColors.MaroonDark;
            camera.fieldOfView = 38f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            camera.depth = -50f;
            Light light = rig.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << layer;
            light.intensity = 0.9f;
        }

        // The game's mouse look held while the cursor is in use, and the game told it is in a menu.
        private void HoldTheGame(bool hold)
        {
            if (hold)
            {
                var found = new System.Collections.Generic.List<Behaviour>();
                Behaviour[] behaviours = player.GetComponentsInChildren<Behaviour>(true);
                for (int i = 0; i < behaviours.Length; i++)
                {
                    if (behaviours[i] != null && behaviours[i].GetType().Name == LookComponent && behaviours[i].enabled)
                    {
                        behaviours[i].enabled = false;
                        found.Add(behaviours[i]);
                    }
                }

                held = found.ToArray();
                inMenu = FsmVariables.GlobalVariables.FindFsmBool("PlayerInMenu");
                if (inMenu != null)
                {
                    inMenuBefore = inMenu.Value;
                    inMenu.Value = true;
                }

                return;
            }

            for (int i = 0; i < held.Length; i++)
            {
                // Unity's null check is also true for a destroyed object.
                if (held[i] != null)
                {
                    held[i].enabled = true;
                }
            }

            held = new Behaviour[0];
            if (inMenu != null)
            {
                inMenu.Value = inMenuBefore;
                inMenu = null;
            }

            if (mainCamera != null)
            {
                mainCamera.cullingMask = mainMaskBefore;
                mainCamera = null;
            }

            // Closed because the world went away, the cursor stays the menu's; and over a menu of the game's own (its Esc
            // menu, open before the window), the game keeps it free.
            if (Application.loadedLevelName == "GAME" && !inMenuBefore)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        // A layer no one in the game has named: the picture's own.
        private static int FreeLayer()
        {
            for (int i = 31; i >= 8; i--)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                {
                    return i;
                }
            }

            return 31;
        }
    }
}
