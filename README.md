# BoldingText

BoldingText is a reading aid for Windows. It emphasises the first letters of each word, directly on top of the original
text: **Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

> **Early prototype.** BoldingText emphasises the text in all windows at once. It is made for Notepad, for web pages in
> Microsoft Edge and, by text recognition, for windows that do not share their text. Expect gaps: words that cannot be
> matched safely keep their original look.

## How to use it

Step by step, in plain language: [user guide](docs/user-guide.md), [Kurzanleitung auf Deutsch](docs/anleitung.md). In
short:

1. Start BoldingText. A small window with the settings opens, and a symbol appears in the notification area of the
   taskbar (perhaps behind the small arrow there).
2. Press **Ctrl+Shift+F9**, wherever you are. The text in all windows is emphasised, on all monitors. The same shortcut
   switches everything off again.

New windows follow by themselves. If a window has no text, nothing happens there. You can close the settings; BoldingText
keeps running. The symbol has a menu with on/off, settings and quit. Starting BoldingText again also brings the settings
back.

| Setting | Values |
| --- | --- |
| Length | How much of each word is emphasised, 10 to 100 percent |
| Weight | How bold it is: semi-bold, bold or black |
| Shortcut | Ctrl+Shift or Alt+Shift with a letter, a digit or F1 to F11 |
| Screenshots | Whether screenshots and shared screens show the emphasis, too. Normally they show the original |

Changes take effect at once. If a word would become too wide, its emphasis is a little shorter than chosen. If another
program already uses a shortcut, the window says so and the old one stays. The settings are kept in
`%APPDATA%\BoldingText\settings.json`. If that file is missing or broken, the default values apply.

## What it does today

- Draws the emphasis on a transparent overlay above each window, in the place, width, font, size and colours of the
  original. The other program is not changed.
- Stays directly above the window and below everything that covers it. It follows when the window moves and hides when it
  is minimised or closed.
- Leaves the emphasis of a word alone as long as the word itself does not change, whatever happens around it.
- Hides the emphasis of a window as soon as you scroll in it, and shows it again in the right place when the text stands. New
  lines get theirs shortly after. If a word changes, only that word shows its original look for a moment.
- Lets mouse clicks through and never takes the focus, so you can keep typing, clicking and scrolling.
- Reads only the part in view, with a time limit, and stays usable if the other program is slow.
- Looks less often at windows in the background, and while nobody uses the computer.
- Has a window with sample text to try the settings on.
- Is built for monitors with different scaling (per-monitor DPI).

The text comes from Windows UI Automation, the interface screen readers use. Where exactly each word is, and in which
colours, is checked in a picture of the screen that never leaves the memory. If a window does not share its text, the text
recognition of Windows finds it in such a picture, by itself and in the whole window.

## What works and what does not

| | |
| --- | --- |
| Notepad, Microsoft Edge with ordinary web pages | Made for these; the start test on Windows checks them |
| Other browsers based on Chromium, other programs that share their text | May work; not tested |
| Windows that share no text, such as games and remote desktops | Text recognition (OCR) of Windows takes over by itself; needs its language pack. Checked with a window that behaves like a game, not with real ones |
| Games in exclusive full screen | Do not work, because no other window can lie above them. A borderless window works |
| Programs that run as administrator | Perhaps by text recognition; not tested |
| Text in pictures and scanned documents | Only in windows without other text |
| Windows older than Windows 10 version 2004 | Does not work; the settings say so |

These words keep their original look on purpose:

- very pale text, and in programs that share their text also text on pictures and gradients,
- text that is bold or underlined already, such as headings and most links,
- text in fonts that are not installed, which includes many web fonts,
- words with emoji, and scripts without upper and lower case, such as Arabic, Hebrew, Chinese, Japanese, Korean or Thai,
- numbers and addresses,
- lines that are cut off at the edge of the window.

Known problems:

- The text selection and the cursor are hidden where they lie under a redrawn word.
- A word that keeps changing, such as a running clock, keeps losing its emphasis for a moment.
- With a touchpad or the scroll bar of a browser, the emphasis can go a moment later than with the mouse wheel.
- New text above a moving background, as in games, can take 2 seconds or more until it is emphasised.
- Text recognition now and then misses words, takes a symbol for a word, or makes a letter too many or too few bold.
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
- Text recognition works on your computer, too.
- While it is on, BoldingText notices when the mouse wheel is turned or a key is pressed, to hide the emphasis while you scroll.
  It checks only whether that key can scroll or writes something. Which keys you press is neither kept nor logged.
- **While it is on, BoldingText reads the text of all windows you can see, passwords included if they are visible.** It makes
  no difference between a password and other text. All of it stays in the memory of your computer and is forgotten when the
  text is gone or the emphasis is switched off.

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

To check on Windows that this exe works on windows of the test, on Notepad and on Edge (this uses the mouse and keyboard for a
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
