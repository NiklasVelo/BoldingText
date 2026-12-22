using System.Windows;
using BoldingText.App.Automation;
using BoldingText.App.Overlay;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Recognition;
using BoldingText.Core.Settings;

namespace BoldingText.App.Recognition;

/// <summary>
/// Recognises the text in pictures of all windows, one after the other: it keeps several processors busy. The window in
/// front comes first.
/// </summary>
internal sealed class RecognitionService : IDisposable
{
    private readonly AutomationWorker _worker = new();
    private TextRecognizer? _recognizer;
    private bool _wasCreated;

    /// <summary>False if Windows has no language pack for it. Null until that is known.</summary>
    public bool? IsAvailable { get; private set; }

    /// <summary>Finds and emphasises the words in a picture. Null if text cannot be recognised on this computer.</summary>
    /// <param name="picture">The part of the window to look at, without any overlay.</param>
    /// <param name="covered">What other windows cover.</param>
    /// <param name="settings">Length and weight.</param>
    /// <param name="budget">Limits the time.</param>
    /// <param name="times">For the report.</param>
    /// <param name="isFront">Whether it is the window in front.</param>
    public Task<RecognizedScene?> RecognizeAsync(
        ScreenImage picture,
        IReadOnlyList<PixelRect> covered,
        AppSettings settings,
        ReadBudget budget,
        RequestTimes times,
        bool isFront) =>
        _worker.RunAsync(
            () =>
            {
                budget.Check();
                if (!_wasCreated)
                {
                    _wasCreated = true;
                    _recognizer = times.Measure("start of text recognition", TextRecognizer.TryCreate);
                    IsAvailable = _recognizer is not null;
                }

                if (_recognizer is null)
                {
                    return null;
                }

                var words = times.Measure("text recognition", () => _recognizer.Recognize(
                    RecognitionPicture.Create(picture, covered, _recognizer.MaximumSide), budget));
                var scene = times.Measure("matching", () => RecognizedLayout.Arrange(
                    words, picture, covered, settings.Emphasis, settings.Weight));
                times.Measure("drawing", () =>
                {
                    new PageRenderer(FontWeight.FromOpenTypeWeight(settings.Weight)).Draw(scene.Words);
                    return true;
                });
                return scene;
            },
            isFront);

    public void Dispose()
    {
        _ = _worker.RunAsync(() =>
        {
            _recognizer?.Dispose();
            return true;
        });
        _worker.Dispose();
    }
}
