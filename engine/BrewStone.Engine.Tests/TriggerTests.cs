using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class TriggerTests
{
    [Fact]
    public void Deathrattle_Draws()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.LootHoarder);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.ArcaneExplosion).AssertOk();

        Assert.Equal(hand + 1, game.P2().Hand.Count);
        Assert.Contains(game.Log, e => e is EffectTriggered { Kind: "deathrattle" });
    }

    [Fact]
    public void SilencedDeathrattle_DoesNothing()
    {
        var game = TestGame.Start();
        var hoarder = game.PutOnBoard(game.P2(), TestCards.LootHoarder);
        game.Silence(hoarder);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.ArcaneExplosion).AssertOk();

        Assert.Equal(hand, game.P2().Hand.Count);
    }

    [Fact]
    public void DeathrattleSummon_TakesTheDeadMinionsPlace()
    {
        var game = TestGame.Start();
        var left = game.PutOnBoard(game.P2(), TestCards.Wisp);
        var golem = game.PutOnBoard(game.P2(), TestCards.HarvestGolem);
        var right = game.PutOnBoard(game.P2(), TestCards.Wisp);

        game.Play(TestCards.Assassinate, golem).AssertOk();

        var board = game.P2().Board;
        Assert.Equal(3, board.Count);
        Assert.Same(left, board[0]);
        Assert.Equal(TestCards.DamagedGolem, board[1].Definition);
        Assert.Same(right, board[2]);
    }

    [Fact]
    public void KnifeJuggler_ThrowsAKnifeWhenAnotherMinionIsSummoned()
    {
        var game = TestGame.Start();

        game.Play(TestCards.KnifeJuggler).AssertOk();
        Assert.Equal(30, game.P2().Hero.Health); // not for itself

        game.Play(TestCards.Wisp).AssertOk();
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void KnifeJuggler_ResolvesAfterTheBattlecry()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.KnifeJuggler);
        var wisp = game.PutOnBoard(game.P2(), TestCards.Wisp);

        // The archer's battlecry kills the Wisp first, so the knife can only hit the hero.
        game.Play(TestCards.ElvenArcher, wisp).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Triggers_Chain()
    {
        // Harvest Golem dies -> its deathrattle summons a Damaged Golem -> Knife Juggler throws a knife.
        var game = TestGame.Start();
        // Golem first, otherwise the Juggler would already throw a knife when the Golem is summoned.
        var golem = game.PutOnBoard(game.P1(), TestCards.HarvestGolem);
        game.PutOnBoard(game.P1(), TestCards.KnifeJuggler);

        game.Play(TestCards.Assassinate, golem).AssertFails(); // can't Assassinate your own minion
        game.Play(TestCards.Fireball, golem).AssertOk();

        Assert.Equal(TestCards.DamagedGolem, game.P1().Board[0].Definition); // takes the Golem's place
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void ManaWyrm_GrowsWhenYouCastASpell()
    {
        var game = TestGame.Start();
        var wyrm = game.PutOnBoard(game.P1(), TestCards.ManaWyrm);

        game.Play(TestCards.ArcaneIntellect).AssertOk();
        game.Play(TestCards.TheCoin).AssertOk();

        Assert.Equal(3, wyrm.Attack);
    }

    [Fact]
    public void ManaWyrm_IgnoresEnemySpells()
    {
        var game = TestGame.Start();
        var wyrm = game.PutOnBoard(game.P2(), TestCards.ManaWyrm);

        game.Play(TestCards.ArcaneIntellect).AssertOk();

        Assert.Equal(1, wyrm.Attack);
    }

    [Fact]
    public void AcolyteOfPain_DrawsEvenWhenKilled()
    {
        var game = TestGame.Start();
        var acolyte = game.PutOnBoard(game.P1(), TestCards.AcolyteOfPain);
        var hand = game.P1().Hand.Count;

        game.Play(TestCards.Fireball, acolyte).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.Equal(hand + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void Armorsmith_GainsArmorForEachDamagedFriendlyMinion()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.Armorsmith);
        game.PutOnBoard(game.P1(), TestCards.Wisp);
        game.PutOnBoard(game.P1(), TestCards.Wisp);

        game.Play(TestCards.Hellfire).AssertOk();

        // Armorsmith and two Wisps took damage; the hero's own damage doesn't count.
        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Equal(27, game.P1().Hero.Health);
    }

    [Fact]
    public void CultMaster_DrawsWhenAnotherFriendlyMinionDies()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.CultMaster);
        game.PutOnBoard(game.P2(), TestCards.Wisp);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.ArcaneExplosion).AssertOk();

        Assert.Equal(hand + 1, game.P2().Hand.Count);
    }

    [Fact]
    public void CultMaster_DoesNotDrawWhenDyingAtTheSameTime()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P2(), TestCards.CultMaster);
        game.PutOnBoard(game.P2(), TestCards.Wisp);
        var hand = game.P2().Hand.Count;

        game.Play(TestCards.Hellfire).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(hand, game.P2().Hand.Count);
    }

    [Fact]
    public void HealingTotem_HealsAtEndOfTurn()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.HealingTotem);
        var yeti = game.PutOnBoard(game.P1(), TestCards.ChillwindYeti);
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
        var wisp = game.PutOnBoard(game.P1(), TestCards.Wisp);
        var leader = game.PutOnBoard(game.P1(), TestCards.RaidLeader);
        var enemy = game.PutOnBoard(game.P2(), TestCards.Wisp);

        Assert.Equal(2, wisp.Attack);
        Assert.Equal(2, leader.Attack);
        Assert.Equal(1, enemy.Attack);

        // A minion summoned later gets the bonus too.
        game.Play(TestCards.MurlocRaider).AssertOk();
        Assert.Equal(3, game.P1().Board[^1].Attack);

        game.Play(TestCards.Fireball, leader).AssertOk();
        Assert.Equal(1, wisp.Attack);
    }

    [Fact]
    public void DireWolfAlpha_BuffsOnlyAdjacentMinions()
    {
        var game = TestGame.Start();
        var a = game.PutOnBoard(game.P1(), TestCards.Wisp);
        game.PutOnBoard(game.P1(), TestCards.DireWolfAlpha);
        var b = game.PutOnBoard(game.P1(), TestCards.Wisp);

        game.Play(TestCards.Wisp, position: 0).AssertOk();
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
        var damaged = game.PutOnBoard(game.P1(), TestCards.Wisp);
        var healthy = game.PutOnBoard(game.P1(), TestCards.Wisp);
        game.DealDamage(null, damaged, 2);

        Assert.Equal(1, damaged.Health);
        Assert.Equal(3, healthy.Health);

        game.Play(TestCards.Fireball, banner).AssertOk();

        Assert.Equal(1, damaged.Health);
        Assert.Equal(1, healthy.Health);
        Assert.Equal(2, game.P1().Board.Count);
    }

    [Fact]
    public void SpellDamage_BoostsSpells()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.KoboldGeomancer);

        game.Play(TestCards.Fireball, game.P2().Hero).AssertOk();

        Assert.Equal(23, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_AddsArcaneMissiles()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.KoboldGeomancer);

        game.Play(TestCards.ArcaneMissiles).AssertOk();

        Assert.Equal(26, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_DoesNotBoostHeroPowersOrMinions()
    {
        var game = TestGame.Start();
        game.PutOnBoard(game.P1(), TestCards.KoboldGeomancer);
        game.P1().SetMana(3);

        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        game.Play(TestCards.ElvenArcher, game.P2().Hero).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Fact]
    public void SpellDamage_IsRemovedBySilence()
    {
        var game = TestGame.Start();
        var geomancer = game.PutOnBoard(game.P1(), TestCards.KoboldGeomancer);
        game.Silence(geomancer);

        game.Play(TestCards.Fireball, game.P2().Hero).AssertOk();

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

        Assert.Throws<InvalidOperationException>(() => game.Play(TestCards.ArcaneExplosion));
    }
}
