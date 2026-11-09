using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public class RushEchoTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = TestCards.On(CardDatabase.ForFormat(Format)).With(("rush-echo.json", """
        { "set": "GILNEAS", "cards": [
          { "id": "R_RUNNER", "name": "Runner", "type": "minion", "cost": 1, "attack": 2, "health": 6, "keywords": ["rush"] },
          { "id": "R_ECHO", "name": "Repeater", "type": "minion", "cost": 2, "attack": 2, "health": 3, "keywords": ["rush", "echo"] },
          { "id": "R_SPELL", "name": "Pulse", "type": "spell", "cost": 1, "keywords": ["echo"],
            "effects": [ { "do": "damage", "amount": 1, "to": "enemyHero" } ] },
          { "id": "R_AURA", "name": "Discount", "type": "minion", "cost": 1, "attack": 1, "health": 4,
            "costAuras": [ { "amount": -1, "where": { "type": "spell" } } ] },
          { "id": "R_SWEEP", "name": "Sweep", "type": "spell", "cost": 1, "keywords": ["echo"],
            "effects": [ { "do": "damage", "amount": 1, "to": "allMinions" } ] },
          { "id": "R_DEATH", "name": "Death", "type": "minion", "cost": 1, "attack": 1, "health": 1,
            "deathrattle": [ { "do": "addToHand", "card": "T_MOTE" } ] },
          { "id": "R_FILL", "name": "Fill", "type": "spell", "cost": 1, "keywords": ["echo"],
            "effects": [ { "do": "addToHand", "card": "T_MOTE", "count": 2 } ] },
          { "id": "R_COUNTER", "name": "Counter", "type": "spell", "cost": 0, "keywords": ["secret"],
            "triggers": [ { "on": "spellCast", "scope": "enemy", "effects": [ { "do": "counter" } ] } ] },
          { "id": "R_CAST", "name": "Cast", "type": "spell", "cost": 0,
            "effects": [ { "do": "castRandomSpell", "where": { "id": "R_SPELL" } } ] }
        ] }
        """));

    private static Game Start() => TestGame.Start(cards: Cards, format: Format, firstDeck: Array.Empty<CardDefinition>());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rush_attacks_minions_immediately_but_heroes_only_next_turn(bool played)
    {
        var game = Start();
        if (played) game.Play(Cards.Get("R_RUNNER")).AssertOk();
        else game.PutOnBoard(game.P1(), Cards.Get("R_RUNNER"), ready: false);
        var runner = Assert.Single(game.P1().Board);
        var enemy = game.PutOnBoard(game.P2(), TestCards.Mote);
        var view = GameView.Build(game, 0).Me.Board.Single();
        Assert.True(view.CanAttack);
        Assert.False(view.Sleeping);
        Assert.Equal(new[] { enemy.Id }, view.AttackTargets);
        game.Attack(runner.Id, game.P2().Hero.Id).AssertFails();
        game.Attack(runner.Id, enemy.Id).AssertOk();
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        game.Attack(runner.Id, game.P2().Hero.Id).AssertOk();
    }

    [Fact]
    public void Rush_respects_taunt_stealth_and_windfury_attack_limits()
    {
        var game = Start();
        var runner = game.PutOnBoard(game.P1(), Cards.Get("R_RUNNER"), ready: false);
        game.GiveKeywords(runner, Keyword.Windfury);
        var taunt = game.PutOnBoard(game.P2(), TestCards.Mote with { Id = "TAUNT", Keywords = Keyword.Taunt });
        var other = game.PutOnBoard(game.P2(), TestCards.Mote);
        var hidden = game.PutOnBoard(game.P2(), TestCards.Mote with { Id = "HIDDEN", Keywords = Keyword.Stealth });
        game.Attack(runner.Id, other.Id).AssertFails();
        game.Attack(runner.Id, hidden.Id).AssertFails();
        game.Attack(runner.Id, taunt.Id).AssertOk();
        game.Attack(runner.Id, other.Id).AssertOk();
        Assert.False(runner.CanAttack);
        Assert.Equal(2, runner.AttacksThisTurn);
    }

    [Fact]
    public void Charge_overrides_rush_but_explicit_hero_attack_bans_still_apply()
    {
        var game = Start();
        var runner = game.PutOnBoard(game.P1(), Cards.Get("R_RUNNER"), ready: false);
        game.GiveKeywords(runner, Keyword.Charge);
        Assert.Contains(game.P2().Hero, game.GetValidAttackTargets(runner));
        runner.CantAttackHeroesThisTurn = true;
        game.Attack(runner.Id, game.P2().Hero.Id).AssertFails();
        runner.CantAttackHeroesThisTurn = false;
        game.Attack(runner.Id, game.P2().Hero.Id).AssertOk();
    }

    [Fact]
    public void Silence_removes_rush_and_freeze_and_cant_attack_are_not_bypassed()
    {
        var game = Start();
        var runner = game.PutOnBoard(game.P1(), Cards.Get("R_RUNNER"), ready: false);
        game.Freeze(runner);
        Assert.False(runner.CanAttack);
        game.Silence(runner);
        Assert.False(runner.CanAttack); // Still summoning sick after losing Rush.
        Assert.True(GameView.Build(game, 0).Me.Board.Single().Sleeping);
        game.GiveKeywords(runner, Keyword.Rush | Keyword.CantAttack);
        Assert.False(runner.CanAttack);
        game.Silence(runner);
        game.GiveKeywords(runner, Keyword.Rush);
        Assert.True(runner.CanAttack);
    }

    [Fact]
    public void Taking_control_gives_rush_minion_restricted_readiness()
    {
        var game = Start();
        var runner = game.PutOnBoard(game.P2(), Cards.Get("R_RUNNER"));
        game.ChangeControl(runner, game.P1());
        Assert.True(runner.CanAttack);
        game.Attack(runner.Id, game.P2().Hero.Id).AssertFails();
        var target = game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Attack(runner.Id, target.Id).AssertOk();
    }

    [Fact]
    public void Echo_minion_returns_plain_copy_and_bounced_minion_is_not_temporary()
    {
        var game = Start();
        var original = game.Give(game.P1(), Cards.Get("R_ECHO"));
        original.BuffAttack = 4; original.BuffHealth = 4; original.CostChange = -1;
        game.P1().SetMana(10);
        game.PlayCard(original.Id).AssertOk();
        var minion = Assert.Single(game.P1().Board);
        Assert.Equal(6, minion.Attack);
        var echo = Assert.Single(game.P1().Hand);
        Assert.NotEqual(original.Id, echo.Id);
        Assert.Equal(0, echo.BuffAttack);
        Assert.Equal(0, echo.BuffHealth);
        Assert.Equal(2, game.GetCost(echo));
        Assert.False(echo.StartedInDeck);
        Assert.Equal("R_ECHO", echo.CreatedBy);
        game.PlayCard(echo.Id).AssertOk();
        Assert.Equal(2, game.P1().Board.Last().Attack);
        echo = Assert.Single(game.P1().Hand);
        var bounced = game.ReturnToHand(minion)!;
        game.EndTurn().AssertOk();
        Assert.Contains(bounced, game.P1().Hand);
        Assert.DoesNotContain(echo, game.P1().Hand);
        Assert.Contains(game.Log, e => e is CardExpired x && x.CardId == echo.Id);
    }

    [Fact]
    public void Repeated_echo_spell_pays_each_time_and_keeps_the_original_card_in_hand()
    {
        var game = Start();
        var untouched = game.Give(game.P1(), Cards.Get("R_SPELL"));
        var current = game.Give(game.P1(), Cards.Get("R_SPELL"));
        game.P1().SetMana(3);
        for (var i = 0; i < 3; i++)
        {
            game.PlayCard(current.Id).AssertOk();
            current = game.P1().Hand.Single(c => c.Id != untouched.Id);
        }
        Assert.Equal(0, game.P1().Mana);
        Assert.Equal(27, game.P2().Hero.Health);
        game.PlayCard(current.Id).AssertFails();
        Assert.Equal(2, game.P1().Hand.Count);
        game.EndTurn().AssertOk();
        Assert.Contains(untouched, game.P1().Hand);
        Assert.DoesNotContain(current, game.P1().Hand);
    }

    [Fact]
    public void Echo_copy_uses_cost_auras_and_can_cost_zero_in_2018()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Cards.Get("R_AURA"));
        var card = game.Give(game.P1(), Cards.Get("R_SPELL"));
        game.P1().SetMana(0);
        game.PlayCard(card.Id).AssertOk();
        var echo = Assert.Single(game.P1().Hand);
        Assert.Equal(0, game.GetCost(echo));
        game.PlayCard(echo.Id).AssertOk();
        Assert.Equal(0, game.P1().Mana);
    }

    [Fact]
    public void Countered_or_effect_cast_echo_spell_does_not_create_a_copy()
    {
        var game = Start();
        game.EndTurn().AssertOk();
        game.Play(Cards.Get("R_COUNTER")).AssertOk();
        game.EndTurn().AssertOk();
        game.P1().Hand.Clear();
        game.Play(Cards.Get("R_SPELL")).AssertOk();
        Assert.Empty(game.P1().Hand);
        Assert.Equal(30, game.P2().Hero.Health);
        game.Play(Cards.Get("R_CAST")).AssertOk();
        Assert.Empty(game.P1().Hand);
        Assert.Equal(29, game.P2().Hero.Health);
    }

    [Fact]
    public void Echo_copy_arrives_after_deathrattles_and_full_hand_burns_it()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Cards.Get("R_DEATH"));
        game.Play(Cards.Get("R_SWEEP")).AssertOk();
        Assert.Equal(new[] { "T_MOTE", "R_SWEEP" }, game.P1().Hand.Select(c => c.Definition.Id));
        game.P1().Hand.Clear();
        for (var i = 0; i < 9; i++) game.Give(game.P1(), TestCards.Mote);
        game.Play(Cards.Get("R_FILL")).AssertOk();
        Assert.Equal(10, game.P1().Hand.Count);
        Assert.DoesNotContain(game.P1().Hand, c => c.Definition.Id == "R_FILL");
        Assert.Contains(game.Log, e => e is CardBurned x && x.CardDefinitionId == "R_FILL");
    }

    [Fact]
    public void Full_board_rejects_echo_minion_without_spending_mana_or_replacing_card()
    {
        var game = Start();
        for (var i = 0; i < 7; i++) game.PutOnBoard(game.P1(), TestCards.Mote);
        var echo = game.Give(game.P1(), Cards.Get("R_ECHO"));
        game.P1().SetMana(10);
        game.PlayCard(echo.Id).AssertFails();
        Assert.Same(echo, Assert.Single(game.P1().Hand));
        Assert.Equal(10, game.P1().Mana);
    }

    [Fact]
    public void Rush_combat_still_applies_lifesteal_and_poisonous()
    {
        var game = Start();
        var runner = game.PutOnBoard(game.P1(), Cards.Get("R_RUNNER"), ready: false);
        game.GiveKeywords(runner, Keyword.Lifesteal | Keyword.Poisonous);
        game.DealDamage(game.P2().Hero, game.P1().Hero, 5);
        var before = game.P1().Hero.Health;
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Attack(runner.Id, target.Id).AssertOk();
        Assert.Empty(game.P2().Board);
        Assert.Equal(before + 2, game.P1().Hero.Health);
    }

    [Fact]
    public void Echo_spell_with_invalid_target_does_not_spend_mana_or_create_a_copy()
    {
        var cards = Cards.With(("targeted.json", """
            { "cards": [ { "id": "R_TARGET", "name": "Target", "type": "spell", "cost": 1,
              "keywords": ["echo"], "target": "anyMinion", "effects": [ { "do": "damage", "amount": 1, "to": "target" } ] } ] }
            """));
        var game = TestGame.Start(cards: cards, format: Format, firstDeck: Array.Empty<CardDefinition>());
        var card = game.Give(game.P1(), cards.Get("R_TARGET"));
        game.P1().SetMana(1);
        game.PlayCard(card.Id, game.P2().Hero.Id).AssertFails();
        Assert.Same(card, Assert.Single(game.P1().Hand));
        Assert.Equal(1, game.P1().Mana);
    }

    [Fact]
    public void Imported_witchwood_cards_use_rush_echo_and_existing_effects_together()
    {
        // Small printed-data fixture; behavior comes from the built-in Witchwood file.
        var raw = """
            [
              { "id": "GIL_803", "name": "Militia Commander", "type": "MINION", "set": "GILNEAS", "cost": 4, "attack": 2, "health": 5, "mechanics": ["BATTLECRY", "RUSH"], "collectible": true },
              { "id": "GIL_654", "name": "Warpath", "type": "SPELL", "set": "GILNEAS", "cost": 2, "mechanics": ["ECHO"], "collectible": true }
            ]
            """;
        var data = HearthstoneJsonConverter.Convert(raw, build: "23966");
        var cards = TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("data.json", data.Json)).Database);
        var game = TestGame.Start(cards: cards, format: Format, firstDeck: Array.Empty<CardDefinition>());
        game.Play(cards.Get("GIL_803")).AssertOk();
        var commander = Assert.Single(game.P1().Board);
        Assert.Equal(5, commander.Attack);
        Assert.True(commander.CanAttack);
        game.Play(cards.Get("GIL_654")).AssertOk();
        Assert.Equal(4, commander.Health);
        Assert.Equal("GIL_654", Assert.Single(game.P1().Hand).Definition.Id);
        game.EndTurn().AssertOk();
        Assert.Equal(2, commander.Attack);
        Assert.Empty(game.P1().Hand);
    }

    [Theory]
    [InlineData("GIL_506", 4, 3)] // Cheap Shot: 2 damage.
    [InlineData("GIL_145", 5, 7)] // Sound the Bells!: +1/+2.
    public void Imported_targeted_echo_spells_apply_their_effect_and_return_a_copy(string id, int attack, int health)
    {
        var data = HearthstoneJsonConverter.Convert($$"""
            [ { "id": "{{id}}", "name": "Targeted Echo", "type": "SPELL", "set": "GILNEAS",
                "cost": 2, "mechanics": ["ECHO"], "collectible": true } ]
            """, build: "23966");
        var cards = TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("data.json", data.Json)).Database);
        var game = TestGame.Start(cards: cards, format: Format, firstDeck: Array.Empty<CardDefinition>());
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Play(cards.Get(id), target).AssertOk();
        Assert.Equal(attack, target.Attack);
        Assert.Equal(health, target.Health);
        Assert.Equal(id, Assert.Single(game.P1().Hand).Definition.Id);
    }
}
