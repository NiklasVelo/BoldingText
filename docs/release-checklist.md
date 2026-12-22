# Checklist for the first release

The release workflow only prepares. It never publishes: a person does that in the last part.

## 1. Before

- [ ] In the settings of the repository, **Private vulnerability reporting** is on.
      [SECURITY.md](../SECURITY.md) points to it.
- [ ] `global.json` names the newest .NET 10 SDK. The download contains the .NET runtime of this SDK, so an old one brings
      known security holes with it. After a change, run all tests again.
- [ ] `Version` in `Directory.Build.props` is right. It is the only place.
- [ ] `CHANGELOG.md` has a section for this version with the date instead of "not released yet".
- [ ] README and both guides describe what this version does, and nothing it does not do.
- [ ] The promises about privacy in the README, both guides and [SECURITY.md](../SECURITY.md) fit what
      [Text recognition](text-recognition.md) describes.
- [ ] No text promises an effect or makes a medical claim. The note about France is in the README.
- [ ] The build workflow is green on the last commit of `main`.

## 2. Trial run

To try out a change to the release workflow itself, push it to a branch named like `aris/release-probe`. This runs
everything except the draft, with read access only, and shows version, sizes and SHA-256 on the page of the run. It does
not replace the steps here.

- [ ] Start the workflow **Release** by hand on `main`, with **draft** switched off.
- [ ] It is green, and the start test shows no `GAP`. If it shows `NOT RUN` for the text recognition, the runner had no language
      pack. Then nothing has tested it yet, and part 3 is the only test.
- [ ] Download the artifact `release` and take the ZIP out of it.

## 3. Test on a real Windows PC (required)

**Without this test there is no release.** The start test runs on a server without a person in front of it. Use a PC that
is used every day, and the ZIP from the trial run.

- [ ] Follow the [user guide](user-guide.md) step by step, as if you did not know the program. Everything looks as
      described, including the warning from Windows.
- [ ] It starts on a PC **without** .NET.
- [ ] Notepad and Edge: switch on and off, scroll, type, change the window, move and minimise it.
- [ ] The words lie exactly on the original, also with display scaling such as 125 or 150 percent, and on a second monitor.
- [ ] The symbol near the clock: colour, menu, double-click.
- [ ] Every setting works and is still there after a restart.
- [ ] A password field stays untouched.
- [ ] Text recognition: in a program that does not share its text, the words become bold after a few seconds, and old
      bold letters are gone soon after scrolling. A password field in such a window stays untouched.
- [ ] A window that does not say what it shows, such as a remote desktop or a game, only leads to the message. In an area
      selected there, the hint comes first, and the words become bold after it has gone. Lifting the area while the hint is
      there keeps everything as it is. The hint does not come back when the window changes.
- [ ] A program that runs as administrator only leads to a message, also with a selected area.
- [ ] Without a Windows language pack for text recognition, the message says so.
- [ ] The area: draw it with **Ctrl+Shift+F10**, cancel with **Esc**, lift it, and the same from the menu near the clock.
      Also on a second monitor. Another window is emphasised as a whole; back in the first, the area is still there. After **Quit** and a new start, it is gone.
- [ ] A window that half covers the text: the visible part of the lines stays bold, and nothing is drawn on that window.
- [ ] Read with it for a while. It does not get in the way, and the PC stays fast.
- [ ] After **Quit**, the bold letters and the symbol are gone.
- [ ] Write down the Windows version, the scaling and what you noticed.

If something is wrong, fix it and begin again with part 1.

## 4. Draft

- [ ] Nothing has changed on `main` since the trial run.
- [ ] Start **Release** on `main` again, with **draft** switched on.
- [ ] The ZIP of the draft has the same files as the tested one (`compare` in
      [Reproducible builds](reproducible-builds.md)).
- [ ] The draft has the ZIP, the `.sha256` file and the right text.
- [ ] Build it once more on another computer with Windows and compare. If the result is not the one described in
      [Reproducible builds](reproducible-builds.md), find out why before you go on.

## 5. Publish

- [ ] The owner of the project decides to publish and does it by hand in the draft. Only this creates the tag.
- [ ] Download the published ZIP, check its SHA-256 and start it once.
- [ ] Afterwards, change the README: it still says that there is no finished download.
