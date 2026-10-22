using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class WeaponTests
{
    [Fact]
    public void Weapon_LetsTheHeroAttackAndBreaks()
    {
        var game = TestGame.Start(firstHero: TestCards.Garrosh);
        var hero = game.P1().Hero;

        game.Play(TestCards.ArcaniteReaper).AssertOk();
        Assert.Equal(5, hero.Attack);

        game.Attack(hero.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(25, game.P2().Hero.Health);
        Assert.Equal(1, game.P1().Weapon!.Durability);
        game.Attack(hero.Id, game.P2().Hero.Id).AssertFails("already attacked");

        game.EndTurn();
        game.EndTurn();
        game.Attack(hero.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(20, game.P2().Hero.Health);
        Assert.Null(game.P1().Weapon);
        Assert.Equal(0, hero.Attack);
        Assert.Single(game.Log.OfType<WeaponDestroyed>());
    }

    [Fact]
    public void HeroAttackingAMinion_TakesDamage()
    {
        var game = TestGame.Start();
        var yeti = game.PutOnBoard(game.P2(), TestCards.ChillwindYeti);
        game.EquipWeapon(game.P1(), TestCards.ArcaniteReaper);

        game.Attack(game.P1().Hero.Id, yeti.Id).AssertOk();

        Assert.Equal(26, game.P1().Hero.Health);
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void DefendingHero_DoesNotHitBack()
    {
        var game = TestGame.Start();
        game.EquipWeapon(game.P2(), TestCards.ArcaniteReaper);
        var raptor = game.PutOnBoard(game.P1(), TestCards.BloodfenRaptor);

        game.Attack(raptor.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(2, raptor.Health);
        Assert.Equal(2, game.P2().Weapon!.Durability);
    }

    [Fact]
    public void NewWeapon_ReplacesTheOldOne()
    {
        var game = TestGame.Start();
        game.EquipWeapon(game.P1(), TestCards.WickedKnife);

        game.Play(TestCards.ArcaniteReaper).AssertOk();

        Assert.Equal(TestCards.ArcaniteReaper, game.P1().Weapon!.Definition);
        Assert.Single(game.Log.OfType<WeaponDestroyed>());
    }

    [Fact]
    public void HeroWithoutWeapon_CantAttack()
    {
        var game = TestGame.Start();

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertFails("no attack");
    }

    [Fact]
    public void FrozenHero_CantAttack()
    {
        var game = TestGame.Start();
        game.EquipWeapon(game.P1(), TestCards.ArcaniteReaper);
        game.Freeze(game.P1().Hero);

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertFails("frozen");
    }

    [Fact]
    public void HeroAttack_RespectsTaunt()
    {
        var game = TestGame.Start();
        game.EquipWeapon(game.P1(), TestCards.ArcaniteReaper);
        game.PutOnBoard(game.P2(), TestCards.Voidwalker);

        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertFails("Taunt");
    }
}

public class HeroPowerTests
{
    [Fact]
    public void ArmorUp()
    {
        var game = TestGame.Start(firstHero: TestCards.Garrosh);

        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();

        Assert.Equal(2, game.P1().Hero.Armor);
    }

    [Fact]
    public void Reinforce()
    {
        var game = TestGame.Start(firstHero: TestCards.Uther);

        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();

        Assert.Equal("Silver Hand Recruit", Assert.Single(game.P1().Board).Name);
    }

    [Fact]
    public void SteadyShot()
    {
        var game = TestGame.Start(firstHero: TestCards.Rexxar);

        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Fact]
    public void LesserHeal()
    {
        var game = TestGame.Start(firstHero: TestCards.Anduin);
        game.P1().Hero.Damage = 5;

        game.P1().SetMana(2);
        game.UseHeroPower(game.P1().Hero.Id).AssertOk();

        Assert.Equal(27, game.P1().Hero.Health);
    }

    [Fact]
    public void DaggerMastery()
    {
        var game = TestGame.Start(firstHero: TestCards.Valeera);

        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();

        Assert.Equal(TestCards.WickedKnife, game.P1().Weapon!.Definition);
        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Shapeshift_GivesAttackThisTurnAndArmor()
    {
        var game = TestGame.Start(firstHero: TestCards.Malfurion);
        var hero = game.P1().Hero;

        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();

        Assert.Equal(1, hero.Armor);
        game.Attack(hero.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(29, game.P2().Hero.Health);

        game.EndTurn();
        Assert.Equal(0, hero.Attack);
    }

    [Fact]
    public void TotemicCall_SummonsDifferentTotems()
    {
        var game = TestGame.Start(firstHero: TestCards.Thrall);

        for (var turn = 0; turn < 4; turn++)
        {
            game.P1().SetMana(2);
            game.UseHeroPower().AssertOk();
            game.EndTurn();
            game.EndTurn();
        }

        Assert.Equal(4, game.P1().Board.Select(m => m.Definition.Id).Distinct().Count());
    }
}
