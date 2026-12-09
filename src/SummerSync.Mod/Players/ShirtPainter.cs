using System;
using System.Collections.Generic;
using System.IO;
using SummerSync.Core.Logging;
using SummerSync.Core.Outfits;
using SummerSync.Core.Ui;
using SummerSync.Unity.Ui;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// The window where the player draws their shirt (<see cref="ShirtCanvas"/>): the front or the back as a square, a brush
    /// of several sizes, an eraser, a bucket and a dropper, a palette with a colour of their own, undo and redo, clearing,
    /// and pictures (PNG) imported from the "Shirts" folder. Beside it the person turns wearing the drawing as it is
    /// (<see cref="Wardrobe"/>, close up). Behind the drawing the square shows the person's own shirt where it is, and
    /// darkens what falls outside of it. Saving keeps the drawing in the mod's folder and wears it.
    /// </summary>
    internal sealed class ShirtPainter
    {
        private const long MostImportBytes = 8L * 1024 * 1024;
        private const int MostImportSide = 4096;
        private const int MostImportFiles = 60;

        private static readonly int[] Sizes = { 1, 2, 3, 5, 8, 12, 16, 24, 32 };

        private static readonly Color32[] Palette =
        {
            new Color32(0, 0, 0, 255), new Color32(64, 64, 64, 255), new Color32(128, 128, 128, 255), new Color32(192, 192, 192, 255),
            new Color32(255, 255, 255, 255), new Color32(120, 20, 20, 255), new Color32(220, 30, 30, 255), new Color32(255, 130, 20, 255),
            new Color32(255, 220, 0, 255), new Color32(255, 240, 150, 255), new Color32(20, 90, 30, 255), new Color32(40, 170, 50, 255),
            new Color32(160, 230, 60, 255), new Color32(0, 140, 140, 255), new Color32(60, 220, 230, 255), new Color32(120, 170, 255, 255),
            new Color32(30, 70, 210, 255), new Color32(15, 25, 90, 255), new Color32(110, 40, 160, 255), new Color32(230, 50, 200, 255),
            new Color32(255, 170, 200, 255), new Color32(100, 60, 30, 255), new Color32(190, 140, 90, 255), new Color32(240, 220, 190, 255),
        };

        private static readonly int CanvasHash = "SummerSync.ShirtPainter.Canvas".GetHashCode();

        private readonly Logger log;
        private readonly OutfitSync outfits;
        private readonly Wardrobe wardrobe;
        private readonly UiText titleText = new UiText();
        private readonly UiText unsavedText = new UiText();
        private readonly UiText[] sideTexts = { new UiText(), new UiText() };
        private readonly UiText[] toolTexts = { new UiText(), new UiText(), new UiText(), new UiText() };
        private readonly List<string> pictures = new List<string>();
        private ShirtCanvas canvas;
        private Texture2D drawn;
        private Texture2D under;
        private Texture2D outside;
        private Texture2D checker;
        private Color32[] drawnPixels;
        private int drawnSerial = int.MinValue;
        private int drawnSide = -1;
        private ShirtMap underMap;
        private int underSide = -1;
        private int side;
        private int tool;
        private int size = 3;
        private Color32 color = new Color32(220, 30, 30, 255);
        private int savedSerial;
        private bool closing;
        private int firstPicture;
        private float lastX;
        private float lastY;
        private string status;

        public ShirtPainter(Logger log, OutfitSync outfits, Wardrobe wardrobe)
        {
            this.log = log;
            this.outfits = outfits;
            this.wardrobe = wardrobe;
        }

        public bool IsOpen
        {
            get { return canvas != null; }
        }

        /// <summary>The drawing on the window, or null while it is closed.</summary>
        public ShirtCanvas Canvas
        {
            get { return canvas; }
        }

        private enum Tool
        {
            Brush,
            Eraser,
            Bucket,
            Dropper,
        }

        /// <summary>Opens on the kept drawing (or an empty one).</summary>
        public void Open()
        {
            if (canvas != null)
            {
                return;
            }

            canvas = outfits.MyShirt != null ? outfits.MyShirt.Clone() : new ShirtCanvas();
            savedSerial = canvas.Serial;
            closing = false;
            status = null;
            side = ShirtCanvas.Front;
            wardrobe.Close = true;
            wardrobe.Shirt = canvas;
            outfits.PreviewingShirt = canvas;
            outfits.PreviewingWear = true;
            FindPictures();
            log.Info(LogCategory.Player, "The shirt window is open (" + (outfits.MyShirt != null ? "the kept drawing" : "a new drawing") + ", " + pictures.Count + " picture(s) to import).");
        }

        /// <summary>Closes the window; what was not saved is gone.</summary>
        public void Close()
        {
            if (canvas == null)
            {
                return;
            }

            canvas = null;
            wardrobe.Close = false;
            outfits.PreviewingShirt = null;
            outfits.PreviewingWear = null;
            Destroy(ref drawn);
            Destroy(ref under);
            Destroy(ref outside);
            Destroy(ref checker);
            drawnSerial = int.MinValue;
            underMap = null;
        }

        /// <summary>Keeps the drawing in the mod's folder and wears it; the others get it.</summary>
        public void Save()
        {
            if (canvas == null)
            {
                return;
            }

            outfits.SetShirt(canvas, true);
            savedSerial = canvas.Serial;
            closing = false;
            status = canvas.IsEmpty
                ? Texts.Pick("Saved: the drawing is empty, so you wear your person's own shirt.", "Guardado: el dibujo está vacío, así que llevás la remera de tu persona.")
                : Texts.Pick("Saved and worn. The other players get it.", "Guardado y puesto. Les llega a los demás jugadores.");
        }

        /// <summary>Once per frame while open: the keys.</summary>
        public void LateUpdate()
        {
            if (canvas == null)
            {
                return;
            }

            bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (control && Input.GetKeyDown(KeyCode.Z))
            {
                if (shift)
                {
                    canvas.Redo();
                }
                else
                {
                    canvas.Undo();
                }
            }
            else if (control && Input.GetKeyDown(KeyCode.Y))
            {
                canvas.Redo();
            }
        }

        /// <summary>Esc: closes, or asks once first when there is something not saved. True when it closed.</summary>
        public bool Escape()
        {
            if (canvas != null && canvas.Serial != savedSerial && !closing)
            {
                closing = true;
                status = Texts.Pick("Not saved. Esc or Close again to throw the changes away.", "Sin guardar. Esc o Cerrar otra vez para tirar los cambios.");
                return false;
            }

            Close();
            return true;
        }

        /// <summary>Draws the window over the whole of <paramref name="window"/>. Only from OnGUI, with the UI kit begun.</summary>
        public void OnGUI(Rect window)
        {
            if (canvas == null)
            {
                return;
            }

            titleText.Set(Texts.Pick("Draw your shirt", "Dibujá tu remera"));
            unsavedText.Set(canvas.Serial != savedSerial ? Texts.Pick("Not saved", "Sin guardar") : string.Empty);
            Rect body = Ui.Ui.Window(window, titleText, unsavedText);
            float control = Ui.Ui.RowOf(UiRole.Button);
            float small = Ui.Ui.RowOf(UiRole.Small);
            float gap = Ui.Ui.U(8f);
            float wide = Ui.Ui.U(20f);
            float footY = body.yMax - control;
            float top = body.y;
            float room = footY - gap - top;

            // Left: the person wearing it. Middle: the square. Right: the tools.
            float tools = Mathf.Round(Mathf.Min(Ui.Ui.U(330f), body.width * 0.27f));
            float pictureSide = Mathf.Floor(Mathf.Min(body.width * 0.27f, room - small - gap));
            float square = Mathf.Floor(Mathf.Min(room - control - gap, body.width - tools - pictureSide - (2f * wide)));
            var picture = new Rect(body.x, top, pictureSide, pictureSide);
            wardrobe.DrawPicture(picture);
            string problem = wardrobe.ShirtProblem;
            if (problem != null)
            {
                Ui.Ui.Paragraph(
                    new Rect(picture.x, picture.yMax + gap, picture.width, footY - picture.yMax - (2f * gap)),
                    Ui.Ui.Of(Texts.Pick("This person's clothes cannot take a drawing; the others see it on any other person.", "La ropa de esta persona no admite un dibujo; los demás lo ven en cualquier otra persona.")),
                    UiFace.Body,
                    Ui.Ui.Px(UiRole.Small),
                    UiColors.Warning,
                    TextAnchor.UpperCenter);
            }

            float middle = picture.xMax + wide;
            sideTexts[0].Set(Texts.Pick("Front", "Adelante"));
            sideTexts[1].Set(Texts.Pick("Back", "Atrás"));
            int chosenSide = Ui.Ui.Tabs(new Rect(middle, top, square, control), sideTexts, side);
            if (chosenSide != side)
            {
                side = chosenSide;
            }

            var paper = new Rect(middle, top + control + gap, square, square);
            DrawCanvas(paper);
            Paint(paper);

            DrawTools(new Rect(paper.xMax + wide, top, body.xMax - paper.xMax - wide, room));

            float buttonWidth = Ui.Ui.U(200f);
            var close = new Rect(body.xMax - buttonWidth, footY, buttonWidth, control);
            var save = new Rect(close.x - gap - buttonWidth, footY, buttonWidth, control);
            if (Ui.Ui.Button(save, Texts.Pick("Save and wear", "Guardar y poner"), true, UiButton.Main))
            {
                Save();
            }

            if (Ui.Ui.Button(close, Texts.Pick("Close", "Cerrar")))
            {
                Escape();
                return;
            }

            string said = status ?? Texts.Pick(
                "Clear shows your person's own shirt.   [Ctrl+Z] undo   [Ctrl+Y] redo   [Esc] back",
                "Lo transparente muestra la remera de tu persona.   [Ctrl+Z] deshacer   [Ctrl+Y] rehacer   [Esc] volver");
            Ui.Ui.Cell(new Rect(body.x, footY, save.x - gap - body.x, control), Ui.Ui.Of(said), UiColors.Muted);
        }

        private void DrawCanvas(Rect paper)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (checker == null)
            {
                checker = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "Shirt checker" };
                checker.SetPixels32(new[] { new Color32(70, 70, 70, 255), new Color32(95, 95, 95, 255), new Color32(95, 95, 95, 255), new Color32(70, 70, 70, 255) });
                checker.Apply();
            }

            GUI.DrawTextureWithTexCoords(paper, checker, new Rect(0f, 0f, 16f, 16f));
            Refresh();
            if (under != null)
            {
                GUI.DrawTexture(paper, under, ScaleMode.StretchToFill, true);
            }

            GUI.DrawTexture(paper, drawn, ScaleMode.StretchToFill, true);
            if (outside != null)
            {
                GUI.DrawTexture(paper, outside, ScaleMode.StretchToFill, true);
            }

            Ui.Ui.Frame(paper, UiColors.White, Ui.Ui.Line);
        }

        // The textures of the square, made again only when the drawing, the side or the person's shirt changed.
        private void Refresh()
        {
            int n = canvas.Size;
            if (drawn == null)
            {
                drawn = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Shirt drawing" };
                drawnPixels = new Color32[n * n];
                drawnSerial = int.MinValue;
            }

            if (drawnSerial != canvas.Serial || drawnSide != side)
            {
                drawnSerial = canvas.Serial;
                drawnSide = side;
                byte[] pixels = canvas.Pixels(side);
                for (int row = 0; row < n; row++)
                {
                    // The texture's first row is its bottom; the drawing's, its top.
                    int to = (n - 1 - row) * n;
                    int from = row * n * 4;
                    for (int column = 0; column < n; column++, from += 4)
                    {
                        drawnPixels[to + column] = new Color32(pixels[from], pixels[from + 1], pixels[from + 2], pixels[from + 3]);
                    }
                }

                drawn.SetPixels32(drawnPixels);
                drawn.Apply(false);
            }

            ShirtMap map = wardrobe.ShirtMap;
            Color32[] original = wardrobe.ShirtOriginal;
            if (map == underMap && side == underSide && (under != null || map == null))
            {
                return;
            }

            underMap = map;
            underSide = side;
            Destroy(ref under);
            Destroy(ref outside);
            if (map == null || !map.Usable || map.CanvasSize != n || original == null)
            {
                return;
            }

            // The person's own shirt where each pixel of the drawing goes on it, under the drawing; over it, what falls
            // outside the shirt is darkened.
            var pixelsUnder = new Color32[n * n];
            var pixelsOutside = new Color32[n * n];
            int area = n * n;
            for (int i = 0; i < pixelsOutside.Length; i++)
            {
                bool covered = map.Covered[(side * area) + i];
                pixelsOutside[((n - 1 - (i / n)) * n) + (i % n)] = covered ? new Color32(0, 0, 0, 0) : new Color32(20, 6, 3, 170);
            }

            outside = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Outside the shirt" };
            outside.SetPixels32(pixelsOutside);
            outside.Apply(false);

            int[] texels = map.Texels;
            int[] at = map.Canvas;
            for (int i = 0; i < texels.Length; i++)
            {
                int c = at[i] - (side * area);
                if (c < 0 || c >= area || texels[i] >= original.Length)
                {
                    continue;
                }

                Color32 shirt = original[texels[i]];
                shirt.a = 255;
                pixelsUnder[((n - 1 - (c / n)) * n) + (c % n)] = shirt;
            }

            // The texture has fewer pixels than the drawing in places: a pixel of the shirt that none landed on takes a
            // neighbour's.
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < pixelsUnder.Length; i++)
                {
                    int row = i / n;
                    int column = i % n;
                    if (pixelsUnder[i].a != 0 || !map.Covered[(side * area) + ((n - 1 - row) * n) + column])
                    {
                        continue;
                    }

                    if (column > 0 && pixelsUnder[i - 1].a == 255)
                    {
                        pixelsUnder[i] = pixelsUnder[i - 1];
                    }
                    else if (column < n - 1 && pixelsUnder[i + 1].a == 255)
                    {
                        pixelsUnder[i] = pixelsUnder[i + 1];
                    }
                    else if (row > 0 && pixelsUnder[i - n].a == 255)
                    {
                        pixelsUnder[i] = pixelsUnder[i - n];
                    }
                    else if (row < n - 1 && pixelsUnder[i + n].a == 255)
                    {
                        pixelsUnder[i] = pixelsUnder[i + n];
                    }
                }
            }

            under = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Shirt under the drawing" };
            under.SetPixels32(pixelsUnder);
            under.Apply(false);
        }

        // The mouse on the square: the tool at work.
        private void Paint(Rect paper)
        {
            Event current = Event.current;
            int id = GUIUtility.GetControlID(CanvasHash, FocusType.Passive, paper);
            float x = (current.mousePosition.x - paper.x) / paper.width * canvas.Size;
            float y = (current.mousePosition.y - paper.y) / paper.height * canvas.Size;
            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (current.button != 0 || !paper.Contains(current.mousePosition))
                    {
                        return;
                    }

                    closing = false;
                    status = null;
                    if ((Tool)tool == Tool.Bucket)
                    {
                        canvas.Fill(side, (int)x, (int)y, Current());
                    }
                    else if ((Tool)tool == Tool.Dropper)
                    {
                        Pick((int)x, (int)y);
                    }
                    else
                    {
                        GUIUtility.hotControl = id;
                        canvas.BeginStroke(side);
                        canvas.Dab(side, x, y, Radius(), Brush());
                        lastX = x;
                        lastY = y;
                    }

                    current.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id)
                    {
                        return;
                    }

                    canvas.Stroke(side, lastX, lastY, x, y, Radius(), Brush());
                    lastX = x;
                    lastY = y;
                    current.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        current.Use();
                    }

                    break;
            }
        }

        private void DrawTools(Rect area)
        {
            float control = Ui.Ui.RowOf(UiRole.Button);
            float small = Ui.Ui.RowOf(UiRole.Small);
            float gap = Ui.Ui.U(8f);
            float y = area.y;

            toolTexts[0].Set(Texts.Pick("Brush", "Pincel"));
            toolTexts[1].Set(Texts.Pick("Eraser", "Goma"));
            toolTexts[2].Set(Texts.Pick("Bucket", "Balde"));
            toolTexts[3].Set(Texts.Pick("Dropper", "Gotero"));
            float half = Mathf.Floor((area.width - gap) * 0.5f);
            for (int i = 0; i < toolTexts.Length; i++)
            {
                var place = new Rect(area.x + ((i % 2) * (half + gap)), y + ((i / 2) * (control + gap)), half, control);
                if (Ui.Ui.Button(place, toolTexts[i], true, i == tool ? UiButton.Main : UiButton.Plate))
                {
                    tool = i;
                }
            }

            y += (2f * control) + (2f * gap);
            Ui.Ui.Label(new Rect(area.x, y, half, control), Ui.Ui.Of(Texts.Pick("Size", "Tamaño")), UiFace.Body, UiRole.Body, UiColors.White);
            size = Ui.Ui.StepperBy(new Rect(area.x + half + gap, y, half, control), size, 0, Sizes.Length - 1, 1, Ui.Ui.Of(Sizes[size] + " px"));
            y += control + gap;

            // The palette, then the colour in use with its three parts.
            int columns = 6;
            float swatch = Mathf.Floor((area.width - ((columns - 1) * Ui.Ui.U(4f))) / columns);
            float swatchHeight = Mathf.Min(swatch, Ui.Ui.U(30f));
            for (int i = 0; i < Palette.Length; i++)
            {
                var place = new Rect(area.x + ((i % columns) * (swatch + Ui.Ui.U(4f))), y + ((i / columns) * (swatchHeight + Ui.Ui.U(4f))), swatch, swatchHeight);
                Ui.Ui.Fill(place, Palette[i]);
                bool same = Palette[i].r == color.r && Palette[i].g == color.g && Palette[i].b == color.b;
                Ui.Ui.Frame(place, same ? UiColors.Yellow : UiColors.Alpha(UiColors.White, 0.45f), same ? Ui.Ui.Line * 2f : Ui.Ui.Line);
                if (GUI.Button(place, GUIContent.none, UiSkin.Bare))
                {
                    color = Palette[i];
                    if ((Tool)tool == Tool.Eraser || (Tool)tool == Tool.Dropper)
                    {
                        tool = (int)Tool.Brush;
                    }
                }
            }

            y += ((Palette.Length + columns - 1) / columns * (swatchHeight + Ui.Ui.U(4f))) + gap;
            var now = new Rect(area.x, y, half, (3f * control) + (2f * gap));
            Ui.Ui.Fill(now, color);
            Ui.Ui.Frame(now, UiColors.White, Ui.Ui.Line);
            float right = area.x + half + gap;
            color.r = (byte)Ui.Ui.StepperBy(new Rect(right, y, half, control), color.r, 0, 255, 15, Ui.Ui.Of("R " + color.r));
            color.g = (byte)Ui.Ui.StepperBy(new Rect(right, y + control + gap, half, control), color.g, 0, 255, 15, Ui.Ui.Of("G " + color.g));
            color.b = (byte)Ui.Ui.StepperBy(new Rect(right, y + (2f * (control + gap)), half, control), color.b, 0, 255, 15, Ui.Ui.Of("B " + color.b));
            y += now.height + gap + gap;

            if (Ui.Ui.Button(new Rect(area.x, y, half, control), Texts.Pick("Undo", "Deshacer"), canvas.CanUndo))
            {
                canvas.Undo();
            }

            if (Ui.Ui.Button(new Rect(right, y, half, control), Texts.Pick("Redo", "Rehacer"), canvas.CanRedo))
            {
                canvas.Redo();
            }

            y += control + gap;
            if (Ui.Ui.Button(new Rect(area.x, y, half, control), side == ShirtCanvas.Front ? Texts.Pick("Clear front", "Borrar adelante") : Texts.Pick("Clear back", "Borrar atrás")))
            {
                canvas.Clear(side);
            }

            if (Ui.Ui.Button(new Rect(right, y, half, control), Texts.Pick("Clear all", "Borrar todo")))
            {
                canvas.ClearAll();
            }

            y += control + gap + gap;
            DrawImport(new Rect(area.x, y, area.width, area.yMax - y), small);
        }

        // The pictures in the folder, each a row: a click puts it on the side shown.
        private void DrawImport(Rect area, float small)
        {
            float control = Ui.Ui.RowOf(UiRole.Button);
            float gap = Ui.Ui.U(8f);
            if (area.height < control + small)
            {
                return;
            }

            float refresh = Ui.Ui.U(110f);
            Ui.Ui.Label(new Rect(area.x, area.y, area.width - refresh - gap, control), Ui.Ui.Of(Texts.Pick("Import a picture", "Importar una imagen")), UiFace.Caps, UiRole.Heading, UiColors.Yellow);
            if (Ui.Ui.Button(new Rect(area.xMax - refresh, area.y, refresh, control), Texts.Pick("Look again", "Buscar")))
            {
                FindPictures();
            }

            float y = area.y + control + Ui.Ui.U(4f);
            string folder = outfits.ImportFolder ?? string.Empty;
            if (pictures.Count == 0)
            {
                Ui.Ui.Paragraph(
                    new Rect(area.x, y, area.width, area.yMax - y),
                    Ui.Ui.Of(Texts.Pick("Put PNG pictures in ", "Poné imágenes PNG en ") + folder),
                    UiFace.Body,
                    Ui.Ui.Px(UiRole.Small),
                    UiColors.Muted);
                return;
            }

            float row = Ui.Ui.RowOf(UiRole.Body);
            var list = new Rect(area.x, y, area.width, area.yMax - y);
            int shown = Ui.Ui.List(list, pictures.Count, row, ref firstPicture);
            float rowWidth = Ui.Ui.ListWidth(list, pictures.Count, row);
            for (int i = 0; i < shown; i++)
            {
                int index = firstPicture + i;
                var place = new Rect(list.x, list.y + (i * row), rowWidth, row);
                if (Ui.Ui.RowButton(place, index, false))
                {
                    Import(pictures[index], side);
                }

                Ui.Ui.Label(new Rect(place.x + Ui.Ui.U(8f), place.y, place.width - Ui.Ui.U(12f), row), Ui.Ui.Of(Path.GetFileName(pictures[index])), UiFace.Body, UiRole.Small, UiColors.White);
            }
        }

        /// <summary>Puts a PNG on a side of the drawing. Returns what happened, in words.</summary>
        public string Import(string path, int onSide)
        {
            if (canvas == null)
            {
                return "The shirt window is not open.";
            }

            string result = ImportInto(canvas, path, onSide, log);
            status = result;
            return result;
        }

        /// <summary>A PNG of this machine put on a side of a drawing, after checking its size. Returns what happened, in words.</summary>
        public static string ImportInto(ShirtCanvas into, string path, int onSide, Logger log)
        {
            Texture2D picture = null;
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists)
                {
                    return Texts.Pick("There is no picture '", "No hay ninguna imagen '") + path + "'.";
                }

                if (file.Length > MostImportBytes)
                {
                    return Texts.Pick("'" + file.Name + "' is larger than 8 MB.", "'" + file.Name + "' pesa más de 8 MB.");
                }

                picture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!picture.LoadImage(File.ReadAllBytes(path)) || picture.width < 1 || picture.height < 1)
                {
                    return Texts.Pick("'" + file.Name + "' could not be read as a picture.", "'" + file.Name + "' no se pudo leer como imagen.");
                }

                if (picture.width > MostImportSide || picture.height > MostImportSide)
                {
                    return Texts.Pick("'" + file.Name + "' is larger than 4096 pixels.", "'" + file.Name + "' tiene más de 4096 píxeles.");
                }

                int width = picture.width;
                int height = picture.height;
                Color32[] pixels = picture.GetPixels32();
                var rgba = new byte[width * height * 4];
                for (int row = 0; row < height; row++)
                {
                    // Unity's first row is the picture's bottom.
                    int from = (height - 1 - row) * width;
                    int to = row * width * 4;
                    for (int column = 0; column < width; column++, to += 4)
                    {
                        Color32 pixel = pixels[from + column];
                        rgba[to] = pixel.r;
                        rgba[to + 1] = pixel.g;
                        rgba[to + 2] = pixel.b;
                        rgba[to + 3] = pixel.a;
                    }
                }

                into.Import(onSide, rgba, width, height);
                log.Info(LogCategory.Player, "Shirt: imported '" + file.Name + "' (" + width + "x" + height + ") on the " + (onSide == ShirtCanvas.Front ? "front" : "back") + ".");
                return Texts.Pick("'" + file.Name + "' is on the ", "'" + file.Name + "' quedó ") + (onSide == ShirtCanvas.Front ? Texts.Pick("front.", "adelante.") : Texts.Pick("back.", "atrás."));
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Shirt: '" + path + "' could not be imported: " + exception.Message);
                return Texts.Pick("The picture could not be imported: ", "No se pudo importar la imagen: ") + exception.Message;
            }
            finally
            {
                if (picture != null)
                {
                    Object.Destroy(picture);
                }
            }
        }

        private void FindPictures()
        {
            pictures.Clear();
            firstPicture = 0;
            string folder = outfits.ImportFolder;
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(folder);
                string[] found = Directory.GetFiles(folder, "*.png");
                Array.Sort(found, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < found.Length && i < MostImportFiles; i++)
                {
                    pictures.Add(found[i]);
                }
            }
            catch (Exception exception)
            {
                log.Warning(LogCategory.Player, "Shirt: the pictures folder could not be read: " + exception.Message);
            }
        }

        private void Pick(int x, int y)
        {
            uint picked = canvas.Get(side, Mathf.Clamp(x, 0, canvas.Size - 1), Mathf.Clamp(y, 0, canvas.Size - 1));
            if ((picked >> 24) == 0)
            {
                return;
            }

            color = new Color32((byte)picked, (byte)(picked >> 8), (byte)(picked >> 16), 255);
            tool = (int)Tool.Brush;
        }

        private float Radius()
        {
            return Sizes[size] * 0.5f;
        }

        private uint Current()
        {
            return ShirtCanvas.Rgba(color.r, color.g, color.b, 255);
        }

        private uint Brush()
        {
            return (Tool)tool == Tool.Eraser ? 0u : Current();
        }

        private static void Destroy(ref Texture2D texture)
        {
            if (texture != null)
            {
                Object.Destroy(texture);
                texture = null;
            }
        }
    }
}
