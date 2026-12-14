using System.Collections.Generic;
using SummerSync.Core.Outfits;
using SummerSync.Core.Players;
using SummerSync.Core.Ui;
using SummerSync.Unity.Ui;
using UnityEngine;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// The page where a player picks who they look like: on the left the chosen person turning slowly, on the right a
    /// grid with the face and name of each one. It works in the main menu as in the game world, because the people are
    /// made from the looks this machine kept (<see cref="LookCapture"/>, <see cref="MenuFigure"/>), not from the world.
    ///
    /// The people stand in a studio of their own, far below everything, on a layer nothing else uses, lit by its own lights
    /// and seen by its own camera, which draws into textures: the turning picture every frame, and each face once when the
    /// page opens, or when its look is kept while the page is open. A look this machine has not kept yet (it has not been in
    /// a world with the mod where that person is) shows dimmed and cannot be picked, and the page says why.
    /// </summary>
    internal sealed class Wardrobe
    {
        /// <summary>The look that is the capsule (no person).</summary>
        public const int Capsule = -1;

        /// <summary>How many faces a row of the grid has.</summary>
        public const int Columns = 4;
        private const int PictureSize = 512;
        private const int FaceWidth = 128;
        private const int FaceHeight = 144;
        private const float SpinPerSecond = 30f;
        private static readonly Vector3 Studio = new Vector3(0f, -3000f, 0f);

        private readonly List<int> order = new List<int>();
        private readonly Dictionary<int, RenderTexture> faces = new Dictionary<int, RenderTexture>();
        private readonly Dictionary<int, Texture2D> textures = new Dictionary<int, Texture2D>();
        private GameObject studio;
        private Camera lens;
        private RenderTexture picture;
        private MenuFigure shown;
        private Dressed shownDressed;
        private GameObject shownHolder;
        private int shownLook = int.MinValue;
        private int layer = -1;
        private float spin;
        private double clock;
        private LookCache cache;
        private int keptCount;
        private readonly HashSet<int> facesKept = new HashSet<int>();
        private Shader fallback;
        private readonly UiText missingText = new UiText();
        private int missingShown = -1;
        private int missingKind = -1;
        private bool missingSpanish;

        /// <summary>The look picked on the page, an index of <see cref="Characters.All"/> or <see cref="Capsule"/>.</summary>
        public int Selected { get; private set; }

        public bool IsOpen
        {
            get { return studio != null; }
        }

        /// <summary>What the person on the picture wears over their look.</summary>
        public Outfit Outfit { get; set; }

        /// <summary>The drawn shirt the person on the picture wears; null for their own.</summary>
        public ShirtCanvas Shirt { get; set; }

        /// <summary>Only the chest up on the picture, larger (for drawing a shirt).</summary>
        public bool Close { get; set; }

        /// <summary>Why the person on the picture cannot wear the drawn shirt, or null.</summary>
        public string ShirtProblem { get; private set; }

        /// <summary>The map of the shirt of the person on the picture, once one was put on; null before.</summary>
        public ShirtMap ShirtMap
        {
            get { return shownDressed == null ? null : shownDressed.Map; }
        }

        /// <summary>The pixels of the shirt the person on the picture wears now; null before one was put on.</summary>
        public Color32[] ShirtComposed
        {
            get { return shownDressed == null ? null : shownDressed.Composed; }
        }

        /// <summary>The pixels of that person's own shirt texture, once a shirt was put on; null before.</summary>
        public Color32[] ShirtOriginal
        {
            get { return shownDressed == null ? null : shownDressed.Original; }
        }

        /// <summary>Opens on <paramref name="current"/>: the studio is set up and each face drawn once.</summary>
        public void Begin(int current)
        {
            End();
            cache = LookStore.Current;
            keptCount = cache == null ? 0 : cache.Looks.Count;
            Selected = current;
            order.Clear();
            for (int i = 0; i < Characters.All.Length; i++)
            {
                order.Add(Characters.All[i].Index);
            }

            order.Add(Capsule);
            layer = StudioLayer();
            studio = new GameObject("SummerSync wardrobe");
            studio.transform.position = Studio;
            lens = new GameObject("Lens").AddComponent<Camera>();
            lens.transform.parent = studio.transform;
            lens.enabled = false;
            lens.cullingMask = 1 << layer;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = UiColors.MaroonDark;
            lens.nearClipPlane = 0.1f;
            lens.farClipPlane = 20f;
            lens.renderingPath = RenderingPath.Forward;
            AddLight(new Vector3(30f, 200f, 0f), 0.9f);
            AddLight(new Vector3(10f, 20f, 0f), 0.35f);
            fallback = MenuFigure.Fallback(null);
            picture = new RenderTexture(PictureSize, PictureSize, 16);
            for (int i = 0; i < order.Count; i++)
            {
                DrawFace(order[i]);
            }
        }

        /// <summary>Everything made goes.</summary>
        public void End()
        {
            DropShown();
            shownLook = int.MinValue;
            foreach (RenderTexture face in faces.Values)
            {
                if (face != null)
                {
                    face.Release();
                    Object.Destroy(face);
                }
            }

            faces.Clear();
            facesKept.Clear();
            DropTextures();
            if (picture != null)
            {
                picture.Release();
                Object.Destroy(picture);
                picture = null;
            }

            if (studio != null)
            {
                Object.Destroy(studio);
                studio = null;
            }
        }

        private void DropTextures()
        {
            foreach (Texture2D texture in textures.Values)
            {
                if (texture != null)
                {
                    Object.Destroy(texture);
                }
            }

            textures.Clear();
        }

        // Looks kept while the page is open (in the first world with the mod, a few seconds after it loads) show up at once:
        // their faces are drawn and they can be picked. A cache made anew has other textures under the same numbers.
        private void TakeNewLooks()
        {
            LookCache now = LookStore.Current;
            int count = now == null ? 0 : now.Looks.Count;
            if (now == cache && count == keptCount)
            {
                return;
            }

            bool anew = now != cache;
            if (anew)
            {
                DropShown();
                DropTextures();
                facesKept.Clear();
            }

            cache = now;
            keptCount = count;
            if (shown == null)
            {
                shownLook = int.MinValue;
            }

            for (int i = 0; i < order.Count; i++)
            {
                int look = order[i];
                if (look == Capsule || (!anew && (facesKept.Contains(look) || !Has(look))))
                {
                    continue;
                }

                RenderTexture before;
                if (faces.TryGetValue(look, out before) && before != null)
                {
                    before.Release();
                    Object.Destroy(before);
                }

                DrawFace(look);
            }
        }

        /// <summary>Whether this machine has kept that look (the capsule always is).</summary>
        public bool Has(int look)
        {
            return look == Capsule || (cache != null && cache.Find(look) != null);
        }

        /// <summary>Moves the choice by <paramref name="by"/> places in the grid, over the looks that can be picked.</summary>
        public void Step(int by)
        {
            int at = Mathf.Max(0, order.IndexOf(Selected));
            for (int tries = 0; tries < order.Count; tries++)
            {
                at = (((at + by) % order.Count) + order.Count) % order.Count;
                if (Has(order[at]))
                {
                    Selected = order[at];
                    return;
                }

                by = by > 0 ? 1 : -1;
            }
        }

        /// <summary>Once per frame: the person on the picture turns and stands, and the picture is drawn.</summary>
        public void Update(float deltaTime)
        {
            if (studio == null)
            {
                return;
            }

            clock += deltaTime;
            TakeNewLooks();
            if (shownLook != Selected)
            {
                DropShown();
                shownLook = Selected;
                shown = Make(Selected, Vector3.zero, out shownHolder);
                shownDressed = shown == null ? null : Dressed.On(shown.Root, Selected);
            }

            ShirtProblem = shownDressed == null ? null : shownDressed.Apply(Outfit, Shirt);

            spin = (spin + (SpinPerSecond * deltaTime)) % 360f;
            if (shown != null)
            {
                // A person looks along their +Z, at the lens.
                shown.Root.localRotation = Quaternion.Euler(0f, spin, 0f);
                shown.Update(clock);
            }

            // The whole person, from the soles to above the head; or the chest and the arms.
            if (Close)
            {
                Aim(new Vector3(0f, 1.32f, 2.0f), new Vector3(0f, 1.22f, 0f), 36f, picture);
            }
            else
            {
                Aim(new Vector3(0f, 1.0f, 3.2f), new Vector3(0f, 0.92f, 0f), 36f, picture);
            }
        }

        /// <summary>Only the turning picture, in <paramref name="frame"/>. From OnGUI, with the UI kit begun.</summary>
        public void DrawPicture(Rect frame)
        {
            Ui.Ui.Fill(frame, UiColors.MaroonDark);
            if (picture != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(frame, picture, ScaleMode.ScaleToFit, false);
            }

            Ui.Ui.Frame(frame, UiColors.White, Ui.Ui.Line);
        }

        private void DropShown()
        {
            if (shownDressed != null)
            {
                shownDressed.Remove();
                shownDressed = null;
            }

            Drop(ref shown, ref shownHolder);
            ShirtProblem = null;
        }

        /// <summary>Draws the page in <paramref name="area"/>. Only from OnGUI, with the UI kit begun.</summary>
        public void Draw(Rect area)
        {
            float gap = Ui.Ui.U(20f);
            float line = Ui.Ui.RowOf(UiRole.Heading);
            float side = Mathf.Round(Mathf.Min(area.height - line - Ui.Ui.U(60f), area.width * 0.4f));
            var frame = new Rect(area.x, area.y, side, side);
            Ui.Ui.Fill(frame, UiColors.MaroonDark);
            if (picture != null && Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(frame, picture, ScaleMode.ScaleToFit, false);
            }

            Ui.Ui.Frame(frame, UiColors.White, Ui.Ui.Line);
            float y = frame.yMax + Ui.Ui.U(6f);
            Ui.Ui.Label(new Rect(frame.x, y, side, line), Ui.Ui.Of(NameOf(Selected)), UiFace.Caps, UiRole.Heading, UiColors.Yellow, TextAnchor.MiddleCenter, true);
            y += line;
            int people = 0;
            int missing = 0;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] != Capsule)
                {
                    people++;
                    missing += Has(order[i]) ? 0 : 1;
                }
            }

            // Why some cannot be picked: the people of this world are being kept now, nobody is kept on this machine yet, or
            // some are missing.
            int kind = missing == 0 ? 0 : (LookStore.Taking ? 1 : (missing == people ? 2 : 3));
            if (kind != 0)
            {
                if (kind != missingKind || missing != missingShown || missingSpanish != Texts.Spanish)
                {
                    missingKind = kind;
                    missingShown = missing;
                    missingSpanish = Texts.Spanish;
                    missingText.Set(MissingWords(kind, missing));
                }

                if (shown == null)
                {
                    // Nobody on the picture: the words go there, large enough to be read.
                    float pad = Ui.Ui.U(16f);
                    var inside = new Rect(frame.x + pad, frame.y + pad, frame.width - (2f * pad), frame.height - (2f * pad));
                    Ui.Ui.Paragraph(inside, missingText, UiFace.Body, Ui.Ui.Px(UiRole.Body), UiColors.White, TextAnchor.MiddleCenter);
                }
                else
                {
                    Ui.Ui.Paragraph(new Rect(frame.x, y, side, area.yMax - y), missingText, UiFace.Body, Ui.Ui.Px(UiRole.Small), UiColors.Muted, TextAnchor.UpperCenter);
                }
            }

            // The grid: as many rows as it takes, each tile as wide as fits.
            var grid = new Rect(frame.xMax + gap, area.y, area.xMax - frame.xMax - gap, area.height);
            int rows = (order.Count + Columns - 1) / Columns;
            float space = Ui.Ui.U(8f);
            float inset = Ui.Ui.U(4f);
            float label = Ui.Ui.RowOf(UiRole.Small);
            float tileWidth = Mathf.Floor((grid.width - ((Columns - 1) * space)) / Columns);
            float tileHeight = Mathf.Floor(Mathf.Min(tileWidth * 1.3f, (grid.height - ((rows - 1) * space)) / rows));
            for (int i = 0; i < order.Count; i++)
            {
                int column = i % Columns;
                int row = i / Columns;
                var tile = new Rect(grid.x + (column * (tileWidth + space)), grid.y + (row * (tileHeight + space)), tileWidth, tileHeight);
                int candidate = order[i];
                bool has = Has(candidate);
                bool chosen = candidate == Selected;
                bool hot = has && tile.Contains(Event.current.mousePosition);
                Ui.Ui.Fill(tile, chosen ? UiColors.RowChosen : (hot ? UiColors.MaroonLight : UiColors.MaroonDeep));
                var inner = new Rect(tile.x + inset, tile.y + inset, tile.width - (2f * inset), tile.height - (2f * inset) - label);
                RenderTexture face;
                if (Event.current.type == EventType.Repaint && faces.TryGetValue(candidate, out face) && face != null)
                {
                    Color before = GUI.color;
                    if (!has)
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0.3f);
                    }

                    GUI.DrawTexture(inner, face, ScaleMode.ScaleAndCrop, false);
                    GUI.color = before;
                }

                Ui.Ui.Frame(tile, chosen ? UiColors.Yellow : (hot ? UiColors.White : UiColors.Alpha(UiColors.White, 0.4f)), chosen ? Ui.Ui.Line * 2f : Ui.Ui.Line);
                Ui.Ui.Label(
                    new Rect(tile.x + inset, inner.yMax, tile.width - (2f * inset), label),
                    Ui.Ui.Of(NameOf(candidate)),
                    UiFace.Body,
                    UiRole.Small,
                    has ? (chosen ? UiColors.Yellow : UiColors.White) : UiColors.Disabled,
                    TextAnchor.MiddleCenter);
                if (has && GUI.Button(tile, GUIContent.none, UiSkin.Bare))
                {
                    Selected = candidate;
                }
            }
        }

        private static string MissingWords(int kind, int missing)
        {
            if (kind == 1)
            {
                return Texts.Pick(
                    "The people of this world are being kept for this window: they show up here in a few seconds.",
                    "Se están guardando las personas de este mundo para esta ventana: aparecen acá en unos segundos.");
            }

            if (kind == 2)
            {
                return Texts.Pick(
                    "No one is kept on this PC yet, so only the capsule can be picked. The people are kept on their own a few seconds after you enter a world with the mod, your own or a friend's; then you can pick one here.",
                    "Esta PC todavía no guardó a nadie, así que solo se puede elegir la cápsula. Las personas se guardan solas unos segundos después de entrar a un mundo con el mod, el tuyo o el de un amigo; después se elige una acá.");
            }

            return missing + Texts.Pick(
                " not kept yet: they are kept on their own when you enter a world where that person is.",
                " sin guardar todavía: se guardan solos al entrar a un mundo donde está esa persona.");
        }

        private static string NameOf(int look)
        {
            Characters.Look named = Characters.At(look);
            return named == null ? Texts.Pick("Capsule", "Cápsula") : named.Shown;
        }

        private void DrawFace(int look)
        {
            var face = new RenderTexture(FaceWidth, FaceHeight, 16);
            faces[look] = face;
            GameObject holder;
            MenuFigure figure = Make(look, new Vector3(50f, 0f, 0f), out holder);
            if (figure == null)
            {
                // The capsule, or a look not kept: an empty face.
                Aim(new Vector3(50f, 1.6f, 1.35f), new Vector3(50f, 1.56f, 0f), 30f, face);
                return;
            }

            figure.Update(0.0);
            facesKept.Add(look);

            // Head and shoulders, from the front. Then out of sight at once: a destroyed object goes only at the end of
            // the frame, and the next face is drawn in this one.
            Aim(new Vector3(50f, 1.6f, 1.35f), new Vector3(50f, 1.56f, 0f), 30f, face);
            holder.SetActive(false);
            Drop(ref figure, ref holder);
        }

        // A person in the studio, on the object that holds them there; null (and no holder) for one not kept.
        private MenuFigure Make(int look, Vector3 offset, out GameObject holder)
        {
            holder = null;
            CachedLook kept = cache == null || look == Capsule ? null : cache.Find(look);
            if (kept == null)
            {
                return null;
            }

            holder = new GameObject("Look " + look);
            holder.transform.parent = studio.transform;
            holder.transform.localPosition = offset;
            holder.transform.localRotation = Quaternion.identity;
            MenuFigure figure = MenuFigure.Make(cache, kept, holder.transform, fallback, textures, clock);
            SetLayer(holder.transform, layer);
            return figure;
        }

        private static void Drop(ref MenuFigure figure, ref GameObject holder)
        {
            if (figure != null)
            {
                figure.Destroy();
                figure = null;
            }

            if (holder != null)
            {
                Object.Destroy(holder);
                holder = null;
            }
        }

        // The studio's camera, at a place and looking at another (both from the studio), drawn once into a texture.
        private void Aim(Vector3 from, Vector3 at, float fieldOfView, RenderTexture into)
        {
            lens.transform.position = Studio + from;
            lens.transform.LookAt(Studio + at);
            lens.fieldOfView = fieldOfView;
            lens.targetTexture = into;
            lens.Render();
            lens.targetTexture = null;
        }

        private void AddLight(Vector3 angles, float intensity)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.parent = studio.transform;
            light.transform.rotation = Quaternion.Euler(angles);
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.cullingMask = 1 << layer;
        }

        private static void SetLayer(Transform at, int layer)
        {
            at.gameObject.layer = layer;
            for (int i = 0; i < at.childCount; i++)
            {
                SetLayer(at.GetChild(i), layer);
            }
        }

        // A layer no one in the game has named, other than the menu lobby's (31).
        private static int StudioLayer()
        {
            for (int i = 30; i >= 8; i--)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                {
                    return i;
                }
            }

            return 30;
        }
    }
}
