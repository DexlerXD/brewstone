using System.Text.Json;
using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Cards.Loading;

/// <summary>Which kind of card file is being loaded.</summary>
internal enum CardFileKind
{
    /// <summary>Complete cards: what's printed and what they do.</summary>
    Full,

    /// <summary>Only what cards do; stats and text come from data files ("behaviourOnly": true).</summary>
    BehaviourOnly,

    /// <summary>Only what's printed (imported from HearthstoneJSON).</summary>
    Data,
}

/// <summary>
/// Turns card JSON into <see cref="CardDefinition"/>s. Collects every error
/// instead of stopping at the first one, so a broken file reports everything at once.
///
/// File format: { "set": "CORE", "cards": [ { ...card... }, ... ] }.
/// See docs/cards.md for the full description.
/// </summary>
internal sealed class CardLoader
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly string[] BehaviourFields =
        { "highlightIf", "target", "effects", "battlecry", "deathrattle", "triggers", "auras", "heroPower", "onDiscard", "costModifiers", "costAuras", "handTriggers", "deckTriggers", "chooseOne", "chooseBoth",
          "quest", "startsDormant", "playerAuras", "attacksOnlyAfterHero", "attackEqualsHealth", "elusiveToEnemies",
          "temporaryStealth", "unlimitedAttacks", "cantAttackHeroes", "loseAttackVsMinions", "keepsEnchantments", "remembersKills", "attackFromArmor", "shiftsInHand",
          "mimicsEnemyHand", "identifyInHand", "startOfGame", "requires", "unplayable",
          "attacksOnlyAfterSpell", "interceptsAdjacentDamage", "spellDamageWhileDamaged", "fallbackSpellDamage", "isTreant", "copiesLastMinionPlayed", "discountsDeathrattlesWithDoom", "rotatingHeroPowers", "startingDeckPool" };

    private static readonly string[] DataFields =
        { "cost", "attack", "health", "durability", "text", "spellDamage", "rarity", "race", "dbfId", "collectible", "classes", "armor", "overload" };

    public static readonly string[] KnownActions =
    {
        "damage", "splitDamage", "heal", "destroy", "buff", "giveKeywords", "freeze", "silence",
        "draw", "discard", "gainMana", "gainArmor", "gainManaCrystals", "summon", "summonRandom", "summonCopy",
        "summonRemembered", "recruit", "addToHand", "addRandomToHand", "copyToHand", "shuffleIntoDeck",
        "transform", "returnToHand", "summonFromHand", "resurrect", "summonThis", "changeControl",
        "destroyAtTurnStart", "destroyManaCrystals", "mill", "replaceHero", "becomeCopy", "triggerDeathrattle", "transformInHand",
        "discover", "adapt", "giveDeathrattle", "counter", "giveImmune", "redirectAttack", "summonJade", "unlockOverload", "forcedDeathPhase", "refreshMana",
        "setStats", "doubleAttack", "buffHand", "replaceHeroPower", "resummon",
        "swapStats", "loseKeywords", "buffDeck", "changeCost", "refreshHeroPower",
        "copyFromDeck", "copyFromHand", "summonFromDeckCopy", "doubleHealth", "nextCost", "grantKeywords",
        "loseImmune", "destroySecrets", "summonOneOf", "attack", "giveWeaponKeywords", "returnNextTurn", "addOneOf",
        "transformRandom", "changeCostInHand", "cantAttackHeroes",
        "equipWeapon", "destroyWeapon", "buffWeapon", "script",
        "extraAttack", "buffCthun", "questProgress", "goDormant", "awaken", "thisTurn", "giveTrigger",
        "giveSpellDamage", "castRandomSpell", "extraTurn", "setHeroPowerCost", "upgradeHeroPower", "nextCostsHealth", "thisTurnRule",
        "buffThisCard", "doubleNextBattlecry", "redirectSpell", "heroStealth", "stealAtTurnStart", "minionsAreFiveFive", "minionsAreFourFour",
    };

    private static readonly string[] SimpleConditions =
        { "targetDied", "hasWeapon", "enemyHasWeapon", "isEnemyTurn", "isMyTurn", "damaged", "noDuplicatesInDeck",
          "combo", "hasSecret", "overloaded", "enemyFrozen", "defenderDied", "attackedMinion", "attackedHero",
          "canCopyFriendlyMinion", "selfAlive", "heroDamagedThisTurn", "minionDiedThisTurn", "heroHealedThisTurn", "hasSpellDamage", "eventStartedInDeck", "eventOtherClass", "eventWasRightmost" };

    private readonly List<string> _errors;
    private readonly Version? _patch;

    /// <param name="patch">
    /// The patch cards are loaded for: a card's "versions" up to this patch are applied
    /// (see <see cref="ParseVersioned"/>). Null: only the base version of every card.
    /// </param>
    public CardLoader(List<string> errors, Version? patch = null)
    {
        _errors = errors;
        _patch = patch;
    }

    /// <summary>Game builds the loaded data files say they are from ("build"), see <see cref="ParseFile"/>.</summary>
    public HashSet<string> DataBuilds { get; } = new();

    /// <summary>
    /// Named lists of card ids from the files' "groups" (Jade Golems, adaptations, basic Totems):
    /// set mechanics name a group instead of having the ids in the engine.
    /// </summary>
    public Dictionary<string, IReadOnlyList<string>> Groups { get; } = new();

    /// <param name="dataOnly">Load a data file: behaviour fields are not allowed, 'vanilla' is.</param>
    public List<CardDefinition> ParseFile(string json, string sourceName, bool dataOnly = false)
    {
        var cards = new List<CardDefinition>();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, DocumentOptions);
        }
        catch (JsonException e)
        {
            _errors.Add($"{sourceName}: invalid JSON: {e.Message}");
            return cards;
        }

        using (document)
        {
            var file = new JsonFields(document.RootElement, sourceName, _errors);
            if (!file.IsValid)
                return cards;

            var set = file.String("set") ?? "";
            var source = file.String("source"); // free-form description, e.g. "HearthstoneJSON 22611 ruRU"
            var build = file.String("build");
            if (build is not null && !dataOnly)
                file.Error("only data files have a 'build'; behaviour that changed between patches goes in a card's 'versions'");
            if (dataOnly && (build ?? BuildFromSource(source)) is { } dataBuild)
                DataBuilds.Add(dataBuild);
            var behaviourOnly = file.Bool("behaviourOnly");
            if (behaviourOnly && dataOnly)
                file.Error("a data file can't be 'behaviourOnly'");

            var kind = dataOnly ? CardFileKind.Data : behaviourOnly ? CardFileKind.BehaviourOnly : CardFileKind.Full;
            if (file.Has("groups"))
            {
                if (dataOnly)
                    file.Error("a data file can't have 'groups'");
                else
                    ParseGroups(file.Child("groups"));
            }

            var cardsElement = file.Raw("cards");

            if (cardsElement is not { ValueKind: JsonValueKind.Array } list)
            {
                file.Error("expected a 'cards' list");
            }
            else
            {
                var index = 0;
                foreach (var element in list.EnumerateArray())
                {
                    if (ParseVersioned(element, $"{sourceName}: {Label(element, index++)}", set, kind) is { } card)
                        cards.Add(card);
                }
            }

            file.CheckUnknownFields();
        }

        return cards;
    }

    private void ParseGroups(JsonFields f)
    {
        foreach (var name in f.FieldNames.ToList())
        {
            var ids = f.StringList(name);
            if (ids.Count == 0)
                f.Error($"group '{name}' is empty");
            else if (!Groups.TryAdd(name, ids))
                f.Error($"duplicate group '{name}'");
        }

        f.CheckUnknownFields();
    }

    /// <summary>
    /// Data files written by older versions of the importer have the build only in "source":
    /// "HearthstoneJSON 22611 ruRU" → "22611".
    /// </summary>
    internal static string? BuildFromSource(string? source)
    {
        var words = source?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
        return words.Length >= 2 && words[0] == "HearthstoneJSON" && words[1].All(char.IsAsciiDigit) ? words[1] : null;
    }

    /// <summary>
    /// A card whose behaviour changed between patches lists the changes in "versions":
    /// <code>
    /// { "id": "CFM_020", "type": "minion", "battlecry": [ ...cost 0... ],
    ///   "versions": [ { "patch": "10.2.0.23180", "battlecry": [ ...cost 1... ] } ] }
    /// </code>
    /// Each version replaces the fields it names, from its patch on; versions apply in order, so
    /// the card for a patch is the base with every version up to that patch laid over it.
    /// Every version is checked, not only the one the loaded patch uses.
    /// </summary>
    private CardDefinition? ParseVersioned(JsonElement element, string label, string set, CardFileKind kind)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("versions", out var versionsElement))
            return ParseCard(new JsonFields(element, label, _errors), set, kind);

        if (kind == CardFileKind.Data)
        {
            _errors.Add($"{label}: 'versions' is behaviour; a data file is already from one game build");
            return null;
        }

        var versions = ReadVersions(versionsElement, label);
        if (versions is null)
            return null;

        var used = _patch is null ? 0 : versions.Count(v => v.Patch <= _patch);
        var errorsBefore = _errors.Count;
        var seen = new HashSet<string>();
        CardDefinition? result = null;
        for (var n = 0; n <= versions.Count; n++)
        {
            var variantLabel = n == 0 ? label : $"{label}: version {versions[n - 1].Text}";
            var variantErrors = _errors.Count;
            using var merged = Merge(element, versions.Take(n).Select(v => v.Fields));
            var card = ParseCard(new JsonFields(merged.RootElement, variantLabel, _errors), set, kind);
            if (n == used)
                result = card;

            // A mistake in the base shows up in every version: report it once.
            var messages = _errors.GetRange(variantErrors, _errors.Count - variantErrors);
            _errors.RemoveRange(variantErrors, messages.Count);
            _errors.AddRange(messages.Where(m => seen.Add(m[variantLabel.Length..])));
        }

        return _errors.Count == errorsBefore ? result : null;
    }

    private sealed record CardVersion(Version Patch, string Text, JsonElement Fields);

    private List<CardVersion>? ReadVersions(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() == 0)
        {
            _errors.Add($"{label}: 'versions' must be a non-empty list of {{ \"patch\": ..., <changed fields> }}");
            return null;
        }

        var versions = new List<CardVersion>();
        var ok = true;
        var index = 0;
        foreach (var version in element.EnumerateArray())
        {
            var at = $"{label}: versions[{index++}]";
            if (version.ValueKind != JsonValueKind.Object)
            {
                _errors.Add($"{at}: expected an object");
                ok = false;
                continue;
            }

            if (!version.TryGetProperty("patch", out var patchElement) || patchElement.ValueKind != JsonValueKind.String
                || !Version.TryParse(patchElement.GetString(), out var patch))
            {
                _errors.Add($"{at}: needs a 'patch' like \"10.2.0.23180\"");
                ok = false;
                continue;
            }

            foreach (var name in new[] { "id", "type", "versions" })
            {
                if (version.TryGetProperty(name, out _))
                {
                    _errors.Add($"{at}: '{name}' can't change between versions");
                    ok = false;
                }
            }

            if (version.EnumerateObject().Count() == 1)
            {
                _errors.Add($"{at}: changes nothing");
                ok = false;
            }

            if (versions.Count > 0 && patch <= versions[^1].Patch)
            {
                _errors.Add($"{at}: versions must be in patch order ({patch} is not after {versions[^1].Patch})");
                ok = false;
            }

            versions.Add(new CardVersion(patch, patchElement.GetString()!, version));
        }

        return ok ? versions : null;
    }

    /// <summary>The card object with the given versions' fields laid over it, without "versions" and "patch".</summary>
    private static JsonDocument Merge(JsonElement card, IEnumerable<JsonElement> versions)
    {
        var fields = new Dictionary<string, JsonElement>();
        var order = new List<string>();
        void Put(string name, JsonElement value)
        {
            if (!fields.ContainsKey(name))
                order.Add(name);
            fields[name] = value;
        }

        foreach (var property in card.EnumerateObject().Where(p => p.Name != "versions"))
            Put(property.Name, property.Value);
        foreach (var version in versions)
        {
            foreach (var property in version.EnumerateObject().Where(p => p.Name != "patch"))
                Put(property.Name, property.Value);
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var name in order)
            {
                writer.WritePropertyName(name);
                fields[name].WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    /// <summary>"CS2_029 (Fireball)" for error messages.</summary>
    private static string Label(JsonElement card, int index)
    {
        if (card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("id", out var id))
            return $"cards[{index}]";

        return card.TryGetProperty("name", out var name) ? $"{id} ({name})" : id.ToString();
    }

    #region Cards

    private CardDefinition? ParseCard(JsonFields f, string set, CardFileKind kind)
    {
        var errorsBefore = _errors.Count;
        var behaviourOnly = kind == CardFileKind.BehaviourOnly;

        var id = f.String("id", required: true);
        var name = f.String("name", required: !behaviourOnly);
        var type = f.EnumOrNull<CardType>("type", required: true);

        var isMinion = type == CardType.Minion;
        var isWeapon = type == CardType.Weapon;
        var isSpellLike = type is CardType.Spell or CardType.HeroPower;

        var (target, targetFilter, targetIf) = ParseTarget(f);
        var onPlay = isSpellLike ? Effects(f, "effects") : Effects(f, "battlecry");
        var deathrattle = Effects(f, "deathrattle");
        var triggers = f.Objects("triggers").Select(ParseTrigger).OfType<TriggerSpec>().ToList();
        var auras = f.Objects("auras").Select(a => ParseAura(a, isWeapon)).OfType<AuraSpec>().ToList();
        var quest = f.Has("quest") ? ParseQuest(f.Child("quest")) : null;
        var requires = f.Has("requires") ? ParseRequirements(f.Child("requires")) : null;
        var startOfGame = Effects(f, "startOfGame");
        var onDiscard = Effects(f, "onDiscard");
        var handTriggers = f.Objects("handTriggers").Select(ParseTrigger).OfType<TriggerSpec>().ToList();
        var deckTriggers = f.Objects("deckTriggers").Select(ParseTrigger).OfType<TriggerSpec>().ToList();
        var costModifiers = f.Objects("costModifiers").Select(ParseCostModifier).OfType<CostModifierSpec>().ToList();
        var costAuras = f.Objects("costAuras").Select(ParseCostAura).OfType<CostAuraSpec>().ToList();

        if (kind == CardFileKind.Data)
        {
            foreach (var field in BehaviourFields.Where(f.Has))
                f.Error($"'{field}' is behaviour; data files may only contain what's printed on the card");
        }
        else if (f.Has("vanilla"))
        {
            f.Error("'vanilla' is only used in data files");
        }

        if (behaviourOnly)
        {
            foreach (var field in DataFields.Where(f.Has))
                f.Error($"'{field}' comes from imported card data; behaviour files only describe what the card does");
        }

        var card = new CardDefinition
        {
            Id = id ?? "",
            Name = name ?? id ?? "",
            Type = type ?? CardType.Spell,
            DbfId = f.IntOrNull("dbfId"),
            Set = f.String("set") ?? set,
            Cost = f.Int("cost"),
            Class = f.Enum("class", CardClass.Neutral),
            Classes = f.EnumList<CardClass>("classes"),
            Rarity = f.Enum("rarity", Rarity.Free),
            Race = f.Enum("race", Race.None),
            Attack = f.Int("attack"),
            Health = f.Int("health"),
            Durability = f.Int("durability"),
            Armor = f.Int("armor"),
            Overload = f.Int("overload"),
            ChooseOne = f.StringList("chooseOne"),
            ChooseBoth = Effects(f, "chooseBoth"),
            Keywords = f.Keywords("keywords"),
            SpellDamage = f.Int("spellDamage"),
            Text = f.String("text") ?? "",
            Collectible = f.Bool("collectible", true),
            Target = target,
            TargetFilter = targetFilter,
            TargetIf = targetIf,
            HighlightIf = f.Has("highlightIf") ? ParseConditionValue(f, "highlightIf") : null,
            OnPlay = onPlay,
            Deathrattle = deathrattle,
            Triggers = triggers,
            Auras = auras,
            OnDiscard = onDiscard,
            CastWhenDrawn = f.Bool("castWhenDrawn"),
            HandTriggers = handTriggers,
            DeckTriggers = deckTriggers,
            CostModifiers = costModifiers,
            CostAuras = costAuras,
            HeroPowerId = f.String("heroPower"),
            IsVanilla = f.Bool("vanilla") && kind == CardFileKind.Data,
            IsBehaviourOnly = behaviourOnly,
            IgnoreDataKeywords = f.Bool("ignoreDataKeywords"),
            IsImplemented = !behaviourOnly,
            Quest = quest,
            Requires = requires,
            Unplayable = f.Bool("unplayable"),
            StartsDormant = f.Bool("startsDormant"),
            PlayerAuras = f.EnumList<PlayerFlag>("playerAuras"),
            AttacksOnlyAfterHero = f.Bool("attacksOnlyAfterHero"),
            AttacksOnlyAfterSpell = f.Bool("attacksOnlyAfterSpell"),
            FallbackSpellDamage = f.Int("fallbackSpellDamage"),
            SpellDamageWhileDamaged = f.Int("spellDamageWhileDamaged"),
            InterceptsAdjacentDamage = f.Bool("interceptsAdjacentDamage"),
            IsTreant = f.Bool("isTreant"),
            CopiesLastMinionPlayed = f.Bool("copiesLastMinionPlayed"),
            DiscountsDeathrattlesWithDoom = f.Bool("discountsDeathrattlesWithDoom"),
            RotatingHeroPowers = f.StringList("rotatingHeroPowers"),
            StartingDeckPool = f.String("startingDeckPool"),
            AttackEqualsHealth = f.Bool("attackEqualsHealth"),
            ElusiveToEnemies = f.Bool("elusiveToEnemies"),
            UnlimitedAttacks = f.Bool("unlimitedAttacks"),
            TemporaryStealth = f.Bool("temporaryStealth"),
            CantAttackHeroes = f.Bool("cantAttackHeroes"),
            LoseAttackVsMinions = f.Bool("loseAttackVsMinions"),
            KeepsEnchantments = f.Bool("keepsEnchantments"),
            RemembersKills = f.Bool("remembersKills"),
            AttackFromArmor = f.Bool("attackFromArmor"),
            MimicsEnemyHand = f.Bool("mimicsEnemyHand"),
            ShiftsInHand = f.Has("shiftsInHand") ? ParseFilter(f.Child("shiftsInHand")) : null,
            IdentifyInHand = f.StringList("identifyInHand"),
            StartOfGame = startOfGame,
        };

        // Fields that only make sense for some card types.
        if (!isSpellLike && f.Has("effects"))
            f.Error("only spells and hero powers have 'effects'; minions and weapons use 'battlecry'");
        if (isSpellLike && f.Has("battlecry"))
            f.Error("spells and hero powers use 'effects', not 'battlecry'");
        if (!isMinion && !isWeapon && f.Has("deathrattle"))
            f.Error("only minions and weapons can have a 'deathrattle'");
        if (f.Has("fallbackSpellDamage") && (!isMinion || card.FallbackSpellDamage < 1))
            f.Error("fallbackSpellDamage requires a minion and a positive value");
        if (!isMinion && f.Has("spellDamageWhileDamaged"))
            f.Error("only minions can have conditional spell damage");
        if (!isMinion && f.Has("spellDamage"))
            f.Error("only minions can have 'spellDamage'");
        if (!isMinion && !isWeapon && f.Has("auras"))
            f.Error("only minions and weapons can have 'auras'");
        if (!isMinion && (f.Has("playerAuras") || f.Has("startsDormant") || f.Has("attacksOnlyAfterHero")
                          || f.Has("attackEqualsHealth") || f.Has("elusiveToEnemies")))
            f.Error("'playerAuras', 'startsDormant', 'attacksOnlyAfterHero', 'attackEqualsHealth' and 'elusiveToEnemies' are for minions");
        if (!isWeapon && (f.Has("unlimitedAttacks") || f.Has("cantAttackHeroes") || f.Has("loseAttackVsMinions") || f.Has("keepsEnchantments") || f.Has("attackFromArmor")))
            f.Error("'unlimitedAttacks', 'cantAttackHeroes', 'loseAttackVsMinions', 'keepsEnchantments' and 'attackFromArmor' are for weapons");
        if (quest is not null && (type != CardType.Spell || f.Has("effects")))
            f.Error("a 'quest' is a spell without 'effects'; its 'triggers' use \"do\": \"questProgress\"");
        if (!isMinion && !isWeapon && type is not (CardType.Spell or CardType.HeroPower) && f.Has("triggers"))
            f.Error("only minions, weapons, Secrets and hero powers can have 'triggers'");
        if (f.Has("chooseOne") && (f.Has("effects") || f.Has("battlecry") || f.Has("target")))
            f.Error("a Choose One card takes its target and effects from the options; leave out 'effects', 'battlecry' and 'target'");
        if (f.Has("chooseBoth") && !f.Has("chooseOne"))
            f.Error("'chooseBoth' is for Choose One cards: what they do when both options are chosen");
        if (f.Has("chooseOne") && card.ChooseOne.Count < 2)
            f.Error("'chooseOne' needs at least two option ids");
        if (!isMinion && f.Has("costAuras"))
            f.Error("only minions can have 'costAuras'");
        if (type is CardType.HeroPower && (f.Has("onDiscard") || f.Has("costModifiers") || f.Has("handTriggers")))
            f.Error("hero powers are never in hand, so they can't have 'onDiscard', 'costModifiers' or 'handTriggers'");
        if (type != CardType.Hero && f.Has("armor"))
            f.Error("only heroes have 'armor'");

        if (!behaviourOnly)
        {
            if (type == CardType.Minion && card.Health <= 0)
                f.Error("a minion needs 'health' above 0");
            if (type == CardType.Weapon && card.Durability <= 0)
                f.Error("a weapon needs 'durability' above 0");
            if (type == CardType.Hero && card.Health <= 0)
                f.Error("a hero needs 'health' above 0");
        }

        if (type == CardType.Hero && card.HeroPowerId is null && kind == CardFileKind.Full)
            f.Error("a hero needs a 'heroPower'");
        if (type != CardType.Hero && card.HeroPowerId is not null)
            f.Error("only heroes have a 'heroPower'");

        ValidateTargets(f, card);
        f.CheckUnknownFields();

        return _errors.Count == errorsBefore ? card : null;
    }

    /// <summary>"target": "anyMinion" or "target": { "type": "anyMinion", "where": { "race": "murloc" } }</summary>
    private (TargetType Type, Filter? Filter, Condition? If) ParseTarget(JsonFields f)
    {
        if (f.KindOf("target") != JsonValueKind.Object)
            return (f.Enum("target", TargetType.None), null, null);

        var target = f.Child("target");
        var type = target.EnumOrNull<TargetType>("type", required: true) ?? TargetType.None;
        var filter = target.Has("where") ? ParseFilter(target.Child("where")) : null;
        var condition = target.Has("if") ? ParseConditionValue(target, "if") : null;
        target.CheckUnknownFields();
        return (type, filter, condition);
    }

    private void ValidateTargets(JsonFields f, CardDefinition card)
    {
        var onPlayUsesTarget = card.OnPlay.Any(UsesTarget);

        if (onPlayUsesTarget && card.Target == TargetType.None)
            f.Error("an effect uses 'target', but the card has no 'target' type (e.g. \"target\": \"anyCharacter\")");
        if (!onPlayUsesTarget && card.Target != TargetType.None)
            f.Error("the card has a 'target', but no effect uses it (add \"to\": \"target\")");

        var noChosenTarget = card.Deathrattle
            .Concat(card.OnDiscard)
            .Concat(card.HandTriggers.SelectMany(t => t.Effects))
            .Concat(card.DeckTriggers.SelectMany(t => t.Effects))
            .Concat(card.Triggers.SelectMany(t => t.Effects));
        if (noChosenTarget.Any(UsesTarget))
            f.Error("deathrattles, triggers and 'onDiscard' have no chosen target; use a selector like 'randomEnemyMinion' instead of 'target'");
        if (card.Auras.Any(a => a.To.From is Selector.Target or Selector.EventSubject
                                || a.To.Random is not null
                                || a.To.From.ToString().StartsWith("Random")))
            f.Error("auras can't use 'target', 'eventSubject' or random selectors");

        var outsideTriggers = card.OnPlay.Concat(card.Deathrattle).Concat(card.OnDiscard);
        if (outsideTriggers.Any(e => e.UsedSelectors.Contains(Selector.EventSubject)))
            f.Error("'eventSubject' can only be used inside triggers");
    }

    private static readonly Selector[] TargetSelectors =
        { Selector.Target, Selector.TargetAndAdjacent, Selector.AdjacentToTarget, Selector.OtherEnemyCharacters,
            Selector.TargetAndFriendlyHero };

    private static bool UsesTarget(EffectSpec effect) =>
        effect.UsedSelectors.Any(TargetSelectors.Contains) || effect.If?.UsesTarget == true;

    #endregion

    #region Triggers and auras

    private TriggerSpec? ParseTrigger(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        var on = f.EnumOrNull<TriggerEvent>("on", required: true);
        var scope = f.Enum("scope", on == TriggerEvent.Overkill ? TriggerScope.Any : TriggerScope.Friendly);
        var where = f.Has("where") ? ParseFilter(f.Child("where")) : null;
        PlayerSelector? by = f.Has("by") ? f.Enum("by", PlayerSelector.Friendly) : null;
        var effects = Effects(f, "effects");
        if (effects.Count == 0 && !f.Has("effects"))
            f.Error("missing required field 'effects'");
        var byThis = f.Bool("byThis");
        var byCard = f.Bool("byCard");
        var causeWhere = f.Has("causeWhere") ? ParseFilter(f.Child("causeWhere")) : null;
        var whileDormant = f.Bool("whileDormant");
        var condition = f.Has("if") ? ParseConditionValue(f, "if") : null;
        var queueIf = f.Has("queueIf") ? ParseConditionValue(f, "queueIf") : null;
        var priority = f.Enum("priority", TriggerPriority.Normal);
        var exception = f.String("exception");
        if (exception is null && (queueIf is not null || priority != TriggerPriority.Normal))
            f.Error("'queueIf' and 'priority' are exceptions to the rules: add \"exception\": \"E…\" "
                    + "naming the exception (docs/cards.md, \"Exceptions\")");
        else if (exception is not null && !ExceptionIds.IsMatch(exception))
            f.Error($"'exception' must list exception ids like \"E1\" or \"E1, E13\", got '{exception}'");
        f.CheckUnknownFields();

        return on is null || _errors.Count != errorsBefore
            ? null
            : new TriggerSpec
            {
                Event = on.Value,
                Scope = scope,
                Where = where,
                By = by,
                ByThis = byThis,
                ByCard = byCard,
                CauseWhere = causeWhere,
                WhileDormant = whileDormant,
                If = condition,
                QueueIf = queueIf,
                Priority = priority,
                Exception = exception,
                Effects = effects,
            };
    }

    private static readonly System.Text.RegularExpressions.Regex ExceptionIds =
        new(@"^E\d+(, E\d+)*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static PlayRequirements ParseRequirements(JsonFields f)
    {
        var requirements = new PlayRequirements
        {
            EnemyMinions = f.Int("enemyMinions"),
            Minions = f.Int("minions"),
            Weapon = f.Bool("weapon"),
        };
        f.CheckUnknownFields();
        return requirements;
    }

    private QuestSpec? ParseQuest(JsonFields f)
    {
        var goal = f.Int("goal", required: true);
        var reward = f.String("reward", required: true);
        f.CheckUnknownFields();
        return reward is null || goal <= 0 ? null : new QuestSpec { Goal = goal, RewardId = reward };
    }

    /// <summary>A trigger written inside an effect ("thisTurn", "giveTrigger").</summary>
    private TriggerSpec? NestedTrigger(JsonFields f)
    {
        if (f.KindOf("trigger") != JsonValueKind.Object)
        {
            f.Error("missing required field 'trigger' (an object like { \"on\": \"minionPlayed\", \"effects\": [...] })");
            return null;
        }

        return ParseTrigger(f.Child("trigger"));
    }

    private AuraSpec? ParseAura(JsonFields f, bool onWeapon)
    {
        var errorsBefore = _errors.Count;
        if (!f.Has("to") && !onWeapon && !f.Has("weaponAttack"))
            f.Error("missing required field 'to'");

        var aura = new AuraSpec
        {
            Attack = f.Int("attack"),
            Health = f.Int("health"),
            Keywords = f.Keywords("keywords"),
            To = ParseSelector(f, "to", Selector.Self),
            While = f.Has("while") ? ParseConditionValue(f, "while") : null,
            Per = f.Enum("per", CostCounter.None),
            PerWhere = f.Has("perWhere") ? ParseFilter(f.Child("perWhere")) : null,
            WeaponAttack = f.Int("weaponAttack"),
        };
        f.CheckUnknownFields();
        return _errors.Count == errorsBefore ? aura : null;
    }

    #endregion

    #region Costs

    private CostModifierSpec? ParseCostModifier(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        int? setTo = f.Has("setTo") ? f.Int("setTo") : null;
        if (setTo is null && !f.Has("amount"))
            f.Error("a cost modifier needs 'amount' or 'setTo'");
        if (setTo is not null && (f.Has("amount") || f.Has("per")))
            f.Error("'setTo' can't be combined with 'amount' or 'per'");

        var modifier = new CostModifierSpec
        {
            Amount = f.Int("amount"),
            Per = f.Enum("per", CostCounter.None),
            Where = Where(f),

            SetTo = setTo,
            If = f.Has("if") ? ParseConditionValue(f, "if") : null,
        };
        f.CheckUnknownFields();
        return _errors.Count == errorsBefore ? modifier : null;
    }

    private CostAuraSpec? ParseCostAura(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        var aura = new CostAuraSpec
        {
            Amount = f.Int("amount", required: !f.Has("setTo")),
            SetTo = f.Has("setTo") ? f.Int("setTo") : null,
            Where = Where(f),
            Player = PlayerOf(f),
            Minimum = f.Int("minimum"),
            FirstEachTurn = f.Bool("firstEachTurn"),
        };
        f.CheckUnknownFields();
        return _errors.Count == errorsBefore ? aura : null;
    }

    #endregion

    #region Effects

    private IReadOnlyList<EffectSpec> Effects(JsonFields f, string name) =>
        f.Objects(name).Select(ParseEffect).OfType<EffectSpec>().ToList();

    private EffectSpec? ParseEffect(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        var action = f.String("do", required: true);
        var condition = f.Has("if") ? ParseConditionValue(f, "if") : null;

        EffectSpec? effect = action switch
        {
            null => null,
            "damage" when f.Has("amountFrom") => new DamageFromAttackEffect
            {
                From = f.Enum("amountFrom", AmountSource.TargetAttack),
                To = ParseSelector(f, "to", Selector.EnemyMinions),
                If = condition,
            },
            "damage" => new DamageEffect
            {
                Amount = f.Int("amount", required: true),
                To = To(f),
                Per = f.Enum("per", CostCounter.None),
                AmountMax = f.Has("amountMax") ? f.Int("amountMax") : null,
                If = condition,
            },
            "splitDamage" => new SplitDamageEffect
            {
                Amount = f.Int("amount", required: !f.Has("amountFrom")),
                Each = f.Has("each") ? f.Int("each") : null,
                AmountFrom = f.Has("amountFrom") ? f.Enum("amountFrom", AmountSource.SelfAttack) : null,
                Among = ParseSelector(f, "among", Selector.EnemyCharacters),
                If = condition,
            },
            "heal" => new HealEffect
            {
                Amount = f.Int("amount", required: !f.Has("amountFrom")),
                AmountFrom = f.Has("amountFrom") ? f.Enum("amountFrom", AmountSource.EventAmount) : null,
                To = To(f),
                Per = f.Enum("per", CostCounter.None),
                If = condition,
            },
            "destroy" => new DestroyEffect { To = To(f), Remember = f.Bool("remember"), If = condition },
            "summonRemembered" => new SummonRememberedEffect { Count = f.Int("count", 1), If = condition },
            "recruit" => new RecruitEffect { Where = Where(f), Count = f.Int("count", 1), If = condition },
            "buff" => new BuffEffect
            {
                Attack = f.Int("attack"),
                Health = f.Int("health"),
                ThisTurn = f.Bool("thisTurn"),
                To = To(f),
                Per = f.Enum("per", CostCounter.None),
                PerWhere = f.Has("perWhere") ? ParseFilter(f.Child("perWhere")) : null,
                If = condition,
            },
            "giveKeywords" => new GiveKeywordsEffect { Keywords = f.Keywords("keywords"), To = To(f), If = condition },
            "freeze" => new FreezeEffect { To = To(f), If = condition },
            "silence" => new SilenceEffect { To = To(f), If = condition },
            "draw" => new DrawEffect
            {
                LowestCost = f.Bool("lowestCost"),
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                Where = Where(f),
                If = condition,
            },
            "discard" => new DiscardEffect { Count = f.Int("count", 1), Player = PlayerOf(f), If = condition },
            "gainMana" => new GainManaEffect { Amount = f.Int("amount", required: true), Player = PlayerOf(f), If = condition },
            "gainArmor" => new GainArmorEffect
            {
                Amount = f.Int("amount", required: !f.Has("amountFrom")),
                AmountFrom = f.Has("amountFrom") ? f.Enum("amountFrom", AmountSource.TargetAttack) : null,
                Per = f.Enum("per", CostCounter.None),
                Player = PlayerOf(f),
                If = condition,
            },
            "gainManaCrystals" => new GainManaCrystalsEffect
            {
                Amount = f.Int("amount", 1),
                Empty = f.Bool("empty"),
                Player = PlayerOf(f),
                If = condition,
            },
            "summon" => new SummonEffect
            {
                CardId = f.String("card", required: true) ?? "",
                Count = f.Int("count", 1),
                Per = f.Enum("per", CostCounter.None),
                Player = PlayerOf(f),
                If = condition,
            },
            "summonRandom" => new SummonRandomEffect
            {
                Where = Where(f),
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                If = condition,
            },
            "summonCopy" => new SummonCopyEffect { To = ParseSelector(f, "to", Selector.Self), Count = f.Int("count", 1), If = condition },
            "addToHand" => new AddToHandEffect
            {
                CardId = f.String("card", required: true) ?? "",
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                ThisTurnOnly = f.Bool("thisTurnOnly"),
                If = condition,
            },
            "addRandomToHand" => new AddRandomToHandEffect
            {
                Where = Where(f),
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                OpponentClass = f.Bool("opponentClass"),
                If = condition,
            },
            "copyToHand" => new CopyToHandEffect
            {
                To = To(f),
                Player = PlayerOf(f),
                Count = f.Int("count", 1),
                Cost = f.Has("cost") ? f.Int("cost") : null,
                CostChange = f.Int("costChange"),
                Attack = f.Has("attack") ? f.Int("attack") : null,
                Health = f.Has("health") ? f.Int("health") : null,
                If = condition,
            },
            "shuffleIntoDeck" => new ShuffleIntoDeckEffect
            {
                To = f.Has("to") ? To(f) : null,
                CardId = f.String("card"),
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                If = condition,
            },
            "transform" => new TransformEffect { CardId = f.String("card", required: true) ?? "", To = To(f), If = condition },
            "returnToHand" => new ReturnToHandEffect
            {
                To = To(f),
                CostChange = f.Int("costChange"),
                Cost = f.Has("cost") ? f.Int("cost") : null,
                If = condition,
            },
            "equipWeapon" => new EquipWeaponEffect { CardId = f.String("card", required: true) ?? "", If = condition },
            "destroyWeapon" => new DestroyWeaponEffect { Player = f.Enum("player", PlayerSelector.Enemy), If = condition },
            "buffWeapon" => new BuffWeaponEffect
            {
                Attack = f.Int("attack"),
                Durability = f.Int("durability"),
                Player = PlayerOf(f),
                If = condition,
            },
            "summonFromHand" => new SummonFromHandEffect
            {
                Where = Where(f),
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                If = condition,
            },
            "resurrect" => new ResurrectEffect
            {
                From = f.Enum("from", ResurrectSource.Died),
                Where = Where(f),
                Random = f.Has("random") ? f.Int("random") : null,
                Distinct = f.Bool("distinct"),
                Attack = f.Has("attack") ? f.Int("attack") : null,
                Health = f.Has("health") ? f.Int("health") : null,
                If = condition,
            },
            "summonThis" => new SummonThisEffect { If = condition },
            "discover" => new DiscoverEffect
            {
                Where = Where(f),
                BuffAttack = f.Int("buffAttack"),
                CostChange = f.Int("costChange"),
                BuffHealth = f.Int("buffHealth"),
                Classes = f.EnumList<CardClass>("classes"),
                OpponentClass = f.Bool("opponentClass"),
                From = f.Enum("from", DiscoverSource.Pool),
                Summon = f.Bool("summon"),
                Cast = f.Bool("cast"),
                If = condition,
            },
            "adapt" => new AdaptEffect { To = ParseSelector(f, "to", Selector.Self), Times = f.Int("times", 1), If = condition },
            "giveDeathrattle" => new GiveDeathrattleEffect { To = To(f), Effects = Effects(f, "effects"), If = condition },
            "counter" => new CounterEffect { If = condition },
            "giveImmune" => new GiveImmuneEffect { To = ParseSelector(f, "to", Selector.Self), If = condition },
            "redirectAttack" => new RedirectAttackEffect
            {
                To = ParseSelector(f, "to", Selector.LastSummoned),
                Random = f.Bool("random"),
                If = condition,
            },
            "summonJade" => new SummonJadeEffect { Count = f.Int("count", 1), Player = PlayerOf(f), If = condition },
            "unlockOverload" => new UnlockOverloadEffect { If = condition },
            "forcedDeathPhase" => new ForcedDeathPhaseEffect { If = condition },
            "refreshMana" => new RefreshManaEffect { If = condition },
            "setStats" => new SetStatsEffect
            {
                Attack = f.Has("attack") ? f.Int("attack") : null,
                Health = f.Has("health") ? f.Int("health") : null,
                To = To(f),
                If = condition,
            },
            "doubleAttack" => new DoubleAttackEffect { To = To(f), If = condition },
            "swapStats" => new SwapStatsEffect { To = To(f), If = condition },
            "copyFromDeck" or "copyFromHand" => new CopyCardsEffect
            {
                Count = f.Int("count", 1),
                Player = f.Enum("player", PlayerSelector.Enemy),
                FromHand = action == "copyFromHand",
                Where = Where(f),
                If = condition,
            },
            "summonFromDeckCopy" => new SummonFromDeckCopyEffect
            {
                Player = PlayerOf(f),
                Attack = f.Has("attack") ? f.Int("attack") : null,
                Health = f.Has("health") ? f.Int("health") : null,
                If = condition,
            },
            "doubleHealth" => new DoubleHealthEffect { To = To(f), If = condition },
            "nextCost" => new NextCostEffect
            {
                Where = Where(f),
                Amount = f.Int("amount"),
                SetTo = f.Has("setTo") ? f.Int("setTo") : null,
                Player = PlayerOf(f),
                NextTurn = f.Bool("nextTurn"),
                Uses = f.Has("uses") ? f.Int("uses") : f.Bool("allCards") ? null : 1,
                If = condition,
            },
            "loseImmune" => new LoseImmuneEffect { To = ParseSelector(f, "to", Selector.FriendlyHero), If = condition },
            "destroySecrets" => new DestroySecretsEffect { Player = f.Enum("player", PlayerSelector.Enemy), If = condition },
            "summonOneOf" => new SummonOneOfEffect
            {
                Cards = f.StringList("cards"),
                Count = f.Int("count", 1),
                All = f.Bool("all"),
                If = condition,
            },
            "giveWeaponKeywords" => new GiveWeaponKeywordsEffect { Keywords = f.Keywords("keywords"), ThisTurn = f.Bool("thisTurn"), If = condition },
            "returnNextTurn" => new ReturnNextTurnEffect { If = condition },
            "transformRandom" => new TransformRandomEffect
            {
                To = To(f),
                CostChange = f.Int("costChange"),
                Cost = f.Has("cost") ? f.Int("cost") : null,
                If = condition,
            },
            "changeCostInHand" => new ChangeCostInHandEffect
            {
                Where = Where(f),
                Amount = f.Int("amount", required: true),
                Player = PlayerOf(f),
                If = condition,
            },
            "cantAttackHeroes" => new CantAttackHeroesEffect { To = To(f), If = condition },
            "addOneOf" => new AddOneOfEffect { Cards = f.StringList("cards"), Count = f.Int("count", 1), Player = PlayerOf(f), If = condition },
            "attack" => new ForceAttackEffect { To = ParseSelector(f, "to", Selector.EventSubject), If = condition },
            "grantKeywords" => new GrantKeywordsEffect { Keywords = f.Keywords("keywords"), Where = Where(f) ?? new Filter(), If = condition },
            "loseKeywords" => new LoseKeywordsEffect { Keywords = f.Keywords("keywords"), To = To(f), If = condition },
            "buffDeck" => new BuffDeckEffect { Attack = f.Int("attack"), Health = f.Int("health"), Where = Where(f), If = condition },
            "changeCost" => new ChangeCostEffect { Amount = f.Int("amount", required: true), If = condition },
            "refreshHeroPower" => new RefreshHeroPowerEffect { If = condition },
            "buffHand" => new BuffHandEffect
            {
                Attack = f.Int("attack"),
                Health = f.Int("health"),
                Where = Where(f),
                Random = f.Has("random") ? f.Int("random") : null,
                If = condition,
            },
            "replaceHeroPower" => new ReplaceHeroPowerEffect { CardId = f.String("card", required: true) ?? "", If = condition },
            "resummon" => new ResummonEffect
            {
                To = ParseSelector(f, "to", Selector.EventSubject),
                Attack = f.Has("attack") ? f.Int("attack") : null,
                Health = f.Has("health") ? f.Int("health") : null,
                If = condition,
            },
            "transformInHand" => new TransformInHandEffect
            {
                CardId = f.String("card", required: true) ?? "",
                After = f.Int("after", 1),
                ByOverload = f.Bool("byOverload"),
                ByAmount = f.Bool("byAmount"),
                If = condition,
            },
            "becomeCopy" => new BecomeCopyEffect { Of = ParseSelector(f, "of", Selector.Target), If = condition },
            "triggerDeathrattle" => new TriggerDeathrattleEffect { To = To(f), If = condition },
            "changeControl" => new ChangeControlEffect
            {
                To = To(f),
                Player = PlayerOf(f),
                UntilEndOfTurn = f.Bool("untilEndOfTurn"),
                If = condition,
            },
            "destroyAtTurnStart" => new DestroyAtTurnStartEffect { To = To(f), If = condition },
            "destroyManaCrystals" => new DestroyManaCrystalsEffect { Amount = f.Int("amount", 1), Player = PlayerOf(f), If = condition },
            "mill" => new MillEffect { Count = f.Int("count", 1), Player = f.Enum("player", PlayerSelector.Enemy), If = condition },
            "replaceHero" => new ReplaceHeroEffect { CardId = f.String("card", required: true) ?? "", If = condition },
            "script" => new ScriptEffect
            {
                Name = f.String("name", required: true) ?? "",
                UsesTarget = f.Has("to") && f.Enum("to", Selector.Target) == Selector.Target,
                Cards = f.StringList("cards"),
                Groups = f.StringList("groups"),
                If = condition,
            },
            "extraAttack" => new ExtraAttackEffect { To = ParseSelector(f, "to", Selector.Self), If = condition },
            "buffCthun" => new BuffCthunEffect
            {
                Attack = f.Int("attack"),
                Health = f.Int("health"),
                Taunt = f.Bool("taunt"),
                If = condition,
            },
            "questProgress" => new QuestProgressEffect { Amount = f.Int("amount", 1), If = condition },
            "goDormant" => new GoDormantEffect { If = condition },
            "awaken" => new AwakenEffect { CardId = f.String("card"), Player = PlayerOf(f), If = condition },
            "thisTurn" => NestedTrigger(f) is { } turnTrigger ? new ThisTurnTriggerEffect { Trigger = turnTrigger, If = condition } : null,
            "giveTrigger" => NestedTrigger(f) is { } given ? new GiveTriggerEffect { To = To(f), Trigger = given, If = condition } : null,
            "giveSpellDamage" => new GiveSpellDamageEffect { Amount = f.Int("amount", 1), To = To(f), If = condition },
            "castRandomSpell" => new CastRandomSpellEffect
            {
                Where = Where(f),
                Count = f.Int("count", 1),
                Per = f.Enum("per", CostCounter.None),
                If = condition,
            },
            "extraTurn" => new ExtraTurnEffect { Player = PlayerOf(f), AfterNextTurn = f.Bool("afterNextTurn"), If = condition },
            "setHeroPowerCost" => new SetHeroPowerCostEffect { Cost = f.Int("cost", required: true), ThisPowerOnly = f.Bool("thisPowerOnly"), If = condition },
            "upgradeHeroPower" => new UpgradeHeroPowerEffect
            {
                Upgrades = f.Objects("upgrades").Select(u =>
                {
                    var result = new HeroPowerUpgrade(u.String("from", required: true) ?? "", u.String("to", required: true) ?? "");
                    u.CheckUnknownFields();
                    return result;
                }).ToList(),
                If = condition,
            },
            "nextCostsHealth" => new NextCostsHealthEffect { Where = Where(f), If = condition },
            "thisTurnRule" => new ThisTurnRuleEffect { Rule = f.Enum("rule", PlayerFlag.MinionsSurvive), If = condition },
            "buffThisCard" => new BuffThisCardEffect { Attack = f.Int("attack"), Health = f.Int("health"), If = condition },
            "doubleNextBattlecry" => new DoubleNextBattlecryEffect { If = condition },
            "redirectSpell" => new RedirectSpellEffect { To = ParseSelector(f, "to", Selector.LastSummoned), If = condition },
            "heroStealth" => new HeroStealthEffect { If = condition },
            "stealAtTurnStart" => new StealAtTurnStartEffect { To = To(f), If = condition },
            "minionsAreFiveFive" => new MinionsAreFiveFiveEffect { If = condition },
            "minionsAreFourFour" => new MinionsAreFourFourEffect { If = condition },
            _ => UnknownAction(f, action),
        };

        // For an unknown action we can't tell which fields are valid, so don't report them.
        if (effect is not null)
            f.CheckUnknownFields();
        return _errors.Count == errorsBefore ? effect : null;
    }

    private static EffectSpec? UnknownAction(JsonFields f, string action)
    {
        f.Error($"unknown action '{action}'. Known actions: {string.Join(", ", KnownActions)}");
        return null;
    }

    private SelectorSpec To(JsonFields f) => ParseSelector(f, "to", Selector.Target);

    private Filter? Where(JsonFields f) => f.Has("where") ? ParseFilter(f.Child("where")) : null;

    private static PlayerSelector PlayerOf(JsonFields f) => f.Enum("player", PlayerSelector.Friendly);

    /// <summary>"enemyMinions" or { "from": "enemyMinions", "where": { ... }, "random": 1 }</summary>
    private SelectorSpec ParseSelector(JsonFields f, string name, Selector defaultSelector)
    {
        if (f.KindOf(name) != JsonValueKind.Object)
            return f.Enum(name, defaultSelector);

        var spec = f.Child(name);
        var from = spec.EnumOrNull<Selector>("from", required: true) ?? defaultSelector;
        var where = spec.Has("where") ? ParseFilter(spec.Child("where")) : null;
        int? random = spec.Has("random") ? spec.Int("random") : null;
        spec.CheckUnknownFields();
        return new SelectorSpec { From = from, Where = where, Random = random };
    }

    #endregion

    #region Filters and conditions

    private static Filter ParseFilter(JsonFields f)
    {
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return filter;
    }

    /// <summary>Reads filter fields without checking for unknown ones (conditions add their own fields).</summary>
    private static Filter ReadFilter(JsonFields f)
    {
        int? Optional(string name) => f.Has(name) ? f.Int(name) : null;

        return new Filter
        {
            Race = f.EnumOrNull<Race>("race"),
            NotRace = f.EnumOrNull<Race>("notRace"),
            Type = f.EnumOrNull<CardType>("type"),
            Class = f.EnumOrNull<CardClass>("class"),
            Rarity = f.EnumOrNull<Rarity>("rarity"),
            Cost = Optional("cost"),
            MinCost = Optional("minCost"),
            MaxCost = Optional("maxCost"),
            Attack = Optional("attack"),
            MinAttack = Optional("minAttack"),
            MaxAttack = Optional("maxAttack"),
            MinHealth = Optional("minHealth"),
            MaxHealth = Optional("maxHealth"),
            Id = f.String("id"),
            Keywords = f.Keywords("keywords"),
            NotKeywords = f.Keywords("notKeywords"),
            Damaged = f.Has("damaged") ? f.Bool("damaged") : null,
            Frozen = f.Has("frozen") ? f.Bool("frozen") : null,
            HasDeathrattle = f.Has("hasDeathrattle") ? f.Bool("hasDeathrattle") : null,
            HasOverload = f.Has("hasOverload") ? f.Bool("hasOverload") : null,
            Set = f.String("set"),
            NotId = f.String("notId"),
            HasBattlecry = f.Has("hasBattlecry") ? f.Bool("hasBattlecry") : null,
            IsTreant = f.Has("isTreant") ? f.Bool("isTreant") : null,
        };
    }

    /// <summary>
    /// A condition: a name ("targetDied", "hasWeapon", "enemyHasWeapon", "isEnemyTurn",
    /// "isMyTurn", "damaged") or an object with one key: holding, control, enemyControls,
    /// playedLastTurn, handSize, enemyHandSize, target, not.
    /// </summary>
    private Condition? ParseConditionValue(JsonFields parent, string name)
    {
        if (parent.KindOf(name) == JsonValueKind.String)
        {
            var text = parent.String(name)!;
            return text switch
            {
                "targetDied" => new TargetDiedCondition(),
                "hasWeapon" => new HasWeaponCondition(),
                "enemyHasWeapon" => new HasWeaponCondition { Player = PlayerSelector.Enemy },
                "isEnemyTurn" => new TurnCondition { EnemyTurn = true },
                "isMyTurn" => new TurnCondition { EnemyTurn = false },
                "damaged" => new SelfDamagedCondition(),
                "noDuplicatesInDeck" => new NoDuplicatesCondition(),
                "combo" => new ComboCondition(),
                "hasSecret" => new HasSecretCondition(),
                "overloaded" => new OverloadedCondition(),
                "enemyFrozen" => new EnemyFrozenCondition(),
                "defenderDied" => new DefenderDiedCondition(),
                "attackedMinion" => new AttackedCondition { Hero = false },
                "attackedHero" => new AttackedCondition { Hero = true },
                "canCopyFriendlyMinion" => new CanCopyFriendlyMinionCondition(),
                "selfAlive" => new SelfAliveCondition(),
                "heroHealedThisTurn" => new HeroHealedThisTurnCondition(),
                "heroDamagedThisTurn" => new HeroDamagedThisTurnCondition(),
                "minionDiedThisTurn" => new MinionDiedThisTurnCondition(),
                "hasSpellDamage" => new HasSpellDamageCondition(),
                "eventStartedInDeck" => new EventStartedInDeckCondition(),
                "eventOtherClass" => new EventOtherClassCondition(),
                "eventWasRightmost" => new EventWasRightmostCondition(),
                _ => ConditionError(parent, $"unknown condition '{text}'. Known: {string.Join(", ", SimpleConditions)}, "
                                            + "or an object: holding, control, enemyControls, playedLastTurn, handSize, enemyHandSize, "
                                            + "heroHealth, discardedThisGame, target, cthun, died, castOn, not"),
            };
        }

        var f = parent.Child(name);
        var keys = f.FieldNames.ToList();
        if (keys.Count != 1)
            return ConditionError(f, "a condition object needs exactly one key, e.g. { \"holding\": { \"race\": \"dragon\" } }");

        var key = keys[0];
        Condition? condition = key switch
        {
            "holding" => ParseHolding(f.Child(key)),
            "playedLastTurn" => new PlayedLastTurnCondition { Filter = ParseFilter(f.Child(key)) },
            "target" => ParseTargetCondition(f.Child(key)),
            "heroHealth" => ParseHeroHealth(f.Child(key)),
            "self" => new SelfMatchesCondition { Filter = ParseFilter(f.Child(key)) },
            "deckHasNo" => new DeckHasNoCondition { Filter = ParseFilter(f.Child(key)) },
            "deckCostParity" => ParseDeckCostParity(f.Child(key)),
            "playedThisTurn" => ParsePlayedThisTurn(f.Child(key)),
            "chance" => new ChanceCondition { Percent = f.Int(key) },
            "healthRestoredAtLeast" => new HealthRestoredCondition { Minimum = f.Int(key, required: true) },
            "heroPowerDamageAtLeast" => new HeroPowerDamageCondition { Minimum = f.Int(key, required: true) },
            "armor" => ParseRange(f.Child(key), (min, max) => new ArmorCondition { Min = min, Max = max }),
            "weaponAttack" => ParseRange(f.Child(key), (min, max) => new WeaponAttackCondition { Min = min, Max = max }),
            "manaCrystals" => ParseRange(f.Child(key), (min, max) => new ManaCrystalsCondition { Min = min, Max = max }),
            "discardedThisGame" => ParseDiscarded(f.Child(key)),
            "control" or "enemyControls" => ParseControl(f.Child(key), key == "enemyControls"),
            "handSize" or "enemyHandSize" => ParseHandSize(f.Child(key), key == "enemyHandSize"),
            "not" => ParseConditionValue(f, key) is { } inner ? new NotCondition { Inner = inner } : null,
            "all" => ParseAll(f),
            "cthun" => ParseCthun(f.Child(key)),
            "died" => new DiedCondition { Filter = ParseFilter(f.Child(key)) },
            "castOn" => ParseCastOn(f.Child(key)),
            _ => ConditionError(f, $"unknown condition '{key}'"),
        };

        if (condition is not null)
            f.CheckUnknownFields();
        return condition;
    }

    private static Condition ParseHolding(JsonFields f)
    {
        var currentCost = f.Bool("currentCost");
        bool? started = f.Has("startedInDeck") ? f.Bool("startedInDeck") : null;
        var notClasses = f.EnumList<CardClass>("notClasses");
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new HoldingCondition { Filter = filter, CurrentCost = currentCost, StartedInDeck = started, NotClasses = notClasses };
    }

    private static Condition ParseControl(JsonFields f, bool enemy)
    {
        var min = f.Int("min", 1);
        var other = f.Bool("other");
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new ControlCondition
        {
            Filter = filter,
            Min = min,
            Other = other,
            Player = enemy ? PlayerSelector.Enemy : PlayerSelector.Friendly,
        };
    }

    private static Condition ParseDeckCostParity(JsonFields f)
    {
        var parity = f.EnumOrNull<CostParity>("parity", required: true) ?? CostParity.Even;
        var starting = f.Bool("starting");
        f.CheckUnknownFields();
        return new DeckCostParityCondition { Parity = parity, Starting = starting };
    }

    private static Condition ParseHandSize(JsonFields f, bool enemy)
    {
        int? min = f.Has("min") ? f.Int("min") : null;
        int? max = f.Has("max") ? f.Int("max") : null;
        f.CheckUnknownFields();
        return new HandSizeCondition { Min = min, Max = max, Player = enemy ? PlayerSelector.Enemy : PlayerSelector.Friendly };
    }

    private static Condition ParseTargetCondition(JsonFields f)
    {
        bool? friendly = f.Has("friendly") ? f.Bool("friendly") : null;
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new TargetMatchesCondition { Filter = filter, Friendly = friendly };
    }

    private Condition? ParseAll(JsonFields f)
    {
        if (f.Raw("all") is not { ValueKind: JsonValueKind.Array } list)
            return ConditionError(f, "'all' must be a list of conditions");

        var conditions = new List<Condition>();
        var index = 0;
        foreach (var item in list.EnumerateArray())
        {
            // Wrap each item so the usual parser can read it as a named field.
            using var wrapper = JsonDocument.Parse($"{{\"c\": {item.GetRawText()}}}");
            var fields = new JsonFields(wrapper.RootElement.Clone(), $"all[{index++}]", _errors);
            if (ParseConditionValue(fields, "c") is { } condition)
                conditions.Add(condition);
        }

        return new AllCondition { Conditions = conditions };
    }

    private static Condition ParsePlayedThisTurn(JsonFields f)
    {
        var player = PlayerOf(f);
        var min = f.Int("min", 1);
        int? max = f.Has("max") ? f.Int("max") : null;
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new PlayedThisTurnCondition { Filter = filter, Min = min, Max = max, Player = player };
    }

    private static Condition ParseRange(JsonFields f, Func<int?, int?, Condition> create)
    {
        int? min = f.Has("min") ? f.Int("min") : null;
        int? max = f.Has("max") ? f.Int("max") : null;
        f.CheckUnknownFields();
        return create(min, max);
    }

    private static Condition ParseHeroHealth(JsonFields f)
    {
        int? min = f.Has("min") ? f.Int("min") : null;
        int? max = f.Has("max") ? f.Int("max") : null;
        var player = PlayerOf(f);
        f.CheckUnknownFields();
        return new HeroHealthCondition { Min = min, Max = max, Player = player };
    }

    private static Condition ParseDiscarded(JsonFields f)
    {
        var min = f.Int("min", 1);
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new DiscardedCondition { Filter = filter, Min = min };
    }

    private static Condition ParseCthun(JsonFields f)
    {
        var min = f.Int("minAttack", required: true);
        f.CheckUnknownFields();
        return new CthunCondition { MinAttack = min };
    }

    private static Condition ParseCastOn(JsonFields f)
    {
        bool? friendly = f.Has("friendly") ? f.Bool("friendly") : null;
        var self = f.Bool("self");
        var filter = ReadFilter(f);
        f.CheckUnknownFields();
        return new CastOnCondition { Filter = filter, Friendly = friendly, Self = self };
    }

    private static Condition? ConditionError(JsonFields f, string message)
    {
        f.Error(message);
        return null;
    }

    #endregion
}
