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
    public static DeckList Decode(string code) =>
        TryDecode(code, out var deck, out var error) ? deck : throw new FormatException(error);

    /// <summary>
    /// Decodes a deck code. Forgiving about form: missing "=" padding, spaces and line breaks,
    /// URL-safe base64, and the sideboard section newer codes have after the cards.
    /// </summary>
    public static bool TryDecode(string code, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DeckList? deck, out string error)
    {
        deck = null;
        if (Bytes(Normalize(ExtractCode(code))) is not { } bytes)
        {
            error = "That doesn't look like a deck code.";
            return false;
        }

        var reader = new VarintReader(bytes);
        if (reader.Next() != 0)
        {
            error = reader.CutOff ? "The deck code is cut off." : "The deck code is broken.";
            return false;
        }

        if (reader.Next() != 1)
        {
            error = reader.CutOff ? "The deck code is cut off." : "Unsupported deck code version.";
            return false;
        }

        var format = reader.Next();
        var heroes = Enumerable.Range(0, Math.Min(reader.Next(), 4)).Select(_ => reader.Next()).ToList();

        var cards = new List<(int, int)>();
        cards.AddRange(Enumerable.Range(0, Math.Min(reader.Next(), 60)).Select(_ => (reader.Next(), 1)));
        cards.AddRange(Enumerable.Range(0, Math.Min(reader.Next(), 60)).Select(_ => (reader.Next(), 2)));
        var many = Math.Min(reader.Next(), 60);
        for (var i = 0; i < many; i++)
            cards.Add((reader.Next(), reader.Next()));

        if (reader.CutOff)
        {
            error = "The deck code is cut off.";
            return false;
        }

        if (reader.Broken)
        {
            error = "The deck code is broken.";
            return false;
        }

        // Anything after this is a sideboard (newer codes); 2017 decks have none.
        deck = new DeckList(format, heroes, cards);
        error = "";
        return true;
    }

    /// <summary>Removes whitespace, makes URL-safe base64 standard and adds the "=" padding.</summary>
    internal static string Normalize(string code)
    {
        var builder = new System.Text.StringBuilder(code.Length + 3);
        foreach (var c in code)
        {
            if (char.IsWhiteSpace(c) || c == '=')
                continue;
            builder.Append(c switch { '-' => '+', '_' => '/', _ => c });
        }

        return builder.ToString();
    }

    internal static byte[]? Bytes(string normalized)
    {
        if (normalized.Length % 4 == 1)
            return null;
        var padded = normalized + new string('=', (4 - normalized.Length % 4) % 4);
        try
        {
            return Convert.FromBase64String(padded);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Reads Hearthstone's varints; past the end it reads zeros and remembers that the code was cut off.</summary>
    internal sealed class VarintReader
    {
        private readonly byte[] _bytes;
        private int _position;

        public VarintReader(byte[] bytes) => _bytes = bytes;

        public bool CutOff { get; private set; }

        public bool Broken { get; private set; }

        public int Next()
        {
            var result = 0;
            var shift = 0;
            while (true)
            {
                if (_position >= _bytes.Length)
                {
                    CutOff = true;
                    return 0;
                }

                var b = _bytes[_position++];
                result |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return result;

                shift += 7;
                if (shift > 28)
                {
                    Broken = true;
                    return 0;
                }
            }
        }
    }

    /// <summary>The deck code of a hero and its cards (standard format, as the 2017 game wrote it).</summary>
    public static string FromSetup(PlayerSetup setup) =>
        Encode(new DeckList(
            DeckList.FormatStandard,
            setup.Hero.DbfId is { } hero ? new[] { hero } : Array.Empty<int>(),
            setup.Deck.Where(c => c.DbfId is not null)
                .GroupBy(c => c.DbfId!.Value)
                .Select(g => (g.Key, g.Count()))
                .ToList()));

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
    /// Codes from today's Hearthstone and slightly damaged codes work too, see <see cref="DeckImport"/>.
    /// </summary>
    public static PlayerSetup ToPlayerSetup(string code, CardDatabase cards, string playerName) =>
        DeckImport.Read(code, cards, playerName).Setup;

    /// <summary>Accepts a bare code or a whole pasted deck list with "### name" and "# ..." comment lines.</summary>
    internal static string ExtractCode(string text) =>
        text.Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0 && !line.StartsWith('#'))
        ?? "";
}
