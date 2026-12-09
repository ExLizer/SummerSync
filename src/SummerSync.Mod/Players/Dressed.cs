using System;
using System.Collections.Generic;
using SummerSync.Core.Outfits;
using SummerSync.Core.Players;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// What a player wears put on a figure of one of the game's people: a copy of the game's (<see cref="CharacterModel"/>) or
    /// one made from the cache (<see cref="MenuFigure"/>). The pieces of the catalog hang from the head bone, made from
    /// <c>looks.cache</c>; what the person wears in the game in a slot that has something else is switched off; and a drawn shirt
    /// is put into a copy of the shirt's texture, on a copy of its material (the game's are shared with its own people).
    /// <see cref="Remove"/> puts everything back; call it before the figure is destroyed.
    /// </summary>
    internal sealed class Dressed
    {
        private const int CanvasSize = ShirtCanvas.DefaultSize;

        // Made once per person and texture size: building a map reads the whole mesh.
        private static readonly Dictionary<string, ShirtMap> Maps = new Dictionary<string, ShirtMap>();

        // The game's shirt textures as pixels, read back once (they are not readable as they are).
        private static readonly Dictionary<string, Color32[]> Originals = new Dictionary<string, Color32[]>();

        // Textures of the pieces, shared by every figure; one destroyed by a scene change is made again.
        private static readonly Dictionary<int, Texture2D> PieceTextures = new Dictionary<int, Texture2D>();
        private static LookCache piecesFrom;

        private readonly Transform head;
        private readonly SkinnedMeshRenderer body;
        private readonly int look;
        private readonly int layer;
        private readonly MenuFigure[] pieces = new MenuFigure[2];
        private readonly int[] worn = { Outfit.Own, Outfit.Own };
        private readonly List<GameObject> hidden = new List<GameObject>();
        private ShirtMap map;
        private Material shirtMaterial;
        private Material originalMaterial;
        private Texture2D shirtTexture;
        private Color32[] original;
        private Color32[] composed;
        private ShirtCanvas shownShirt;
        private int shownSerial = int.MinValue;

        private Dressed(Transform head, SkinnedMeshRenderer body, int look, int layer)
        {
            this.head = head;
            this.body = body;
            this.look = look;
            this.layer = layer;
        }

        /// <summary>The map of this person's shirt, once a shirt was put on (for the drawing window); null before.</summary>
        public ShirtMap Map
        {
            get { return map; }
        }

        /// <summary>The pixels of the person's own shirt texture (row 0 at the bottom), once a shirt was put on; null before.</summary>
        public Color32[] Original
        {
            get { return original; }
        }

        /// <summary>The pixels of the shirt as worn now (row 0 at the bottom); null before a shirt was put on.</summary>
        public Color32[] Composed
        {
            get { return shirtTexture == null ? null : composed; }
        }

        /// <summary>A figure to dress: <paramref name="root"/> is the person's top object, <paramref name="look"/> who they are.</summary>
        public static Dressed On(Transform root, int look)
        {
            if (root == null)
            {
                return null;
            }

            Transform head = FindHead(root);

            // The largest body that shows: some people carry a second one, switched off, for when they fall as a rag doll.
            SkinnedMeshRenderer body = null;
            int most = 0;
            bool shows = false;
            SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                int count = skinned[i].sharedMesh == null ? 0 : skinned[i].sharedMesh.vertexCount;
                bool on = Shows(skinned[i].transform, root);
                if ((on && !shows) || (on == shows && count > most))
                {
                    most = count;
                    body = skinned[i];
                    shows = on;
                }
            }

            return new Dressed(head, body, look, head == null ? root.gameObject.layer : head.gameObject.layer);
        }

        /// <summary>
        /// Puts on that outfit and shirt (null for the game's shirt). Only what changed is made again; a shirt is drawn again
        /// when its <see cref="ShirtCanvas.Serial"/> changes. Returns why the shirt could not be worn, or null.
        /// </summary>
        public string Apply(Outfit outfit, ShirtCanvas shirt)
        {
            Wear(OutfitSlot.Head, outfit.Head);
            Wear(OutfitSlot.Face, outfit.Face);
            return Shirt(shirt);
        }

        public void Remove()
        {
            for (int slot = 0; slot < pieces.Length; slot++)
            {
                if (pieces[slot] != null)
                {
                    pieces[slot].Destroy();
                    pieces[slot] = null;
                }

                worn[slot] = Outfit.Own;
            }

            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null)
                {
                    hidden[i].SetActive(true);
                }
            }

            hidden.Clear();
            TakeOffShirt();
        }

        private void Wear(OutfitSlot slot, int choice)
        {
            int at = (int)slot;
            if (worn[at] == choice || head == null)
            {
                return;
            }

            worn[at] = choice;
            if (pieces[at] != null)
            {
                pieces[at].Destroy();
                pieces[at] = null;
            }

            // The person's own piece there shows only when nothing else is chosen.
            for (int i = 0; i < OutfitCatalog.Native.Length; i++)
            {
                NativePiece native = OutfitCatalog.Native[i];
                if (native.Look != look || native.Slot != slot)
                {
                    continue;
                }

                Transform own = head.Find(native.Path);
                if (own == null)
                {
                    continue;
                }

                own.gameObject.SetActive(choice == Outfit.Own);
                if (choice != Outfit.Own && !hidden.Contains(own.gameObject))
                {
                    hidden.Add(own.gameObject);
                }
            }

            AccessoryPiece piece = OutfitCatalog.Piece(choice);
            LookCache cache = LookStore.Current;
            CachedLook kept = piece == null || cache == null ? null : cache.FindAccessory(choice - Outfit.FirstPiece);
            if (kept == null)
            {
                return;
            }

            if (piecesFrom != cache)
            {
                // Another cache numbers its textures otherwise.
                PieceTextures.Clear();
                piecesFrom = cache;
            }

            MenuFigure made = MenuFigure.Make(cache, kept, head, MenuFigure.Fallback(null), PieceTextures, 0.0);
            made.Root.gameObject.name = "Worn " + piece.Key;
            SetLayer(made.Root, layer);
            pieces[at] = made;
        }

        private string Shirt(ShirtCanvas shirt)
        {
            if (shirt == null)
            {
                TakeOffShirt();
                return null;
            }

            if (shirt == shownShirt && shirt.Serial == shownSerial && shirtTexture != null)
            {
                return null;
            }

            if (body == null || body.sharedMesh == null)
            {
                return "this figure has no body";
            }

            if (map == null)
            {
                map = MapOf(body, look);
            }

            if (!map.Usable)
            {
                return map.Problem;
            }

            if (shirtTexture == null)
            {
                Material[] materials = body.sharedMaterials;
                if (map.Submesh >= materials.Length || materials[map.Submesh] == null || materials[map.Submesh].mainTexture == null)
                {
                    return "the shirt has no texture";
                }

                Texture texture = materials[map.Submesh].mainTexture;
                if (texture.width != map.TextureWidth || texture.height != map.TextureHeight)
                {
                    return "the shirt's texture is " + texture.width + "x" + texture.height + ", not the map's " + map.TextureWidth + "x" + map.TextureHeight;
                }

                originalMaterial = materials[map.Submesh];

                original = OriginalOf(texture);
                composed = new Color32[original.Length];
                shirtTexture = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, true);
                shirtTexture.name = "Drawn shirt";
                shirtTexture.wrapMode = texture.wrapMode;
                shirtTexture.filterMode = texture.filterMode;
                shirtTexture.anisoLevel = texture.anisoLevel;
                shirtMaterial = new Material(originalMaterial) { name = originalMaterial.name + " (drawn shirt)" };
                shirtMaterial.mainTexture = shirtTexture;
                materials[map.Submesh] = shirtMaterial;
                body.sharedMaterials = materials;
            }

            Compose(shirt);
            shownShirt = shirt;
            shownSerial = shirt.Serial;
            return null;
        }

        private void Compose(ShirtCanvas shirt)
        {
            Array.Copy(original, composed, original.Length);
            if (shirt.Size == map.CanvasSize)
            {
                int area = map.CanvasSize * map.CanvasSize;
                byte[] front = shirt.Pixels(ShirtCanvas.Front);
                byte[] back = shirt.Pixels(ShirtCanvas.Back);
                int[] texels = map.Texels;
                int[] canvas = map.Canvas;
                for (int i = 0; i < texels.Length; i++)
                {
                    int c = canvas[i];
                    byte[] side = c >= area ? back : front;
                    int from = (c >= area ? c - area : c) * 4;
                    int alpha = side[from + 3];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    Color32 under = composed[texels[i]];
                    if (alpha < 255)
                    {
                        int keep = 255 - alpha;
                        under.r = (byte)(((side[from] * alpha) + (under.r * keep) + 127) / 255);
                        under.g = (byte)(((side[from + 1] * alpha) + (under.g * keep) + 127) / 255);
                        under.b = (byte)(((side[from + 2] * alpha) + (under.b * keep) + 127) / 255);
                    }
                    else
                    {
                        under.r = side[from];
                        under.g = side[from + 1];
                        under.b = side[from + 2];
                    }

                    composed[texels[i]] = under;
                }
            }

            shirtTexture.SetPixels32(composed);
            shirtTexture.Apply(true);
        }

        private void TakeOffShirt()
        {
            if (shirtMaterial != null && body != null)
            {
                Material[] materials = body.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == shirtMaterial)
                    {
                        materials[i] = originalMaterial;
                    }
                }

                body.sharedMaterials = materials;
            }

            if (shirtMaterial != null)
            {
                Object.Destroy(shirtMaterial);
            }

            if (shirtTexture != null)
            {
                Object.Destroy(shirtTexture);
            }

            shirtMaterial = null;
            shirtTexture = null;
            shownShirt = null;
            shownSerial = int.MinValue;
        }

        /// <summary>The map of a person's shirt, made the first time it is asked for.</summary>
        public static ShirtMap MapOf(SkinnedMeshRenderer body, int look)
        {
            Mesh mesh = body.sharedMesh;
            Material[] materials = body.sharedMaterials;
            Texture texture = null;
            for (int i = 0; i < materials.Length && texture == null; i++)
            {
                texture = materials[i] != null && materials[i].mainTexture != null && materials[i].mainTexture.name.StartsWith("char_shirt", StringComparison.Ordinal) ? materials[i].mainTexture : null;
            }

            int width = texture == null ? 512 : texture.width;
            int height = texture == null ? 512 : texture.height;
            Transform[] bones = body.bones;
            string key = look + "/" + mesh.vertexCount + "/" + (texture == null ? "none" : texture.name) + "/" + width + "x" + height + "/" + bones.Length + "/" + (bones.Length > 0 && bones[0] != null ? bones[0].name : string.Empty);
            ShirtMap known;
            if (Maps.TryGetValue(key, out known))
            {
                return known;
            }

            Vector3[] vertices = mesh.vertices;
            Vector2[] uv = mesh.uv;
            BoneWeight[] weights = mesh.boneWeights;
            var flatVertices = new float[vertices.Length * 3];
            var flatUv = new float[uv.Length * 2];
            var main = new int[weights.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                flatVertices[v * 3] = vertices[v].x;
                flatVertices[(v * 3) + 1] = vertices[v].y;
                flatVertices[(v * 3) + 2] = vertices[v].z;
            }

            for (int v = 0; v < uv.Length; v++)
            {
                flatUv[v * 2] = uv[v].x;
                flatUv[(v * 2) + 1] = uv[v].y;
            }

            for (int v = 0; v < weights.Length; v++)
            {
                main[v] = weights[v].boneIndex0;
            }

            var names = new string[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                names[b] = bones[b] == null ? string.Empty : bones[b].name;
            }

            var submeshes = new int[mesh.subMeshCount][];
            for (int s = 0; s < submeshes.Length; s++)
            {
                submeshes[s] = mesh.GetTriangles(s);
            }

            ShirtMap map = ShirtMap.Build(flatVertices, flatUv, submeshes, main, names, width, height, CanvasSize);
            Maps[key] = map;
            ModRuntime.Log.Info(
                Core.Logging.LogCategory.Player,
                "Shirt map of look " + look + " ('" + body.name + "', " + mesh.vertexCount + " vertices, texture '" + (texture == null ? "none" : texture.name) + "'): "
                + (map.Usable ? map.Texels.Length + " texel(s) of " + width + "x" + height + " on submesh " + map.Submesh : "none, " + map.Problem + "; bones " + string.Join(", ", names, 0, Math.Min(names.Length, 8))) + ".");
            return map;
        }

        // The pixels of a texture of the game, read back through a render texture.
        private static Color32[] OriginalOf(Texture texture)
        {
            string key = texture.name + "#" + texture.width + "x" + texture.height + "#" + texture.GetInstanceID();
            Color32[] pixels;
            if (Originals.TryGetValue(key, out pixels))
            {
                return pixels;
            }

            string how;
            pixels = Readable(texture);
            if (pixels != null)
            {
                how = "as it is";
            }
            else
            {
                pixels = FromCache(texture);
                how = "from the looks kept for the menu";
            }

            if (pixels == null)
            {
                pixels = ThroughRenderTexture(texture);
                how = "through a render texture";
            }

            // Few textures, but a menu figure's is made again with each figure: keep only a handful.
            if (Originals.Count > 24)
            {
                Originals.Clear();
            }

            long r = 0;
            long g = 0;
            long b = 0;
            long a = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                r += pixels[i].r;
                g += pixels[i].g;
                b += pixels[i].b;
                a += pixels[i].a;
            }

            int n = Math.Max(1, pixels.Length);
            ModRuntime.Log.Info(
                Core.Logging.LogCategory.Player,
                "Shirt: read '" + texture.name + "' " + how + " (" + texture.width + "x" + texture.height + (texture is Texture2D ? ", " + ((Texture2D)texture).format : string.Empty)
                + "), on average " + (r / n) + ", " + (g / n) + ", " + (b / n) + ", alpha " + (a / n) + ".");

            Originals[key] = pixels;
            return pixels;
        }

        // Whether nothing between it and the root (the root aside: a hidden figure) is switched off.
        private static bool Shows(Transform at, Transform root)
        {
            for (; at != null && at != root; at = at.parent)
            {
                if (!at.gameObject.activeSelf)
                {
                    return false;
                }
            }

            return true;
        }

        // A texture made by the mod (a menu figure's) can be read as it is; the game's cannot (it throws).
        private static Color32[] Readable(Texture texture)
        {
            var texture2D = texture as Texture2D;
            if (texture2D == null)
            {
                return null;
            }

            try
            {
                return texture2D.GetPixels32();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // The game's texture as LookCapture kept it, by its name and size.
        private static Color32[] FromCache(Texture texture)
        {
            LookCache cache = LookStore.Current;
            if (cache == null)
            {
                return null;
            }

            string name = texture.name.IndexOf('#') >= 0 ? texture.name : texture.name + "#" + texture.width + "x" + texture.height;
            for (int i = 0; i < cache.Textures.Count; i++)
            {
                if (cache.Textures[i].Name != name)
                {
                    continue;
                }

                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (loaded.LoadImage(cache.Textures[i].Png) && loaded.width == texture.width && loaded.height == texture.height)
                    {
                        return loaded.GetPixels32();
                    }
                }
                finally
                {
                    Object.Destroy(loaded);
                }
            }

            return null;
        }

        private static Color32[] ThroughRenderTexture(Texture texture)
        {
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture before = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                copy = new Texture2D(texture.width, texture.height, TextureFormat.ARGB32, false);
                copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                copy.Apply();
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                if (copy != null)
                {
                    Object.Destroy(copy);
                }
            }
        }

        private static Transform FindHead(Transform root)
        {
            // The head that shows, before one of a body switched off.
            Transform hidden = null;
            var queue = new Queue<Transform>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                Transform at = queue.Dequeue();
                if (at.name == "head" && at != root)
                {
                    if (Shows(at, root))
                    {
                        return at;
                    }

                    hidden = hidden ?? at;
                }

                for (int i = 0; i < at.childCount; i++)
                {
                    queue.Enqueue(at.GetChild(i));
                }
            }

            return hidden;
        }

        private static void SetLayer(Transform at, int layer)
        {
            at.gameObject.layer = layer;
            for (int i = 0; i < at.childCount; i++)
            {
                SetLayer(at.GetChild(i), layer);
            }
        }
    }
}
