using System;
using System.Collections.Generic;

namespace SummerSync.Core.Outfits
{
    /// <summary>
    /// Where a drawn shirt goes on one of the game's people: for each pixel of their shirt texture that is on the chest or the
    /// back, the pixel of the drawing that covers it. The chest and the back are the islands of the texture's UV whose vertices
    /// hang mostly from the spine and collar bones; each pixel's place on the body is projected from the front (the chest) or the
    /// back onto a square around the torso, so a drawing covers the same part of every person. Pixels of the drawing that are
    /// transparent leave the game's shirt as it was.
    /// In the game's meshes a person looks along +X, their left is -Y and up is +Z (docs/GAME_NOTES.md, "La ropa de las personas").
    /// </summary>
    public sealed class ShirtMap
    {
        private static readonly string[] TorsoBones = { "pelvis", "spine", "spine_middle", "spine_upper", "collar_left", "collar_right" };

        // Pixels of the texture past the edge of the islands that take the drawing too, where no other part of the texture is:
        // the texture is filtered, and without them the drawing's edge would show the shirt beneath at the seams.
        private const int Bleed = 2;

        private ShirtMap()
        {
        }

        /// <summary>Why this person cannot wear a drawn shirt, or null if they can.</summary>
        public string Problem { get; private set; }

        public bool Usable
        {
            get { return Problem == null; }
        }

        /// <summary>The submesh (and so the material) whose texture is the shirt.</summary>
        public int Submesh { get; private set; }

        public int TextureWidth { get; private set; }

        public int TextureHeight { get; private set; }

        public int CanvasSize { get; private set; }

        /// <summary>Pixels of the texture (row 0 at the bottom, as Unity reads a texture), in pairs with <see cref="Canvas"/>.</summary>
        public int[] Texels { get; private set; }

        /// <summary>For each of <see cref="Texels"/>, the drawing's pixel: side × size² + row (0 at the top) × size + column.</summary>
        public int[] Canvas { get; private set; }

        /// <summary>For each pixel of the drawing (both sides, as <see cref="Canvas"/> counts them), whether it falls on this person's shirt.</summary>
        public bool[] Covered { get; private set; }

        /// <summary>
        /// The map of one person's body mesh. <paramref name="vertices"/> are three numbers per vertex and <paramref name="uv"/>
        /// two; <paramref name="mainBone"/> is the bone each vertex hangs from most, an index of <paramref name="boneNames"/>.
        /// </summary>
        public static ShirtMap Build(float[] vertices, float[] uv, int[][] submeshes, int[] mainBone, string[] boneNames, int textureWidth, int textureHeight, int canvasSize)
        {
            var map = new ShirtMap { TextureWidth = textureWidth, TextureHeight = textureHeight, CanvasSize = canvasSize, Submesh = -1 };
            map.Texels = new int[0];
            map.Canvas = new int[0];
            map.Covered = new bool[canvasSize * canvasSize * ShirtCanvas.Sides];
            int count = vertices == null ? 0 : vertices.Length / 3;
            if (count == 0 || uv == null || uv.Length != count * 2 || mainBone == null || mainBone.Length != count || submeshes == null || boneNames == null)
            {
                map.Problem = "the body's mesh has no vertices, texture coordinates or bones";
                return map;
            }

            if (textureWidth <= 0 || textureHeight <= 0 || textureWidth > 4096 || textureHeight > 4096 || canvasSize <= 0)
            {
                map.Problem = "a texture of " + textureWidth + "x" + textureHeight;
                return map;
            }

            var torso = new bool[count];
            for (int v = 0; v < count; v++)
            {
                int bone = mainBone[v];
                torso[v] = bone >= 0 && bone < boneNames.Length && Array.IndexOf(TorsoBones, boneNames[bone]) >= 0;
            }

            // The submesh with the most of the torso is the shirt.
            List<Island> best = null;
            int bestTriangles = 0;
            for (int s = 0; s < submeshes.Length; s++)
            {
                List<Island> islands = TorsoIslands(submeshes[s], count, torso);
                int triangles = 0;
                for (int i = 0; i < islands.Count; i++)
                {
                    triangles += islands[i].Triangles.Count;
                }

                if (triangles > bestTriangles)
                {
                    best = islands;
                    bestTriangles = triangles;
                    map.Submesh = s;
                }
            }

            if (best == null)
            {
                map.Problem = "no part of the body hangs from the spine";
                return map;
            }

            int[] triangles0 = submeshes[map.Submesh];
            Project(map, best, triangles0, vertices, uv);
            return map;
        }

        /// <summary>
        /// The person's shirt texture with the drawing over it: <paramref name="original"/> and <paramref name="output"/> are
        /// RGBA, row 0 at the bottom, of the texture's size. The drawing's alpha mixes it with the shirt.
        /// </summary>
        public void Composite(byte[] original, ShirtCanvas drawing, byte[] output)
        {
            Buffer.BlockCopy(original, 0, output, 0, Math.Min(original.Length, output.Length));
            if (drawing == null || drawing.Size != CanvasSize || !Usable)
            {
                return;
            }

            int area = CanvasSize * CanvasSize;
            byte[] front = drawing.Pixels(ShirtCanvas.Front);
            byte[] back = drawing.Pixels(ShirtCanvas.Back);
            for (int i = 0; i < Texels.Length; i++)
            {
                int c = Canvas[i];
                byte[] side = c >= area ? back : front;
                int from = (c >= area ? c - area : c) * 4;
                int alpha = side[from + 3];
                if (alpha == 0)
                {
                    continue;
                }

                int to = Texels[i] * 4;
                if (alpha == 255)
                {
                    output[to] = side[from];
                    output[to + 1] = side[from + 1];
                    output[to + 2] = side[from + 2];
                    continue;
                }

                int keep = 255 - alpha;
                output[to] = (byte)(((side[from] * alpha) + (output[to] * keep) + 127) / 255);
                output[to + 1] = (byte)(((side[from + 1] * alpha) + (output[to + 1] * keep) + 127) / 255);
                output[to + 2] = (byte)(((side[from + 2] * alpha) + (output[to + 2] * keep) + 127) / 255);
            }
        }

        // The islands of a submesh (triangles joined by shared vertices) whose vertices hang mostly from the torso's bones.
        private static List<Island> TorsoIslands(int[] triangles, int count, bool[] torso)
        {
            var result = new List<Island>();
            if (triangles == null || triangles.Length < 3)
            {
                return result;
            }

            var parent = new int[count];
            for (int v = 0; v < count; v++)
            {
                parent[v] = v;
            }

            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                if (triangles[t] < 0 || triangles[t] >= count || triangles[t + 1] < 0 || triangles[t + 1] >= count || triangles[t + 2] < 0 || triangles[t + 2] >= count)
                {
                    return result;
                }

                Join(parent, triangles[t], triangles[t + 1]);
                Join(parent, triangles[t], triangles[t + 2]);
            }

            var byRoot = new Dictionary<int, Island>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int root = Root(parent, triangles[t]);
                Island island;
                if (!byRoot.TryGetValue(root, out island))
                {
                    island = new Island();
                    byRoot.Add(root, island);
                }

                island.Triangles.Add(t);
                for (int k = 0; k < 3; k++)
                {
                    island.Vertices++;
                    island.OnTorso += torso[triangles[t + k]] ? 1 : 0;
                }
            }

            foreach (Island island in byRoot.Values)
            {
                if (island.OnTorso * 2 > island.Vertices)
                {
                    result.Add(island);
                }
            }

            return result;
        }

        private static void Project(ShirtMap map, List<Island> islands, int[] triangles, float[] vertices, float[] uv)
        {
            // The torso's box, seen from the front: across along the left (-Y), up along +Z; and its middle from front to back.
            float leftMost = float.MaxValue;
            float rightMost = float.MinValue;
            float low = float.MaxValue;
            float high = float.MinValue;
            double depth = 0;
            int seen = 0;
            for (int i = 0; i < islands.Count; i++)
            {
                double sum = 0;
                int n = 0;
                for (int k = 0; k < islands[i].Triangles.Count; k++)
                {
                    int t = islands[i].Triangles[k];
                    for (int c = 0; c < 3; c++)
                    {
                        int v = triangles[t + c];
                        float across = -vertices[(v * 3) + 1];
                        float up = vertices[(v * 3) + 2];
                        leftMost = Math.Min(leftMost, across);
                        rightMost = Math.Max(rightMost, across);
                        low = Math.Min(low, up);
                        high = Math.Max(high, up);
                        sum += vertices[v * 3];
                        n++;
                        float u0 = uv[v * 2];
                        float v0 = uv[(v * 2) + 1];
                        if (u0 < -0.001f || u0 > 1.001f || v0 < -0.001f || v0 > 1.001f)
                        {
                            map.Problem = "the shirt's texture repeats over the body (a cloth pattern), so no pixel of it is in one place only";
                            return;
                        }
                    }
                }

                islands[i].Depth = sum / Math.Max(1, n);
                depth += sum;
                seen += n;
            }

            depth /= Math.Max(1, seen);
            float span = Math.Max(rightMost - leftMost, high - low);
            if (span <= 0f)
            {
                map.Problem = "a torso of no size";
                return;
            }

            float middleAcross = (leftMost + rightMost) * 0.5f;
            float middleUp = (low + high) * 0.5f;
            int size = map.CanvasSize;
            int width = map.TextureWidth;
            int height = map.TextureHeight;
            int area = size * size;
            var mapped = new int[width * height];
            for (int i = 0; i < mapped.Length; i++)
            {
                mapped[i] = -1;
            }

            // Every triangle of the shirt's submesh marks the texture as used, so the bleed never reaches another part of it.
            var used = new bool[width * height];
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Raster(uv, triangles, t, width, height, (x, y, a, b, c) => used[(y * width) + x] = true);
            }

            var canvasX = new float[3];
            var canvasY = new float[3];
            var texels = new List<int>();
            var pixels = new List<int>();
            for (int i = 0; i < islands.Count; i++)
            {
                bool back = islands[i].Depth < depth;
                int sideOffset = back ? area : 0;
                for (int k = 0; k < islands[i].Triangles.Count; k++)
                {
                    int t = islands[i].Triangles[k];
                    for (int c = 0; c < 3; c++)
                    {
                        int v = triangles[t + c];
                        float across = (-vertices[(v * 3) + 1] - middleAcross) / span;

                        // Seen from the front, the person's left is on the right; from behind, on the left.
                        canvasX[c] = (back ? 0.5f - across : 0.5f + across) * size;
                        canvasY[c] = (0.5f - ((vertices[(v * 3) + 2] - middleUp) / span)) * size;
                    }

                    Raster(uv, triangles, t, width, height, (x, y, a, b, c) =>
                    {
                        int texel = (y * width) + x;
                        if (mapped[texel] >= 0)
                        {
                            return;
                        }

                        int column = Clamp((int)Math.Floor((a * canvasX[0]) + (b * canvasX[1]) + (c * canvasX[2])), size);
                        int row = Clamp((int)Math.Floor((a * canvasY[0]) + (b * canvasY[1]) + (c * canvasY[2])), size);
                        mapped[texel] = sideOffset + (row * size) + column;
                        texels.Add(texel);
                        pixels.Add(mapped[texel]);
                    });

                    Cover(map.Covered, sideOffset, size, canvasX, canvasY);
                }
            }

            // The bleed: a pixel next to the drawing that no triangle uses takes its neighbour's.
            for (int pass = 0; pass < Bleed; pass++)
            {
                int before = texels.Count;
                for (int n = 0; n < before; n++)
                {
                    int texel = texels[n];
                    int x = texel % width;
                    int y = texel / width;
                    BleedTo(x - 1, y, width, height, mapped, used, pixels[n], texels, pixels);
                    BleedTo(x + 1, y, width, height, mapped, used, pixels[n], texels, pixels);
                    BleedTo(x, y - 1, width, height, mapped, used, pixels[n], texels, pixels);
                    BleedTo(x, y + 1, width, height, mapped, used, pixels[n], texels, pixels);
                }
            }

            map.Texels = texels.ToArray();
            map.Canvas = pixels.ToArray();
        }

        private static void BleedTo(int x, int y, int width, int height, int[] mapped, bool[] used, int pixel, List<int> texels, List<int> pixels)
        {
            if (x < 0 || y < 0 || x >= width || y >= height)
            {
                return;
            }

            int texel = (y * width) + x;
            if (used[texel] || mapped[texel] >= 0)
            {
                return;
            }

            mapped[texel] = pixel;
            texels.Add(texel);
            pixels.Add(pixel);
        }

        // Marks the pixels of the drawing a triangle covers, for the drawing window to show where the shirt is.
        private static void Cover(bool[] covered, int sideOffset, int size, float[] xs, float[] ys)
        {
            Fill(xs[0] - 0.5f, ys[0] - 0.5f, xs[1] - 0.5f, ys[1] - 0.5f, xs[2] - 0.5f, ys[2] - 0.5f, size, size, (x, y, a, b, c) => covered[sideOffset + (y * size) + x] = true);
        }

        private delegate void Pixel(int x, int y, float a, float b, float c);

        // Each pixel of the texture whose centre is in a triangle, with the triangle's three weights there.
        private static void Raster(float[] uv, int[] triangles, int t, int width, int height, Pixel pixel)
        {
            int va = triangles[t];
            int vb = triangles[t + 1];
            int vc = triangles[t + 2];
            Fill(
                (uv[va * 2] * width) - 0.5f,
                (uv[(va * 2) + 1] * height) - 0.5f,
                (uv[vb * 2] * width) - 0.5f,
                (uv[(vb * 2) + 1] * height) - 0.5f,
                (uv[vc * 2] * width) - 0.5f,
                (uv[(vc * 2) + 1] * height) - 0.5f,
                width,
                height,
                pixel);
        }

        private static void Fill(float ax, float ay, float bx, float by, float cx, float cy, int width, int height, Pixel pixel)
        {
            float area = ((bx - ax) * (cy - ay)) - ((cx - ax) * (by - ay));
            if (Math.Abs(area) < 1e-6f)
            {
                return;
            }

            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))));
            int x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy))));
            int y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
            const float Edge = -1e-4f;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float a = (((bx - x) * (cy - y)) - ((cx - x) * (by - y))) / area;
                    float b = (((cx - x) * (ay - y)) - ((ax - x) * (cy - y))) / area;
                    float c = 1f - a - b;
                    if (a >= Edge && b >= Edge && c >= Edge)
                    {
                        pixel(x, y, a, b, c);
                    }
                }
            }
        }

        private static int Clamp(int value, int size)
        {
            return value < 0 ? 0 : value >= size ? size - 1 : value;
        }

        private static void Join(int[] parent, int a, int b)
        {
            int ra = Root(parent, a);
            int rb = Root(parent, b);
            if (ra != rb)
            {
                parent[rb] = ra;
            }
        }

        private static int Root(int[] parent, int v)
        {
            while (parent[v] != v)
            {
                parent[v] = parent[parent[v]];
                v = parent[v];
            }

            return v;
        }

        private sealed class Island
        {
            public readonly List<int> Triangles = new List<int>();
            public int Vertices;
            public int OnTorso;
            public double Depth;
        }
    }
}
