using BrewStone.Engine.Decks;
using BrewStone.Engine.Cards.Import;

namespace BrewStone.Cli;

/// <summary>
/// Downloads card data for a game build from HearthstoneJSON and converts it to our format
/// (see <see cref="CardDataDownloader"/>).
/// </summary>
internal static class ImportCommand
{
    public static async Task<int> Run(Options options)
    {
        // Default: the build of the default format.
        var build = options.Get("build", GameFormat.Default.Build ?? throw new InvalidOperationException("The default format has no build."));
        var locale = options.Get("lang", "enUS");
        var outDir = options.Get("out", "cards-cache");

        ConversionResult result;
        string path;

        if (options.Get("file") is { } file)
        {
            // Convert files downloaded by hand: --file cards.json [--english cards.enUS.json]
            var localized = await File.ReadAllTextAsync(file);
            var english = options.Get("english") is { } englishFile ? await File.ReadAllTextAsync(englishFile) : null;
            (result, path) = await CardDataDownloader.SaveAsync(localized, english, build, locale, outDir);
        }
        else
        {
            (result, path) = await CardDataDownloader.DownloadAsync(build, locale, outDir, Console.WriteLine);
        }

        Console.WriteLine($"Saved {result.Converted} cards to {path} ({result.Vanilla} vanilla).");
        if (result.Skipped.Count > 0)
        {
            var skipped = string.Join(", ", result.Skipped.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"));
            Console.WriteLine($"Skipped: {skipped}.");
        }

        Console.WriteLine($"Next: report --data {path} --format standard-2017-12");
        return 0;
    }
}
