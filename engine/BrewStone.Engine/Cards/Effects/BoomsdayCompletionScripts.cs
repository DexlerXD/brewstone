using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> BoomsdayCompletion => new (string, Action<EffectContext>)[]
    {
        ("coppertailImposter", CoppertailImposter), ("holomancer", Holomancer),
        ("gloriousGloop", GloriousGloop), ("temporaryManaCrystal", TemporaryManaCrystal),
        ("dendrologist", Dendrologist), ("copyLastMinionPlayed", CopyLastMinionPlayed),
        ("dreampetalFlorist", DreampetalFlorist), ("gloopSprayer", GloopSprayer),
        ("goblinPrank", GoblinPrank), ("boomZooka", BoomZooka),
        ("celestialEmissary", CelestialEmissary), ("unexpectedResults", UnexpectedResults),
        ("prismaticLens", PrismaticLens), ("testSubject", TestSubject),
        ("powerWordReplicate", PowerWordReplicate), ("zerekMasterCloner", ZerekMasterCloner),
        ("necriumBlade", NecriumBlade), ("myraRotspring", MyraRotspring),
        ("omegaMind", OmegaMind), ("elementaryReaction", ElementaryReaction),
        ("electraStormsurge", ElectraStormsurge), ("soularium", Soularium),
        ("nethersoulBuster", NethersoulBuster), ("doctorMorrigan", DoctorMorrigan),
        ("weaponsProject", WeaponsProject), ("supercollider", Supercollider),
        ("boomship", Boomship), ("deliveryDrone", DeliveryDrone),
    };

    private static void CoppertailImposter(EffectContext ctx)
    {
        if (ctx.Source is not Minion minion) return;
        ctx.Game.GiveKeywords(minion, Keyword.Stealth, expiresAtStartOf: ctx.Controller.Index);
    }

    private static void Holomancer(EffectContext ctx)
    {
        if (ctx.EventSubject is Minion minion && minion.Controller.Board.Contains(minion) && !minion.IsMortallyWounded)
            ctx.Game.SummonMinionCopy(ctx.Controller, minion, attack: 1, health: 1);
    }

    private static void GloriousGloop(EffectContext ctx) => ctx.Controller.TurnTriggers.Add((new TriggerSpec
    {
        Event = TriggerEvent.MinionDied, Scope = TriggerScope.Any,
        Effects = new[] { ScriptEffect.Runtime("temporaryManaCrystal") },
    }, ctx.Game.NextOrder()));

    private static void TemporaryManaCrystal(EffectContext ctx) => ctx.Game.GainTemporaryManaCrystal(ctx.Controller);

    private static CardDefinition? DiscoverClassCard(EffectContext ctx, Filter filter)
    {
        var pool = ClassPool(ctx, filter);
        var options = new List<CardDefinition>();
        while (options.Count < 3 && pool.Count > 0)
        {
            var weighted = pool.SelectMany(c => Enumerable.Repeat(c,
                c.Class == CardClass.Neutral ? 1 : ctx.Game.Rules.DiscoverClassCardWeight)).ToList();
            var pick = ctx.Game.Rng.Pick(weighted); pool.Remove(pick); options.Add(pick);
        }
        return options.Count == 0 ? null
            : ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
    }

    private static void Dendrologist(EffectContext ctx)
    {
        if (ctx.Controller.Board.Any(m => m.Definition.IsTreant && !m.IsDormant)
            && DiscoverClassCard(ctx, new Filter { Type = CardType.Spell }) is { } chosen)
            ctx.Game.AddToHand(ctx.Controller, chosen);
    }

    private static void CopyLastMinionPlayed(EffectContext ctx)
    {
        if (ctx.Source is not Card source || ctx.Game.CurrentInHand(source) is not { } card
            || ctx.EventSubject is not Card played) return;
        var template = source.LastMinionCopyTemplate ?? source.Definition;
        if (ctx.Game.TransformInHand(card, played.Definition, preserveProperties: false) is not { } copy) return;
        copy.CopiesLastMinionPlayed = true; copy.LastMinionCopyTemplate = template;
        ctx.Game.ChangeCost(copy, template.Cost - copy.Cost);
        ctx.Game.BuffInHand(copy, template.Attack - copy.Definition.Attack, template.Health - copy.Definition.Health);
        copy.Enchantments.Add(new Enchantment
        {
            SourceCardId = template.Id, SetAttack = template.Attack, SetHealth = template.Health,
        });
    }

    private static void DreampetalFlorist(EffectContext ctx)
    {
        var pool = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion && ctx.Game.GetCost(c) > 0).ToList();
        if (pool.Count > 0) ctx.Game.ChangeCost(ctx.Game.Rng.Pick(pool), -7);
    }

    private static void GloopSprayer(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var index = self.Controller.Board.IndexOf(self);
        if (index < 0) return;
        var neighbours = self.Controller.Board.Where((_, i) => Math.Abs(i - index) == 1).ToList();
        foreach (var neighbour in neighbours)
            ctx.Game.SummonMinionCopy(ctx.Controller, neighbour, ctx.Controller.Board.IndexOf(neighbour) + 1);
    }

    private static void GoblinPrank(EffectContext ctx)
    {
        if (ctx.Target is not Minion minion) return;
        ctx.Game.Buff(minion, 3, 3);
        ctx.Game.GiveKeywords(minion, Keyword.Rush);
        ctx.Game.DoomAtTurnEnd(minion);
    }

    private static void BoomZooka(EffectContext ctx)
    {
        var summoned = new List<Minion>();
        for (var i = 0; i < 3 && !ctx.Controller.IsBoardFull; i++)
            if (ctx.Game.Recruit(ctx.Controller, new Filter { Type = CardType.Minion }) is { } minion) summoned.Add(minion);
        foreach (var minion in summoned)
        {
            var pool = ctx.Controller.Opponent.Board.Where(m => !m.IsDormant && !m.IsMortallyWounded).ToList();
            if (pool.Count > 0) ctx.Game.ForceAttack(minion, ctx.Game.Rng.Pick(pool), deferDeaths: true);
        }
        foreach (var minion in summoned.Where(m => m.Controller.Board.Contains(m))) ctx.Game.Destroy(minion);
    }

    private static void CelestialEmissary(EffectContext ctx) => ctx.Controller.NextSpellDamage += 2;

    private static void UnexpectedResults(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = 2 + ctx.SpellDamage });
        if (pool.Count == 0) return;
        for (var i = 0; i < 2 && !ctx.Controller.IsBoardFull; i++) ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    private static void PrismaticLens(EffectContext ctx)
    {
        var minion = ctx.Game.DrawMatching(ctx.Controller, new Filter { Type = CardType.Minion });
        var spell = ctx.Game.DrawMatching(ctx.Controller, new Filter { Type = CardType.Spell });
        if (minion is null || spell is null || ctx.Game.CurrentInHand(minion) is not { } first
            || ctx.Game.CurrentInHand(spell) is not { } second) return;
        var firstCost = ctx.Game.GetCost(first); var secondCost = ctx.Game.GetCost(second);
        ctx.Game.SetCurrentCardCost(first, secondCost); ctx.Game.SetCurrentCardCost(second, firstCost);
    }

    private static void TestSubject(EffectContext ctx)
    {
        if (ctx.Source is Minion minion)
            foreach (var spell in minion.SpellsCastOnThis.ToList()) ctx.Game.AddToHand(ctx.Controller, spell);
    }

    private static void PowerWordReplicate(EffectContext ctx)
    {
        if (ctx.Target is Minion minion)
            ctx.Game.SummonMinionCopy(ctx.Controller, minion, attack: 5, health: 5);
    }

    private static void ZerekMasterCloner(EffectContext ctx)
    {
        if (ctx.Source is Minion minion && minion.SpellsCastOnThis.Count > 0)
            ctx.Game.Summon(ctx.Controller, minion.Definition, ctx.Position);
    }

    private static void NecriumBlade(EffectContext ctx)
    {
        var pool = ctx.Controller.Board.Where(m => !m.IsDormant && m.Deathrattle.Count > 0).ToList();
        if (pool.Count > 0) ctx.Game.TriggerDeathrattle(ctx.Game.Rng.Pick(pool));
    }

    private static void MyraRotspring(EffectContext ctx)
    {
        if (ctx.Source is not Minion self
            || DiscoverClassCard(ctx, new Filter { Type = CardType.Minion, HasDeathrattle = true }) is not { } chosen) return;
        ctx.Game.AddToHand(ctx.Controller, chosen);
        ctx.Game.GiveDeathrattle(self, chosen.Deathrattle, chosen);
    }

    private static void OmegaMind(EffectContext ctx)
    {
        if (ctx.Controller.MaxMana == Player.MaxManaCrystals) ctx.Controller.TemporaryFlags.Add(PlayerFlag.SpellLifesteal);
    }

    private static void ElementaryReaction(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is { } drawn
            && ctx.Controller.CardsPlayedLastTurn.Any(c => c.Race is Race.Elemental or Race.All))
            ctx.Game.CopyCardToHand(ctx.Controller, drawn);
    }

    private static void ElectraStormsurge(EffectContext ctx) => ctx.Controller.NextSpellTwice = true;

    private static void Soularium(EffectContext ctx)
    {
        for (var i = 0; i < 3 && ctx.Game.Phase == GamePhase.Playing; i++)
            ctx.Game.DrawCard(ctx.Controller, discardAtTurnEnd: true);
    }

    private static void NethersoulBuster(EffectContext ctx)
    {
        if (ctx.Source is Minion minion) ctx.Game.Buff(minion, ctx.Controller.HeroDamageTakenThisTurn, 0);
    }

    private static void DoctorMorrigan(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var index = ctx.Controller.Board.IndexOf(self);
        if (ctx.Controller.IsBoardFull && index < 0) return;
        var pool = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (pool.Count == 0) return;
        var card = ctx.Game.Rng.Pick(pool); ctx.Game.RemoveFromDeck(card);
        if (index >= 0) ctx.Game.RemoveFromBoard(self);
        ctx.Game.ShuffleIntoDeck(ctx.Controller, self.Definition);
        ctx.Game.SummonCard(card, index >= 0 ? index : ctx.Position);
    }

    private static void WeaponsProject(EffectContext ctx)
    {
        ctx.Game.Step(() =>
        {
            foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent }) ctx.Game.EquipWeapon(player, ctx.ScriptCard(0));
        });
        ctx.Game.Step(() =>
        {
            foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent }) ctx.Game.GainArmor(player, 6);
        });
    }

    private static void Supercollider(EffectContext ctx)
    {
        if (ctx.Game.CurrentAttack?.Defender is not Minion minion || minion.IsMortallyWounded) return;
        var index = minion.Controller.Board.IndexOf(minion);
        if (index < 0) return;
        var pool = minion.Controller.Board.Where((m, i) => Math.Abs(i - index) == 1 && !m.IsDormant && !m.IsMortallyWounded).ToList();
        if (pool.Count > 0) ctx.Game.ForceAttack(minion, ctx.Game.Rng.Pick(pool));
    }

    private static void Boomship(EffectContext ctx)
    {
        for (var i = 0; i < 3 && !ctx.Controller.IsBoardFull; i++)
        {
            var pool = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
            if (pool.Count == 0) return;
            var card = ctx.Game.Rng.Pick(pool); ctx.Controller.Hand.Remove(card);
            card.ExtraKeywords |= Keyword.Rush; ctx.Game.SummonCard(card);
        }
    }

    private static void DeliveryDrone(EffectContext ctx)
    {
        if (DiscoverClassCard(ctx, new Filter { Type = CardType.Minion, Race = Race.Mechanical }) is { } chosen)
            ctx.Game.AddToHand(ctx.Controller, chosen);
    }
}
