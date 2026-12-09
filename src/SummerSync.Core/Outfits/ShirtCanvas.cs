using System;
using System.Collections.Generic;

namespace SummerSync.Core.Outfits
{
    /// <summary>
    /// A shirt drawn by a player: two square sides (the front and the back), each a grid of RGBA pixels with row 0 at the top.
    /// What it can do is what the drawing window offers: a round brush, an eraser (a transparent brush), a bucket fill of one
    /// exact colour, picking a colour, clearing, importing a picture, and undoing and redoing.
    /// Painting replaces a pixel, it does not mix with what was there: what is seen is what travels.
    /// </summary>
    public sealed class ShirtCanvas
    {
        public const int Front = 0;
        public const int Back = 1;
        public const int Sides = 2;
        public const int DefaultSize = 256;

        /// <summary>Steps that can be undone. Each is a copy of the sides it changed (256 kB a side at the default size).</summary>
        public const int MostSteps = 40;

        private readonly byte[][] pixels;
        private readonly List<byte[][]> undo = new List<byte[][]>();
        private readonly List<byte[][]> redo = new List<byte[][]>();

        public ShirtCanvas()
            : this(DefaultSize)
        {
        }

        public ShirtCanvas(int size)
        {
            if (size < ShirtCodec.SmallestSize || size > ShirtCodec.LargestSize)
            {
                throw new ArgumentOutOfRangeException("size", "A shirt's side is " + ShirtCodec.SmallestSize + " to " + ShirtCodec.LargestSize + " pixels.");
            }

            Size = size;
            pixels = new byte[Sides][];
            for (int side = 0; side < Sides; side++)
            {
                pixels[side] = new byte[size * size * 4];
            }
        }

        /// <summary>Pixels across and down each side.</summary>
        public int Size { get; private set; }

        /// <summary>Counts up with every change, for whoever shows the shirt and has to draw it again.</summary>
        public int Serial { get; private set; }

        public bool CanUndo
        {
            get { return undo.Count > 0; }
        }

        public bool CanRedo
        {
            get { return redo.Count > 0; }
        }

        /// <summary>Whether every pixel of both sides is transparent.</summary>
        public bool IsEmpty
        {
            get
            {
                for (int side = 0; side < Sides; side++)
                {
                    byte[] side0 = pixels[side];
                    for (int i = 3; i < side0.Length; i += 4)
                    {
                        if (side0[i] != 0)
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
        }

        /// <summary>A colour as this class keeps it: red in the lowest byte, alpha in the highest.</summary>
        public static uint Rgba(byte r, byte g, byte b, byte a)
        {
            return a == 0 ? 0u : r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24);
        }

        /// <summary>The RGBA bytes of a side, row 0 at the top. Read them; change them only through this class.</summary>
        public byte[] Pixels(int side)
        {
            return pixels[CheckSide(side)];
        }

        public uint Get(int side, int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size)
            {
                return 0u;
            }

            byte[] at = pixels[CheckSide(side)];
            int i = ((y * Size) + x) * 4;
            return at[i] | ((uint)at[i + 1] << 8) | ((uint)at[i + 2] << 16) | ((uint)at[i + 3] << 24);
        }

        /// <summary>Before a stroke: what the side is now becomes a step that can be undone, and nothing can be redone.</summary>
        public void BeginStroke(int side)
        {
            Remember(CheckSide(side), -1);
        }

        /// <summary>A round dab of the brush centred on (x, y), in pixels; a radius under 1 is one pixel. A transparent colour erases.</summary>
        public void Dab(int side, float x, float y, float radius, uint color)
        {
            DabOn(pixels[CheckSide(side)], x, y, radius, Clean(color));
            Serial++;
        }

        /// <summary>The brush dragged from one point to another, as close dabs.</summary>
        public void Stroke(int side, float x0, float y0, float x1, float y1, float radius, uint color)
        {
            byte[] at = pixels[CheckSide(side)];
            color = Clean(color);
            float dx = x1 - x0;
            float dy = y1 - y0;
            float length = (float)Math.Sqrt((dx * dx) + (dy * dy));
            float step = Math.Max(0.5f, radius * 0.4f);
            int dabs = Math.Max(1, (int)Math.Ceiling(length / step));
            for (int i = 0; i <= dabs; i++)
            {
                float t = (float)i / dabs;
                DabOn(at, x0 + (dx * t), y0 + (dy * t), radius, color);
            }

            Serial++;
        }

        /// <summary>
        /// The bucket: every pixel of the same colour as (x, y) that touches it side by side, and those that touch them, takes
        /// <paramref name="color"/>. Can be undone by itself. Returns how many pixels changed.
        /// </summary>
        public int Fill(int side, int x, int y, uint color)
        {
            CheckSide(side);
            color = Clean(color);
            if (x < 0 || y < 0 || x >= Size || y >= Size)
            {
                return 0;
            }

            uint target = Get(side, x, y);
            if (target == color)
            {
                return 0;
            }

            Remember(side, -1);
            byte[] at = pixels[side];
            var stack = new Stack<int>();
            stack.Push((y * Size) + x);
            int changed = 0;
            while (stack.Count > 0)
            {
                int start = stack.Pop();
                int row = start / Size;
                int left = start % Size;
                if (Read(at, start) != target)
                {
                    continue;
                }

                // The whole run of the row, then the runs above and below it.
                while (left > 0 && Read(at, (row * Size) + left - 1) == target)
                {
                    left--;
                }

                bool upOpen = false;
                bool downOpen = false;
                for (int column = left; column < Size && Read(at, (row * Size) + column) == target; column++)
                {
                    Write(at, (row * Size) + column, color);
                    changed++;
                    upOpen = Spread(at, row - 1, column, target, upOpen, stack);
                    downOpen = Spread(at, row + 1, column, target, downOpen, stack);
                }
            }

            Serial++;
            return changed;
        }

        /// <summary>A side back to transparent. Can be undone.</summary>
        public void Clear(int side)
        {
            Remember(CheckSide(side), -1);
            Array.Clear(pixels[side], 0, pixels[side].Length);
            Serial++;
        }

        /// <summary>Both sides back to transparent. Can be undone, as one step.</summary>
        public void ClearAll()
        {
            Remember(Front, Back);
            for (int side = 0; side < Sides; side++)
            {
                Array.Clear(pixels[side], 0, pixels[side].Length);
            }

            Serial++;
        }

        /// <summary>
        /// A picture (RGBA, row 0 at the top) put on a side as big as fits, in the middle; the rest of the side is transparent.
        /// A smaller picture is enlarged pixel by pixel, a larger one averaged. Can be undone.
        /// </summary>
        public void Import(int side, byte[] rgba, int width, int height)
        {
            CheckSide(side);
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < (long)width * height * 4)
            {
                throw new ArgumentException("A picture of " + width + "x" + height + " without its pixels.");
            }

            Remember(side, -1);
            byte[] at = pixels[side];
            Array.Clear(at, 0, at.Length);
            double scale = Math.Min((double)Size / width, (double)Size / height);
            int shownWidth = Math.Max(1, (int)Math.Round(width * scale));
            int shownHeight = Math.Max(1, (int)Math.Round(height * scale));
            int left = (Size - shownWidth) / 2;
            int top = (Size - shownHeight) / 2;
            for (int y = 0; y < shownHeight; y++)
            {
                int fromY = (int)((double)y * height / shownHeight);
                int toY = Math.Max(fromY + 1, (int)((double)(y + 1) * height / shownHeight));
                for (int x = 0; x < shownWidth; x++)
                {
                    int fromX = (int)((double)x * width / shownWidth);
                    int toX = Math.Max(fromX + 1, (int)((double)(x + 1) * width / shownWidth));
                    Write(at, ((top + y) * Size) + left + x, Average(rgba, width, fromX, toX, fromY, Math.Min(toY, height)));
                }
            }

            Serial++;
        }

        /// <summary>Both sides as another canvas of the same size has them. Clears what can be undone.</summary>
        public void CopyFrom(ShirtCanvas other)
        {
            if (other == null || other.Size != Size)
            {
                throw new ArgumentException("A shirt of another size.");
            }

            for (int side = 0; side < Sides; side++)
            {
                Buffer.BlockCopy(other.pixels[side], 0, pixels[side], 0, pixels[side].Length);
            }

            undo.Clear();
            redo.Clear();
            Serial++;
        }

        public ShirtCanvas Clone()
        {
            var copy = new ShirtCanvas(Size);
            copy.CopyFrom(this);
            return copy;
        }

        public bool Undo()
        {
            return Swap(undo, redo);
        }

        public bool Redo()
        {
            return Swap(redo, undo);
        }

        private bool Swap(List<byte[][]> from, List<byte[][]> to)
        {
            if (from.Count == 0)
            {
                return false;
            }

            byte[][] step = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            var now = new byte[Sides][];
            for (int side = 0; side < Sides; side++)
            {
                if (step[side] != null)
                {
                    now[side] = pixels[side];
                    pixels[side] = step[side];
                }
            }

            to.Add(now);
            Serial++;
            return true;
        }

        private void Remember(int side, int other)
        {
            var step = new byte[Sides][];
            step[side] = (byte[])pixels[side].Clone();
            if (other >= 0)
            {
                step[other] = (byte[])pixels[other].Clone();
            }

            undo.Add(step);
            if (undo.Count > MostSteps)
            {
                undo.RemoveAt(0);
            }

            redo.Clear();
        }

        private void DabOn(byte[] at, float x, float y, float radius, uint color)
        {
            if (radius < 1f)
            {
                int px = (int)Math.Floor(x);
                int py = (int)Math.Floor(y);
                if (px >= 0 && py >= 0 && px < Size && py < Size)
                {
                    Write(at, (py * Size) + px, color);
                }

                return;
            }

            int x0 = Math.Max(0, (int)Math.Floor(x - radius));
            int x1 = Math.Min(Size - 1, (int)Math.Ceiling(x + radius));
            int y0 = Math.Max(0, (int)Math.Floor(y - radius));
            int y1 = Math.Min(Size - 1, (int)Math.Ceiling(y + radius));
            float reach = radius * radius;
            for (int py = y0; py <= y1; py++)
            {
                float dy = py + 0.5f - y;
                for (int px = x0; px <= x1; px++)
                {
                    float dx = px + 0.5f - x;
                    if ((dx * dx) + (dy * dy) <= reach)
                    {
                        Write(at, (py * Size) + px, color);
                    }
                }
            }
        }

        private bool Spread(byte[] at, int row, int column, uint target, bool open, Stack<int> stack)
        {
            if (row < 0 || row >= Size)
            {
                return false;
            }

            bool same = Read(at, (row * Size) + column) == target;
            if (same && !open)
            {
                stack.Push((row * Size) + column);
            }

            return same;
        }

        private static uint Average(byte[] rgba, int width, int fromX, int toX, int fromY, int toY)
        {
            long r = 0;
            long g = 0;
            long b = 0;
            long a = 0;
            int count = 0;
            for (int y = fromY; y < toY; y++)
            {
                for (int x = fromX; x < toX; x++)
                {
                    int i = ((y * width) + x) * 4;
                    int alpha = rgba[i + 3];

                    // Weighed by alpha: the colour of a transparent pixel does not darken its neighbours.
                    r += rgba[i] * alpha;
                    g += rgba[i + 1] * alpha;
                    b += rgba[i + 2] * alpha;
                    a += alpha;
                    count++;
                }
            }

            if (a == 0 || count == 0)
            {
                return 0u;
            }

            return Rgba((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / count));
        }

        private static uint Read(byte[] at, int index)
        {
            int i = index * 4;
            return at[i] | ((uint)at[i + 1] << 8) | ((uint)at[i + 2] << 16) | ((uint)at[i + 3] << 24);
        }

        private static void Write(byte[] at, int index, uint color)
        {
            int i = index * 4;
            at[i] = (byte)color;
            at[i + 1] = (byte)(color >> 8);
            at[i + 2] = (byte)(color >> 16);
            at[i + 3] = (byte)(color >> 24);
        }

        // A transparent pixel is all zeros, whatever colour it was given: two that look the same are the same.
        private static uint Clean(uint color)
        {
            return (color >> 24) == 0 ? 0u : color;
        }

        private static int CheckSide(int side)
        {
            if (side < 0 || side >= Sides)
            {
                throw new ArgumentOutOfRangeException("side");
            }

            return side;
        }
    }
}
