using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

// Built-in effects. The JSON name of each one is in CardLoader.

/// <summary>{"do": "damage", "amount": 6, "to": "target"}</summary>
public sealed class DamageEffect : EffectSpec
{
    public required int Amount { get; init; }

    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        var amount = Amount + (ctx.IsSpell ? ctx.Controller.SpellDamage : 0);
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.DealDamage(ctx.Source, target, amount);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>
/// {"do": "splitDamage", "amount": 3, "among": "enemyCharacters"} — Arcane Missiles.
/// Each point of damage picks a new random target among those still alive.
/// </summary>
public sealed class SplitDamageEffect : EffectSpec
{
    public required int Amount { get; init; }

    public Selector Among { get; init; } = Selector.EnemyCharacters;

    protected override void Run(EffectContext ctx)
    {
        var missiles = Amount + (ctx.IsSpell ? ctx.Controller.SpellDamage : 0);
        for (var i = 0; i < missiles; i++)
        {
            var candidates = Selectors.Resolve(Among, ctx).Where(c => !c.IsMortallyWounded).ToList();
            if (candidates.Count == 0)
                return;

            ctx.Game.DealDamage(ctx.Source, ctx.Game.Rng.Pick(candidates), 1);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { Among };
}

/// <summary>{"do": "heal", "amount": 2, "to": "target"}</summary>
public sealed class HealEffect : EffectSpec
{
    public required int Amount { get; init; }

    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Heal(ctx.Source, target, Amount);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "destroy", "to": "target"}</summary>
public sealed class DestroyEffect : EffectSpec
{
    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Destroy(target);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "buff", "attack": 1, "health": 1, "to": "target", "thisTurn": false}</summary>
public sealed class BuffEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    /// <summary>Attack bonus only lasts until the end of the turn (Abusive Sergeant).</summary>
    public bool ThisTurn { get; init; }

    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Buff(target, Attack, Health, ThisTurn);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "giveKeywords", "keywords": ["taunt"], "to": "target"}</summary>
public sealed class GiveKeywordsEffect : EffectSpec
{
    public required Keyword Keywords { get; init; }

    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.GiveKeywords(target, Keywords);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "freeze", "to": "target"}</summary>
public sealed class FreezeEffect : EffectSpec
{
    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Freeze(target);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "silence", "to": "target"}</summary>
public sealed class SilenceEffect : EffectSpec
{
    public Selector To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.Silence(target);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To };
}

/// <summary>{"do": "draw", "count": 1, "player": "friendly"}</summary>
public sealed class DrawEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.DrawCard(player);
        }
    }
}

/// <summary>{"do": "discard", "count": 1} — discards random cards.</summary>
public sealed class DiscardEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.DiscardRandomCard(player);
        }
    }
}

/// <summary>{"do": "gainMana", "amount": 1} — mana for this turn only (The Coin).</summary>
public sealed class GainManaEffect : EffectSpec
{
    public required int Amount { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.GainMana(player, Amount);
    }
}

/// <summary>{"do": "gainArmor", "amount": 2}</summary>
public sealed class GainArmorEffect : EffectSpec
{
    public required int Amount { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.GainArmor(player, Amount);
    }
}

/// <summary>
/// {"do": "summon", "card": "skele21", "count": 1, "player": "friendly"}.
/// Battlecry summons appear to the right of the minion, deathrattle summons where it died.
/// </summary>
public sealed class SummonEffect : CardReferenceEffect
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override CardType? ExpectedType => CardType.Minion;

    protected override void Run(EffectContext ctx)
    {
        var card = Card(ctx);
        foreach (var player in ctx.Players(Player))
        {
            var position = StartPosition(ctx, player);
            for (var i = 0; i < Count; i++)
            {
                var minion = ctx.Game.Summon(player, card, position);
                if (minion is not null && position is not null)
                    position = player.Board.IndexOf(minion) + 1;
            }
        }
    }

    private static int? StartPosition(EffectContext ctx, Player player)
    {
        if (player != ctx.Controller)
            return null;
        if (ctx.Position is { } deathPosition)
            return deathPosition;
        if (ctx.Source is Minion source && player.Board.IndexOf(source) is var index and >= 0)
            return index + 1;
        return null;
    }
}

/// <summary>{"do": "addToHand", "card": "GAME_005", "count": 1}</summary>
public sealed class AddToHandEffect : CardReferenceEffect
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        var card = Card(ctx);
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.AddToHand(player, card);
        }
    }
}

/// <summary>{"do": "equipWeapon", "card": "CS2_082"}</summary>
public sealed class EquipWeaponEffect : CardReferenceEffect
{
    protected override CardType? ExpectedType => CardType.Weapon;

    protected override void Run(EffectContext ctx) => ctx.Game.EquipWeapon(ctx.Controller, Card(ctx));
}
