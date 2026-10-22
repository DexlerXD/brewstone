using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class TriggerTests
{
    [Fact]
    public void Deathrattle_Draws()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.Scavenger);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.Shockwave).AssertOk();

        Assert.Equal(hand + 1, game.P2().Hand.Count);
        Assert.Contains(game.Log, e => e is EffectTriggered { Kind: "deathrattle" });
    }

    [Fact]
    public void SilencedDeathrattle_DoesNothing()
    {
        var game = TestGame.Start();
        var hoarder = game.PutOnBoard(game.P2(), TestCards.Scavenger);
        game.Silence(hoarder);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.Shockwave).AssertOk();

        Assert.Equal(hand, game.P2().Hand.Count);
    }

    [Fact]
    public void DeathrattleSummon_TakesTheDeadMinionsPlace()
    {
        var game = TestGame.Start();
        var left = game.PutOnBoard(game.P2(), TestCards.Mote);
        var golem = game.PutOnBoard(game.P2(), TestCards.ScrapGolem);
        var right = game.PutOnBoard(game.P2(), TestCards.Mote);

        game.Play(TestCards.Slay, golem).AssertOk();

        var board = game.P2().Board;
        Assert.Equal(3, board.Count);
        Assert.Same(left, board[0]);
        Assert.Equal(TestCards.BrokenGolem, board[1].Definition);
        Assert.Same(right, board[2]);
    }

    [Fact]
    public void KnifeJuggler_ThrowsAKnifeWhenAnotherMinionIsSummoned()
    {
        var game = TestGame.Start();

        game.Play(TestCards.Juggler).AssertOk();
        Assert.Equal(30, game.P2().Hero.Health); // not for itself

        game.Play(TestCards.Mote).AssertOk();
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void KnifeJuggler_ResolvesAfterTheBattlecry()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Juggler);
        var wisp = game.PutOnBoard(game.P2(), TestCards.Mote);

        // The archer's battlecry kills the Wisp first, so the knife can only hit the hero.
        game.Play(TestCards.Archer, wisp).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Triggers_Chain()
    {
        // Harvest Golem dies -> its deathrattle summons a Damaged Golem -> Knife Juggler throws a knife.
        var game = TestGame.Start();
        // Golem first, otherwise the Juggler would already throw a knife when the Golem is summoned.
        var golem = game.PutOnBoard(game.P1(), TestCards.ScrapGolem);
        game.PutOnBoard(game.P1(), TestCards.Juggler);

        game.Play(TestCards.Slay, golem).AssertFails(); // can't Assassinate your own minion
        game.Play(TestCards.Blaze, golem).AssertOk();

        Assert.Equal(TestCards.BrokenGolem, game.P1().Board[0].Definition); // takes the Golem's place
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void ManaWyrm_GrowsWhenYouCastASpell()
    {
        var game = TestGame.Start();
        var wyrm = game.PutOnBoard(game.P1(), TestCards.SpellEater);

        game.Play(TestCards.Insight).AssertOk();
        game.Play(TestCards.Coin).AssertOk();

        Assert.Equal(3, wyrm.Attack);
    }

    [Fact]
    public void ManaWyrm_IgnoresEnemySpells()
    {
        var game = TestGame.Start();
        var wyrm = game.PutOnBoard(game.P2(), TestCards.SpellEater);

        game.Play(TestCards.Insight).AssertOk();

        Assert.Equal(1, wyrm.Attack);
    }

    [Fact]
    public void AcolyteOfPain_DrawsEvenWhenKilled()
    {
        var game = TestGame.Start();
        var acolyte = game.PutOnBoard(game.P1(), TestCards.Sufferer);
        var hand = game.P1().Hand.Count;

        game.Play(TestCards.Blaze, acolyte).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.Equal(hand + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void Armorsmith_GainsArmorForEachDamagedFriendlyMinion()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Smith);
        game.PutOnBoard(game.P1(), TestCards.Mote);
        game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Play(TestCards.Inferno).AssertOk();

        // Armorsmith and two Wisps took damage; the hero's own damage doesn't count.
        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Equal(27, game.P1().Hero.Health);
    }

    [Fact]
    public void CultMaster_DrawsWhenAnotherFriendlyMinionDies()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.Mourner);
        game.PutOnBoard(game.P2(), TestCards.Mote);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.Shockwave).AssertOk();

        Assert.Equal(hand + 1, game.P2().Hand.Count);
    }

    [Fact]
    public void CultMaster_DoesNotDrawWhenDyingAtTheSameTime()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.Mourner);
        game.PutOnBoard(game.P2(), TestCards.Mote);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.Inferno).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(hand, game.P2().Hand.Count);
    }

    [Fact]
    public void HealingTotem_HealsAtEndOfTurn()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.MendingTotem);
        var yeti = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.DealDamage(null, yeti, 3);

        game.EndTurn();
        Assert.Equal(3, yeti.Health);

        // Only at the end of its owner's turn.
        game.EndTurn();
        Assert.Equal(3, yeti.Health);
        game.EndTurn();
        Assert.Equal(4, yeti.Health);
    }

    [Fact]
    public void RaidLeader_BuffsOtherFriendlyMinionsWhileAlive()
    {
        var game = TestGame.Start();
        var wisp = game.PutOnBoard(game.P1(), TestCards.Mote);
        var leader = game.PutOnBoard(game.P1(), TestCards.Captain);
        var enemy = game.PutOnBoard(game.P2(), TestCards.Mote);

        Assert.Equal(2, wisp.Attack);
        Assert.Equal(2, leader.Attack);
        Assert.Equal(1, enemy.Attack);

        // A minion summoned later gets the bonus too.
        game.Play(TestCards.Footman).AssertOk();
        Assert.Equal(3, game.P1().Board[^1].Attack);

        game.Play(TestCards.Blaze, leader).AssertOk();
        Assert.Equal(1, wisp.Attack);
    }

    [Fact]
    public void DireWolfAlpha_BuffsOnlyAdjacentMinions()
    {
        var game = TestGame.Start();
        var a = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.PutOnBoard(game.P1(), TestCards.PackLeader);
        var b = game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Play(TestCards.Mote, position: 0).AssertOk();
        var c = game.P1().Board[0];

        Assert.Equal(1, c.Attack);
        Assert.Equal(2, a.Attack);
        Assert.Equal(2, b.Attack);
    }

    [Fact]
    public void LosingHealthAura_KeepsCurrentHealthIfItFits()
    {
        var cards = TestCards.With("""
            { "id": "T_BANNER", "name": "Banner", "type": "minion", "cost": 1, "attack": 0, "health": 1,
              "auras": [ { "health": 2, "to": "otherFriendlyMinions" } ] }
            """);
        var game = TestGame.Start(cards: cards);
        var banner = game.PutOnBoard(game.P1(), cards.Get("T_BANNER"));
        var damaged = game.PutOnBoard(game.P1(), TestCards.Mote);
        var healthy = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.DealDamage(null, damaged, 2);

        Assert.Equal(1, damaged.Health);
        Assert.Equal(3, healthy.Health);

        game.Play(TestCards.Blaze, banner).AssertOk();

        Assert.Equal(1, damaged.Health);
        Assert.Equal(1, healthy.Health);
        Assert.Equal(2, game.P1().Board.Count);
    }

    [Fact]
    public void SpellDamage_BoostsSpells()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Apprentice);

        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();

        Assert.Equal(23, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_AddsArcaneMissiles()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Apprentice);

        game.Play(TestCards.Missiles).AssertOk();

        Assert.Equal(26, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_DoesNotBoostHeroPowersOrMinions()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Apprentice);
        game.P1().SetMana(3);

        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        game.Play(TestCards.Archer, game.P2().Hero).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_IsRemovedBySilence()
    {
        var game = TestGame.Start();
        var geomancer = game.PutOnBoard(game.P1(), TestCards.Apprentice);
        game.Silence(geomancer);

        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();

        Assert.Equal(24, game.P2().Hero.Health);
    }

    [Fact]
    public void InfiniteLoop_IsStopped()
    {
        // A minion that damages itself whenever it takes damage would never stop.
        var cards = TestCards.With("""
            { "id": "T_LOOP", "name": "Masochist", "type": "minion", "cost": 1, "attack": 1, "health": 30,
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [
                { "do": "heal", "amount": 1, "to": "self" },
                { "do": "damage", "amount": 1, "to": "self" } ] } ] }
            """);
        var game = TestGame.Start(cards: cards);
        game.PutOnBoard(game.P2(), cards.Get("T_LOOP"));

        Assert.Throws<InvalidOperationException>(() => game.Play(TestCards.Shockwave));
    }
}
