# Architecture

| Project | Contents | Runs on |
| --- | --- | --- |
| `BoldingText.Core` | Word rules, reading rules, layout, change tracking | Any system |
| `BoldingText.App` | WPF app: UI Automation, Win32 calls, overlay window, test window | Windows |
| `BoldingText.Core.Tests` | Tests for the library | Any system |
| `BoldingText.StartTest` | Starts the built app and uses it from outside | Windows |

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

## Start test

`BoldingText.StartTest` runs in the build workflow after publishing. It starts the published exe on the desktop of the
runner and needs no test mode in the app: it finds the window through UI Automation, presses the real shortcut and
clicks the real check box.

It passes only if the window opens, the overlay lies on the text and lets clicks through, the picture changes when the
overlay goes off and changes back when it comes on, the text is bolder with the overlay, and the app closes with exit
code 0. Every step has a time limit, and so has the whole run. If the desktop allows no input or pictures, the test
fails instead of skipping those checks. The pictures and the log are kept as the artifact `start-test`.

## Known limits

- Selection and cursor are hidden where they lie under a redrawn word.
- Words that wrap inside, and lines cut off at the edge, are not emphasised.
- Reading takes several requests per word. Long pages in other programs will need fewer, larger requests.
- The start test covers the overlay on the test window at one scale. Moving, scrolling, editing, the password field and
  monitors with different scaling have no automated Windows test yet.
