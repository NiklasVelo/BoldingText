# Text recognition, selected area, partly covered lines

## Text recognition

Some windows do not share their text through UI Automation. For these, BoldingText recognises the text in a picture of the
window. This is a fallback: whenever a program shares its text, that is used, because it is exact and cheaper.

### Which engine, and why

The engine is `Windows.Media.Ocr`, which is part of Windows 10 and 11.

- It works on the computer itself, without network, account or cloud. The picture goes to it in memory; nothing is written
  to disk.
- It adds nothing to the download. Another engine such as Tesseract would bring native libraries and language files.
- It gives the place of every word, which is all that is needed besides the number of letters.

It needs a language pack. Windows usually has the one for its own language. The languages of the user are tried first,
then any other that is installed: the number of letters is mostly right even in the wrong language. If there is none, a
message says so and names the place in the Windows settings.

**How it is called.** The usual way is a target framework such as `net10.0-windows10.0.17763.0`. That was tried, and it
builds, but it adds Microsoft's projection of the whole Windows API to the self-contained app: 24 MB, under the licence of
the Windows SDK, which is not an open-source licence. Only a dozen functions are needed, so `WindowsRuntime` calls them
directly by their position in the interface. Positions and identifiers were taken from the metadata of the Windows SDK;
Windows never changes them for a published interface. The target framework and the dependencies stay as they were.

### When it takes over

`RecognitionDecision` (library): the window has no element with text, or one that says it is empty, and that has been so
for 2.5 seconds, or 6 seconds in browsers, which prepare their pages only when a program first asks. It does **not** take
over if the text element is a password field, if the program is too slow, or if text was found but not matched. If fewer
than five words are recognised, the window counts as one without text.

### Passwords and other protected content

A picture does not say what is a password. So the order is fixed (`PageOverlay.Recognize`):

1. Windows that have asked to be kept out of pictures of the screen are left alone.
2. Before any picture is taken, the window is asked for its elements (`SurfaceReader`, `SurfaceMap`). This gives:
   - *readable* areas: elements that only show something (labels, pictures, buttons, list entries and so on), and fields
     and other elements without content of their own that answer "no password" clearly;
   - *protected* areas: password fields, input fields without a clear "no", and elements that neither answer nor have
     anything inside that could be asked. Protected wins where both overlap.
3. The picture is taken, and the elements are asked again. If anything has moved or appeared, everything is thrown away.
4. For recognition, a copy is made in which everything outside of the readable areas is erased, and also what other windows
   cover, because that is their content. Recognition never sees these pixels.
5. Recognised words that touch a protected area or lie outside of the readable ones are dropped.

If there is a password field without a place, or there are more elements than can be checked, nothing in the window is
read, selected area or not.

What remains: a program that describes a password field wrongly, for example as a label, cannot be seen through.

### Windows that say nothing

Some windows draw everything themselves and say nothing about it, such as games, remote desktops and some Java programs. In
these, nobody can tell a password from other text. So the window as a whole is never read. But everything happens on the
computer of the user, so they may decide otherwise for a part of it: **in an area they have selected themselves, the text is
recognised**, everything else stays as it is.

- **What counts as silent** (`SurfaceMap.SaysNothing`): the elements in the area could be asked, and none of them is
  readable by the rules above. As soon as one is, the description of the program counts and only that is read. So it depends
  on the area and not on the whole program: the picture of a remote desktop is silent even if there is a toolbar above it,
  but an area that includes a button of the toolbar is not.
- **Known fields stay out.** Password fields and input fields without a clear "no" are erased in such an area as well.
- **The hint.** Before the first picture is taken, a message says that password fields cannot be recognised here, that a
  visible password in the area would be read, and that all of it stays on the computer. It is the same kind of message as all others and
  takes neither focus nor clicks. It stays for 9 seconds, and reading begins only after it has gone, so there is time to
  lift the area. It comes once per window, not after every change and not for a second area in the same window. If it was cut
  short, it comes again. Nothing about this is saved.

**A failed question is not silence.** `SilenceDecision` keeps the two apart, and none of these is ever read:

| What happens | How it is noticed | Result |
| --- | --- | --- |
| Asking ends with an error | The error ends the walk through the elements; it is not taken for "no answer" | "BoldingText could not find out what this window shows" |
| An answer about passwords makes no sense | It is neither yes, no nor "unknown property" | The same |
| The time is over | `ReadBudget`, or the time limit of UI Automation | "too much text to read it in time" |
| The program hangs | Windows then answers in its place, with a bare window. So all of its threads have to react to an empty message, before the elements are asked and after the picture | "The program does not answer" |
| The program runs as administrator | Here too, Windows answers in its place. The rights of both programs are compared (`ProgramAccess`) | "BoldingText could not find out what this window shows" |
| The window has shared text before, or is a browser | They do describe their content; if not, they are not ready | The same |

Tests of the library hold these cases apart. What Windows really answers for a hanging program is part of the start test; a
program with administrator rights is not.

### Emphasis without knowing the font

Text from UI Automation is drawn anew in its own font. After recognition, that would be wrong twice: the font is unknown,
and a letter that was recognised wrongly would appear on the screen. So nothing is written. `RecognizedLayout` takes the
pixels of the first letters and widens their strokes (`LetterThickener`), so they still are the original letters. The
recognised text only decides how many letters that is. `LetterPlaces` finds the border between two letters: by the empty
columns if there are as many pieces as letters, otherwise by usual widths and the column with the least ink nearby.

As for other text, the background has to be a single colour with enough contrast. Everything else keeps its look.

### Noticing changes

The program does not tell about changes either. `PictureWatch` compares the screen with the picture the words were found in,
every 200 ms and once a second at rest, except where the overlay, the text cursor, a password field or another window is.
A change at an emphasised line hides the overlay at once. A change elsewhere, once it rests, leads to new recognition after
at least 5 seconds.

### Limits

- The emphasis disappears for the time of recognition whenever the window has changed or moved.
- If only letters that are covered by the overlay change, and nothing next to them, this is not noticed.
- Slanted text, text on pictures and gradients, noisy scans and very small text keep their look.
- Text that is bold already is made bolder. Its weight is not known.
- Text in a window that shares other text is not recognised, such as a picture on a web page.

## Selected area

`RegionSelector` lies over all monitors while the area is drawn. It does not need a picture of the screen. The area is kept
in physical pixels. Only words that lie
completely inside are emphasised, and text recognition gets to see nothing outside of it. The message in the settings counts
the words in the area only.

The area counts for one window (`WindowRegion`): the one in front when drawing began, or the emphasised one if a dialog of it
is in front.

- **Another window** comes to the front: it is emphasised as a whole. Back in the first one, the area counts again.
- **The window moves:** the area stays in its place on the screen, so other words are in it now. If the window is no longer
  there, a message says that there is no text in the area.
- **The window is minimised:** nothing changes; the area is still there afterwards.
- **The window closes:** the area is gone. A new window never takes it over, even if Windows gives it the same number.
- There is one area at a time. Drawing one in another window replaces the first. It is forgotten when the app ends.

A second shortcut draws the area, cancels while drawing, or lifts it (`RegionDecision`). Drawing an area also switches the
emphasis on. The shortcut can be changed in the settings; both can never be the same.

## Partly covered lines

Before, a line was left out as soon as another window touched it. Now `VisibleParts` splits it into the parts that can be
seen in full height. For each part:

- The colours are measured there, so those of the covering window do not matter.
- The first word has to begin where the length of the text before it says. Words are farther apart than the tolerance, so
  none is taken for its neighbour. From there on, the usual rules apply.
- A word directly at the other window is left out, because it could go on below it.

Overlays of BoldingText itself never count as covering, also not the one above the sample text. It stays open and
transparent while it is switched off.

Nothing is drawn on the covering window, for two reasons: the overlay lies below it, and no drawn area may touch it.

## Start test

The part **text recognition** opens a window with two texts that are not shared and a password field between them. It first
asks Windows for the installed languages, independently of the app.

- With a language, at least 60 percent of all words on the screen (not only of the recognised ones) have to be emphasised,
  also as light text on dark. The password field must not change by a single pixel. The emphasis has to follow when the
  window moves, stay in a selected area, and leave old letters for at most 1.5 s when the text changes without notice.
- Without a language, it checks the message of the app and reports `NOT RUN` with the reason.
- If Windows has a language and the app does not find it, the part has failed.

The part **silent window** opens a window that draws its text itself and says nothing about it, with a real password field in
between. In an area around both, the hint has to come before anything is read. Then at least 60 percent of the words are
emphasised, and neither the password field nor the text outside of the area changes by a single pixel. After moving the
window, and after a visit to another window, the area is read without a second hint; the other window is emphasised as a
whole. A new window has no area. While it hangs, the app must neither give the hint nor read anything. Without a language,
this part is `NOT RUN` as well.

Not tested on Windows: real games and remote desktops, programs that run as administrator, several monitors, scanned documents, high scaling, and other languages than those of the runner.
