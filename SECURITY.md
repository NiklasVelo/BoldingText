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
- Password fields that Windows knows are not read, not even in a selected area. For text recognition, they and everything
  that could be one are erased from the picture first.
- In a window that does not say what it shows, nothing is recognised unless the user selects an area there. Before the first
  time, a hint says that a password in that area would be read, too. If asking the window fails or takes too long, that does
  not count as such a window, and nothing is recognised.

A password that can be seen in an area the user has selected in such a window is read, but only in memory. That is known and
not a security problem. How this works and where it ends: [docs/text-recognition.md](docs/text-recognition.md#passwords-and-other-protected-content).

## Supported versions

Only the newest version gets fixes. The download contains its own copy of .NET, which Windows Update does not update. A
security update of .NET therefore needs a new version of BoldingText.

The files are not signed. Download them only from the
[release page](https://github.com/NiklasVelo/BoldingText/releases). You can compare the SHA-256 or
[build them again yourself](docs/reproducible-builds.md).
