using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public sealed class HandHighlightTests
{
    private static Game Start() => TestGame.Start(cards: TestCards.Database.With(("highlight.json", """
        {"set":"TEST","cards":[
          {"id":"H_COMBO","name":"Combo","type":"spell","cost":1,"effects":[{"do":"gainArmor","amount":2,"if":"combo"}]},
          {"id":"H_OMEGA","name":"Omega","type":"spell","cost":1,"highlightIf":{"manaCrystals":{"min":10}},"effects":[{"do":"gainArmor","amount":2}]},
          {"id":"H_RANDOM","name":"Random","type":"spell","cost":1,"effects":[{"do":"gainArmor","amount":2,"if":{"not":{"chance":50}}}]}
        ]}
        """)));

    [Fact]
    public void Combo_highlight_updates_with_state_and_does_not_reveal_opponents_hand()
    {
        var game = Start(); var card = game.Give(game.P1(), game.Cards.Get("H_COMBO"));
        Assert.False(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        game.P1().CardsPlayedThisTurn.Add(TestCards.Coin);
        Assert.True(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        Assert.False(HandCardView.Build(game, card, false, false).ConditionalEffectActive);
        game.P1().CardsPlayedThisTurn.Clear();
        Assert.False(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
    }

    [Fact]
    public void Explicit_script_condition_uses_permanent_crystals()
    {
        var game = Start(); var card = game.Give(game.P1(), game.Cards.Get("H_OMEGA"));
        game.P1().SetMana(9);
        Assert.False(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        game.P1().SetMana(10); game.P1().Mana = 0;
        Assert.True(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        Assert.False(HandCardView.Build(game, card, true, true).Playable);
    }

    [Fact]
    public void Battlecry_control_condition_counts_the_minion_being_played()
    {
        var game = BoomsdayCompletionFixture.Start("standard-boomsday-release");
        game.P1().SetMana(10);
        var card = game.Give(game.P1(), game.Cards.Get("BOT_552"));
        game.PutOnBoard(game.P1(), TestCards.Brute with { Health = 7 });
        Assert.False(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        game.PutOnBoard(game.P1(), TestCards.Brute with { Health = 7 });
        Assert.True(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        game.PlayCard(card.Id).AssertOk();
        Assert.Equal(23, game.P2().Hero.Health);
    }

    [Fact]
    public void Rendering_random_conditions_does_not_advance_the_game_rng()
    {
        var game = Start(); var control = Start();
        var card = game.Give(game.P1(), game.Cards.Get("H_RANDOM"));
        for (var i = 0; i < 20; i++)
            Assert.False(HandCardView.Build(game, card, true, true).ConditionalEffectActive);
        Assert.Equal(control.Rng.Next(100000), game.Rng.Next(100000));
    }
}
