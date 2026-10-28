using System.Text.Json;
using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>
/// The result of reading a deck code.
/// </summary>
/// <param name="Setup">Hero and cards, ready for a game.</param>
/// <param name="Code">The deck as a December 2017 deck code (what the old game would show).</param>
/// <param name="Remapped">Cards that had today's ids (Core and Classic reprints) and were turned into the 2017 cards.</param>
/// <param name="HeroSkinReplaced">The hero was a portrait the 2017 data doesn't know; the class's basic hero is used.</param>
/// <param name="RepairedCode">The code looked damaged (mistyped or misread letters) and was fixed into this one.</param>
/// <param name="RepairedCharacters">How many characters the fix changed.</param>
public sealed record DeckImport(
    PlayerSetup Setup,
    string Code,
    int Remapped,
    bool HeroSkinReplaced,
    string? RepairedCode,
    int RepairedCharacters)
{
    /// <summary>
    /// Reads a deck code (or a pasted deck list). Accepts codes from today's Hearthstone:
    /// reprinted cards are mapped to their 2017 versions and new hero portraits to the class's
    /// hero. If the code doesn't make sense, tries to repair typos and look-alike letters
    /// (l/I/1, O/0, wrong case) and one missing or extra character.
    /// </summary>
    /// <exception cref="FormatException">Not a deck code, even after trying to repair it.</exception>
    /// <exception cref="ArgumentException">A code, but with cards the data doesn't have.</exception>
    /// <param name="format">
    /// When several repairs make sense, the one with more cards legal in this format wins
    /// (default: <see cref="GameFormat.Default"/>).
    /// </param>
    public static DeckImport Read(string text, CardDatabase cards, string playerName, GameFormat? format = null)
    {
        var code = DeckCode.Normalize(DeckCode.ExtractCode(text));
        var resolver = new Resolver(cards, format ?? GameFormat.Default);

        DeckCode.TryDecode(code, out var deck, out var decodeError);
        string? repaired = null;
        var repairs = 0;
        if (deck is null || !resolver.IsKnown(deck))
        {
            var fix = DeckCodeRepair.Find(code, resolver);
            if (fix is not null)
            {
                (repaired, repairs) = fix.Value;
                DeckCode.TryDecode(repaired, out deck, out _);
            }
        }

        if (deck is null)
            throw new FormatException("The deck code is damaged and couldn't be repaired.");

        return resolver.Build(deck, playerName, repaired, repairs);
    }

    /// <summary>Turns dbfIds into cards, including today's ids of reprinted cards.</summary>
    internal sealed class Resolver
    {
        private readonly CardDatabase _cards;

        private readonly GameFormat _format;

        public Resolver(CardDatabase cards, GameFormat format)
        {
            _cards = cards;
            _format = format;
        }

        public CardDefinition? Card(int dbfId, out bool remapped)
        {
            remapped = false;
            if (_cards.TryGetByDbfId(dbfId, out var card) && card.Type != CardType.HeroPower
                                                          && !(card.Type == CardType.Hero && card.Cost == 0))
                return card;

            if (Remap.Cards.TryGetValue(dbfId, out var old) && _cards.TryGetByDbfId(old, out card))
            {
                remapped = true;
                return card;
            }

            return null;
        }

        /// <summary>A card a deck may hold: collectible (not a token someone typed in by mistake).</summary>
        public bool IsDeckCard(int dbfId) => Card(dbfId, out _) is { Collectible: true };

        public CardDefinition? Hero(int dbfId, out bool skin)
        {
            skin = false;
            if (_cards.TryGetByDbfId(dbfId, out var hero) && hero.Type == CardType.Hero)
            {
                if (hero.HeroPowerId is not null && hero.Cost == 0)
                    return hero;
                skin = true;
                return RandomDeck.HeroFor(_cards, hero.Class);
            }

            if (Remap.Heroes.TryGetValue(dbfId, out var heroClass))
            {
                skin = true;
                return RandomDeck.HeroFor(_cards, heroClass);
            }

            return null;
        }

        public bool IsHero(int dbfId) => Hero(dbfId, out _) is not null;

        /// <summary>The card is known and legal in the format.</summary>
        public bool IsLegal(int dbfId) => Card(dbfId, out _) is { } card && _format.Allows(card);

        /// <summary>The hero and every card are known.</summary>
        public bool IsKnown(DeckList deck) =>
            deck.HeroDbfIds.Count == 1 && IsHero(deck.HeroDbfIds[0]) && deck.Cards.All(c => IsDeckCard(c.DbfId));

        public DeckImport Build(DeckList deck, string playerName, string? repaired, int repairs)
        {
            var unknown = new List<int>();
            var remapped = 0;
            var cards = new List<CardDefinition>();
            foreach (var (dbfId, count) in deck.Cards)
            {
                if (Card(dbfId, out var wasRemapped) is not { } card)
                {
                    unknown.Add(dbfId);
                    continue;
                }

                if (wasRemapped)
                    remapped += count;
                cards.AddRange(Enumerable.Repeat(card, count));
            }

            if (unknown.Count > 0)
            {
                throw new ArgumentException(
                    $"Unknown cards in the deck code (dbfId {string.Join(", ", unknown.Distinct())}). "
                    + "Import card data for the right game build first.");
            }

            if (deck.HeroDbfIds.Count == 0 || Hero(deck.HeroDbfIds[0], out var skin) is not { } hero)
                throw new ArgumentException("The deck code has no hero.");

            var setup = new PlayerSetup { Name = playerName, Hero = hero, Deck = cards };
            return new DeckImport(setup, DeckCode.FromSetup(setup), remapped, skin, repaired, repairs);
        }
    }

    /// <summary>Today's ids of cards reprinted after 2017, and today's hero portraits (Data/DeckCodes/remap.json).</summary>
    private static class Remap
    {
        public static readonly Dictionary<int, int> Cards = new();
        public static readonly Dictionary<int, CardClass> Heroes = new();

        static Remap()
        {
            var assembly = typeof(Remap).Assembly;
            var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("DeckCodes.remap.json", StringComparison.Ordinal));
            if (name is null)
                return;

            using var document = JsonDocument.Parse(CardDatabase.ReadResource(assembly, name));
            foreach (var card in document.RootElement.GetProperty("cards").EnumerateObject())
                Cards[int.Parse(card.Name)] = card.Value.GetInt32();
            foreach (var hero in document.RootElement.GetProperty("heroes").EnumerateObject())
            {
                if (Enum.TryParse<CardClass>(hero.Value.GetString(), ignoreCase: true, out var heroClass))
                    Heroes[int.Parse(hero.Name)] = heroClass;
            }
        }
    }
}

/// <summary>
/// Repairs deck codes that were mistyped or misread from a picture: tries look-alike characters
/// (l/I/1, O/0, wrong case...) and a missing or extra character, at most two changes, and keeps
/// a fix only if it gives a complete deck: a known hero and 30 known cards in the order the game writes them.
/// </summary>
internal static class DeckCodeRepair
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const int MaxEdits = 2;
    private const int MaxLookAlikeEdits = 6;
    private const int MaxNodes = 3_000_000;

    private static readonly Dictionary<char, string> LookAlikes = BuildLookAlikes();

    private static Dictionary<char, string> BuildLookAlikes()
    {
        var groups = new[] { "Il1i|", "O0oQD", "Ss5", "Zz2", "B8", "bG6", "gq9", "Tt7", "Aa4" };
        var result = new Dictionary<char, string>();
        foreach (var c in Alphabet)
        {
            var similar = new HashSet<char>();
            if (char.IsLetter(c))
                similar.Add(char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c));
            foreach (var group in groups.Where(g => g.Contains(c)))
            {
                foreach (var other in group)
                    similar.Add(other);
            }

            similar.Remove(c);
            result[c] = new string(similar.Where(Alphabet.Contains).ToArray());
        }

        return result;
    }

    public static (string Code, int Edits)? Find(string code, DeckImport.Resolver resolver)
    {
        if (code.Length < 12 || code.Length > 400 || code.Any(c => !Alphabet.Contains(c)))
            return null;

        // A missing or extra character is rare and expensive to look for; misread letters are common.
        for (var edits = 1; edits <= MaxEdits; edits++)
        {
            if (new Search(code, resolver, edits, insertions: true).Run() is { } found)
                return (found, edits);
        }

        for (var edits = MaxEdits + 1; edits <= MaxLookAlikeEdits; edits++)
        {
            if (new Search(code, resolver, edits, insertions: false).Run() is { } found)
                return (found, edits);
        }

        return null;
    }

    private sealed class Search
    {
        private readonly string _code;
        private readonly DeckImport.Resolver _resolver;
        private readonly int _maxEdits;
        private readonly bool _insertions;
        private readonly System.Text.StringBuilder _chars = new();
        private int _nodes;
        private readonly List<string> _found = new();

        public Search(string code, DeckImport.Resolver resolver, int maxEdits, bool insertions)
        {
            _code = code;
            _resolver = resolver;
            _maxEdits = maxEdits;
            _insertions = insertions;
        }

        public string? Run()
        {
            Step(0, 0);
            // Several fixes can make sense; prefer the one with more cards legal in the format.
            return _found
                .OrderByDescending(code => DeckCode.TryDecode(code, out var deck, out _)
                    ? deck.Cards.Count(c => _resolver.IsLegal(c.DbfId))
                    : 0)
                .FirstOrDefault();
        }

        private void Step(int position, int edits)
        {
            if (_found.Count >= 16 || ++_nodes > MaxNodes)
                return;

            if (position == _code.Length)
            {
                if (edits == _maxEdits && Check(final: true))
                    _found.Add(_chars.ToString());
                return;
            }

            var c = _code[position];
            Try(c, position + 1, edits);
            if (edits >= _maxEdits)
                return;

            foreach (var other in LookAlikes[c])
                Try(other, position + 1, edits + 1);

            if (!_insertions)
                return;

            // A character too many, or one missing before this one.
            Step(position + 1, edits + 1);
            foreach (var inserted in Alphabet)
                Try(inserted, position, edits + 1);
        }

        private void Try(char c, int nextPosition, int edits)
        {
            _chars.Append(c);
            if (_chars.Length % 4 != 0 || Check(final: false))
                Step(nextPosition, edits);
            _chars.Length--;
        }

        /// <summary>Whether what's decoded so far can still be a deck (or, when final, is one).</summary>
        private bool Check(bool final)
        {
            var text = _chars.ToString();
            if (!final)
                text = text[..(text.Length / 4 * 4)];
            if (DeckCode.Bytes(text) is not { } bytes)
                return false;

            var values = new List<int>();
            var value = 0;
            var shift = 0;
            foreach (var b in bytes)
            {
                value |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                {
                    values.Add(value);
                    value = 0;
                    shift = 0;
                }
                else if ((shift += 7) > 28)
                    return false;
            }

            if (final && shift != 0)
                return false;
            return Valid(values, final);
        }

        private bool Valid(List<int> v, bool final)
        {
            var n = v.Count;
            bool More(int i) => i < n;

            if (More(0) && v[0] != 0) return false;
            if (More(1) && v[1] != 1) return false;
            if (More(2) && v[2] is not (1 or 2 or 3)) return false;
            if (More(3) && v[3] != 1) return false;
            if (More(4) && !_resolver.IsHero(v[4])) return false;

            var i = 5;
            var total = 0;
            foreach (var copies in new[] { 1, 2 })
            {
                if (!More(i)) return !final;
                var count = v[i++];
                if (count > 30) return false;
                var previous = 0;
                for (var k = 0; k < count; k++)
                {
                    if (!More(i)) return !final;
                    var dbfId = v[i++];
                    if (dbfId <= previous || !_resolver.IsDeckCard(dbfId)) return false;
                    previous = dbfId;
                    total += copies;
                    if (total > 30) return false;
                }
            }

            if (!More(i)) return !final;
            var many = v[i++];
            if (many > 10) return false;
            for (var k = 0; k < many; k++)
            {
                if (!More(i + 1)) return !final;
                if (!_resolver.IsDeckCard(v[i]) || v[i + 1] is < 1 or > 30) return false;
                total += v[i + 1];
                i += 2;
            }

            if (total > 30) return false;
            if (!final) return true;

            // Trailing zeros: an empty sideboard section of newer codes.
            while (i < n && v[i] == 0)
                i++;
            return total == 30 && i == n;
        }
    }
}
