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
        if (If is null || If.IsMet(context))
            Run(context);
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
    }
}

/// <summary>Named effect written in C#, for cards too unique for the data format.</summary>
public sealed class ScriptEffect : EffectSpec
{
    public required string Name { get; init; }

    private Action<EffectContext>? _script;

    protected override void Run(EffectContext context) =>
        (_script ?? throw new InvalidOperationException($"Script '{Name}' is not linked."))(context);

    internal override IEnumerable<string> Link(CardDatabase database, bool allowMissingCards)
    {
        if (!CardScripts.TryGet(Name, out _script))
            yield return $"unknown script '{Name}'";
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
            ["totemicCall"] = BuiltInScripts.TotemicCall,
            ["defile"] = BuiltInScripts.Defile,
            ["forbiddenRitual"] = BuiltInScripts.ForbiddenRitual,
            ["voidTerror"] = BuiltInScripts.VoidTerror,
            ["doom"] = BuiltInScripts.Doom,
            ["forbiddenAncient"] = BuiltInScripts.ForbiddenAncient,
            ["pilferedPower"] = BuiltInScripts.PilferedPower,
            ["spreadingPlague"] = BuiltInScripts.SpreadingPlague,
        };

    public static void Register(string name, Action<EffectContext> script) => Scripts[name] = script;

    public static bool TryGet(string name, out Action<EffectContext>? script) =>
        Scripts.TryGetValue(name, out script);
}

internal static class BuiltInScripts
{
    private static readonly string[] BasicTotems = { "CS2_050", "CS2_051", "NEW1_009", "CS2_052" };

    /// <summary>Repeat cap for Defile: a full board can't need more than 14 repeats.</summary>
    private const int MaxDefileRepeats = 15;

    /// <summary>
    /// Defile: deal 1 damage to all minions; repeat while that kills a minion.
    /// Deaths (and the deathrattles they cause) resolve between repeats.
    /// </summary>
    public static void Defile(EffectContext ctx)
    {
        var game = ctx.Game;
        var amount = 1 + (ctx.IsSpell ? ctx.Controller.SpellDamage : 0);

        for (var i = 0; i < MaxDefileRepeats && game.Phase == GamePhase.Playing; i++)
        {
            var before = game.Log.Count(e => e is Events.MinionDied);
            foreach (var minion in game.AllMinions.ToList())
                game.DealDamage(ctx.Source, minion, amount);

            game.Settle();
            if (game.Log.Count(e => e is Events.MinionDied) == before)
                break;
        }
    }

    /// <summary>Forbidden Ritual: spend all your mana, summon that many 1/1 Tentacles.</summary>
    public static void ForbiddenRitual(EffectContext ctx)
    {
        var mana = ctx.Controller.Mana;
        ctx.Controller.Mana = 0;
        var tentacle = ctx.Game.Cards.Get("OG_114a");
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

    /// <summary>Spreading Plague: summon a 1/5 Taunt Scarab; repeat while the opponent has more minions.</summary>
    public static void SpreadingPlague(EffectContext ctx)
    {
        var scarab = ctx.Game.Cards.Get("ICC_832t4");
        var me = ctx.Controller;
        do
        {
            if (ctx.Game.Summon(me, scarab) is null)
                return;
        } while (me.Opponent.Board.Count > me.Board.Count);
    }

    /// <summary>Shaman hero power: summon a random basic totem you don't already have.</summary>
    public static void TotemicCall(EffectContext ctx)
    {
        var onBoard = ctx.Controller.Board.Select(m => m.Definition.Id).ToHashSet();
        var options = BasicTotems
            .Where(id => !onBoard.Contains(id))
            .Select(id => ctx.Game.Cards.Get(id))
            .ToList();

        if (options.Count > 0)
            ctx.Game.Summon(ctx.Controller, ctx.Game.Rng.Pick(options));
    }
}
