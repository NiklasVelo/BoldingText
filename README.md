# BoldingText

BoldingText is a reading aid for Windows. It emphasises the first letters of each word, directly on top of the original
text: **Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

> **Early prototype.** BoldingText only works on its own test window so far. It does not work on other programs yet, so
> it is something to try out, not something for everyday use.

## What it does today

- Opens a test window with English and German sample text and covers it with a transparent overlay. The overlay redraws
  each word with an emphasised beginning, in the place and width of the original word.
- Lets mouse clicks through and never takes the focus, so you can keep typing, clicking and scrolling.
- Switches on and off with **Ctrl+Shift+F9**, whichever program is in front.
- Lets you adjust how much of each word is emphasised (10 to 100 percent) and how bold it is.
- Follows when the window moves, and hides briefly and redraws when you resize, scroll or edit.
- Is built for monitors with different scaling (per-monitor DPI).

The text and its position come from Windows UI Automation, the interface screen readers use. That is meant to be the
basis for supporting other programs later.

## What it does not do yet

- Work on other programs, or recognise text in images (OCR).
- Find out the font and colours of the original; the test window supplies them.
- Show the text selection and cursor where they lie under a redrawn word.
- Save settings.
- Emphasise scripts without upper and lower case, such as Arabic, Hebrew, Chinese, Japanese, Korean or Thai.
  They stay unchanged. Numbers and addresses stay unchanged on purpose.

## Does it help?

That depends on the reader, and there is no promise that it will. Some people say that emphasised word beginnings help
them keep their place; others find them distracting. Do not expect to read faster. This is a reading preference, not a
medical or therapeutic product.

## Privacy

- Everything happens on your computer. BoldingText has no network access, no account and no telemetry.
- Text from the screen is held in memory only. It is not written to disk or to a log.
- Password fields are not read. Before reading any text, BoldingText asks Windows whether the element is a password
  field. If it is, or if there is no clear answer, the text is not read.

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

To check on Windows that this exe starts, switches the overlay and closes again (this uses the mouse and keyboard for
a few seconds and stores pictures of the test window):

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
