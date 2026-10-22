using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Helpers for setting up exact game situations in tests.
/// </summary>
internal static class TestGame
{
    /// <summary>
    /// Creates and starts a game with unshuffled decks (top = first card).
    /// By default both decks are 30 Wisps, P1 is Mage, P2 is Warlock.
    /// </summary>
    public static Game Start(
        IEnumerable<CardDefinition>? firstDeck = null,
        IEnumerable<CardDefinition>? secondDeck = null,
        ulong seed = 1)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup
            {
                Name = "P1",
                HeroName = "Jaina",
                HeroPower = BasicCards.Fireblast,
                Deck = (firstDeck ?? Wisps(30)).ToList(),
            },
            Second = new PlayerSetup
            {
                Name = "P2",
                HeroName = "Gul'dan",
                HeroPower = BasicCards.LifeTap,
                Deck = (secondDeck ?? Wisps(30)).ToList(),
            },
            Seed = seed,
            ShuffleDecks = false,
        });

        game.Start();
        return game;
    }

    public static IEnumerable<CardDefinition> Wisps(int count) => Enumerable.Repeat(BasicCards.Wisp, count);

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
        return minion;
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
