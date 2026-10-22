using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

public class DeterminismTests
{
    [Fact]
    public void SameSeed_GivesTheSameGame()
    {
        var first = RandomGame.Play(gameSeed: 42, agentSeed: 7);
        var second = RandomGame.Play(gameSeed: 42, agentSeed: 7);

        Assert.Equal(first.Log, second.Log);
    }

    [Fact]
    public void DifferentSeeds_ShuffleDifferently()
    {
        static List<string> Order(ulong seed)
        {
            var game = new Game(new GameSetup
            {
                First = TestDecks.Mage(),
                Second = TestDecks.Warlock(),
                Seed = seed,
                Cards = TestCards.Database,
                CoinId = TestCards.CoinId,
            });
            return game.Players[0].Deck.Select(c => c.Definition.Id).ToList();
        }

        Assert.Equal(Order(1), Order(1));
        Assert.NotEqual(Order(1), Order(2));
    }

    /// <summary>
    /// Plays hundreds of games with random legal moves and checks that
    /// the rules never break: no exceptions, limits respected, games end.
    /// </summary>
    [Fact]
    public void RandomGames_KeepInvariants()
    {
        for (ulong seed = 1; seed <= 300; seed++)
        {
            var game = RandomGame.Play(gameSeed: seed, agentSeed: seed * 31, checkInvariants: true);
            Assert.Equal(GamePhase.Over, game.Phase);
        }
    }
}

/// <summary>A bot that plays random legal moves. Used for fuzz testing.</summary>
internal static class RandomGame
{
    private static readonly string[] Heroes =
    {
        "T_HERO_WARRIOR", "T_HERO_SHAMAN", "T_HERO_ROGUE", "T_HERO_PALADIN", "T_HERO_HUNTER",
        "T_HERO_DRUID", "T_HERO_WARLOCK", "T_HERO_MAGE", "T_HERO_PRIEST",
    };

    /// <summary>
    /// Plays a whole game with random heroes, random starter decks and random legal moves.
    /// </summary>
    public static Game Play(ulong gameSeed, ulong agentSeed, bool checkInvariants = false)
    {
        var agent = new Rng(agentSeed);
        var game = new Game(new GameSetup
        {
            First = RandomSetup(agent, "P1"),
            Second = RandomSetup(agent, "P2"),
            Seed = gameSeed,
            Cards = TestCards.Database,
            CoinId = TestCards.CoinId,
        });
        game.Start();
        PlayOut(game, agent, checkInvariants);
        return game;
    }

    /// <summary>Plays random legal moves until the game ends.</summary>
    public static void PlayOut(Game game, Rng agent, bool checkInvariants = false)
    {
        var actions = 0;

        while (game.Phase == GamePhase.Playing)
        {
            Assert.True(++actions < 10_000, "Game did not finish.");

            var moves = LegalMoves(game);
            var move = agent.Pick(moves);
            move(game).AssertOk();

            if (checkInvariants)
                CheckInvariants(game);
        }
    }

    private static PlayerSetup RandomSetup(Rng agent, string name)
    {
        var deck = agent.Next(3) switch
        {
            0 => TestDecks.Mage(name),
            1 => TestDecks.Warlock(name),
            _ => TestDecks.Warrior(name),
        };
        return deck with { Hero = TestCards.Database.Get(agent.Pick(Heroes)) };
    }

    private static List<Func<Game, ActionResult>> LegalMoves(Game game)
    {
        var player = game.CurrentPlayer;
        var moves = new List<Func<Game, ActionResult>> { g => g.EndTurn() };

        foreach (var card in player.Hand.Where(c => game.CanPlayCard(c.Id)))
        {
            var targets = TargetsFor(game, card.Definition, player);
            if (targets.Count == 0)
                moves.Add(g => g.PlayCard(card.Id));
            foreach (var target in targets)
                moves.Add(g => g.PlayCard(card.Id, target.Id));
        }

        foreach (var attacker in player.Characters.Where(c => c.CanAttack))
        {
            foreach (var defender in game.GetValidAttackTargets(attacker))
                moves.Add(g => g.Attack(attacker.Id, defender.Id));
        }

        if (!player.HeroPowerUsedThisTurn && player.Mana >= player.HeroPower.Cost
            && !(Game.NeedsBoardSpace(player.HeroPower) && player.IsBoardFull))
        {
            var targets = TargetsFor(game, player.HeroPower, player);
            if (player.HeroPower.Target == TargetType.None)
                moves.Add(g => g.UseHeroPower());
            foreach (var target in targets)
                moves.Add(g => g.UseHeroPower(target.Id));
        }

        return moves;
    }

    private static IReadOnlyList<Character> TargetsFor(Game game, CardDefinition card, Player player) =>
        card.Target == TargetType.None ? Array.Empty<Character>() : game.GetValidTargets(card, player);

    private static void CheckInvariants(Game game)
    {
        foreach (var player in game.Players)
        {
            Assert.InRange(player.Hand.Count, 0, Player.MaxHandSize);
            Assert.InRange(player.Board.Count, 0, Player.MaxBoardSize);
            Assert.InRange(player.MaxMana, 0, Player.MaxManaCrystals);
            Assert.InRange(player.Mana, 0, Player.MaxManaCrystals);
            Assert.All(player.Board, m => Assert.False(m.IsMortallyWounded));
            Assert.All(player.Board, m => Assert.True(m.Attack >= 0));
            Assert.True(player.Hero.Armor >= 0);
            Assert.True(player.Weapon is null || player.Weapon.Durability > 0);
            Assert.All(player.Board, m => Assert.Same(player, m.Controller));
            Assert.All(player.Hand, c => Assert.Same(player, c.Owner));
        }

        if (game.Phase == GamePhase.Playing)
            Assert.All(game.Players, p => Assert.True(p.Hero.Health > 0));
    }
}
