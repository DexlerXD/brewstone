using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Witchwood => new (string, Action<EffectContext>)[]
    {
        ("emeriss", Emeriss), ("azalina", Azalina), ("ladyInWhite", LadyInWhite),
        ("madHatter", MadHatter), ("totemCruncher", TotemCruncher), ("ratcatcher", Ratcatcher),
        ("bookOfSpecters", BookOfSpecters), ("deadlyArsenal", DeadlyArsenal),
        ("toxmonger", Toxmonger), ("archmageArugal", ArchmageArugal), ("dollmasterDorian", DollmasterDorian),
    };

    private static void Emeriss(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList())
            ctx.Game.BuffInHand(card, card.Definition.Attack + card.BuffAttack, card.Definition.Health + card.BuffHealth);
    }

    private static void Azalina(EffectContext ctx)
    {
        var originals = ctx.Controller.Opponent.Hand.ToList();
        foreach (var card in ctx.Controller.Hand.ToList())
            ctx.Game.DestroyCardInHandOrDeck(card, reveal: false);
        foreach (var original in originals)
            ctx.Game.CopyCardToHand(ctx.Controller, original);
    }

    private static void LadyInWhite(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList())
            ctx.Game.BuffInHand(card, card.Definition.Health + card.BuffHealth - card.Definition.Attack - card.BuffAttack, 0);
    }

    private static void MadHatter(EffectContext ctx)
    {
        for (var i = 0; i < 3; i++)
        {
            var pool = ctx.Game.AllMinions.Where(m => m != ctx.Source && !m.IsDormant && !m.IsMortallyWounded).ToList();
            if (pool.Count == 0) break;
            ctx.Game.Buff(ctx.Game.Rng.Pick(pool), 1, 1);
        }
    }

    private static void TotemCruncher(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var totems = ctx.Controller.Board.Where(m => m != self && !m.IsDormant && !m.IsMortallyWounded
            && m.Definition.Race is Race.Totem or Race.All).ToList();
        foreach (var totem in totems) ctx.Game.Destroy(totem);
        ctx.Game.Buff(self, 2 * totems.Count, 2 * totems.Count);
    }

    private static void Ratcatcher(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || ctx.Target is not Minion target) return;
        var attack = target.Attack;
        var health = target.Health;
        ctx.Game.Destroy(target);
        ctx.Game.Buff(self, attack, health);
    }

    private static void BookOfSpecters(EffectContext ctx)
    {
        for (var i = 0; i < 3 && ctx.Game.Phase == GamePhase.Playing; i++)
        {
            if (ctx.Game.DrawCard(ctx.Controller) is { Definition.Type: CardType.Spell } spell)
                ctx.Game.Step(() => ctx.Game.DiscardCard(spell));
        }
    }

    private static void DeadlyArsenal(EffectContext ctx)
    {
        var weapons = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Weapon).ToList();
        if (weapons.Count == 0) return;
        var revealed = ctx.Game.Rng.Pick(weapons);
        ctx.Game.RevealCard(revealed);
        var damage = revealed.Definition.Attack + revealed.BuffAttack + (ctx.IsSpell ? ctx.Controller.SpellDamage : 0);
        foreach (var minion in ctx.Game.AllMinions.ToList()) ctx.Game.DealDamage(ctx.Source, minion, damage);
    }

    private static void ArchmageArugal(EffectContext ctx)
    {
        if (ctx.EventSubject is Card card) ctx.Game.CopyCardToHand(ctx.Controller, card);
    }

    private static void DollmasterDorian(EffectContext ctx)
    {
        if (ctx.EventSubject is Card card) ctx.Game.SummonCardCopy(ctx.Controller, card, 1, 1);
    }
    private static void Toxmonger(EffectContext ctx)
    {
        if (ctx.EventSubject is Card card && ctx.Game.GetEntity<Minion>(card.Id) is { } minion)
            ctx.Game.GiveKeywords(minion, Keyword.Poisonous);
    }
}
