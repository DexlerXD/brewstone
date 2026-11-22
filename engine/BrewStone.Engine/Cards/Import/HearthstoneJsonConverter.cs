using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BrewStone.Engine.Cards.Import;

/// <summary>Result of converting a HearthstoneJSON file.</summary>
/// <param name="Json">A data file in our format, ready for <see cref="CardDatabase.WithCardData"/>.</param>
/// <param name="Converted">Number of cards written.</param>
/// <param name="Vanilla">How many of them need no behaviour (stats and keywords only).</param>
/// <param name="Skipped">Cards left out, with the reason, e.g. "enchantment" → 2100.</param>
public sealed record ConversionResult(
    string Json,
    int Converted,
    int Vanilla,
    IReadOnlyDictionary<string, int> Skipped);

/// <summary>
/// Converts card data from HearthstoneJSON (https://hearthstonejson.com) into our data format.
/// Only what is printed on cards is converted; behaviour always comes from our own files.
///
/// HearthstoneJSON serves data per game build:
/// https://api.hearthstonejson.com/v1/{build}/{locale}/cards.json
/// e.g. build 22611 is patch 10.0 (Kobolds &amp; Catacombs, December 2017).
/// </summary>
public static class HearthstoneJsonConverter
{
    public const string ApiBase = "https://api.hearthstonejson.com/v1";

    public static string CardsUrl(string build, string locale) => $"{ApiBase}/{build}/{locale}/cards.json";

    private static readonly Dictionary<string, string> Types = new()
    {
        ["MINION"] = "minion",
        ["SPELL"] = "spell",
        ["WEAPON"] = "weapon",
        ["HERO"] = "hero",
        ["HERO_POWER"] = "heroPower",
    };

    private static readonly Dictionary<string, string> KeywordMechanics = new()
    {
        ["TAUNT"] = "taunt",
        ["CHARGE"] = "charge",
        ["RUSH"] = "rush",
        ["ECHO"] = "echo",
        ["MODULAR"] = "magnetic",
        ["MAGNETIC"] = "magnetic",
        ["DIVINE_SHIELD"] = "divineShield",
        ["WINDFURY"] = "windfury",
        ["STEALTH"] = "stealth",
        ["POISONOUS"] = "poisonous",
        ["LIFESTEAL"] = "lifesteal",
        ["CANT_ATTACK"] = "cantAttack",
        ["CANT_BE_TARGETED_BY_SPELLS"] = "elusive",
        ["CANT_BE_TARGETED_BY_HERO_POWERS"] = "elusive",
        ["SECRET"] = "secret",
    };

    /// <summary>Mechanics that don't need any behaviour from us.</summary>
    private static readonly HashSet<string> VanillaMechanics = new(KeywordMechanics.Keys) { "SPELLPOWER" };

    private static readonly HashSet<string> Classes = new()
    {
        "NEUTRAL", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN", "WARLOCK", "WARRIOR",
    };

    private static readonly HashSet<string> Rarities = new() { "FREE", "COMMON", "RARE", "EPIC", "LEGENDARY" };

    private static readonly HashSet<string> Races = new()
    {
        "BEAST", "DEMON", "DRAGON", "ELEMENTAL", "MECHANICAL", "MURLOC", "PIRATE", "TOTEM", "ALL",
    };

    private static readonly Regex KeywordText = new(
        @"Spell Damage \+\d+|Divine Shield|Taunt|Charge|Rush|Echo|Magnetic|Windfury|Stealth|Poisonous|Lifesteal|Can't attack"
        + @"|Can't be targeted by spells or Hero Powers",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex OnlyPunctuation = new(@"^[\s.,;]*$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        // Keep Cyrillic and other letters readable instead of \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Converts the contents of a HearthstoneJSON cards.json file.
    /// </summary>
    /// <param name="cardsJson">cards.json in the locale to show (names and text).</param>
    /// <param name="englishCardsJson">
    /// cards.json in enUS, used to decide which cards are vanilla. Not needed if
    /// <paramref name="cardsJson"/> is already in English.
    /// </param>
    /// <param name="source">Free-form description stored in the file, e.g. "HearthstoneJSON 22611 ruRU".</param>
    /// <param name="build">The game build the data is from ("22611"), stored in the file: a format checks
    /// that its card data is from its build.</param>
    public static ConversionResult Convert(string cardsJson, string? englishCardsJson = null, string source = "", string? build = null)
    {
        var englishText = englishCardsJson is null ? null : ReadEnglishText(englishCardsJson);
        var skipped = new Dictionary<string, int>();
        var lines = new List<string>();
        var vanilla = 0;

        using var document = JsonDocument.Parse(cardsJson);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new FormatException("Expected a JSON array of cards (HearthstoneJSON cards.json).");

        foreach (var element in document.RootElement.EnumerateArray())
        {
            var card = ConvertCard(element, englishText, out var skipReason);
            if (card is null)
            {
                skipped[skipReason!] = skipped.GetValueOrDefault(skipReason!) + 1;
                continue;
            }

            if (card.ContainsKey("vanilla"))
                vanilla++;
            lines.Add("    " + JsonSerializer.Serialize(card, WriteOptions));
        }

        var header = JsonSerializer.Serialize(source, WriteOptions);
        var json = "// Card data converted from HearthstoneJSON. Card data is (c) Blizzard Entertainment.\n"
                   + "// Generated file: don't edit by hand, run the importer again instead.\n"
                   + $"{{\n  \"source\": {header},\n"
                   + (build is null ? "" : $"  \"build\": {JsonSerializer.Serialize(build, WriteOptions)},\n")
                   + "  \"cards\": [\n"
                   + string.Join(",\n", lines)
                   + "\n  ]\n}\n";

        return new ConversionResult(json, lines.Count, vanilla, skipped);
    }

    private static Dictionary<string, string> ReadEnglishText(string englishCardsJson)
    {
        using var document = JsonDocument.Parse(englishCardsJson);
        var result = new Dictionary<string, string>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (Str(element, "id") is { } id)
                result[id] = Str(element, "text") ?? "";
        }

        return result;
    }

    private static Dictionary<string, object>? ConvertCard(
        JsonElement e, Dictionary<string, string>? englishText, out string? skipReason)
    {
        skipReason = null;
        var id = Str(e, "id");
        var name = Str(e, "name");
        var hsType = Str(e, "type") ?? "";

        if (id is null || string.IsNullOrWhiteSpace(name))
        {
            skipReason = "no id or name";
            return null;
        }

        if (!Types.TryGetValue(hsType, out var type))
        {
            skipReason = hsType == "" ? "no type" : hsType.ToLowerInvariant();
            return null;
        }

        var attack = Int(e, "attack");
        var health = Int(e, "health");
        var durability = Int(e, "durability");

        // Data our engine can't represent: placeholder minions, broken weapons, adventure bosses.
        if ((type == "minion" && health <= 0) || (type == "weapon" && durability <= 0) || (type == "hero" && health <= 0))
        {
            skipReason = $"{type} without health/durability";
            return null;
        }

        var card = new Dictionary<string, object> { ["id"] = id };
        if (Int(e, "dbfId") is var dbfId and > 0)
            card["dbfId"] = dbfId;
        card["name"] = name;
        card["type"] = type;
        if (Str(e, "set") is { } set)
            card["set"] = set;

        var cardClass = Str(e, "cardClass") ?? Str(e, "playerClass") ?? "NEUTRAL";
        card["class"] = Classes.Contains(cardClass) ? cardClass.ToLowerInvariant() : "neutral";

        if (e.TryGetProperty("classes", out var classes) && classes.ValueKind == JsonValueKind.Array)
        {
            var list = classes.EnumerateArray()
                .Select(c => c.GetString() ?? "")
                .Where(Classes.Contains)
                .Select(c => c.ToLowerInvariant())
                .ToList();
            if (list.Count > 0)
                card["classes"] = list;
        }

        if (Str(e, "rarity") is { } rarity && Rarities.Contains(rarity))
            card["rarity"] = rarity.ToLowerInvariant();
        if (Str(e, "race") is { } race && Races.Contains(race))
            card["race"] = race.ToLowerInvariant();

        // Starting heroes have no cost; Death Knight hero cards do, and that makes them deckable.
        card["cost"] = Int(e, "cost");
        if (type is "minion" or "weapon")
            card["attack"] = attack;
        if (type is "minion" or "hero")
            card["health"] = health;
        if (type == "weapon")
            card["durability"] = durability;
        if (type == "hero" && Int(e, "armor") is var armor and > 0)
            card["armor"] = armor;
        if (Int(e, "overload") is var overload and > 0)
            card["overload"] = overload;

        var mechanics = Mechanics(e);
        var keywords = mechanics
            .Where(KeywordMechanics.ContainsKey)
            .Select(m => KeywordMechanics[m])
            .Distinct()
            .ToList();
        if (keywords.Count > 0)
            card["keywords"] = keywords;

        if (type == "minion" && Int(e, "spellDamage") is var spellDamage and > 0)
            card["spellDamage"] = spellDamage;

        var text = CleanText(Str(e, "text") ?? "");
        if (text.Length > 0)
            card["text"] = text;

        card["collectible"] = e.TryGetProperty("collectible", out var collectible)
                              && collectible.ValueKind == JsonValueKind.True;

        var englishCardText = englishText is null ? text : CleanText(englishText.GetValueOrDefault(id, ""));
        if (type is "minion" or "weapon" && IsVanilla(englishCardText, mechanics))
            card["vanilla"] = true;

        return card;
    }

    /// <summary>
    /// A card is vanilla if its (English) text only names keywords we import
    /// and it has no other mechanics.
    /// </summary>
    internal static bool IsVanilla(string englishText, IReadOnlyCollection<string> mechanics) =>
        mechanics.All(VanillaMechanics.Contains)
        && OnlyPunctuation.IsMatch(KeywordText.Replace(englishText, ""));

    /// <summary>
    /// Turns Hearthstone's markup into plain text: "[x]&lt;b&gt;Battlecry:&lt;/b&gt; Deal $2 damage." →
    /// "Battlecry: Deal 2 damage."
    /// </summary>
    public static string CleanText(string text)
    {
        // [x] marks manually wrapped text; localized files have it in the middle too.
        text = text.Replace("[x]", "");
        text = Regex.Replace(text, "</?[bi]>", "");
        text = Regex.Replace(text, @"[$#](\d+)", "$1");
        text = text.Replace('\u00a0', ' ');

        // A line break between two sentences ("Taunt\nDeathrattle: ...") becomes ". ",
        // a line break inside a sentence ("any character\ndamaged") just a space.
        text = Regex.Replace(text, @"(?<=\p{L})\s*\n\s*(?=\p{Lu})", ". ");
        text = text.Replace('\n', ' ');
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static List<string> Mechanics(JsonElement e)
    {
        if (!e.TryGetProperty("mechanics", out var mechanics) || mechanics.ValueKind != JsonValueKind.Array)
            return new List<string>();

        return mechanics.EnumerateArray().Select(m => m.GetString() ?? "").ToList();
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
}
