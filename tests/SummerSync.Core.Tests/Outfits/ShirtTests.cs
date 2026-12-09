using SummerSync.Core.Outfits;

namespace SummerSync.Core.Tests.Outfits;

public class ShirtTests
{
    private static readonly uint Red = ShirtCanvas.Rgba(255, 0, 0, 255);
    private static readonly uint Blue = ShirtCanvas.Rgba(0, 0, 255, 255);

    [Fact]
    public void A_dab_paints_a_round_spot_and_a_stroke_joins_two_points()
    {
        var canvas = new ShirtCanvas(64);
        canvas.BeginStroke(ShirtCanvas.Front);
        canvas.Dab(ShirtCanvas.Front, 32f, 32f, 4f, Red);

        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 32, 32));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 35, 32));
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Front, 36, 36));
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Back, 32, 32));

        canvas.Stroke(ShirtCanvas.Back, 2f, 10f, 60f, 10f, 1f, Blue);
        for (int x = 2; x < 60; x++)
        {
            Assert.Equal(Blue, canvas.Get(ShirtCanvas.Back, x, 10));
        }

        canvas.Dab(ShirtCanvas.Back, 0.2f, 0.2f, 0.5f, Blue);
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Back, 0, 0));
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Back, 1, 0));
    }

    [Fact]
    public void The_bucket_fills_only_what_touches_the_same_colour()
    {
        var canvas = new ShirtCanvas(32);
        canvas.BeginStroke(ShirtCanvas.Front);
        for (int i = 4; i <= 12; i++)
        {
            canvas.Dab(ShirtCanvas.Front, i + 0.5f, 4.5f, 0.5f, Red);
            canvas.Dab(ShirtCanvas.Front, i + 0.5f, 12.5f, 0.5f, Red);
            canvas.Dab(ShirtCanvas.Front, 4.5f, i + 0.5f, 0.5f, Red);
            canvas.Dab(ShirtCanvas.Front, 12.5f, i + 0.5f, 0.5f, Red);
        }

        int changed = canvas.Fill(ShirtCanvas.Front, 8, 8, Blue);

        Assert.Equal(49, changed);
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Front, 5, 5));
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Front, 11, 11));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 4, 8));
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Front, 20, 20));
        Assert.Equal(0, canvas.Fill(ShirtCanvas.Front, 8, 8, Blue));

        // The outside, around the square and in every corner of the side.
        Assert.Equal((32 * 32) - 81, canvas.Fill(ShirtCanvas.Front, 0, 0, Red));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 31, 31));
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Front, 8, 8));
    }

    [Fact]
    public void Undo_and_redo_go_back_and_forth_a_step_at_a_time_and_a_new_step_forgets_what_could_be_redone()
    {
        var canvas = new ShirtCanvas(16);
        Assert.False(canvas.CanUndo);
        canvas.BeginStroke(ShirtCanvas.Front);
        canvas.Dab(ShirtCanvas.Front, 8f, 8f, 2f, Red);
        canvas.Fill(ShirtCanvas.Back, 0, 0, Blue);
        canvas.ClearAll();
        Assert.True(canvas.IsEmpty);

        Assert.True(canvas.Undo());
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 8, 8));
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Back, 3, 3));
        Assert.True(canvas.Undo());
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Back, 3, 3));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 8, 8));
        Assert.True(canvas.Undo());
        Assert.True(canvas.IsEmpty);
        Assert.False(canvas.Undo());

        Assert.True(canvas.Redo());
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 8, 8));
        Assert.True(canvas.CanRedo);
        canvas.Clear(ShirtCanvas.Front);
        Assert.False(canvas.CanRedo);

        for (int i = 0; i < ShirtCanvas.MostSteps + 10; i++)
        {
            canvas.BeginStroke(ShirtCanvas.Back);
        }

        int undone = 0;
        while (canvas.Undo())
        {
            undone++;
        }

        Assert.Equal(ShirtCanvas.MostSteps, undone);
    }

    [Fact]
    public void An_imported_picture_fits_in_the_middle_enlarged_pixel_by_pixel_or_averaged()
    {
        var canvas = new ShirtCanvas(16);
        byte[] small = { 255, 0, 0, 255, 0, 0, 255, 255 };
        canvas.Import(ShirtCanvas.Front, small, 2, 1);

        Assert.Equal(0u, canvas.Get(ShirtCanvas.Front, 0, 3));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 0, 4));
        Assert.Equal(Red, canvas.Get(ShirtCanvas.Front, 7, 11));
        Assert.Equal(Blue, canvas.Get(ShirtCanvas.Front, 8, 4));
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Front, 8, 12));

        // Four pixels to one: half red, half transparent averages to red at half alpha.
        var big = new byte[32 * 32 * 4];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x += 2)
            {
                int i = ((y * 32) + x) * 4;
                big[i] = 255;
                big[i + 3] = 255;
            }
        }

        canvas.Import(ShirtCanvas.Back, big, 32, 32);
        Assert.Equal(ShirtCanvas.Rgba(255, 0, 0, 127), canvas.Get(ShirtCanvas.Back, 5, 9));
        Assert.True(canvas.Undo());
        Assert.Equal(0u, canvas.Get(ShirtCanvas.Back, 5, 9));
    }

    [Fact]
    public void A_shirt_written_and_read_back_is_the_same_and_transparent_pixels_lose_their_colour()
    {
        var canvas = new ShirtCanvas(256);
        var random = new Random(7);
        canvas.BeginStroke(ShirtCanvas.Front);
        for (int i = 0; i < 200; i++)
        {
            canvas.Dab(random.Next(2) == 0 ? ShirtCanvas.Front : ShirtCanvas.Back, random.Next(256), random.Next(256), random.Next(1, 12), ShirtCanvas.Rgba((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(1, 256)));
        }

        byte[] bytes = ShirtCodec.Encode(canvas);
        Assert.True(ShirtCodec.TryDecode(bytes, out ShirtCanvas? read, out string? problem), problem);
        for (int side = 0; side < ShirtCanvas.Sides; side++)
        {
            Assert.Equal(canvas.Pixels(side), read!.Pixels(side));
        }

        Assert.True(bytes.Length < 128 * 1024);
        Assert.True(ShirtCodec.Encode(new ShirtCanvas()).Length < 5200);

        // Noise everywhere is the most a shirt can take, and still fits.
        var noise = new ShirtCanvas(256);
        var pixels = new byte[256 * 256 * 4];
        random.NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(1 + (pixels[i] % 255));
        }

        noise.Import(ShirtCanvas.Front, pixels, 256, 256);
        noise.Import(ShirtCanvas.Back, pixels, 256, 256);
        byte[] most = ShirtCodec.Encode(noise);
        Assert.True(most.Length <= ShirtCodec.MaxBytes, most.Length + " bytes");
        Assert.True(ShirtCodec.TryDecode(most, out _, out _));

        // A colour behind a transparent pixel is not kept.
        byte[] hidden = ShirtCodec.Encode(new ShirtCanvas(16));
        hidden[12] = 200;
        hidden[13] = 9;
        Assert.True(ShirtCodec.TryDecode(hidden, out ShirtCanvas? clean, out _));
        Assert.True(clean!.IsEmpty);
        Assert.Equal(0, clean.Pixels(ShirtCanvas.Front)[0]);
    }

    [Fact]
    public void Bytes_that_are_not_a_shirt_are_refused_with_the_reason_before_anything_is_made_of_them()
    {
        byte[] good = ShirtCodec.Encode(new ShirtCanvas(16));
        Assert.True(ShirtCodec.TryDecode(good, out _, out _));

        AssertRefused(null, "too short");
        AssertRefused(new byte[ShirtCodec.MaxBytes + 1], "more than");
        AssertRefused(Changed(good, 0, (byte)'X'), "not a shirt");
        AssertRefused(Changed(good, 7, 2), "version 2");
        AssertRefused(Changed(good, 8, 0), "a side of 0");
        AssertRefused(Changed(Changed(good, 8, 1), 9, 1), "a side of 257");
        AssertRefused(Changed(good, 10, 3), "3 sides");
        AssertRefused(good.Take(good.Length - 1).ToArray(), "cut short");
        AssertRefused(good.Concat(new byte[] { 0 }).ToArray(), "after the back");

        // Runs of 129 repeated pixels on a side of 256: the second goes past its end.
        var past = new List<byte>(good.Take(11));
        for (int i = 0; i < 3; i++)
        {
            past.Add(255);
            past.AddRange(new byte[] { 1, 2, 3, 4 });
        }

        AssertRefused(past.ToArray(), "past the side");
    }

    [Fact]
    public void The_map_puts_the_front_of_the_drawing_on_the_chest_the_back_on_the_back_and_nothing_on_the_sleeves()
    {
        ShirtMap map = Body(out float[] vertices, out float[] uv, out int[][] submeshes, out int[] bones, out string[] names);
        Assert.True(map.Usable, map.Problem);
        Assert.Equal(0, map.Submesh);
        Assert.NotEmpty(map.Texels);

        var drawing = new ShirtCanvas(64);
        drawing.Fill(ShirtCanvas.Front, 0, 0, Red);
        drawing.Fill(ShirtCanvas.Back, 0, 0, Blue);
        byte[] white = White(64, 64);
        var output = new byte[white.Length];
        map.Composite(white, drawing, output);

        Assert.Equal(Red, Texel(output, 64, 0.25f, 0.3f));
        Assert.Equal(Blue, Texel(output, 64, 0.75f, 0.3f));
        Assert.Equal(White32, Texel(output, 64, 0.25f, 0.8f));

        // Two pixels of bleed past the chest's edge where the texture is not used, none into the sleeve.
        Assert.Equal(Red, Texel(output, 64, 0.08f, 0.3f));
        Assert.Equal(White32, Texel(output, 64, 0.02f, 0.3f));
        Assert.Equal(White32, Texel(output, 64, 0.25f, 0.7f));
    }

    [Fact]
    public void Seen_from_the_front_the_left_of_the_drawing_is_on_the_persons_right_and_from_behind_on_their_left()
    {
        ShirtMap map = Body(out _, out _, out _, out _, out _);
        var drawing = new ShirtCanvas(64);
        drawing.BeginStroke(ShirtCanvas.Front);
        drawing.BeginStroke(ShirtCanvas.Back);
        for (int y = 0; y < 64; y++)
        {
            drawing.Stroke(ShirtCanvas.Front, 0f, y + 0.5f, 31f, y + 0.5f, 0.5f, Red);
            drawing.Stroke(ShirtCanvas.Back, 0f, y + 0.5f, 31f, y + 0.5f, 0.5f, Blue);
        }

        // A stripe near the top of the drawing is near the shoulders.
        for (int y = 8; y <= 13; y++)
        {
            drawing.Stroke(ShirtCanvas.Front, 0f, y + 0.5f, 63f, y + 0.5f, 0.5f, ShirtCanvas.Rgba(0, 255, 0, 255));
        }

        byte[] white = White(64, 64);
        var output = new byte[white.Length];
        map.Composite(white, drawing, output);

        // The chest's u 0.1 is at y +0.2, the person's right; the back's u 0.9 too.
        Assert.Equal(Red, Texel(output, 64, 0.14f, 0.3f));
        Assert.Equal(White32, Texel(output, 64, 0.36f, 0.3f));
        Assert.Equal(White32, Texel(output, 64, 0.86f, 0.3f));
        Assert.Equal(Blue, Texel(output, 64, 0.64f, 0.3f));
        Assert.Equal(ShirtCanvas.Rgba(0, 255, 0, 255), Texel(output, 64, 0.30f, 0.43f));
        Assert.Equal(Red, Texel(output, 64, 0.14f, 0.2f));
    }

    [Fact]
    public void Half_transparent_paint_mixes_with_the_shirt_and_the_map_says_where_the_shirt_is_on_the_drawing()
    {
        ShirtMap map = Body(out _, out _, out _, out _, out _);
        var drawing = new ShirtCanvas(64);
        drawing.Fill(ShirtCanvas.Front, 0, 0, ShirtCanvas.Rgba(0, 0, 0, 128));
        byte[] white = White(64, 64);
        var output = new byte[white.Length];
        map.Composite(white, drawing, output);
        Assert.Equal(ShirtCanvas.Rgba(127, 127, 127, 255), Texel(output, 64, 0.25f, 0.3f));

        // The torso is 0.4 m wide and 0.5 m tall: the square around it leaves a tenth of the drawing on each side.
        Assert.True(map.Covered[(32 * 64) + 32]);
        Assert.True(map.Covered[(64 * 64) + (32 * 64) + 32]);
        Assert.False(map.Covered[(32 * 64) + 2]);
        Assert.True(map.Covered[(32 * 64) + 8]);
    }

    [Fact]
    public void A_dress_whose_cloth_repeats_cannot_wear_a_drawing_and_a_body_without_a_torso_neither()
    {
        Body(out float[] vertices, out float[] uv, out int[][] submeshes, out int[] bones, out string[] names);
        float[] tiled = (float[])uv.Clone();
        tiled[0] = 3.2f;
        ShirtMap map = ShirtMap.Build(vertices, tiled, submeshes, bones, names, 64, 64, 64);
        Assert.False(map.Usable);
        Assert.Contains("repeats", map.Problem);

        var noTorso = new string[] { "knee_left", "knee_right", "shoulder_left" };
        Assert.False(ShirtMap.Build(vertices, uv, submeshes, bones, noTorso, 64, 64, 64).Usable);
        Assert.False(ShirtMap.Build(new float[0], new float[0], submeshes, new int[0], names, 64, 64, 64).Usable);
    }

    private static readonly uint White32 = ShirtCanvas.Rgba(255, 255, 255, 255);

    // A torso of two quads, a chest at x +0.1 and a back at x -0.1, from y -0.2 to 0.2 and z 1.0 to 1.5, and a sleeve
    // hanging from the shoulder. In the texture: the chest u 0.1–0.4, the back u 0.6–0.9 (v 0.1–0.5), the sleeve v 0.6–0.9.
    private static ShirtMap Body(out float[] vertices, out float[] uv, out int[][] submeshes, out int[] bones, out string[] names)
    {
        vertices = new float[]
        {
            0.1f, 0.2f, 1.0f, 0.1f, -0.2f, 1.0f, 0.1f, -0.2f, 1.5f, 0.1f, 0.2f, 1.5f,
            -0.1f, 0.2f, 1.0f, -0.1f, -0.2f, 1.0f, -0.1f, -0.2f, 1.5f, -0.1f, 0.2f, 1.5f,
            0f, -0.3f, 1.4f, 0f, -0.6f, 1.4f, 0f, -0.6f, 1.5f, 0f, -0.3f, 1.5f,
        };
        uv = new float[]
        {
            0.1f, 0.1f, 0.4f, 0.1f, 0.4f, 0.5f, 0.1f, 0.5f,
            0.9f, 0.1f, 0.6f, 0.1f, 0.6f, 0.5f, 0.9f, 0.5f,
            0.1f, 0.6f, 0.4f, 0.6f, 0.4f, 0.9f, 0.1f, 0.9f,
        };
        submeshes = new[] { new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 8, 9, 10, 8, 10, 11 }, new[] { 8, 9, 10 } };
        bones = new[] { 1, 1, 1, 1, 0, 1, 1, 0, 2, 2, 2, 2 };
        names = new[] { "pelvis", "spine_middle", "shoulder_left" };
        return ShirtMap.Build(vertices, uv, submeshes, bones, names, 64, 64, 64);
    }

    private static byte[] White(int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = 255;
        }

        return bytes;
    }

    private static uint Texel(byte[] rgba, int size, float u, float v)
    {
        int i = (((int)(v * size) * size) + (int)(u * size)) * 4;
        return ShirtCanvas.Rgba(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    private static byte[] Changed(byte[] bytes, int index, byte value)
    {
        var copy = (byte[])bytes.Clone();
        copy[index] = value;
        return copy;
    }

    private static void AssertRefused(byte[]? bytes, string reason)
    {
        Assert.False(ShirtCodec.TryDecode(bytes!, out ShirtCanvas? canvas, out string? problem));
        Assert.Null(canvas);
        Assert.Contains(reason, problem);
    }
}
