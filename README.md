# BoldingText

BoldingText is a reading aid for Windows. It emphasises the first letters of each word, directly on top of the original
text: **Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

> **Early prototype.** BoldingText can now emphasise text in other programs. It is made for Notepad and for web pages in
> Microsoft Edge so far. Expect gaps: words that cannot be matched safely keep their original look.

## What it does today

- **Ctrl+Shift+F9** switches the emphasis on and off for the window in front. It works on one window at a time. If there
  is no readable text, a short message says so.
- Redraws each word with an emphasised beginning on a transparent overlay, in the place, width, font, size and colours of
  the original. The other program is not changed.
- Stays directly above the window and below everything that covers it. It follows when the window moves, hides when it is
  minimised or closed, and hides briefly and redraws when you resize, scroll or edit.
- Lets mouse clicks through and never takes the focus, so you can keep typing, clicking and scrolling.
- Reads only the part in view, with a time limit, and stays usable if the other program is slow.
- Opens a window with the settings (how much of each word is emphasised, and how bold) and a sample text to try them on.
- Is built for monitors with different scaling (per-monitor DPI).

The text comes from Windows UI Automation, the interface screen readers use. Where exactly each word is, and in which
colours, is checked in a picture of the screen that never leaves the memory.

## What works and what does not

| | |
| --- | --- |
| Notepad, Microsoft Edge with ordinary web pages | Made for these; the start test on Windows checks them |
| Other browsers based on Chromium, other programs that share their text | May work; not tested |
| Programs that share no text, programs that run as administrator | Does not work; a message says so |
| Text in pictures and scanned documents (OCR) | Does not work |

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
- Settings are not saved.

## Does it help?

That depends on the reader, and there is no promise that it will. Some people say that emphasised word beginnings help
them keep their place; others find them distracting. Do not expect to read faster. This is a reading preference, not a
medical or therapeutic product.

## Privacy

- Everything happens on your computer. BoldingText has no network access, no account and no telemetry.
- Text and pictures from the screen are held in memory only. They are not written to disk or to a log.
- Password fields are not read. Before reading any text, BoldingText asks whether the element is a password field, and
  on web pages it asks this for every element in view. Unless the answer is a clear "no", the text of the element is not
  read.

## Build and run

There is no finished download yet. You need Windows 10 or 11 (64-bit) and the
[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run these commands in the folder of the repository:

```
dotnet run --project src/BoldingText.App
dotnet test
```

To create a `BoldingText.exe` that also runs on computers without .NET:

```
dotnet publish src/BoldingText.App -c Release -r win-x64 --self-contained true -o publish/win-x64
```

Keep all files of that folder together; the exe needs them.

To check on Windows that this exe works on its own window, on Notepad and on Edge (this uses the mouse and keyboard for a
few minutes, so leave them alone, and stores pictures of these windows; it needs no network):

```
dotnet run --project tests/BoldingText.StartTest -- publish/win-x64/BoldingText.exe artifacts/start-test
```

The library and its tests also run on Linux and macOS. The app and the start test can be compiled there, but
not started.

How it works inside: [docs/architecture.md](docs/architecture.md).

## Availability

This project is not directed at users in France and is not offered there.

## Licence

Copyright 2026 NiklasVelo. Licensed under the [Apache License 2.0](LICENSE).
