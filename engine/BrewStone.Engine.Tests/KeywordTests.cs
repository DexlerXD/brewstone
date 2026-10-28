using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class KeywordTests
{
    [Fact]
    public void DivineShield_BlocksTheFirstDamage()
    {
        var game = TestGame.Start();
        var squire = game.PutOnBoard(game.P2(), TestCards.Novice);
        var raptor = game.PutOnBoard(game.P1(), TestCards.Brawler);

        game.Attack(raptor.Id, squire.Id).AssertOk();

        Assert.Equal(1, squire.Health);
        Assert.False(squire.HasKeyword(Keyword.DivineShield));
        Assert.Single(game.Log.OfType<DivineShieldLost>());
        Assert.Equal(1, raptor.Health); // the squire still hits back

        game.Play(TestCards.Shockwave).AssertOk();
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void DivineShield_StopsPoison()
    {
        var game = TestGame.Start();
        var cobra = game.PutOnBoard(game.P1(), TestCards.Viper);
        var squire = game.PutOnBoard(game.P2(), TestCards.Novice);

        game.Attack(cobra.Id, squire.Id).AssertOk();

        Assert.Single(game.P2().Board);
    }

    [Fact]
    public void Poisonous_DestroysAnyMinion()
    {
        var game = TestGame.Start();
        var cobra = game.PutOnBoard(game.P1(), TestCards.Viper);
        var ogre = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Attack(cobra.Id, ogre.Id).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Empty(game.P1().Board); // the ogre hits back for 6
    }

    [Fact]
    public void Poisonous_DoesNotDestroyHeroes()
    {
        var game = TestGame.Start();
        var cobra = game.PutOnBoard(game.P1(), TestCards.Viper);

        game.Attack(cobra.Id, game.P2().Hero.Id).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
        Assert.Equal(GamePhase.Playing, game.Phase);
    }

    [Fact]
    public void Windfury_AttacksTwice()
    {
        var game = TestGame.Start();
        var farseer = game.PutOnBoard(game.P1(), TestCards.Duelist);
        var hero = game.P2().Hero;

        game.Attack(farseer.Id, hero.Id).AssertOk();
        game.Attack(farseer.Id, hero.Id).AssertOk();
        game.Attack(farseer.Id, hero.Id).AssertFails("already attacked");

        Assert.Equal(26, hero.Health);
    }

    [Fact]
    public void Stealth_CantBeAttackedOrTargetedByEnemies()
    {
        var game = TestGame.Start();
        var worgen = game.PutOnBoard(game.P2(), TestCards.Prowler);
        var raptor = game.PutOnBoard(game.P1(), TestCards.Brawler);

        game.Attack(raptor.Id, worgen.Id).AssertFails("Stealth");
        game.Play(TestCards.Blaze, worgen).AssertFails("Stealth");
        Assert.DoesNotContain(worgen, game.GetValidAttackTargets(raptor));

        // Area effects still hit it.
        game.Play(TestCards.Shockwave).AssertOk();
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void Stealth_OwnerCanTargetIt()
    {
        var game = TestGame.Start();
        var worgen = game.PutOnBoard(game.P1(), TestCards.Prowler);

        game.Play(TestCards.Cleric, worgen).AssertOk();

        Assert.Equal(3, worgen.Attack);
    }

    [Fact]
    public void Stealth_IsLostAfterAttacking()
    {
        var game = TestGame.Start();
        var worgen = game.PutOnBoard(game.P1(), TestCards.Prowler);

        game.Attack(worgen.Id, game.P2().Hero.Id).AssertOk();

        Assert.False(worgen.HasStealth);
        Assert.Single(game.Log.OfType<StealthLost>());
    }

    [Fact]
    public void StealthedTaunt_DoesNotBlockAttacks()
    {
        var cards = TestCards.With("""
            { "id": "T_ST", "name": "Hidden Wall", "type": "minion", "cost": 1, "attack": 1, "health": 5,
              "keywords": ["taunt", "stealth"] }
            """);
        var game = TestGame.Start(cards: cards);
        game.PutOnBoard(game.P2(), cards.Get("T_ST"));
        var raptor = game.PutOnBoard(game.P1(), TestCards.Brawler);

        game.Attack(raptor.Id, game.P2().Hero.Id).AssertOk();
    }

    [Fact]
    public void Lifesteal_HealsTheOwnersHero()
    {
        var cards = TestCards.With("""
            { "id": "T_LS", "name": "Vampire", "type": "minion", "cost": 2, "attack": 3, "health": 3,
              "keywords": ["lifesteal"] },
            { "id": "T_LS2", "name": "Drain", "type": "spell", "cost": 2, "keywords": ["lifesteal"],
              "target": "anyCharacter", "effects": [ { "do": "damage", "amount": 2, "to": "target" } ] }
            """);
        var game = TestGame.Start(cards: cards);
        game.P1().Hero.Damage = 10;
        var vampire = game.PutOnBoard(game.P1(), cards.Get("T_LS"));

        game.Attack(vampire.Id, game.P2().Hero.Id).AssertOk();
        game.Play(cards.Get("T_LS2"), game.P2().Hero).AssertOk();

        Assert.Equal(25, game.P1().Hero.Health);
        Assert.Equal(25, game.P2().Hero.Health);
    }

    [Fact]
    public void Lifesteal_WithHealingDamages_HurtsTheOwnersHeroOnce()
    {
        // Auchenai Soulpriest: the Lifesteal heal becomes damage to your own hero, dealt once.
        var cards = TestCards.With("""
            { "id": "T_LS", "name": "Vampire", "type": "minion", "cost": 2, "attack": 3, "health": 3,
              "keywords": ["lifesteal"] },
            { "id": "T_LS2", "name": "Drain", "type": "spell", "cost": 2, "keywords": ["lifesteal"],
              "target": "anyCharacter", "effects": [ { "do": "damage", "amount": 2, "to": "target" } ] },
            { "id": "T_DARK_PRIEST", "name": "Dark Confessor", "type": "minion", "cost": 4, "attack": 3, "health": 5,
              "playerAuras": ["healingDamages"] }
            """);
        var game = TestGame.Start(cards: cards);
        game.PutOnBoard(game.P1(), cards.Get("T_DARK_PRIEST"));
        var vampire = game.PutOnBoard(game.P1(), cards.Get("T_LS"));

        game.Attack(vampire.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(27, game.P1().Hero.Health);
        Assert.Equal(27, game.P2().Hero.Health);

        game.Play(cards.Get("T_LS2"), game.P2().Hero).AssertOk();
        Assert.Equal(25, game.P1().Hero.Health);
        Assert.Equal(25, game.P2().Hero.Health);
    }

    [Fact]
    public void Frostbolt_FreezesAndFrozenCantAttack()
    {
        var game = TestGame.Start();
        var yeti = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Play(TestCards.IceBolt, yeti).AssertOk();
        Assert.True(yeti.IsFrozen);
        Assert.Equal(2, yeti.Health);

        game.EndTurn();
        game.Attack(yeti.Id, game.P1().Hero.Id).AssertFails("frozen");

        // Thaws at the end of its controller's turn.
        game.EndTurn();
        Assert.False(yeti.IsFrozen);
        game.EndTurn();
        game.Attack(yeti.Id, game.P1().Hero.Id).AssertOk();
    }

    [Fact]
    public void FrozenOnOwnTurnBeforeAttacking_StaysFrozenThroughNextTurn()
    {
        var game = TestGame.Start();
        var raptor = game.PutOnBoard(game.P1(), TestCards.Brawler);

        game.Freeze(raptor);
        game.EndTurn();
        game.EndTurn();

        Assert.True(raptor.IsFrozen);
        game.Attack(raptor.Id, game.P2().Hero.Id).AssertFails("frozen");
    }

    [Fact]
    public void FreezeKeyword_FreezesWhatItDamages()
    {
        var game = TestGame.Start();
        var elemental = game.PutOnBoard(game.P2(), TestCards.FrostGolem);
        var yeti = game.PutOnBoard(game.P1(), TestCards.Brute);

        game.Attack(yeti.Id, elemental.Id).AssertOk();

        Assert.True(yeti.IsFrozen);
        Assert.False(elemental.IsFrozen);
    }

    [Fact]
    public void Armor_AbsorbsDamageFirst()
    {
        var game = TestGame.Start();
        game.GainArmor(game.P2(), 5);

        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();

        Assert.Equal(0, game.P2().Hero.Armor);
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void ShieldBlock_GivesArmorAndDraws()
    {
        var game = TestGame.Start();
        var hand = game.P1().Hand.Count;

        game.Play(TestCards.Bulwark).AssertOk();

        Assert.Equal(5, game.P1().Hero.Armor);
        Assert.Equal(hand + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void Healing_IsCappedAtMaxHealth()
    {
        var game = TestGame.Start();
        game.P1().Hero.Damage = 1;

        game.Play(TestCards.Medic, game.P1().Hero).AssertOk();

        Assert.Equal(30, game.P1().Hero.Health);
        Assert.Equal(new Healed(game.P1().Board[0].Id, game.P1().Hero.Id, 1), game.Log.OfType<Healed>().Single());
    }

    [Fact]
    public void Buff_IncreasesStats()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Play(TestCards.Blessing, wisp).AssertOk();

        Assert.Equal(5, wisp.Attack);
        Assert.Equal(5, wisp.Health);
    }

    [Fact]
    public void ThisTurnBuff_WearsOffAtEndOfTurn()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Play(TestCards.Taskmaster, wisp).AssertOk();
        Assert.Equal(3, wisp.Attack);

        game.EndTurn();
        Assert.Equal(1, wisp.Attack);
    }

    [Fact]
    public void Silence_RemovesTauntBuffsAndFreeze()
    {
        var game = TestGame.Start();
        var grunt = game.PutOnBoard(game.P2(), TestCards.Guard);
        game.Buff(grunt, 4, 4);
        game.DealDamage(null, grunt, 3); // 6/6 with 3 damage -> 6/3
        game.Freeze(grunt);

        game.Play(TestCards.Hushbird, grunt).AssertOk();

        Assert.False(grunt.HasTaunt);
        Assert.False(grunt.IsFrozen);
        Assert.True(grunt.IsSilenced);
        Assert.Equal(2, grunt.Attack);
        // Damage is taken from the lost buff first: 2/2 base, 3 damage, 4 lost health -> 2/2.
        Assert.Equal(2, grunt.Health);
    }

    [Fact]
    public void Silence_KeepsHealthThatFitsTheNewMaximum()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Buff(wisp, 0, 2);
        game.DealDamage(null, wisp, 2); // 1/3 with 2 damage

        game.Play(TestCards.Hushbird, wisp).AssertOk();

        // Lost 2 health from the buff, damage 2 -> 0, so it survives at 1/1.
        Assert.Equal(1, wisp.Health);
        Assert.Single(game.P2().Board);
    }

    [Fact]
    public void Assassinate_DestroysAMinion()
    {
        var game = TestGame.Start();
        var ogre = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Play(TestCards.Slay, ogre).AssertOk();

        Assert.Empty(game.P2().Board);
    }
}
