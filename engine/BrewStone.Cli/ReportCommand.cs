using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Cli;

/// <summary>
/// Shows how much of a format is playable: which cards are implemented
/// (vanilla or with behaviour) and which still need work.
/// </summary>
internal static class ReportCommand
{
    public static int Run(Options options)
    {
        var format = options.Format;
        var build = format?.Build;
        string? cachedData = null;
        if (build is not null && !options.Has("data"))
        {
            var locale = options.Get("lang", "enUS");
            cachedData = Path.Combine("cards-cache", CardDataDownloader.FileName(build, locale));
            if (!File.Exists(cachedData) && !options.Has("lang"))
            {
                var russianData = Path.Combine("cards-cache", CardDataDownloader.FileName(build, "ruRU"));
                if (File.Exists(russianData))
                    cachedData = russianData;
            }
            if (!File.Exists(cachedData))
            {
                Console.Error.WriteLine($"Card data for build {build} is missing. Run 'import --format {format!.Id} --lang {locale}' or pass --data.");
                return 1;
            }
        }

        var (cards, dataReport) = options.LoadCards(cachedData);
        if (build is not null)
        {
            if (cards.DataBuild is null)
                Console.WriteLine($"Card data has no build label. Coverage for build {build} is unverified.");
            else if (cards.DataBuild != build)
                throw new ArgumentException($"Card data is from build {cards.DataBuild}, but format '{format!.Id}' needs build {build}.");
        }

        if (format?.IsInDevelopment == true)
            Console.WriteLine("In development: imported data and partial card coverage do not make this format ready to play.");

        if (dataReport is not null)
        {
            Console.WriteLine($"Card data: {dataReport.Added.Count} new cards, {dataReport.Updated.Count} merged with our behaviour.");
            if (dataReport.Differences.Count > 0)
            {
                Console.WriteLine($"Differences between our behaviour files and the data (the data wins): {dataReport.Differences.Count}");
                foreach (var difference in dataReport.Differences)
                    Console.WriteLine($"  {difference}");
            }

            if (dataReport.Broken.Count > 0)
            {
                Console.WriteLine($"Behaviour that doesn't fit this data (the cards stay unimplemented): {dataReport.Broken.Count}");
                foreach (var broken in dataReport.Broken)
                    Console.WriteLine($"  {broken.Card.Id} ({broken.Card.Name}): {broken.Error}");
            }

            if (dataReport.WithoutData.Count > 0)
            {
                Console.WriteLine($"Behaviour without card data (wrong id or another build): {dataReport.WithoutData.Count}");
                foreach (var card in dataReport.WithoutData)
                    Console.WriteLine($"  {card.Id} ({card.Name})");
            }
        }

        var importedPool = build is not null && dataReport is not null;
        var candidates = importedPool ? dataReport!.Added.Concat(dataReport.Updated) : cards.All;
        var pool = candidates
            .Where(DeckRules.IsDeckable)
            .Where(c => format is null || format.Allows(c))
            .ToList();

        var title = format?.Name ?? "All collectible cards";
        var implemented = pool.Count(c => c.IsImplemented);
        Console.WriteLine();
        Console.WriteLine($"{title}: {implemented} of {pool.Count} cards implemented ({Percent(implemented, pool.Count)}).");
        if (importedPool)
        {
            var implementedFromData = dataReport!.Added.Count(c => c.IsImplemented && DeckRules.IsDeckable(c) && format!.Allows(c));
            Console.WriteLine($"  {implementedFromData} implemented from imported data, {implemented - implementedFromData} with behaviour definitions.");
        }

        foreach (var set in pool.GroupBy(c => c.Set).OrderBy(g => g.Key))
        {
            var done = set.Count(c => c.IsImplemented);
            Console.WriteLine($"  {set.Key,-14} {done,4} / {set.Count(),-4} {Percent(done, set.Count())}");
        }

        var missing = pool.Where(c => !c.IsImplemented).ToList();
        if (missing.Count == 0)
            return 0;

        if (!options.Has("list"))
        {
            Console.WriteLine();
            Console.WriteLine("Add --list to see the cards that still need behaviour.");
            return 0;
        }

        foreach (var cardClass in missing.GroupBy(c => c.Class).OrderBy(g => g.Key))
        {
            Console.WriteLine();
            Console.WriteLine($"{cardClass.Key}:");
            foreach (var card in cardClass.OrderBy(c => c.Cost).ThenBy(c => c.Name))
                Console.WriteLine($"  {card.Id,-14} {card.Cost,2}  {card.Name} — {card.Text}");
        }

        return 0;
    }

    private static string Percent(int part, int total) => total == 0 ? "-" : $"{100 * part / total}%";
}
