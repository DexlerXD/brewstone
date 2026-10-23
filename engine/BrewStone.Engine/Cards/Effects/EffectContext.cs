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

    /// <summary>The effect is a Hero Power: its keywords (Lifesteal) apply instead of the weapon's.</summary>
    public bool IsHeroPower { get; init; }

    /// <summary>Changes made by this effect are shown as coming from this card (an adaptation) instead of the source.</summary>
    public string? EnchantmentCardId { get; init; }

    /// <summary>Keywords the damage of this effect carries, when they aren't the source's own.</summary>
    internal Keyword? DamageKeywords => IsHeroPower ? Controller.HeroPower.Keywords : null;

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
