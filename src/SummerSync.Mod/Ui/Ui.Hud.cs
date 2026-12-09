using UnityEngine;

namespace SummerSync.Unity.Ui
{
    /// <summary>
    /// The game's top left (THIRST down to MONEY) and the mod's rows under it, where the game has them on this screen: read
    /// from the game's own HUD (its boxes are drawn by an orthographic camera, so where they land depends on the screen's
    /// shape), and measured parts of the screen's height while it is not there (the main menu).
    /// </summary>
    internal static partial class Ui
    {
        /// <summary>The first row of the top left that is the mod's: the one under MONEY (THIRST is row 0).</summary>
        public const int HudFree = 7;

        // The mod's rows taken in this event of the GUI (Ui.Begin starts again from HudFree).
        private static int hudTaken;

        /// <summary>
        /// The next free row of the top left under MONEY in this event of the GUI: every line of the mod's there (the police,
        /// a patrol, a job, a race, a trade, a night run) takes the next one, in the order they are drawn, so they never fall
        /// on each other. Call it the same way in every event (not only when painting).
        /// </summary>
        public static int HudNext()
        {
            return HudFree + hudTaken++;
        }

        // Measured on 1280 x 1024 (FINDINGS, "La interfaz del mod"), as parts of the screen's height from the top left: the
        // middle of THIRST's box, the step between rows, a box's height, the labels' right edge and a box's left and right.
        private const float HudFirstAt = 0.0669f;
        private const float HudStepAt = 0.02f;
        private const float HudBoxAt = 0.0142f;
        private const float HudLabelRightAt = 0.1104f;
        private const float HudBoxLeftAt = 0.1155f;
        private const float HudBoxRightAt = 0.1904f;

        private static float hudFirst;
        private static float hudStep;
        private static float hudBox;
        private static float hudLabelRight;
        private static float hudBoxLeft;
        private static float hudBoxRight;
        private static int hudWidth = -1;
        private static int hudHeight = -1;
        private static int hudSerial = -1;
        private static bool hudFromGame;
        private static float hudNextLook;

        /// <summary>Whether the top left's places come from the game's own HUD (not the measured parts of the screen).</summary>
        public static bool HudFromGame
        {
            get
            {
                Hud();
                return hudFromGame;
            }
        }

        /// <summary>
        /// A row of the top left as the game's: the label right aligned before the box (its yellow capitals, shadowed) and the
        /// value on the black box (white capitals), as THIRST and MONEY. <see cref="HudFree"/> is the row under MONEY. The box
        /// is as wide as the game's, or wider for a longer value.
        /// </summary>
        public static void HudRow(int row, UiText label, UiText value, Color valueColor)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Hud();
            float middle = hudFirst + (row * hudStep);
            int labelPx = Mathf.Max(8, Mathf.RoundToInt(hudBox * 1.22f));
            int valuePx = Mathf.Max(8, Mathf.RoundToInt(hudBox * 1.12f));
            float pad = Mathf.Max(2f, Mathf.Round(hudBox * 0.3f));
            float width = hudBoxRight - hudBoxLeft;
            if (value != null && value.Text.Length > 0)
            {
                width = Mathf.Max(width, Measure(value, UiFace.Caps, valuePx).x + (2f * pad));
            }

            var box = new Rect(Mathf.Round(hudBoxLeft), Mathf.Round(middle - (hudBox * 0.5f)), Mathf.Round(width), Mathf.Round(hudBox));
            if (Covers(new Rect(0f, box.y, box.xMax, box.height)))
            {
                // Under a window drawn before it (the stages draw in turn): left out, as the game's own rows are under it.
                return;
            }

            if (label != null)
            {
                Label(new Rect(0f, Mathf.Round(middle - (hudStep * 0.5f)), Mathf.Round(hudLabelRight), Mathf.Round(hudStep)), label, UiFace.Caps, labelPx, UiColors.GameYellow, TextAnchor.MiddleRight, true);
            }

            if (value != null)
            {
                Fill(box, Color.black);
                Label(new Rect(box.x + pad, box.y, box.width - pad, box.height), value, UiFace.Caps, valuePx, valueColor, TextAnchor.MiddleLeft, false);
            }
        }

        /// <summary>Where a row's box is on the screen (its height is the game's box's).</summary>
        public static Rect HudBoxOf(int row)
        {
            Hud();
            float middle = hudFirst + (row * hudStep);
            return new Rect(Mathf.Round(hudBoxLeft), Mathf.Round(middle - (hudBox * 0.5f)), Mathf.Round(hudBoxRight - hudBoxLeft), Mathf.Round(hudBox));
        }

        // The places of the top left on this screen: from the game's HUD once a scene and screen (looked for again every
        // few seconds while it is missing), else the measured parts of the screen's height.
        private static void Hud()
        {
            int width = Screen.width;
            int height = Screen.height;
            int serial = LevelSerial;
            bool same = width == hudWidth && height == hudHeight && serial == hudSerial;
            if (same && (hudFromGame || Time.realtimeSinceStartup < hudNextLook))
            {
                return;
            }

            hudWidth = width;
            hudHeight = height;
            hudSerial = serial;
            hudNextLook = Time.realtimeSinceStartup + 2f;
            hudFromGame = Level == "GAME" && HudFromGameObjects(height);
            if (!hudFromGame)
            {
                hudFirst = HudFirstAt * height;
                hudStep = HudStepAt * height;
                hudBox = HudBoxAt * height;
                hudLabelRight = HudLabelRightAt * height;
                hudBoxLeft = HudBoxLeftAt * height;
                hudBoxRight = HudBoxRightAt * height;
            }
        }

        // The game's THIRST and MONEY boxes and MONEY's label through the camera that draws them (allocates; seldom).
        private static bool HudFromGameObjects(int height)
        {
            GameObject thirst = GameObject.Find("GUI/HUD/Thrist/BarBG");
            GameObject money = GameObject.Find("GUI/HUD/Money/BarBG");
            GameObject label = GameObject.Find("GUI/HUD/Money/HUDLabel");
            if (thirst == null || money == null || label == null)
            {
                return false;
            }

            Camera camera = null;
            int layer = 1 << money.layer;
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length && camera == null; i++)
            {
                if (cameras[i].orthographic && (cameras[i].cullingMask & layer) != 0)
                {
                    camera = cameras[i];
                }
            }

            if (camera == null)
            {
                return false;
            }

            Transform box = money.transform;
            Vector3 half = box.lossyScale * 0.5f;
            Vector3 first = camera.WorldToScreenPoint(thirst.transform.position);
            Vector3 middle = camera.WorldToScreenPoint(box.position);
            Vector3 left = camera.WorldToScreenPoint(box.position - (box.right * half.x));
            Vector3 right = camera.WorldToScreenPoint(box.position + (box.right * half.x));
            Vector3 top = camera.WorldToScreenPoint(box.position + (box.up * half.y));
            Vector3 bottom = camera.WorldToScreenPoint(box.position - (box.up * half.y));
            Vector3 labelAt = camera.WorldToScreenPoint(label.transform.position);
            float step = (first.y - middle.y) / 6f;
            if (step <= 1f || right.x <= left.x || top.y <= bottom.y)
            {
                return false;
            }

            // Screen points count up from the bottom; the GUI's, down from the top.
            hudFirst = height - first.y;
            hudStep = step;
            hudBox = top.y - bottom.y;
            hudLabelRight = labelAt.x;
            hudBoxLeft = left.x;
            hudBoxRight = right.x;
            return true;
        }
    }
}
