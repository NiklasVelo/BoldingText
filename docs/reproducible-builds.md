# Reproducible builds

Anyone can build the published files again from the source and check whether they are the same. If they are, the download
contains what the source says.

## Build it again

You need Git and exactly the .NET SDK named in [`global.json`](../global.json). Another version brings another .NET
runtime and another compiler, so the files would differ. The `dotnet` command refuses to build if this version is
missing. All versions are on the [.NET download page](https://dotnet.microsoft.com/download/dotnet/10.0).

Replace `0.1.0` with the version you want to check:

```
git clone --branch v0.1.0 https://github.com/NiklasVelo/BoldingText.git
cd BoldingText
dotnet publish src/BoldingText.App -c Release -r win-x64 --self-contained true -o publish/win-x64
```

## Compare

Put the downloaded ZIP into the folder of the repository. Then compare the files in it with yours:

```
dotnet run --project tools/BoldingText.Pack -- compare BoldingText-0.1.0-win-x64.zip publish/win-x64
```

It prints `Equal`, or the name of every file that differs or is missing.

To check only that the download is complete and unchanged, compare its SHA-256 with the one on the release page. In
PowerShell:

```
Get-FileHash BoldingText-0.1.0-win-x64.zip
```

To make the same kind of ZIP yourself:

```
dotnet run --project tools/BoldingText.Pack -- pack publish/win-x64 my-build.zip
```

## What makes it work

- `global.json` allows one SDK version only. The SDK decides which .NET runtime goes into the download.
- `packages.lock.json` holds the exact version and hash of every NuGet package. The app and its library use none; only
  the tests do. On GitHub, a build stops if a lock file does not fit.
- The compiler works deterministically, and the folder of the repository is replaced by `/_/`.
- Nothing about the Git repository is written into the files. A clone, a fork and a ZIP of the source give the same
  result.
- The version is set in one place, `Version` in `Directory.Build.props`.
- `BoldingText.Pack` sorts the files in the ZIP and gives all of them the date 1 January 1980.

## What was checked, and what was not

| Comparison | Result |
| --- | --- |
| Builds on one Linux computer: in different folders, without and with Git, with and without the settings for GitHub | Every file equal, and the ZIPs too |
| Two builds in different folders on one Windows runner | A step of the [build workflow](../.github/workflows/build.yml); it fails if they differ |
| A build on Windows and a build on Linux | Not checked. Compare builds from the same system. |
| Two different computers | Not checked yet |

Known limits:

- **The ZIP itself can differ although all files in it are equal.** It records whether Windows or another system made it,
  and the compression may depend on the processor. Compare the files inside, as shown above, not the hash of your own ZIP.
- **The .NET runtime is taken as it is.** Most of the files in the download come from Microsoft's packages on nuget.org.
  The SDK fixes their version, but they are not in the lock files, and they are not built from source here.
- A signature would change the exe. The files are not signed at present.
