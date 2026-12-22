using System.Runtime.InteropServices;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Recognition;
using static BoldingText.App.Recognition.WindowsRuntime;

namespace BoldingText.App.Recognition;

/// <summary>
/// The text recognition that is part of Windows (Windows.Media.Ocr). It runs on this computer, without a network. It
/// needs a language pack; most installations have the one for the language of Windows. Use it on a worker thread.
/// </summary>
internal sealed class TextRecognizer : IDisposable
{
    /// <summary>More than this is not a slanted photo but text in another direction.</summary>
    private const double MaximumAngle = 2;

    private readonly Reference _engine;

    private TextRecognizer(Reference engine, int maximumSide, string language) =>
        (_engine, MaximumSide, Language) = (engine, maximumSide, language);

    /// <summary>The longest side of a picture it accepts.</summary>
    public int MaximumSide { get; }

    /// <summary>The tag of the language it uses, such as "en-US".</summary>
    public string Language { get; }

    /// <summary>
    /// Takes the languages of the user, or else any that is installed: most errors are in accents then, and only the
    /// number of letters matters. Null if there is none.
    /// </summary>
    public static TextRecognizer? TryCreate()
    {
        Initialize();

        // IOcrEngineStatics: 0 MaxImageDimension, 1 AvailableRecognizerLanguages, 3 TryCreateFromLanguage,
        // 4 TryCreateFromUserProfileLanguages.
        using var statics = GetFactory(
            "Windows.Media.Ocr.OcrEngine", new Guid("5bffa85a-3384-3540-9940-699120d428a8"));
        var engine = GetObject(statics, 4) ?? CreateFromAny(statics);
        if (engine is null)
        {
            return null;
        }

        // IOcrEngine: 0 RecognizeAsync, 1 RecognizerLanguage. ILanguage: 0 LanguageTag.
        using var language = GetObject(engine, 1);
        return new TextRecognizer(
            engine,
            (int)Math.Min(GetValue<uint>(statics, 0), 10000),
            language is null ? "unknown" : GetText(language, 0));
    }

    /// <summary>Waits for the result. Holds the words only as long as the caller does.</summary>
    /// <exception cref="TimeoutException">The time is over.</exception>
    public IReadOnlyList<RecognizedWord> Recognize(RecognitionPicture picture, ReadBudget budget)
    {
        Initialize();
        using var bitmap = CreateBitmap(picture.Pixels, picture.Width, picture.Height);
        using var operation = GetObject(_engine, 0, bitmap) ?? throw new InvalidOperationException();
        using var result = Wait(operation, budget);

        // IOcrResult: 0 Lines, 1 TextAngle (IReference, can be missing). IOcrLine: 0 Words.
        using (var angle = GetObject(result, 1))
        {
            if (angle is not null && Math.Abs(GetValue<double>(angle, 0)) > MaximumAngle)
            {
                return [];
            }
        }

        using var lines = GetObject(result, 0);
        var words = new List<RecognizedWord>();
        foreach (var line in lines is null ? [] : GetItems(lines))
        {
            using (line)
            using (var found = GetObject(line, 0))
            {
                foreach (var word in found is null ? [] : GetItems(found))
                {
                    using (word)
                    {
                        // IOcrWord: 0 BoundingRect, 1 Text.
                        var place = GetValue<FloatRect>(word, 0);
                        words.Add(new RecognizedWord(
                            GetText(word, 1),
                            picture.ToScreen(new PixelRect(place.X, place.Y, place.Width, place.Height))));
                    }
                }
            }
        }

        return words;
    }

    public void Dispose() => _engine.Dispose();

    private static Reference? CreateFromAny(Reference statics)
    {
        using var languages = GetObject(statics, 1);
        foreach (var language in languages is null ? [] : GetItems(languages))
        {
            using (language)
            {
                if (GetObject(statics, 3, language) is { } engine)
                {
                    return engine;
                }
            }
        }

        return null;
    }

    private static Reference Wait(Reference operation, ReadBudget budget)
    {
        const int started = 0;
        const int completed = 1;

        // IAsyncInfo: 1 Status, 2 ErrorCode, 3 Cancel, 4 Close. IAsyncOperation: 2 GetResults.
        using var info = As(operation, new Guid("00000036-0000-0000-c000-000000000046"));
        int status;
        try
        {
            // Asking is simpler than being called back, and the difference of a few milliseconds does not matter.
            while ((status = GetValue<int>(info, 1)) == started)
            {
                budget.Check();
                Thread.Sleep(5);
            }
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            Cancel(info);
            throw;
        }

        if (status != completed)
        {
            Marshal.ThrowExceptionForHR(GetValue<int>(info, 2));
            throw new InvalidOperationException();
        }

        return GetObject(operation, 2) ?? throw new InvalidOperationException();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FloatRect
    {
        public float X;
        public float Y;
        public float Width;
        public float Height;
    }
}
