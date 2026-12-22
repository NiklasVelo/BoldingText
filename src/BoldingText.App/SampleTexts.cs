namespace BoldingText.App;

internal static class SampleTexts
{
    private const string English = """
        The harbour before sunrise

        At five o'clock the harbour belongs to the gulls. The first boats come back while the street lamps are still on, and the only sounds are ropes, water and a radio somewhere below deck. Nobody hurries. Crates are passed from hand to hand, counted twice and stacked along the wall.

        By seven the light has changed. A woman with a well-worn notebook walks from boat to boat, asks the same three questions and writes down the answers. She doesn't need the notebook, she says; it's just easier to think with a pencil in her hand.
        """;

    private const string German = """
        Der Garten hinter dem Bahnhof

        Zwischen Gleis 7 und der alten Güterhalle liegt ein Garten, den kaum jemand kennt. Früher standen hier Kohlewagen, heute wachsen Äpfel, Kürbisse und übermannshohe Sonnenblumen. Die Straßenbahn fährt so dicht vorbei, dass die Blätter zittern.

        Jörg gießt die Beete meistens früh am Morgen. »Wer’s eilig hat, ist hier falsch«, sagt er und zeigt auf die selbst gebaute Regenwasser-Anlage. Größere Pläne gibt es auch: Im nächsten Frühjahr soll ein Gewächshaus dazukommen.
        """;

    private const string Special = """
        Special cases

        Numbers such as 2026, 3.14 or 50 % stay as they are, and so do https://example.com/a/long/path and hello@example.com. Emoji 🙂 👩‍🚀 🇪🇺 and accents (café, naïve, São Paulo, Dvořák) must not break anything. E-Mail-Adresse, Straßenbahnhaltestellenschild, L’Haÿ-les-Roses, Ελλάδα, Москва.
        """;

    /// <summary>Repeated so that there is enough to scroll.</summary>
    public static string All { get; } = string.Join(
        Environment.NewLine + Environment.NewLine,
        new[] { English, German, Special, English, German }.Select(text => text.ReplaceLineEndings()));
}
