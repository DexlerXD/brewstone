using BrewStone.Engine.Cards.Import;

namespace BrewStone.Cli;

/// <summary>
/// Downloads card data for a game build from HearthstoneJSON and converts it to our format.
/// The result is a local cache: card data belongs to Blizzard, so it's not committed.
/// </summary>
internal static class ImportCommand
{
    public static async Task<int> Run(Options options)
    {
        var build = options.Get("build", "22611");
        var locale = options.Get("lang", "enUS");
        var outDir = options.Get("out", "cards-cache");

        string localized;
        string? english;

        if (options.Get("file") is { } file)
        {
            // Convert files downloaded by hand: --file cards.json [--english cards.enUS.json]
            localized = await File.ReadAllTextAsync(file);
            english = options.Get("english") is { } englishFile ? await File.ReadAllTextAsync(englishFile) : null;
        }
        else
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("BrewStone-importer");

            localized = await Download(http, build, locale);
            english = locale == "enUS" ? null : await Download(http, build, "enUS");
        }

        var result = HearthstoneJsonConverter.Convert(localized, english, $"HearthstoneJSON {build} {locale}");

        Directory.CreateDirectory(outDir);
        var path = Path.Combine(outDir, $"hsjson-{build}-{locale}.json");
        await File.WriteAllTextAsync(path, result.Json);

        Console.WriteLine($"Saved {result.Converted} cards to {path} ({result.Vanilla} vanilla).");
        if (result.Skipped.Count > 0)
        {
            var skipped = string.Join(", ", result.Skipped.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"));
            Console.WriteLine($"Skipped: {skipped}.");
        }

        Console.WriteLine($"Next: report --data {path} --format standard-2017-12");
        return 0;
    }

    private static async Task<string> Download(HttpClient http, string build, string locale)
    {
        var url = HearthstoneJsonConverter.CardsUrl(build, locale);
        Console.WriteLine($"Downloading {url} ...");

        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(url);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new IOException($"Couldn't download {url}: {e.Message}");
        }

        using var _ = response;
        if (!response.IsSuccessStatusCode)
        {
            throw new IOException(
                $"HearthstoneJSON answered {(int)response.StatusCode} for build {build}, locale {locale}. "
                + "Check the build number and locale (enUS, ruRU, deDE...).");
        }

        return await response.Content.ReadAsStringAsync();
    }
}
