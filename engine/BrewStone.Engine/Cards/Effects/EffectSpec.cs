using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// One step of a card's text: "deal 6 damage", "draw a card"...
/// Loaded from JSON, see the action names in <c>CardLoader</c>.
/// </summary>
public abstract class EffectSpec
{
    /// <summary>Optional condition: the step only happens if it holds.</summary>
    public Condition? If { get; init; }

    public void Execute(EffectContext context)
    {
        if (If is not null && !If.IsMet(context))
            return;

        // Changes made while this runs are remembered as coming from this card (enchantments).
        // Each step is its own phase: the events it raises resolve when it ends, before the next step.
        context.Game.EffectSources.Push(context);
        try
        {
            context.Game.Step(() => Run(context));
        }
        finally
        {
            context.Game.EffectSources.Pop();
        }
    }

    protected abstract void Run(EffectContext context);

    /// <summary>Selectors this effect uses, for validation.</summary>
    internal virtual IEnumerable<Selector> UsedSelectors => Enumerable.Empty<Selector>();

    /// <summary>
    /// Checks references to other cards and scripts. Returns error messages.
    /// With <paramref name="allowMissingCards"/>, unknown card ids are fine (they will come with card data).
    /// </summary>
    internal virtual IEnumerable<string> Link(CardDatabase database, bool allowMissingCards) => Enumerable.Empty<string>();
}

/// <summary>
/// An effect that refers to another card by id (summon, add to hand, equip).
/// The id is checked when cards are loaded and looked up in the game's database
/// when the effect runs, so tokens get the stats of the build being played.
/// </summary>
public abstract class CardReferenceEffect : EffectSpec
{
    public required string CardId { get; init; }

    protected virtual CardType? ExpectedType => null;

    protected CardDefinition Card(EffectContext context) => context.Game.Cards.Get(CardId);

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!database.TryGet(CardId, out var card))
        {
            if (!allowMissingCards)
                yield return $"unknown card '{CardId}'";
        }
        else if (ExpectedType is { } type && card.Type != type)
            yield return $"card '{CardId}' must be a {type}, but it is a {card.Type}";
        else if (!allowMissingCards && database.HasCardData && card.IsAwaitingData)
            yield return $"card '{CardId}' has no card data";
    }
}

/// <summary>Named effect written in C#, for cards too unique for the data format.</summary>
public sealed class ScriptEffect : EffectSpec
{
    public required string Name { get; init; }

    /// <summary>"to": "target" — the script uses the chosen target.</summary>
    public bool UsesTarget { get; init; }

    /// <summary>"cards": card ids the script uses (its tokens or options), so they live in data, not in C#.</summary>
    public IReadOnlyList<string> Cards { get; init; } = Array.Empty<string>();

    /// <summary>"groups": names of card groups the script uses (Kazakus's ingredients).</summary>
    public IReadOnlyList<string> Groups { get; init; } = Array.Empty<string>();

    internal override IEnumerable<Selector> UsedSelectors => UsesTarget ? new[] { Selector.Target } : Array.Empty<Selector>();

    private Action<EffectContext>? _script;

    /// <summary>Links an argument-free built-in used by a dynamically attached trigger.</summary>
    internal static ScriptEffect Runtime(string name)
    {
        if (!CardScripts.TryGet(name, out var script) || CardScripts.Needs(name) != (0, 0))
            throw new InvalidOperationException($"Runtime script '{name}' must be registered and take no arguments.");
        return new ScriptEffect { Name = name, _script = script };
    }

    protected override void Run(EffectContext context) =>
        (_script ?? throw new InvalidOperationException($"Script '{Name}' is not linked."))(
            context with { ScriptCards = Cards, ScriptGroups = Groups });

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!CardScripts.TryGet(Name, out _script))
            yield return $"unknown script '{Name}'";

        var (cards, groups) = CardScripts.Needs(Name);
        if (Cards.Count != cards)
            yield return cards == 0
                ? $"script '{Name}' takes no 'cards'"
                : $"script '{Name}' needs {cards} card ids in 'cards', got {Cards.Count}";
        if (Groups.Count != groups)
            yield return groups == 0
                ? $"script '{Name}' takes no 'groups'"
                : $"script '{Name}' needs {groups} group names in 'groups', got {Groups.Count}";

        foreach (var id in Cards)
        {
            if (!allowMissingCards && !database.TryGet(id, out _))
                yield return $"unknown card '{id}'";
        }

        foreach (var group in Groups)
        {
            if (!database.HasGroup(group))
                yield return $"unknown card group '{group}'";
        }
    }
}

/// <summary>
/// Registry of C# scripts that cards can call with {"do": "script", "name": "..."}.
/// Register custom scripts before loading the cards that use them.
/// </summary>
public static class CardScripts
{
    private static readonly Dictionary<string, Action<EffectContext>> Scripts =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["untamedBeastmaster"] = ctx =>
            {
                if (ctx.EventSubject is Card card && ctx.Controller.Hand.Contains(card))
                    ctx.Game.BuffInHand(card, 2, 2);
            },
            ["akali"] = ctx =>
            {
                var drawn = ctx.Game.DrawMatching(ctx.Controller, new Filter { Type = CardType.Minion, Keywords = Keyword.Rush });
                if (drawn is not null)
                    ctx.Game.BuffInHand(drawn, 5, 5);
            },
            ["totemicCall"] = BuiltInScripts.TotemicCall,
            ["defile"] = BuiltInScripts.Defile,
            ["forbiddenRitual"] = BuiltInScripts.ForbiddenRitual,
            ["voidTerror"] = BuiltInScripts.VoidTerror,
            ["doom"] = BuiltInScripts.Doom,
            ["forbiddenAncient"] = BuiltInScripts.ForbiddenAncient,
            ["pilferedPower"] = BuiltInScripts.PilferedPower,
            ["spreadingPlague"] = BuiltInScripts.SpreadingPlague,
            ["divineFavor"] = BuiltInScripts.DivineFavor,
            ["holyWrath"] = BuiltInScripts.HolyWrath,
            ["forbiddenHealing"] = BuiltInScripts.ForbiddenHealing,
            ["fourHorsemen"] = BuiltInScripts.FourHorsemen,
            ["copyStats"] = BuiltInScripts.CopyStats,
            ["phantomFreebooter"] = BuiltInScripts.PhantomFreebooter,
            ["harrisonJones"] = BuiltInScripts.HarrisonJones,
            ["barnes"] = BuiltInScripts.Barnes,
            ["hemet"] = BuiltInScripts.Hemet,
            ["skulkingGeist"] = BuiltInScripts.SkulkingGeist,
            ["spitefulSummoner"] = BuiltInScripts.SpitefulSummoner,
            ["wrathion"] = BuiltInScripts.Wrathion,
            ["bloodKnight"] = BuiltInScripts.BloodKnight,
            ["alexstrasza"] = BuiltInScripts.Alexstrasza,
            ["corpsetaker"] = BuiltInScripts.Corpsetaker,
            ["innerFire"] = BuiltInScripts.InnerFire,
            ["shadowform"] = BuiltInScripts.Shadowform,
            ["heraldVolazj"] = BuiltInScripts.HeraldVolazj,
            ["psychicScream"] = BuiltInScripts.PsychicScream,
            ["benedictus"] = BuiltInScripts.Benedictus,
            ["forbiddenShaping"] = BuiltInScripts.ForbiddenShaping,
            ["breathOfSindragosa"] = BuiltInScripts.BreathOfSindragosa,
            ["explosiveRunes"] = BuiltInScripts.ExplosiveRunes,
            ["manicSoulcaster"] = BuiltInScripts.ManicSoulcaster,
            ["simulacrum"] = BuiltInScripts.Simulacrum,
            ["dragonsFury"] = BuiltInScripts.DragonsFury,
            ["glacialMysteries"] = BuiltInScripts.GlacialMysteries,
            ["alanna"] = BuiltInScripts.Alanna,
            ["forbiddenFlame"] = BuiltInScripts.ForbiddenFlame,
            ["tracking"] = BuiltInScripts.Tracking,
            ["putricide"] = BuiltInScripts.Putricide,
            ["knuckles"] = BuiltInScripts.Knuckles,
            ["seepingOozeling"] = BuiltInScripts.SeepingOozeling,
            ["crushingWalls"] = BuiltInScripts.CrushingWalls,
            ["kingsbane"] = BuiltInScripts.Kingsbane,
            ["doomerang"] = BuiltInScripts.Doomerang,
            ["rollTheBones"] = BuiltInScripts.RollTheBones,
            ["betrayal"] = BuiltInScripts.Betrayal,
            ["mimicPod"] = BuiltInScripts.MimicPod,
            ["thistleTea"] = BuiltInScripts.ThistleTea,
            ["koboldIllusionist"] = BuiltInScripts.KoboldIllusionist,
            ["bladeFlurry"] = BuiltInScripts.BladeFlurry,
            ["etherealPeddler"] = BuiltInScripts.EtherealPeddler,
            ["koboldHermit"] = BuiltInScripts.KoboldHermit,
            ["farSight"] = BuiltInScripts.FarSight,
            ["healingRain"] = BuiltInScripts.HealingRain,
            ["battleRage"] = BuiltInScripts.BattleRage,
            ["deadMansHand"] = BuiltInScripts.DeadMansHand,
            ["hobart"] = BuiltInScripts.Hobart,
            ["recklessFlurry"] = BuiltInScripts.RecklessFlurry,
            ["brawl"] = BuiltInScripts.Brawl,
            ["malkorok"] = BuiltInScripts.Malkorok,
            ["geosculptorYip"] = BuiltInScripts.GeosculptorYip,
        };

    static CardScripts()
    {
        foreach (var (name, script) in BuiltInScripts.Rare.Concat(BuiltInScripts.Witchwood).Concat(BuiltInScripts.WitchwoodFinal)
                     .Concat(BuiltInScripts.Boomsday).Concat(BuiltInScripts.BoomsdayCompletion)
                     .Concat(BuiltInScripts.Rastakhan))
            Scripts[name] = script;
    }

    public static void Register(string name, Action<EffectContext> script) => Scripts[name] = script;

    public static bool TryGet(string name, out Action<EffectContext>? script) =>
        Scripts.TryGetValue(name, out script);

    /// <summary>
    /// How many card ids ("cards") and card groups ("groups") a built-in script takes from its
    /// data: its tokens and options, in the order its summary describes.
    /// </summary>
    private static readonly Dictionary<string, (int Cards, int Groups)> ScriptNeeds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["weaponsProject"] = (1, 0),
            ["halazzi"] = (1, 0),
            ["spiritOfTheTiger"] = (1, 0),
            ["worgenFlip"] = (1, 0),
            ["totemicCall"] = (4, 0),
            ["koboldHermit"] = (4, 0),
            ["forbiddenRitual"] = (1, 0),
            ["spreadingPlague"] = (1, 0),
            ["fourHorsemen"] = (4, 0),
            ["shadowform"] = (2, 0),
            ["alanna"] = (1, 0),
            ["putricide"] = (9, 0),
            ["kazakus"] = (6, 3),
            ["voraxx"] = (1, 0),
            ["ancientOne"] = (1, 0),
            ["branchingPaths"] = (3, 0),
            ["livingMana"] = (1, 0),
            ["buildABeast"] = (1, 0),
            ["deathsShadow"] = (1, 0),
            ["kalimos"] = (4, 0),
            ["exploreUngoro"] = (1, 0),
            ["unstableEvolution"] = (1, 0),
            ["tinkmaster"] = (2, 0),
        };

    /// <summary>What a script takes from its data; custom scripts take nothing unless registered with it.</summary>
    public static (int Cards, int Groups) Needs(string name) =>
        ScriptNeeds.TryGetValue(name, out var needs) ? needs : (0, 0);

    /// <summary>Registers a script that takes card ids and groups from its data.</summary>
    public static void Register(string name, Action<EffectContext> script, int cards, int groups = 0)
    {
        Register(name, script);
        ScriptNeeds[name] = (cards, groups);
    }
}

internal static partial class BuiltInScripts
{
    /// <summary>Repeat cap for Defile: a full board can't need more than 14 repeats.</summary>
    private const int MaxDefileRepeats = 15;

    /// <summary>
    /// Defile: deal 1 damage to all minions; repeat while that kills a minion.
    /// Deaths (and the deathrattles they cause) resolve between repeats.
    /// </summary>
    public static void Defile(EffectContext ctx)
    {
        var game = ctx.Game;
        var amount = 1 + (ctx.IsSpell ? ctx.SpellDamage : 0);

        for (var i = 0; i < MaxDefileRepeats && game.Phase == GamePhase.Playing; i++)
        {
            var before = game.Log.Count(e => e is Events.MinionDied);
            foreach (var minion in game.AllMinions.ToList())
                game.DealDamage(ctx.Source, minion, amount);

            game.ForcedDeathPhase();
            if (game.Log.Count(e => e is Events.MinionDied) == before)
                break;
        }
    }

    /// <summary>Forbidden Ritual: spend all your mana, summon that many 1/1 Tentacles. Cards: the Tentacle.</summary>
    public static void ForbiddenRitual(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        var tentacle = ctx.ScriptCard(0);
        for (var i = 0; i < mana; i++)
            ctx.Game.Summon(ctx.Controller, tentacle);
    }

    /// <summary>Void Terror: destroy the minions next to it and gain their Attack and Health.</summary>
    public static void VoidTerror(EffectContext ctx)
    {
        if (ctx.Source is not Minion self)
            return;

        var neighbours = Selectors.Resolve(Selector.Adjacent, ctx).OfType<Minion>().ToList();
        var attack = neighbours.Sum(m => m.Attack);
        var health = neighbours.Sum(m => m.Health);
        foreach (var minion in neighbours)
            ctx.Game.Destroy(minion);
        ctx.Game.Buff(self, attack, health);
    }

    /// <summary>DOOM!: destroy all minions, draw a card for each.</summary>
    public static void Doom(EffectContext ctx)
    {
        var count = ctx.Game.AllMinions.Count(m => !m.IsMortallyWounded);
        foreach (var minion in ctx.Game.AllMinions)
            ctx.Game.Destroy(minion);
        for (var i = 0; i < count; i++)
            ctx.Game.DrawCard(ctx.Controller);
    }

    /// <summary>Forbidden Ancient: spend all your mana, gain +1/+1 for each.</summary>
    public static void ForbiddenAncient(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        if (ctx.Source is Minion self && mana > 0)
            ctx.Game.Buff(self, mana, mana);
    }

    /// <summary>Pilfered Power: an empty mana crystal for each friendly minion.</summary>
    public static void PilferedPower(EffectContext ctx) =>
        ctx.Game.GainManaCrystals(ctx.Controller, ctx.Controller.Board.Count, empty: true);

    /// <summary>Spreading Plague: summon a 1/5 Taunt Scarab; repeat while the opponent has more minions. Cards: the Scarab.</summary>
    public static void SpreadingPlague(EffectContext ctx)
    {
        var scarab = ctx.ScriptCard(0);
        var me = ctx.Controller;
        do
        {
            if (ctx.Game.Summon(me, scarab) is null)
                return;
        } while (me.Opponent.Board.Count > me.Board.Count);
    }

    /// <summary>Divine Favor: draw until you have as many cards as your opponent.</summary>
    public static void DivineFavor(EffectContext ctx)
    {
        var me = ctx.Controller;
        while (me.Hand.Count < me.Opponent.Hand.Count && me.Deck.Count > 0 && !me.IsHandFull)
            ctx.Game.DrawCard(me);
    }

    /// <summary>Holy Wrath: draw a card and deal damage equal to its cost.</summary>
    public static void HolyWrath(EffectContext ctx)
    {
        var drawn = ctx.Game.DrawCard(ctx.Controller);
        if (drawn is not null && ctx.Target is { } target)
            ctx.Game.DealDamage(ctx.Source, target, drawn.Cost);
    }

    /// <summary>Forbidden Healing: spend all your mana, restore twice that much health.</summary>
    public static void ForbiddenHealing(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        if (ctx.Target is { } target && mana > 0)
            ctx.Game.Heal(ctx.Source, target, mana * 2);
    }

    /// <summary>
    /// The Four Horsemen: summon a Horseman you don't have; with all four, destroy the enemy hero.
    /// Cards: the four Horsemen.
    /// </summary>
    public static void FourHorsemen(EffectContext ctx)
    {
        var me = ctx.Controller;
        var horsemen = ctx.ScriptCards;
        var missing = horsemen.Where(id => me.Board.All(m => m.Definition.Id != id)).ToList();
        if (missing.Count > 0)
            ctx.Game.Summon(me, ctx.Game.Cards.Get(ctx.Game.Rng.Pick(missing)));

        if (horsemen.All(id => me.Board.Any(m => m.Definition.Id == id)))
            ctx.Game.Destroy(me.Opponent.Hero);
    }

    /// <summary>Faceless Shambler: copy the chosen friendly minion's Attack and Health.</summary>
    public static void CopyStats(EffectContext ctx)
    {
        if (ctx.Source is Minion self && ctx.Target is { } target)
            ctx.Game.SetStats(self, target.Attack, target.Health);
    }

    /// <summary>Phantom Freebooter: gain stats equal to your weapon's.</summary>
    public static void PhantomFreebooter(EffectContext ctx)
    {
        if (ctx.Source is Minion self && ctx.Controller.Weapon is { } weapon)
            ctx.Game.Buff(self, weapon.Attack, weapon.Durability);
    }

    /// <summary>Harrison Jones: destroy the enemy weapon, draw cards equal to its durability.</summary>
    public static void HarrisonJones(EffectContext ctx)
    {
        if (ctx.Controller.Opponent.Weapon is not { } weapon)
            return;

        var durability = weapon.Durability;
        ctx.Game.DestroyWeapon(ctx.Controller.Opponent);
        for (var i = 0; i < durability; i++)
            ctx.Game.DrawCard(ctx.Controller);
    }

    /// <summary>Barnes: summon a 1/1 copy of a random minion in your deck.</summary>
    public static void Barnes(EffectContext ctx)
    {
        var minions = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;

        var position = ctx.Source is Minion self ? ctx.Controller.Board.IndexOf(self) + 1 : (int?)null;
        if (ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(minions).Definition, position) is { } copy)
            ctx.Game.SetStats(copy, 1, 1);
    }

    /// <summary>Hemet, Jungle Hunter: destroy all cards in your deck that cost (3) or less.</summary>
    public static void Hemet(EffectContext ctx) =>
        ctx.Controller.Deck.RemoveAll(c => c.Definition.Cost <= 3);

    /// <summary>Skulking Geist: destroy all 1-cost spells in both hands and decks.</summary>
    public static void SkulkingGeist(EffectContext ctx)
    {
        foreach (var player in ctx.Game.Players)
        {
            foreach (var card in player.Hand.Concat(player.Deck)
                         .Where(c => c.Definition.Type == CardType.Spell && c.Definition.Cost == 1).ToList())
                ctx.Game.DestroyCardInHandOrDeck(card);
        }
    }

    /// <summary>Spiteful Summoner: reveal a spell from your deck, summon a random minion with the same cost.</summary>
    public static void SpitefulSummoner(EffectContext ctx)
    {
        var spells = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Spell).ToList();
        if (spells.Count == 0)
            return;

        var revealed = ctx.Game.Rng.Pick(spells);
        ctx.Game.RevealCard(revealed);
        var cost = revealed.Definition.Cost;
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = cost });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    /// <summary>Wrathion: draw cards until you draw one that isn't a Dragon.</summary>
    public static void Wrathion(EffectContext ctx)
    {
        for (var i = 0; i < Player.MaxHandSize + 30; i++)
        {
            var card = ctx.Game.DrawCard(ctx.Controller);
            if (card is null || card.Definition.Race != Race.Dragon)
                return;
        }
    }

    /// <summary>Blood Knight: all minions lose Divine Shield; +3/+3 for each.</summary>
    public static void BloodKnight(EffectContext ctx)
    {
        var shielded = ctx.Game.AllMinions.Where(m => m != ctx.Source && m.HasKeyword(Keyword.DivineShield)).ToList();
        foreach (var minion in shielded)
            ctx.Game.RemoveKeywords(minion, Keyword.DivineShield);
        if (ctx.Source is Minion self && shielded.Count > 0)
            ctx.Game.Buff(self, 3 * shielded.Count, 3 * shielded.Count);
    }

    /// <summary>Alexstrasza: set a hero's remaining health to 15.</summary>
    public static void Alexstrasza(EffectContext ctx)
    {
        if (ctx.Target is Hero hero)
            hero.Damage = Math.Max(0, hero.MaxHealth - 15);
    }

    /// <summary>Corpsetaker: gain Taunt, Divine Shield, Lifesteal, Windfury if your deck has a minion with it.</summary>
    public static void Corpsetaker(EffectContext ctx)
    {
        if (ctx.Source is not Minion self)
            return;

        foreach (var keyword in new[] { Keyword.Taunt, Keyword.DivineShield, Keyword.Lifesteal, Keyword.Windfury })
        {
            if (ctx.Controller.Deck.Any(c => c.Definition.Type == CardType.Minion && c.Definition.HasKeyword(keyword)))
                ctx.Game.GiveKeywords(self, keyword);
        }
    }

    /// <summary>Inner Fire: a minion's Attack becomes equal to its Health.</summary>
    public static void InnerFire(EffectContext ctx)
    {
        if (ctx.Target is { } target)
            ctx.Game.SetStats(target, target.Health, null);
    }

    /// <summary>
    /// Shadowform: your hero power becomes Mind Spike, or Mind Shatter if it already is.
    /// Cards: Mind Spike, Mind Shatter.
    /// </summary>
    public static void Shadowform(EffectContext ctx)
    {
        var (spike, shatter) = (ctx.ScriptCards[0], ctx.ScriptCards[1]);
        var current = ctx.Controller.HeroPower.Id;
        if (current == shatter)
            return;
        var next = current == spike ? shatter : spike;
        ctx.Game.ReplaceHeroPower(ctx.Controller, ctx.Game.Cards.Get(next));
    }

    /// <summary>Herald Volazj: summon a 1/1 copy of each of your other minions.</summary>
    public static void HeraldVolazj(EffectContext ctx)
    {
        foreach (var minion in ctx.Controller.Board.Where(m => m != ctx.Source).ToList())
        {
            if (ctx.Game.Summon(ctx.Controller, minion.Definition) is { } copy)
                ctx.Game.SetStats(copy, 1, 1);
        }
    }

    /// <summary>Psychic Scream: shuffle all minions into your opponent's deck.</summary>
    public static void PsychicScream(EffectContext ctx)
    {
        var opponent = ctx.Controller.Opponent;
        foreach (var minion in ctx.Game.AllMinions.ToList())
        {
            ctx.Game.RemoveFromBoard(minion);
            ctx.Game.ShuffleIntoDeck(opponent, minion.Definition);
        }
    }

    /// <summary>Archbishop Benedictus: shuffle a copy of your opponent's deck into yours.</summary>
    public static void Benedictus(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Opponent.Deck.ToList())
            ctx.Game.ShuffleCardCopyIntoDeck(ctx.Controller, card);
    }

    /// <summary>Forbidden Shaping: spend all your mana, summon a random minion that costs that much.</summary>
    public static void ForbiddenShaping(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = mana });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    /// <summary>Breath of Sindragosa: 2 damage to a random enemy minion and Freeze it.</summary>
    public static void BreathOfSindragosa(EffectContext ctx)
    {
        var enemies = ctx.Controller.Opponent.Board.Where(m => !m.IsMortallyWounded).ToList();
        if (enemies.Count == 0)
            return;

        var target = ctx.Game.Rng.Pick(enemies);
        ctx.Game.DealDamage(ctx.Source, target, 2 + ctx.SpellDamage);
        ctx.Game.Freeze(target);
    }

    /// <summary>Explosive Runes: 6 damage to the minion just played, the rest to its hero.</summary>
    public static void ExplosiveRunes(EffectContext ctx)
    {
        if (ctx.EventSubject is not Minion minion)
            return;

        var damage = 6 + ctx.SpellDamage;
        var toMinion = Math.Min(damage, Math.Max(0, minion.Health));
        ctx.Game.DealDamage(ctx.Source, minion, damage);
        if (damage > toMinion)
            ctx.Game.DealDamage(ctx.Source, minion.Controller.Hero, damage - toMinion);
    }

    /// <summary>Manic Soulcaster: shuffle a copy of the chosen friendly minion into your deck.</summary>
    public static void ManicSoulcaster(EffectContext ctx)
    {
        if (ctx.Target is Minion target)
            ctx.Game.ShuffleIntoDeck(ctx.Controller, target.Definition);
    }

    /// <summary>Simulacrum: copy the lowest-cost minion in your hand.</summary>
    public static void Simulacrum(EffectContext ctx)
    {
        var minions = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;

        var lowest = minions.Min(c => ctx.Game.GetCost(c));
        var pick = ctx.Game.Rng.Pick(minions.Where(c => ctx.Game.GetCost(c) == lowest).ToList());
        ctx.Game.AddToHand(ctx.Controller, pick.Definition);
    }

    /// <summary>Dragon's Fury: reveal a spell from your deck, deal its cost as damage to all minions.</summary>
    public static void DragonsFury(EffectContext ctx)
    {
        var spells = ctx.Controller.Deck.Where(c => c.Definition.Type == CardType.Spell).ToList();
        if (spells.Count == 0)
            return;

        var damage = ctx.Game.Rng.Pick(spells).Definition.Cost + ctx.SpellDamage;
        foreach (var minion in ctx.Game.AllMinions.ToList())
            ctx.Game.DealDamage(ctx.Source, minion, damage);
    }

    /// <summary>Glacial Mysteries: put one of each Secret from your deck into play.</summary>
    public static void GlacialMysteries(EffectContext ctx)
    {
        var me = ctx.Controller;
        foreach (var secret in me.Deck.Where(c => c.Definition.HasKeyword(Keyword.Secret)).ToList())
        {
            if (me.Secrets.Count >= Player.MaxSecrets || me.Secrets.Any(s => s.Definition.Id == secret.Definition.Id))
                continue;
            ctx.Game.PutSecretFromDeck(secret);
        }
    }

    /// <summary>Dragoncaller Alanna: a 5/5 Dragon for each spell you cast this game that cost (5) or more. Cards: the Dragon.</summary>
    public static void Alanna(EffectContext ctx)
    {
        var count = ctx.Controller.SpellsCast.Count(s => s.Cost >= 5);
        var dragon = ctx.ScriptCard(0);
        for (var i = 0; i < count; i++)
            ctx.Game.Summon(ctx.Controller, dragon);
    }

    /// <summary>Forbidden Flame: spend all your mana, deal that much damage to a minion.</summary>
    public static void ForbiddenFlame(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        if (ctx.Target is { } target && mana > 0)
            ctx.Game.DealDamage(ctx.Source, target, mana + ctx.SpellDamage);
    }

    /// <summary>Tracking: look at the top 3 cards of your deck, draw one and discard the others.</summary>
    public static void Tracking(EffectContext ctx)
    {
        var me = ctx.Controller;
        var top = me.Deck.Take(3).ToList();
        if (top.Count == 0)
            return;

        var chosen = ctx.Game.Choose(me, new ChoiceRequest(ChoiceKind.Discover, top.Select(c => c.Definition).ToList(), ctx.Source));
        var card = top.First(c => c.Definition == chosen);
        foreach (var other in top.Where(c => c != card))
            me.Deck.Remove(other);
        ctx.Game.DrawSpecific(me, card);
    }

    /// <summary>Professor Putricide: put a random Hunter Secret you don't have into play. Cards: the Hunter Secrets.</summary>
    public static void Putricide(EffectContext ctx)
    {
        var me = ctx.Controller;
        var options = ctx.ScriptCardList()
            .Where(c => me.Secrets.All(s => s.Definition.Id != c.Id))
            .Where(c => c.IsImplemented)
            .ToList();
        if (options.Count > 0)
            ctx.Game.PutSecret(me, ctx.Game.Rng.Pick(options));
    }

    /// <summary>Knuckles: after attacking a minion, also hit the enemy hero.</summary>
    public static void Knuckles(EffectContext ctx)
    {
        if (ctx.Source is Minion self && ctx.Game.CurrentAttack is { Defender: Minion } && !self.IsMortallyWounded)
            ctx.Game.DealDamage(self, ctx.Controller.Opponent.Hero, self.Attack);
    }

    /// <summary>Seeping Oozeling: gain the Deathrattle of a random minion in your deck.</summary>
    public static void SeepingOozeling(EffectContext ctx)
    {
        var withDeathrattle = ctx.Controller.Deck.Where(c => c.Definition.Deathrattle.Count > 0).ToList();
        if (ctx.Source is Minion self && withDeathrattle.Count > 0)
        {
            var donor = ctx.Game.Rng.Pick(withDeathrattle).Definition;
            ctx.Game.GiveDeathrattle(self, donor.Deathrattle, donor);
        }
    }

    /// <summary>Crushing Walls: destroy your opponent's left- and right-most minions.</summary>
    public static void CrushingWalls(EffectContext ctx)
    {
        var board = ctx.Controller.Opponent.Board;
        if (board.Count == 0)
            return;
        ctx.Game.Destroy(board[0]);
        ctx.Game.Destroy(board[^1]);
    }

    /// <summary>Kingsbane: shuffle this weapon into your deck, keeping its attack bonuses and keywords.</summary>
    public static void Kingsbane(EffectContext ctx)
    {
        if (ctx.Source is not Weapon weapon)
            return;

        var card = ctx.Game.ShuffleCardIntoDeck(ctx.Controller, weapon.Definition);
        KeepEnchantments(weapon, card);
    }

    /// <summary>A weapon that "always keeps enchantments" passes its bonuses to the card it becomes (Kingsbane).</summary>
    internal static void KeepEnchantments(Weapon weapon, Card? card)
    {
        if (card is null)
            return;
        card.BuffAttack = weapon.BaseAttack - weapon.Definition.Attack;
        card.ExtraKeywords = weapon.ExtraKeywords;
        card.TemporaryWeaponKeywords = weapon.TemporaryWeaponKeywords;
        card.Enchantments.AddRange(weapon.Enchantments.Select(e => e.Copy()));
    }

    /// <summary>Doomerang: your weapon hits a minion, then returns to your hand.</summary>
    public static void Doomerang(EffectContext ctx)
    {
        if (ctx.Controller.Weapon is not { } weapon || ctx.Target is not { } target)
            return;

        ctx.Game.DealDamage(weapon, target, weapon.Attack);
        var definition = weapon.Definition;
        ctx.Game.RemoveWeapon(ctx.Controller);
        var card = ctx.Game.AddToHand(ctx.Controller, definition);
        if (definition.KeepsEnchantments)
            KeepEnchantments(weapon, card);
    }

    /// <summary>Roll the Bones: draw a card; if it has Deathrattle, do it again.</summary>
    public static void RollTheBones(EffectContext ctx)
    {
        for (var i = 0; i < 40; i++)
        {
            var card = ctx.Game.DrawCard(ctx.Controller);
            if (card is null || card.Definition.Deathrattle.Count == 0)
                return;
        }
    }

    /// <summary>Betrayal: an enemy minion deals its damage to the minions next to it.</summary>
    public static void Betrayal(EffectContext ctx)
    {
        if (ctx.Target is not Minion traitor)
            return;

        foreach (var neighbour in Selectors.Resolve(Selector.AdjacentToTarget, ctx).ToList())
            ctx.Game.DealDamage(traitor, neighbour, traitor.Attack);
    }

    /// <summary>Mimic Pod: draw a card and add a copy of it.</summary>
    public static void MimicPod(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is { } card)
            ctx.Game.AddToHand(ctx.Controller, card.Definition);
    }

    /// <summary>Thistle Tea: draw a card and add 2 copies of it.</summary>
    public static void ThistleTea(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is not { } card)
            return;
        ctx.Game.AddToHand(ctx.Controller, card.Definition);
        ctx.Game.AddToHand(ctx.Controller, card.Definition);
    }

    /// <summary>Kobold Illusionist: summon a 1/1 copy of a minion from your hand.</summary>
    public static void KoboldIllusionist(EffectContext ctx)
    {
        var minions = ctx.Controller.Hand.Where(c => c.Definition.Type == CardType.Minion).ToList();
        if (minions.Count == 0)
            return;
        if (ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(minions).Definition, ctx.Position) is { } copy)
            ctx.Game.SetStats(copy, 1, 1);
    }

    /// <summary>Blade Flurry: destroy your weapon and deal its damage to all enemy minions.</summary>
    public static void BladeFlurry(EffectContext ctx)
    {
        if (ctx.Controller.Weapon is not { } weapon)
            return;

        var damage = weapon.Attack + ctx.SpellDamage;
        ctx.Game.DestroyWeapon(ctx.Controller);
        foreach (var minion in ctx.Controller.Opponent.Board.ToList())
            ctx.Game.DealDamage(ctx.Source, minion, damage);
    }

    /// <summary>Ethereal Peddler: your cards from other classes (not Rogue) cost (2) less.</summary>
    public static void EtherealPeddler(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Hand.Where(c => c.Definition.Class is not (CardClass.Neutral or CardClass.Rogue)))
            ctx.Game.ChangeCost(card, -2);
    }

    /// <summary>Kobold Hermit: choose a basic Totem and summon it. Cards: the basic Totems.</summary>
    public static void KoboldHermit(EffectContext ctx)
    {
        var totems = ctx.ScriptCardList();
        if (totems.Count == 0)
            return;

        var chosen = ctx.Game.Choose(ctx.Controller, new ChoiceRequest(ChoiceKind.Discover, totems, ctx.Source));
        ctx.Game.Summon(ctx.Controller, chosen);
    }

    /// <summary>Far Sight: draw a card; it costs (3) less.</summary>
    public static void FarSight(EffectContext ctx)
    {
        if (ctx.Game.DrawCard(ctx.Controller) is { } card && ctx.Controller.Hand.Contains(card))
            ctx.Game.ChangeCost(card, -3);
    }

    /// <summary>Healing Rain: restore 12 health split randomly among your characters.</summary>
    public static void HealingRain(EffectContext ctx)
    {
        for (var i = 0; i < 12; i++)
        {
            var damaged = ctx.Controller.Characters.Where(c => c.IsDamaged).ToList();
            if (damaged.Count == 0)
                return;
            ctx.Game.Heal(ctx.Source, ctx.Game.Rng.Pick(damaged), 1);
        }
    }

    /// <summary>Battle Rage: draw a card for each damaged friendly character.</summary>
    public static void BattleRage(EffectContext ctx)
    {
        var count = ctx.Controller.Characters.Count(c => c.IsDamaged);
        for (var i = 0; i < count; i++)
            ctx.Game.DrawCard(ctx.Controller);
    }

    /// <summary>Dead Man's Hand: shuffle a copy of your hand into your deck.</summary>
    public static void DeadMansHand(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Hand.ToList())
            ctx.Game.ShuffleIntoDeck(ctx.Controller, card.Definition);
    }

    /// <summary>Hobart Grapplehammer: weapons in your hand and deck get +1 Attack.</summary>
    public static void Hobart(EffectContext ctx)
    {
        foreach (var card in ctx.Controller.Hand.Concat(ctx.Controller.Deck).Where(c => c.Definition.Type == CardType.Weapon).ToList())
            ctx.Game.BuffInHand(card, 1, 0);
    }

    /// <summary>Reckless Flurry: spend all your armor, deal that much damage to all minions.</summary>
    public static void RecklessFlurry(EffectContext ctx)
    {
        var armor = ctx.Controller.Hero.Armor;
        ctx.Controller.Hero.Armor = 0;
        if (armor <= 0)
            return;
        foreach (var minion in ctx.Game.AllMinions.ToList())
            ctx.Game.DealDamage(ctx.Source, minion, armor + ctx.SpellDamage);
    }

    /// <summary>Brawl: destroy all minions except one, chosen randomly.</summary>
    public static void Brawl(EffectContext ctx)
    {
        var minions = ctx.Game.AllMinions.Where(m => !m.IsMortallyWounded).ToList();
        if (minions.Count < 2)
            return;
        var survivor = ctx.Game.Rng.Pick(minions);
        foreach (var minion in minions.Where(m => m != survivor))
            ctx.Game.Destroy(minion);
    }

    /// <summary>Malkorok: equip a random weapon.</summary>
    public static void Malkorok(EffectContext ctx)
    {
        var weapons = ctx.Game.RandomCardPool(new Filter { Type = CardType.Weapon });
        if (weapons.Count > 0)
            ctx.Game.EquipWeapon(ctx.Controller, ctx.Game.Rng.Pick(weapons));
    }

    /// <summary>Geosculptor Yip: summon a random minion that costs as much as your armor (up to 10).</summary>
    public static void GeosculptorYip(EffectContext ctx)
    {
        var cost = Math.Min(10, ctx.Controller.Hero.Armor);
        var pool = ctx.Game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = cost });
        if (pool.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(pool));
    }

    /// <summary>Shaman hero power: summon a random basic totem you don't already have. Cards: the basic Totems.</summary>
    public static void TotemicCall(EffectContext ctx)
    {
        var onBoard = ctx.Controller.Board.Select(m => m.Definition.Id).ToHashSet();
        var options = ctx.ScriptCardList()
            .Where(card => !onBoard.Contains(card.Id))
            .ToList();

        if (options.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(options));
    }
}
