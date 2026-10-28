namespace BrewStone.Engine.Cards.Import;

/// <summary>
/// Downloads a game build's cards from HearthstoneJSON and converts them to our card data format.
/// The result is a local cache: card data belongs to Blizzard, so it's never committed.
/// </summary>
public static class CardDataDownloader
{
    /// <summary>File name the data for a build and locale is saved under.</summary>
    public static string FileName(string build, string locale) => $"hsjson-{build}-{locale}.json";

    /// <summary>Downloads, converts and saves the data. Returns the conversion result and the saved path.</summary>
    /// <param name="log">Progress messages ("Downloading ...").</param>
    public static async Task<(ConversionResult Result, string Path)> DownloadAsync(
        string build, string locale, string outDir, Action<string>? log = null, CancellationToken cancellation = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BrewStone-importer");

        var localized = await Download(http, build, locale, log, cancellation);
        var english = locale == "enUS" ? null : await Download(http, build, "enUS", log, cancellation);
        return await SaveAsync(localized, english, build, locale, outDir);
    }

    /// <summary>Converts already downloaded HearthstoneJSON files and saves the result.</summary>
    public static async Task<(ConversionResult Result, string Path)> SaveAsync(
        string localized, string? english, string build, string locale, string outDir)
    {
        var result = HearthstoneJsonConverter.Convert(localized, english, $"HearthstoneJSON {build} {locale}", build);
        Directory.CreateDirectory(outDir);
        var path = Path.Combine(outDir, FileName(build, locale));
        await File.WriteAllTextAsync(path, result.Json);
        return (result, path);
    }

    private static async Task<string> Download(
        HttpClient http, string build, string locale, Action<string>? log, CancellationToken cancellation)
    {
        var url = HearthstoneJsonConverter.CardsUrl(build, locale);
        log?.Invoke($"Downloading {url} ...");

        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(url, cancellation);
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

        return await response.Content.ReadAsStringAsync(cancellation);
    }
}
