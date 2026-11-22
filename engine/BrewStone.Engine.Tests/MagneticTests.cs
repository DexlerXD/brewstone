using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public sealed class MagneticTests
{
    private static readonly CardDefinition Host = TestCards.Brute with { Race = Race.Mechanical };
    private static readonly CardDefinition Attachment = TestCards.Mote with
    {
        Race = Race.Mechanical,
        Keywords = Keyword.Magnetic | Keyword.Taunt,
        Cost = 2,
    };

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Invalid_attachment_leaves_the_card_mana_and_log_untouched(int position)
    {
        var game = TestGame.Start();
        var player = game.P1();
        player.SetMana(2);
        var host = game.PutOnBoard(player, Host);
        game.PutOnBoard(player, TestCards.Brute);
        game.PutOnBoard(player, Host with { StartsDormant = true });
        var card = game.Give(player, Attachment);
        var before = game.Log.Count;

        game.PlayCard(card.Id, position: position, magnetize: true).AssertFails("Cannot magnetize");

        Assert.Contains(card, player.Hand);
        Assert.Equal(2, player.Mana);
        Assert.Equal(before, game.Log.Count);
        game.PlayCard(card.Id, position: 0, magnetize: true).AssertOk();
        Assert.Equal(host.Id, Assert.Single(game.Log.Skip(before).OfType<MinionMagnetized>()).TargetMinionId);
    }

    [Fact]
    public void Attachment_preserves_hand_buffs_and_both_deathrattles()
    {
        var game = TestGame.Start();
        var player = game.P1();
        player.SetMana(2);
        var host = game.PutOnBoard(player, Host with { Race = Race.All });
        var card = game.Give(player, Attachment with
        {
            Deathrattle = new[] { new DamageEffect { Amount = 1, To = Selector.EnemyHero } },
        });
        game.BuffInHand(card, 1, 2);
        game.GiveDeathrattle(card, new[] { new DamageEffect { Amount = 2, To = Selector.EnemyHero } });
        var before = game.Log.Count;

        var handCard = GameView.Build(game, player.Index).Me.Hand.Single(c => c.Id == card.Id);
        Assert.True(handCard.Playable);
        Assert.Equal(new[] { host.Id }, handCard.MagneticTargets);
        game.PlayCard(card.Id, magnetize: true).AssertOk();

        Assert.Same(host, Assert.Single(player.Board));
        Assert.Equal(Host.Attack + Attachment.Attack + 1, host.Attack);
        Assert.Equal(Host.Health + Attachment.Health + 2, host.Health);
        Assert.True(host.HasKeyword(Keyword.Taunt));
        Assert.DoesNotContain(game.Log.Skip(before), e => e is MinionSummoned);
        var enemyHero = player.Opponent.Hero;
        var health = enemyHero.Health;
        game.Destroy(host);
        game.Settle();
        Assert.Equal(health - 3, enemyHero.Health);
    }

    [Theory]
    [InlineData("standard-boomsday-release")]
    [InlineData("standard-boomsday-final")]
    public void A_full_board_blocks_magnetic_plays_in_both_boomsday_formats(string formatId)
    {
        var game = TestGame.Start(format: GameFormat.Get(formatId));
        var player = game.P1();
        player.SetMana(2);
        for (var i = 0; i < Player.MaxBoardSize; i++)
            game.PutOnBoard(player, Host);
        var card = game.Give(player, Attachment);
        var before = game.Log.Count;

        var handCard = GameView.Build(game, player.Index).Me.Hand.Single(c => c.Id == card.Id);
        Assert.False(handCard.Playable);
        Assert.Empty(handCard.MagneticTargets);
        game.PlayCard(card.Id, position: 0, magnetize: true).AssertFails("Your board is full");
        Assert.Equal(before, game.Log.Count);
        Assert.Equal(2, player.Mana);
        Assert.Contains(card, player.Hand);
    }

    [Fact]
    public void Magnetic_card_can_still_be_summoned_as_its_own_minion()
    {
        var game = TestGame.Start();
        var player = game.P1();
        player.SetMana(2);
        var host = game.PutOnBoard(player, Host);
        var card = game.Give(player, Attachment);

        game.PlayCard(card.Id, position: 0).AssertOk();

        Assert.Equal(new[] { card.Id, host.Id }, player.Board.Select(m => m.Id));
        Assert.Equal(Host.Attack, host.Attack);
        Assert.DoesNotContain(game.Log, e => e is MinionMagnetized);
    }
}
