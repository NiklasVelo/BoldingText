# Changelog

The newest version comes first. The release workflow takes the text for a release from here.

## 0.1.0 (not released yet)

The first version, an early prototype.

- Emphasises the beginnings of words on top of the original text, in all visible windows on all monitors.
- One shortcut, Ctrl+Shift+F9, switches it on and off for the whole computer. New windows follow by themselves; windows
  without text stay as they are, without a message.
- Does not blink: the emphasis of a word stays as long as the word does, and goes only where the text has changed. Clicks into
  the window do not hide it either.
- Hides the emphasis of a window with the first turn of the mouse wheel or the first key that scrolls, and shows it again in
  the right place as soon as the text stands. Other windows keep theirs.
- No emphasis stays behind after fast scrolling, also not at the edge of or below another window.
- Recognises the text in windows that do not share it, such as games, by itself and in the whole window. This uses the text
  recognition of Windows on the computer itself and needs a Windows language pack with it.
- Emphasises the visible part of lines that another window partly covers.
- Settings for length, weight, the shortcut and whether screenshots show the emphasis, a window with sample text, and a
  symbol in the notification area.
- Works on the computer alone, without network access. While it is on, it reads the text of all visible windows, also
  passwords that can be seen. Nothing of it is saved.
- Needs Windows 10 version 2004 or newer.
