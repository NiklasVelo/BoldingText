using BoldingText.Pack;

try
{
    switch (args)
    {
        case ["pack", var folder, var zip]:
            Console.WriteLine($"{Package.Create(folder, zip)}  {zip}");
            return 0;

        case ["compare", var first, var second]:
            var differences = Package.Compare(first, second);
            foreach (var line in differences)
            {
                Console.WriteLine(line);
            }

            Console.WriteLine(differences.Count == 0 ? "Equal: every file has the same content." : "Not equal.");
            return differences.Count == 0 ? 0 : 1;

        default:
            Console.Error.WriteLine("pack <folder> <zip>              writes the ZIP and <zip>.sha256");
            Console.Error.WriteLine("compare <folder|zip> <folder|zip>  compares the files inside");
            return 2;
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
