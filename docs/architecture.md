# Architecture

| Project | Contents | Runs on |
| --- | --- | --- |
| `BoldingText.Core` | Word rules, reading rules, layout, change tracking | Any system |
| `BoldingText.App` | WPF app: UI Automation, Win32 calls, overlay window, test window | Windows |
| `BoldingText.Core.Tests` | Tests for the library | Any system |

Everything that can be decided without Windows lives in the library, so that it can be tested without a screen.
The name shown to users is set once, as `Product` in `Directory.Build.props`.

## From text to overlay

1. **Capture** (`TextCapture`, on a worker thread). Asks for `IsPassword` first and stops unless the answer is a clear
   "no". Then reads the visible lines, lets `WordEmphasizer` find the words, and asks for the rectangle of each word.
   The state is read again at the end; if anything moved meanwhile, the result is thrown away.
2. **Layout** (`OverlayLayout`). Converts physical pixels to the overlay's units. Bold text is wider, so each word is
   narrowed to its original width. If that would distort it too much, or the line is cut off at the edge, the original
   stays visible.
3. **Drawing** (`OverlayWindow`). Fills the area of each word with the background colour and draws the word on top.
   Everything between the words stays transparent.

`WordEmphasizer` returns positions and never changes the text. It works on user-perceived characters, so accents,
umlauts and emoji are never split.

## Staying in sync

`RefreshScheduler` follows one rule: better the original for a moment than emphasised words in the wrong place.

- **Moved:** the overlay moves along at once and is captured again when the window rests.
- **Resized, scrolled, edited:** the overlay clears at once and comes back after 50 ms without further changes.
- A result is shown only if nothing has changed since its capture started.

Changes arrive as window events and UI Automation events. Not every change raises one, so the state is also compared
every 75 ms while the overlay is on.

## Decisions

- **UI Automation never runs on the UI thread.** A request to a window of the same thread would wait for itself.
- **The overlay is owned by the target window.** Windows then keeps it directly above the target, below everything
  that covers the target, and minimises both together. Other programs' windows will need their own solution.
- **One rectangle per word** instead of measuring whole lines: slower, but the words stay in place even if the font
  is not matched exactly.
- **Types that carry screen text leave it out of `ToString()`**, and caught errors are not logged.
- **The shortcut avoids Ctrl+Alt**, which equals AltGr on many keyboard layouts.

## Known limits

- Selection and cursor are hidden where they lie under a redrawn word.
- Words that wrap inside, and lines cut off at the edge, are not emphasised.
- Reading takes several requests per word. Long pages in other programs will need fewer, larger requests.
- The Windows part has no automated tests yet.
