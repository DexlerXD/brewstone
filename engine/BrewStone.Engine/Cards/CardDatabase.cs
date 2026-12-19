using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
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

/// <summary>A value in a data file that differs from what our behaviour file says.</summary>
public sealed record StatDifference(string CardId, string CardName, string Field, string Ours, string Data)
{
    public override string ToString() => $"{CardId} ({CardName}): {Field} {Ours} -> {Data}";
}

/// <summary>What happened when a data file was applied.</summary>
/// <param name="Added">Cards that only exist in the data.</param>
/// <param name="Updated">Cards we have behaviour for that got their data.</param>
/// <param name="Differences">Where our full card files disagree with the data.</param>
/// <param name="WithoutData">Behaviour-only cards the data doesn't have (wrong id, or a card from another build).</param>
public sealed record CardDataReport(
    IReadOnlyList<CardDefinition> Added,
    IReadOnlyList<CardDefinition> Updated,
    IReadOnlyList<StatDifference> Differences,
    IReadOnlyList<CardDefinition> WithoutData)
{
    /// <summary>
    /// Built-in behaviour that doesn't fit the data (e.g. it summons a token id the data doesn't have).
    /// These cards are left unimplemented instead of failing the whole import.
    /// </summary>
    public IReadOnlyList<BrokenCard> Broken { get; init; } = Array.Empty<BrokenCard>();
}

public sealed record BrokenCard(CardDefinition Card, string Error);

/// <summary>
/// An immutable set of card definitions.
///
/// Cards have two layers. Behaviour (effects, triggers...) comes from full card
/// files: the built-in sets (<see cref="Default"/>) and custom cards added with
/// <see cref="With"/> / <see cref="WithDirectory"/>. Data (name, cost, stats, text)
/// can additionally come from a data file, e.g. a HearthstoneJSON snapshot of a
/// specific game build, applied with <see cref="WithCardData"/>: it overrides
/// what's printed on the cards we know and adds the cards we don't.
/// </summary>
public sealed class CardDatabase
{
    private static readonly Lazy<(string Name, string Json)[]> BuiltInSources = new(ReadBuiltInSources);
    private static readonly ConcurrentDictionary<Version, Lazy<CardDatabase>> BuiltInByPatch = new();

    /// <summary>Keywords a data file is authoritative for. Freeze is not one of them:
    /// HearthstoneJSON also tags spells and battlecries that freeze.</summary>
    private const Keyword DataKeywords =
        Keyword.Taunt | Keyword.Charge | Keyword.DivineShield | Keyword.Windfury
        | Keyword.Stealth | Keyword.Poisonous | Keyword.Lifesteal | Keyword.CantAttack | Keyword.Elusive
        | Keyword.Secret | Keyword.Rush | Keyword.Echo | Keyword.Magnetic;

    private readonly Dictionary<string, CardDefinition> _cards;
    private readonly Dictionary<int, CardDefinition> _byDbfId;
    private readonly Dictionary<string, IReadOnlyList<string>> _groups;

    /// <summary>All built-in cards, as they work in the earliest patch the engine models (<see cref="RuleSet.Earliest"/>).</summary>
    public static CardDatabase Default => ForPatch(RuleSet.Earliest);

    /// <summary>No cards, for a patch: cards added to it get their "versions" up to that patch.</summary>
    public static CardDatabase EmptyAt(Version patch) =>
        new(new Dictionary<string, CardDefinition>(), new Dictionary<string, IReadOnlyList<string>>(), patch);

    /// <summary>No cards and no patch: cards added to it keep their base version.</summary>
    public static CardDatabase Empty { get; } = new(new Dictionary<string, CardDefinition>(), new Dictionary<string, IReadOnlyList<string>>(), patch: null);

    /// <summary>
    /// All built-in cards as they work in the given patch: every card's "versions" up to that
    /// patch are applied (a nerf that changed what a card does). Cards and data added later
    /// (<see cref="With"/>, <see cref="WithCardData"/>) are for the same patch.
    /// </summary>
    public static CardDatabase ForPatch(Version patch) =>
        BuiltInByPatch.GetOrAdd(patch, p => new Lazy<CardDatabase>(() => LoadBuiltIn(p))).Value;

    /// <summary>The built-in cards for a format's patch, see <see cref="ForPatch"/>.</summary>
    public static CardDatabase ForFormat(Decks.GameFormat format) => ForPatch(RuleSet.ParsePatch(format.Patch));

    private CardDatabase(Dictionary<string, CardDefinition> cards, Dictionary<string, IReadOnlyList<string>> groups, Version? patch,
        bool hasCardData = false, string? dataBuild = null)
    {
        _cards = cards;
        _groups = groups;
        Patch = patch;
        HasCardData = hasCardData;
        DataBuild = dataBuild;
        _byDbfId = new Dictionary<int, CardDefinition>();
        foreach (var card in cards.Values)
        {
            if (card.DbfId is { } dbfId)
                _byDbfId.TryAdd(dbfId, card);
        }
    }

    public IReadOnlyCollection<CardDefinition> All => _cards.Values;

    /// <summary>Whether card data (e.g. a HearthstoneJSON import) has been applied.</summary>
    public bool HasCardData { get; }

    /// <summary>
    /// The patch the cards' behaviour is for (<see cref="ForPatch"/>); null for databases built
    /// from <see cref="Empty"/>, which use every card's base version.
    /// </summary>
    public Version? Patch { get; }

    /// <summary>The game build the applied card data is from ("22611"), if the data file says.</summary>
    public string? DataBuild { get; }

    public int Count => _cards.Count;

    public CardDefinition Get(string id) =>
        _cards.TryGetValue(id, out var card)
            ? card
            : throw new KeyNotFoundException($"Unknown card id '{id}'.");

    public bool TryGet(string id, [NotNullWhen(true)] out CardDefinition? card) => _cards.TryGetValue(id, out card);

    public bool TryGetByDbfId(int dbfId, [NotNullWhen(true)] out CardDefinition? card) =>
        _byDbfId.TryGetValue(dbfId, out card);

    /// <summary>The ids of a named group of cards ("jadeGolems"); empty if there's no such group.</summary>
    public IReadOnlyList<string> Group(string name) =>
        _groups.TryGetValue(name, out var ids) ? ids : Array.Empty<string>();

    public bool HasGroup(string name) => _groups.ContainsKey(name);

    /// <summary>The loaded cards of a group, in its order; ids without a card are skipped.</summary>
    public IReadOnlyList<CardDefinition> GroupCards(string name) =>
        Group(name).Select(id => TryGet(id, out var card) ? card : null).OfType<CardDefinition>().ToList();

    /// <summary>
    /// Returns a new database with the full cards from the given JSON sources added.
    /// Cards may reference each other across sources. Throws <see cref="CardDataException"/>
    /// listing every problem if anything is wrong.
    /// </summary>
    public CardDatabase With(params (string Name, string Json)[] sources)
    {
        var errors = new List<string>();
        var loader = new CardLoader(errors, Patch);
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

        var groups = new Dictionary<string, IReadOnlyList<string>>(_groups);
        foreach (var (group, ids) in loader.Groups)
        {
            if (!groups.TryAdd(group, ids))
                errors.Add($"duplicate group '{group}'");
        }

        return Build(cards, groups, added, errors, Patch, HasCardData, DataBuild);
    }

    /// <summary>Adds every *.json file in a directory (recursively), in path order.</summary>
    public CardDatabase WithDirectory(string path) => With(ReadDirectory(path));

    /// <summary>
    /// Applies data files (cards as printed, no behaviour), e.g. a HearthstoneJSON snapshot.
    /// For cards we have behaviour for, the data's name, cost, stats, text and keywords win
    /// (differences are listed in the report). Unknown cards are added; they are only
    /// implemented if they are vanilla (nothing beyond stats and keywords).
    /// </summary>
    public (CardDatabase Database, CardDataReport Report) WithCardData(params (string Name, string Json)[] sources)
    {
        var errors = new List<string>();
        var loader = new CardLoader(errors, Patch);
        var cards = new Dictionary<string, CardDefinition>(_cards);
        var added = new List<CardDefinition>();
        var updated = new List<CardDefinition>();
        var differences = new List<StatDifference>();
        var seen = new HashSet<string>();

        foreach (var (name, json) in sources)
        {
            foreach (var data in loader.ParseFile(json, name, dataOnly: true))
            {
                if (!seen.Add(data.Id))
                {
                    errors.Add($"{name}: duplicate card id '{data.Id}'");
                    continue;
                }

                if (!_cards.TryGetValue(data.Id, out var ours))
                {
                    var card = data with
                    {
                        IsDataOnly = true,
                        HasImportedData = true,
                        IsImplemented = IsVanillaPlayable(data),
                    };
                    cards[data.Id] = card;
                    added.Add(card);
                    continue;
                }

                // Builds 27845 and 28855 describe Druid Choose One options as minions.
                // Keep the executable choice as a spell. The transform target has its own stats.
                var formOption = Patch >= new Version(13, 0) && !data.Collectible
                    && data.Type == CardType.Minion && ours.Type == CardType.Spell
                    && ours.OnPlay is [Effects.TransformEffect]
                    && _cards.Values.Any(parent => parent.Type == CardType.Minion && parent.ChooseOne.Contains(data.Id));
                if (ours.Type != data.Type && !formOption)
                {
                    errors.Add($"{name}: {data.Id} ({data.Name}) is a {data.Type} in the data, but our behaviour is for a {ours.Type}");
                    continue;
                }

                if (!ours.IsDataOnly && !ours.IsBehaviourOnly)
                    differences.AddRange(Compare(ours, data));
                var merged = ours with
                {
                    DbfId = data.DbfId,
                    Name = data.Name,
                    Cost = data.Cost,
                    Class = data.Class,
                    Classes = data.Classes,
                    Set = data.Set,
                    Rarity = data.Rarity,
                    Race = data.Race,
                    Attack = data.Attack,
                    Health = data.Health,
                    Durability = data.Durability,
                    Armor = data.Armor,
                    Overload = data.Overload,
                    SpellDamage = data.SpellDamage != 0 ? data.SpellDamage : ours.FallbackSpellDamage,
                    Keywords = ours.IgnoreDataKeywords
                        ? ours.Keywords
                        : data.Keywords & DataKeywords | ours.Keywords & ~DataKeywords,
                    Text = data.Text,
                    Collectible = data.Collectible,
                    IsVanilla = !formOption && data.IsVanilla,
                    HasImportedData = true,
                    IsImplemented = !ours.IsDataOnly || IsVanillaPlayable(data),
                };
                cards[data.Id] = merged;
                updated.Add(merged);
            }
        }

        // Behaviour-only cards that got their data are checked again, now strictly:
        // the tokens they summon must exist in the data too. A wrong id in built-in behaviour
        // only disables that card; anything else wrong in the data fails the import.
        string? dataBuild = null;
        if (loader.DataBuilds.Count > 1)
            errors.Add($"the data files are from different game builds: {string.Join(", ", loader.DataBuilds.Order(StringComparer.Ordinal))}");
        else if (loader.DataBuilds.Count == 1)
            dataBuild = loader.DataBuilds.Single();
        if (dataBuild is not null && DataBuild is not null && dataBuild != DataBuild)
            errors.Add($"card data from build {DataBuild} is already applied; can't add data from build {dataBuild}");
        dataBuild ??= DataBuild;

        var checking = new CardDatabase(cards, _groups, Patch, hasCardData: true, dataBuild);
        var broken = new List<BrokenCard>();
        var waitingForDependencies = _cards.Values
            .Where(c => c.IsBehaviourOnly && c.HasImportedData && !c.IsImplemented && !seen.Contains(c.Id));
        var toRecheck = updated.Where(c => c.IsBehaviourOnly).Concat(waitingForDependencies);
        foreach (var card in toRecheck)
        {
            var cardErrors = checking.Check(card).ToList();
            if (cardErrors.Count == 0)
            {
                if (!card.IsImplemented)
                    cards[card.Id] = card with { IsImplemented = true };
                continue;
            }

            var disabled = card with { IsImplemented = false };
            cards[card.Id] = disabled;
            broken.Add(new BrokenCard(disabled, string.Join("; ", cardErrors)));
        }

        var database = Build(cards, _groups, added.Concat(updated.Where(c => !c.IsBehaviourOnly)), errors, Patch, hasCardData: true, dataBuild);
        var withoutData = database.All.Where(c => c.IsAwaitingData).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        var importedWithBehaviour = updated.Select(c => database.Get(c.Id)).ToList();
        return (database, new CardDataReport(added, importedWithBehaviour, differences, withoutData) { Broken = broken });
    }

    /// <summary>Applies every *.json data file in a directory, see <see cref="WithCardData"/>.</summary>
    public (CardDatabase Database, CardDataReport Report) WithCardDataDirectory(string path) =>
        WithCardData(ReadDirectory(path));

    private static bool IsVanillaPlayable(CardDefinition data) =>
        data.IsVanilla && data.Type is CardType.Minion or CardType.Weapon;

    private static IEnumerable<StatDifference> Compare(CardDefinition ours, CardDefinition data)
    {
        StatDifference? Diff<T>(string field, T a, T b) =>
            EqualityComparer<T>.Default.Equals(a, b) ? null : new StatDifference(ours.Id, data.Name, field, $"{a}", $"{b}");

        var checks = new[]
        {
            Diff("cost", ours.Cost, data.Cost),
            Diff("attack", ours.Attack, data.Attack),
            Diff("health", ours.Health, data.Health),
            Diff("durability", ours.Durability, data.Durability),
            Diff("spellDamage", ours.SpellDamage, data.SpellDamage),
            ours.IgnoreDataKeywords ? null : Diff("keywords", ours.Keywords & DataKeywords, data.Keywords & DataKeywords),
        };
        return checks.OfType<StatDifference>();
    }

    private static CardDatabase Build(Dictionary<string, CardDefinition> cards, Dictionary<string, IReadOnlyList<string>> groups,
        IEnumerable<CardDefinition> toCheck, List<string> errors, Version? patch, bool hasCardData, string? dataBuild)
    {
        var result = new CardDatabase(cards, groups, patch, hasCardData, dataBuild);
        foreach (var card in toCheck)
            errors.AddRange(result.Check(card).Select(e => $"{card.Id} ({card.Name}): {e}"));

        if (errors.Count > 0)
            throw new CardDataException(errors);

        return result;
    }

    /// <summary>Checks references to other cards and scripts. Returns error messages.</summary>
    private IEnumerable<string> Check(CardDefinition card)
    {
        var effects = card.OnPlay
            .Concat(card.ChooseBoth)
            .Concat(card.Deathrattle)
            .Concat(card.OnDiscard)
            .Concat(card.HandTriggers.SelectMany(t => t.Effects))
            .Concat(card.DeckTriggers.SelectMany(t => t.Effects))
            .Concat(card.Triggers.SelectMany(t => t.Effects))
            .Concat(card.StartOfGame);

        var allowMissingCards = card.IsBehaviourOnly && !HasCardData;
        if (card.StartingDeckPool is { } poolId && !allowMissingCards)
        {
            var pool = Decks.StartingDeckPool.Get(poolId);
            if (DataBuild is not { } build || !pool.Builds.Contains(build))
                yield return "starting deck recipes are not available for this build";
            foreach (var id in pool.Decks.SelectMany(d => d.Cards.Append(d.Hero)).Distinct())
                if (!TryGet(id, out var dependency) || dependency.IsAwaitingData)
                    yield return $"starting deck recipe needs card data for '{id}'";
        }
        foreach (var error in effects.SelectMany(e => e.Link(this, allowMissingCards)))
            yield return error;

        var referenced = card.IdentifyInHand.Concat(card.RotatingHeroPowers).Concat(card.Quest is { } quest ? new[] { quest.RewardId } : Array.Empty<string>());
        foreach (var id in referenced)
        {
            if (!allowMissingCards && (!TryGet(id, out var dependency) || dependency.IsAwaitingData))
                yield return $"missing card data for '{id}'";
        }

        foreach (var optionId in card.ChooseOne)
        {
            if (!TryGet(optionId, out _) && !allowMissingCards)
                yield return $"unknown Choose One option '{optionId}'";
        }

        if (card.HeroPowerId is { } heroPowerId)
        {
            if (!TryGet(heroPowerId, out var heroPower))
            {
                if (!allowMissingCards)
                    yield return $"unknown hero power '{heroPowerId}'";
            }
            else if (heroPower.Type != CardType.HeroPower)
                yield return $"'{heroPowerId}' is not a hero power";
            else if (!allowMissingCards && heroPower.IsAwaitingData)
                yield return $"missing hero power data for '{heroPowerId}'";
        }
    }

    private static (string, string)[] ReadDirectory(string path) =>
        Directory
            .EnumerateFiles(path, "*.json", SearchOption.AllDirectories)
            .OrderBy(file => file, StringComparer.Ordinal)
            .Select(file => (Path.GetRelativePath(path, file), File.ReadAllText(file)))
            .ToArray();

    private static CardDatabase LoadBuiltIn(Version patch) => EmptyAt(patch).With(BuiltInSources.Value);

    private static (string Name, string Json)[] ReadBuiltInSources()
    {
        var assembly = typeof(CardDatabase).Assembly;
        return assembly
            .GetManifestResourceNames()
            .Where(name => name.Contains(".Data.Cards.") && name.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => (ShortName(name), ReadResource(assembly, name)))
            .ToArray();
    }

    // "BrewStone.Engine.Data.Cards.basic.json" -> "basic.json"
    internal static string ShortName(string resourceName)
    {
        var withoutExtension = resourceName[..^".json".Length];
        return withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..] + ".json";
    }

    internal static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
