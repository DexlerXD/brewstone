using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class RastakhanBalanceTests
{
    private static Game Start(string id)
    {
        var format = GameFormat.Get(id);
        var cost = format.Build == "28855" ? 1 : 2;
        var cards = CardDatabase.ForFormat(format).WithCardData(("balance.json", $$"""
            {"build":"{{format.Build}}","cards":[
              {"id":"GIL_813","name":"Copy","type":"spell","cost":3},
              {"id":"ICC_466","name":"Pair","type":"minion","cost":4,"attack":2,"health":3,"keywords":["taunt"]},
              {"id":"ICC_221","name":"Drain","type":"spell","cost":{{cost}}},
              {"id":"LOOT_542","name":"Returning","type":"weapon","cost":1,"attack":1,"durability":3}
            ]}
            """)).Database;
        return TestGame.Start(cards: TestCards.On(cards), format: format);
    }

    [Theory]
    [InlineData("standard-boomsday-final", false)]
    [InlineData("standard-rastakhan-release", true)]
    [InlineData("standard-rastakhan-final", true)]
    public void Replacements_join_the_death_batch_in_play_order_from_12_4(string id, bool deferred)
    {
        var g = Start(id);
        var p = g.P1();
        var victim = g.PutOnBoard(p, TestCards.Mote);
        var first = g.EquipWeapon(p, g.Cards.Get("LOOT_542"));
        g.Settle();
        g.Destroy(victim);
        var second = g.EquipWeapon(p, g.Cards.Get("T_GREATAXE"));
        var third = g.EquipWeapon(p, g.Cards.Get("T_DAGGER"));
        Assert.Equal(deferred ? 0 : 2, p.DestroyedWeapons.Count);
        g.Settle();
        Assert.Same(third, p.Weapon);
        Assert.Equal(new[] { first.Id, second.Id }, g.Log.OfType<WeaponDestroyed>().Select(e => e.WeaponId));
        var events = g.Log.ToList();
        Assert.Equal(deferred, events.FindIndex(e => e is MinionDied) < events.FindIndex(e => e is WeaponDestroyed));
        Assert.Single(p.Deck, c => c.Definition.Id == "LOOT_542");
    }

    [Theory]
    [InlineData("standard-rastakhan-release", true)]
    [InlineData("standard-rastakhan-final", false)]
    public void Vivid_copy_health_and_healing_depend_on_patch(string id, bool damaged)
    {
        var g = Start(id);
        var original = g.PutOnBoard(g.P1(), TestCards.Brute);
        g.Buff(original, 2, 3);
        g.DealDamage(null, original, 2);
        g.Settle();
        g.Play(g.Cards.Get("GIL_813"), original).AssertOk();
        var copy = g.P1().Board.Last();
        Assert.Equal(1, copy.Health);
        Assert.Equal(original.Attack, copy.Attack);
        Assert.Equal(damaged, copy.IsDamaged);
        Assert.Equal(damaged ? 7 : 0, g.Heal(null, copy, 10));
        Assert.Equal(6, original.Health);
        Assert.Single(g.Log.OfType<DamageDealt>());
    }

    [Theory]
    [InlineData("standard-rastakhan-release", 4, 5)]
    [InlineData("standard-rastakhan-final", 2, 3)]
    public void Chain_gang_stops_copying_buffs(string id, int attack, int health)
    {
        var g = Start(id);
        var p = g.P1();
        var card = g.Give(p, g.Cards.Get("ICC_466"));
        g.BuffInHand(card, 2, 2);
        p.SetMana(4);
        g.PlayCard(card.Id).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.Equal((4, 5), (p.Board[0].Attack, p.Board[0].Health));
        Assert.Equal((attack, health), (p.Board[1].Attack, p.Board[1].Health));
        Assert.All(p.Board, m => Assert.True(m.HasKeyword(Keyword.Taunt)));
    }

    [Theory]
    [InlineData("standard-rastakhan-release", true)]
    [InlineData("standard-rastakhan-final", false)]
    public void Poison_expires_even_if_the_weapon_was_shuffled(string id, bool permanent)
    {
        var g = Start(id);
        var p = g.P1();
        var w = g.EquipWeapon(p, g.Cards.Get("LOOT_542"));
        g.Play(g.Cards.Get("ICC_221")).AssertOk();
        Assert.True(w.HasKeyword(Keyword.Lifesteal));
        g.DestroyWeapon(p);
        g.Settle();
        var card = Assert.Single(p.Deck, c => c.Definition.Id == "LOOT_542");
        Assert.True(g.GetCardKeywords(card).HasFlag(Keyword.Lifesteal));
        g.EndTurn().AssertOk();
        Assert.Equal(permanent, g.GetCardKeywords(card).HasFlag(Keyword.Lifesteal));
        Assert.DoesNotContain(card.Enchantments, e => e.ThisTurn);
    }

    [Theory]
    [InlineData("standard-rastakhan-release", true)]
    [InlineData("standard-rastakhan-final", false)]
    public void Equipped_weapon_keeps_permanent_keywords(string id, bool permanent)
    {
        var g = Start(id);
        var p = g.P1();
        var w = g.EquipWeapon(p, g.Cards.Get("T_GREATAXE"));
        g.GiveWeaponKeywords(w, Keyword.Poisonous);
        g.Play(g.Cards.Get("ICC_221")).AssertOk();
        g.DealDamage(null, p.Hero, 8);
        g.Attack(p.Hero.Id, g.P2().Hero.Id).AssertOk();
        Assert.Equal(27, p.Hero.Health);
        g.EndTurn().AssertOk();
        Assert.Equal(permanent, w.HasKeyword(Keyword.Lifesteal));
        Assert.True(w.HasKeyword(Keyword.Poisonous));
    }
}
