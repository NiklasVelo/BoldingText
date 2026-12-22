using System.IO.Compression;
using System.Security.Cryptography;
using BoldingText.Pack;

namespace BoldingText.Core.Tests;

public sealed class PackageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("BoldingText").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Same_files_give_the_same_zip_whatever_their_time_and_order()
    {
        var first = Folder("first", ("b.txt", "2"), ("a.txt", "1"), ("sub/c.txt", "3"));
        var second = Folder("second", ("sub/c.txt", "3"), ("a.txt", "1"), ("b.txt", "2"));
        File.SetLastWriteTimeUtc(Path.Combine(second, "a.txt"), new DateTime(2001, 2, 3, 0, 0, 0, DateTimeKind.Utc));

        Package.Create(first, InRoot("first.zip"));
        Package.Create(second, InRoot("second.zip"));

        Assert.Equal(File.ReadAllBytes(InRoot("first.zip")), File.ReadAllBytes(InRoot("second.zip")));
        using var zip = ZipFile.OpenRead(InRoot("first.zip"));
        Assert.Equal(["a.txt", "b.txt", "sub/c.txt"], zip.Entries.Select(entry => entry.FullName));
    }

    [Fact]
    public void The_hash_file_fits_the_zip()
    {
        var hash = Package.Create(Folder("files", ("a.txt", "1")), InRoot("new/app.zip"));

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(InRoot("new/app.zip")))), hash);
        Assert.Equal($"{hash}  app.zip\n", File.ReadAllText(InRoot("new/app.zip.sha256")));
    }

    [Fact]
    public void A_folder_equals_the_zip_made_from_it()
    {
        var folder = Folder("files", ("a.txt", "1"), ("sub/b.txt", "2"));
        Package.Create(folder, InRoot("app.zip"));

        Assert.Empty(Package.Compare(folder, InRoot("app.zip")));
    }

    [Fact]
    public void Every_difference_is_named()
    {
        var first = Folder("first", ("changed", "1"), ("gone", "1"), ("same", "1"));
        var second = Folder("second", ("changed", "2"), ("new", "1"), ("same", "1"));

        Assert.Equal(
            ["Different: changed", "Only in the first: gone", "Only in the second: new"], Package.Compare(first, second));
    }

    [Fact]
    public void An_empty_folder_is_an_error()
    {
        var empty = Folder("empty");

        Assert.Throws<InvalidDataException>(() => Package.Create(empty, InRoot("app.zip")));
        Assert.Throws<InvalidDataException>(() => Package.Compare(empty, empty));
    }

    private string InRoot(string name) => Path.Combine(_root, name);

    private string Folder(string name, params (string Name, string Content)[] files)
    {
        var folder = Directory.CreateDirectory(InRoot(name)).FullName;
        foreach (var file in files)
        {
            var path = Path.Combine(folder, file.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Content);
        }

        return folder;
    }
}
