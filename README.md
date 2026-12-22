# BoldingText

BoldingText is a reading aid for Windows. It emphasises the first letters of each word, directly on top of the original
text: **Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

> **Early prototype.** BoldingText can now emphasise text in other programs. It is made for Notepad and for web pages in
> Microsoft Edge so far. Expect gaps: words that cannot be matched safely keep their original look.

## How to use it

Step by step, in plain language: [user guide](docs/user-guide.md), [Kurzanleitung auf Deutsch](docs/anleitung.md). In
short:

1. Start BoldingText. A small window with the settings opens, and a symbol appears in the notification area of the
   taskbar (perhaps behind the small arrow there).
2. Click into a window with text and press **Ctrl+Shift+F9**. The same shortcut switches the emphasis off again.

While it is on, the emphasis moves on to whatever window you bring to the front, one window at a time. You can close the
settings; BoldingText keeps running. The symbol has a menu with on/off, an area, settings and quit. Starting BoldingText
again also brings the settings back.

To emphasise only a part of the screen, press **Ctrl+Shift+F10** and draw the area with the mouse (Esc cancels). The same
shortcut lifts it again. The area counts only for the window you were in when you drew it; other windows are emphasised as
a whole. It stays in its place on the screen when that window moves, until you lift it, close the window or quit
BoldingText.

| Setting | Values |
| --- | --- |
| Length | How much of each word is emphasised, 10 to 100 percent |
| Weight | How bold it is: semi-bold, bold or black |
| Shortcut, Area | The two shortcuts: Ctrl+Shift or Alt+Shift with a letter, a digit or F1 to F11 |

Changes take effect at once. If a word would become too wide, its emphasis is a little shorter than chosen. If another program already uses a shortcut, the window says so and the old one stays. The
settings are kept in `%APPDATA%\BoldingText\settings.json`. If that file is missing or broken, the default values apply.

## What it does today

- Redraws each word with an emphasised beginning on a transparent overlay, in the place, width, font, size and colours of
  the original. The other program is not changed.
- Stays directly above the window and below everything that covers it. It follows when the window moves and hides when it
  is minimised or closed.
- Notices when you scroll, resize or type and when a page loads more text. It then hides, shows the original, and comes
  back shortly after the last change. Old text can stay visible above new text for a moment, until the change is noticed.
- Lets mouse clicks through and never takes the focus, so you can keep typing, clicking and scrolling.
- Reads only the part in view, with a time limit, and stays usable if the other program is slow.
- Checks less often while nobody uses the computer.
- Has a window with sample text to try the settings on.
- Is built for monitors with different scaling (per-monitor DPI).

The text comes from Windows UI Automation, the interface screen readers use. Where exactly each word is, and in which
colours, is checked in a picture of the screen that never leaves the memory. If a window does not share its text, the text
recognition of Windows finds it in such a picture.

## What works and what does not

| | |
| --- | --- |
| Notepad, Microsoft Edge with ordinary web pages | Made for these; the start test on Windows checks them |
| Other browsers based on Chromium, other programs that share their text | May work; not tested |
| Programs that share no text, but say what they show | Text recognition (OCR) of Windows takes over after a few seconds; needs its language pack |
| Programs that do not even say what they show, such as games and remote desktops | Only in an area you select yourself, after a short hint: password fields cannot be recognised there |
| Programs that run as administrator | Does not work, not even in a selected area; a message says so |
| Text in pictures and scanned documents | Only in windows without other text, and only on a plain background |

These words keep their original look on purpose:

- text on pictures, gradients or changing colours, and very pale text,
- text that is bold or underlined already, such as headings and most links,
- text in fonts that are not installed, which includes many web fonts,
- words with emoji, and scripts without upper and lower case, such as Arabic, Hebrew, Chinese, Japanese, Korean or Thai,
- numbers and addresses,
- lines that are cut off at the edge of the window,
- password fields, and in programs other than browsers also the line around them.

Known problems:

- The text selection and the cursor are hidden where they lie under a redrawn word.
- If the visible text keeps changing, such as a running clock, the emphasis keeps disappearing for a moment.
- After a window has moved, the original shows briefly before the emphasis comes back.
- On web pages, text that a page places outside of the element it belongs to can be missed.
- BoldingText does not start with Windows by itself, and the settings window is only in English.

## Does it help?

That depends on the reader, and there is no promise that it will: individual benefits may vary. Some people say that
emphasised word beginnings help them keep their place; others find them distracting. Do not expect to read faster. This
is a reading preference, not a medical or therapeutic product.

## Privacy

- Everything happens on your computer. BoldingText has no network access, no account and no telemetry.
- Text and pictures from the screen are held in memory only. They are not written to disk or to a log.
  The only file BoldingText writes holds the settings.
- Text recognition works on your computer, too. Password fields, and everything that could be one, are erased from the
  picture before; see [docs/text-recognition.md](docs/text-recognition.md).
- One exception, only if you choose it: some programs, such as games and remote desktops, do not say what they show. If you
  select an area in such a window, a password that can be seen in it is read like any other text. BoldingText tells you so
  before it reads anything there. That text stays in memory on your computer, too. Password fields that are known are still
  left out.
- Password fields are not read. Before reading any text, BoldingText asks whether the element is a password field, and
  on web pages it asks this for every element in view. Unless the answer is a clear "no", the text of the element is not
  read. Text recognition also accepts elements that take no input, such as labels and pictures, and the area you have
  selected in a window that does not say what it shows.

## Build and run

There is no finished download yet. You need Windows 10 or 11 (64-bit) and the
[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), in exactly the version that `global.json` names. Run
these commands in the folder of the repository:

```
dotnet run --project src/BoldingText.App
dotnet test
```

To create a `BoldingText.exe` that also runs on computers without .NET:

```
dotnet publish src/BoldingText.App -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Keep all files of that folder together; the exe needs them. It is not signed, so Windows SmartScreen may warn before the
first start of a downloaded copy.

The same source gives the same files. What was checked and how to compare:
[docs/reproducible-builds.md](docs/reproducible-builds.md).

To check on Windows that this exe works on its own window, on Notepad and on Edge (this uses the mouse and keyboard for a
few minutes, so leave them alone, and stores pictures of these windows; it needs no
network, and it puts your settings back at the end). Quit BoldingText first:

```
dotnet run --project tests/BoldingText.StartTest -- publish/win-x64/BoldingText.exe artifacts/start-test
```

The library and its tests also run on Linux and macOS. The app and the start test can be compiled there, but
not started.

How it works inside: [docs/architecture.md](docs/architecture.md) and
[docs/text-recognition.md](docs/text-recognition.md). How to take part: [CONTRIBUTING.md](CONTRIBUTING.md).
Security problems: [SECURITY.md](SECURITY.md). What has changed: [CHANGELOG.md](CHANGELOG.md).

## Availability

This project is not directed at users in France and is not offered there.

## Licence

Copyright 2026 NiklasVelo. Licensed under the [Apache License 2.0](LICENSE).
