using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SummerSync.Unity.Ui
{
    /// <summary>The small pictures of the mod's screens: shapes for the map and the rows, and the game's own icons.</summary>
    internal enum UiIcon
    {
        None = 0,
        Disc,
        Ring,
        Square,
        Diamond,
        Triangle,

        /// <summary>The map's arrow for where one is and looks.</summary>
        Arrow,
        Check,
        Cross,

        // The game's own (its crosshair's), found by name; a shape stands in until they are loaded.

        /// <summary>The hand: something to use.</summary>
        Use,

        /// <summary>The cart: something to buy.</summary>
        Buy,

        /// <summary>The wheel: something to drive.</summary>
        Drive,

        /// <summary>The tick: something to put on.</summary>
        Assemble,

        /// <summary>The no sign: something to take off.</summary>
        Disassemble,

        /// <summary>A seat.</summary>
        Passenger,

        /// <summary>The mouse with its left button.</summary>
        Mouse,

        /// <summary>The wrench and the hammer.</summary>
        Tools,
    }

    /// <summary>
    /// The kit's pictures: a white pixel to fill with, shapes drawn once in white (to be tinted), a paper, and the game's
    /// crosshair icons and paper read from the running game by name (never copied into the mod). Everything made here is the
    /// mod's: no texture of Unity's own is used.
    /// </summary>
    internal static class UiArt
    {
        private const int ShapeSize = 64;
        private const int PaperSize = 128;

        // The game's textures, by name (FINDINGS, "La interfaz del mod").
        private static readonly string[] GameNames = { "gui_uset", "gui_buy", "gui_drive", "gui_assemble", "gui_disassemble", "gui_passenger", "gui_mouse_l", "gui_mode_tools" };
        private static readonly UiIcon[] StandIns = { UiIcon.Ring, UiIcon.Square, UiIcon.Ring, UiIcon.Check, UiIcon.Cross, UiIcon.Check, UiIcon.Disc, UiIcon.Cross };
        private const string GamePaperName = "paper";

        private static readonly Texture2D[] Shapes = new Texture2D[(int)UiIcon.Cross + 1];
        private static readonly Texture2D[] Game = new Texture2D[GameNames.Length];
        private static Texture2D solid;
        private static Texture2D paper;
        private static Texture2D gamePaper;
        private static string lookedLevel;
        private static int lookedSerial = -1;
        private static int looks;

        /// <summary>One white pixel: every flat colour of the kit is this, tinted.</summary>
        public static Texture2D Solid
        {
            get
            {
                if (solid == null)
                {
                    solid = Make(1, 1, "solid");
                    solid.SetPixel(0, 0, Color.white);
                    solid.Apply();
                }

                return solid;
            }
        }

        /// <summary>The game's paper if it is loaded (the world), otherwise one of the kit's.</summary>
        public static Texture2D Paper
        {
            get
            {
                LookForGame();
                if (gamePaper != null)
                {
                    return gamePaper;
                }

                if (paper == null)
                {
                    paper = MakePaper();
                }

                return paper;
            }
        }

        /// <summary>Whether the paper is the game's.</summary>
        public static bool PaperIsGame
        {
            get { return gamePaper != null; }
        }

        /// <summary>The picture of an icon: the game's if it is one of the game's and loaded, else a white shape.</summary>
        public static Texture2D Of(UiIcon icon)
        {
            if (icon == UiIcon.None)
            {
                return null;
            }

            if (icon >= UiIcon.Use)
            {
                LookForGame();
                int game = icon - UiIcon.Use;
                if (Game[game] != null)
                {
                    return Game[game];
                }

                icon = StandIns[game];
            }

            if (icon == UiIcon.Square)
            {
                return Solid;
            }

            int index = (int)icon;
            if (Shapes[index] == null)
            {
                Shapes[index] = MakeShape(icon);
            }

            return Shapes[index];
        }

        /// <summary>Whether the game's own picture of that icon is loaded.</summary>
        public static bool IsGame(UiIcon icon)
        {
            return icon >= UiIcon.Use && Game[icon - UiIcon.Use] != null;
        }

        /// <summary>What was found, for <c>ss ui fonts</c>.</summary>
        public static string Describe()
        {
            LookForGame();
            int found = 0;
            for (int i = 0; i < Game.Length; i++)
            {
                found += Game[i] != null ? 1 : 0;
            }

            return "The game's pictures (looked for " + looks + " time(s), the last in '" + lookedLevel + "'): " + found + " of " + Game.Length + " icons, the paper "
                + (gamePaper != null ? gamePaper.width + "x" + gamePaper.height : "not loaded (the kit's stands in)");
        }

        // Once per scene, the first time something of the game's is asked for: the list of loaded textures is long.
        private static void LookForGame()
        {
            int serial = Ui.LevelSerial;
            if (serial == lookedSerial)
            {
                return;
            }

            lookedSerial = serial;
            lookedLevel = Ui.Level;
            looks++;
            Object[] textures = Resources.FindObjectsOfTypeAll(typeof(Texture2D));
            for (int i = 0; i < textures.Length; i++)
            {
                var texture = textures[i] as Texture2D;
                if (texture == null)
                {
                    continue;
                }

                string name = texture.name;
                if (gamePaper == null && name == GamePaperName && texture.width >= 256 && texture.height >= 256)
                {
                    gamePaper = texture;
                    continue;
                }

                for (int g = 0; g < GameNames.Length; g++)
                {
                    if (Game[g] == null && name == GameNames[g])
                    {
                        Game[g] = texture;
                    }
                }
            }
        }

        private static Texture2D Make(int width, int height, string name)
        {
            return new Texture2D(width, height, TextureFormat.ARGB32, false)
            {
                name = "SummerSync ui " + name,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        // A shape in white, its edge smoothed by looking at 4 x 4 points in each pixel.
        private static Texture2D MakeShape(UiIcon icon)
        {
            Texture2D texture = Make(ShapeSize, ShapeSize, icon.ToString().ToLowerInvariant());
            var pixels = new Color32[ShapeSize * ShapeSize];
            for (int y = 0; y < ShapeSize; y++)
            {
                for (int x = 0; x < ShapeSize; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            // From -1 to 1 across the picture, y up.
                            float u = (((x + ((sx + 0.5f) / 4f)) / ShapeSize) * 2f) - 1f;
                            float v = (((y + ((sy + 0.5f) / 4f)) / ShapeSize) * 2f) - 1f;
                            inside += Inside(icon, u, v) ? 1 : 0;
                        }
                    }

                    pixels[(y * ShapeSize) + x] = new Color32(255, 255, 255, (byte)((inside * 255) / 16));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static bool Inside(UiIcon icon, float u, float v)
        {
            float r = (float)Math.Sqrt((u * u) + (v * v));
            switch (icon)
            {
                case UiIcon.Disc:
                    return r <= 0.92f;
                case UiIcon.Ring:
                    return r <= 0.92f && r >= 0.58f;
                case UiIcon.Diamond:
                    return Math.Abs(u) + Math.Abs(v) <= 0.94f;
                case UiIcon.Triangle:
                    // Pointing up, its base at the bottom.
                    return v >= -0.8f && v <= 0.9f && Math.Abs(u) <= (0.9f - v) * 0.55f;
                case UiIcon.Arrow:
                    // An arrowhead pointing up, notched at the back (the map's "you").
                    return v <= 0.92f && v >= -0.85f && Math.Abs(u) <= (0.92f - v) * 0.4f && v >= -0.4f - (Math.Abs(u) * 0.64f);
                case UiIcon.Check:
                    return Segment(u, v, -0.7f, 0.05f, -0.2f, -0.55f, 0.17f) || Segment(u, v, -0.2f, -0.55f, 0.75f, 0.65f, 0.17f);
                case UiIcon.Cross:
                    return Segment(u, v, -0.65f, -0.65f, 0.65f, 0.65f, 0.16f) || Segment(u, v, -0.65f, 0.65f, 0.65f, -0.65f, 0.16f);
                default:
                    return false;
            }
        }

        // Within so much of the segment from (ax, ay) to (bx, by).
        private static bool Segment(float u, float v, float ax, float ay, float bx, float by, float half)
        {
            float dx = bx - ax;
            float dy = by - ay;
            float t = (((u - ax) * dx) + ((v - ay) * dy)) / ((dx * dx) + (dy * dy));
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float px = ax + (t * dx) - u;
            float py = ay + (t * dy) - v;
            return (px * px) + (py * py) <= half * half;
        }

        // A warm off-white with fibres and faint marks, the same every time; it repeats without a seam.
        private static Texture2D MakePaper()
        {
            Texture2D texture = Make(PaperSize, PaperSize, "paper");
            texture.wrapMode = TextureWrapMode.Repeat;
            var random = new System.Random(1995);
            var light = new float[PaperSize * PaperSize];
            for (int i = 0; i < light.Length; i++)
            {
                light[i] = (float)((random.NextDouble() - 0.5) * 0.05);
            }

            // Fibres: short lines a little darker, along x mostly.
            for (int f = 0; f < 140; f++)
            {
                int x = random.Next(PaperSize);
                int y = random.Next(PaperSize);
                int length = 4 + random.Next(10);
                float dark = (float)(0.02 + (random.NextDouble() * 0.04));
                for (int s = 0; s < length; s++)
                {
                    int at = (((y + (s / 4)) % PaperSize) * PaperSize) + ((x + s) % PaperSize);
                    light[at] -= dark;
                }
            }

            var pixels = new Color32[PaperSize * PaperSize];
            Color32 basis = UiColors.Paper;
            for (int i = 0; i < pixels.Length; i++)
            {
                float k = 1f + light[i];
                pixels[i] = new Color32(Channel(basis.r, k), Channel(basis.g, k), Channel(basis.b, k * 0.99f), 255);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static byte Channel(byte value, float k)
        {
            float v = value * k;
            return (byte)(v < 0f ? 0f : v > 255f ? 255f : v);
        }
    }
}
