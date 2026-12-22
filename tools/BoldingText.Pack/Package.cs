using System.IO.Compression;
using System.Security.Cryptography;

namespace BoldingText.Pack;

/// <summary>Packs a published folder so that the same files give the same ZIP, and compares two builds.</summary>
public static class Package
{
    /// <summary>The earliest time a ZIP can hold. The real times differ with every build.</summary>
    private static readonly DateTimeOffset FixedTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>An ordinary file that everybody may read, for systems that ask. Windows ignores it.</summary>
    private const int FileMode = unchecked((int)0x81A40000);

    /// <summary>Writes the ZIP and, next to it, its SHA-256 in the format of <c>sha256sum</c>. Returns the hash.</summary>
    public static string Create(string folder, string zipPath)
    {
        var files = FilesIn(folder);
        if (files.Count == 0)
        {
            throw new InvalidDataException($"There are no files in {folder}.");
        }

        if (Path.GetDirectoryName(Path.GetFullPath(zipPath)) is { } target)
        {
            Directory.CreateDirectory(target);
        }

        using (var zip = new ZipArchive(File.Create(zipPath), ZipArchiveMode.Create))
        {
            foreach (var (name, path) in files)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = FixedTime;
                entry.ExternalAttributes = FileMode;
                using var content = entry.Open();
                using var file = File.OpenRead(path);
                file.CopyTo(content);
            }
        }

        using var written = File.OpenRead(zipPath);
        var hash = Hash(written);
        File.WriteAllText(zipPath + ".sha256", $"{hash}  {Path.GetFileName(zipPath)}\n");
        return hash;
    }

    /// <summary>Compares the contents of two folders or ZIPs. Returns one line per difference, none if they are equal.</summary>
    public static IReadOnlyList<string> Compare(string first, string second)
    {
        var left = HashesOf(first);
        var right = HashesOf(second);
        var differences = new List<string>();
        foreach (var name in left.Keys.Union(right.Keys).Order(StringComparer.Ordinal))
        {
            if (!right.TryGetValue(name, out var rightHash))
            {
                differences.Add($"Only in the first: {name}");
            }
            else if (!left.TryGetValue(name, out var leftHash))
            {
                differences.Add($"Only in the second: {name}");
            }
            else if (leftHash != rightHash)
            {
                differences.Add($"Different: {name}");
            }
        }

        return differences;
    }

    private static Dictionary<string, string> HashesOf(string source)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Directory.Exists(source))
        {
            foreach (var (name, path) in FilesIn(source))
            {
                using var file = File.OpenRead(path);
                hashes.Add(name, Hash(file));
            }
        }
        else
        {
            using var zip = ZipFile.OpenRead(source);
            foreach (var entry in zip.Entries.Where(entry => !entry.FullName.EndsWith('/')))
            {
                using var content = entry.Open();
                if (!hashes.TryAdd(entry.FullName, Hash(content)))
                {
                    throw new InvalidDataException($"{entry.FullName} is in {source} twice.");
                }
            }
        }

        // Two empty sources would count as equal.
        return hashes.Count > 0 ? hashes : throw new InvalidDataException($"There are no files in {source}.");
    }

    /// <summary>All files with their names inside the ZIP, in an order that does not depend on the system.</summary>
    private static List<(string Name, string Path)> FilesIn(string folder) =>
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(path => (Name: Path.GetRelativePath(folder, path).Replace('\\', '/'), Path: path))
            .OrderBy(file => file.Name, StringComparer.Ordinal),
    ];

    private static string Hash(Stream content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
