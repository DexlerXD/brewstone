using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class ReportedInteractionTests
{
    [Fact]
    public void Stolen_summon_listener_does_not_react_to_the_play_that_stole_it()
    {
        var cards = TestCards.Database.With(("control.json", """
        {"cards":[
          {"id":"R_JUGGLER","name":"Juggler","type":"minion","cost":2,"attack":2,"health":3,
           "triggers":[{"on":"minionSummoned","scope":"otherFriendlyMinion","effects":[{"do":"damage","amount":1,"to":"enemyHero"}]}]},
          {"id":"R_TECH","name":"Tech","type":"minion","cost":3,"attack":3,"health":3,
           "battlecry":[{"do":"changeControl","to":"randomEnemyMinion","if":{"enemyControls":{"min":4}}}]}
        ]}
        """));
        var game = TestGame.Start(cards: cards);
        for (var i = 0; i < 4; i++) game.PutOnBoard(game.P2(), cards.Get("R_JUGGLER"));
        var from = game.Log.Count;
        game.Play(cards.Get("R_TECH")).AssertOk();
        Assert.DoesNotContain(game.Log.Skip(from), e => e is DamageDealt);
        Assert.Equal(2, game.P1().Board.Count);
        game.Play(TestCards.Mote).AssertOk();
        Assert.Single(game.Log.Skip(from).OfType<DamageDealt>());
    }

    [Theory]
    [InlineData(Keyword.None, false)]
    [InlineData(Keyword.Charge, true)]
    [InlineData(Keyword.Rush, true)]
    public void Transforming_a_ready_minion_gives_the_new_form_summoning_sickness(Keyword keyword, bool canAttack)
    {
        var game = TestGame.Start();
        var original = game.PutOnBoard(game.P1(), TestCards.Mote);
        var enemy = game.PutOnBoard(game.P2(), TestCards.Brute);
        var transformed = game.Transform(original, TestCards.Mote with { Keywords = keyword });
        Assert.True(transformed.IsSummoningSick);
        Assert.Equal(canAttack, transformed.CanAttack);
        if (keyword == Keyword.Rush)
        {
            game.Attack(transformed.Id, game.P2().Hero.Id).AssertFails();
            game.Attack(transformed.Id, enemy.Id).AssertOk();
        }
        else if (canAttack) game.Attack(transformed.Id, game.P2().Hero.Id).AssertOk();
        else game.Attack(transformed.Id, game.P2().Hero.Id).AssertFails();
    }

    [Fact]
    public void A_stealthed_hero_loses_stealth_on_attack_even_if_damage_is_prevented()
    {
        var game = TestGame.Start();
        game.P1().Hero.IsStealthed = true;
        game.P1().Hero.TemporaryAttack = 1;
        var shield = game.PutOnBoard(game.P2(), TestCards.Brute with { Keywords = Keyword.DivineShield });
        game.Attack(game.P1().Hero.Id, shield.Id).AssertOk();
        Assert.False(game.P1().Hero.HasStealth);
        Assert.Single(game.Log.OfType<StealthLost>());
    }
}
