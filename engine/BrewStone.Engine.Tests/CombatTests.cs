using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class CombatTests
{
    [Fact]
    public void PlayedMinion_HasSummoningSickness()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        var card = game.Give(game.P1(), BasicCards.BloodfenRaptor);

        game.PlayCard(card.Id).AssertOk();

        var raptor = Assert.Single(game.P1().Board);
        Assert.Equal(card.Id, raptor.Id);
        Assert.Equal(0, game.P1().Mana);
        game.Attack(raptor.Id, game.P2().Hero.Id).AssertFails("can't attack this turn");
    }

    [Fact]
    public void ChargeMinion_CanAttackImmediately()
    {
        var game = TestGame.Start();
        var card = game.Give(game.P1(), BasicCards.StonetuskBoar);

        game.PlayCard(card.Id).AssertOk();
        game.Attack(card.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Minion_CanAttackNextTurn()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        var card = game.Give(game.P1(), BasicCards.BloodfenRaptor);
        game.PlayCard(card.Id).AssertOk();

        game.EndTurn();
        game.EndTurn();

        game.Attack(card.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(27, game.P2().Hero.Health);
    }

    [Fact]
    public void Combat_DamagesBothSidesSimultaneously()
    {
        var game = TestGame.Start();
        var raptor = game.PutOnBoard(game.P1(), BasicCards.BloodfenRaptor); // 3/2
        var croc = game.PutOnBoard(game.P2(), BasicCards.RiverCrocolisk);   // 2/3

        game.Attack(raptor.Id, croc.Id).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.Empty(game.P2().Board);
        Assert.Equal(2, game.Log.OfType<MinionDied>().Count());
    }

    [Fact]
    public void Combat_SurvivorKeepsDamage()
    {
        var game = TestGame.Start();
        var yeti = game.PutOnBoard(game.P1(), BasicCards.ChillwindYeti); // 4/5
        var raptor = game.PutOnBoard(game.P2(), BasicCards.BloodfenRaptor);

        game.Attack(yeti.Id, raptor.Id).AssertOk();

        Assert.Equal(2, yeti.Health);
        Assert.Equal(5, yeti.MaxHealth);
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void AttackingAHero_DoesNotDamageTheAttacker()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P1(), BasicCards.Wisp);

        game.Attack(wisp.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(1, wisp.Health);
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Minion_AttacksOncePerTurn()
    {
        var game = TestGame.Start();
        var raptor = game.PutOnBoard(game.P1(), BasicCards.BloodfenRaptor);

        game.Attack(raptor.Id, game.P2().Hero.Id).AssertOk();
        game.Attack(raptor.Id, game.P2().Hero.Id).AssertFails("already attacked");
    }

    [Fact]
    public void Taunt_MustBeAttackedFirst()
    {
        var game = TestGame.Start();
        var raptor = game.PutOnBoard(game.P1(), BasicCards.BloodfenRaptor);
        var voidwalker = game.PutOnBoard(game.P2(), BasicCards.Voidwalker);
        var wisp = game.PutOnBoard(game.P2(), BasicCards.Wisp);

        game.Attack(raptor.Id, game.P2().Hero.Id).AssertFails("Taunt");
        game.Attack(raptor.Id, wisp.Id).AssertFails("Taunt");
        Assert.Equal(new Character[] { voidwalker }, game.GetValidAttackTargets(raptor));

        game.Attack(raptor.Id, voidwalker.Id).AssertOk();
    }

    [Fact]
    public void CannotAttackOwnCharacters()
    {
        var game = TestGame.Start();
        var raptor = game.PutOnBoard(game.P1(), BasicCards.BloodfenRaptor);
        var wisp = game.PutOnBoard(game.P1(), BasicCards.Wisp);

        game.Attack(raptor.Id, wisp.Id).AssertFails("enemy");
        game.Attack(raptor.Id, game.P1().Hero.Id).AssertFails("enemy");
    }

    [Fact]
    public void CannotAttackWithOpponentsMinion()
    {
        var game = TestGame.Start();
        var enemy = game.PutOnBoard(game.P2(), BasicCards.BloodfenRaptor);

        game.Attack(enemy.Id, game.P1().Hero.Id).AssertFails();
    }

    [Fact]
    public void Board_IsLimitedToSevenMinions()
    {
        var game = TestGame.Start();
        for (var i = 0; i < Player.MaxBoardSize; i++)
            game.PutOnBoard(game.P1(), BasicCards.Wisp);

        var wisp = game.Give(game.P1(), BasicCards.Wisp);

        Assert.False(game.CanPlayCard(wisp.Id));
        game.PlayCard(wisp.Id).AssertFails("board is full");
    }

    [Fact]
    public void Minion_IsPlacedAtChosenPosition()
    {
        var game = TestGame.Start();
        var left = game.PutOnBoard(game.P1(), BasicCards.Wisp);
        var right = game.PutOnBoard(game.P1(), BasicCards.Wisp);
        var card = game.Give(game.P1(), BasicCards.MurlocRaider);

        game.PlayCard(card.Id, position: 1).AssertOk();

        Assert.Equal(new[] { left.Id, card.Id, right.Id }, game.P1().Board.Select(m => m.Id));
    }
}
