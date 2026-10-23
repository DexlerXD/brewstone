using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// Scripts for one-of-a-kind cards that the JSON language doesn't describe: Yogg-Saron,
/// Kazakus, Build-A-Beast, King Togwaggle and friends. Each is named after its card;
/// the names are what {"do": "script", "name": "..."} uses.
/// </summary>
internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Rare => new (string, Action<EffectContext>)[]
    {
        ("lorewalkerCho", LorewalkerCho),
        ("alarmOBot", AlarmOBot),
        ("princeTaldaram", PrinceTaldaram),
        ("rummagingKobold", RummagingKobold),
        ("tinkmaster", Tinkmaster),
        ("brightEyedScout", BrightEyedScout),
        ("eaterOfSecrets", EaterOfSecrets),
        ("ebonDragonsmith", EbonDragonsmith),
        ("genzo", Genzo),
        ("kazakus", Kazakus),
        ("meatWagon", MeatWagon),
        ("voraxx", Voraxx),
        ("darkspeaker", Darkspeaker),
        ("princeMalchezaar", PrinceMalchezaar),
        ("tombLurker", TombLurker),
        ("furnacefireColossus", FurnacefireColossus),
        ("madamGoya", MadamGoya),
        ("bladeOfCthun", BladeOfCthun),
        ("yoggSaron", YoggSaron),
        ("grandArchivist", GrandArchivist),
        ("swapDecks", SwapDecks),
        ("tolinsGoblet", TolinsGoblet),
        ("zarogsCrown", ZarogsCrown),
        ("goldenKobold", GoldenKobold),
        ("wondrousWand", WondrousWand),
        ("atiesh", Atiesh),
        ("frostmourneRemember", FrostmourneRemember),
        ("frostmourne", Frostmourne),
        ("armyOfTheDead", ArmyOfTheDead),
        ("doomPact", DoomPact),
        ("deathGrip", DeathGrip),
        ("obliterate", Obliterate),
        ("ancientOne", AncientOne),
        ("barnabus", Barnabus),
        ("branchingPaths", BranchingPaths),
        ("livingMana", LivingMana),
        ("lunarVisions", LunarVisions),
        ("buildABeast", BuildABeast),
        ("ravenFamiliar", RavenFamiliar),
        ("leylineManipulator", LeylineManipulator),
        ("primalfinChampion", PrimalfinChampion),
        ("ivoryKnight", IvoryKnight),
        ("valanyr", Valanyr),
        ("lynessa", Lynessa),
        ("glimmerroot", Glimmerroot),
        ("twilightAcolyte", TwilightAcolyte),
        ("elixirOfShadows", ElixirOfShadows),
        ("cavernsBelow", CavernsBelow),
        ("lilianVoss", LilianVoss),
        ("deathsShadow", DeathsShadow),
        ("megafin", Megafin),
        ("kalimos", Kalimos),
        ("clutchmotherZavas", ClutchmotherZavas),
        ("renounceDarkness", RenounceDarkness),
        ("chitteringTunneler", ChitteringTunneler),
        ("azari", Azari),
        ("exploreUngoro", ExploreUngoro),
        ("unstableEvolution", UnstableEvolution),
        ("moatLurkerDestroy", MoatLurkerDestroy),
        ("moatLurker", MoatLurker),
    };

    #region Helpers

    /// <summary>Collectible cards for Discover: neutral and the player's class.</summary>
    private static List<CardDefinition> ClassPool(EffectContext ctx, Filter? filter, CardClass? cardClass = null)
    {
        var heroClass = cardClass ?? ctx.Controller.Hero.Definition.Class;
        return ctx.Game.RandomCardPool(filter)
            .Where(c => c.Type != CardType.Hero)
            .Where(c => cardClass is null ? c.IsUsableBy(heroClass) : c.Class == heroClass || c.Classes.Contains(heroClass))
            .ToList();
    }

    /// <summary>Offers up to three different cards from the pool; null if it's empty.</summary>
    private static CardDefinition? Discover(EffectContext ctx, IReadOnlyList<CardDefinition> pool)
    {
        var options = Pick(ctx.Game, pool, DiscoverEffect.OptionCount);
        return options.Count == 0
            ? null
            : ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
    }

    private static List<CardDefinition> Pick(Game game, IEnumerable<CardDefinition> pool, int count)
    {
        var left = pool.Distinct().ToList();
        var picked = new List<CardDefinition>();
        while (picked.Count < count && left.Count > 0)
        {
            var card = game.Rng.Pick(left);
            left.Remove(card);
            picked.Add(card);
        }

        return picked;
    }

    private static CardDefinition Card(EffectContext ctx, string id) => ctx.Game.Cards.Get(id);

    /// <summary>Runs another card's effects as part of this one (Branching Paths, Kalimos).</summary>
    private static void RunCardEffects(EffectContext ctx, CardDefinition card)
    {
        foreach (var effect in card.OnPlay)
            effect.Execute(ctx with { Target = null });
    }

    private static bool OnBoard(Entity entity) => entity is Minion minion && minion.Controller.Board.Contains(minion);

    #endregion

    #region Neutral

    /// <summary>Lorewalker Cho: whenever a player casts a spell, put a copy into the other player's hand.</summary>
    public static void LorewalkerCho(EffectContext ctx)
    {
        if (ctx.EventSubject is Card spell)
            ctx.Game.AddToHand(spell.Owner.Opponent, spell.Definition);
    }

    /// <summary>Alarm-o-Bot: swap this minion with a random one in your hand.</summary>
    public static void AlarmOBot(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || !OnBoard(self))
            return;

        var player = self.Controller;
        var minions = player.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;

        var pick = ctx.Game.Rng.Pick(minions);
        var position = player.Board.IndexOf(self);
        player.Hand.Remove(pick);
        ctx.Game.ReturnToHand(self);
        ctx.Game.SummonCard(pick, position);
    }

    /// <summary>Prince Taldaram: transform into a 3/3 copy of a minion.</summary>
    public static void PrinceTaldaram(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || ctx.Target is not Minion original || !OnBoard(self))
            return;

        var copy = ctx.Game.BecomeCopy(self, original);
        ctx.Game.SetStats(copy, 3, 3);
    }

    /// <summary>Rummaging Kobold: return one of your destroyed weapons to your hand.</summary>
    public static void RummagingKobold(EffectContext ctx)
    {
        var weapons = ctx.Controller.DestroyedWeapons;
        if (weapons.Count > 0)
            ctx.Game.AddToHand(ctx.Controller, ctx.Game.Rng.Pick(weapons));
    }

    /// <summary>Tinkmaster Overspark: another random minion becomes a 5/5 Devilsaur or a 1/1 Squirrel.</summary>
    public static void Tinkmaster(EffectContext ctx)
    {
        var others = ctx.Game.AllMinions.Where(m => m != ctx.Source && !m.IsMortallyWounded && !m.IsDormant).ToList();
        if (others.Count == 0)
            return;

        var victim = ctx.Game.Rng.Pick(others);
        ctx.Game.Transform(victim, Card(ctx, ctx.Game.Rng.Next(2) == 0 ? "EX1_tk29" : "EX1_tk28"));
    }

    /// <summary>Bright-Eyed Scout: draw a card, change its cost to (5).</summary>
    public static void BrightEyedScout(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is { } card && card.Owner.Hand.Contains(card))
            ctx.Game.ChangeCost(card, 5 - (card.Definition.Cost + card.CostChange));
    }

    /// <summary>Eater of Secrets: destroy all enemy Secrets, +1/+1 for each.</summary>
    public static void EaterOfSecrets(EffectContext ctx)
    {
        var count = ctx.Controller.Opponent.Secrets.Count;
        ctx.Game.DestroySecrets(ctx.Controller.Opponent);
        if (count > 0 && ctx.Source is Minion self)
            ctx.Game.Buff(self, count, count);
    }

    /// <summary>Ebon Dragonsmith: a random weapon in your hand costs (2) less.</summary>
    public static void EbonDragonsmith(EffectContext ctx)
    {
        var weapons = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Weapon).ToList();
        if (weapons.Count > 0)
            ctx.Game.ChangeCost(ctx.Game.Rng.Pick(weapons), -2);
    }

    /// <summary>Genzo, the Shark: both players draw until they have 3 cards.</summary>
    public static void Genzo(EffectContext ctx)
    {
        foreach (var player in new[] { ctx.Controller, ctx.Controller.Opponent })
        {
            var draws = 3 - player.Hand.Count;
            for (var i = 0; i < draws; i++)
                ctx.Game.DrawCard(player);
        }
    }

    private static readonly string[][] KazakusIngredients =
    {
        new[] { "CFM_621t2", "CFM_621t3", "CFM_621t4", "CFM_621t5", "CFM_621t6", "CFM_621t8", "CFM_621t9", "CFM_621t10", "CFM_621t37" },
        new[] { "CFM_621t16", "CFM_621t17", "CFM_621t18", "CFM_621t19", "CFM_621t20", "CFM_621t21", "CFM_621t22", "CFM_621t23", "CFM_621t24", "CFM_621t38" },
        new[] { "CFM_621t25", "CFM_621t26", "CFM_621t27", "CFM_621t28", "CFM_621t29", "CFM_621t30", "CFM_621t31", "CFM_621t32", "CFM_621t33", "CFM_621t39" },
    };

    /// <summary>Kazakus: choose a cost, then two ingredients; the custom potion goes to your hand.</summary>
    public static void Kazakus(EffectContext ctx)
    {
        var game = ctx.Game;
        var sizes = new[] { "CFM_621t11", "CFM_621t12", "CFM_621t13" }.Select(id => Card(ctx, id)).ToList();
        var size = game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, sizes, ctx.Source));
        var tier = sizes.IndexOf(size);
        var potion = Card(ctx, tier switch { 0 => "CFM_621t", 1 => "CFM_621t14", _ => "CFM_621t15" });

        var left = KazakusIngredients[tier].Select(id => Card(ctx, id)).ToList();
        var chosen = new List<CardDefinition>();
        for (var i = 0; i < 2; i++)
        {
            var options = Pick(game, left, 3);
            var pick = game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
            chosen.Add(pick);
            left.Remove(pick);
        }

        var targeted = chosen.FirstOrDefault(c => c.Target != TargetType.None);
        var custom = potion with
        {
            Name = potion.Name,
            Text = string.Join(" ", chosen.Select(c => c.Text)),
            OnPlay = chosen.SelectMany(c => c.OnPlay).ToList(),
            Target = targeted?.Target ?? TargetType.None,
            TargetFilter = targeted?.TargetFilter,
            IsImplemented = true,
        };
        game.AddToHand(ctx.Controller, custom);
    }

    /// <summary>Meat Wagon: summon a minion from your deck with less Attack than this minion.</summary>
    public static void MeatWagon(EffectContext ctx)
    {
        var attack = (ctx.Source as Character)?.Attack ?? 0;
        if (attack > 0)
            ctx.Game.Recruit(ctx.Controller, new Filter { Type = CardType.Minion, MaxAttack = attack - 1 });
    }

    /// <summary>The Voraxx: after you cast a spell on it, summon a 1/1 Plant and cast a copy on the Plant.</summary>
    public static void Voraxx(EffectContext ctx)
    {
        if (ctx.EventSubject is not Card spell)
            return;

        if (ctx.Game.Summon(ctx.Controller, Card(ctx, "UNG_999t2t1")) is { } plant)
            ctx.Game.CastSpell(ctx.Controller, spell.Definition, null, plant);
    }

    /// <summary>Darkspeaker: swap stats with a friendly minion.</summary>
    public static void Darkspeaker(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || ctx.Target is not Minion other)
            return;

        var (attack, health) = (self.Attack, self.Health);
        ctx.Game.SetStats(self, other.Attack, other.Health);
        ctx.Game.SetStats(other, attack, health);
    }

    /// <summary>Prince Malchezaar: when the game starts, add 5 extra Legendary minions to your deck.</summary>
    public static void PrinceMalchezaar(EffectContext ctx)
    {
        var inDeck = ctx.Controller.Deck.Select(c => c.Definition.Id).ToHashSet();
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Rarity = Rarity.Legendary })
            .Where(c => !inDeck.Contains(c.Id))
            .ToList();
        foreach (var legend in Pick(ctx.Game, pool, 5))
            ctx.Game.ShuffleIntoDeck(ctx.Controller, legend);
    }

    /// <summary>Moat Lurker's battlecry: destroy a minion, remembering whose it was.</summary>
    public static void MoatLurkerDestroy(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || ctx.Target is not Minion victim)
            return;

        self.Remembered.Add(victim.Definition);
        self.RememberedOwners.Add(victim.Controller);
        ctx.Game.Destroy(victim);
    }

    /// <summary>Moat Lurker's deathrattle: resummon the destroyed minion for its owner.</summary>
    public static void MoatLurker(EffectContext ctx)
    {
        if (ctx.Source is not Minion self)
            return;

        for (var i = 0; i < self.Remembered.Count; i++)
        {
            var owner = i < self.RememberedOwners.Count ? self.RememberedOwners[i] : ctx.Controller;
            ctx.Game.Summon(owner, self.Remembered[i]);
        }
    }

    /// <summary>Tomb Lurker: add a random Deathrattle minion that died this game to your hand.</summary>
    public static void TombLurker(EffectContext ctx)
    {
        var died = ctx.Controller.Graveyard.Concat(ctx.Controller.Opponent.Graveyard)
            .Where(c => c.Type == CardType.Minion && c.Deathrattle.Count > 0)
            .ToList();
        if (died.Count > 0)
            ctx.Game.AddToHand(ctx.Controller, ctx.Game.Rng.Pick(died));
    }

    /// <summary>Furnacefire Colossus: discard all weapons from your hand and gain their stats.</summary>
    public static void FurnacefireColossus(EffectContext ctx)
    {
        var weapons = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Weapon).ToList();
        int attack = 0, durability = 0;
        foreach (var weapon in weapons)
        {
            attack += weapon.Definition.Attack + weapon.BuffAttack;
            durability += weapon.Definition.Durability + weapon.BuffHealth;
            ctx.Game.DiscardCard(weapon);
        }

        if (weapons.Count > 0 && ctx.Source is Minion self)
            ctx.Game.Buff(self, attack, durability);
    }

    /// <summary>Madam Goya: swap a friendly minion with a minion in your deck.</summary>
    public static void MadamGoya(EffectContext ctx)
    {
        if (ctx.Target is not Minion target || !OnBoard(target))
            return;

        var player = target.Controller;
        var inDeck = player.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (inDeck.Count == 0)
            return;

        var pick = ctx.Game.Rng.Pick(inDeck);
        var position = player.Board.IndexOf(target);
        ctx.Game.RemoveFromDeck(pick);
        ctx.Game.ShuffleMinionIntoDeck(target);
        ctx.Game.SummonCard(pick, position);
    }

    /// <summary>Blade of C'Thun: destroy a minion and add its Attack and Health to your C'Thun.</summary>
    public static void BladeOfCthun(EffectContext ctx)
    {
        if (ctx.Target is not Minion target)
            return;

        var (attack, health) = (target.Attack, target.Health);
        ctx.Game.Destroy(target);
        ctx.Game.BuffCthun(ctx.Controller, attack, health, taunt: false);
    }

    /// <summary>Yogg-Saron: cast a random spell for each spell you've cast this game. Stops if Yogg dies or leaves.</summary>
    public static void YoggSaron(EffectContext ctx)
    {
        var game = ctx.Game;
        var spells = game.RandomCardPool(new Filter { Type = CardType.Spell });
        var count = ctx.Controller.SpellsCastThisGame;
        for (var i = 0; i < count && spells.Count > 0 && game.Phase == GamePhase.Playing; i++)
        {
            if (ctx.Source is Minion yogg && (yogg.IsMortallyWounded || !OnBoard(yogg)))
                break;

            game.CastSpellRandomly(ctx.Controller, game.Rng.Pick(spells));
            game.SettleNow();
        }
    }

    /// <summary>Grand Archivist: cast a spell from your deck (targets chosen randomly).</summary>
    public static void GrandArchivist(EffectContext ctx)
    {
        var spells = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Spell).ToList();
        if (spells.Count == 0)
            return;

        var card = ctx.Game.Rng.Pick(spells);
        ctx.Game.RemoveFromDeck(card);
        ctx.Game.CastSpellRandomly(ctx.Controller, card.Definition, card);
    }

    /// <summary>King Togwaggle and King's Ransom: swap decks.</summary>
    public static void SwapDecks(EffectContext ctx) => ctx.Game.SwapDecks();

    /// <summary>Tolin's Goblet: draw a card, fill your hand with copies of it.</summary>
    public static void TolinsGoblet(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is not { } card || !ctx.Controller.Hand.Contains(card))
            return;

        while (!ctx.Controller.IsHandFull)
        {
            if (ctx.Game.AddToHand(ctx.Controller, card.Definition) is null)
                break;
        }
    }

    /// <summary>Zarog's Crown: Discover a Legendary minion, summon two copies of it.</summary>
    public static void ZarogsCrown(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Rarity = Rarity.Legendary });
        if (Discover(ctx, pool) is not { } legend)
            return;

        ctx.Game.Summon(ctx.Controller, legend);
        ctx.Game.Summon(ctx.Controller, legend);
    }

    /// <summary>Golden Kobold: replace your hand with Legendary minions.</summary>
    public static void GoldenKobold(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Rarity = Rarity.Legendary });
        if (pool.Count == 0)
            return;

        foreach (var card in ctx.Controller.Hand.ToList())
            ctx.Game.TransformInHand(card, ctx.Game.Rng.Pick(pool));
    }

    /// <summary>Wondrous Wand: draw 3 cards, reduce their costs to (0).</summary>
    public static void WondrousWand(EffectContext ctx)
    {
        for (var i = 0; i < 3; i++)
        {
            if (ctx.Game.DrawCard(ctx.Controller) is { } card && ctx.Controller.Hand.Contains(card))
                ctx.Game.ChangeCost(card, -(card.Definition.Cost + card.CostChange));
        }
    }

    /// <summary>Atiesh: after you cast a spell, summon a random minion of that cost; lose 1 durability.</summary>
    public static void Atiesh(EffectContext ctx)
    {
        if (ctx.EventSubject is not Card spell)
            return;

        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = spell.Definition.Cost });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
        ctx.Game.BuffWeapon(ctx.Controller, 0, -1);
    }

    /// <summary>Frostmourne: remembers the minions it kills.</summary>
    public static void FrostmourneRemember(EffectContext ctx)
    {
        if (ctx.Source is Weapon weapon && ctx.Game.CurrentAttack is { Defender: Minion { IsMortallyWounded: true } victim })
            weapon.Remembered.Add(victim.Definition);
    }

    /// <summary>Frostmourne's deathrattle: summon every minion killed by it.</summary>
    public static void Frostmourne(EffectContext ctx)
    {
        if (ctx.Source is not Weapon weapon)
            return;

        foreach (var victim in weapon.Remembered.ToList())
            ctx.Game.Summon(ctx.Controller, victim);
    }

    /// <summary>Army of the Dead: remove the top 5 cards of your deck, summon the minions among them.</summary>
    public static void ArmyOfTheDead(EffectContext ctx)
    {
        var top = ctx.Controller.Deck.Take(5).ToList();
        foreach (var card in top)
        {
            ctx.Game.RemoveFromDeck(card);
            if (card.Definition.Type != CardType.Minion || ctx.Game.SummonCard(card) is null)
                ctx.Game.Raise(new Events.CardBurned(card.Owner.Index, card.Id, card.Definition.Id));
        }
    }

    /// <summary>Doom Pact: destroy all minions, remove a card from the top of your deck for each.</summary>
    public static void DoomPact(EffectContext ctx)
    {
        var minions = ctx.Game.AllMinions.Where(m => !m.IsMortallyWounded && !m.IsDormant).ToList();
        foreach (var minion in minions)
            ctx.Game.Destroy(minion);
        ctx.Game.Mill(ctx.Controller, minions.Count);
    }

    /// <summary>Death Grip: steal a minion from your opponent's deck into your hand.</summary>
    public static void DeathGrip(EffectContext ctx)
    {
        var minions = ctx.Controller.Opponent.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;

        var card = ctx.Game.Rng.Pick(minions);
        ctx.Game.RemoveFromDeck(card);
        ctx.Game.AddToHand(ctx.Controller, card.Definition);
    }

    /// <summary>Obliterate: destroy a minion; your hero takes damage equal to its Health.</summary>
    public static void Obliterate(EffectContext ctx)
    {
        if (ctx.Target is not Minion target)
            return;

        var health = target.Health;
        ctx.Game.Destroy(target);
        ctx.Game.DealDamage(ctx.Source, ctx.Controller.Hero, health);
    }

    /// <summary>Blood of The Ancient One: two of them merge into The Ancient One at the end of your turn.</summary>
    public static void AncientOne(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || !OnBoard(self))
            return;

        var player = self.Controller;
        var other = player.Board.FirstOrDefault(m => m != self && m.Definition.Id == self.Definition.Id && !m.IsMortallyWounded);
        if (other is null)
            return;

        var position = Math.Min(player.Board.IndexOf(self), player.Board.IndexOf(other));
        ctx.Game.RemoveFromBoard(self);
        ctx.Game.RemoveFromBoard(other);
        ctx.Game.Summon(player, Card(ctx, "OG_173a"), position);
    }

    #endregion

    #region Class cards

    /// <summary>Barnabus the Stomper: minions in your deck cost (0).</summary>
    public static void Barnabus(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion))
            card.CostChange = -(card.Definition.Cost + 20);
    }

    /// <summary>Branching Paths: choose twice from three options (the same one may be picked twice).</summary>
    public static void BranchingPaths(EffectContext ctx)
    {
        var options = new[] { "LOOT_054d", "LOOT_054b", "LOOT_054c" }.Select(id => Card(ctx, id)).ToList();
        for (var i = 0; i < 2 && ctx.Game.Phase == GamePhase.Playing; i++)
        {
            var pick = ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
            RunCardEffects(ctx, pick);
        }
    }

    /// <summary>Living Mana: turn your Mana Crystals into 2/2 minions (as many as fit).</summary>
    public static void LivingMana(EffectContext ctx)
    {
        var player = ctx.Controller;
        var count = Math.Min(player.MaxMana, Player.MaxBoardSize - player.Board.Count);
        if (count <= 0)
            return;

        ctx.Game.DestroyManaCrystals(player, count);
        var treant = Card(ctx, "UNG_111t1");
        for (var i = 0; i < count; i++)
            ctx.Game.Summon(player, treant);
    }

    /// <summary>Lunar Visions: draw 2 cards; minions drawn cost (2) less.</summary>
    public static void LunarVisions(EffectContext ctx)
    {
        for (var i = 0; i < 2; i++)
        {
            if (ctx.Game.DrawCard(ctx.Controller) is { Definition.Type: CardType.Minion } card && ctx.Controller.Hand.Contains(card))
                ctx.Game.ChangeCost(card, -2);
        }
    }

    /// <summary>Build-A-Beast: pick a Hunter Beast and another Beast; get a Zombeast with both.</summary>
    public static void BuildABeast(EffectContext ctx)
    {
        var game = ctx.Game;
        var beasts = new Filter { Type = CardType.Minion, Race = Race.Beast, MaxCost = 5 };
        var hunter = game.RandomCardPool(beasts).Where(c => c.Class == CardClass.Hunter).ToList();
        var neutral = game.RandomCardPool(beasts).Where(c => c.Class == CardClass.Neutral).ToList();
        if (Discover(ctx, hunter) is not { } first || Discover(ctx, neutral) is not { } second)
            return;

        var parts = new[] { first, second };
        var targeted = parts.FirstOrDefault(c => c.Target != TargetType.None);
        var zombeast = Card(ctx, "ICC_828t") with
        {
            Cost = first.Cost + second.Cost,
            Attack = first.Attack + second.Attack,
            Health = first.Health + second.Health,
            Race = Race.Beast,
            Keywords = first.Keywords | second.Keywords,
            Text = string.Join(" ", parts.Select(c => c.Text).Where(t => t.Length > 0)),
            OnPlay = parts.SelectMany(c => c.OnPlay).ToList(),
            Deathrattle = parts.SelectMany(c => c.Deathrattle).ToList(),
            Triggers = parts.SelectMany(c => c.Triggers).ToList(),
            Auras = parts.SelectMany(c => c.Auras).ToList(),
            CostAuras = parts.SelectMany(c => c.CostAuras).ToList(),
            PlayerAuras = parts.SelectMany(c => c.PlayerAuras).ToList(),
            SpellDamage = first.SpellDamage + second.SpellDamage,
            Target = targeted?.Target ?? TargetType.None,
            TargetFilter = targeted?.TargetFilter,
            TargetIf = targeted?.TargetIf,
            IsImplemented = true,
        };
        game.AddToHand(ctx.Controller, zombeast);
    }

    /// <summary>Raven Familiar: reveal a spell in each deck; if yours costs more, draw it.</summary>
    public static void RavenFamiliar(EffectContext ctx)
    {
        Card? Reveal(Player player)
        {
            var spells = player.Deck.Where(c => c.Definition.Type == CardType.Spell).ToList();
            return spells.Count == 0 ? null : ctx.Game.Rng.Pick(spells);
        }

        var mine = Reveal(ctx.Controller);
        var theirs = Reveal(ctx.Controller.Opponent);
        foreach (var shown in new[] { mine, theirs }.OfType<Card>())
            ctx.Game.RevealCard(shown);
        if (mine is null)
            return;
        if (theirs is null || mine.Definition.Cost > theirs.Definition.Cost)
            ctx.Game.DrawSpecific(ctx.Controller, mine);
    }

    /// <summary>Leyline Manipulator: cards in hand that didn't start in your deck cost (2) less.</summary>
    public static void LeylineManipulator(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Hand.Where(c => !c.StartedInDeck).ToList())
            ctx.Game.ChangeCost(card, -2);
    }

    /// <summary>Primalfin Champion: return the spells cast on it to your hand.</summary>
    public static void PrimalfinChampion(EffectContext ctx)
    {
        if (ctx.Source is not Minion self)
            return;

        foreach (var spell in self.SpellsCastOnThis.ToList())
            ctx.Game.AddToHand(ctx.Controller, spell);
    }

    /// <summary>Ivory Knight: Discover a spell, restore Health to your hero equal to its cost.</summary>
    public static void IvoryKnight(EffectContext ctx)
    {
        if (Discover(ctx, ClassPool(ctx, new Filter { Type = CardType.Spell })) is not { } spell)
            return;

        ctx.Game.AddToHand(ctx.Controller, spell);
        ctx.Game.Heal(ctx.Source, ctx.Controller.Hero, spell.Cost);
    }

    /// <summary>Val'anyr: give a minion in your hand +4/+2; when it dies, reequip this.</summary>
    public static void Valanyr(EffectContext ctx)
    {
        var minions = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;

        var card = ctx.Game.Rng.Pick(minions);
        ctx.Game.BuffInHand(card, 4, 2);
        var weaponId = ctx.Source is Weapon weapon ? weapon.Definition.Id : "LOOT_500";
        ctx.Game.GiveDeathrattle(card, new EffectSpec[] { new EquipWeaponEffect { CardId = weaponId } });
    }

    /// <summary>Lynessa Sunsorrow: cast each spell you cast on your minions this game on this one.</summary>
    public static void Lynessa(EffectContext ctx)
    {
        if (ctx.Source is not Minion self)
            return;

        foreach (var spell in ctx.Controller.SpellsCastOnOwnMinions.ToList())
        {
            if (self.IsMortallyWounded || !OnBoard(self) || ctx.Game.Phase != GamePhase.Playing)
                break;
            ctx.Game.CastSpell(ctx.Controller, spell, null, self);
        }
    }

    /// <summary>Curious Glimmerroot: guess which of three cards started in the opponent's deck.</summary>
    public static void Glimmerroot(EffectContext ctx)
    {
        var game = ctx.Game;
        var opponent = ctx.Controller.Opponent;
        if (opponent.StartingDeck.Count == 0)
            return;

        // The right card started in their deck; the other two are cards of their class that
        // neither started in the deck nor are in it now (so a card shuffled in later can't be a decoy).
        var real = game.Rng.Pick(opponent.StartingDeck);
        var known = opponent.StartingDeck.Concat(opponent.Deck.Select(c => c.Definition)).Select(c => c.Id).ToHashSet();
        var fakes = ClassPool(ctx, null, opponent.Hero.Definition.Class)
            .Where(c => !known.Contains(c.Id) && c.Id != real.Id)
            .ToList();
        var options = Pick(game, fakes, 2);
        options.Insert(game.Rng.Next(options.Count + 1), real);

        var guess = game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
        if (guess == real)
            game.AddToHand(ctx.Controller, real);
    }

    /// <summary>Twilight Acolyte: swap this minion's Attack with another minion's.</summary>
    public static void TwilightAcolyte(EffectContext ctx)
    {
        if (ctx.Source is not Minion self || ctx.Target is not Minion other)
            return;

        var attack = self.Attack;
        ctx.Game.SetStats(self, other.Attack, null);
        ctx.Game.SetStats(other, attack, null);
    }

    /// <summary>Elixir of Shadows: summon a 1/1 copy of the target.</summary>
    public static void ElixirOfShadows(EffectContext ctx)
    {
        if (ctx.Target is Minion target && OnBoard(target) && ctx.Game.SummonCopy(target) is { } copy)
            ctx.Game.SetStats(copy, 1, 1);
    }

    /// <summary>The Caverns Below: progress is the most minions played with the same name.</summary>
    public static void CavernsBelow(EffectContext ctx)
    {
        if (ctx.Source is not Card quest || ctx.EventSubject is not Minion minion)
            return;

        var name = minion.Definition.Name;
        quest.Counts[name] = quest.Counts.GetValueOrDefault(name) + 1;
        ctx.Game.AdvanceQuest(quest, 0, quest.Counts.Values.Max());
    }

    /// <summary>Lilian Voss: replace spells in your hand with random spells from the opponent's class.</summary>
    public static void LilianVoss(EffectContext ctx)
    {
        var opponentClass = ctx.Controller.Opponent.Hero.Definition.Class;
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Spell, Class = opponentClass });
        if (pool.Count == 0)
            return;

        foreach (var card in ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Spell).ToList())
            ctx.Game.TransformInHand(card, ctx.Game.Rng.Pick(pool));
    }

    /// <summary>Death's Shadow (Valeera's passive Hero Power): a Shadow Reflection for this turn.</summary>
    public static void DeathsShadow(EffectContext ctx)
    {
        if (ctx.Game.AddToHand(ctx.Controller, Card(ctx, "ICC_827t")) is { } reflection)
        {
            reflection.ExpiresAtTurnEnd = true;
            reflection.ReflectsPlays = true;
        }
    }

    /// <summary>Megafin: fill your hand with random Murlocs.</summary>
    public static void Megafin(EffectContext ctx)
    {
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Race = Race.Murloc });
        while (pool.Count > 0 && !ctx.Controller.IsHandFull)
        {
            if (ctx.Game.AddToHand(ctx.Controller, ctx.Game.Rng.Pick(pool)) is null)
                break;
        }
    }

    /// <summary>Kalimos: choose one of four Elemental Invocations and cast it.</summary>
    public static void Kalimos(EffectContext ctx)
    {
        var options = new[] { "UNG_211a", "UNG_211b", "UNG_211c", "UNG_211d" }.Select(id => Card(ctx, id)).ToList();
        var pick = ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, options, ctx.Source));
        RunCardEffects(ctx, pick);
    }

    /// <summary>Clutchmother Zavas: when discarded, gets +2/+2 and returns to your hand.</summary>
    public static void ClutchmotherZavas(EffectContext ctx)
    {
        if (ctx.Source is not Card discarded)
            return;

        if (ctx.Game.AddToHand(discarded.Owner, discarded.Definition) is { } back)
            ctx.Game.BuffInHand(back, discarded.BuffAttack + 2, discarded.BuffHealth + 2);
    }

    private static readonly Dictionary<CardClass, string> BasicHeroPowers = new()
    {
        [CardClass.Druid] = "CS2_017",
        [CardClass.Hunter] = "DS1h_292",
        [CardClass.Mage] = "CS2_034",
        [CardClass.Paladin] = "CS2_101",
        [CardClass.Priest] = "CS1h_001",
        [CardClass.Rogue] = "CS2_083b",
        [CardClass.Shaman] = "CS2_049",
        [CardClass.Warrior] = "CS2_102",
    };

    /// <summary>Renounce Darkness: another class's Hero Power; Warlock cards in hand and deck become that class's, (1) cheaper.</summary>
    public static void RenounceDarkness(EffectContext ctx)
    {
        var game = ctx.Game;
        var player = ctx.Controller;
        var classes = BasicHeroPowers.Keys.OrderBy(c => c).ToList();
        var newClass = game.Rng.Pick(classes);
        if (game.Cards.TryGet(BasicHeroPowers[newClass], out var heroPower))
            game.ReplaceHeroPower(player, heroPower);

        var pool = game.RandomCardPool(new Filter { Class = newClass });
        if (pool.Count == 0)
            return;

        foreach (var card in player.Hand.Where(c => c.Definition.Class == CardClass.Warlock).ToList())
        {
            if (game.TransformInHand(card, game.Rng.Pick(pool)) is { } replaced)
                game.ChangeCost(replaced, -1);
        }

        foreach (var card in player.Deck.Where(c => c.Definition.Class == CardClass.Warlock).ToList())
        {
            game.RemoveFromDeck(card);
            game.ShuffleCardIntoDeck(player, game.Rng.Pick(pool)).CostChange = -1;
        }
    }

    /// <summary>Chittering Tunneler: Discover a spell, deal damage to your hero equal to its cost.</summary>
    public static void ChitteringTunneler(EffectContext ctx)
    {
        if (Discover(ctx, ClassPool(ctx, new Filter { Type = CardType.Spell })) is not { } spell)
            return;

        ctx.Game.AddToHand(ctx.Controller, spell);
        ctx.Game.DealDamage(ctx.Source, ctx.Controller.Hero, spell.Cost);
    }

    /// <summary>Azari, the Devourer: destroy your opponent's deck.</summary>
    public static void Azari(EffectContext ctx) =>
        ctx.Game.Mill(ctx.Controller.Opponent, ctx.Controller.Opponent.Deck.Count);

    /// <summary>Explore Un'Goro: replace your deck with copies of "Discover a card".</summary>
    public static void ExploreUngoro(EffectContext ctx)
    {
        var path = Card(ctx, "UNG_922t1");
        foreach (var card in ctx.Controller.Deck.ToList())
        {
            ctx.Game.RemoveFromDeck(card);
            ctx.Game.ShuffleIntoDeck(ctx.Controller, path);
        }
    }

    /// <summary>Unstable Evolution: the copy you get back lasts this turn only.</summary>
    public static void UnstableEvolution(EffectContext ctx)
    {
        if (ctx.Game.AddToHand(ctx.Controller, Card(ctx, "LOOT_504t")) is { } again)
            again.ExpiresAtTurnEnd = true;
    }

    #endregion
}
