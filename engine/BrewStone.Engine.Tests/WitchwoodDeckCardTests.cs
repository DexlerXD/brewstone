using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class WitchwoodDeckCardTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();

    private static CardDatabase Load()
    {
        // Minimal printed-data fixtures. Card behavior is loaded from the repository.
        const string raw = """
            [
              { "id": "GIL_530", "name": "Murkspark Eel", "type": "MINION", "set": "GILNEAS", "cost": 2, "attack": 2, "health": 3, "collectible": true },
              { "id": "GIL_586", "name": "Earthen Might", "type": "SPELL", "set": "GILNEAS", "cost": 2, "collectible": true },
              { "id": "GIL_600", "name": "Zap!", "type": "SPELL", "set": "GILNEAS", "cost": 0, "overload": 1, "collectible": true },
              { "id": "GIL_622", "name": "Lifedrinker", "type": "MINION", "set": "GILNEAS", "cost": 4, "attack": 3, "health": 3, "collectible": true },
              { "id": "GIL_147", "name": "Cinderstorm", "type": "SPELL", "set": "GILNEAS", "cost": 3, "collectible": true },
              { "id": "GIL_664", "name": "Vex Crow", "type": "MINION", "set": "GILNEAS", "cost": 4, "attack": 3, "health": 3, "collectible": true },
              { "id": "GIL_838", "name": "Black Cat", "type": "MINION", "set": "GILNEAS", "cost": 3, "attack": 3, "health": 3, "spellDamage": 1, "collectible": true }
            ]
            """;
        var data = HearthstoneJsonConverter.Convert(raw, build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("data.json", data.Json)).Database)
            .With(("pool.json", """
                { "set": "CORE", "cards": [
                  { "id": "D_ELEMENTAL", "name": "Elemental", "type": "minion", "cost": 2, "attack": 1, "health": 2, "race": "elemental" },
                  { "id": "D_COUNTER", "name": "Counter", "type": "spell", "cost": 0, "keywords": ["secret"],
                    "triggers": [ { "on": "spellCast", "scope": "enemy", "effects": [ { "do": "counter" } ] } ] }
                ] }
                """));
    }

    private static Game Start(int deckCost = 2) => TestGame.Start(cards: Cards, format: Format,
        firstDeck: Enumerable.Repeat(TestCards.Mote with { Cost = deckCost }, 20));

    [Theory]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public void Eel_targets_and_deals_damage_only_if_the_remaining_deck_is_even(int deckCost, bool enabled)
    {
        var game = Start(deckCost);
        game.PutOnBoard(game.P1(), TestCards.Mote with { SpellDamage = 3 });
        var card = game.Give(game.P1(), Cards.Get("GIL_530"));
        game.P1().SetMana(2);
        var targeting = game.GetPlayTargeting(card.Id);
        Assert.Equal(enabled, targeting.TakesTarget);
        game.PlayCard(card.Id, enabled ? game.P2().Hero.Id : null).AssertOk();
        Assert.Equal(enabled ? 28 : 30, game.P2().Hero.Health); // Battlecry ignores Spell Damage.
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Earthen_might_buffs_any_minion_but_generates_only_for_an_elemental(bool elemental)
    {
        var game = Start();
        var target = game.PutOnBoard(game.P2(), TestCards.Brute with { Race = elemental ? Race.Elemental : Race.Beast });
        var before = game.P1().Hand.Count;
        game.Play(Cards.Get("GIL_586"), target).AssertOk();
        Assert.Equal(6, target.Attack);
        Assert.Equal(7, target.Health);
        Assert.Equal(before + (elemental ? 1 : 0), game.P1().Hand.Count);
        if (elemental) Assert.Equal("D_ELEMENTAL", game.P1().Hand.Last().Definition.Id);
    }

    [Fact]
    public void Zap_costs_zero_and_locks_a_crystal_on_the_next_turn()
    {
        var game = Start();
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        var zap = game.Give(game.P1(), Cards.Get("GIL_600"));
        game.P1().Mana = 0;
        game.PlayCard(zap.Id, target.Id).AssertOk();
        Assert.Equal(3, target.Health);
        Assert.Equal(0, game.P1().Mana);
        Assert.Equal(1, game.P1().Overload);
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        Assert.Equal(1, game.P1().LockedMana);
        Assert.Equal(0, game.P1().Overload);
    }

    [Fact]
    public void Lifedrinker_damages_enemy_and_heals_owner_without_spell_damage_scaling()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), TestCards.Mote with { SpellDamage = 3 });
        game.DealDamage(game.P2().Hero, game.P1().Hero, 5);
        game.Play(Cards.Get("GIL_622")).AssertOk();
        Assert.Equal(27, game.P2().Hero.Health);
        Assert.Equal(28, game.P1().Hero.Health);
    }

    [Fact]
    public void Cinderstorm_adds_missiles_for_spell_damage_instead_of_increasing_each_hit()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), TestCards.Mote with { SpellDamage = 2 });
        var from = game.Log.Count;
        game.Play(Cards.Get("GIL_147")).AssertOk();
        var hits = game.Log.Skip(from).OfType<DamageDealt>().ToList();
        Assert.Equal(7, hits.Count);
        Assert.All(hits, hit => Assert.Equal(1, hit.Amount));
        Assert.Equal(23, game.P2().Hero.Health);
        Assert.Equal(30, game.P1().Hero.Health);
    }

    [Fact]
    public void Vex_crow_triggers_for_own_countered_spell_but_not_opponents_spells()
    {
        var game = Start();
        game.Play(Cards.Get("GIL_664")).AssertOk();
        game.EndTurn().AssertOk();
        game.Play(Cards.Get("D_COUNTER")).AssertOk();
        game.EndTurn().AssertOk();
        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();
        Assert.Equal(30, game.P2().Hero.Health);
        Assert.Equal(2, game.P1().Board.Count);
        var generated = game.P1().Board.Last().Definition;
        Assert.Equal(2, generated.Cost);
        Assert.True(Format.Allows(generated));
        game.EndTurn().AssertOk();
        game.Play(TestCards.Blaze, game.P1().Hero).AssertOk();
        Assert.Equal(2, game.P1().Board.Count);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Black_cat_always_has_spell_damage_and_draws_only_with_an_odd_remaining_deck(int cost, bool draw)
    {
        var game = Start(cost);
        var before = game.P1().Hand.Count;
        game.Play(Cards.Get("GIL_838")).AssertOk();
        Assert.Equal(1, game.P1().SpellDamage);
        Assert.Equal(before + (draw ? 1 : 0), game.P1().Hand.Count);
        game.Silence(game.P1().Board.Single());
        Assert.Equal(0, game.P1().SpellDamage);
    }
}
