using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// Everything an effect needs to know when it resolves.
/// </summary>
/// <param name="Game">The game the effect happens in.</param>
/// <param name="Controller">The player the effect belongs to.</param>
/// <param name="Source">The card, minion, weapon or hero the effect comes from.</param>
/// <param name="Target">The target the player chose, if the card has one.</param>
public sealed record EffectContext(Game Game, Player Controller, Entity Source, Character? Target)
{
    /// <summary>For triggers: the entity the event happened to (the minion that died, etc.).</summary>
    public Entity? EventSubject { get; init; }

    /// <summary>For triggers: how much damage, healing or armor the event was about.</summary>
    public int? EventAmount { get; init; }

    /// <summary>For deathrattles: board position the minion died at.</summary>
    public int? Position { get; init; }

    /// <summary>For scripts: the card ids from the effect's "cards" (tokens, options), in order.</summary>
    public IReadOnlyList<string> ScriptCards { get; init; } = Array.Empty<string>();

    /// <summary>For scripts: the names of the card groups from the effect's "groups".</summary>
    public IReadOnlyList<string> ScriptGroups { get; init; } = Array.Empty<string>();

    /// <summary>The script's n-th card from "cards" (from 0).</summary>
    internal CardDefinition ScriptCard(int index) => Game.Cards.Get(ScriptCards[index]);

    /// <summary>The script's "cards" that are loaded, in order.</summary>
    internal IReadOnlyList<CardDefinition> ScriptCardList() =>
        ScriptCards.Select(id => Game.Cards.TryGet(id, out var card) ? card : null).OfType<CardDefinition>().ToList();

    /// <summary>The effect is a Hero Power: its keywords (Lifesteal) apply instead of the weapon's.</summary>
    public bool IsHeroPower { get; init; }
    internal int HeroPowerDamageBonus { get; init; }

    /// <summary>Changes made by this effect are shown as coming from this card (an adaptation) instead of the source.</summary>
    public string? EnchantmentCardId { get; init; }

    /// <summary>Keywords the damage of this effect carries, when they aren't the source's own.</summary>
    internal Keyword? DamageKeywords => IsHeroPower ? Controller.HeroPower.Keywords
        : Source is Card { Definition.Type: CardType.Spell } spell
            ? spell.Definition.Keywords | spell.ExtraKeywords
              | (!spell.SuppressSpellLifesteal && Game.HasFlag(Controller, PlayerFlag.SpellLifesteal) ? Keyword.Lifesteal : Keyword.None)
            : null;

    public int SpellDamage => Controller.SpellDamage + (Source is Card card ? card.SpellDamageBonus : 0);

    /// <summary>Spell effects get bonus damage from Spell Damage.</summary>
    public bool IsSpell => Source is Card { Definition.Type: CardType.Spell };

    public Character RequiredTarget =>
        Target ?? throw new InvalidOperationException("This effect requires a target.");

    public IEnumerable<Player> Players(PlayerSelector selector) => selector switch
    {
        PlayerSelector.Friendly => new[] { Controller },
        PlayerSelector.Enemy => new[] { Controller.Opponent },
        PlayerSelector.Both => new[] { Controller, Controller.Opponent },
        _ => throw new ArgumentOutOfRangeException(nameof(selector)),
    };
}
