using System.Collections.Generic;
using SummerSync.Core.Ui;

namespace SummerSync.Core.Tests.Ui;

public class TextWrapTests
{
    // A font for the tests: each letter 10 wide, a space 5, a few letters wider or narrower, as a real one.
    private static float Advance(char c)
    {
        switch (c)
        {
            case ' ': return 5f;
            case 'W':
            case 'M': return 15f;
            case 'i':
            case 'l':
            case '.': return 4f;
            default: return 10f;
        }
    }

    private static readonly System.Func<char, float> Font = Advance;

    private static List<string> Lines(string text, float width)
    {
        var lines = new List<TextLine>();
        TextWrap.Wrap(text, width, Font, lines);
        var words = new List<string>();
        foreach (TextLine line in lines)
        {
            words.Add((text ?? string.Empty).Substring(line.Start, line.Length));
            Assert.Equal(TextWrap.Width(text, line.Start, line.Length, Font), line.Width);
        }

        return words;
    }

    [Fact]
    public void A_text_is_as_wide_as_its_letters_advances()
    {
        Assert.Equal(0f, TextWrap.Width(string.Empty, Font));
        Assert.Equal(0f, TextWrap.Width((string)null!, Font));
        Assert.Equal(30f, TextWrap.Width("abc", Font));
        Assert.Equal(60f, TextWrap.Width("Edu Wa", Font));
        Assert.Equal(30f, TextWrap.Width("li.lie", Font));

        // Part of a text; a line break counts nothing; past the end is cut.
        Assert.Equal(20f, TextWrap.Width("Shulius", 1, 2, Font));
        Assert.Equal(20f, TextWrap.Width("a\r\nb", Font));
        Assert.Equal(10f, TextWrap.Width("abc", 2, 10, Font));
        Assert.Equal(0f, TextWrap.Width("abc", 1, 0, Font));

        // Spanish letters are letters: "Peräjärvi", "¿Pagar?", "Señal" each as wide as its advances say.
        Assert.Equal(44f, TextWrap.Width("Señal", Font));
        Assert.Equal(70f, TextWrap.Width("¿Pagar?", Font));
    }

    [Fact]
    public void A_line_too_long_for_its_box_draws_smaller_down_to_the_least()
    {
        // It fits: its size.
        Assert.Equal(22, TextWrap.Fit(22, 180f, 200f));
        Assert.Equal(22, TextWrap.Fit(22, 200f, 200f));

        // A little too long: as much smaller as it needs (22 * 200 / 220 = 20).
        Assert.Equal(20, TextWrap.Fit(22, 220f, 200f));

        // Far too long: never under the least (62 % of 22 is 14), and from there it runs over.
        Assert.Equal(14, TextWrap.Fit(22, 1000f, 200f));
        Assert.Equal(11, TextWrap.Fit(22, 1000f, 200f, 0.5f));

        // No box, no size, nothing to draw: the size stays.
        Assert.Equal(22, TextWrap.Fit(22, 500f, 0f));
        Assert.Equal(22, TextWrap.Fit(22, 0f, 100f));
        Assert.Equal(0, TextWrap.Fit(0, 500f, 100f));

        // Never bigger than asked.
        Assert.True(TextWrap.Fit(30, 301f, 300f) <= 30);
    }

    [Fact]
    public void Words_wrap_at_the_spaces_within_the_width()
    {
        // "Edu" 30, " paga" 45: 75 fit in 80; " a" would make 90, so "a" starts the next line, and " Shulius" (63) fits after it.
        Assert.Equal(new[] { "Edu paga", "a Shulius" }, Lines("Edu paga a Shulius", 80f));

        // Exactly the width fits.
        Assert.Equal(new[] { "Edu paga" }, Lines("Edu paga", 75f));
        Assert.Equal(new[] { "Edu", "paga" }, Lines("Edu paga", 74f));

        // The spaces that broke a line are not part of either; spaces inside a line stay as they are.
        Assert.Equal(new[] { "uno", "dos" }, Lines("  uno     dos  ", 40f));
        Assert.Equal(new[] { "uno  dos" }, Lines("uno  dos", 200f));
    }

    [Fact]
    public void Line_breaks_always_break_and_empty_lines_stay()
    {
        Assert.Equal(new[] { "Multa", string.Empty, "Pagar" }, Lines("Multa\n\nPagar", 500f));
        Assert.Equal(new[] { "Multa", "Pagar" }, Lines("Multa\r\nPagar", 500f));
        Assert.Equal(new[] { "Multa", string.Empty }, Lines("Multa\n", 500f));

        // Without a width only the breaks break.
        Assert.Equal(new[] { "un texto muy largo", "y otro" }, Lines("un texto muy largo\ny otro", 0f));

        // Nothing is one empty line.
        Assert.Equal(new[] { string.Empty }, Lines(string.Empty, 100f));
        Assert.Equal(new[] { string.Empty }, Lines(null!, 100f));
    }

    [Fact]
    public void A_word_wider_than_a_line_breaks_between_its_letters()
    {
        // "abcdefghij" (94: the i is narrow) in lines of 35: "abc", "def", then "ghij" (34) starts the line the words after go on
        // with, but " de" does not fit after it.
        Assert.Equal(new[] { "abc", "def", "ghij", "de", "Edu" }, Lines("abcdefghij de Edu", 35f));

        // Narrower than one letter: one letter a line, never none.
        Assert.Equal(new[] { "a", "b", "c" }, Lines("abc", 3f));
    }

    [Fact]
    public void A_wrapped_text_has_every_word_once_and_no_line_wider_than_the_width()
    {
        const string text = "¿Querés pagarle a Edu 120,00 mk por las dos cajas sorpresa? Shulius espera en el quiosco de Peräjärvi.";
        // The longest word ("sorpresa?") is 90 wide: from 95 on, no word is broken.
        foreach (float width in new[] { 95f, 150f, 333f, 1000f })
        {
            var lines = new List<TextLine>();
            int count = TextWrap.Wrap(text, width, Font, lines);
            Assert.Equal(lines.Count, count);
            var joined = new List<string>();
            foreach (TextLine line in lines)
            {
                Assert.True(line.Width <= width, width + ": " + text.Substring(line.Start, line.Length));
                joined.Add(text.Substring(line.Start, line.Length));
            }

            Assert.Equal(text, string.Join(" ", joined.ToArray()));
        }
    }

    [Fact]
    public void Capitals_are_measured_as_the_plain_letters_they_draw()
    {
        Assert.Equal("A", CapsText.Letters('á'));
        Assert.Equal("A", CapsText.Letters('a'));
        Assert.Equal("N", CapsText.Letters('ñ'));
        Assert.Equal("?", CapsText.Letters('¿'));
        Assert.Equal("!", CapsText.Letters('¡'));
        Assert.Equal("SS", CapsText.Letters('ß'));
        Assert.Equal(" ", CapsText.Letters(' '));
        Assert.Same(CapsText.Letters('E'), CapsText.Letters('e'));

        // As wide, letter by letter, as the folded text.
        const string text = "¿Señal de Peräjärvi?";
        float byLetter = 0f;
        foreach (char c in text)
        {
            byLetter += TextWrap.Width(CapsText.Letters(c), Font);
        }

        Assert.Equal(TextWrap.Width(CapsText.Fold(text, new List<CapsMarkAt>()), Font), byLetter);
    }
}
