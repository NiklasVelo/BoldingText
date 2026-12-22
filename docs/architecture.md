# Architecture

| Project | Contents | Runs on |
| --- | --- | --- |
| `BoldingText.Core` | Word rules, reading rules, finding words in a picture, layout, change tracking | Any system |
| `BoldingText.App` | WPF app: UI Automation, Win32 calls, overlay window, settings, sample text | Windows |
| `BoldingText.Core.Tests` | Tests for the library | Any system |
| `BoldingText.StartTest` | Starts the built app and uses it from outside | Windows |
| `BoldingText.Pack` | Makes the ZIP for a release and compares two builds | Any system |

Everything that can be decided without Windows lives in the library, so that it can be tested without a screen.
Text recognition, the selected area and partly covered lines have a page of their own:
[text-recognition.md](text-recognition.md).
The name shown to users and the version are set once, as `Product` and `Version` in `Directory.Build.props`.

## The app around it

`App` owns everything and runs until "Quit": the settings window, the symbol in the notification area (`TrayIcon`), the
shortcut (`GlobalHotkey`) and the `EffectController`. A second start only shows the settings of the first.

- **Settings** (`AppSettings`, `SettingsFile`). A small JSON file in the user's profile. Every value is checked on its
  own; what is missing or wrong gets its default. Saving writes a second file first and then replaces the old one.
- **Shortcut.** Always two modifiers and one key, so that it cannot take Ctrl+C away from other programs. The keys are
  chosen from lists instead of pressed: a shortcut that another program has registered never reaches this window. The new
  one is registered before the old one is given up.
- **Windows Forms** is used for the symbol alone. It is part of the same runtime as WPF, not a package.

There are two paths. The app's own **sample window** has a known look and serves for trying out settings
(`OverlayController`). Windows of **other programs** are handled by `PageOverlay`. Both share the word rules, the overlay
window and the scheduler.

## Other programs: from text to overlay

`EffectController` gets the shortcut and starts or ends a `PageOverlay` for the window in front. While switched on, it
moves on when another window comes to the front (`FollowDecision`), but not for the app's own windows, the taskbar, the
start menu or a dialog of the emphasised window. If the user asked for a window without text, and text recognition does not help either, it says so and switches off;
if it only followed there, it keeps looking quietly.

1. **Find** (`PageFinder`, `TargetChooser`). Looks for a document whose text can be read with positions: the one around
   the keyboard focus, or the first in the window. Input fields count only if there is no document, so that a browser's
   address bar never wins over the page. Browsers prepare their pages only when a program first asks, so the search is
   repeated for a few seconds before a message appears.
2. **Read** (`PageReader`, `UiaPage`). Asks for `IsPassword` first, also for the fields inside the page. Text that touches
   a field without a clear "no" is left out *before* it is asked for. Per line, there is one request for the place and
   one for the text. Fonts are asked for all lines at once and split up only where they differ (`LookResolver`).
   - **Browsers based on Chromium** are asked for the elements in view, level by level (`VisibleTextWalk`). Whatever lies
     outside the view is not opened, and neither is anything that could be a password. Each text found is then split
     into its lines. The browser also reports the end of the line before, one pixel wide, and nothing for lines out of
     view; `LinePlace` tells such remnants from lines.
   - **Other programs** are asked for their visible text ranges and, with one request, for all fields.
3. **Take a picture** (`ScreenCapture`). Copies the text area of the screen into memory while the overlay is empty. Areas
   of password fields are erased from the copy. If anything moved since the reading, everything is thrown away.
4. **Match** (`PageLayout`, `FontMatcher`, `TextColors`). Looks for each word in the picture. It must begin and end where
   the font says, be as high as expected and have gaps on both sides. Background and text colour come from the pixels; a
   reported colour is used only if the pixels agree. The font size is measured on each line, and most lines have to
   agree; a browser can report the text of a whole paragraph with the place of the only line in view. **Whatever does not fit keeps its original look.**
   Bold text is wider and is narrowed to the width of the original. Where that would distort it too much, the emphasis is
   shortened until it fits (`EmphasisFitter`), so that more length or weight never leads to fewer emphasised words.
5. **Draw** (`PageRenderer`). Fills the area of each word with its background colour and draws the word on top. This also
   happens on the worker; the UI thread only shows the finished drawing.

Matching in a picture replaces the four or more requests per word that the test window needs. It also proves that font,
size and place are right, which programs report unreliably.

## Other programs: staying in place

- **Order.** The overlay has no owner. If it belonged to a window of another program, Windows would join the input of
  both, and one hanging program would block the other. Instead, `Stacking` checks every 15 ms that no visible window lies
  between the target and the overlay, and `PlaceAbove` corrects it.
- **Moving, minimising, closing** are followed in the same step, moves also through window events.
- **Scrolling.** A quick check every 75 ms asks for the place of a few lines, without reading text.
- **Typing and loading.** Three things show that the content has changed, and any of them hides the overlay:
  - Window events and UI Automation events of the program (`ContentEventWatcher`). They do not say whether the visible
    text has changed, so they only bring the next check forward.
  - The text check compares just the lines that are emphasised, at least every 600 ms (`PageReader.CheckLines`). An input
    field is asked again whether it has become a password field.
  - The full check reads everything in view again, every 3 to 10 s. It finds text that was added elsewhere. Classic edit
    controls cannot read single lines again, so for them it takes the place of the text check.

  After such a change, the overlay returns when nothing has happened for 300 ms, or after 1.5 s in a window that never
  rests.
- **At rest.** Without input for 1.5 s and without changes, the checks for scrolling become rare (`Attention`). All checks
  pause longer if the program is slow (`CheckPacing`), so that they take only a small share of its time.
- **Another page in the same window** is noticed by the window title and by asking for the first page again.
- **Uncovered text.** Words below another window are left out, but not the rest of their line; when that window goes away, they are added.
- **Time limits.** Reading stops after 2 s. If a single request does not return, the overlay disappears after 3 s. Each
  `PageOverlay` has a thread of its own (`AutomationWorker`), so a hanging program holds up nothing else.

## Test window: from text to overlay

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

## Test window: staying in sync

`RefreshScheduler` follows one rule: better the original for a moment than emphasised words in the wrong place.

- **Moved:** the overlay moves along at once and is captured again when the window rests.
- **Resized, scrolled, edited:** the overlay clears at once and comes back after 50 ms without further changes.
- A result is shown only if nothing has changed since its capture started.

Changes arrive as window events and UI Automation events. Not every change raises one, so the state is also compared
every 75 ms while the overlay is on.

## Decisions

- **UI Automation never runs on the UI thread.** A request to a window of the same thread would wait for itself.
- **Above the test window, the overlay is owned by it.** Windows then keeps it in place and minimises both together. For
  other programs see above.
- **The test window asks for one rectangle per word**, other programs for one per line: every request to another process
  takes time.
- **Chromium is never asked for its visible text ranges** (`GetVisibleRanges`). For every line of the whole page it adds
  up the text from the beginning to find the place of the line. This takes ten seconds for a page of 600 paragraphs, at
  every call, and the browser stands still meanwhile. The start test measures it at the very end, to show whether this
  is still so.
- **The text cursor is left out of the picture** where the program tells its place. It is as high as the line and would
  make the word behind it look too high.
- **Text ranges of classic edit controls are never moved or expanded.** .NET answers for these controls itself, and that
  code brings the control to the front with every such request. `UiaPage` reads their visible text once and asks only for
  positions in it. The start test must keep to this too.
- **Types that carry screen text leave it out of `ToString()`**, and caught errors are not logged.
- **The shortcut avoids Ctrl+Alt**, which equals AltGr on many keyboard layouts.

## Start test

`BoldingText.StartTest` runs in the build workflow after publishing. It starts the published exe on the desktop of the
runner and needs no test mode in the app: it presses the real shortcut and compares pictures of the screen. It has these
parts, and all of them run even if one fails:

- **Test window:** the settings open the sample text, the overlay lies on the text and lets clicks through, and the text is bolder with it than without.
- **Settings:** a shortcut that the test holds itself is refused and the old one stays; a free one works at once and is in the
  file. The app starts with a broken settings file.
- **Messages:** a window with only a password field, a window without text and a window that does not say what it shows
  each lead to the right message.
- **Text recognition** and **silent window:** see [text-recognition.md](text-recognition.md#start-test).
- **Notepad** and **Edge** with a local text file and a local web page, without network:
  - at least 60 percent of the visible words are emphasised, and the text is bolder;
  - the overlay takes no focus and lets clicks through;
  - it follows moving and resizing, stays below a window that covers the text, hides when minimised, and fits again after
    scrolling;
  - of lines that are half covered, the other half is emphasised, and no pixel of the covering window changes;
  - with a selected area, only the text in it is emphasised, and without it all is as before;
  - each longer emphasis makes the text bolder, no length or weight leads to fewer emphasised words than 40 percent, and
    the way back leads to the same picture;
  - the emphasis moves on to another window and back;
  - after typing a line, or after the page has replaced and added a paragraph, old text is gone within 1.5 s, and the
    overlay looks the same as after switching it off and on;
  - the processor time at rest is measured, without a limit;
  - the app answers while it waits for the program;
  - the overlay goes away when the window closes, and the app goes on.
- **Only in Edge:** a second font and light text on dark are emphasised; text on a gradient and the password field do not
  change by a single pixel.
- **Closing:** without its window the app goes on, a second start shows the settings again, and "Quit" ends it with exit
  code 0.

Lines cut off at the edge of the page are not counted: nobody can read them there, and they stay as they are on purpose.
Within Notepad and Edge, a failed step does not keep the later ones from running, but the part has failed in any case.
The first picture, without the overlay, counts only once the colours of the content are in it: a window whose content is
not drawn yet is just as steady. Later the overlay is switched off once more, and the window has to look as in that
picture. Pictures show only what the window draws itself: its rectangle also includes invisible borders, through which the windows
behind it can be seen.

Every step has a time limit, and so has the whole run. Nothing is skipped silently: if a program is missing, its part
fails with a message that starts with `GAP`. If the computer lacks only a language pack, the part is reported as `NOT RUN`
with the reason, as a warning and never as passed. Pictures, times and what the programs report about their text (never the text
itself) are kept as the artifact `start-test`.

A second step reads the log and shows the result of each part, the cause of a failure and the measurements as annotations
on the page of the run, which needs no login (`LogReport`). It works from the log alone, so it also reports parts that
crashed, ran out of time or never started.

The app itself tells how its last capture went: the chosen element, the time per kind of request, the windows that cover
the text (class, program and place, never the title), how each font was chosen or why it was rejected, and the first word
it did not find. This is the help text of its
status line, so the start test can read it without a test mode.

## Known limits

- See the README for what keeps its original look.
- Selection and cursor are hidden where they lie under a redrawn word; a change of the selection alone is not noticed.
- Two browser tabs with the same title and a page that does not say it is hidden are told apart only by the full check.
- On web pages, an element that lies outside its parent is missed if the parent is not in view.
- That a password is not *read* is checked by the tests of the library. The start test can only show that the field stays
  as it is on screen.
- Without automated test on Windows: monitors with different scaling, virtual desktops, windows that always stay on top,
  the symbol in the notification area, switching browser tabs, dark mode in Notepad, the newer Notepad of Windows 11 if
  the runner has the classic one, and the password field of the test window.
