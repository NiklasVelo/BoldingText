# User guide

[Deutsche Kurzfassung](anleitung.md)

BoldingText makes the first letters of words bold, right on top of the text you are reading:
**Th**is **i**s **wh**at **i**t **lo**oks **li**ke.

You can take the steps one at a time. You do not need to read the whole page first.

- [Get started](#get-started)
- [Every day](#every-day)
- [Only a part of the screen](#only-a-part-of-the-screen)
- [Programs that do not share their text](#programs-that-do-not-share-their-text)
- [Change how it looks](#change-how-it-looks)
- [The symbol near the clock](#the-symbol-near-the-clock)
- [Stop and remove it](#stop-and-remove-it)
- [What it cannot do](#what-it-cannot-do)
- [If something does not work](#if-something-does-not-work)
- [Your privacy](#your-privacy)

## Get started

You need a computer with Windows 10 or Windows 11 (64-bit).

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

1. Click into a window with text, such as Notepad or a web page in Microsoft Edge.
2. Hold **Ctrl** and **Shift**, and press **F9**.
3. Wait a moment. The beginnings of the words become bold.

On some laptops you also have to hold the **Fn** key to press F9.

## Every day

| You want to | Do this |
| --- | --- |
| Turn it on or off | Press **Ctrl+Shift+F9** |
| Choose a part of the screen, or lift it | Press **Ctrl+Shift+F10** |
| Open the settings | Double-click the symbol near the clock |
| Quit | Right-click the symbol near the clock, then **Quit** |

While it is on, BoldingText follows you. Go to another window, and the bold letters move there.
Only one window has them at a time.

You can type, click and scroll as usual. While the text moves, the bold letters disappear. They come back
shortly after it stops.

BoldingText is off whenever you start it. It does not start together with Windows.

## Only a part of the screen

You can have the bold letters in one area only, for example in one column.

1. Hold **Ctrl** and **Shift**, and press **F10**. The screen gets darker.
2. Hold the left mouse button and draw a box around the text. Let go.

Changed your mind? Press **Esc** while the screen is dark.

To lift the area, press **Ctrl+Shift+F10** again. Then the whole window counts again.

Good to know:

- Choosing an area also turns BoldingText on.
- The area counts only for the window you were in. Other windows get bold letters everywhere.
- The area stays in its place on the screen. It does not move with the window.
- Words that are only partly inside stay as they are.
- The area stays when you turn the bold letters off and on. When you close the window or quit
  BoldingText, it is gone.

You can also right-click the symbol near the clock and choose **Select an area…** or **Lift the selected area**.

## Programs that do not share their text

Some programs show text but do not share it with Windows. BoldingText then looks at a picture of the window and
recognises the words in it. This starts by itself after a few seconds.

- It happens on your computer. The picture is not saved and not sent anywhere.
- It needs a **Windows language pack** with text recognition. Many computers have one. If not, a message tells you.
- It takes a moment. After every change in the window, the bold letters come back a little later.
- It can miss words, or make a letter too many or too few bold.
- Password fields are left out.

Some windows do not even say what they show, such as games and remote desktops. A password could be in there without
BoldingText knowing. So nothing becomes bold in them by itself.

You can still **choose an area** there with **Ctrl+Shift+F10**. Then the text in this area becomes bold.

- First you see a short message. It says that password fields cannot be recognised in this window.
- **A password you can see in the area is read, too.** It stays on your computer and is not saved.
- Do you not want that? Press **Ctrl+Shift+F10** while the message is there. Then nothing is read.
- If you do nothing, it starts when the message is gone, after about 9 seconds.
- The message comes once for each window.

Draw the area only around the text you want to read. If there are buttons in it, it may not work.

## Change how it looks

Every change works at once. There is nothing to save.

- **Emphasis on**: turns the bold letters on or off.
- **Length**: how much of each word is bold. It starts at 40 percent and goes from 10 to 100.
- **Weight**: how bold the letters are. **SemiBold** is the lightest, **Black** the strongest.
- **Shortcut**: the keys that turn it on and off. Choose **Ctrl+Shift** or **Alt+Shift**, and one more key.
- **Area**: the keys that choose a part of the screen or lift it.
- **Sample text…**: opens a window with text to try things out.
- **Quit**: ends BoldingText.

The white box shows a preview.

There is no right setting. Try a few, and keep what feels comfortable.

You can close the settings window. BoldingText keeps running.

## The symbol near the clock

BoldingText has a small square symbol with the letters "Bt". It is at the edge of the taskbar, near the
clock. **Blue** means on, **grey** means off.

Can't see it? Click the small arrow there. Windows often puts symbols behind it.

Right-click the symbol to open its menu: **Emphasis on**, **Select an area…**, **Settings…** and **Quit**.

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
- windows that do not say what they show, such as games and remote desktops, unless you choose an area there,
- programs that run as administrator.

It can recognise text in some other windows; see
[Programs that do not share their text](#programs-that-do-not-share-their-text). Scanned pages work at best on a clean,
plain background. This is not tested.

Some words stay as they are, on purpose:

- words that are already bold or underlined, such as headings and most links,
- numbers and web addresses,
- very pale text, and text on pictures,
- text in a font that is not on your computer, as on some web pages,
- scripts without capital letters, such as Arabic, Chinese or Hebrew.

You may also notice:

- When you select text, the coloured marking and the cursor can be hidden under a bold word.
- Text that keeps changing, such as a running clock, makes the bold letters go away for a moment.

**Will it help you?** Nobody can promise that. Individual benefits may vary. Some people like bold beginnings,
others find them distracting. BoldingText is a reading preference. It is not a medical product.

## If something does not work

| What you see | What to do |
| --- | --- |
| Nothing happens when you press the keys | Look for the symbol near the clock. If it is not there, start BoldingText. |
| "… is used by another program" | Choose another shortcut in the settings. |
| "There is no window in front" | Click into the text first. Then press the keys again. |
| "No readable text found in this window" | There is too little text, or the program runs as administrator. Read the rest of the message: it says if a language pack is missing. |
| "… Windows has no language pack with text recognition" | Open the Windows settings, then **Time & language** and **Language**. Add your language. Then try again. |
| "This window does not say what it shows" | A password cannot be ruled out there, so nothing becomes bold by itself. You can [choose an area](#programs-that-do-not-share-their-text). |
| "Password fields cannot be recognised in this window" | Is there a password in your area? Then press **Ctrl+Shift+F10** to lift it. If not, just wait. |
| "BoldingText could not find out what this window shows" | The program did not answer properly, or it runs as administrator. Nothing becomes bold there, also not in an area. Try again a little later. |
| "There is no text of this window in the selected area" | Move the window into the area, or press **Ctrl+Shift+F10** to lift the area. |
| "The text here stays as it is" | The font or the colours are too hard to match. Try another page. |
| Only some words are bold | This is normal. See [What it cannot do](#what-it-cannot-do). |
| It distracts you | Choose a shorter **Length** or a lighter **Weight**, or turn it off. |

Found a mistake? You can [report it](https://github.com/NiklasVelo/BoldingText/issues). You need a GitHub account for
this. Everyone can read what you write there, so leave out anything private.

## Your privacy

Everything stays on your computer.

- BoldingText does not use the internet. It has no account and collects nothing about you.
- It looks at the text and the picture of the window you are reading. Both are held in memory only and are never saved.
- If a program does not share its text, Windows recognises it in that picture, on your computer.
- It does not read password fields that Windows knows. They are erased from the picture before any text is recognised.
- If a window does not say what it shows, no text is recognised there, unless you choose an area. A password you can see in
  that area is then read, too, but only on your computer.
- It saves one small file, with your settings: length, weight and the two shortcuts. A selected area is not saved.
- It does not change the other program or your documents.

Windows itself may check a downloaded file with Microsoft before the first start. BoldingText has no part in that.
