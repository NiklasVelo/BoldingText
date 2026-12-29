# Architecture

| Project | Contents | Runs on |
| --- | --- | --- |
| `BoldingText.Core` | Word rules, reading rules, finding words in a picture, following them, layout, choice of windows | Any system |
| `BoldingText.App` | WPF app: UI Automation, Win32 calls, overlay window, settings, sample text | Windows |
| `BoldingText.Core.Tests` | Tests for the library | Any system |
| `BoldingText.StartTest` | Starts the built app and uses it from outside | Windows |
| `BoldingText.Pack` | Makes the ZIP for a release and compares two builds | Any system |

Everything that can be decided without Windows lives in the library, so that it can be tested without a screen.
Text recognition and partly covered lines have a page of their own:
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

The **sample window** is treated exactly like a window of another program. All other windows of the app stay as they are.

## One switch for all windows

`EffectController` switches the emphasis on and off for the whole computer. While it is on, it asks Windows for all
visible windows and their order every 15 ms (50 ms at rest), and four times a second `WindowChooser` decides which of them
get a `PageOverlay`:

- every window of another program of which something can be seen, on all monitors, up to 12;
- not the desktop, the taskbar and the start menu, not menus and tooltips, and nothing below a layer that lets clicks
  through is taken for covered;
- the window in front first. The others start half a second later, are looked at less often, and wait behind it for text
  recognition.

A window without text simply stays as it is. Nothing pops up, and nothing is switched off. The settings say in one line how
many words are emphasised. A window that is minimised or covered keeps its words for a minute; when it comes back, they are
checked and shown without reading again.

All windows at once do not cost much more than one, because looking at a window that has not changed is only a comparison of
two pictures. In a measurement with the library alone (1920 x 1080, 660 words, a server processor) that took 1 ms if nothing
had changed and about 10 ms if everything had to be compared. Taking the picture comes on top. The start test measures both
together on Windows.

## Looking and reading

Two things happen side by side for each window. This is what keeps the emphasis from blinking.

**Looking** (`PageOverlay.Look`, `PageTracker`) takes a picture of the window every 30 to 60 ms while something happens in the window in
front, every 200 ms at rest until the next input, and every 400 ms for other windows. It asks the program nothing. `WordFollower` then decides
for **each word on its own**:

1. *It is unchanged:* its emphasis stays. `WordPrint` compares the strokes of the letters with the picture in which the word
   was found. What happens beside the word does not matter. After text recognition, not even what moves behind it matters,
   because only the added strokes are drawn. The blinking text cursor does not count, neither when it appears nor when it
   stood beside the word while that was read.
2. *It has moved:* if several words are missing, their distance is looked for, up, down and sideways. All words found there
   take their emphasis along. This covers scrolling, and also a new line that pushes the rest down. If lines with the same
   text follow each other, as in a list, words can seem to have stayed; they make way for those that come to their place.
3. *It is gone:* only this emphasis disappears, with the next picture.

A single picture can be misleading: a program is just painting its window anew, or a page is caught on its way. So
`WordMemory` stands between the two:

- Many programs clear a part of their window before they paint it. Words whose place is completely empty stay for another
  0.1 s. If there is other text, they go at once.
- Words that are gone are remembered for 20 s, up to 1500 per window. If one of them stands in its place again, it gets its
  emphasis back at once, without reading. During the first second, it is also looked for elsewhere, always from the place
  where it was last seen: a few words can fit another line with the same text, and that must not lead the search for the
  others astray. After that, remembered words move along when the rest is scrolled, so this works for scrolling back, too.

**Reading** asks the program or recognises text, which takes a tenth of a second up to a few seconds. It never hides
anything. When it is done, the new words are compared with the present picture and added (`WordFollower.Merge`). Whatever is
shown and still right stays the same object and is not even drawn again.

`ChangeMap` says when to read. It remembers in squares of 16 pixels which content has been read, several per square. So a
blinking cursor or a button that lights up is read once and not every time. New content is read as soon as it has rested for
100 ms; in the window in front, the next reading waits for as long as the last one took, but at most 0.25 s. What never
rests, such as a film, leads to a reading only every 1.5 s or less often.

**Reading after scrolling** has rules of its own, because browsers tell the old places of their text for some tenths of a
second:

- While words move, no reading begins, unless that goes on for more than 1.5 s. One that began before is given up.
- Before anything is asked about fonts, `PlaceCheck` compares the lines with the emphasised words, which have moved along
  already. If they do not fit, the lines are asked for again, for at most 0.6 s.
- `VisibleTextWalk` also opens elements up to half a window outside of the view: they may have come into view already.
- Lines whose words all have their emphasis are not asked about any further. That leaves only the new ones.
- If many words are not in their place nevertheless, the reading does not count and is repeated at once, up to three times.

After a change of the settings, the old emphasis stays until everything has been read again, and is replaced in one step.

### The overlay is never in the app's own pictures

Looking needs the original, not the emphasis on top of it. The overlay therefore asks Windows to leave it out of all
pictures of the screen (`SetWindowDisplayAffinity` with `WDA_EXCLUDEFROMCAPTURE`). People see it all the time, and it never
has to be hidden. This has two consequences:

- It needs Windows 10 version 2004 or newer. On older versions, the app says so and stays off.
- Screenshots and shared screens show the original. If someone wants the emphasis in them, there is a setting. Then the
  overlays are left out only for the moments in which the app takes its own pictures. That makes it a little slower: it has
  to wait each time until no overlay can be in the picture. This does not count as work when it decides how soon to look
  again.

### Hidden while scrolling

Following is always a few hundredths of a second late, so emphasis that moves along seems to float. `ScrollGate` therefore
hides everything in a window with the first sign of scrolling, and `PageOverlay` goes on following unseen.

- **The first sign** is an input: the mouse wheel above the window, or in the window in front Page Up, Page Down, Home, End, the
  arrows up and down or the space bar. `ScrollInputWatcher` gets a copy of the input from Windows ("raw input"). A hook would
  see the input before the program does and could hold it up; this cannot. Of a key, only "can scroll" or "writes" is passed on.
  Scroll bars of Windows tell when somebody takes hold of them.
- **Everything else** is told by the picture: a touchpad that sends no turns of a wheel, or the scroll bar of a browser. If most of the words have
  moved, and somebody has used the computer in the last 2 s, it is scrolling. Lines that a new line pushes down do not count
  while somebody types.
- **It comes back** only with a picture taken after nothing has moved for 80 ms, so every word has just been checked. If nothing
  moves within 150 ms after the input, as at the end of a page, it comes back as well, and the same input hides nothing until
  the page is seen moving again.
- **Films, counters and cursors** move too few words to count. In text fields, the arrows and the space bar are left out: if
  Windows knows of a text cursor, or if something was typed in the last 1.5 s.
- The same gate hides the emphasis while the window is resized or minimised. A new title, as of another browser tab, leads to a
  look at once.

All of these times are in `ScrollTimes`.

### Nothing stays behind

Each look confirms every word in the new picture or takes it away. There were three gaps in this, and with fast scrolling, when
no word tells how far the page has gone, words stayed for good:

- **Below other windows** nothing was compared. But the rectangle of a window has invisible borders of some pixels, and a window
  can be transparent. Now only what people see of a window counts, faded windows do not count, and a word that cannot be found
  below another window goes after 1 s, or at once if the page has changed. It is remembered for as long as that window lies there,
  and comes back with the first picture that shows it.
- **An area in the colour of the letters**, such as a dark picture below dark recognised text, contains all of their strokes.
  Now something other than that colour has to be around them.
- **Thin letters** have so few full pixels that each letter alone could be missing. Now half of the strokes of the whole word
  have to be there as well.

## Reading: from text to emphasis

1. **Find** (`PageFinder`, `TargetChooser`). Looks for a document whose text can be read with positions: the one around
   the keyboard focus, or the first in the window. Input fields count only if there is no document, so that a browser's
   address bar never wins over the page. An element that fills less than a quarter of the window does not count: then
   recognising the whole window helps more.
2. **Read** (`PageReader`, `UiaPage`). Per line, there is one request for the place and one for the text. Fonts are asked for
   all lines at once and split up only where they differ (`LookResolver`).
   - **Browsers based on Chromium** are asked for the elements in view, level by level (`VisibleTextWalk`). Whatever lies
     well outside the view is not opened. Each text found is then split into its lines. The browser also reports the end of the
     line before, one pixel wide, and nothing for lines out of view; `LinePlace` tells such remnants from lines.
   - **Other programs** are asked for their visible text ranges.
3. **Take a picture** (`ScreenCapture`), once before the first question and once after the last. Words that do not look the
   same in both are left out and read again.
4. **Match** (`PageLayout`, `FontMatcher`, `TextColors`). Looks for each word in the picture. It must begin and end where
   the font says, be as high as expected and have gaps on both sides. Background and text colour come from the pixels; a
   reported colour is used only if the pixels agree. The font size is measured on each line, and most lines have to
   agree; a browser can report the text of a whole paragraph with the place of the only line in view. **Whatever does not
   fit keeps its original look.** Bold text is wider and is narrowed to the width of the original. Where that would distort
   it too much, the emphasis is shortened until it fits (`EmphasisFitter`), so that more length or weight never leads to
   fewer emphasised words.
5. **Draw** (`PageRenderer`). Fills the area of each word with its background colour and draws the word on top. This also
   happens on the worker; the UI thread only shows the finished drawing. Each word has a drawing of its own, so moving it
   draws nothing anew.

If there is no text, if none of it can be found in the picture, or if the program does not answer, text recognition takes
over; see [text-recognition.md](text-recognition.md).

## Staying in place

- **Order.** The overlay has no owner. If it belonged to a window of another program, Windows would join the input of
  both, and one hanging program would block the other. Instead, `Stacking` checks with every tick that no visible window
  lies between the target and the overlay, and `PlaceAbove` corrects it. With every click on a window, Windows may bring it
  above all others of its group, also above its overlay. So the overlay of the first usual window joins the group that always
  stays on top, as the lowest one there (`PlaceOnTop`): then no click can bring the window above it. As soon as another
  usual window lies above the target, the overlay goes back directly above its own window. This does not wait for the next
  tick when another window comes to the front or the program shows one, such as a dialog.
- **Moving.** The overlay always lies exactly on the window. Places of words count from its corner, so they move along at
  once and stay valid.
- **Uncovered text.** Words below another window stay for 1 s and are then only remembered. When that window goes away, they
  are checked, and new ones are read.
- **Time limits.** Reading stops after 3 s. If a single request does not return within 4 s, text recognition goes on without
  the program. Each `PageOverlay` has a thread of its own for questions (`AutomationWorker`), so a hanging program holds up
  nothing else. Its emphasis stays, because looking does not need the program.

## Decisions

- **UI Automation never runs on the UI thread.** A request to a window of the same thread would wait for itself.
- **No questions about password fields.** Everything stays in the memory of the computer, so there is nothing to protect it
  from, and every exception was a gap in the emphasis. The documentation says openly that visible passwords are read.
- **No area to select.** An earlier version could emphasise only a part of one window. With a switch for all windows that
  has no clear meaning any more, and it needed a second shortcut and its own rules in every step.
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
runner and needs no test mode in the app: it presses the real shortcut and compares pictures of the screen. For that, it
switches on the setting that shows the emphasis in screenshots. The app then takes its overlays out of the screen for
moments that nobody sees but a picture can catch. Windows tells about it, so `AppDriver.Capture` takes such a picture again.
It asks after every step, because such a moment can also begin and end while the test waits.
The parts, all of which run even if one fails:

- **Settings:** a shortcut that the test holds itself is refused and the old one stays; a free one works at once and is in the
  file. The app starts with a broken settings file. The sample text is emphasised like any other window.
- **Several windows:** one press emphasises two windows side by side, first the one in front, without bringing another one to
  the front. A window that opens later follows by itself. Going to the other window does not cost a single word in either. A
  window without text leads to no message. The next press gives all windows their original look. How many windows the app
  counts does not matter: the computer can have others open.
- **Screenshots:** with the usual setting, a picture of the screen shows exactly the original, and in three seconds of rest
  not a single word is changed. That proves that the app never sees its own drawing.
- **Text recognition** and **moving picture:** see [text-recognition.md](text-recognition.md#start-test).
- **Notepad** and **Edge** with a local text file and a local web page, without network:
  - at least 60 percent of the visible words are emphasised, and the text is bolder;
  - the overlay takes no focus and lets clicks through;
  - it follows moving and resizing, stays below a window that covers the text, hides when minimised, and fits again after
    scrolling;
  - of lines that are half covered, the other half is emphasised, and no pixel of the covering window changes;
  - each longer emphasis makes the text bolder, no length or weight leads to fewer emphasised words than 40 percent, and
    the way back leads to the same picture;
  - after resizing, all of the text is emphasised again; how long that takes is measured, without a limit;
  - **while something changes elsewhere** (ten letters typed into the first line, a number that counts on the page), a film
    must not show a single picture in which the emphasis of the other text is incomplete;
  - **after scrolling**, lines that could be seen before must not be without their emphasis for more than 0.5 s, with the
    slower setting for screenshots, and the app has to report that it has hidden them. How far the text has moved is measured in the pictures (`Picture.FindScrolling`). How
    long the lines that have only now come into view wait for theirs is measured on its own, without a limit;
  - after typing a line, or after the page has replaced and added a paragraph, old text is gone within 1 s, and the
    overlay looks the same as after switching it off and on. Each pixel is judged for itself: new words may have their
    emphasis or not yet, but no more than 0.1 percent of the pixels may belong to neither;
  - the processor time at rest is measured, without a limit;
  - the app answers while it waits for the program;
  - the overlay goes away when the window closes, and the emphasis stays on for the others.
- **Only in Edge:** a second font and light text on dark are emphasised; text on a gradient does not change by a single pixel.
- **Closing:** without its window the app goes on, a second start shows the settings again, and "Quit" ends it with exit
  code 0.

On a computer that somebody uses, name a copy of the classic Notepad outside of the Windows folder as the third argument.
Otherwise Windows starts its new Notepad, which opens the unsaved texts of that person again.

A film takes its pictures as fast as that is possible, some ten a second. `Picture.MeasureEmphasis` tells for each how much
of the expected emphasis is there. Pictures that show other text, such as a page on its way, are counted but not judged. How
long the gaps were is in the log in any case. While something changes elsewhere and while scrolling, the log also tells where
the overlay lay among the windows directly before and after each picture with a gap, and when and why the app put it in
order. If it was in place all the time, the gap has another cause, such as a fault of the picture. The reasons are
`BelowTarget` (its emphasis could not be seen), `WindowBetween`, and `CouldSink` (only a precaution).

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

The app itself tells how it goes: the chosen element, the time per kind of request, how long looking takes, how many words
have moved, gone, come back or changed on the screen, when that was and how each reading went, the places of covering windows, how each font was chosen or why it was rejected, and the first word
it did not find. This is the help text of its
status line, so the start test can read it without a test mode.

## Known limits

- See the README for what keeps its original look.
- Selection and cursor are hidden where they lie under a redrawn word; a change of the selection alone is not noticed.
- When a window opens above another, words of the lower one can be seen on it for a moment, until the overlay is put in order.
- Text that moves although nobody uses the computer keeps its emphasis, which follows a few hundredths of a second behind.
- In a browser, Windows may not know of the text cursor. The first arrow key or space bar in a text field can then hide the
  emphasis once for 0.15 s.
- New lines get their emphasis when scrolling pauses for a tenth of a second, plus the time for reading.
- Words that change their size or smoothing while they move, as with zooming, lose their emphasis until they are read again.
- If one letter is exchanged for another that covers nearly the same pixels, this is noticed only with the next reading.
- Programs that draw to the whole screen alone (exclusive full screen) leave no room for an overlay.
- On web pages, an element that lies outside its parent is missed if the parent is not in view.
- Without automated test on Windows: monitors with different scaling, several monitors at all, virtual desktops, windows
  that always stay on top, the symbol in the notification area, switching browser tabs, dark mode in Notepad, the newer
  Notepad of Windows 11 if the runner has the classic one, and programs that run as administrator.
