using System.Text.Json;
using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Cards.Loading;

/// <summary>
/// Turns card JSON into <see cref="CardDefinition"/>s. Collects every error
/// instead of stopping at the first one, so a broken file reports everything at once.
///
/// File format: { "set": "CORE", "cards": [ { ...card... }, ... ] }.
/// Data files (e.g. imported from HearthstoneJSON) use the same format but may
/// only contain what's printed on cards, never behaviour.
/// See docs/cards.md for the full description.
/// </summary>
internal sealed class CardLoader
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly List<string> _errors;

    public CardLoader(List<string> errors)
    {
        _errors = errors;
    }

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
            file.String("source"); // free-form description, e.g. "HearthstoneJSON 22611 ruRU"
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
                    var fields = new JsonFields(element, $"{sourceName}: {Label(element, index++)}", _errors);
                    if (ParseCard(fields, set, dataOnly) is { } card)
                        cards.Add(card);
                }
            }

            file.CheckUnknownFields();
        }

        return cards;
    }

    /// <summary>"CS2_029 (Fireball)" for error messages.</summary>
    private static string Label(JsonElement card, int index)
    {
        if (card.ValueKind != JsonValueKind.Object || !card.TryGetProperty("id", out var id))
            return $"cards[{index}]";

        return card.TryGetProperty("name", out var name) ? $"{id} ({name})" : id.ToString();
    }

    private static readonly string[] BehaviourFields =
        { "target", "effects", "battlecry", "deathrattle", "triggers", "auras", "heroPower" };

    private CardDefinition? ParseCard(JsonFields f, string set, bool dataOnly)
    {
        var errorsBefore = _errors.Count;

        var id = f.String("id", required: true);
        var name = f.String("name", required: true);
        var type = f.EnumOrNull<CardType>("type", required: true);

        var isMinion = type == CardType.Minion;
        var isWeapon = type == CardType.Weapon;
        var isSpellLike = type is CardType.Spell or CardType.HeroPower;

        var target = f.Enum("target", TargetType.None);
        var onPlay = isSpellLike ? Effects(f, "effects") : Effects(f, "battlecry");
        var deathrattle = Effects(f, "deathrattle");
        var triggers = f.Objects("triggers").Select(ParseTrigger).OfType<TriggerSpec>().ToList();
        var auras = f.Objects("auras").Select(ParseAura).OfType<AuraSpec>().ToList();

        var card = new CardDefinition
        {
            Id = id ?? "",
            Name = name ?? "",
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
            Keywords = f.Keywords("keywords"),
            SpellDamage = f.Int("spellDamage"),
            Text = f.String("text") ?? "",
            Collectible = f.Bool("collectible", true),
            Target = target,
            OnPlay = onPlay,
            Deathrattle = deathrattle,
            Triggers = triggers,
            Auras = auras,
            HeroPowerId = f.String("heroPower"),
            IsVanilla = f.Bool("vanilla") && dataOnly,
        };

        if (dataOnly)
        {
            foreach (var field in BehaviourFields.Where(f.Has))
                f.Error($"'{field}' is behaviour; data files may only contain what's printed on the card");
        }
        else if (f.Has("vanilla"))
        {
            f.Error("'vanilla' is only used in data files");
        }

        // Fields that only make sense for some card types.
        if (!isSpellLike && f.Has("effects"))
            f.Error("only spells and hero powers have 'effects'; minions and weapons use 'battlecry'");
        if (isSpellLike && f.Has("battlecry"))
            f.Error("spells and hero powers use 'effects', not 'battlecry'");
        if (!isMinion && !isWeapon && f.Has("deathrattle"))
            f.Error("only minions and weapons can have a 'deathrattle'");
        if (!isMinion && (f.Has("auras") || f.Has("spellDamage")))
            f.Error("only minions can have 'auras' or 'spellDamage'");
        if (!isMinion && !isWeapon && f.Has("triggers"))
            f.Error("only minions and weapons can have 'triggers'");

        if (type == CardType.Minion && card.Health <= 0)
            f.Error("a minion needs 'health' above 0");
        if (type == CardType.Weapon && card.Durability <= 0)
            f.Error("a weapon needs 'durability' above 0");
        if (type == CardType.Hero)
        {
            if (card.Health <= 0)
                f.Error("a hero needs 'health' above 0");
            if (card.HeroPowerId is null && !dataOnly)
                f.Error("a hero needs a 'heroPower'");
        }
        else if (card.HeroPowerId is not null)
        {
            f.Error("only heroes have a 'heroPower'");
        }

        ValidateTargets(f, card);
        f.CheckUnknownFields();

        return _errors.Count == errorsBefore ? card : null;
    }

    private void ValidateTargets(JsonFields f, CardDefinition card)
    {
        var onPlayUsesTarget = card.OnPlay.Any(UsesTarget);

        if (onPlayUsesTarget && card.Target == TargetType.None)
            f.Error("an effect uses 'target', but the card has no 'target' type (e.g. \"target\": \"anyCharacter\")");
        if (!onPlayUsesTarget && card.Target != TargetType.None)
            f.Error("the card has a 'target', but no effect uses it (add \"to\": \"target\")");

        var noChosenTarget = card.Deathrattle
            .Concat(card.Triggers.SelectMany(t => t.Effects));
        if (noChosenTarget.Any(UsesTarget))
            f.Error("deathrattles and triggers have no chosen target; use a selector like 'randomEnemyMinion' instead of 'target'");
        if (card.Auras.Any(a => a.To is Selector.Target or Selector.EventSubject || a.To.ToString().StartsWith("Random")))
            f.Error("auras can't use 'target', 'eventSubject' or random selectors");

        var outsideTriggers = card.OnPlay.Concat(card.Deathrattle);
        if (outsideTriggers.Any(e => e.UsedSelectors.Contains(Selector.EventSubject)))
            f.Error("'eventSubject' can only be used inside triggers");
    }

    private static bool UsesTarget(EffectSpec effect) =>
        effect.UsedSelectors.Contains(Selector.Target) || effect.If?.UsesTarget == true;

    private IReadOnlyList<EffectSpec> Effects(JsonFields f, string name) =>
        f.Objects(name).Select(ParseEffect).OfType<EffectSpec>().ToList();

    private TriggerSpec? ParseTrigger(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        var on = f.EnumOrNull<TriggerEvent>("on", required: true);
        var scope = f.Enum("scope", TriggerScope.Friendly);
        var effects = Effects(f, "effects");
        if (effects.Count == 0 && !f.Has("effects"))
            f.Error("missing required field 'effects'");
        f.CheckUnknownFields();

        return on is null || _errors.Count != errorsBefore
            ? null
            : new TriggerSpec { Event = on.Value, Scope = scope, Effects = effects };
    }

    private AuraSpec? ParseAura(JsonFields f)
    {
        var to = f.EnumOrNull<Selector>("to", required: true);
        var aura = new AuraSpec { Attack = f.Int("attack"), Health = f.Int("health"), To = to ?? Selector.Self };
        f.CheckUnknownFields();
        return to is null ? null : aura;
    }

    private EffectSpec? ParseEffect(JsonFields f)
    {
        var errorsBefore = _errors.Count;
        var action = f.String("do", required: true);
        var condition = ParseCondition(f);

        EffectSpec? effect = action switch
        {
            null => null,
            "damage" => new DamageEffect { Amount = f.Int("amount", required: true), To = To(f), If = condition },
            "splitDamage" => new SplitDamageEffect
            {
                Amount = f.Int("amount", required: true),
                Among = f.Enum("among", Selector.EnemyCharacters),
                If = condition,
            },
            "heal" => new HealEffect { Amount = f.Int("amount", required: true), To = To(f), If = condition },
            "destroy" => new DestroyEffect { To = To(f), If = condition },
            "buff" => new BuffEffect
            {
                Attack = f.Int("attack"),
                Health = f.Int("health"),
                ThisTurn = f.Bool("thisTurn"),
                To = To(f),
                If = condition,
            },
            "giveKeywords" => new GiveKeywordsEffect { Keywords = f.Keywords("keywords"), To = To(f), If = condition },
            "freeze" => new FreezeEffect { To = To(f), If = condition },
            "silence" => new SilenceEffect { To = To(f), If = condition },
            "draw" => new DrawEffect { Count = f.Int("count", 1), Player = PlayerOf(f), If = condition },
            "discard" => new DiscardEffect { Count = f.Int("count", 1), Player = PlayerOf(f), If = condition },
            "gainMana" => new GainManaEffect { Amount = f.Int("amount", required: true), Player = PlayerOf(f), If = condition },
            "gainArmor" => new GainArmorEffect { Amount = f.Int("amount", required: true), Player = PlayerOf(f), If = condition },
            "summon" => new SummonEffect
            {
                CardId = f.String("card", required: true) ?? "",
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                If = condition,
            },
            "addToHand" => new AddToHandEffect
            {
                CardId = f.String("card", required: true) ?? "",
                Count = f.Int("count", 1),
                Player = PlayerOf(f),
                If = condition,
            },
            "equipWeapon" => new EquipWeaponEffect { CardId = f.String("card", required: true) ?? "", If = condition },
            "script" => new ScriptEffect { Name = f.String("name", required: true) ?? "", If = condition },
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

    public static readonly string[] KnownActions =
    {
        "damage", "splitDamage", "heal", "destroy", "buff", "giveKeywords", "freeze", "silence",
        "draw", "discard", "gainMana", "gainArmor", "summon", "addToHand", "equipWeapon", "script",
    };

    private static Selector To(JsonFields f) => f.Enum("to", Selector.Target);

    private static PlayerSelector PlayerOf(JsonFields f) => f.Enum("player", PlayerSelector.Friendly);

    private static Condition? ParseCondition(JsonFields f)
    {
        var name = f.String("if");
        return name switch
        {
            null => null,
            "targetDied" => new TargetDiedCondition(),
            _ => ReportUnknownCondition(f, name),
        };
    }

    private static Condition? ReportUnknownCondition(JsonFields f, string name)
    {
        f.Error($"unknown condition '{name}'. Known conditions: targetDied");
        return null;
    }
}
