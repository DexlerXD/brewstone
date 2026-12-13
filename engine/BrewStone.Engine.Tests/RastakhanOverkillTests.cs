using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class RastakhanOverkillTests
{
    private static readonly CardDatabase Cards = TestCards.On(
        CardDatabase.ForFormat(GameFormat.Get("standard-rastakhan-release")).WithCardData(("fixture.json", """
        {"build":"27845","cards":[
          {"id":"TRL_010","name":"Guard","type":"minion","cost":4,"attack":3,"health":5},
          {"id":"TRL_015","name":"Reader","type":"minion","cost":4,"attack":5,"health":3},
          {"id":"TRL_020","name":"Caller","type":"minion","cost":5,"attack":3,"health":4},
          {"id":"TRL_020t","name":"Token","type":"minion","cost":1,"attack":1,"health":1,"vanilla":true,"collectible":false},
          {"id":"TRL_232","name":"Caller B","type":"minion","cost":7,"attack":7,"health":7},
          {"id":"TRL_232t","name":"Token B","type":"minion","cost":5,"attack":5,"health":5,"vanilla":true,"collectible":false},
          {"id":"TRL_304","name":"Tool","type":"weapon","cost":5,"attack":3,"durability":1},
          {"id":"TRL_506","name":"Bird","type":"minion","cost":1,"attack":1,"health":1},
          {"id":"TRL_521","name":"Caller C","type":"minion","cost":5,"attack":3,"health":3},
          {"id":"TRL_528","name":"Doubler","type":"minion","cost":7,"attack":5,"health":10},
          {"id":"TRL_542","name":"Caller D","type":"minion","cost":9,"attack":7,"health":7}
        ]}
        """)).Database);

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 0)]
    [InlineData(6, 3)]
    public void Excess_is_measured_per_hit_before_poison_and_deferred_triggers(int damage, int armor)
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        var source = g.Summon(g.P1(), Cards.Get("TRL_010"))!;
        var target = g.Summon(g.P2(), TestCards.Brute)!;
        g.DealDamage(source, target, damage, Keyword.Poisonous);
        g.DealDamage(source, target, 10);
        g.Settle();
        Assert.Equal(armor, g.P1().Hero.Armor);
    }

    [Fact]
    public void Shield_silence_and_opponents_turn_prevent_rewards()
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        var source = g.Summon(g.P1(), Cards.Get("TRL_010"))!;
        var target = g.Summon(g.P2(), Cards.Get("TRL_010"))!;
        target.Keywords |= Keyword.DivineShield;
        g.DealDamage(source, target, 9);
        g.Settle();
        g.Silence(source);
        g.DealDamage(source, target, 9);
        g.DealDamage(target, source, 9);
        g.Settle();
        Assert.Equal(0, g.P1().Hero.Armor);
        Assert.Equal(0, g.P2().Hero.Armor);
    }

    [Theory]
    [InlineData("TRL_020", "TRL_020t", 2)]
    [InlineData("TRL_232", "TRL_232t", 1)]
    [InlineData("TRL_521", "TRL_521", 1)]
    public void Combat_summons(string id, string token, int count)
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        var source = g.Summon(g.P1(), Cards.Get(id))!;
        g.ForceAttack(source, g.Summon(g.P2(), TestCards.Mote)!);
        g.Settle();
        Assert.Equal(count, g.P1().Board.Count(m => m != source && m.Definition.Id == token));
    }

    [Fact]
    public void Last_swing_buffs_one_card()
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        g.EquipWeapon(g.P1(), Cards.Get("TRL_304"));
        var target = g.Summon(g.P2(), TestCards.Mote)!;
        g.Attack(g.P1().Hero.Id, target.Id).AssertOk();
        Assert.Null(g.P1().Weapon);
        var buffed = Assert.Single(g.P1().Hand, c => c.BuffAttack != 0);
        Assert.Equal((2, 2), (buffed.BuffAttack, buffed.BuffHealth));
    }

    [Theory]
    [InlineData("TRL_506", 6)]
    [InlineData("TRL_528", 10)]
    public void Attack_bonus_applies_only_to_source(string id, int expected)
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        var source = g.Summon(g.P1(), Cards.Get(id))!;
        var other = g.Summon(g.P1(), Cards.Get(id))!;
        g.DealDamage(source, g.Summon(g.P2(), TestCards.Mote)!, 2);
        g.Settle();
        Assert.Equal(expected, source.Attack);
        Assert.Equal(other.Definition.Attack, other.Attack);
    }

    [Fact]
    public void Draw_and_summon_from_hand()
    {
        var g = TestGame.Start(cards: Cards, format: GameFormat.Get("standard-rastakhan-release"));
        var p = g.P1();
        var count = p.Hand.Count;
        g.ForceAttack(g.Summon(p, Cards.Get("TRL_015"))!, g.Summon(g.P2(), TestCards.Mote)!);
        g.Settle();
        Assert.Equal(count + 2, p.Hand.Count);
        var beast = TestCards.Brute with { Race = Race.Beast };
        g.AddToHand(p, beast);
        g.ForceAttack(g.Summon(p, Cards.Get("TRL_542"))!, g.Summon(g.P2(), TestCards.Mote)!);
        g.Settle();
        Assert.Contains(p.Board, m => m.Definition == beast);
        Assert.Equal(count + 2, p.Hand.Count);
    }
}
