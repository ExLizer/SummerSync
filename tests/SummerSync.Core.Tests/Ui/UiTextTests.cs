using System.Collections.Generic;
using SummerSync.Core.Ui;

namespace SummerSync.Core.Tests.Ui;

public class UiTextTests
{
    [Fact]
    public void Sizes_follow_the_screen_height_within_bounds()
    {
        Assert.Equal(1f, UiScale.Unit(1080));
        Assert.Equal(UiScale.SmallestUnit, UiScale.Unit(480));
        Assert.Equal(UiScale.LargestUnit, UiScale.Unit(4320));

        // At 1080 lines each role has its own size; at 2160, twice; on a small screen, never under the smallest.
        Assert.Equal(22, UiScale.Pixels(UiRole.Body, 1080));
        Assert.Equal(44, UiScale.Pixels(UiRole.Body, 2160));
        Assert.Equal(15, UiScale.Pixels(UiRole.Body, 720));
        Assert.Equal(14, UiScale.Pixels(UiRole.Body, 600));
        Assert.Equal(32, UiScale.Pixels(UiRole.Title, 1080));
        Assert.True(UiScale.Pixels(UiRole.Title, 1080) > UiScale.Pixels(UiRole.Heading, 1080));
        Assert.True(UiScale.Pixels(UiRole.Body, 1080) > UiScale.Pixels(UiRole.Small, 1080));
        foreach (UiRole role in System.Enum.GetValues(typeof(UiRole)))
        {
            Assert.True(UiScale.Pixels(role, 400) >= 12, role.ToString());
            Assert.True(UiScale.Row(role, 1080) > UiScale.Pixels(role, 1080), role.ToString());
        }

        Assert.Equal(16f, UiScale.Space(16f, 1080));
        Assert.Equal(11f, UiScale.Space(16f, 720));
        Assert.Equal(1f, UiScale.Space(0.2f, 1080));
        Assert.Equal(0f, UiScale.Space(0f, 1080));
        Assert.Equal(2, UiScale.Frame(1080));
        Assert.Equal(1, UiScale.Frame(600));
        Assert.Equal(4, UiScale.Frame(2160));
    }

    [Fact]
    public void Capitals_are_plain_ASCII_with_the_accents_said_apart()
    {
        var marks = new List<CapsMarkAt>();
        Assert.Equal("POLICIA", CapsText.Fold("Policía", marks));
        Assert.Equal(new[] { new CapsMarkAt(5, CapsMark.Acute) }, marks);

        Assert.Equal("DUENO DEL VEHICULO", CapsText.Fold("Dueño del vehículo", marks));
        Assert.Equal(new[] { new CapsMarkAt(3, CapsMark.Tilde), new CapsMarkAt(13, CapsMark.Acute) }, marks);

        // ¿ and ¡ stay as ? and !, to be drawn upside down; without marks they are left out, and so are the accents.
        Assert.Equal("?DEJA REVISAR EL VEHICULO? [F] SI", CapsText.Fold("¿Deja revisar el vehículo? [F] Sí", marks));
        Assert.Equal(new[] { new CapsMarkAt(0, CapsMark.InvertedQuestion), new CapsMarkAt(20, CapsMark.Acute), new CapsMarkAt(32, CapsMark.Acute) }, marks);
        Assert.Equal("DEJA REVISAR EL VEHICULO? [F] SI", CapsText.Fold("¿Deja revisar el vehículo? [F] Sí", null));
        Assert.Equal("!ALTO!", CapsText.Fold("¡Alto!", marks));
        Assert.Equal(new[] { new CapsMarkAt(0, CapsMark.InvertedExclamation) }, marks);

        // Letters that are two, and the marks after them where they land.
        Assert.Equal("STRASSE", CapsText.Fold("Straße", marks));
        Assert.Empty(marks);
        Assert.Equal("AEOEU", CapsText.Fold("ÆŒü", marks));
        Assert.Equal(new[] { new CapsMarkAt(4, CapsMark.Diaeresis) }, marks);
        Assert.Equal("ANGSTROM PERAJARVI", CapsText.Fold("Ångström Peräjärvi", marks));
        Assert.Equal(new[] { new CapsMarkAt(0, CapsMark.Ring), new CapsMarkAt(6, CapsMark.Diaeresis), new CapsMarkAt(12, CapsMark.Diaeresis), new CapsMarkAt(14, CapsMark.Diaeresis) }, marks);

        // Signs as near as ASCII goes, and what has no near letter as a question mark.
        Assert.Equal("A-B \"C\" 'D'... X", CapsText.Fold("a–b «c» ‘d’… ×", marks));
        Assert.Equal("?", CapsText.Fold("Ж", marks));

        // Plain capitals come back as they are: the same string, nothing to fold.
        const string plain = "ON DUTY 3:21";
        Assert.Same(plain, CapsText.Fold(plain, marks));
        Assert.False(CapsText.NeedsFolding(plain));
        Assert.True(CapsText.NeedsFolding("On duty"));
        Assert.True(CapsText.NeedsFolding("POLICÍA"));
        Assert.Equal(string.Empty, CapsText.Fold(null, marks));
    }

    [Fact]
    public void Key_lines_come_apart_in_keys_words_gaps_and_lines()
    {
        var runs = new List<PromptRun>();
        PromptText.Parse("[F] Lab kit: set it up   hold F: to the inventory", runs);
        Assert.Equal(
            new[]
            {
                new PromptRun(PromptRunKind.Key, "F"),
                new PromptRun(PromptRunKind.Text, "Lab kit: set it up"),
                new PromptRun(PromptRunKind.Gap, string.Empty),
                new PromptRun(PromptRunKind.Text, "hold F: to the inventory"),
            },
            runs);

        PromptText.Parse("POLICE FINE: 150.00 mk for speeding\n[F] Pay     [Backspace] Do not pay (you will be wanted)     (52 s)", runs);
        Assert.Equal(
            new[]
            {
                new PromptRun(PromptRunKind.Text, "POLICE FINE: 150.00 mk for speeding"),
                new PromptRun(PromptRunKind.Break, string.Empty),
                new PromptRun(PromptRunKind.Key, "F"),
                new PromptRun(PromptRunKind.Text, "Pay"),
                new PromptRun(PromptRunKind.Gap, string.Empty),
                new PromptRun(PromptRunKind.Key, "Backspace"),
                new PromptRun(PromptRunKind.Text, "Do not pay (you will be wanted)"),
                new PromptRun(PromptRunKind.Gap, string.Empty),
                new PromptRun(PromptRunKind.Text, "(52 s)"),
            },
            runs);

        // Brackets that are not a short key name are words; nothing is lost.
        PromptText.Parse("Seize [the plant of Edu, quality 55]", runs);
        Assert.Equal(new[] { new PromptRun(PromptRunKind.Text, "Seize [the plant of Edu, quality 55]") }, runs);
        PromptText.Parse("[ F ] x []", runs);
        Assert.Equal(new[] { new PromptRun(PromptRunKind.Text, "[ F ] x []") }, runs);
        PromptText.Parse(string.Empty, runs);
        Assert.Empty(runs);
        PromptText.Parse("   ", runs);
        Assert.Empty(runs);
    }
}
