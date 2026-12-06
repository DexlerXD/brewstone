using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Boomsday => new (string, Action<EffectContext>)[]
    {
        ("mechaThunWin", MechaThunWin), ("myrasUnstableElement", MyrasUnstableElement),
        ("pogoHopperBuff", PogoHopperBuff), ("brainstormer", Brainstormer),
        ("electrowright", Electrowright), ("juicyPsychmelon", JuicyPsychmelon),
        ("meteorologist", Meteorologist), ("astromancer", Astromancer),
        ("eureka", Eureka), ("stormBringer", StormBringer), ("soulInfusion", SoulInfusion),
        ("crystology", Crystology), ("pilotedReaper", PilotedReaper),
        ("kangorsEndlessArmy", KangorsEndlessArmy), ("lunasPocketGalaxy", LunasPocketGalaxy),
        ("zereksCloningGallery", ZereksCloningGallery), ("omegaAssembly", OmegaAssembly),
        ("augmentedElekk", AugmentedElekk), ("academicEspionage", AcademicEspionage),
        ("demonicProject", DemonicProject), ("subjectNine", SubjectNine), ("cloningDevice", CloningDevice),
    };

    private static void MechaThunWin(EffectContext ctx)
    {
        var player = ctx.Controller;
        if (player.Deck.Count == 0 && player.Hand.Count == 0 && player.Board.Count == 0)
            ctx.Game.Destroy(player.Opponent.Hero);
    }

    private static void MyrasUnstableElement(EffectContext ctx)
    {
        // A full hand burns the remaining cards; an already empty deck causes no draw/fatigue.
        while (ctx.Controller.Deck.Count > 0 && ctx.Game.Phase == GamePhase.Playing)
            ctx.Game.DrawCard(ctx.Controller);
    }

    private static void PogoHopperBuff(EffectContext ctx)
    {
        if (ctx.Source is not Minion minion) return;
        // The current play is recorded after its Battlecry; summoned copies do not count.
        var previous = ctx.Controller.CardsPlayedThisGame.Count(c => c.Id == minion.Definition.Id);
        ctx.Game.Buff(minion, previous * 2, previous * 2);
    }

    private static void Brainstormer(EffectContext ctx)
    {
        if (ctx.Source is Minion minion)
            ctx.Game.Buff(minion, 0, ctx.Controller.Hand.Count(c => c.Definition.Type == CardType.Spell));
    }

    private static void Electrowright(EffectContext ctx)
    {
        if (ctx.Source is Minion minion && ctx.Controller.Hand.Any(c =>
                c.Definition.Type == CardType.Spell && ctx.Game.GetCost(c) >= 5))
            ctx.Game.Buff(minion, 1, 1);
    }

    private static void JuicyPsychmelon(EffectContext ctx)
    {
        foreach (var cost in new[] { 7, 8, 9, 10 })
        {
            var pool = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion
                && Math.Max(0, c.Cost + c.CostChange) == cost).ToList();
            if (pool.Count > 0) ctx.Game.DrawSpecific(ctx.Controller, ctx.Game.Rng.Pick(pool));
        }
    }

    private static void Meteorologist(EffectContext ctx) =>
        new SplitDamageEffect { Amount = ctx.Controller.Hand.Count }.Execute(ctx);

    private static void Astromancer(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = ctx.Controller.Hand.Count });
        if (pool.Count > 0) ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    private static void Eureka(EffectContext ctx)
    {
        var pool = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (pool.Count > 0) ctx.Game.SummonCardCopy(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    private static void StormBringer(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Rarity = Rarity.Legendary });
        if (pool.Count == 0) return;
        foreach (var minion in ctx.Controller.Board.Where(m => !m.IsDormant).ToList())
            ctx.Game.Transform(minion, ctx.Game.Rng.Pick(pool));
    }

    private static void SoulInfusion(EffectContext ctx)
    {
        if (ctx.Controller.Hand.FirstOrDefault(c => c.Definition.Type == CardType.Minion) is { } minion)
            ctx.Game.BuffInHand(minion, 2, 2);
    }

    private static void Crystology(EffectContext ctx)
    {
        for (var i = 0; i < 2; i++)
        {
            var pool = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion
                && c.Definition.Attack + c.BuffAttack == 1).ToList();
            if (pool.Count > 0) ctx.Game.DrawSpecific(ctx.Controller, ctx.Game.Rng.Pick(pool));
        }
    }

    private static void PilotedReaper(EffectContext ctx)
    {
        if (ctx.Controller.IsBoardFull) return;
        var pool = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion && ctx.Game.GetCost(c) <= 2).ToList();
        if (pool.Count == 0) return;
        var card = ctx.Game.Rng.Pick(pool);
        ctx.Controller.Hand.Remove(card);
        ctx.Game.SummonCard(card, ctx.Position);
    }

    private static void KangorsEndlessArmy(EffectContext ctx)
    {
        var pool = ctx.Controller.MechDeaths.ToList();
        for (var i = 0; i < 3 && pool.Count > 0 && !ctx.Controller.IsBoardFull; i++)
        {
            var index = ctx.Game.Rng.Next(pool.Count);
            var death = pool[index];
            pool.RemoveAt(index);
            ctx.Game.ResurrectMech(ctx.Controller, death);
        }
    }

    private static void LunasPocketGalaxy(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion))
            ctx.Game.ChangeCost(card, 1 - card.Cost - card.CostChange);
    }

    private static void ZereksCloningGallery(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList())
        {
            if (ctx.Controller.IsBoardFull) break;
            ctx.Game.SummonCardCopy(ctx.Controller, card, 1, 1);
        }
    }

    private static void OmegaAssembly(EffectContext ctx)
    {
        var pool = ClassPool(ctx, new Filter { Type = CardType.Minion, Race = Race.Mechanical });
        var options = new List<CardDefinition>();
        while (options.Count < 3 && pool.Count > 0)
        {
            var weighted = pool.SelectMany(c => Enumerable.Repeat(c,
                c.Class == CardClass.Neutral ? 1 : ctx.Game.Rules.DiscoverClassCardWeight)).ToList();
            var pick = ctx.Game.Rng.Pick(weighted);
            options.Add(pick);
            pool.Remove(pick);
        }
        if (options.Count == 0) return;
        if (ctx.Controller.MaxMana == Player.MaxManaCrystals)
            foreach (var card in options) ctx.Game.AddToHand(ctx.Controller, card);
        else
            ctx.Game.AddToHand(ctx.Controller,
                ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source)));
    }

    private static void AugmentedElekk(EffectContext ctx)
    {
        if (ctx.EventSubject is Card card)
            ctx.Game.ShuffleCardCopyIntoDeck(card.Owner, card, triggerShuffle: false);
    }

    private static void AcademicEspionage(EffectContext ctx)
    {
        var heroClass = ctx.Controller.Opponent.Hero.Definition.Class;
        var pool = ctx.Game.RandomCardPool(null)
            .Where(c => c.Class == heroClass || c.Classes.Contains(heroClass)).ToList();
        if (pool.Count == 0) return;
        for (var i = 0; i < 10; i++)
        {
            var card = ctx.Game.ShuffleCardIntoDeck(ctx.Controller, ctx.Game.Rng.Pick(pool));
            ctx.Game.ChangeCost(card, 1 - card.Cost);
        }
    }

    private static void DemonicProject(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Race = Race.Demon });
        if (pool.Count == 0) return;
        foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent })
        {
            var minions = player.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
            if (minions.Count == 0) continue;
            var original = ctx.Game.Rng.Pick(minions);
            ctx.Game.RevealCard(original);
            if (ctx.Game.TransformInHand(original, ctx.Game.Rng.Pick(pool),
                    preserveProperties: !ctx.Game.Rules.TransformedCardsLoseEnchantments) is { } demon)
                ctx.Game.RevealCard(demon);
        }
    }

    private static void SubjectNine(EffectContext ctx)
    {
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 5; i++)
        {
            var pool = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Spell && c.Definition.HasKeyword(Keyword.Secret)
                && !drawn.Contains(c.Definition.Id)).ToList();
            if (pool.Count == 0) break;
            var card = ctx.Game.Rng.Pick(pool);
            drawn.Add(card.Definition.Id);
            ctx.Game.DrawSpecific(ctx.Controller, card);
        }
    }

    private static void CloningDevice(EffectContext ctx)
    {
        var pool = ctx.Controller.Opponent.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (Discover(ctx, pool.Select(c => c.Definition).Distinct().ToList()) is not { } chosen) return;
        ctx.Game.CopyCardToHand(ctx.Controller, ctx.Game.Rng.Pick(pool.Where(c => c.Definition == chosen).ToList()));
    }
}
