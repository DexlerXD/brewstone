using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class CardTests
{
    [Fact]
    public void NotEnoughMana_FailsWithoutChangingState()
    {
        var game = TestGame.Start();
        var fireball = game.Give(game.P1(), BasicCards.Fireball);
        var logBefore = game.Log.Count;
        var handBefore = game.P1().Hand.ToList();

        game.PlayCard(fireball.Id, game.P2().Hero.Id).AssertFails("mana");

        Assert.Equal(logBefore, game.Log.Count);
        Assert.Equal(handBefore, game.P1().Hand);
        Assert.Equal(30, game.P2().Hero.Health);
    }

    [Fact]
    public void CannotPlayOpponentsCard()
    {
        var game = TestGame.Start();
        var coin = game.P2().Hand[^1];

        game.PlayCard(coin.Id).AssertFails("not in your hand");
    }

    [Fact]
    public void TheCoin_GivesOneManaThisTurn()
    {
        var game = TestGame.Start();
        game.EndTurn();
        var coin = game.P2().Hand.Single(c => c.Definition == BasicCards.TheCoin);

        game.PlayCard(coin.Id).AssertOk();

        Assert.Equal(2, game.P2().Mana);
        Assert.Equal(1, game.P2().MaxMana);
    }

    [Fact]
    public void Fireball_ToTheFace_CanWinTheGame()
    {
        var game = TestGame.Start();
        game.P1().SetMana(4);
        game.P2().Hero.Damage = 25;
        var fireball = game.Give(game.P1(), BasicCards.Fireball);

        game.PlayCard(fireball.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Same(game.P1(), game.Winner);
        Assert.Equal(new GameOver(0), game.Log[^1]);
        game.EndTurn().AssertFails("over");
    }

    [Fact]
    public void TargetedSpell_RequiresATarget()
    {
        var game = TestGame.Start();
        game.P1().SetMana(4);
        var fireball = game.Give(game.P1(), BasicCards.Fireball);

        game.PlayCard(fireball.Id).AssertFails("Choose a target");
        game.PlayCard(fireball.Id, targetId: 9999).AssertFails("Invalid target");
    }

    [Fact]
    public void UntargetedSpell_RejectsATarget()
    {
        var game = TestGame.Start();
        game.P1().SetMana(3);
        var intellect = game.Give(game.P1(), BasicCards.ArcaneIntellect);

        game.PlayCard(intellect.Id, game.P2().Hero.Id).AssertFails("doesn't take a target");
    }

    [Fact]
    public void Hellfire_KillingBothHeroes_IsADraw()
    {
        var game = TestGame.Start();
        game.P1().SetMana(4);
        game.P1().Hero.Damage = 27;
        game.P2().Hero.Damage = 27;
        var hellfire = game.Give(game.P1(), BasicCards.Hellfire);

        game.PlayCard(hellfire.Id).AssertOk();

        Assert.Equal(GamePhase.Over, game.Phase);
        Assert.Null(game.Winner);
    }

    [Fact]
    public void Hellfire_HitsEveryCharacter()
    {
        var game = TestGame.Start();
        game.P1().SetMana(4);
        var ownYeti = game.PutOnBoard(game.P1(), BasicCards.ChillwindYeti);
        game.PutOnBoard(game.P2(), BasicCards.RiverCrocolisk);
        var hellfire = game.Give(game.P1(), BasicCards.Hellfire);

        game.PlayCard(hellfire.Id).AssertOk();

        Assert.Equal(27, game.P1().Hero.Health);
        Assert.Equal(27, game.P2().Hero.Health);
        Assert.Equal(2, ownYeti.Health);
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void MortalCoil_DrawsOnlyIfItKills()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        var wisp = game.PutOnBoard(game.P2(), BasicCards.Wisp);
        var croc = game.PutOnBoard(game.P2(), BasicCards.RiverCrocolisk);
        var coil1 = game.Give(game.P1(), BasicCards.MortalCoil);
        var coil2 = game.Give(game.P1(), BasicCards.MortalCoil);
        var handBefore = game.P1().Hand.Count;

        game.PlayCard(coil1.Id, wisp.Id).AssertOk();
        Assert.Equal(handBefore, game.P1().Hand.Count); // -1 played, +1 drawn

        game.PlayCard(coil2.Id, croc.Id).AssertOk();
        Assert.Equal(handBefore - 1, game.P1().Hand.Count);
        Assert.Equal(2, croc.Health);
    }

    [Fact]
    public void MortalCoil_CannotBePlayedWithoutMinions()
    {
        var game = TestGame.Start();
        var coil = game.Give(game.P1(), BasicCards.MortalCoil);

        Assert.False(game.CanPlayCard(coil.Id));
        game.PlayCard(coil.Id).AssertFails("no valid targets");
    }

    [Fact]
    public void ArcaneMissiles_DealThreeDamageToEnemiesOnly()
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var game = TestGame.Start(seed: seed);
            var wisp = game.PutOnBoard(game.P2(), BasicCards.Wisp);
            var ownWisp = game.PutOnBoard(game.P1(), BasicCards.Wisp);
            var missiles = game.Give(game.P1(), BasicCards.ArcaneMissiles);

            game.PlayCard(missiles.Id).AssertOk();

            var hits = game.Log.OfType<DamageDealt>().Where(d => d.SourceId == missiles.Id).ToList();
            Assert.Equal(3, hits.Sum(h => h.Amount));
            // A dead Wisp can't be hit again; our own side is never hit.
            Assert.True(hits.Count(h => h.TargetId == wisp.Id) <= 1);
            Assert.Equal(30, game.P1().Hero.Health);
            Assert.Equal(1, ownWisp.Health);
        }
    }

    [Fact]
    public void ArcaneExplosion_HitsAllEnemyMinions()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        game.PutOnBoard(game.P2(), BasicCards.Wisp);
        var croc = game.PutOnBoard(game.P2(), BasicCards.RiverCrocolisk);
        var own = game.PutOnBoard(game.P1(), BasicCards.Wisp);
        var explosion = game.Give(game.P1(), BasicCards.ArcaneExplosion);

        game.PlayCard(explosion.Id).AssertOk();

        Assert.Equal(new[] { croc }, game.P2().Board);
        Assert.Equal(2, croc.Health);
        Assert.Equal(1, own.Health);
        Assert.Equal(30, game.P2().Hero.Health);
    }

    [Fact]
    public void ArcaneIntellect_DrawsTwo()
    {
        var game = TestGame.Start();
        game.P1().SetMana(3);
        var intellect = game.Give(game.P1(), BasicCards.ArcaneIntellect);
        var handBefore = game.P1().Hand.Count;

        game.PlayCard(intellect.Id).AssertOk();

        Assert.Equal(handBefore + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void ElvenArcher_BattlecryNeedsTargetAndDealsDamage()
    {
        var game = TestGame.Start();
        var archer = game.Give(game.P1(), BasicCards.ElvenArcher);

        game.PlayCard(archer.Id).AssertFails("Choose a target");

        game.PlayCard(archer.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(29, game.P2().Hero.Health);
        Assert.Single(game.P1().Board);
    }

    [Fact]
    public void ElvenArcher_CanKillAMinion()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P2(), BasicCards.Wisp);
        var archer = game.Give(game.P1(), BasicCards.ElvenArcher);

        game.PlayCard(archer.Id, wisp.Id).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Contains(game.Log, e => e is MinionDied died && died.MinionId == wisp.Id);
    }

    [Fact]
    public void Succubus_DiscardsARandomCard()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        var succubus = game.Give(game.P1(), BasicCards.Succubus);
        var handBefore = game.P1().Hand.Count;

        game.PlayCard(succubus.Id).AssertOk();

        Assert.Equal(handBefore - 2, game.P1().Hand.Count);
        Assert.Single(game.Log.OfType<CardDiscarded>());
    }

    [Fact]
    public void Fireblast_OncePerTurn()
    {
        var game = TestGame.Start();
        game.P1().SetMana(4);

        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        game.UseHeroPower(game.P2().Hero.Id).AssertFails("already used");

        Assert.Equal(29, game.P2().Hero.Health);
        Assert.Equal(2, game.P1().Mana);
    }

    [Fact]
    public void HeroPower_ResetsNextTurn()
    {
        var game = TestGame.Start();
        game.P1().SetMana(2);
        game.UseHeroPower(game.P2().Hero.Id).AssertOk();

        game.EndTurn();
        game.EndTurn();

        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
    }

    [Fact]
    public void LifeTap_DrawsAndDamagesOwnHero()
    {
        var game = TestGame.Start();
        game.EndTurn();
        game.P2().SetMana(2);
        var handBefore = game.P2().Hand.Count;

        game.UseHeroPower().AssertOk();

        Assert.Equal(handBefore + 1, game.P2().Hand.Count);
        Assert.Equal(28, game.P2().Hero.Health);
    }
}
