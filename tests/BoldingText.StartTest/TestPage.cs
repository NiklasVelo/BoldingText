using System.IO;
using System.Text;

namespace BoldingText.StartTest;

/// <summary>Writes the files that the other programs open. They need no network.</summary>
internal static class TestPage
{
    /// <summary>The text file in Notepad: black text.</summary>
    public static IReadOnlyList<ExpectedColor> TextFileColors { get; } = [new("text", 0x000000, 0.005)];

    /// <summary>
    /// Parts of the web page from top to bottom, with the colours of the style sheet below. The last ones are drawn
    /// far down.
    /// </summary>
    public static IReadOnlyList<ExpectedColor> WebPageColors { get; } =
    [
        new("text", 0x1A1A1A, 0.002),
        new("dark paragraph", 0x202830, 0.02),
        new("end of the gradient", 0x7FB0FF, 0.001),
    ];

    private static readonly string[] Sentences =
    [
        "At five o'clock the harbour belongs to the gulls and the first boats come back.",
        "Nobody hurries while the crates are passed from hand to hand and counted twice.",
        "Zwischen Gleis sieben und der alten Halle liegt ein Garten, den kaum jemand kennt.",
        "She does not need the notebook, but it is easier to think with a pencil.",
        "Größere Pläne gibt es auch: Im Frühjahr soll ein Gewächshaus dazukommen.",
        "The only sounds are ropes, water and a radio somewhere below deck.",
    ];

    /// <summary>A few lines for a small window.</summary>
    public static string ShortText { get; } = string.Join(Environment.NewLine, Sentences.Select(text => text[..40]));

    /// <summary>Several sentences in one paragraph.</summary>
    public static string GetParagraph(int first, int count) =>
        string.Join(' ', Enumerable.Range(first, count).Select(i => Sentences[i % Sentences.Length]));

    public static string WriteTextFile(string folder)
    {
        var path = Path.Combine(folder, "harbour.txt");

        // In no fixed order, but always the same. If they took turns, scrolling by as many lines as there are sentences would
        // lead to the same picture, and nobody could tell whether the emphasis has moved along.
        var random = new Random(1);
        File.WriteAllLines(path, Enumerable.Range(0, 400).Select(_ => Sentences[random.Next(Sentences.Length)]), new UTF8Encoding(true));
        return path;
    }

    public static string WriteWebPage(string folder)
    {
        var rest = string.Concat(Enumerable.Range(0, 600).Select(i => $"<p>{GetParagraph(i, 5)}</p>\n"));
        var path = Path.Combine(folder, "harbour.html");
        File.WriteAllText(path, $$"""
            <!DOCTYPE html>
            <html lang="en" translate="no">
            <head>
            <meta charset="utf-8">
            <!-- Otherwise a browser in another language covers the page with an offer to translate it. -->
            <meta name="google" content="notranslate">
            <title>The harbour</title>
            <style>
              body { font: 16px/1.5 "Segoe UI", sans-serif; background: #ffffff; color: #1a1a1a; margin: 16px 24px; }
              h1 { font-size: 24px; margin: 0 0 8px; }
              p { margin: 0 0 10px; }
              #serif { font-family: Georgia, serif; }
              #dark { background: #202830; color: #e6e6e6; padding: 8px; }
              #gradient { background: linear-gradient(90deg, #ffffff, #7fb0ff); padding: 8px; }
              form { margin: 0 0 10px; }
              input { font: inherit; width: 220px; }
            </style>
            </head>
            <body>
            <h1>The harbour before sunrise</h1>
            <p id="plain">{{GetParagraph(0, 4)}}</p>
            <p id="serif">{{GetParagraph(3, 3)}} A <a href="#end">link inside</a> and <em>some words</em> too.</p>
            <p id="dark">{{GetParagraph(1, 2)}}</p>
            <p id="gradient">{{GetParagraph(5, 1)}}</p>
            <form>
              <label for="user">User name</label> <input id="user" value="Jane Example">
              <span id="counter">0</span>
            </form>
            {{rest}}
            <p id="end">The end.</p>
            <script>
              // As if more text had been loaded: one paragraph gets other words, and a new one pushes the rest down.
              document.addEventListener("keydown", event => {
                // A number that changes ten times a second for three seconds, away from the text.
                if (event.key === "c") {
                  let count = 100;
                  const timer = setInterval(() => {
                    document.getElementById("counter").textContent = ++count;
                    if (count >= 130) { clearInterval(timer); }
                  }, 100);
                }
                if (event.key === "n") {
                  const plain = document.getElementById("plain");
                  plain.textContent = "{{GetParagraph(4, 4)}}";
                  const added = document.createElement("p");
                  added.textContent = "{{GetParagraph(2, 2)}}";
                  plain.after(added);
                }
              });
            </script>
            </body>
            </html>
            """);
        return path;
    }
}
