# Text recognition, partly covered lines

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
then any other that is installed: the number of letters is mostly right even in the wrong language. If there is none, the
settings of the app say so and name the place in the Windows settings.

**How it is called.** The usual way is a target framework such as `net10.0-windows10.0.17763.0`. That was tried, and it
builds, but it adds Microsoft's projection of the whole Windows API to the self-contained app: 24 MB, under the licence of
the Windows SDK, which is not an open-source licence. Only a dozen functions are needed, so `WindowsRuntime` calls them
directly by their position in the interface. Positions and identifiers were taken from the metadata of the Windows SDK;
Windows never changes them for a published interface. The target framework and the dependencies stay as they were.

### When it takes over

By itself, for the whole window, without a question. `RecognitionDecision` (library): the window has no element with text, one
that says it is empty, one whose text cannot be found in the picture, or the program does not answer in time, and that has
been so for half a second, or 6 seconds in browsers, which prepare their pages only when a program first asks. It makes no
difference whether the program describes its window at all, so it works in games and remote desktops, too.

If the program begins to share its text, that takes over again. Every 10 seconds at most, it is asked anew.

Left out is only what cannot be seen in a picture: areas that other windows cover, and windows whose program has asked
Windows to keep them out of pictures of the screen. **Passwords are not left out.** Whatever can be seen is read. It stays in
the memory of the computer.

### Emphasis without knowing the font

Text from UI Automation is drawn anew in its own font. After recognition, that would be wrong twice: the font is unknown,
and a letter that was recognised wrongly would appear on the screen. So nothing is written. `RecognizedLayout` takes the
pixels of the first letters and widens their strokes (`LetterThickener`). Only what is added is drawn, everything else is
transparent, so the original letters stay visible and whatever moves behind them, too. The
recognised text only decides how many letters that is. `LetterPlaces` finds the border between two letters: by the empty
columns if there are as many pieces as letters, otherwise by usual widths and the column with the least ink nearby.

If there is a single colour behind the text, everything that differs from it belongs to a letter. On a picture or in a game,
the letters are told by their own colour instead: it has to be one of the most frequent in the place of the word, and most of
the rest has to differ clearly from it. Words for which neither works keep their look.

### Changes

Words are followed as in all other windows; see
[architecture.md](architecture.md#looking-and-reading). If only a part of the window has new content, only these lines are
recognised again. In a window that never rests, all of it is recognised every 1.5 seconds, or less often if that takes long:
it may use a quarter of the time at most. A word recognised a second time a little differently changes nothing as long as its
pixels are the same.

### Limits

- New text on a moving background can take 2 seconds or more until it is emphasised. Text that has gone loses its emphasis
  with the next picture.
- Slanted text, noisy scans and very small text keep their look. So does text whose letters have several colours, or nearly
  the colour of what is behind them.
- Text that is bold already is made bolder. Its weight is not known.
- Text in a window that shares other text is not recognised, such as a picture on a web page.
- Now and then, a symbol is taken for a word.

## Partly covered lines

Before, a line was left out as soon as another window touched it. Now `VisibleParts` splits it into the parts that can be
seen in full height. For each part:

- The colours are measured there, so those of the covering window do not matter.
- The first word has to begin where the length of the text before it says. Words are farther apart than the tolerance, so
  none is taken for its neighbour. From there on, the usual rules apply.
- A word directly at the other window is left out, because it could go on below it.

Overlays of BoldingText itself never count as covering, and neither do layers of other programs that let clicks through.

Nothing is drawn on the covering window, for two reasons: the overlay lies below it, and no drawn area may touch it.

## Start test

The part **text recognition** opens a window with two texts that are not shared. It first asks Windows for the installed
languages, independently of the app.

- With a language, at least 60 percent of all words on the screen (not only of the recognised ones) have to be emphasised,
  also as light text on dark. The emphasis has to follow when the window moves. If one text changes without notice, old
  letters may be left for at most 1 s, and the emphasis of the other text must not be incomplete in a single picture.
- Without a language, it checks that the settings of the app say so and reports `NOT RUN` with the reason.
- If Windows has a language and the app does not find it, the part has failed.

The part **moving picture** opens a window that draws everything itself, says nothing about it and never rests, like a game.
One press of the shortcut has to be enough. The text on its panel must be emphasised and must not blink in a film of six
seconds. A second text stands directly on the moving picture; how that goes is only measured. Without a language, this part
is `NOT RUN` as well.

Not tested on Windows: real games and remote desktops, programs that run as administrator, several monitors, scanned
documents, high scaling, and other languages than those of the runner.
