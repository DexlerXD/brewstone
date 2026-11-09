using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public class WitchwoodAuraTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(WitchwoodAuraTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.WitchwoodAuraData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("fixture.json", data.Json)).Database).With(("auras.json", """
        { "set":"CORE", "cards":[
          {"id":"A_ZERO","name":"Zero","type":"minion","cost":0,"attack":1,"health":1},
          {"id":"A_DESTROY_SECRETS","name":"Destroy secrets","type":"spell","cost":0,"effects":[{"do":"destroySecrets"}]},
          {"id":"A_KILL","name":"Kill others","type":"minion","cost":1,"attack":1,"health":2,"battlecry":[{"do":"destroy","to":"allOtherMinions"}]},
          {"id":"A_SUMMON","name":"Summon Glinda","type":"minion","cost":1,"attack":1,"health":2,"battlecry":[{"do":"summon","card":"GIL_618"}]},
          {"id":"A_ECHO","name":"Echo","type":"spell","cost":0,"keywords":["echo"]},
          {"id":"A_CLEAR","name":"Clear","type":"spell","cost":0,"effects":[{"do":"damage","amount":10,"to":"allMinions"}]},
          {"id":"A_COUNTER","name":"Counter","type":"spell","cost":0,"keywords":["secret"],"triggers":[{"on":"spellCast","scope":"enemy","effects":[{"do":"counter"}]}]},
          {"id":"A_VELEN","name":"Velen aura","type":"minion","cost":1,"attack":1,"health":2,"playerAuras":["doubleSpellAndPower"]},
          {"id":"A_TRANSFORM","name":"Transform","type":"minion","cost":1,"attack":1,"health":1,"battlecry":[{"do":"transform","card":"A_FORM","to":"self"}]},
          {"id":"A_CHOOSE","name":"Choose","type":"minion","cost":1,"attack":1,"health":1,"chooseOne":["A_OPTION","A_OPTION"]},
          {"id":"A_OPTION","name":"Option","type":"spell","cost":0,"collectible":false,"effects":[{"do":"transform","card":"A_FORM","to":"self"}]},
          {"id":"A_FORM","name":"Form","type":"minion","cost":1,"attack":2,"health":2,"collectible":false}
        ] }
        """));
    }
    private static CardDefinition C(string id) => Cards.Get(id);
    private static Game Start(CardDefinition? hero = null) => TestGame.Start(cards: Cards, format: Format, firstHero: hero);
    private static Minion Glinda(Game game) => game.PutOnBoard(game.P1(), C("GIL_618"));

    [Fact]
    public void Glinda_grants_only_friendly_hand_minions_and_views_hide_enemy_hand_keywords()
    {
        var game = Start(); Glinda(game); var minion = game.Give(game.P1(), TestCards.Mote); var spell = game.Give(game.P1(), TestCards.Coin);
        var enemy = game.Give(game.P2(), TestCards.Mote);
        Assert.True(game.GetCardKeywords(minion).HasFlag(Keyword.Echo)); Assert.False(game.GetCardKeywords(spell).HasFlag(Keyword.Echo));
        Assert.False(game.GetCardKeywords(enemy).HasFlag(Keyword.Echo)); Assert.False(TestCards.Mote.HasKeyword(Keyword.Echo));
        var own = GameView.Build(game, 0).Me.Hand.Single(c => c.Id == minion.Id);
        Assert.True(own.Keywords.HasFlag(Keyword.Echo)); Assert.Contains(own.Enchantments, e => e.FromAura && e.Keywords.HasFlag(Keyword.Echo));
        var hidden = GameView.Build(game, 1).Opponent.Hand.Single(c => c.Id == minion.Id); Assert.Null(hidden.Card); Assert.Equal(Keyword.None, hidden.Keywords);
    }
    [Theory]
    [InlineData("silence")]
    [InlineData("death")]
    [InlineData("bounce")]
    public void Glinda_aura_disappears_when_source_leaves_or_is_silenced(string action)
    {
        var game = Start(); var glinda = Glinda(game); var card = game.Give(game.P1(), TestCards.Mote);
        if (action == "silence") game.Silence(glinda);
        else if (action == "death") game.DealDamage(game.P2().Hero, glinda, 100);
        else game.ReturnToHand(glinda);
        game.Settle(); Assert.False(game.GetCardKeywords(card).HasFlag(Keyword.Echo));
        var before = game.P1().Hand.Count; game.P1().SetMana(10); game.PlayCard(card.Id).AssertOk(); Assert.Equal(before - 1, game.P1().Hand.Count);
    }
    [Fact]
    public void Glinda_echoes_zero_cost_minions_as_fresh_expiring_cards_without_granting_board_echo()
    {
        var game = Start(); Glinda(game); var zero = C("A_ZERO");
        var card = game.Give(game.P1(), zero); game.BuffInHand(card, 3, 4);
        game.PlayCard(card.Id).AssertOk(); var echo = game.P1().Hand.Last();
        Assert.True(echo.ExpiresAtTurnEnd); Assert.Equal(0, echo.BuffAttack); Assert.Equal(0, echo.BuffHealth);
        // Copies use the database's printed definition, not the hand's modified object.
        Assert.Same(zero, echo.Definition); Assert.Equal(0, game.GetCost(echo));
        game.PlayCard(echo.Id).AssertOk(); echo = game.P1().Hand.Last(); Assert.Equal(0, game.GetCost(echo));
        Assert.False(game.P1().Board.Last().HasKeyword(Keyword.Echo));
        game.EndTurn().AssertOk(); Assert.DoesNotContain(echo, game.P1().Hand);
    }
    [Fact]
    public void Playing_glinda_does_not_echo_itself_without_an_existing_aura()
    {
        var game = Start(); var before = game.P1().Hand.Count; game.Play(C("GIL_618")).AssertOk(); Assert.Equal(before, game.P1().Hand.Count);
        game.Play(C("GIL_618")).AssertOk(); Assert.Equal(before + 1, game.P1().Hand.Count);
    }
    [Fact]
    public void Several_glindas_make_one_copy_and_one_remaining_aura_is_enough()
    {
        var game = Start(); var first = Glinda(game); Glinda(game); game.Silence(first);
        var before = game.P1().Hand.Count; game.Play(TestCards.Mote).AssertOk(); Assert.Equal(before + 1, game.P1().Hand.Count);
    }
    [Fact]
    public void Killing_glinda_during_battlecry_stops_granted_echo_but_innate_echo_survives()
    {
        foreach (var innate in new[] { false, true })
        {
            var game = Start(); Glinda(game); var definition = C("A_KILL") with { Keywords = innate ? Keyword.Echo : Keyword.None };
            var before = game.P1().Hand.Count; game.Play(definition).AssertOk(); Assert.Equal(before + (innate ? 1 : 0), game.P1().Hand.Count);
        }
    }
    [Fact]
    public void Gaining_glinda_during_battlecry_does_not_retroactively_grant_echo_to_the_play()
    {
        var game = Start(); var before = game.P1().Hand.Count; game.Play(C("A_SUMMON")).AssertOk(); Assert.Equal(before, game.P1().Hand.Count);
    }
    [Fact]
    public void Release_snapshot_keeps_pre_12_2_choose_one_transformation_echo_behavior()
    {
        var game = Start(); Glinda(game); var card = game.Give(game.P1(), C("A_CHOOSE")); var before = game.P1().Hand.Count;
        game.P1().SetMana(10); game.PlayCard(card.Id, option: 0).AssertOk(); Assert.Equal(before - 1, game.P1().Hand.Count);
        Assert.Equal("A_FORM", game.P1().Board.Last().Definition.Id);
    }
    [Fact]
    public void Mistwraith_sees_innate_and_granted_echo_at_on_play_but_not_enemy_plays()
    {
        var game = Start(); Glinda(game); var mist = game.PutOnBoard(game.P1(), C("GIL_510"));
        game.Play(TestCards.Mote).AssertOk(); game.Play(C("A_ECHO")).AssertOk();
        Assert.Equal(C("GIL_510").Attack + 2, mist.Attack); Assert.Equal(C("GIL_510").Health + 2, mist.Health);
        game.EndTurn().AssertOk(); game.Play(C("A_ECHO")).AssertOk(); Assert.Equal(C("GIL_510").Attack + 2, mist.Attack);
    }
    [Fact]
    public void Mistwraith_played_with_granted_echo_triggers_for_itself()
    {
        var game = Start(); Glinda(game); game.Play(C("GIL_510")).AssertOk(); Assert.Equal(C("GIL_510").Attack + 1, game.P1().Board.Last().Attack);
    }
    [Fact]
    public void Aviana_discounts_first_card_for_each_current_player_and_ends_on_silence()
    {
        var game = Start(); var aviana = game.PutOnBoard(game.P1(), C("GIL_800")); var card = game.Give(game.P1(), TestCards.Brute);
        Assert.Equal(0, game.GetCost(card)); game.P1().Mana = 0; game.PlayCard(card.Id).AssertOk();
        var second = game.Give(game.P1(), TestCards.Brute); Assert.Equal(TestCards.Brute.Cost, game.GetCost(second));
        game.EndTurn().AssertOk(); var enemy = game.Give(game.P2(), TestCards.Brute); Assert.Equal(0, game.GetCost(enemy));
        game.Silence(aviana); Assert.Equal(TestCards.Brute.Cost, game.GetCost(enemy));
    }
    [Fact]
    public void Aviana_played_as_first_card_does_not_make_the_second_card_free()
    {
        var game = Start(); game.Play(C("GIL_800")).AssertOk(); var card = game.Give(game.P1(), TestCards.Brute); Assert.Equal(TestCards.Brute.Cost, game.GetCost(card));
    }
    [Fact]
    public void Rebuke_taxes_all_enemy_spells_only_on_the_next_turn_and_stacks()
    {
        var game = Start(); var enemy = game.Give(game.P2(), TestCards.Coin);
        game.Play(C("GIL_203")).AssertOk(); game.Play(C("GIL_203")).AssertOk(); Assert.Equal(0, game.GetCost(enemy));
        game.EndTurn().AssertOk(); Assert.Equal(10, game.GetCost(enemy));
        game.P2().SetMana(10); game.PlayCard(enemy.Id).AssertOk(); var second = game.Give(game.P2(), TestCards.Coin); Assert.Equal(10, game.GetCost(second));
        var minion = game.Give(game.P2(), TestCards.Mote); Assert.Equal(TestCards.Mote.Cost, game.GetCost(minion));
        game.EndTurn().AssertOk(); Assert.Equal(0, game.GetCost(second));
    }
    [Theory]
    [InlineData("GIL_577")]
    [InlineData("GIL_903")]
    public void Three_card_secrets_fire_after_third_cards_effects_and_not_before(string id)
    {
        var game = Start(); game.Play(C(id)).AssertOk(); game.PutOnBoard(game.P1(), TestCards.Mote);
        game.EndTurn().AssertOk(); game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Single(game.P1().Secrets);
        var before = game.P1().Hand.Count; game.Play(C("A_CLEAR")).AssertOk(); Assert.Empty(game.P1().Secrets);
        if (id == "GIL_577") { var rat = game.P1().Board.Single(); Assert.Equal("GIL_577t", rat.Definition.Id); Assert.Equal(6, rat.Health); }
        else { Assert.Empty(game.P1().Board); Assert.Equal(before + 2, game.P1().Hand.Count); }
    }
    [Fact]
    public void Three_card_secret_resets_each_turn()
    {
        var game = Start(); game.Play(C("GIL_903")).AssertOk(); game.Play(C("A_COUNTER")).AssertOk(); game.EndTurn().AssertOk();
        game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Single(game.P1().Secrets);
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Single(game.P1().Secrets);
        game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Empty(game.P1().Secrets);
    }
    [Fact]
    public void Three_card_secret_does_not_fire_for_owners_plays()
    {
        var game = Start(); game.Play(C("GIL_903")).AssertOk(); game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Single(game.P1().Secrets);
    }
    [Fact]
    public void Spectral_cutlass_gains_durability_only_for_non_neutral_other_class_cards()
    {
        var game = Start(TestCards.RogueHero); game.Play(C("GIL_672")).AssertOk(); var weapon = game.P1().Weapon!; var before = weapon.Durability;
        game.Play(TestCards.Mote).AssertOk(); game.Play(TestCards.Coin).AssertOk(); Assert.Equal(before, weapon.Durability);
        game.Play(C("GIL_203")).AssertOk(); Assert.Equal(before + 1, weapon.Durability);
        game.Play(C("GIL_510")).AssertOk(); Assert.Equal(before + 1, weapon.Durability);
    }
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    public void Automaton_stacks_for_hero_power_damage_but_does_not_double_spells(int copies)
    {
        var game = Start(); for (var i = 0; i < copies; i++) game.PutOnBoard(game.P1(), C("GIL_646"));
        game.P1().SetMana(10); game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        Assert.Equal(1 << copies, game.Log.OfType<DamageDealt>().Last().Amount);
        if (copies < 7) { var before = game.P2().Hero.Health; game.Play(TestCards.Blaze, game.P2().Hero).AssertOk(); Assert.Equal(before - 6, game.P2().Hero.Health); }
    }
    [Fact]
    public void Automaton_healing_stacks_with_velen_and_disappears_on_silence()
    {
        var game = Start(TestCards.PriestHero); var automaton = game.PutOnBoard(game.P1(), C("GIL_646")); game.PutOnBoard(game.P1(), C("A_VELEN"));
        game.DealDamage(game.P2().Hero, game.P1().Hero, 15); game.P1().SetMana(10); game.UseHeroPower(game.P1().Hero.Id).AssertOk(); Assert.Equal(23, game.P1().Hero.Health);
        game.Silence(automaton); game.EndTurn().AssertOk(); game.EndTurn().AssertOk(); game.P1().SetMana(10); game.UseHeroPower(game.P1().Hero.Id).AssertOk(); Assert.Equal(27, game.P1().Hero.Health);
    }
    [Fact]
    public void Automaton_does_not_multiply_armor_or_hero_power_draw()
    {
        var game = Start(TestCards.WarriorHero); game.PutOnBoard(game.P1(), C("GIL_646")); game.P1().SetMana(10); game.UseHeroPower().AssertOk(); Assert.Equal(2, game.P1().Hero.Armor);
    }

    [Fact]
    public void Three_card_secret_counts_a_countered_card_as_a_play()
    {
        var game = Start(); game.Play(C("GIL_903")).AssertOk(); game.Play(C("A_COUNTER")).AssertOk(); game.EndTurn().AssertOk();
        game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); var before = game.P1().Hand.Count;
        game.Play(TestCards.Coin).AssertOk(); Assert.Empty(game.P1().Secrets); Assert.Equal(before + 2, game.P1().Hand.Count);
    }
    [Theory]
    [InlineData("GIL_577")]
    [InlineData("GIL_903")]
    public void A_secret_destroyed_by_the_third_card_cannot_trigger_after_it(string id)
    {
        var game = Start(); game.Play(C(id)).AssertOk(); game.EndTurn().AssertOk();
        game.Play(TestCards.Coin).AssertOk(); game.Play(TestCards.Coin).AssertOk(); var before = game.P1().Hand.Count;
        game.Play(C("A_DESTROY_SECRETS")).AssertOk(); Assert.Empty(game.P1().Secrets); Assert.Empty(game.P1().Board); Assert.Equal(before, game.P1().Hand.Count);
    }
    [Fact]
    public void Automaton_doubles_life_tap_damage_without_doubling_the_draw()
    {
        var game = Start(TestCards.WarlockHero); game.PutOnBoard(game.P1(), C("GIL_646")); var before = game.P1().Hand.Count;
        game.P1().SetMana(10); game.UseHeroPower().AssertOk(); Assert.Equal(26, game.P1().Hero.Health); Assert.Equal(before + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void A_non_choose_one_transformation_still_echoes_the_original_card()
    {
        var game = Start(); Glinda(game); var before = game.P1().Hand.Count;
        game.Play(C("A_TRANSFORM")).AssertOk(); Assert.Equal(before + 1, game.P1().Hand.Count);
        Assert.Equal("A_TRANSFORM", game.P1().Hand.Last().Definition.Id); Assert.Equal("A_FORM", game.P1().Board.Last().Definition.Id);
    }
}
