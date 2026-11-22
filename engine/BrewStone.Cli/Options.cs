using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Cli;

/// <summary>"--name value" command line options.</summary>
internal sealed class Options
{
    private readonly Dictionary<string, string> _values = new();

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--"))
                throw new ArgumentException($"Unexpected argument '{args[i]}'.");

            var name = args[i][2..];
            var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--");
            options._values[name] = hasValue ? args[++i] : "true";
        }

        return options;
    }

    public string? Get(string name) => _values.GetValueOrDefault(name);

    public string Get(string name, string defaultValue) => _values.GetValueOrDefault(name) ?? defaultValue;

    public bool Has(string name) => _values.ContainsKey(name);

    /// <summary>The format from --format, or null.</summary>
    public GameFormat? Format => Get("format") is { } formatId ? GameFormat.Get(formatId) : null;

    /// <summary>
    /// Built-in cards as they work in the --format's patch (the default format's without it), plus
    /// custom cards from --cards (behaviour), plus card data from --data (a file or directory, e.g.
    /// an imported HearthstoneJSON snapshot of the format's build).
    /// </summary>
    public (CardDatabase Cards, CardDataReport? Report) LoadCards(string? defaultData = null)
    {
        var cards = Format is { } format ? CardDatabase.ForFormat(format) : CardDatabase.Default;

        if (Get("cards") is { } customCards)
            cards = cards.WithDirectory(customCards);

        if ((Get("data") ?? defaultData) is not { } data)
            return (cards, null);

        var (merged, report) = Directory.Exists(data)
            ? cards.WithCardDataDirectory(data)
            : cards.WithCardData((Path.GetFileName(data), File.ReadAllText(data)));
        return (merged, report);
    }
}
