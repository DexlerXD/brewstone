using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>A decoded Hearthstone deck code: hero and cards as dbfIds.</summary>
public sealed record DeckList(int Format, IReadOnlyList<int> HeroDbfIds, IReadOnlyList<(int DbfId, int Count)> Cards)
{
    public const int FormatWild = 1;
    public const int FormatStandard = 2;
}

/// <summary>
/// Hearthstone deck codes ("deckstrings"): the base64 strings you copy from the game
/// or from deck guides. Format: base64 of varints —
/// 0, version 1, format, heroes, cards with 1 copy, cards with 2 copies, cards with n copies.
/// </summary>
public static class DeckCode
{
    public static DeckList Decode(string code)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(ExtractCode(code));
        }
        catch (FormatException)
        {
            throw new FormatException("That doesn't look like a deck code.");
        }

        var position = 0;
        int Next()
        {
            var result = 0;
            var shift = 0;
            while (true)
            {
                if (position >= bytes.Length)
                    throw new FormatException("The deck code is cut off.");

                var b = bytes[position++];
                result |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return result;

                shift += 7;
                if (shift > 28)
                    throw new FormatException("The deck code is broken.");
            }
        }

        if (Next() != 0)
            throw new FormatException("The deck code is broken.");
        if (Next() != 1)
            throw new FormatException("Unsupported deck code version.");

        var format = Next();
        var heroes = Enumerable.Range(0, Next()).Select(_ => Next()).ToList();

        var cards = new List<(int, int)>();
        cards.AddRange(Enumerable.Range(0, Next()).Select(_ => (Next(), 1)));
        cards.AddRange(Enumerable.Range(0, Next()).Select(_ => (Next(), 2)));
        var many = Next();
        for (var i = 0; i < many; i++)
            cards.Add((Next(), Next()));

        return new DeckList(format, heroes, cards);
    }

    public static string Encode(DeckList deck)
    {
        var bytes = new List<byte>();
        void Write(int value)
        {
            var v = (uint)value;
            do
            {
                var b = (byte)(v & 0x7F);
                v >>= 7;
                bytes.Add(v != 0 ? (byte)(b | 0x80) : b);
            } while (v != 0);
        }

        Write(0);
        Write(1);
        Write(deck.Format);
        Write(deck.HeroDbfIds.Count);
        foreach (var hero in deck.HeroDbfIds)
            Write(hero);

        var sorted = deck.Cards.OrderBy(c => c.DbfId).ToList();
        foreach (var group in new[] { sorted.Where(c => c.Count == 1), sorted.Where(c => c.Count == 2) })
        {
            var ids = group.ToList();
            Write(ids.Count);
            foreach (var (dbfId, _) in ids)
                Write(dbfId);
        }

        var many = sorted.Where(c => c.Count > 2).ToList();
        Write(many.Count);
        foreach (var (dbfId, count) in many)
        {
            Write(dbfId);
            Write(count);
        }

        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>
    /// Builds a player setup from a deck code using the given cards (which must
    /// include imported data, since deck codes use Hearthstone's dbfIds).
    /// Alternative hero portraits are replaced by the class's basic hero.
    /// </summary>
    public static PlayerSetup ToPlayerSetup(string code, CardDatabase cards, string playerName)
    {
        var list = Decode(code);
        var unknown = new List<int>();

        CardDefinition? Find(int dbfId)
        {
            if (cards.TryGetByDbfId(dbfId, out var card))
                return card;
            unknown.Add(dbfId);
            return null;
        }

        var hero = list.HeroDbfIds.Count > 0 ? Find(list.HeroDbfIds[0]) : null;
        var deck = list.Cards
            .SelectMany(c => Enumerable.Repeat(Find(c.DbfId), c.Count))
            .OfType<CardDefinition>()
            .ToList();

        if (unknown.Count > 0)
        {
            throw new ArgumentException(
                $"Unknown cards in the deck code (dbfId {string.Join(", ", unknown.Distinct())}). "
                + "Import card data for the right game build first.");
        }

        if (hero is null || hero.Type != CardType.Hero)
            throw new ArgumentException("The deck code has no hero.");

        if (hero.HeroPowerId is null)
        {
            hero = cards.All
                .Where(h => h.Type == CardType.Hero && h.Class == hero.Class && h.HeroPowerId is not null && h.Cost == 0)
                .OrderBy(h => h.Id, StringComparer.Ordinal)
                .FirstOrDefault()
                ?? throw new ArgumentException($"No playable {hero.Class} hero.");
        }

        return new PlayerSetup { Name = playerName, Hero = hero, Deck = deck };
    }

    /// <summary>Accepts a bare code or a whole pasted deck list with "### name" and "# ..." comment lines.</summary>
    private static string ExtractCode(string text) =>
        text.Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0 && !line.StartsWith('#'))
        ?? "";
}
