using System.Text.Json.Serialization;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;

namespace BrewStone.Engine.Decks;

/// <summary>
/// Where a player's deck comes from, as chosen in a menu or lobby: a deck code, a random
/// deck of a class, or a starter deck. Plain data, so it can be sent over the network
/// and the deck built by whoever runs the game.
/// </summary>
/// <param name="Key">"code", "random-&lt;Class&gt;" (random-Mage...), "mage", "warlock" or "warrior".</param>
/// <param name="Code">The deck code (or a whole pasted deck list) when <paramref name="Key"/> is "code".</param>
public sealed record DeckSource(string Key, string Code = "")
{
    public const string CodeKey = "code";

    /// <summary>Every key, in menu order: a deck code, random decks of each class, starter decks.</summary>
    public static IReadOnlyList<string> Keys { get; } =
        new[] { CodeKey }
            .Concat(Enum.GetValues<CardClass>().Where(c => c != CardClass.Neutral).Select(c => $"random-{c}"))
            .Concat(new[] { "mage", "warlock", "warrior" })
            .ToList();

    /// <summary>For a random deck, its class.</summary>
    [JsonIgnore]
    public CardClass? RandomClass =>
        IsRandom && Enum.TryParse<CardClass>(Key[7..], ignoreCase: true, out var heroClass) ? heroClass : null;

    [JsonIgnore]
    public bool IsRandom => Key.StartsWith("random-", StringComparison.Ordinal);

    /// <summary>Builds the deck. Throws <see cref="ArgumentException"/> (or FormatException) with a readable message.</summary>
    public PlayerSetup Build(CardDatabase cards, string playerName, GameFormat? format, int seed)
    {
        if (IsRandom)
        {
            if (RandomClass is not { } heroClass || heroClass == CardClass.Neutral)
                throw new ArgumentException($"Unknown class in '{Key}'.");
            return RandomDeck.Build(cards, heroClass, playerName, format, seed);
        }

        return Key.ToLowerInvariant() switch
        {
            "mage" => StarterDecks.Mage(playerName, cards),
            "warlock" => StarterDecks.Warlock(playerName, cards),
            "warrior" => StarterDecks.Warrior(playerName, cards),
            CodeKey when Code.Trim().Length == 0 => throw new ArgumentException("Paste a deck code or pick another deck."),
            CodeKey => DeckCode.ToPlayerSetup(Code, cards, playerName),
            _ => throw new ArgumentException($"Unknown deck '{Key}'."),
        };
    }

    /// <summary>Builds the deck and checks it against the deck rules.</summary>
    /// <returns>The deck, or the problems with it.</returns>
    public (PlayerSetup? Setup, IReadOnlyList<string> Problems) TryBuild(CardDatabase cards, string playerName, GameFormat? format, int seed)
    {
        try
        {
            var setup = Build(cards, playerName, format, seed);
            var problems = DeckRules.Validate(setup.Hero, setup.Deck, format);
            return problems.Count == 0 ? (setup, problems) : (null, problems);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
        {
            return (null, new[] { e.Message });
        }
    }
}
