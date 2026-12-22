using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Rastakhan => new (string, Action<EffectContext>)[]
    {
        ("stolenSteel", StolenSteel),
        ("gurubashiHypemon", GurubashiHypemon),
        ("newChallenger", NewChallenger),
        ("griftah", Griftah),
        ("mastersCall", MastersCall),
        ("bigBadVoodoo", BigBadVoodoo),
        ("daUndatakah", DaUndatakah),
        ("zuljin", ctx =>
        {
            var spells = ctx.Controller.CardsPlayedThisGame.Where(c => c.Type == CardType.Spell).ToList();
            ctx.Game.Rng.Shuffle(spells);
            foreach (var spell in spells)
            {
                if (ctx.Game.Phase != GamePhase.Playing) break;
                ctx.Game.CastSpellRandomly(ctx.Controller, spell);
                ctx.Game.ForcedDeathPhase();
            }
        }),
        ("malacrass", ctx =>
        {
            if (ctx.Source is not Minion self) return;
            foreach (var card in ctx.Controller.OpeningHand.Where(c => c.Id != self.Definition.Id))
                ctx.Game.AddToHand(ctx.Controller, card);
        }),
        ("zihi", ctx =>
        {
            foreach (var player in ctx.Game.Players)
            {
                if (player.MaxMana > 5) ctx.Game.DestroyManaCrystals(player, player.MaxMana - 5);
                else if (player.MaxMana < 5) ctx.Game.GainManaCrystals(player, 5 - player.MaxMana, empty: true);
                player.TemporaryManaCrystals = 0;
            }
        }),
        ("corruptedBloodRelease", ctx =>
        {
            if (ctx.Source is Card blood) blood.ShuffleCopiesAfterDraw += 2;
            new DamageEffect { Amount = 3, To = Selector.FriendlyHero }.Execute(ctx);
        }),
        ("corruptedBlood", ctx =>
        {
            if (ctx.Source is Card blood) blood.ShuffleCopiesAfterDraw += 2;
            ctx.Game.DealDamage(ctx.Source, ctx.Controller.Hero, 3 * ctx.Game.SpellMultiplier(ctx), ctx.DamageKeywords);
        }),
        ("gral", ctx =>
        {
            if (ctx.Source is not Minion self) return;
            var pool = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
            if (pool.Count == 0) return;
            var meal = ctx.Game.Rng.Pick(pool);
            ctx.Game.DestroyCardInHandOrDeck(meal);
            self.Remembered.Add(meal.Definition);
            ctx.Game.Buff(self, meal.Definition.Attack + meal.BuffAttack, meal.Definition.Health + meal.BuffHealth);
        }),
        ("returnGralMeal", ctx =>
        {
            if (ctx.Source is Minion self)
                foreach (var meal in self.Remembered) ctx.Game.AddToHand(ctx.Controller, meal);
        }),
        ("announcer", ctx =>
        {
            if (ctx.Game.CurrentAttack is not { } attack || attack.Defender != ctx.Source
                || attack.Attacker.Controller == ctx.Controller || ctx.Game.Rng.Next(2) != 0) return;
            var others = ctx.Game.AllCharacters.Where(c => c != attack.Attacker && c != attack.Defender
                && !c.IsMortallyWounded && c is not Minion { IsDormant: true }).ToList();
            if (others.Count > 0) ctx.Game.RedirectAttack(ctx.Game.Rng.Pick(others));
        }),
        ("immortalPrelate", ImmortalPrelate),
        ("massHysteria", MassHysteria),
        ("highPriestessJeklik", ctx =>
        {
            if (ctx.Source is not Card discarded) return;
            for (var i = 0; i < 2; i++)
                ctx.Game.CopyCardToHand(ctx.Controller, discarded, fromDiscard: true);
        }),
        ("timeOut", ctx => ctx.Controller.HeroImmuneUntilNextTurn = true),
        ("spiritOfTheTiger", ctx =>
        {
            if (ctx.EventSubject is not Card spell) return;
            var tiger = ctx.ScriptCard(0);
            ctx.Game.SummonPrepared(ctx.Controller, tiger, null, m =>
            {
                m.BaseAttack = spell.Cost;
                m.BaseMaxHealth = spell.Cost;
            });
        }),
        ("spiritOfTheDead", ctx =>
        {
            if (ctx.EventSubject is not Minion dead) return;
            var copy = ctx.Game.ShuffleCardIntoDeck(ctx.Controller, dead.Definition);
            ctx.Game.ChangeCost(copy, 1 - copy.Cost);
        }),
        ("spiritOfTheFrog", ctx =>
        {
            if (ctx.EventSubject is Card spell)
                ctx.Game.DrawMatching(ctx.Controller, new Filter { Type = CardType.Spell, Cost = spell.Cost + 1 });
        }),
        ("revengeOfTheWild", ctx =>
        {
            var player = ctx.Controller;
            var beasts = player.Graveyard.Skip(player.GraveyardAtTurnStart)
                .Where(card => RastakhanBeast.Matches(card)).ToList();
            foreach (var beast in beasts)
            {
                if (player.IsBoardFull) break;
                ctx.Game.Summon(player, beast);
            }
        }),
        ("princessTalanji", ctx =>
        {
            foreach (var card in ctx.Controller.Hand.Where(c => !c.StartedInDeck && c.Definition.Type == CardType.Minion).ToList())
                ctx.Game.SummonFromHand(card);
        }),
        ("voidContract", ctx =>
        {
            foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent })
            {
                var count = player.Deck.Count / 2;
                for (var i = 0; i < count; i++)
                    ctx.Game.DestroyCardInHandOrDeck(ctx.Game.Rng.Pick(player.Deck));
            }
        }),
        ("hatchetDurability", ctx =>
        {
            // The new weapon is still being played. The old weapon is equipped.
            if (ctx.Source is Weapon weapon) weapon.Durability++;
        }),
        ("soupVendor", ctx =>
        {
            if (ctx.EventAmount >= 3) ctx.Game.DrawCard(ctx.Controller);
        }),
        ("highPriestThekal", ctx =>
        {
            var hero = ctx.Controller.Hero;
            var converted = hero.Health - 1;
            if (converted <= 0) return;
            hero.Damage += converted;
            ctx.Game.GainArmor(ctx.Controller, converted);
        }),
        ("waterboy", ctx => ctx.Controller.NextHeroPowerFree = true),
        ("daringFireEater", ctx => ctx.Controller.NextHeroPowerDamage += 2),
        ("captainHooktusk", CaptainHooktusk), ("heavyMetal", HeavyMetal), ("cannonBarrage", CannonBarrage),
        ("discardLowestCost", DiscardLowestCost),
        ("soulwarden", Soulwarden),
        ("predatoryInstincts", PredatoryInstincts),
        ("stampedingRoar", StampedingRoar),
        ("warMasterVoone", WarMasterVoone),
        ("kragwa", Kragwa),
        ("helplessHatchling", HelplessHatchling),
        ("bogSlosher", BogSlosher), ("beastWithin", BeastWithin),
        ("bwonsamdi", Bwonsamdi), ("drakkariTrickster", DrakkariTrickster),
        ("maskedContender", MaskedContender), ("halazzi", Halazzi),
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

    private static void BogSlosher(EffectContext ctx)
    {
        if (ctx.Target is Minion target && ctx.Game.ReturnToHand(target) is { } returned)
            ctx.Game.BuffInHand(returned, 2, 2);
    }

    private static void BeastWithin(EffectContext ctx)
    {
        if (ctx.Target is not Minion beast) return;
        var enemies = ctx.Controller.Opponent.Board.Where(m => !m.IsDormant && !m.IsMortallyWounded).ToList();
        if (enemies.Count > 0)
            ctx.Game.ForceAttack(beast, ctx.Game.Rng.Pick(enemies));
    }

    private static void Bwonsamdi(EffectContext ctx)
    {
        var filter = new Filter { Type = CardType.Minion, Cost = 1 };
        while (!ctx.Controller.IsHandFull)
            if (ctx.Game.DrawMatching(ctx.Controller, filter) is null)
                break;
    }

    private static void DrakkariTrickster(EffectContext ctx)
    {
        foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent })
        {
            var deck = player.Opponent.Deck;
            if (deck.Count > 0)
                ctx.Game.CopyCardToHand(player, ctx.Game.Rng.Pick(deck));
        }
    }

    private static void MaskedContender(EffectContext ctx)
    {
        var player = ctx.Controller;
        if (player.Secrets.Count >= Player.MaxSecrets) return;
        var choices = player.Deck.Where(c => c.Definition.HasKeyword(Keyword.Secret)
            && !player.Secrets.Any(active => active.Definition.Id == c.Definition.Id)).ToList();
        if (choices.Count > 0)
            ctx.Game.PutSecretFromDeck(ctx.Game.Rng.Pick(choices));
    }

    private static void Halazzi(EffectContext ctx)
    {
        var lynx = ctx.ScriptCard(0);
        while (!ctx.Controller.IsHandFull)
            ctx.Game.AddToHand(ctx.Controller, lynx);
    }

    private static void CaptainHooktusk(EffectContext ctx)
    {
        var pirates = new Filter { Race = Race.Pirate };
        for (var i = 0; i < 3; i++)
        {
            if (ctx.Game.Recruit(ctx.Controller, pirates) is not { } pirate) break;
            ctx.Game.GiveKeywords(pirate, Keyword.Rush);
        }
    }

    private static void HeavyMetal(EffectContext ctx)
    {
        var cost = Math.Min(10, ctx.Controller.Hero.Armor);
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = cost });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    private static void StolenSteel(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Weapon })
            .Where(c => !c.IsUsableBy(ctx.Controller.Hero.Definition.Class)).ToList();
        if (Discover(ctx, pool) is { } weapon)
            ctx.Game.AddToHand(ctx.Controller, weapon);
    }

    private static void GurubashiHypemon(EffectContext ctx)
    {
        var pool = ClassPool(ctx, new Filter { Type = CardType.Minion, HasBattlecry = true })
            .Where(c => !IsComboCard(c) && c.ChooseOne.Count == 0).ToList();
        if (Discover(ctx, pool, classWeighted: true) is not { } pick ||
            ctx.Game.AddToHand(ctx.Controller, pick) is not { } copy) return;
        ctx.Game.BuffInHand(copy, 1 - pick.Attack, 1 - pick.Health);
        ctx.Game.ChangeCost(copy, 1 - pick.Cost);
    }

    private static void NewChallenger(EffectContext ctx)
    {
        if (ctx.Controller.IsBoardFull) return;
        var pool = ClassPool(ctx, new Filter { Type = CardType.Minion, Cost = 6 });
        if (Discover(ctx, pool, classWeighted: true) is { } pick)
            ctx.Game.SummonPrepared(ctx.Controller, pick, null,
                m => ctx.Game.GiveKeywords(m, Keyword.Taunt | Keyword.DivineShield));
    }

    private static void Griftah(EffectContext ctx)
    {
        var pool = ClassPool(ctx, null);
        if (Discover(ctx, pool, classWeighted: true) is not { } first ||
            Discover(ctx, pool, classWeighted: true) is not { } second) return;
        if (ctx.Game.Rng.Next(2) == 1) (first, second) = (second, first);
        ctx.Game.AddToHand(ctx.Controller, first);
        ctx.Game.AddToHand(ctx.Controller.Opponent, second);
    }

    private static void MastersCall(EffectContext ctx)
    {
        var player = ctx.Controller;
        // Sample actual cards so equal copies can be drawn together and keep deck buffs.
        var pool = player.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        var offered = new List<Card>();
        while (offered.Count < DiscoverEffect.OptionCount && pool.Count > 0)
        {
            var card = ctx.Game.Rng.Pick(pool);
            pool.Remove(card);
            offered.Add(card);
        }
        if (offered.Count == 0) return;
        if (offered.Count == DiscoverEffect.OptionCount && offered.All(c => RastakhanBeast.Matches(c.Definition)))
        {
            foreach (var card in offered)
                ctx.Game.DrawSpecific(player, card);
            return;
        }

        var options = offered.Select(c => c.Definition).Distinct().ToList();
        var pick = ctx.Game.Choose(player, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
        ctx.Game.DrawSpecific(player, offered.First(c => c.Definition == pick));
    }

    private static void BigBadVoodoo(EffectContext ctx)
    {
        if (ctx.Source is not Minion dead) return;
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = dead.Definition.Cost + 1 });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool), ctx.Position);
    }

    private static void DaUndatakah(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var deaths = ctx.Controller.Graveyard.Where(c => c.Deathrattle.Count > 0).ToList();
        for (var i = 0; i < 3 && deaths.Count > 0; i++)
        {
            var index = ctx.Game.Rng.Next(deaths.Count);
            var donor = deaths[index];
            deaths.RemoveAt(index);
            ctx.Game.GiveDeathrattle(self, donor.Deathrattle, donor);
        }
    }

    private static void ImmortalPrelate(EffectContext ctx)
    {
        if (ctx.Source is not Minion self) return;
        var card = ctx.Game.ShuffleCardIntoDeck(ctx.Controller, self.Definition);
        card.BuffAttack = self.BaseAttack - self.Definition.Attack + self.BuffAttack;
        card.BuffHealth = self.BaseMaxHealth - self.Definition.Health + self.BuffHealth;
        var temporary = self.Enchantments.Where(e => e.ThisTurn || e.ExpiresAtStartOf != null)
            .Aggregate(Keyword.None, (keywords, e) => keywords | e.Keywords);
        card.ExtraKeywords = self.Keywords & ~(self.Definition.Keywords | temporary);
        card.RetainedSpellDamage = self.BonusSpellDamage;
        if (self.ExtraTriggers.Count > 0)
            card.RetainedTriggers = self.ExtraTriggers.Select(t => (t.Trigger, t.Owner)).ToList();
        card.Enchantments.AddRange(self.Enchantments.Where(e => !e.ThisTurn && e.ExpiresAtStartOf is null)
            .Select(e => e.Copy()));
        foreach (var (effects, _) in self.ExtraDeathrattles)
            card.ExtraDeathrattles.Add(effects);
    }

    private static void MassHysteria(EffectContext ctx)
    {
        // Fix the attacking order once. Each attack sees the survivors of previous fights.
        var game = ctx.Game;
        var attackers = game.AllMinions.Where(m => !m.IsDormant && !m.IsMortallyWounded).ToList();
        game.Rng.Shuffle(attackers);
        foreach (var attacker in attackers)
        {
            if (!Game.IsInPlay(attacker) || attacker.IsDormant || attacker.IsMortallyWounded || attacker.Attack <= 0)
                continue;
            var targets = game.AllMinions.Where(m => m != attacker && !m.IsDormant && !m.IsMortallyWounded).ToList();
            if (targets.Count > 0)
                game.ForceAttack(attacker, game.Rng.Pick(targets), deferDeaths: true);
        }
    }

    private static void CannonBarrage(EffectContext ctx)
    {
        var pirates = new Filter { Race = Race.Pirate };
        var hits = 1 + ctx.Controller.Board.Count(m => pirates.Matches(m));
        new SplitDamageEffect { Amount = hits, Each = 3 }.Execute(ctx);
    }
}
