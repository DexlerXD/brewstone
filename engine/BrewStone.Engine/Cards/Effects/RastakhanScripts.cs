namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Rastakhan => new (string, Action<EffectContext>)[]
    {
        ("discardLowestCost", DiscardLowestCost),
        ("soulwarden", Soulwarden),
        ("predatoryInstincts", PredatoryInstincts),
        ("stampedingRoar", StampedingRoar),
        ("warMasterVoone", WarMasterVoone),
        ("kragwa", Kragwa),
        ("helplessHatchling", HelplessHatchling),
    };

    private static readonly Filter RastakhanBeast = new() { Type = CardType.Minion, Race = Race.Beast };

    private static void DiscardLowestCost(EffectContext ctx)
    {
        var hand = ctx.Controller.Hand;
        if (hand.Count == 0) return;
        var cheapest = hand.GroupBy(ctx.Game.GetCost).MinBy(group => group.Key)!;
        ctx.Game.DiscardCard(ctx.Game.Rng.Pick(cheapest.ToList()));
    }

    private static void Soulwarden(EffectContext ctx)
    {
        // Sample discard events without replacement. Two copies of one card are separate entries.
        var pool = ctx.Controller.Discarded.ToList();
        for (var i = 0; i < 3 && pool.Count > 0; i++)
        {
            var index = ctx.Game.Rng.Next(pool.Count);
            ctx.Game.AddToHand(ctx.Controller, pool[index]);
            pool.RemoveAt(index);
        }
    }

    private static void PredatoryInstincts(EffectContext ctx)
    {
        var card = ctx.Game.DrawMatching(ctx.Controller, RastakhanBeast);
        if (card is not null && ctx.Controller.Hand.Contains(card))
            ctx.Game.BuffInHand(card, 0, card.Definition.Health + card.BuffHealth);
    }

    private static void StampedingRoar(EffectContext ctx)
    {
        if (ctx.Game.SummonFromHand(ctx.Controller, RastakhanBeast) is { } beast)
            ctx.Game.GiveKeywords(beast, Keyword.Rush);
    }

    private static void WarMasterVoone(EffectContext ctx)
    {
        var dragons = new Filter { Type = CardType.Minion, Race = Race.Dragon };
        foreach (var card in ctx.Controller.Hand.Where(c => dragons.Matches(c.Definition)).ToList())
            ctx.Game.CopyCardToHand(ctx.Controller, card);
    }

    private static void Kragwa(EffectContext ctx)
    {
        foreach (var spell in ctx.Controller.CardsPlayedLastTurn.Where(c => c.Type == CardType.Spell))
            ctx.Game.AddToHand(ctx.Controller, spell);
    }

    private static void HelplessHatchling(EffectContext ctx)
    {
        var beasts = ctx.Controller.Hand.Where(c => RastakhanBeast.Matches(c.Definition)).ToList();
        if (beasts.Count > 0)
            ctx.Game.ChangeCost(ctx.Game.Rng.Pick(beasts), -1);
    }
}
