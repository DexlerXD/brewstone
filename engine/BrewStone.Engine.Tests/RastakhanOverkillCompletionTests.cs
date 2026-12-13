using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class RastakhanOverkillCompletionTests
{
    private static readonly Dictionary<string, CardDatabase> Snapshots = new[] { "release", "final" }
        .ToDictionary(key => key, key =>
        {
            var format = GameFormat.Get("standard-rastakhan-" + key);
            return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("fixture.json", $$"""
            {"build":"{{format.Build}}","cards":[
              {"id":"TRL_012","name":"Smash","type":"spell","cost":1},
              {"id":"TRL_317","name":"Wave","type":"spell","cost":5,"class":"mage","set":"TROLL","collectible":true},
              {"id":"TRL_325","name":"Tool","type":"weapon","cost":6,"attack":4,"durability":4},
              {"id":"TRL_329","name":"Runner","type":"minion","cost":8,"attack":5,"health":5,"keywords":["rush"]},
              {"id":"TRL_347","name":"Arrow","type":"spell","cost":5},
              {"id":"TRL_347t","name":"Token","type":"minion","cost":5,"attack":5,"health":5,"collectible":false,"vanilla":true},
              {"id":"CS2_050","name":"A","type":"minion","cost":1,"attack":1,"health":1,"vanilla":true},
              {"id":"CS2_051","name":"B","type":"minion","cost":1,"attack":0,"health":2,"vanilla":true},
              {"id":"NEW1_009","name":"C","type":"minion","cost":1,"attack":0,"health":2},
              {"id":"CS2_052","name":"D","type":"minion","cost":1,"attack":0,"health":2,"vanilla":true}
            ]}
            """)).Database);
        });

    [Theory]
    [InlineData("release")]
    [InlineData("final")]
    public void Wave_rewards_both_sides_but_not_exact_lethal_or_shield(string key)
    {
        var cards = Snapshots[key];
        var g = TestGame.Start(cards: cards, format: GameFormat.Get("standard-rastakhan-" + key));
        var p = g.P1();
        g.Summon(p, TestCards.Mote);
        g.Summon(g.P2(), TestCards.Mote);
        g.Summon(g.P2(), TestCards.Mote with { Health = 2 });
        g.Summon(g.P2(), TestCards.Mote)!.Keywords |= Keyword.DivineShield;
        var before = p.Hand.Count;
        g.Play(cards.Get("TRL_317")).AssertOk();
        Assert.Equal(before + 2, p.Hand.Count);
        Assert.All(p.Hand.Skip(before), c =>
        {
            Assert.Equal(CardType.Spell, c.Definition.Type);
            Assert.Equal(CardClass.Mage, c.Definition.Class);
        });
        Assert.Single(g.P2().Board);
    }

    [Theory]
    [InlineData("release")]
    [InlineData("final")]
    public void Targeted_spells_require_excess_and_use_the_correct_tokens(string key)
    {
        var cards = Snapshots[key];
        var g = TestGame.Start(cards: cards, format: GameFormat.Get("standard-rastakhan-" + key));
        var p = g.P1();
        g.Play(cards.Get("TRL_347"), g.Summon(g.P2(), TestCards.Mote with { Health = 3 })).AssertOk();
        Assert.Empty(p.Board);
        g.Play(cards.Get("TRL_347"), g.Summon(g.P2(), TestCards.Mote)).AssertOk();
        Assert.Equal("TRL_347t", Assert.Single(p.Board).Definition.Id);
        g.Play(cards.Get("TRL_012"), g.Summon(g.P2(), TestCards.Mote)).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.Contains(p.Board.Last().Definition.Id, new[] { "CS2_050", "CS2_051", "NEW1_009", "CS2_052" });
    }

    [Theory]
    [InlineData("release")]
    [InlineData("final")]
    public void Extra_swings_preserve_attack_history_and_expire(string key)
    {
        var cards = Snapshots[key];
        var g = TestGame.Start(cards: cards, format: GameFormat.Get("standard-rastakhan-" + key));
        var p = g.P1();
        g.EquipWeapon(p, cards.Get("TRL_325"));
        for (var i = 1; i <= 2; i++)
        {
            g.Attack(p.Hero.Id, g.Summon(g.P2(), TestCards.Mote)!.Id).AssertOk();
            Assert.Equal(i, p.Hero.AttacksThisTurn);
            Assert.True(p.Hero.CanAttack);
        }
        g.Attack(p.Hero.Id, g.P2().Hero.Id).AssertOk();
        Assert.False(p.Hero.CanAttack);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(1, p.Hero.MaxAttacksPerTurn);
    }

    [Theory]
    [InlineData("release")]
    [InlineData("final")]
    public void Only_the_drawn_rush_minion_gets_the_buff(string key)
    {
        var cards = Snapshots[key];
        var runner = cards.Get("TRL_329");
        var g = TestGame.Start(TestGame.Motes(12).Append(runner), cards: cards, format: GameFormat.Get("standard-rastakhan-" + key));
        var p = g.P1();
        var source = g.Summon(p, runner)!;
        var before = p.Hand.Count;
        for (var i = 0; i < 2; i++)
            g.ForceAttack(source, g.Summon(g.P2(), TestCards.Mote)!);
        g.Settle();
        Assert.Equal(before + 1, p.Hand.Count);
        var drawn = Assert.Single(p.Hand, c => c.Definition == runner);
        Assert.Equal((5, 5), (drawn.BuffAttack, drawn.BuffHealth));
    }

    [Theory]
    [InlineData("release")]
    [InlineData("final")]
    public void Spell_damage_counts_and_overkill_uses_the_redirected_recipient(string key)
    {
        var cards = Snapshots[key];
        var g = TestGame.Start(cards: cards, format: GameFormat.Get("standard-rastakhan-" + key));
        var p = g.P1();
        g.PutOnBoard(p, TestCards.Brute with { SpellDamage = 1 });
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.PutOnBoard(g.P2(), TestCards.Brute with { Health = 3, InterceptsAdjacentDamage = true });
        g.Play(cards.Get("TRL_347"), target).AssertOk();
        Assert.Equal(0, target.Damage);
        Assert.Single(p.Board, m => m.Definition.Id == "TRL_347t");
    }
}
