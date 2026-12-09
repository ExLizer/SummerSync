using System;
using System.IO;

namespace SummerSync.Core.Outfits
{
    /// <summary>
    /// How a drawn shirt is kept and travels: "SSSHIRT", a version, the side's size, the number of sides (two) and each side as
    /// runs of RGBA pixels. A run's first byte below 128 is that many plus one pixels written out; from 128 up, one pixel that
    /// repeats (the byte minus 126) times. What comes from another player is read here, in managed code, with every size checked
    /// before it is trusted: never by the game's picture decoder.
    /// </summary>
    public static class ShirtCodec
    {
        public const byte Version = 1;
        public const int SmallestSize = 16;
        public const int LargestSize = 256;

        /// <summary>The most bytes a shirt can take: two sides of the largest size written out pixel by pixel fit with room.</summary>
        public const int MaxBytes = 600 * 1024;

        private const int Header = 11;
        private const int LongestRun = 128;
        private const int LongestRepeat = 129;
        private static readonly byte[] Magic = { (byte)'S', (byte)'S', (byte)'S', (byte)'H', (byte)'I', (byte)'R', (byte)'T' };

        public static byte[] Encode(ShirtCanvas canvas)
        {
            if (canvas == null)
            {
                throw new ArgumentNullException("canvas");
            }

            using (var stream = new MemoryStream())
            {
                stream.Write(Magic, 0, Magic.Length);
                stream.WriteByte(Version);
                stream.WriteByte((byte)(canvas.Size & 0xFF));
                stream.WriteByte((byte)(canvas.Size >> 8));
                stream.WriteByte(ShirtCanvas.Sides);
                for (int side = 0; side < ShirtCanvas.Sides; side++)
                {
                    WriteSide(stream, canvas.Pixels(side), canvas.Size * canvas.Size);
                }

                return stream.ToArray();
            }
        }

        /// <summary>
        /// A shirt read back, or false with what is wrong with the bytes: too many, not a shirt, another version, a size out of
        /// range, runs that do not fill a side exactly, or bytes left over.
        /// </summary>
        public static bool TryDecode(byte[] bytes, out ShirtCanvas canvas, out string problem)
        {
            canvas = null;
            if (bytes == null || bytes.Length < Header)
            {
                problem = "too short to be a shirt";
                return false;
            }

            if (bytes.Length > MaxBytes)
            {
                problem = bytes.Length + " bytes, more than " + MaxBytes;
                return false;
            }

            for (int i = 0; i < Magic.Length; i++)
            {
                if (bytes[i] != Magic[i])
                {
                    problem = "not a shirt";
                    return false;
                }
            }

            if (bytes[7] != Version)
            {
                problem = "a shirt of version " + bytes[7] + ", not " + Version;
                return false;
            }

            int size = bytes[8] | (bytes[9] << 8);
            if (size < SmallestSize || size > LargestSize)
            {
                problem = "a side of " + size + " pixels";
                return false;
            }

            if (bytes[10] != ShirtCanvas.Sides)
            {
                problem = bytes[10] + " sides";
                return false;
            }

            var made = new ShirtCanvas(size);
            int at = Header;
            for (int side = 0; side < ShirtCanvas.Sides; side++)
            {
                if (!ReadSide(bytes, ref at, made.Pixels(side), size * size, out problem))
                {
                    problem = (side == ShirtCanvas.Front ? "the front: " : "the back: ") + problem;
                    return false;
                }
            }

            if (at != bytes.Length)
            {
                problem = (bytes.Length - at) + " bytes after the back";
                return false;
            }

            canvas = made;
            problem = null;
            return true;
        }

        private static void WriteSide(MemoryStream stream, byte[] pixels, int count)
        {
            int i = 0;
            while (i < count)
            {
                uint here = Pixel(pixels, i);
                int same = 1;
                while (i + same < count && same < LongestRepeat && Pixel(pixels, i + same) == here)
                {
                    same++;
                }

                if (same >= 2)
                {
                    stream.WriteByte((byte)(same + 126));
                    WritePixel(stream, here);
                    i += same;
                    continue;
                }

                // Written out up to the next pair that repeats.
                int start = i;
                int run = 0;
                while (i < count && run < LongestRun && !(i + 1 < count && Pixel(pixels, i + 1) == Pixel(pixels, i)))
                {
                    i++;
                    run++;
                }

                if (run == 0)
                {
                    continue;
                }

                stream.WriteByte((byte)(run - 1));
                for (int k = start; k < start + run; k++)
                {
                    WritePixel(stream, Pixel(pixels, k));
                }
            }
        }

        private static bool ReadSide(byte[] bytes, ref int at, byte[] pixels, int count, out string problem)
        {
            int filled = 0;
            while (filled < count)
            {
                if (at >= bytes.Length)
                {
                    problem = "cut short after " + filled + " of " + count + " pixels";
                    return false;
                }

                int head = bytes[at++];
                bool repeat = head >= 128;
                int run = repeat ? head - 126 : head + 1;
                if (filled + run > count)
                {
                    problem = "a run of " + run + " past the side's " + count + " pixels";
                    return false;
                }

                int need = repeat ? 4 : run * 4;
                if (at + need > bytes.Length)
                {
                    problem = "cut short in a run";
                    return false;
                }

                for (int k = 0; k < run; k++)
                {
                    int from = repeat ? at : at + (k * 4);
                    int to = (filled + k) * 4;

                    // A transparent pixel is kept as zeros, whatever colour it says.
                    bool clear = bytes[from + 3] == 0;
                    pixels[to] = clear ? (byte)0 : bytes[from];
                    pixels[to + 1] = clear ? (byte)0 : bytes[from + 1];
                    pixels[to + 2] = clear ? (byte)0 : bytes[from + 2];
                    pixels[to + 3] = bytes[from + 3];
                }

                at += need;
                filled += run;
            }

            problem = null;
            return true;
        }

        private static uint Pixel(byte[] pixels, int index)
        {
            int i = index * 4;
            return pixels[i + 3] == 0 ? 0u : pixels[i] | ((uint)pixels[i + 1] << 8) | ((uint)pixels[i + 2] << 16) | ((uint)pixels[i + 3] << 24);
        }

        private static void WritePixel(MemoryStream stream, uint pixel)
        {
            stream.WriteByte((byte)pixel);
            stream.WriteByte((byte)(pixel >> 8));
            stream.WriteByte((byte)(pixel >> 16));
            stream.WriteByte((byte)(pixel >> 24));
        }
    }
}
