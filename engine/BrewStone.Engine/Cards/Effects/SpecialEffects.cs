using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

// Effects for the rarer mechanics: quests, C'Thun, dormant minions, extra turns,
// player-wide rules for a turn, spells cast by effects. JSON names are in CardLoader.

/// <summary>{"do": "extraAttack"} — the source may attack again this turn (Giant Sand Worm).</summary>
public sealed class ExtraAttackEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Self;

    protected override void Run(EffectContext ctx)
    {
        foreach (var character in Selectors.Resolve(To, ctx))
        {
            // An extra swing must not erase the fact that the hero attacked.
            if (character is Hero hero)
                hero.ExtraAttacksThisTurn++;
            else
                character.AttacksThisTurn = Math.Max(0, character.AttacksThisTurn - 1);
        }
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "buffCthun", "attack": 2, "health": 2} — your C'Thun, wherever it is (Beckoner of Evil).</summary>
public sealed class BuffCthunEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    public bool Taunt { get; init; }

    protected override void Run(EffectContext ctx) => ctx.Game.BuffCthun(ctx.Controller, Attack, Health, Taunt);

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!database.HasGroup(CardGroups.Cthun))
            yield return $"needs the card group '{CardGroups.Cthun}'";
    }
}

/// <summary>{"do": "questProgress"} — in a Quest's triggers: one step closer (or "amount" steps).</summary>
public sealed class QuestProgressEffect : EffectSpec
{
    public int Amount { get; init; } = 1;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Card quest)
            ctx.Game.AdvanceQuest(quest, Amount);
    }
}

/// <summary>{"do": "goDormant"} — the source minion goes dormant (The Darkness).</summary>
public sealed class GoDormantEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Minion minion)
            ctx.Game.SetDormant(minion, true);
    }
}

/// <summary>
/// {"do": "awaken", "card": "LOOT_526", "player": "enemy"} — dormant minions with this id wake up
/// (a Darkness Candle). Without "card": the source itself.
/// </summary>
public sealed class AwakenEffect : EffectSpec
{
    public string? CardId { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    protected override void Run(EffectContext ctx)
    {
        if (CardId is null)
        {
            if (ctx.Source is Minion self)
                ctx.Game.SetDormant(self, false);
            return;
        }

        foreach (var player in ctx.Players(Player))
        {
            foreach (var minion in player.Board.Where(m => m.IsDormant && m.Definition.Id == CardId).ToList())
                ctx.Game.SetDormant(minion, false);
        }
    }
}

/// <summary>
/// {"do": "thisTurn", "trigger": { "on": "minionPlayed", ... }} — a trigger for the rest of the turn,
/// owned by your hero (Stampede).
/// </summary>
public sealed class ThisTurnTriggerEffect : EffectSpec
{
    public required TriggerSpec Trigger { get; init; }

    protected override void Run(EffectContext ctx) => ctx.Controller.TurnTriggers.Add((Trigger, ctx.Game.NextOrder()));

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards) =>
        Trigger.Effects.SelectMany(e => e.Link(database, allowMissingCards));
}

/// <summary>
/// {"do": "giveTrigger", "to": "target", "trigger": { ... }} — the minion gets a trigger that works
/// for whoever cast this (Blessing of Wisdom: you draw, even from an enemy minion's attacks).
/// </summary>
public sealed class GiveTriggerEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    public required TriggerSpec Trigger { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            minion.ExtraTriggers.Add((Trigger, ctx.Controller, ctx.Game.NextOrder()));
    }

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards) =>
        Trigger.Effects.SelectMany(e => e.Link(database, allowMissingCards));

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "giveSpellDamage", "amount": 1, "to": "target"} — Tuskarr Fisherman, Ancient Mage.</summary>
public sealed class GiveSpellDamageEffect : EffectSpec
{
    public int Amount { get; init; } = 1;

    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            minion.BonusSpellDamage += Amount;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>
/// {"do": "castRandomSpell", "where": { "maxCost": 5 }, "count": 1} — casts random spells with random
/// targets (Servant of Yogg-Saron). "per" multiplies the count.
/// </summary>
public sealed class CastRandomSpellEffect : EffectSpec
{
    public Filter? Where { get; init; }

    public int Count { get; init; } = 1;

    public CostCounter Per { get; init; } = CostCounter.None;

    protected override void Run(EffectContext ctx)
    {
        var filter = new Filter
        {
            Type = CardType.Spell,
            Race = Where?.Race,
            Class = Where?.Class,
            Cost = Where?.Cost,
            MinCost = Where?.MinCost,
            MaxCost = Where?.MaxCost,
            Id = Where?.Id,
        };
        var pool = ctx.Game.RandomCardPool(filter);
        if (pool.Count == 0)
            return;

        var count = Count * ctx.Game.Count(Per, null, ctx.Controller, ctx.Source);
        for (var i = 0; i < count && ctx.Game.Phase == GamePhase.Playing; i++)
            ctx.Game.CastSpellRandomly(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }
}

/// <summary>{"do": "extraTurn"} — take another turn after this one (Time Warp).</summary>
public sealed class ExtraTurnEffect : EffectSpec
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    /// <summary>The extra turn comes after the player's next turn (Temporus: "then you take two turns").</summary>
    public bool AfterNextTurn { get; init; }

    protected override void Run(EffectContext ctx)
    {
        foreach (var player in ctx.Players(Player))
            ctx.Game.GiveExtraTurn(player, AfterNextTurn);
    }
}

/// <summary>{"do": "setHeroPowerCost", "cost": 0} — for the rest of the game (Raza the Chained).</summary>
public sealed class SetHeroPowerCostEffect : EffectSpec
{
    public int Cost { get; init; }

    public bool ThisPowerOnly { get; init; }

    protected override void Run(EffectContext ctx)
    {
        if (ThisPowerOnly) ctx.Controller.CurrentHeroPowerCost = Cost;
        else ctx.Controller.HeroPowerCost = Cost;
    }
}

public sealed record HeroPowerUpgrade(string From, string To);

/// <summary>Upgrade only a matching basic Hero Power. Ids and mappings belong in card data.</summary>
public sealed class UpgradeHeroPowerEffect : EffectSpec
{
    public IReadOnlyList<HeroPowerUpgrade> Upgrades { get; init; } = Array.Empty<HeroPowerUpgrade>();

    protected override void Run(EffectContext ctx)
    {
        var upgrade = Upgrades.FirstOrDefault(u => u.From == ctx.Controller.HeroPower.Id);
        if (upgrade is not null)
            ctx.Game.ReplaceHeroPower(ctx.Controller, ctx.Game.Cards.Get(upgrade.To));
    }

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (Upgrades.Count == 0) yield return "upgradeHeroPower needs at least one upgrade";
        if (Upgrades.Select(u => u.From).Distinct().Count() != Upgrades.Count)
            yield return "upgradeHeroPower has duplicate 'from' ids";
        foreach (var id in Upgrades.SelectMany(u => new[] { u.From, u.To }).Distinct())
        {
            if (!database.TryGet(id, out var card))
            {
                if (!allowMissingCards) yield return $"unknown card '{id}'";
            }
            else if (card.Type != CardType.HeroPower)
                yield return $"card '{id}' must be a HeroPower";
            else if (!allowMissingCards && card.IsAwaitingData)
                yield return $"Hero Power '{id}' has no card data";
            else if (!allowMissingCards && card.IsBehaviourOnly && !card.IsImplemented)
                yield return $"Hero Power '{id}' has incomplete behaviour";
        }
    }
}

/// <summary>
/// {"do": "nextCostsHealth", "where": { "type": "spell" }} — the next matching card this turn costs
/// Health instead of Mana (Cho'gall; Seadevil Stinger: a Murloc).
/// </summary>
public sealed class NextCostsHealthEffect : EffectSpec
{
    public Filter? Where { get; init; }

    protected override void Run(EffectContext ctx) => ctx.Controller.CostsHealth.Add((Where, ctx.Game.Turn));
}

/// <summary>{"do": "thisTurnRule", "rule": "healingDamages"} — a player rule until the end of the turn (Embrace the Shadow).</summary>
public sealed class ThisTurnRuleEffect : EffectSpec
{
    public required PlayerFlag Rule { get; init; }

    protected override void Run(EffectContext ctx) => ctx.Controller.TemporaryFlags.Add(Rule);
}

/// <summary>{"do": "buffThisCard", "attack": 1, "health": 1} — in hand triggers: the card itself grows (Blubber Baron).</summary>
public sealed class BuffThisCardEffect : EffectSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Source is Card card)
            ctx.Game.BuffInHand(card, Attack, Health);
    }
}

/// <summary>{"do": "doubleNextBattlecry"} — Murmuring Elemental.</summary>
public sealed class DoubleNextBattlecryEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Controller.DoubleBattlecryTurn = ctx.Game.Turn;
}

/// <summary>
/// {"do": "redirectSpell", "to": "lastSummoned"} — in a "spellCast" Secret: the spell being cast
/// targets this character instead (Spellbender).
/// </summary>
public sealed class RedirectSpellEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.LastSummoned;

    protected override void Run(EffectContext ctx)
    {
        if (ctx.Game.CurrentSpellTarget is null)
            return;
        if (Selectors.Resolve(To, ctx).FirstOrDefault() is { } newTarget)
            ctx.Game.CurrentSpellTarget = newTarget;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "heroStealth"} — your hero has Stealth until your next turn (Valeera the Hollow).</summary>
public sealed class HeroStealthEffect : EffectSpec
{
    protected override void Run(EffectContext ctx) => ctx.Controller.Hero.IsStealthed = true;
}

/// <summary>{"do": "stealAtTurnStart", "to": "target"} — you take control of it at the start of your next turn (Embrace Darkness).</summary>
public sealed class StealAtTurnStartEffect : EffectSpec
{
    public SelectorSpec To { get; init; } = Selector.Target;

    protected override void Run(EffectContext ctx)
    {
        foreach (var minion in Selectors.Resolve(To, ctx).OfType<Minion>())
            minion.StolenAtTurnStartBy = ctx.Controller;
    }

    internal override IEnumerable<Selector> UsedSelectors => new[] { To.From };
}

/// <summary>{"do": "minionsAreFiveFive"} — Crystal Core: your minions are 5/5 for the rest of the game.</summary>
public sealed class MinionsAreFiveFiveEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        ctx.Controller.MinionsAreFiveFive = true;
        foreach (var minion in ctx.Controller.Board.ToList())
            ctx.Game.SetStats(minion, 5, 5);
        foreach (var card in ctx.Controller.Hand.Concat(ctx.Controller.Deck).Where(c => c.Definition.Type == CardType.Minion))
        {
            card.BuffAttack = 5 - card.Definition.Attack;
            card.BuffHealth = 5 - card.Definition.Health;
        }
    }
}

/// <summary>{"do": "minionsAreFourFour"} — Crystal Core (nerfed): your minions are 4/4 for the rest of the game.</summary>
public sealed class MinionsAreFourFourEffect : EffectSpec
{
    protected override void Run(EffectContext ctx)
    {
        ctx.Controller.MinionsAreFourFour = true;
        foreach (var minion in ctx.Controller.Board.ToList())
            ctx.Game.SetStats(minion, 4, 4);
        foreach (var card in ctx.Controller.Hand.Concat(ctx.Controller.Deck).Where(c => c.Definition.Type == CardType.Minion))
        {
            card.BuffAttack = 4 - card.Definition.Attack;
            card.BuffHealth = 4 - card.Definition.Health;
        }
    }
}
