using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>Random legal decks of implemented cards, for testing a lot of cards quickly.</summary>
public static class RandomDeck
{
    /// <summary>
    /// The basic hero of a class: a starting hero (no cost) with a hero power, preferring the
    /// collectible one, so Lord Jaraxxus (EX1_323h) never stands in for Gul'dan.
    /// </summary>
    public static CardDefinition? HeroFor(CardDatabase cards, CardClass heroClass) =>
        cards.All
            .Where(h => h.Type == CardType.Hero && h.Class == heroClass && h.HeroPowerId is not null && h.Cost == 0
                        && h.IsImplemented && !h.IsAwaitingData)
            .OrderByDescending(h => h.Collectible)
            .ThenByDescending(h => h.Id.StartsWith("HERO_", StringComparison.Ordinal))
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>
    /// 30 random cards a hero of the class can use: implemented, collectible, allowed in the
    /// format (if given), at most 2 copies and 1 of a legendary. About half are class cards.
    /// </summary>
    public static PlayerSetup Build(CardDatabase cards, CardClass heroClass, string playerName, GameFormat? format, int seed)
    {
        var hero = HeroFor(cards, heroClass)
            ?? throw new ArgumentException($"No playable {heroClass} hero in the card data.");

        var pool = cards.All
            .Where(c => DeckRules.IsDeckable(c) && c.IsImplemented && c.IsUsableBy(heroClass))
            .Where(c => c.StartingDeckPool is null)
            .Where(c => format is null || format.Allows(c))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

        var random = new Random(seed);
        var classCards = pool.Where(c => c.Class != CardClass.Neutral || c.Classes.Count > 0).ToList();
        var neutral = pool.Where(c => c.Class == CardClass.Neutral && c.Classes.Count == 0).ToList();
        var deck = new List<CardDefinition>();

        void Fill(List<CardDefinition> from, int upTo)
        {
            var shuffled = from.OrderBy(_ => random.Next()).ToList();
            foreach (var card in shuffled)
            {
                if (deck.Count >= upTo)
                    return;
                var copies = card.Rarity == Rarity.Legendary ? 1 : 2;
                for (var i = 0; i < copies && deck.Count < upTo; i++)
                    deck.Add(card);
            }
        }

        Fill(classCards, 15);
        Fill(neutral, DeckRules.DeckSize);
        Fill(classCards.Concat(neutral).Where(c => deck.All(d => d.Id != c.Id)).ToList(), DeckRules.DeckSize);

        return new PlayerSetup
        {
            Name = playerName,
            Hero = hero,
            Deck = deck.OrderBy(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal).ToList(),
        };
    }
}
