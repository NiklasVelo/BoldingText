# User guide

[Deutsche Kurzfassung](anleitung.md)

BoldingText makes the first letters of words bold, right on top of the text you are reading:
**Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

You can take the steps one at a time. You do not need to read the whole page first.

- [Get started](#get-started)
- [Every day](#every-day)
- [Programs that do not share their text](#programs-that-do-not-share-their-text)
- [Change how it looks](#change-how-it-looks)
- [The symbol near the clock](#the-symbol-near-the-clock)
- [Stop and remove it](#stop-and-remove-it)
- [What it cannot do](#what-it-cannot-do)
- [If something does not work](#if-something-does-not-work)
- [Your privacy](#your-privacy)

## Get started

You need a computer with Windows 11, or with Windows 10 version 2004 or newer (64-bit).

**Step 1. Download.**
Open the [download page](https://github.com/NiklasVelo/BoldingText/releases).
Click the file that starts with `BoldingText` and ends with `.zip`.

Is the page empty? Then there is no finished version yet.

**Step 2. Unpack.**
Open your Downloads folder. Right-click the ZIP file. Choose **Extract All**, then **Extract**.

Keep all the files together in the new folder. BoldingText needs them.

**Step 3. Start.**
Open the new folder. It holds many files.
Find the one named **BoldingText** with the type **Application**. Double-click it.

**Step 4. If Windows shows a warning.**
Windows may say "Windows protected your PC". This is Microsoft's SmartScreen.

BoldingText is not signed. A signature would tell Windows who made the file. Without one, Windows cannot
check this, so it may warn you.

Only go on if you downloaded the file from the page in step 1. Then click **More info** and **Run anyway**.
If you are not sure, do not start it.

On some computers there is no such button, for example at work or at school. Then BoldingText cannot be
used there unless the person who looks after the computer allows it.

**Step 5. Try it.**
A small window with the settings opens. The bold letters are still off.

1. Open a window with text, such as Notepad or a web page in Microsoft Edge.
2. Hold **Ctrl** and **Shift**, and press **F9**.
3. Wait a moment. The beginnings of the words become bold, in all windows you can see.

On some laptops you also have to hold the **Fn** key to press F9.

## Every day

| You want to | Do this |
| --- | --- |
| Turn it on or off | Press **Ctrl+Shift+F9** |
| Open the settings | Double-click the symbol near the clock |
| Quit | Right-click the symbol near the clock, then **Quit** |

One press is enough for the whole computer. It does not matter which window you are in. New windows follow by themselves.
The window in front comes first, the others a moment later.

You can type, click and scroll as usual. While you scroll, the bold letters of that window go away. As soon as the text
stands still, they come back. New lines get theirs a moment later. When a word changes, only this word looks normal for a
moment.

If a window has no text, nothing happens there.

BoldingText is off whenever you start it. It does not start together with Windows.

## Programs that do not share their text

Some programs show text but do not share it with Windows. BoldingText then looks at a picture of the window and
recognises the words in it. This starts by itself, also in games.

- It happens on your computer. The picture is not saved and not sent anywhere.
- It needs a **Windows language pack** with text recognition. Many computers have one. If not, the settings tell you.
- In a game, new text can take 2 seconds or more until it is bold.
- It can miss words, or make a letter too many or too few bold.
- Games that take the whole screen for themselves ("exclusive full screen") do not work. Choose "borderless" or "windowed"
  in the settings of the game.

## Change how it looks

Every change works at once. There is nothing to save.

- **Emphasis on**: turns the bold letters on or off.
- **Length**: how much of each word is bold. It starts at 40 percent and goes from 10 to 100.
- **Weight**: how bold the letters are. **SemiBold** is the lightest, **Black** the strongest.
- **Shortcut**: the keys that turn it on and off. Choose **Ctrl+Shift** or **Alt+Shift**, and one more key.
- **Also show the emphasis in screenshots and shared screens**: normally, a screenshot shows the original text.
- **Sample text…**: opens a window with text to try things out.
- **Quit**: ends BoldingText.

The white box shows a preview.

There is no right setting. Try a few, and keep what feels comfortable.

You can close the settings window. BoldingText keeps running.

## The symbol near the clock

BoldingText has a small square symbol with the letters "Bt". It is at the edge of the taskbar, near the
clock. **Blue** means on, **grey** means off.

Can't see it? Click the small arrow there. Windows often puts symbols behind it.

Right-click the symbol to open its menu: **Emphasis on**, **Settings…** and **Quit**.

Still can't find it? Start BoldingText again. This opens the settings of the one that is running.

## Stop and remove it

**To stop:** right-click the symbol and choose **Quit**. Or click **Quit** in the settings window.
Closing the settings window alone does not stop it.

**To remove it:** quit first. Then delete the folder from step 2. BoldingText was never installed, so there is
nothing to uninstall.

One small file with your settings may be left. To delete it too, press the **Windows** key and **R**, type
`%APPDATA%`, press **Enter**, and delete the folder **BoldingText**.

## What it cannot do

BoldingText is an early version. It is made for **Notepad** and for ordinary web pages in **Microsoft Edge**.
Other programs may work, but this is not tested.

It does not work with:

- pictures on web pages, and other pictures in a window that shares its text,
- games that take the whole screen for themselves,
- some programs that run as administrator.

It can recognise text in some other windows; see
[Programs that do not share their text](#programs-that-do-not-share-their-text). Scanned pages work at best on a clean
background. This is not tested.

Some words stay as they are, on purpose:

- words that are already bold or underlined, such as headings and most links,
- numbers and web addresses,
- very pale text, and on web pages also text on pictures,
- text in a font that is not on your computer, as on some web pages,
- scripts without capital letters, such as Arabic, Chinese or Hebrew.

You may also notice:

- When you select text, the coloured marking and the cursor can be hidden under a bold word.
- A word that keeps changing, such as a running clock, loses its bold letters for a moment each time.
- With a touchpad, the bold letters can go away a moment later than with a mouse wheel.

**Will it help you?** Nobody can promise that. Individual benefits may vary. Some people like bold beginnings,
others find them distracting. BoldingText is a reading preference. It is not a medical product.

## If something does not work

| What you see | What to do |
| --- | --- |
| Nothing happens when you press the keys | Look for the symbol near the clock. If it is not there, start BoldingText. |
| "… is used by another program" | Choose another shortcut in the settings. |
| "No text found in the window in front" (in the settings) | There is no text, or it is hard to recognise. If a language pack is missing, the message says so. |
| "… Windows has no language pack with text recognition" | Open the Windows settings, then **Time & language** and **Language**. Add your language. Then switch BoldingText off and on. |
| "Your version of Windows is too old for this" | Update Windows. BoldingText needs Windows 10 version 2004 or newer. |
| A screenshot does not show the bold letters | This is normal. You can change it in the settings. |
| Only some words are bold | This is normal. See [What it cannot do](#what-it-cannot-do). |
| It distracts you | Choose a shorter **Length** or a lighter **Weight**, or turn it off. |

Found a mistake? You can [report it](https://github.com/NiklasVelo/BoldingText/issues). You need a GitHub account for
this. Everyone can read what you write there, so leave out anything private.

## Your privacy

Everything stays on your computer.

- BoldingText does not use the internet. It has no account and collects nothing about you.
- While it is on, it reads the text of **all windows you can see**, also from a picture of them. **A password you can see on
  the screen is read, too.** Password fields that show only dots give nothing away.
- All of this is held in memory only. It is never saved and never sent anywhere.
- If a program does not share its text, Windows recognises it in the picture, on your computer.
- It notices when you turn the mouse wheel or press a key, so that it can hide the bold letters while you scroll. It never
  keeps which keys you press.
- It saves one small file, with your settings: length, weight, the shortcut and whether screenshots show the bold letters.
- It does not change the other program or your documents.

Windows itself may check a downloaded file with Microsoft before the first start. BoldingText has no part in that.
