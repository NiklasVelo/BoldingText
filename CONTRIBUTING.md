# Contributing

Thank you for helping. Reports from people who read with BoldingText are as welcome as code.

## Report a problem or an idea

Open an [issue](https://github.com/NiklasVelo/BoldingText/issues). It helps to know:

- what you did, what you expected and what happened,
- your version of Windows and the program you were reading in,
- the version of BoldingText (right-click `BoldingText.exe`, **Properties**, **Details**).

Issues are public. Please leave out private text, also in screenshots. For security problems, see
[SECURITY.md](SECURITY.md).

## Change something

1. For anything larger, open an issue first, so that no work is wasted.
2. Install the .NET SDK named in `global.json`. It has to be this version.
3. Make the change, with tests. What can be decided without Windows belongs in `BoldingText.Core`; see
   [docs/architecture.md](docs/architecture.md).
4. Run `dotnet test BoldingText.slnx`. Warnings count as errors.
5. Open a pull request that says what changes for the user.

A push to a branch named like `aris/release-probe` starts a trial run of the release. It never publishes anything.
Releases themselves start only by hand; see the [checklist](docs/release-checklist.md).

Commits are public, including the mail address in them. GitHub offers a `noreply` address if you want to keep yours
private.

## Rules that do not change

- Everything stays on the computer of the user: no network access, no telemetry.
- Text and pictures from the screen are never written to a file or a log. Known password fields are not read, and
  text recognition never gets to see them. If a password cannot be ruled out, nothing is recognised, except in an area the
  user has selected in a window that says nothing about its content, and only after the hint. A failed question is never
  taken for such a window.
- No promises about reading faster or better, and no medical claims, neither in the app nor in the documentation.
- Texts for users are short and plain.
- New packages only for a good reason. Commit the changed `packages.lock.json` with them.

Contributions are licensed under the [Apache License 2.0](LICENSE), like the rest of the project.
