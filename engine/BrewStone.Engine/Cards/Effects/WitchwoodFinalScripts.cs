using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> WitchwoodFinal => new (string, Action<EffectContext>)[]
    {
        ("worgenFlip", WorgenFlip), ("direFrenzy", DireFrenzy), ("vividNightmare", VividNightmare),
        ("arcaneKeysmith", ArcaneKeysmith), ("bellringer", Bellringer), ("toki", Toki), ("princeLiam", PrinceLiam),
        ("voodooChoose", VoodooChoose), ("voodooDestroy", VoodooDestroy), ("cursedCastaway", CursedCastaway),
        ("curseOfWeakness", CurseOfWeakness), ("lordGodfrey", LordGodfrey), ("shudderwock", Shudderwock), ("tess", Tess),
    };
    private static void WorgenFlip(EffectContext ctx)
    {
        if (ctx.Source is Card source && ctx.Game.CurrentInHand(source) is { } card)
            ctx.Game.TransformInHand(card, ctx.ScriptCard(0), card);
    }
    private static void DireFrenzy(EffectContext ctx)
    {
        if (ctx.Target is not Minion target) return;
        ctx.Game.Buff(target, 3, 3);
        for (var i = 0; i < 3; i++)
        {
            var copy = ctx.Game.ShuffleCardIntoDeck(ctx.Controller, target.Definition);
            ctx.Game.BuffInHand(copy, 3, 3);
        }
    }
    private static void VividNightmare(EffectContext ctx)
    {
        if (ctx.Target is not Minion target || ctx.Game.SummonCopy(target) is not { } copy) return;
        if (ctx.Game.Rules.CopyWithSetHealthIsUndamaged)
        {
            ctx.Game.SetStats(copy, null, 1);
            return;
        }
        // Before 13.2 a copy with one remaining Health is damaged, not a new 1-Health base.
        copy.Damage = copy.MaxHealth - 1;
        ctx.Game.Raise(new CharacterBuffed(copy.Id, 0, 0, false));
    }
    private static void ArcaneKeysmith(EffectContext ctx)
    {
        if (ctx.Controller.Secrets.Count >= Player.MaxSecrets) return;
        var filter = new Filter { Type = CardType.Spell, Keywords = Keyword.Secret };
        var pool = ClassPool(ctx, filter);
        if (pool.Count == 0 && ctx.Source is Minion keysmith) pool = ClassPool(ctx, filter, keysmith.Definition.Class);
        var options = Pick(ctx.Game, pool, 3);
        if (options.Count > 0) ctx.Game.PutSecret(ctx.Controller,
            ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source)));
    }
    private static void Bellringer(EffectContext ctx)
    {
        var candidates = ctx.Controller.Deck.Where(c => c.Definition.HasKeyword(Keyword.Secret)
            && ctx.Controller.Secrets.All(s => s.Definition.Id != c.Definition.Id)).ToList();
        if (ctx.Controller.Secrets.Count >= Player.MaxSecrets || candidates.Count == 0) return;
        var card = ctx.Game.Rng.Pick(candidates); ctx.Game.RemoveFromDeck(card);
        ctx.Game.PutSecret(ctx.Controller, card.Definition, card);
    }
    private static void Toki(EffectContext ctx)
    {
        var pool = ctx.Game.Cards.All.Where(c => c.Collectible && c.IsImplemented && !c.IsAwaitingData
            && c.Type == CardType.Minion && c.Rarity == Rarity.Legendary && ctx.Game.Format is { } format && !format.Allows(c)).ToList();
        if (pool.Count > 0) ctx.Game.AddToHand(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }
    private static void PrinceLiam(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Rarity = Rarity.Legendary });
        if (pool.Count == 0) return;
        foreach (var card in ctx.Controller.Deck.Where(c => c.Cost + c.CostChange == 1).ToList())
            ctx.Game.TransformInDeck(card, ctx.Game.Rng.Pick(pool));
    }
    private static void VoodooChoose(EffectContext ctx)
    {
        if (ctx.Source is Minion doll && ctx.Target is Minion target) { doll.ChosenMinionId = target.Id; doll.ChosenCurseId = doll.Id; target.DollCurses.Add(doll.Id); }
    }
    private static void VoodooDestroy(EffectContext ctx)
    {
        if (ctx.Source is Minion { ChosenMinionId: { } id } && ctx.Game.GetEntity<Minion>(id) is { } target
            && target.Controller.Board.Contains(target) && ctx.Source is Minion doll && doll.ChosenCurseId is { } curse && target.DollCurses.Contains(curse)) ctx.Game.Destroy(target);
    }
    private static bool IsComboCard(CardDefinition card) => card.TargetIf is ComboCondition
        || card.OnPlay.Any(e => e.If is ComboCondition);

    private static void CursedCastaway(EffectContext ctx)
    {
        var matches = ctx.Controller.Deck.Where(c => IsComboCard(c.Definition)).ToList();
        if (matches.Count == 0) return;
        var chosen = ctx.Game.Rng.Pick(matches);
        // Use the ordinary filtered-draw path so draw triggers and hand limits remain shared.
        ctx.Game.DrawMatching(ctx.Controller, new Filter { Id = chosen.Definition.Id });
    }
    private static void CurseOfWeakness(EffectContext ctx)
    {
        foreach (var minion in ctx.Controller.Opponent.Board.Where(m => !m.IsDormant).ToList())
            ctx.Game.WeakenUntilNextTurn(minion, ctx.Controller);
    }
    private static void LordGodfrey(EffectContext ctx)
    {
        for (var i = 0; i < 30 && ctx.Game.Phase == GamePhase.Playing; i++)
        {
            var deaths = ctx.Game.Log.Count(e => e is MinionDied);
            ctx.Game.Step(() => { foreach (var minion in ctx.Game.AllMinions.Where(m => m != ctx.Source).ToList()) ctx.Game.DealDamage(ctx.Source, minion, 2); });
            ctx.Game.ForcedDeathPhase();
            if (ctx.Game.Log.Count(e => e is MinionDied) == deaths) break;
        }
    }
    private static void Shudderwock(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var cards = ctx.Controller.CardsPlayedThisGame.Where(c => c.Type is CardType.Minion or CardType.Hero
            && c.OnPlay.Count > 0 && !IsComboCard(c) && !c.OnPlay.OfType<ScriptEffect>().Any(e => e.Name == "shudderwock")).ToList();
        ctx.Game.Rng.Shuffle(cards);
        var limit = ctx.Game.Rules.Patch >= new Version(11, 1) ? 20 : 30;
        foreach (var card in cards.Take(limit))
        {
            if (ctx.Game.Phase != GamePhase.Playing) break;
            ctx.Game.ReplayBattlecry(card, self);
        }
    }
    private static void Tess(EffectContext ctx)
    {
        var cards = ctx.Controller.CardsPlayedThisGame.Where(c => c.Class != CardClass.Neutral
            && c.Class != ctx.Controller.Hero.Definition.Class).ToList();
        ctx.Game.Rng.Shuffle(cards);
        foreach (var card in cards)
        {
            if (ctx.Game.Phase != GamePhase.Playing) break;
            var player = ctx.Source is Minion self ? self.Controller : ctx.Controller;
            if (card.Type == CardType.Spell) ctx.Game.CastSpellRandomly(player, card);
            else if (card.Type == CardType.Minion) ctx.Game.Summon(player, card);
            else if (card.Type == CardType.Weapon) ctx.Game.EquipWeapon(player, card);
            ctx.Game.ForcedDeathPhase();
        }
    }
}
