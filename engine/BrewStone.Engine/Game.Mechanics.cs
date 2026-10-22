using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Building blocks that card effects are made of.
/// Effects should change the game only through these methods,
/// so every change is reported as an event.
/// </summary>
public sealed partial class Game
{
    public void DealDamage(Entity? source, Character target, int amount)
    {
        if (amount <= 0)
            return;

        target.Damage += amount;
        Raise(new DamageDealt(source?.Id, target.Id, amount));
    }

    /// <summary>
    /// Draws the top card. An empty deck deals fatigue damage instead,
    /// a full hand burns the drawn card. Returns the card if it reached the hand.
    /// </summary>
    public Card? DrawCard(Player player)
    {
        if (player.Deck.Count == 0)
        {
            player.Fatigue++;
            Raise(new FatigueDamage(player.Index, player.Fatigue));
            DealDamage(null, player.Hero, player.Fatigue);
            return null;
        }

        var card = player.Deck[0];
        player.Deck.RemoveAt(0);

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, card.Definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardDrawn(player.Index, card.Id, card.Definition.Id));
        return card;
    }

    /// <summary>Creates a new card in hand (The Coin, generated cards). Lost if the hand is full.</summary>
    public Card? AddToHand(Player player, CardDefinition definition)
    {
        var card = Register(new Card(NextId(), definition, player));

        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, card.Id, definition.Id));
            return null;
        }

        player.Hand.Add(card);
        Raise(new CardAddedToHand(player.Index, card.Id, definition.Id));
        return card;
    }

    public Card? DiscardRandomCard(Player player)
    {
        if (player.Hand.Count == 0)
            return null;

        var card = Rng.Pick(player.Hand);
        player.Hand.Remove(card);
        Raise(new CardDiscarded(player.Index, card.Id, card.Definition.Id));
        return card;
    }

    /// <summary>Gives mana for this turn only (The Coin, Innervate).</summary>
    public void GainMana(Player player, int amount)
    {
        var before = player.Mana;
        player.Mana = Math.Min(player.Mana + amount, Player.MaxManaCrystals);
        Raise(new ManaGained(player.Index, player.Mana - before));
    }

    /// <summary>Summons a new minion that wasn't played from hand (tokens etc.).</summary>
    public Minion? Summon(Player player, CardDefinition definition, int? position = null)
    {
        if (player.IsBoardFull)
            return null;

        var card = Register(new Card(NextId(), definition, player));
        var boardPosition = Math.Clamp(position ?? player.Board.Count, 0, player.Board.Count);
        return SummonFromCard(card, boardPosition);
    }

    private Minion SummonFromCard(Card card, int position)
    {
        var player = card.Owner;
        // The minion keeps the card's id, so "card 12" becomes "minion 12".
        var minion = Register(new Minion(card.Id, player, card.Definition, _nextPlayOrder++));
        player.Board.Insert(position, minion);
        Raise(new MinionSummoned(player.Index, minion.Id, card.Definition.Id, position));
        return minion;
    }

    /// <summary>
    /// Removes everything that is mortally wounded and checks for the end of the game.
    /// Runs after every complete action, like Hearthstone's death phase.
    /// </summary>
    internal void ProcessDeaths()
    {
        if (Phase != GamePhase.Playing)
            return;

        // Loop because deathrattles (later) can kill more minions.
        while (true)
        {
            var dead = AllMinions
                .Where(m => m.IsMortallyWounded)
                .OrderBy(m => m.PlayOrder)
                .ToList();

            if (dead.Count == 0)
                break;

            foreach (var minion in dead)
            {
                minion.Controller.Board.Remove(minion);
                Raise(new MinionDied(minion.Controller.Index, minion.Id, minion.Definition.Id));
            }
        }

        var firstDead = Players[0].Hero.IsMortallyWounded;
        var secondDead = Players[1].Hero.IsMortallyWounded;
        if (!firstDead && !secondDead)
            return;

        Phase = GamePhase.Over;
        Winner = (firstDead, secondDead) switch
        {
            (true, true) => null,
            (true, false) => Players[1],
            _ => Players[0],
        };
        Raise(new GameOver(Winner?.Index));
    }
}
