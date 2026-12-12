using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class RastakhanDamageTests
{
    private static CardDefinition Guard => TestCards.Brute with { InterceptsAdjacentDamage = true };

    [Theory]
    [InlineData("standard-boomsday-final", false)]
    [InlineData("standard-rastakhan-release", true)]
    [InlineData("standard-rastakhan-final", true)]
    public void Interception_begins_at_release(string id, bool enabled)
    {
        var card = CardDatabase.ForFormat(GameFormat.Get(id)).Get("TRL_535");
        Assert.Equal(enabled, card.InterceptsAdjacentDamage);
    }

    [Fact]
    public void Chain_preserves_source_and_applies_poison_only_at_the_end()
    {
        var game = TestGame.Start();
        var p = game.CurrentPlayer;
        var target = game.Summon(p, TestCards.Brute)!;
        var first = game.Summon(p, Guard)!;
        var last = game.Summon(p, Guard)!;
        var source = p.Opponent.Hero;
        Assert.Equal(2, game.DealDamage(source, target, 2, Keyword.Poisonous));
        Assert.Equal(0, target.Damage);
        Assert.Equal(0, first.Damage);
        Assert.False(first.IsPendingDestroy);
        Assert.True(last.IsPendingDestroy);
        Assert.Equal(new DamageDealt(source.Id, last.Id, 2), Assert.Single(game.Log.OfType<DamageDealt>()));

        // Hitting a guard directly cannot bounce back to it.
        game.DealDamage(null, last, 1);
        Assert.Equal(1, first.Damage);
    }

    [Fact]
    public void Older_guard_wins_then_silence_and_immunity_are_rechecked_per_hit()
    {
        var game = TestGame.Start();
        var p = game.CurrentPlayer;
        var right = game.Summon(p, Guard)!;
        var target = game.Summon(p, TestCards.Brute, 0)!;
        var left = game.Summon(p, Guard, 0)!;
        game.DealDamage(null, target, 2);
        Assert.Equal(2, right.Damage);
        game.Silence(right);
        left.Keywords |= Keyword.DivineShield;
        Assert.Equal(0, game.DealDamage(null, target, 2));
        Assert.False(left.HasKeyword(Keyword.DivineShield));
        left.IsImmune = true;
        Assert.Equal(0, game.DealDamage(null, target, 2));
        Assert.Equal(0, left.Damage);
        Assert.Equal(0, target.Damage);
        game.Silence(left);
        game.DealDamage(null, target, 1);
        Assert.Equal(1, target.Damage);
    }
}
