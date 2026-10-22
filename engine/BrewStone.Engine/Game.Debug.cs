using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Debug actions for testing cards: put any card into a hand, refill mana, summon.
/// They bypass the rules, so every use is written to the log (<see cref="CheatUsed"/>)
/// and a game where they were used can be told apart from a real one.
/// </summary>
public sealed partial class Game
{
    /// <summary>True once any debug action has been used in this game.</summary>
    public bool CheatsUsed { get; private set; }

    public ActionResult DebugAddToHand(int playerIndex, string cardId)
    {
        if (!TryDebug(playerIndex, cardId, out var player, out var card, out var failure))
            return failure;

        Cheat(player, $"add {card.Id} to hand");
        AddToHand(player, card);
        Settle();
        return ActionResult.Ok();
    }

    public ActionResult DebugSummon(int playerIndex, string cardId)
    {
        if (!TryDebug(playerIndex, cardId, out var player, out var card, out var failure))
            return failure;
        if (card.Type != CardType.Minion)
            return ActionResult.Fail($"{card.Name} is not a minion.");
        if (player.IsBoardFull)
            return ActionResult.Fail("The board is full.");

        Cheat(player, $"summon {card.Id}");
        Summon(player, card);
        Settle();
        return ActionResult.Ok();
    }

    /// <summary>Gives the player 10 full mana crystals and clears overload.</summary>
    public ActionResult DebugFillMana(int playerIndex)
    {
        if (!TryDebugPlayer(playerIndex, out var player, out var failure))
            return failure;

        Cheat(player, "fill mana");
        player.MaxMana = Player.MaxManaCrystals;
        player.Mana = Player.MaxManaCrystals;
        player.LockedMana = 0;
        player.Overload = 0;
        return ActionResult.Ok();
    }

    public ActionResult DebugDraw(int playerIndex)
    {
        if (!TryDebugPlayer(playerIndex, out var player, out var failure))
            return failure;

        Cheat(player, "draw");
        DrawCard(player);
        Settle();
        return ActionResult.Ok();
    }

    private void Cheat(Player player, string what)
    {
        CheatsUsed = true;
        Raise(new CheatUsed(player.Index, what));
    }

    private bool TryDebugPlayer(int playerIndex, out Player player, out ActionResult failure)
    {
        player = null!;
        failure = default;
        if (!IsPlaying(out failure))
            return false;
        if (playerIndex < 0 || playerIndex >= Players.Count)
        {
            failure = ActionResult.Fail("No such player.");
            return false;
        }

        player = Players[playerIndex];
        return true;
    }

    private bool TryDebug(int playerIndex, string cardId, out Player player, out CardDefinition card, out ActionResult failure)
    {
        card = null!;
        if (!TryDebugPlayer(playerIndex, out player, out failure))
            return false;

        if (!Cards.TryGet(cardId, out var found))
        {
            failure = ActionResult.Fail($"Unknown card '{cardId}'.");
            return false;
        }

        if (!found.IsImplemented || found.IsAwaitingData)
        {
            failure = ActionResult.Fail($"{found.Name} isn't implemented yet.");
            return false;
        }

        if (found.Type is CardType.HeroPower)
        {
            failure = ActionResult.Fail("Hero powers can't be put into a hand.");
            return false;
        }

        card = found;
        return true;
    }
}
