using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>Deck building rules: 30 cards, up to 2 copies (1 for legendaries), class and format.</summary>
public static class DeckRules
{
    public const int DeckSize = 30;

    /// <summary>Returns everything wrong with the deck; an empty list means it's legal.</summary>
    public static IReadOnlyList<string> Validate(
        CardDefinition hero, IReadOnlyList<CardDefinition> deck, GameFormat? format = null)
    {
        var problems = new List<string>();

        if (hero.Type != CardType.Hero)
            problems.Add($"{hero.Name} is not a hero.");
        if (deck.Count != DeckSize && !(deck.Count == 1 && deck[0].StartingDeckPool is not null))
            problems.Add($"A deck needs {DeckSize} cards, this one has {deck.Count}.");
        if (deck.Count != 1 && deck.FirstOrDefault(c => c.StartingDeckPool is not null) is { } generator)
            problems.Add($"A deck containing {generator.Name} must contain only that card.");

        foreach (var group in deck.GroupBy(c => c.Id))
        {
            var card = group.First();
            var copies = group.Count();
            var limit = card.Rarity == Rarity.Legendary ? 1 : 2;

            if (copies > limit)
                problems.Add($"{card.Name}: {copies} copies, at most {limit} allowed.");
            if (!IsDeckable(card))
                problems.Add($"{card.Name} can't be put in a deck.");
            if (!card.IsUsableBy(hero.Class))
                problems.Add($"{card.Name} is a {card.Class} card.");
            if (!card.IsImplemented)
                problems.Add($"{card.Name} isn't implemented yet.");
            if (format is not null && !format.Allows(card))
                problems.Add($"{card.Name} ({card.Set}) is not allowed in {format.Name}.");
        }

        return problems;
    }

    /// <summary>
    /// Collectible cards except starting heroes (heroes with no cost); Death Knight
    /// hero cards from Knights of the Frozen Throne cost mana and are deckable.
    /// </summary>
    public static bool IsDeckable(CardDefinition card) =>
        card.Collectible
        && !card.IsAwaitingData
        && card.Type is not CardType.HeroPower
        && !(card.Type == CardType.Hero && card.Cost == 0);
}
