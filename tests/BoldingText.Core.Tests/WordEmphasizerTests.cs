using System.Globalization;
using BoldingText.Core.Formatting;

namespace BoldingText.Core.Tests;

public class WordEmphasizerTests
{
    /// <summary>Puts every emphasised part in square brackets, which makes expectations readable.</summary>
    private static string Mark(string text, int percent = EmphasisOptions.DefaultPercent)
    {
        var result = text;
        foreach (var word in WordEmphasizer.Analyze(text, new EmphasisOptions { Percent = percent }).Reverse())
        {
            result = result.Insert(word.Start + word.EmphasisLength, "]").Insert(word.Start, "[");
        }

        return result;
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(" \t\r\n", " \t\r\n")]
    [InlineData("I", "[I]")]
    [InlineData("to", "[t]o")]
    [InlineData("the", "[th]e")]
    [InlineData("Nobody hurries.", "[Nob]ody [hur]ries.")]
    [InlineData("(one) \"two\", three!", "([on]e) \"[tw]o\", [th]ree!")]
    [InlineData("line\r\nbreak", "[li]ne\r\n[br]eak")]
    [InlineData("no break", "[n]o [br]eak")]
    public void Emphasises_the_beginning_of_each_word(string text, string expected) =>
        Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("Äpfel", "[Äp]fel")]
    [InlineData("übermannshohe Größe", "[überma]nnshohe [Gr]öße")]
    [InlineData("Straßenbahnhaltestelle", "[Straßenba]hnhaltestelle")]
    [InlineData("»Schöne Grüße«, sagte Jörg.", "»[Sch]öne [Gr]üße«, [sa]gte [Jö]rg.")]
    [InlineData("„Öl“ – 5 € für Käthe", "„[Ö]l“ – 5 € [fü]r [Kä]the")]
    [InlineData("GRÖẞE", "[GR]ÖẞE")]
    public void Handles_German_text(string text, string expected) => Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("E-Mail-Adresse", "[E]-[Ma]il-[Adr]esse")]
    [InlineData("Haus‐ und Hof", "[Ha]us‐ [un]d [Ho]f")]
    [InlineData("Nord‑Süd", "[No]rd‑[Sü]d")]
    [InlineData("vor—nach", "[vo]r—[na]ch")]
    [InlineData("und/oder", "[un]d/[od]er")]
    [InlineData("snake_case", "[sn]ake_[ca]se")]
    public void Starts_a_new_word_after_hyphens_and_separators(string text, string expected) =>
        Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("don't", "[do]n't")]
    [InlineData("Wer’s", "[We]r’s")]
    [InlineData("L’été", "[L’é]té")]
    [InlineData("'quoted'", "'[quo]ted'")]
    [InlineData("rock 'n' roll", "[ro]ck '[n]' [ro]ll")]
    [InlineData("Hans' Hut", "[Ha]ns' [Hu]t")]
    [InlineData("a''b", "[a]''[b]")]
    public void Keeps_apostrophes_inside_words(string text, string expected) => Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("Cafés", "[Ca]fés")]
    [InlineData("été", "[ét]é")]
    [InlineData("über", "[üb]er")]
    [InlineData("z͑ͫ̓algo", "[z͑ͫ̓a]lgo")]
    public void Keeps_combining_marks_with_their_letter(string text, string expected) =>
        Assert.Equal(expected, Mark(text));

    [Fact]
    public void Composed_and_decomposed_text_look_the_same()
    {
        const string composed = "Übergrößenträger trägt Äpfel";
        var decomposed = composed.Normalize(System.Text.NormalizationForm.FormD);
        Assert.NotEqual(composed, decomposed);
        Assert.Equal(Mark(composed), Mark(decomposed).Normalize(System.Text.NormalizationForm.FormC));
    }

    [Theory]
    [InlineData("🙂", "🙂")]
    [InlineData("👩‍🚀 🇪🇺 👍🏽 1️⃣", "👩‍🚀 🇪🇺 👍🏽 1️⃣")]
    [InlineData("super🙂duper", "[su]per🙂[du]per")]
    [InlineData("🙂los", "🙂[lo]s")]
    public void Leaves_emoji_alone(string text, string expected) => Assert.Equal(expected, Mark(text));

    [Fact]
    public void Counts_letters_outside_the_basic_plane_once()
    {
        // Deseret letters take two UTF-16 units each.
        var word = Assert.Single(WordEmphasizer.Analyze("𐐔𐐯𐑅𐐨𐑉"));
        Assert.Equal(new EmphasizedWord(0, 10, 4), word);
    }

    [Theory]
    [InlineData("2026", "2026")]
    [InlineData("3.14 1,000.50 50%", "3.14 1,000.50 50%")]
    [InlineData("2nd 3D 10km", "2nd 3D 10km")]
    [InlineData("H2O MP3", "[H2]O [MP]3")]
    [InlineData("²x ½ Ⅳ", "²x ½ Ⅳ")]
    public void Leaves_words_that_start_with_a_digit_alone(string text, string expected) =>
        Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("https://example.com/some/path?q=word", "https://example.com/some/path?q=word")]
    [InlineData("(siehe https://example.com/a) weiter", "([si]ehe https://example.com/a) [wei]ter")]
    [InlineData("Link:https://example.com", "[Li]nk:https://example.com")]
    [InlineData("www.example.com oder WWW.EXAMPLE.COM", "www.example.com [od]er WWW.EXAMPLE.COM")]
    [InlineData("an hello@example.com schreiben", "[a]n hello@example.com [schr]eiben")]
    [InlineData("@name", "@[na]me")]
    [InlineData("://broken", "://[bro]ken")]
    public void Leaves_addresses_alone(string text, string expected) => Assert.Equal(expected, Mark(text));

    [Theory]
    [InlineData("Ελλάδα", "[Ελλ]άδα")]
    [InlineData("Москва", "[Мос]ква")]
    [InlineData("السلام", "السلام")]
    [InlineData("שלום", "שלום")]
    [InlineData("東京へ行く", "東京へ行く")]
    [InlineData("ภาษาไทย", "ภาษาไทย")]
    [InlineData("한국어", "한국어")]
    public void Emphasises_only_scripts_with_upper_and_lower_case(string text, string expected) =>
        Assert.Equal(expected, Mark(text));

    [Fact]
    public void Ignores_soft_hyphens_when_counting()
    {
        Assert.Equal("[Do­na]udampf", Mark("Do­naudampf"));
        Assert.Equal("[En]de­", Mark("Ende­"));
    }

    [Theory]
    [InlineData(10, "[Re]genwasser")]
    [InlineData(50, "[Regenw]asser")]
    [InlineData(90, "[Regenwasse]r")]
    [InlineData(100, "[Regenwasser]")]
    public void Length_is_adjustable(int percent, string expected) => Assert.Equal(expected, Mark("Regenwasser", percent));

    [Theory]
    [InlineData(-5, EmphasisOptions.MinimumPercent)]
    [InlineData(0, EmphasisOptions.MinimumPercent)]
    [InlineData(55, 55)]
    [InlineData(1000, EmphasisOptions.MaximumPercent)]
    public void Percent_is_clamped(int value, int expected) =>
        Assert.Equal(expected, new EmphasisOptions { Percent = value }.Percent);

    [Fact]
    public void Count_always_leaves_a_rest_below_100_percent()
    {
        for (var percent = EmphasisOptions.MinimumPercent; percent < EmphasisOptions.MaximumPercent; percent++)
        {
            var options = new EmphasisOptions { Percent = percent };
            Assert.Equal(1, options.CountFor(1));
            for (var length = 2; length < 60; length++)
            {
                Assert.InRange(options.CountFor(length), 1, length - 1);
            }
        }
    }

    [Theory]
    [InlineData("\uD83D")]
    [InlineData("ab\uD83Dcd")]
    [InlineData("\uDE00 word \uD83D")]
    [InlineData("́́")]
    [InlineData("\0￿‍")]
    public void Survives_malformed_text(string text) => AssertValidRanges(text, WordEmphasizer.Analyze(text));

    [Fact]
    public void Ranges_are_ordered_and_never_split_a_character()
    {
        string[] pieces =
        [
            "a", "Z", "ß", "ü", "ü", "é", "7", "-", "'", "’", ".", "@", "://", "www.", " ", "\n", "­",
            "🙂", "👩‍🚀", "🇪🇺", "𐐔", "́", "‍", "\uD83D", "\uDE00", "東", "ש", "1️⃣",
        ];
        var random = new Random(20240607);
        for (var run = 0; run < 5000; run++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 25)).Select(_ => pieces[random.Next(pieces.Length)]));
            AssertValidRanges(text, WordEmphasizer.Analyze(text, new EmphasisOptions { Percent = random.Next(10, 101) }));
        }
    }

    [Fact]
    public void Handles_a_huge_word_quickly()
    {
        var text = new string('a', 200_000) + "@" + new string('b', 200_000);
        Assert.Equal(2, WordEmphasizer.Analyze(text).Count);
    }

    private static void AssertValidRanges(string text, IReadOnlyList<EmphasizedWord> words)
    {
        var boundaries = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToHashSet();
        var previousEnd = 0;
        foreach (var word in words)
        {
            Assert.True(word.Start >= previousEnd);
            Assert.InRange(word.EmphasisLength, 1, word.Length);
            Assert.Contains(word.Start, boundaries);
            Assert.Contains(word.Start + word.EmphasisLength, boundaries);
            Assert.Contains(word.Start + word.Length, boundaries);
            previousEnd = word.Start + word.Length;
        }

        Assert.True(previousEnd <= text.Length);
    }
}
