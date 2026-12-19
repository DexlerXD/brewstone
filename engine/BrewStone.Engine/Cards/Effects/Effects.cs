using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

// Built-in effects. The JSON name of each one is in CardLoader.

/// <summary>{"do": "damage", "amount": 6, "to": "target"}</summary>
public sealed class DamageEffect : EffectSpec
{
    public required int Amount { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    /// <summary>Multiply by a count: {"per": "cardsPlayedThisTurn"} (Spectral Pillager).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    /// <summary>A random amount from "amount" to this for each target (Lightning Storm: 2-3).</summary>
    public int? AmountMax { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var amount = Amount * ctx.Game.Count(Per, null, ctx.Controller, ctx.Source)
                     + (ctx.IsSpell ? ctx.SpellDamage : ctx.HeroPowerDamageBonus);
        var multiplier = ctx.Game.SpellMultiplier(ctx);
        foreach (var target in Selectors.Resolve(To, ctx).ToList())
        {
            var dealt = AmountMax is { } max ? amount + ctx.Game.Rng.Next(max - Amount + 1) : amount;
            ctx.Game.DealDamage(ctx.Source, target, dealt * multiplier, ctx.DamageKeywords);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "splitDamage", "amount": 3, "among": "enemyCharacters"} — Arcane Missiles.
/// Each point of damage picks a new random target among those still alive.
/// </summary>
public sealed class SplitDamageEffect : EffectSpec
{
    public required int Amount { get; init; }

    public SelectorSpec Among { get; init; } = Selector.EnemyCharacters;

    /// <summary>
    /// Damage of each missile ("each": 3 — Greater Arcane Missiles: "Amount" missiles of 3).
    /// Without it each missile deals 1 and Spell Damage adds missiles.
    /// </summary>
    public int? Each { get; init; }

    /// <summary>"amountFrom": "selfAttack" — as many missiles as the source's attack (C'Thun); no Spell Damage.</summary>
    public AmountSource? AmountFrom { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var spellDamage = ctx.IsSpell && AmountFrom is null ? ctx.SpellDamage : 0;
        var amount = AmountFrom is { } from ? Amounts.Of(from, ctx) : Amount;
        var missiles = Each is null ? amount + spellDamage : amount;
        var damage = (Each is { } each ? each + spellDamage : 1) * ctx.Game.SpellMultiplier(ctx);
        for (var i = 0; i < missiles; i++)
        {
            var candidates = Selectors.Resolve(Among, ctx).Where(c => !c.IsMortallyWounded).ToList();
            if (candidates.Count == 0)
                return;

            // Each missile resolves before the next one is aimed (Mad Bomber hitting a Dragon Egg
            // can hit the Whelp with a later bomb).
            var target = ctx.Game.Rng.Pick(candidates);
            ctx.Game.Step(() => ctx.Game.DealDamage(ctx.Source, target, damage, ctx.DamageKeywords));
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { Among.From };
}

/// <summary>{"do": "heal", "amount": 2, "to": "target"}</summary>
public sealed class HealEffect : EffectSpec
{
    public required int Amount { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    /// <summary>Multiply by a count: {"per": "enemyMinions"} (Cult Apothecary).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    /// <summary>{"amountFrom": "eventAmount"} — as much as the event (Hallazeal: the damage dealt).</summary>
    public AmountSource? AmountFrom { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var amount = (AmountFrom is { } from ? Amounts.Of(from, ctx) : Amount * ctx.Game.Count(Per, null, ctx.Controller, ctx.Source))
                     * ctx.Game.SpellMultiplier(ctx);
        foreach (var target in Selectors.Resolve(To, ctx).ToList())
            ctx.Game.Heal(ctx.Source, target, amount);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "destroy", "to": "target"}. With "remember": true the source minion remembers
/// what it destroyed, for a later {"do": "summonRemembered"} (Carnivorous Cube).
/// </summary>
public sealed class DestroyEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public bool Remember { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
        {
            if (Remember && ctx.Source is Minion source && target is Minion victim)
                source.Remembered.Add(victim.Definition);
            ctx.Game.Destroy(target);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "buff", "attack": 1, "health": 1, "to": "target", "thisTurn": false}</summary>
public sealed class BuffEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    /// <summary>Attack bonus only lasts until the end of the turn (Abusive Sergeant).</summary>
    public bool ThisTurn { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    /// <summary>Multiply by a count: {"per": "enemyMinions"} (Cyclopian Horror).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    public Filter? PerWhere { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var times = ctx.Game.Count(Per, PerWhere, ctx.Controller, ctx.Source);
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Buff(target, Attack * times, Health * times, ThisTurn);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "giveKeywords", "keywords": ["taunt"], "to": "target"}</summary>
public sealed class GiveKeywordsEffect : EffectSpec
{
    public required Keyword Keywords { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.GiveKeywords(target, Keywords);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "freeze", "to": "target"}</summary>
public sealed class FreezeEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Freeze(target);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "silence", "to": "target"}</summary>
public sealed class SilenceEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.Silence(target);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "draw", "count": 1, "player": "friendly"}. With "where" it draws a random
/// matching card from the deck instead ("draw a Murloc"); nothing if there is none.
/// </summary>
public sealed class DrawEffect : EffectSpec
{
    public bool LowestCost { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public Filter? Where { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
            {
                if (Where is null)
                    ctx.Game.DrawCard(player);
                else
                    ctx.Game.DrawMatching(player, Where, LowestCost);
            }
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
    public int Amount { get; init; }

    /// <summary>{"amountFrom": "targetAttack"} instead of a fixed amount (Earthen Scales).</summary>
    public AmountSource? AmountFrom { get; init; }

    /// <summary>Multiply by a count (Drywhisker Armorer: 2 per enemy minion).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        var amount = AmountFrom is { } from
            ? Amounts.Of(from, ctx)
            : Amount * ctx.Game.Count(Per, null, ctx.Controller, ctx.Source);

        foreach (var player in ctx.Players(Player))
            ctx.Game.GainArmor(player, amount);
    }

    internal override IEnumerable<Selector> UsedSelectors =>
        AmountFrom == AmountSource.TargetAttack ? new[] { Selector.Target } : Array.Empty<Selector>();
}

/// <summary>
/// {"do": "summon", "card": "skele21", "count": 1, "player": "friendly"}.
/// Battlecry summons appear to the right of the minion, deathrattle summons where it died.
/// </summary>
public sealed class SummonEffect : CardReferenceEffect
{
    public int Count { get; init; } = 1;

    /// <summary>Multiply the count: {"per": "enemyMinions"} (Unleash the Hounds).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override CardType? ExpectedType => CardType.Minion;

    protected override void Run(EffectContext ctx)
    {
        var card = Card(ctx);
        foreach (var player in ctx.Players(Player))
        {
            var position = StartPosition(ctx, player);
            var count = Count * ctx.Game.Count(Per, null, ctx.Controller, ctx.Source);
            for (var i = 0; i < count; i++)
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

    /// <summary>The card leaves the hand at the end of the turn (Unstable Evolution).</summary>
    public bool ThisTurnOnly { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var card = Card(ctx);
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
            {
                if (ctx.Game.AddToHand(player, card) is { } added && ThisTurnOnly)
                    added.ExpiresAtTurnEnd = true;
            }
        }
    }
}

/// <summary>{"do": "equipWeapon", "card": "CS2_082"}</summary>
public sealed class EquipWeaponEffect : CardReferenceEffect
{
    protected override CardType? ExpectedType => CardType.Weapon;

    protected override void Run(EffectContext ctx) => ctx.Game.EquipWeapon(ctx.Controller, Card(ctx));
}

/// <summary>{"do": "transform", "card": "CS2_tk1", "to": "target"} — Polymorph, Hex.</summary>
public sealed class TransformEffect : CardReferenceEffect
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override CardType? ExpectedType => CardType.Minion;

    protected override void Run(EffectContext ctx)
    {
        var card = Card(ctx);
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
            ctx.Game.Transform(minion, card);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "returnToHand", "to": "target"} — Sap, Youthful Brewmaster.</summary>
public sealed class ReturnToHandEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    /// <summary>The returned card costs this much more (Freezing Trap: 2) or less (Shadowstep: -2).</summary>
    public int CostChange { get; init; }

    /// <summary>The returned card costs exactly this (Grumble: 1).</summary>
    public int? Cost { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
        {
            if (ctx.Game.ReturnToHand(minion) is not { } card)
                continue;
            if (CostChange != 0)
                ctx.Game.ChangeCost(card, CostChange);
            if (Cost is { } cost)
                ctx.Game.ChangeCost(card, cost - card.Definition.Cost);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "copyToHand", "to": "target", "player": "friendly"} — adds a copy of the minion's card.</summary>
public sealed class CopyToHandEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public int Count { get; init; } = 1;

    /// <summary>The copies cost this much (Mana Bind: 0).</summary>
    public int? Cost { get; init; }

    /// <summary>The copies cost this much more or less (Cheat Death: -2).</summary>
    public int CostChange { get; init; }

    /// <summary>The copies are this size (Sonya Shadowdancer: 1/1).</summary>
    public int? Attack { get; init; }

    public int? Health { get; init; }

    protected override void Run(EffectContext ctx)
    {
        // A minion, or the card of an event (Mana Bind copies the spell being cast).
        var definitions = To.From == Selector.EventSubject && ctx.EventSubject is Card card
            ? new List<CardDefinition> { card.Definition }
            : Selectors.Resolve(To, ctx).OfType<Minion>().Select(m => m.Definition).ToList();

        foreach (var player in ctx.Players(Player))
        {
            foreach (var definition in definitions)
            {
                for (var i = 0; i < Count; i++)
                {
                    if (ctx.Game.AddToHand(player, definition) is not { } copy)
                        continue;
                    if (Cost is { } cost)
                        ctx.Game.ChangeCost(copy, cost - definition.Cost);
                    if (CostChange != 0)
                        ctx.Game.ChangeCost(copy, CostChange);
                    if (Attack is not null || Health is not null)
                        ctx.Game.BuffInHand(copy, (Attack ?? definition.Attack) - definition.Attack,
                            (Health ?? definition.Health) - definition.Health);
                }
            }
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "summonCopy", "to": "self", "count": 2} — summons exact copies (stats, buffs, damage)
/// of minions (Doppelgangster); copies appear to the right of the original.
/// </summary>
public sealed class SummonCopyEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Self;

    public int Count { get; init; } = 1;

    protected override void Run(EffectContext ctx)
    {
        foreach (var original in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.SummonCopy(original, ctx.Position);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "addRandomToHand", "where": { "race": "dragon" }, "count": 1} — random collectible
/// cards matching the filter, from the cards of the game (and its format, if set).
/// </summary>
public sealed class AddRandomToHandEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    /// <summary>Only cards of the opponent's class (Swashburglar).</summary>
    public bool OpponentClass { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var opponentClass = ctx.Controller.Opponent.Hero.Definition.Class;
        var pool = ctx.Game.RandomCardPool(Where)
            .Where(c => !OpponentClass || c.Class == opponentClass || c.Classes.Contains(opponentClass))
            .ToList();
        if (pool.Count == 0)
            return;

        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.AddToHand(player, ctx.Game.Rng.Pick(pool));
        }
    }
}

/// <summary>{"do": "summonRandom", "where": { "type": "minion", "cost": 1 }, "player": "enemy"}</summary>
public sealed class SummonRandomEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(Where).Where(c => c.Type == CardType.Minion).ToList();
        if (pool.Count == 0)
            return;

        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.Summon(player, ctx.Game.Rng.Pick(pool));
        }
    }
}

/// <summary>
/// {"do": "shuffleIntoDeck", "card": "id", "count": 3, "player": "enemy"}; without "card"
/// it shuffles the source's own card (Weasel Tunneler: "shuffle this minion into your opponent's deck").
/// </summary>
public sealed class ShuffleIntoDeckEffect : EffectSpec
{
    public string? CardId { get; init; }

    /// <summary>Copy the selected minion's printed definition instead of the source.</summary>
    public SelectorSpec? To { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        var card = CardId is not null
            ? ctx.Game.Cards.Get(CardId)
            : ctx.Source switch
            {
                Minion minion => minion.Definition,
                Card c => c.Definition,
                Weapon weapon => weapon.Definition,
                _ => null,
            };
        var definitions = To is not null
            ? Selectors.Resolve(To, ctx).OfType<Minion>().Select(m => m.Definition).ToList()
            : card is not null ? new List<CardDefinition> { card } : new List<CardDefinition>();
        foreach (var player in ctx.Players(Player))
        foreach (var definition in definitions)
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.ShuffleIntoDeck(player, definition);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => To is not null ? new[] { To.From } : Array.Empty<Selector>();

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (CardId is not null && !allowMissingCards && !database.TryGet(CardId, out _))
            yield return $"unknown card '{CardId}'";
    }
}

/// <summary>{"do": "destroyWeapon", "player": "enemy"}</summary>
public sealed class DestroyWeaponEffect : EffectSpec
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Enemy;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.DestroyWeapon(player);
    }
}

/// <summary>{"do": "buffWeapon", "attack": 1, "durability": -1, "player": "enemy"}</summary>
public sealed class BuffWeaponEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Durability { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.BuffWeapon(player, Attack, Durability);
    }
}

/// <summary>{"do": "gainManaCrystals", "amount": 1, "empty": true, "player": "enemy"} — Wild Growth, Arcane Golem.</summary>
public sealed class GainManaCrystalsEffect : EffectSpec
{
    public int Amount { get; init; } = 1;

    /// <summary>Empty crystals refill next turn; full ones can be used right away.</summary>
    public bool Empty { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.GainManaCrystals(player, Amount, Empty);
    }
}

/// <summary>{"do": "summonRemembered", "count": 2} — summons what the source remembered (Carnivorous Cube).</summary>
public sealed class SummonRememberedEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is not Minion source)
            return;

        foreach (var card in source.Remembered.ToList())
        {
            var position = ctx.Position;
            for (var i = 0; i < Count; i++)
            {
                var minion = ctx.Game.Summon(ctx.Controller, card, position);
                if (minion is not null && position is not null)
                    position = ctx.Controller.Board.IndexOf(minion) + 1;
            }
        }
    }
}

/// <summary>{"do": "recruit", "where": { "race": "demon" }, "count": 1} — summons random matching minions from your deck.</summary>
public sealed class RecruitEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Count { get; init; } = 1;

    protected override void Run(EffectContext ctx)
    {
        for (var i = 0; i < Count; i++)
            ctx.Game.Recruit(ctx.Controller, Where);
    }
}


// ---- Warlock and friends ----

/// <summary>
/// {"do": "damage", "amountFrom": "targetAttack", "to": "enemyMinions"} — damage equal to an attack value
/// (Shadowflame: the destroyed target's; Sergeant Sally: her own). Not boosted by Spell Damage.
/// </summary>
public sealed class DamageFromAttackEffect : EffectSpec
{
    public required AmountSource From { get; init; }

    public SelectorSpec To { get; init; } = Selector.EnemyMinions;

    protected override void Run(EffectContext ctx)
    {
        var amount = Amounts.Of(From, ctx) * ctx.Game.SpellMultiplier(ctx);

        foreach (var target in Selectors.Resolve(To, ctx).ToList())
            ctx.Game.DealDamage(ctx.Source, target, amount, ctx.DamageKeywords);
    }

    internal override IEnumerable<Selector> UsedSelectors =>
        From == AmountSource.TargetAttack ? new[] { To.From, Selector.Target } : new[] { To.From };
}

public enum AmountSource
{
    TargetAttack,
    SelfAttack,

    /// <summary>Your hero's attack (Savagery).</summary>
    HeroAttack,

    /// <summary>The attack of your opponent's weapon (Gluttonous Ooze).</summary>
    EnemyWeaponAttack,

    /// <summary>The cost of the card the event is about (Arcane Artificer).</summary>
    EventCost,

    /// <summary>Your hero's armor (Shield Slam).</summary>
    Armor,

    /// <summary>How much damage, healing or armor the triggering event was about (Eye for an Eye).</summary>
    EventAmount,

    /// <summary>The attack of the minion the event happened to.</summary>
    EventSubjectAttack,
}

/// <summary>Reads an <see cref="AmountSource"/> in an effect's context.</summary>
internal static class Amounts
{
    public static int Of(AmountSource source, EffectContext ctx) => source switch
    {
        AmountSource.TargetAttack => ctx.Target?.Attack ?? 0,
        AmountSource.SelfAttack => (ctx.Source as Character)?.Attack ?? 0,
        AmountSource.HeroAttack => ctx.Controller.Hero.Attack,
        AmountSource.EnemyWeaponAttack => ctx.Controller.Opponent.Weapon?.Attack ?? 0,
        AmountSource.EventCost => (ctx.EventSubject as Card)?.Definition.Cost ?? 0,
        AmountSource.Armor => ctx.Controller.Hero.Armor,
        AmountSource.EventAmount => ctx.EventAmount ?? 0,
        AmountSource.EventSubjectAttack => (ctx.EventSubject as Character)?.Attack ?? 0,
        _ => 0,
    };
}

/// <summary>
/// {"do": "summonFromHand", "where": { "race": "demon" }} — Skull of the Man'ari;
/// "player": "enemy" makes the opponent summon from their hand (Dirty Rat).
/// </summary>
public sealed class SummonFromHandEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
                ctx.Game.SummonFromHand(player, Where);
        }
    }
}

/// <summary>
/// {"do": "resurrect", "from": "died", "where": { "race": "demon" }} summons every matching friendly
/// minion that died this game; with "random": 1 only that many, picked at random.
/// "from": "discarded" uses the minions you discarded instead (Cruel Dinomancer).
/// </summary>
public sealed class ResurrectEffect : EffectSpec
{
    public ResurrectSource From { get; init; } = ResurrectSource.Died;

    public Filter? Where { get; init; }

    public int? Random { get; init; }

    /// <summary>Different minions only (Diamond Spellstone).</summary>
    public bool Distinct { get; init; }

    /// <summary>Summoned as this size (Twilight's Call: 1/1 copies).</summary>
    public int? Attack { get; init; }

    public int? Health { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var player = ctx.Controller;
        var pool = From == ResurrectSource.Died ? player.Graveyard : player.Discarded;
        var summoned = ctx.Game.Resurrect(player, pool.ToList(), Where, Random, Distinct);
        if (Attack is not null || Health is not null)
        {
            foreach (var minion in summoned)
                ctx.Game.SetStats(minion, Attack, Health);
        }
    }
}

public enum ResurrectSource
{
    Died,
    Discarded,
}

/// <summary>
/// {"do": "changeControl", "to": "target"} takes the minions (Mind Control);
/// with "player": "enemy" gives them to the opponent instead (Treachery).
/// </summary>
public sealed class ChangeControlEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    /// <summary>Only until the end of the turn (Shadow Madness, Potion of Madness).</summary>
    public bool UntilEndOfTurn { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var newController = Player == PlayerSelector.Enemy ? ctx.Controller.Opponent : ctx.Controller;
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
            ctx.Game.ChangeControl(minion, newController, UntilEndOfTurn);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "destroyAtTurnStart", "to": "target"} — destroyed at the start of your next turn (Corruption).</summary>
public sealed class DestroyAtTurnStartEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            minion.DestroyAtTurnStartOf = ctx.Controller;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "destroyManaCrystals", "amount": 1, "player": "friendly"} — Felguard.</summary>
public sealed class DestroyManaCrystalsEffect : EffectSpec
{
    public int Amount { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.DestroyManaCrystals(player, Amount);
    }
}

/// <summary>{"do": "mill", "count": 1, "player": "enemy"} — destroys the top cards of a deck (Gnomeferatu).</summary>
public sealed class MillEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Enemy;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.Mill(player, Count);
    }
}

/// <summary>
/// {"do": "replaceHero", "card": "id"} — the hero becomes this hero card, with its health and hero power
/// (Lord Jaraxxus). If the effect comes from a minion, that minion leaves the board.
/// </summary>
public sealed class ReplaceHeroEffect : CardReferenceEffect
{
    protected override CardType? ExpectedType => CardType.Hero;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Minion minion)
            ctx.Game.RemoveFromBoard(minion);
        ctx.Game.ReplaceHero(ctx.Controller, Card(ctx), setHealth: true);
    }
}

/// <summary>{"do": "summonThis"} — summons the card the effect is on (Silverware Golem, when discarded).</summary>
public sealed class SummonThisEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is not Card { Definition.Type: CardType.Minion } card)
            return;

        // From the deck the card itself goes to the board (Patches); otherwise a new one (Silverware Golem).
        if (card.Owner.Deck.Contains(card))
            ctx.Game.SummonFromDeck(card);
        else
            ctx.Game.Summon(ctx.Controller, card.Definition);
    }
}

/// <summary>{"do": "becomeCopy", "of": "target"} — the source minion becomes a copy (Faceless Manipulator).</summary>
public sealed class BecomeCopyEffect : EffectSpec
{
    public SelectorSpec Of { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || !self.Controller.Board.Contains(self))
            return;
        if (Selectors.Resolve(Of, ctx).OfType<Minion>().FirstOrDefault() is { } original && original != self)
            ctx.Game.BecomeCopy(self, original);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { Of.From };
}

/// <summary>{"do": "triggerDeathrattle", "to": "eventSubject"} — runs deathrattles without killing (Spiritsinger Umbra).</summary>
public sealed class TriggerDeathrattleEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.TriggerDeathrattle(minion);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "transformInHand", "card": "id"} — the card this is on turns into another card while
/// in hand (a Spellstone upgrading). Used from "handTriggers".
/// </summary>
public sealed class TransformInHandEffect : CardReferenceEffect
{
    /// <summary>Only after this many triggers (Diamond Spellstone: "after": 4 spells).</summary>
    public int After { get; init; } = 1;

    /// <summary>Count the Overload of the played card instead of 1 (Sapphire Spellstone).</summary>
    public bool ByOverload { get; init; }

    /// <summary>Count the event's amount: armor gained, health restored (Jasper and Pearl Spellstones).</summary>
    public bool ByAmount { get; init; }

    protected override void Run(EffectContext ctx)
    {
        // The card may have upgraded already while this was queued (two armor gains in one action):
        // then the progress counts for the stage it is now.
        if (ctx.Source is not Card source || ctx.Game.CurrentInHand(source) is not { } card)
            return;

        var stage = card == source ? this : NextStage(card.Definition);
        if (stage is null)
            return;

        card.Progress += ByOverload ? (ctx.EventSubject as Card)?.Definition.Overload ?? 0
            : ByAmount ? ctx.EventAmount ?? 0
            : 1;

        // Lesser Jasper Spellstone gaining 6 Armor at once goes straight to the Greater one.
        while (stage is not null && card.Progress >= stage.After)
        {
            var leftover = card.Progress - stage.After;
            if (ctx.Game.TransformInHand(card, stage.Card(ctx)) is not { } upgraded)
                return;

            upgraded.Progress = leftover;
            card = upgraded;
            stage = NextStage(card.Definition);
        }
    }

    /// <summary>The same kind of upgrade on the card it turned into (Jasper → Greater Jasper).</summary>
    private TransformInHandEffect? NextStage(CardDefinition definition) =>
        definition.HandTriggers.SelectMany(t => t.Effects).OfType<TransformInHandEffect>()
            .FirstOrDefault(e => e.ByAmount == ByAmount && e.ByOverload == ByOverload);
}

// ---- Choices and K&C-era mechanics ----

/// <summary>Where Discover options come from.</summary>
public enum DiscoverSource
{
    /// <summary>Random collectible cards of your class and neutral.</summary>
    Pool,

    /// <summary>Cards in your deck; the chosen one is drawn.</summary>
    Deck,

    /// <summary>Copies of cards in your deck (Shadow Visions).</summary>
    DeckCopy,

    /// <summary>Copies of cards in your opponent's deck (Drakonid Operative).</summary>
    EnemyDeckCopy,

    /// <summary>Your minions that died this game (Eternal Servitude).</summary>
    Graveyard,
}

/// <summary>
/// {"do": "discover", "where": { "type": "spell" }} — pick one of three random cards and add it to
/// your hand. By default the cards are from your class or neutral; "classes" sets other classes
/// (Kabal Courier). With "from": "deck" the options come from your deck and the chosen card is drawn.
/// </summary>
public sealed class DiscoverEffect : EffectSpec
{
    public Filter? Where { get; init; }

    /// <summary>Change to the discovered card's cost (Primordial Glyph: -2).</summary>
    public int CostChange { get; init; }

    /// <summary>Bonus stats for the discovered card (A Light in the Darkness: +1/+1).</summary>
    public int BuffAttack { get; init; }

    public int BuffHealth { get; init; }

    public IReadOnlyList<CardClass> Classes { get; init; } = Array.Empty<CardClass>();

    /// <summary>Cards from the opponent's class (Hallucination).</summary>
    public bool OpponentClass { get; init; }

    public DiscoverSource From { get; init; } = DiscoverSource.Pool;

    /// <summary>Summon the discovered minion instead of adding it to your hand (Free From Amber).</summary>
    public bool Summon { get; init; }

    /// <summary>Cast the discovered spell with random targets (Tortollan Primalist, The Runespear).</summary>
    public bool Cast { get; init; }

    public const int OptionCount = 3;

    protected override void Run(EffectContext ctx)
    {
        var game = ctx.Game;
        var player = ctx.Controller;

        if (From is DiscoverSource.DeckCopy or DiscoverSource.EnemyDeckCopy or DiscoverSource.Graveyard)
        {
            var source = From switch
            {
                DiscoverSource.DeckCopy => player.Deck.Select(c => c.Definition),
                DiscoverSource.EnemyDeckCopy => player.Opponent.Deck.Select(c => c.Definition),
                _ => player.Graveyard,
            };
            var choices = PickDistinct(game, source.Where(c => Where is null || Where.Matches(c)).Distinct().ToList());
            if (choices.Count == 0)
                return;

            Deliver(ctx, game.Choose(player, new ChoiceRequest(ChoiceKind.Discover, choices, ctx.Source)));
            return;
        }

        if (From == DiscoverSource.Deck)
        {
            var inDeck = player.Deck.Where(c => Where is null || Where.Matches(c.Definition)).ToList();
            var distinct = inDeck.Select(c => c.Definition).Distinct().ToList();
            var options = PickDistinct(game, distinct);
            if (options.Count == 0)
                return;

            var chosen = game.Choose(player, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
            var card = inDeck.First(c => c.Definition == chosen);
            game.DrawSpecific(player, card);
            return;
        }

        var all = game.RandomCardPool(Where).Where(c => c.Type != CardType.Hero || c.Cost > 0).ToList();
        List<CardDefinition> offered;
        if (Classes.Count > 1 && !OpponentClass)
        {
            // Kabal Courier and friends: one card of each of the classes.
            offered = Classes
                .Select(cls => all.Where(c => c.Class == cls).ToList())
                .Where(cards => cards.Count > 0)
                .Select(cards => game.Rng.Pick(cards))
                .ToList();
        }
        else
        {
            var classes = OpponentClass ? new[] { player.Opponent.Hero.Definition.Class }
                : Classes.Count > 0 ? Classes
                : new[] { CardClass.Neutral, player.Hero.Definition.Class };
            var pool = InClasses(all, classes);
            // Nothing for this class (Hydrologist for a class without Secrets): the card's own class.
            if (pool.Count == 0 && Classes.Count == 0 && !OpponentClass && SourceClass(ctx) is { } own and not CardClass.Neutral)
                pool = InClasses(all, new[] { own });
            offered = game.DiscoverOptions(pool, OptionCount, player.Hero.Definition.Class);
        }

        if (offered.Count == 0)
            return;

        Deliver(ctx, game.Choose(player, new ChoiceRequest(ChoiceKind.Discover, offered, ctx.Source)));
    }

    private void Deliver(EffectContext ctx, CardDefinition pick)
    {
        if (Cast && pick.Type == CardType.Spell)
        {
            ctx.Game.CastSpellRandomly(ctx.Controller, pick);
            return;
        }

        if (Summon && pick.Type == CardType.Minion)
        {
            ctx.Game.Summon(ctx.Controller, pick);
            return;
        }

        if (ctx.Game.AddToHand(ctx.Controller, pick) is not { } added)
            return;
        if (BuffAttack != 0 || BuffHealth != 0)
            ctx.Game.BuffInHand(added, BuffAttack, BuffHealth);
        if (CostChange != 0)
            ctx.Game.ChangeCost(added, CostChange);
    }

    private static List<CardDefinition> InClasses(IEnumerable<CardDefinition> cards, IReadOnlyList<CardClass> classes) =>
        cards.Where(c => classes.Contains(c.Class) || c.Classes.Any(classes.Contains)).ToList();

    private static CardClass? SourceClass(EffectContext ctx) => ctx.Source switch
    {
        Card card => card.Definition.Class,
        Minion minion => minion.Definition.Class,
        Weapon weapon => weapon.Definition.Class,
        _ => null,
    };

    private static List<CardDefinition> PickDistinct(Game game, IReadOnlyList<CardDefinition> pool)
    {
        var left = pool.ToList();
        var picked = new List<CardDefinition>();
        while (picked.Count < OptionCount && left.Count > 0)
        {
            var card = game.Rng.Pick(left);
            left.Remove(card);
            picked.Add(card);
        }

        return picked;
    }
}

/// <summary>
/// {"do": "adapt", "to": "self"} — each minion picks one of three random adaptations. Adaptations
/// are option cards whose effects use "target" for the adapting minion.
/// </summary>
public sealed class AdaptEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Self;

    /// <summary>How many times each minion adapts (Volcanosaur: 2).</summary>
    public int Times { get; init; } = 1;

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!database.HasGroup(CardGroups.Adaptations))
            yield return $"needs the card group '{CardGroups.Adaptations}'";
    }

    protected override void Run(EffectContext ctx)
    {
        var game = ctx.Game;
        // The options are the "adaptations" card group; ones missing from the game's cards are skipped.
        var available = game.Cards.GroupCards(CardGroups.Adaptations)
            .Where(c => c.IsImplemented)
            .ToList();
        if (available.Count == 0)
            return;

        // "Adapt your minions" is one choice applied to all of them.
        var minions = Selectors.Resolve(To, ctx).OfType<Minion>().ToList();
        if (minions.Count == 0)
            return;

        for (var i = 0; i < Times; i++)
        {
            var left = available.ToList();
            var options = new List<CardDefinition>();
            while (options.Count < 3 && left.Count > 0)
            {
                var option = game.Rng.Pick(left);
                left.Remove(option);
                options.Add(option);
            }

            var chosen = game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Adapt, options, minions[0]));
            foreach (var minion in minions)
            {
                var adaptContext = ctx with { Target = minion, EnchantmentCardId = chosen.Id };
                foreach (var effect in chosen.OnPlay)
                    effect.Execute(adaptContext);
            }
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "giveDeathrattle", "to": "target", "effects": [ ... ]} — Living Spores, Ancestral Spirit.</summary>
public sealed class GiveDeathrattleEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public required IReadOnlyList<EffectSpec> Effects { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            ctx.Game.GiveDeathrattle(minion, Effects);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards) =>
        Effects.SelectMany(e => e.Link(database, allowMissingCards));
}

/// <summary>{"do": "counter"} — inside a Secret listening to "spellCast": the spell does nothing (Counterspell).</summary>
public sealed class CounterEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        if (ctx.EventSubject is Card { Definition.Type: CardType.Spell } spell)
            ctx.Game.Counter(spell);
    }
}

/// <summary>{"do": "giveImmune", "to": "friendlyHero"} — immune until the end of the turn (Ice Block).</summary>
public sealed class GiveImmuneEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Self;

    protected override void Run(EffectContext ctx)
    {
        foreach (var character in Selectors.Resolve(To, ctx))
            ctx.Game.GiveImmune(character);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "redirectAttack", "to": "lastSummoned"} — the attack goes to another character (Noble Sacrifice).</summary>
public sealed class RedirectAttackEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.LastSummoned;

    /// <summary>Another random character instead of "to" (Misdirection).</summary>
    public bool Random { get; init; }

    protected override void Run(EffectContext ctx)
    {
        if (Random)
        {
            if (ctx.Game.CurrentAttack is not { } attack)
                return;
            var others = ctx.Game.AllCharacters
                .Where(c => c != attack.Attacker && c != attack.Defender && !c.IsMortallyWounded)
                .ToList();
            if (others.Count > 0)
                ctx.Game.RedirectAttack(ctx.Game.Rng.Pick(others));
            return;
        }

        if (Selectors.Resolve(To, ctx).FirstOrDefault() is { } character)
            ctx.Game.RedirectAttack(character);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "summonJade", "count": 1} — summons your next Jade Golem.</summary>
public sealed class SummonJadeEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!database.HasGroup(CardGroups.JadeGolems))
            yield return $"needs the card group '{CardGroups.JadeGolems}'";
    }

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count; i++)
            {
                int? position = null;
                if (player == ctx.Controller && ctx.Source is Minion source && player.Board.IndexOf(source) is var index and >= 0)
                    position = index + 1;
                else if (player == ctx.Controller && ctx.Position is { } deathPosition)
                    position = deathPosition;
                ctx.Game.SummonJadeGolem(player, position);
            }
        }
    }
}

/// <summary>{"do": "refreshMana"} — refills your mana crystals (Kun the Forgotten King).</summary>
public sealed class RefreshManaEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Controller.Mana = Math.Max(ctx.Controller.Mana, ctx.Controller.MaxMana);
}

/// <summary>
/// {"do": "forcedDeathPhase"} — an exception to the rules (E7): the dead are removed and their
/// deaths resolve now, in the middle of the effect, once (Ravenous Pterrordax between the destroy
/// and the Adapt; Advanced rulebook, "Forced Death Phase").
/// </summary>
public sealed class ForcedDeathPhaseEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Game.ForcedDeathPhase();
}

/// <summary>{"do": "unlockOverload"} — unlocks your Overloaded mana crystals (Lava Shock).</summary>
public sealed class UnlockOverloadEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Game.UnlockOverload(ctx.Controller);
}

/// <summary>{"do": "setStats", "attack": 1, "to": "target"} — Humility; with "health" too (Dinosize).</summary>
public sealed class SetStatsEffect : EffectSpec
{
    public int? Attack { get; init; }

    public int? Health { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).ToList())
            ctx.Game.SetStats(target, Attack, Health);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "doubleAttack", "to": "target"} — Blessed Champion.</summary>
public sealed class DoubleAttackEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Buff(target, target.Attack, 0);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "buffHand", "attack": 1, "health": 1, "where": { "race": "murloc" }, "random": 1} — buffs minion
/// cards in your hand (all of them, or "random" of them). The minions keep the bonus when played.
/// </summary>
public sealed class BuffHandEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    public Filter? Where { get; init; }

    public int? Random { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var cards = ctx.Controller.Hand
            .Where(c => (Where?.Type is not null || c.Definition.Type == CardType.Minion)
                        && (Where is null || Where.Matches(c.Definition)))
            .ToList();

        if (Random is { } count)
        {
            var picked = new List<Card>();
            for (var i = 0; i < count && cards.Count > 0; i++)
            {
                var card = ctx.Game.Rng.Pick(cards);
                cards.Remove(card);
                picked.Add(card);
            }

            cards = picked;
        }

        foreach (var card in cards)
            ctx.Game.BuffInHand(card, Attack, Health);
    }
}

/// <summary>{"do": "replaceHeroPower", "card": "OG_006b"} — Vilefin Inquisitor.</summary>
public sealed class ReplaceHeroPowerEffect : CardReferenceEffect
{
    protected override CardType? ExpectedType => CardType.HeroPower;

    protected override void Run(EffectContext ctx) => ctx.Game.ReplaceHeroPower(ctx.Controller, Card(ctx));
}

/// <summary>
/// {"do": "resummon", "to": "eventSubject", "health": 1} — summons a fresh copy of each selected minion's
/// card for you (Redemption; Desperate Stand with "to": "self" in a deathrattle). With "health" it has that much.
/// </summary>
public sealed class ResummonEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.EventSubject;

    public int? Health { get; init; }

    /// <summary>Summoned as this size (Mirage Caller: 1/1).</summary>
    public int? Attack { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
        {
            var position = ctx.Position;
            if (position is null && ctx.Source is Minion source && source.Controller.Board.IndexOf(source) is var index and >= 0)
                position = index + 1;
            var copy = ctx.Game.Summon(ctx.Controller, minion.Definition, position);
            if (copy is not null && (Attack is not null || Health is not null))
                ctx.Game.SetStats(copy, Attack, Health);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "swapStats", "to": "target"} — swaps Attack and Health (Crazed Alchemist).</summary>
public sealed class SwapStatsEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx).ToList())
            ctx.Game.SetStats(target, target.Health, target.Attack);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "loseKeywords", "keywords": ["stealth"], "to": "enemyMinions"} — Streetwise Investigator.</summary>
public sealed class LoseKeywordsEffect : EffectSpec
{
    public required Keyword Keywords { get; init; }

    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
            ctx.Game.RemoveKeywords(minion, Keywords);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "buffDeck", "attack": 1, "health": 1, "where": { "type": "minion" }} — Prince Keleseth.</summary>
public sealed class BuffDeckEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    public Filter? Where { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion
                                                            && (Where is null || Where.Matches(c.Definition))))
            ctx.Game.BuffInHand(card, Attack, Health);
    }
}

/// <summary>{"do": "changeCost", "amount": -1} — changes the cost of the card the effect is on (in hand triggers).</summary>
public sealed class ChangeCostEffect : EffectSpec
{
    public required int Amount { get; init; }

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Card card)
            ctx.Game.ChangeCost(card, Amount);
    }
}

/// <summary>{"do": "refreshHeroPower"} — you can use your Hero Power again (Auctionmaster Beardo).</summary>
public sealed class RefreshHeroPowerEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Controller.HeroPowerUsedThisTurn = false;
}

/// <summary>
/// {"do": "copyFromDeck", "count": 2, "player": "enemy", "where": { "type": "spell" }} — copies of random cards
/// from a deck go into your hand (Thoughtsteal, Psionic Probe). "from": "hand" copies from the hand (Mind Vision).
/// </summary>
public sealed class CopyCardsEffect : EffectSpec
{
    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Enemy;

    public bool FromHand { get; init; }

    public Filter? Where { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var owner in ctx.Players(Player))
        {
            var cards = (FromHand ? owner.Hand : owner.Deck)
                .Where(c => Where is null || Where.Matches(c.Definition))
                .ToList();
            for (var i = 0; i < Count && cards.Count > 0; i++)
            {
                var card = ctx.Game.Rng.Pick(cards);
                cards.Remove(card);
                if (ctx.Game.Rules.CopiesRetainEnchantmentsByZone)
                    ctx.Game.CopyCardToHand(ctx.Controller, card);
                else
                    ctx.Game.AddToHand(ctx.Controller, card.Definition);
            }
        }
    }
}

/// <summary>
/// {"do": "summonFromDeckCopy", "player": "enemy"} — summons a copy of a random minion in a deck (Mindgames);
/// with "attack"/"health" it has that size (Shadow Essence: 5/5).
/// </summary>
public sealed class SummonFromDeckCopyEffect : EffectSpec
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public int? Attack { get; init; }

    public int? Health { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var owner in ctx.Players(Player))
        {
            var minions = owner.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
            if (minions.Count == 0)
                continue;

            var original = ctx.Game.Rng.Pick(minions);
            var copy = ctx.Game.Rules.CopiesRetainEnchantmentsByZone
                ? ctx.Game.SummonCardCopy(ctx.Controller, original, Attack, Health)
                : ctx.Game.Summon(ctx.Controller, original.Definition);
            if (!ctx.Game.Rules.CopiesRetainEnchantmentsByZone && copy is not null && (Attack is not null || Health is not null))
                ctx.Game.SetStats(copy, Attack, Health);
        }
    }
}

/// <summary>{"do": "doubleHealth", "to": "target"} — Divine Spirit.</summary>
public sealed class DoubleHealthEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var target in Selectors.Resolve(To, ctx))
            ctx.Game.Buff(target, 0, target.Health);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "nextCost", "where": { "keywords": ["secret"] }, "setTo": 0} — your next matching card this turn costs
/// that much (Kirin Tor Mage); "amount" changes it instead (Preparation: -3). "player": "enemy" and
/// "nextTurn": true with "uses": null — Millhouse Manastorm.
/// </summary>
public sealed class NextCostEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Amount { get; init; }

    public int? SetTo { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    /// <summary>For the player's next turn instead of this one.</summary>
    public bool NextTurn { get; init; }

    /// <summary>How many cards; null for all matching cards that turn.</summary>
    public int? Uses { get; init; } = 1;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            // Turns alternate, so a player's next turn is two turns from their own, one from the opponent's.
            var turn = ctx.Game.Turn + (NextTurn ? (player == ctx.Game.CurrentPlayer ? 2 : 1) : 0);
            player.CostEffects.Add(new CostEffect
            {
                Where = Where, Amount = Amount, SetTo = SetTo, Uses = Uses, Turn = turn, FromTurn = turn,
            });
        }
    }
}

/// <summary>
/// {"do": "grantKeywords", "keywords": ["lifesteal"], "where": { "race": "elemental" }} — your matching minions
/// have the keywords for the rest of the game (Frost Lich Jaina).
/// </summary>
public sealed class GrantKeywordsEffect : EffectSpec
{
    public required Keyword Keywords { get; init; }

    public Filter Where { get; init; } = new();

    protected override void Run(EffectContext ctx) => ctx.Controller.GrantedKeywords.Add((Where, Keywords));
}

/// <summary>{"do": "loseImmune", "to": "friendlyHero"} — ends Immune (Candleshot: only while attacking).</summary>
public sealed class LoseImmuneEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.FriendlyHero;

    protected override void Run(EffectContext ctx)
    {
        foreach (var character in Selectors.Resolve(To, ctx))
            character.IsImmune = false;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "destroySecrets", "player": "enemy"} — Flare, Eater of Secrets.</summary>
public sealed class DestroySecretsEffect : EffectSpec
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Enemy;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.DestroySecrets(player);
    }
}

/// <summary>{"do": "summonOneOf", "cards": ["a", "b", "c"]} — a random one of these (Animal Companion).</summary>
public sealed class SummonOneOfEffect : EffectSpec
{
    public required IReadOnlyList<string> Cards { get; init; }

    public int Count { get; init; } = 1;

    /// <summary>All of them instead of a random one (Call of the Wild).</summary>
    public bool All { get; init; }

    protected override void Run(EffectContext ctx)
    {
        var options = Cards.Select(id => ctx.Game.Cards.TryGet(id, out var card) ? card : null)
            .OfType<CardDefinition>().ToList();
        if (options.Count == 0)
            return;

        if (All)
        {
            foreach (var card in options)
                ctx.Game.Summon(ctx.Controller, card);
            return;
        }

        for (var i = 0; i < Count; i++)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(options));
    }

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        foreach (var id in Cards)
        {
            if (!database.TryGet(id, out _) && !allowMissingCards)
                yield return $"unknown card '{id}'";
        }
    }
}

/// <summary>
/// {"do": "attack", "to": "eventSubject"} — the source minion attacks right away, outside the
/// normal rules (Swamp King Dred, Kobold Barbarian). Nothing happens if either is gone.
/// </summary>
public sealed class ForceAttackEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.EventSubject;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is not Minion attacker)
            return;
        if (Selectors.Resolve(To, ctx).Where(c => !c.IsMortallyWounded).FirstOrDefault() is { } defender)
            ctx.Game.ForceAttack(attacker, defender);
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "giveWeaponKeywords", "keywords": ["poisonous"]} — Envenom Weapon, Leeching Poison.</summary>
public sealed class GiveWeaponKeywordsEffect : EffectSpec
{
    public bool ThisTurn { get; init; }
    public required Keyword Keywords { get; init; }

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Controller.Weapon is { } weapon)
            ctx.Game.GiveWeaponKeywords(weapon, Keywords, ThisTurn);
    }
}

/// <summary>{"do": "returnNextTurn"} — a copy of this card goes into your hand at the start of your next turn (Headcrack).</summary>
public sealed class ReturnNextTurnEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Card card)
            ctx.Controller.CardsForNextTurn.Add(card.Definition);
    }
}

/// <summary>{"do": "addOneOf", "cards": ["a", "b"], "count": 1} — random ones of these cards to your hand (Xaril's Toxins).</summary>
public sealed class AddOneOfEffect : EffectSpec
{
    public required IReadOnlyList<string> Cards { get; init; }

    public int Count { get; init; } = 1;

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        var options = Cards.Select(id => ctx.Game.Cards.TryGet(id, out var card) ? card : null)
            .OfType<CardDefinition>().ToList();
        foreach (var player in ctx.Players(Player))
        {
            for (var i = 0; i < Count && options.Count > 0; i++)
                ctx.Game.AddToHand(player, ctx.Game.Rng.Pick(options));
        }
    }

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        foreach (var id in Cards)
        {
            if (!database.TryGet(id, out _) && !allowMissingCards)
                yield return $"unknown card '{id}'";
        }
    }
}

/// <summary>
/// {"do": "transformRandom", "to": "friendlyMinions", "costChange": 1} — each minion becomes a random minion that
/// costs that much more (Evolve, Master of Evolution) or less (Devolve).
/// </summary>
public sealed class TransformRandomEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public int CostChange { get; init; }

    /// <summary>Into a minion of exactly this cost (Lotus Illusionist: 6).</summary>
    public int? Cost { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>().ToList())
        {
            var cost = Cost ?? Math.Max(0, minion.Definition.Cost + CostChange);
            var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = cost });
            if (pool.Count > 0)
                ctx.Game.Transform(minion, ctx.Game.Rng.Pick(pool));
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "changeCostInHand", "where": { "race": "elemental" }, "amount": -1} — Fire Plume Harbinger.</summary>
public sealed class ChangeCostInHandEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public required int Amount { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
        {
            foreach (var card in player.Hand.Where(c => Where is null || Where.Matches(c.Definition)).ToList())
                ctx.Game.ChangeCost(card, Amount);
        }
    }
}

/// <summary>{"do": "cantAttackHeroes", "to": "target"} — this turn the minion can only attack minions (Charge).</summary>
public sealed class CantAttackHeroesEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            minion.CantAttackHeroesThisTurn = true;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}
