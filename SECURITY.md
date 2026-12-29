# Security

## Report a security problem

Please do not write about it in a public issue. Use the
[private report on GitHub](https://github.com/NiklasVelo/BoldingText/security/advisories/new) instead. Only the
maintainers can read it.

If that page is not available, open an [issue](https://github.com/NiklasVelo/BoldingText/issues) that says only that you
have found a security problem, without any details.

Helpful: the version, what an attacker could do, and the steps to see it. This is a small project, so an answer can take
some days.

## What counts

Above all, anything that breaks these promises:

- BoldingText does not use the network.
- Text and pictures from the screen are not written to disk or to a log.
- Text recognition runs on the computer itself.
- Which keys are pressed is neither kept nor logged. The app only notices that a key that can scroll was pressed, or that
  something was typed.

While it is switched on, BoldingText reads the text of all visible windows. **That includes passwords that can be seen on the
screen.** They are not treated differently from other text, stay in memory only, and never leave the computer. That is
intended and not a security problem. A way for this text to get into a file, a log, another program or the network would be
one. How it works: [docs/architecture.md](docs/architecture.md) and [docs/text-recognition.md](docs/text-recognition.md).

## Supported versions

Only the newest version gets fixes. The download contains its own copy of .NET, which Windows Update does not update. A
security update of .NET therefore needs a new version of BoldingText.

The files are not signed. Download them only from the
[release page](https://github.com/NiklasVelo/BoldingText/releases). You can compare the SHA-256 or
[build them again yourself](docs/reproducible-builds.md).
