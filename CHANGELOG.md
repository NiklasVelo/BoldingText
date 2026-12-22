# Changelog

The newest version comes first. The release workflow takes the text for a release from here.

## 0.1.0 (not released yet)

The first version, an early prototype.

- Emphasises the beginnings of words on top of the original text, in Notepad and on web pages in Microsoft Edge.
- Switches on and off with Ctrl+Shift+F9 and follows to the window in front.
- Recognises the text in windows that show text but do not share it. This uses the text recognition of Windows on the
  computer itself and needs a Windows language pack with it.
- Windows that do not say what they show, such as games and remote desktops, stay as they are, because a password could not
  be ruled out. In an area you select there yourself, the text is recognised and emphasised. A short hint comes before.
- Stays in one area of a window if wanted: Ctrl+Shift+F10 selects it and lifts it again. It counts only for that window and
  is kept until the window closes or the app ends.
- Emphasises the visible part of lines that another window partly covers.
- Settings for length, weight and both shortcuts, a window with sample text, and a symbol in the notification area.
- Works on the computer alone, without network access, and does not read password fields it knows. They are
  erased from a picture before its text is recognised.
