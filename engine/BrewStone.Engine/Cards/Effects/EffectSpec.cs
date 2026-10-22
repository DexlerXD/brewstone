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

    /// <summary>Resolves references to other cards. Returns error messages.</summary>
    internal virtual IEnumerable<string> Link(CardDatabase database) => Enumerable.Empty<string>();
}

/// <summary>A yes/no question about the game state, used by <see cref="EffectSpec.If"/>.</summary>
public abstract class Condition
{
    public abstract bool IsMet(EffectContext context);

    internal virtual bool UsesTarget => false;
}

public sealed class TargetDiedCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Target is { IsMortallyWounded: true };

    internal override bool UsesTarget => true;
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

    internal override IEnumerable<string> Link(CardDatabase database)
    {
        if (!database.TryGet(CardId, out var card))
            yield return $"unknown card '{CardId}'";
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

    internal override IEnumerable<string> Link(CardDatabase database)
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
        };

    public static void Register(string name, Action<EffectContext> script) => Scripts[name] = script;

    public static bool TryGet(string name, out Action<EffectContext>? script) =>
        Scripts.TryGetValue(name, out script);
}

internal static class BuiltInScripts
{
    private static readonly string[] BasicTotems = { "CS2_050", "CS2_051", "NEW1_009", "CS2_052" };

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
