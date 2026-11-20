using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// Special card scripts for Boomsday Project cards.
/// </summary>
internal static partial class BuiltInScripts
{
    public static IEnumerable<(string Name, Action<EffectContext> Script)> Boomsday => new (string, Action<EffectContext>)[]
    {
        ("has10Mana", Has10ManaCondition),
        ("mechaThunWin", MechaThunWin),
        ("seaforiumBomber", SeaforiumBomber),
        ("myrasUnstableElement", MyrasUnstableElement),
        ("pogoHopperBuff", PogoHopperBuff),
        ("zerekResurrect", ZerekResurrect),
    };

    private static void Has10ManaCondition(EffectContext ctx)
    {
        // This is used as a condition check, implementation in condition system
    }

    private static void MechaThunWin(EffectContext ctx)
    {
        var player = ctx.Controller;
        if (player.Deck.Count == 0 && player.Hand.Count == 0 && player.Board.Count == 0)
        {
            var enemy = player.Opponent.Hero;
            ctx.Game.Destroy(enemy);
        }
    }

    private static void SeaforiumBomber(EffectContext ctx)
    {
        var opponent = ctx.Controller.Opponent;
        if (ctx.Game.Cards.TryGet("BOT_511t", out var bomb))
        {
            var bombCard = ctx.Game.AddToHand(opponent, bomb);
            if (bombCard != null)
            {
                opponent.Hand.Remove(bombCard);
                var position = ctx.Game.Rng.Next(opponent.Deck.Count + 1);
                opponent.Deck.Insert(position, bombCard);
            }
        }
    }

    private static void MyrasUnstableElement(EffectContext ctx)
    {
        var player = ctx.Controller;
        while (player.Deck.Count > 0 && !player.IsHandFull)
        {
            ctx.Game.DrawCard(player);
        }
    }

    private static void PogoHopperBuff(EffectContext ctx)
    {
        if (ctx.Source is not Minion minion)
            return;

        var player = ctx.Controller;
        // Count stored on the card itself, not player
        var cardId = "BOT_083";
        var cards = player.Board.Concat(player.Hand).Concat(player.Deck)
            .Where(c => c.Definition.Id == cardId)
            .ToList();

        var count = cards.Count - 1; // -1 to exclude self
        if (count > 0)
        {
            var buffAmount = count * 2;
            ctx.Game.Buff(minion, buffAmount, buffAmount);
        }
    }

    private static void ZerekResurrect(EffectContext ctx)
    {
        if (ctx.Source is not Minion minion)
            return;

        var player = ctx.Controller;
        // Check if any spells were cast this turn by looking at played cards
        var spellsThisTurn = player.PlayedThisTurn.Count(c => c.Type == CardType.Spell);
        if (spellsThisTurn > 0)
        {
            ctx.Game.Summon(player, minion.Definition);
        }
    }
}

