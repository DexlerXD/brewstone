using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Loading;

namespace BrewStone.Engine.Cards;

/// <summary>Thrown when card data can't be loaded. Contains every problem found.</summary>
public sealed class CardDataException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public CardDataException(IReadOnlyList<string> errors)
        : base("Card data has errors:" + Environment.NewLine + string.Join(Environment.NewLine, errors))
    {
        Errors = errors;
    }
}

/// <summary>
/// An immutable set of card definitions. Built-in sets are embedded in the engine
/// (<see cref="Default"/>); custom cards are added with <see cref="With"/>
/// or <see cref="WithDirectory"/>, which return a new database.
/// </summary>
public sealed class CardDatabase
{
    private static readonly Lazy<CardDatabase> BuiltIn = new(LoadBuiltIn);

    private readonly Dictionary<string, CardDefinition> _cards;

    /// <summary>All built-in cards.</summary>
    public static CardDatabase Default => BuiltIn.Value;

    public static CardDatabase Empty { get; } = new(new Dictionary<string, CardDefinition>());

    private CardDatabase(Dictionary<string, CardDefinition> cards)
    {
        _cards = cards;
    }

    public IReadOnlyCollection<CardDefinition> All => _cards.Values;

    public int Count => _cards.Count;

    public CardDefinition Get(string id) =>
        _cards.TryGetValue(id, out var card)
            ? card
            : throw new KeyNotFoundException($"Unknown card id '{id}'.");

    public bool TryGet(string id, [NotNullWhen(true)] out CardDefinition? card) => _cards.TryGetValue(id, out card);

    /// <summary>
    /// Returns a new database with the cards from the given JSON sources added.
    /// Cards may reference each other across sources. Throws <see cref="CardDataException"/>
    /// listing every problem if anything is wrong.
    /// </summary>
    public CardDatabase With(params (string Name, string Json)[] sources)
    {
        var errors = new List<string>();
        var loader = new CardLoader(errors);
        var cards = new Dictionary<string, CardDefinition>(_cards);
        var added = new List<CardDefinition>();

        foreach (var (name, json) in sources)
        {
            foreach (var card in loader.ParseFile(json, name))
            {
                if (!cards.TryAdd(card.Id, card))
                {
                    errors.Add($"{name}: duplicate card id '{card.Id}'");
                    continue;
                }

                added.Add(card);
            }
        }

        var result = new CardDatabase(cards);
        foreach (var card in added)
            errors.AddRange(result.Link(card).Select(e => $"{card.Id} ({card.Name}): {e}"));

        if (errors.Count > 0)
            throw new CardDataException(errors);

        return result;
    }

    /// <summary>Adds every *.json file in a directory (recursively), in path order.</summary>
    public CardDatabase WithDirectory(string path)
    {
        var sources = Directory
            .EnumerateFiles(path, "*.json", SearchOption.AllDirectories)
            .OrderBy(file => file, StringComparer.Ordinal)
            .Select(file => (Path.GetRelativePath(path, file), File.ReadAllText(file)))
            .ToArray();

        return With(sources);
    }

    private IEnumerable<string> Link(CardDefinition card)
    {
        var effects = card.OnPlay
            .Concat(card.Deathrattle)
            .Concat(card.Triggers.SelectMany(t => t.Effects));

        foreach (var error in effects.SelectMany(e => e.Link(this)))
            yield return error;

        if (card.HeroPowerId is { } heroPowerId)
        {
            if (!TryGet(heroPowerId, out var heroPower))
                yield return $"unknown hero power '{heroPowerId}'";
            else if (heroPower.Type != CardType.HeroPower)
                yield return $"'{heroPowerId}' is not a hero power";
            else
                card.HeroPower = heroPower;
        }
    }

    private static CardDatabase LoadBuiltIn()
    {
        var assembly = typeof(CardDatabase).Assembly;
        var sources = assembly
            .GetManifestResourceNames()
            .Where(name => name.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => (ShortName(name), ReadResource(assembly, name)))
            .ToArray();

        return Empty.With(sources);
    }

    // "BrewStone.Engine.Data.Cards.basic.json" -> "basic.json"
    private static string ShortName(string resourceName)
    {
        var withoutExtension = resourceName[..^".json".Length];
        return withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..] + ".json";
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
