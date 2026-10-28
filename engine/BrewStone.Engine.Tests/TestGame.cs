using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Helpers for setting up exact game situations in tests.
/// </summary>
internal static class TestGame
{
    /// <summary>
    /// Creates and starts a game with unshuffled decks (top = first card).
    /// By default both decks are 30 Motes, P1 is a Mage hero, P2 a Warlock hero,
    /// and P1 is the dominant player (their triggers go first when both players' answer one event).
    /// </summary>
    public static Game Start(
        IEnumerable<CardDefinition>? firstDeck = null,
        IEnumerable<CardDefinition>? secondDeck = null,
        ulong seed = 1,
        CardDefinition? firstHero = null,
        CardDefinition? secondHero = null,
        CardDatabase? cards = null,
        int dominantPlayer = 0,
        Decks.GameFormat? format = null)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup
            {
                Name = "P1",
                Hero = firstHero ?? TestCards.MageHero,
                Deck = (firstDeck ?? Motes(30)).ToList(),
            },
            Second = new PlayerSetup
            {
                Name = "P2",
                Hero = secondHero ?? TestCards.WarlockHero,
                Deck = (secondDeck ?? Motes(30)).ToList(),
            },
            Seed = seed,
            ShuffleDecks = false,
            Cards = cards ?? TestCards.Database,
            CoinId = TestCards.CoinId,
            DominantPlayer = dominantPlayer,
            Format = format,
        });

        game.Start();
        return game;
    }

    public static IEnumerable<CardDefinition> Motes(int count) => Enumerable.Repeat(TestCards.Mote, count);

    public static Player P1(this Game game) => game.Players[0];

    public static Player P2(this Game game) => game.Players[1];

    public static Card Give(this Game game, Player player, CardDefinition definition) =>
        game.AddToHand(player, definition) ?? throw new InvalidOperationException("Hand is full.");

    /// <summary>Puts a minion directly on the board, ready to attack by default.</summary>
    public static Minion PutOnBoard(this Game game, Player player, CardDefinition definition, bool ready = true)
    {
        var minion = game.Summon(player, definition) ?? throw new InvalidOperationException("Board is full.");
        if (ready)
            minion.IsSummoningSick = false;
        game.Settle();
        return minion;
    }

    /// <summary>Gives the player the card and enough mana for its current cost, and plays it.</summary>
    public static ActionResult Play(this Game game, CardDefinition definition, Character? target = null, int? position = null)
    {
        var player = game.CurrentPlayer;
        var card = game.Give(player, definition);
        player.Mana = Math.Max(player.Mana, game.GetCost(card));
        return game.PlayCard(card.Id, target?.Id, position);
    }

    public static void SetMana(this Player player, int mana)
    {
        player.MaxMana = mana;
        player.Mana = mana;
    }

    public static void AssertOk(this ActionResult result) => Assert.True(result.Success, result.Error);

    public static void AssertFails(this ActionResult result, string? errorContains = null)
    {
        Assert.False(result.Success);
        if (errorContains is not null)
            Assert.Contains(errorContains, result.Error);
    }
}
