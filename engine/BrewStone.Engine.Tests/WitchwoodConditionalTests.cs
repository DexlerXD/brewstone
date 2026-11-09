using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

public class WitchwoodConditionalTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(WitchwoodConditionalTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.WitchwoodConditionalData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("fixture.json", data.Json)).Database).With(("pool.json", """
        { "set": "CORE", "cards": [
          { "id": "C_SHAMAN", "name": "Shaman spell", "class": "shaman", "type": "spell", "cost": 1 },
          { "id": "C_DEMON", "name": "Demon", "race": "demon", "type": "minion", "cost": 1, "attack": 1, "health": 2 },
          { "id": "C_BOTH", "name": "Choose both", "type": "minion", "cost": 1, "attack": 1, "health": 2, "playerAuras": ["chooseBoth"] }
        ] }
        """));
    }
    private static CardDefinition C(string id) => Cards.Get(id);
    private static Game Start(int choice = 0)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "A", Hero = TestCards.MageHero, Deck = TestGame.Motes(30).ToList() },
            Second = new PlayerSetup { Name = "B", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            Cards = Cards, Format = Format, CoinId = TestCards.CoinId, ShuffleDecks = false,
            Choices = new ScriptedChoices { OnChoose = (_, _) => choice }, Seed = 5,
        });
        game.Start(); return game;
    }
    [Theory]
    [InlineData(0, false, "GIL_188t", 4, 2)]
    [InlineData(1, false, "GIL_188t2", 2, 4)]
    [InlineData(0, true, "GIL_188t3", 4, 4)]
    public void Scythe_transforms_into_selected_or_combined_form(int choice, bool both, string form, int attack, int health)
    {
        var game = Start(choice); if (both) game.PutOnBoard(game.P1(), C("C_BOTH"));
        var scythe = game.Give(game.P1(), C("GIL_188")); game.P1().SetMana(3);
        game.PlayCard(scythe.Id, option: both ? null : choice).AssertOk(); var minion = game.P1().Board.Last();
        Assert.Equal(form, minion.Definition.Id); Assert.Equal(attack, minion.Attack); Assert.Equal(health, minion.Health);
        Assert.Equal(Race.Beast, minion.Definition.Race);
        Assert.Equal(choice == 0 || both, minion.HasKeyword(Keyword.Rush));
        Assert.Equal(choice == 1 || both, minion.HasTaunt);
    }
    [Fact]
    public void Hand_size_effects_exclude_the_card_being_played_and_count_after_draw()
    {
        var game = Start(); var count = game.P1().Hand.Count;
        game.Play(C("GIL_507")).AssertOk(); Assert.Equal(C("GIL_507").Health + count, game.P1().Board.Single().Health);
        game.Play(C("GIL_637")).AssertOk(); Assert.Equal(count + 1, game.P1().Hero.Armor);
        game.Play(C("GIL_553")).AssertOk(); Assert.Equal(count + 1, game.P1().Board.Count(m => m.Definition.Id == "CS2_231"));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Grizzly_loses_health_for_opponents_hand_only(int extra)
    {
        var game = Start(); for (var i = 0; i < extra; i++) game.Give(game.P2(), TestCards.Mote);
        var enemyCount = game.P2().Hand.Count; game.Play(C("GIL_623")).AssertOk();
        Assert.Equal(12 - enemyCount, game.P1().Board.Single().Health);
    }
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Night_prowler_requires_no_other_minions_on_either_side(bool ally, bool enemy, bool bonus)
    {
        var game = Start(); if (ally) game.PutOnBoard(game.P1(), TestCards.Mote); if (enemy) game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Play(C("GIL_624")).AssertOk();
        Assert.Equal(C("GIL_624").Attack + (bonus ? 3 : 0), game.P1().Board.Last().Attack);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hero_damage_conditions_include_armor_and_reset_on_each_turn(bool armor)
    {
        var game = Start(); if (armor) game.GainArmor(game.P1(), 3);
        game.DealDamage(game.P2().Hero, game.P1().Hero, 1); game.Settle();
        game.Play(C("GIL_508")).AssertOk(); Assert.Equal(2, game.P1().Board.Count(m => m.Definition.Id == "GIL_508t"));
        game.Play(C("GIL_565")).AssertOk(); Assert.True(game.P1().Board.Last().HasKeyword(Keyword.Lifesteal));
        game.EndTurn().AssertOk(); Assert.False(game.P1().HeroDamagedThisTurn);
        game.DealDamage(game.P2().Hero, game.P1().Hero, 1); game.EndTurn().AssertOk();
        Assert.False(game.P1().HeroDamagedThisTurn); // Damage on opponent's turn doesn't carry into ours.
        game.Play(C("GIL_565")).AssertOk(); Assert.False(game.P1().Board.Last().HasKeyword(Keyword.Lifesteal));
    }
    [Fact]
    public void Prevention_and_zero_damage_do_not_enable_duskbat()
    {
        var game = Start(); game.P1().Hero.IsImmune = true;
        game.DealDamage(game.P2().Hero, game.P1().Hero, 2); game.P1().Hero.IsImmune = false;
        game.DealDamage(game.P2().Hero, game.P1().Hero, 0); game.Play(C("GIL_508")).AssertOk();
        Assert.Single(game.P1().Board); Assert.False(game.P1().HeroDamagedThisTurn);
    }
    [Fact]
    public void Minion_death_condition_reacts_to_both_sides_and_discount_expires()
    {
        var game = Start(); var wing = game.Give(game.P1(), C("GIL_518")); Assert.Equal(4, game.GetCost(wing));
        var victim = game.PutOnBoard(game.P2(), TestCards.Mote); game.DealDamage(game.P1().Hero, victim, 1); game.Settle();
        Assert.Equal(1, game.GetCost(wing)); game.Play(C("GIL_905")).AssertOk(); Assert.True(game.P1().Board.Last().HasKeyword(Keyword.Poisonous));
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk(); Assert.Equal(4, game.GetCost(wing));
        game.Play(C("GIL_905")).AssertOk(); Assert.False(game.P1().Board.Last().HasKeyword(Keyword.Poisonous));
        var target = game.PutOnBoard(game.P2(), TestCards.Brute); game.Play(C("GIL_518"), target).AssertOk(); Assert.Equal(1, target.Health);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Snap_freeze_freezes_once_then_destroys_without_damage(bool frozen)
    {
        var game = Start(); var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        if (frozen) game.Freeze(target);
        game.Play(C("GIL_801"), target).AssertOk();
        if (frozen) Assert.Empty(game.P2().Board);
        else { Assert.True(target.IsFrozen); Assert.Equal(5, target.Health); }
    }
    [Theory]
    [InlineData("GIL_134", 4, true)]
    [InlineData("GIL_134", 5, false)]
    [InlineData("GIL_687", 3, true)]
    [InlineData("GIL_687", 4, false)]
    public void Kill_spells_reward_only_lethal_damage(string id, int health, bool killed)
    {
        var game = Start(); var target = game.PutOnBoard(game.P2(), TestCards.Brute with { Health = health }); var before = game.P1().Hand.Count;
        game.Play(C(id), target).AssertOk(); Assert.Equal(before + (killed ? 1 : 0), game.P1().Hand.Count);
        if (killed) Assert.Equal(id == "GIL_134" ? target.Definition.Id : "GAME_005", game.P1().Hand.Last().Definition.Id);
    }
    [Fact]
    public void Banker_and_splintergraft_create_printed_copies_with_their_own_modifiers()
    {
        var game = Start(); var target = game.PutOnBoard(game.P1(), TestCards.Brute); game.Buff(target, 5, 6);
        var deck = game.P1().Deck.Count; game.Play(C("GIL_815"), target).AssertOk();
        var shuffled = Assert.Single(game.P1().Deck, c => c.Definition.Id == TestCards.Brute.Id);
        Assert.Equal(deck + 1, game.P1().Deck.Count); Assert.Equal(0, shuffled.BuffAttack); Assert.Equal(0, shuffled.BuffHealth);
        game.Play(C("GIL_658"), target).AssertOk(); var copy = game.P1().Hand.Last();
        Assert.Equal(10, game.GetCost(copy)); Assert.Equal(10, copy.Definition.Attack + copy.BuffAttack); Assert.Equal(10, copy.Definition.Health + copy.BuffHealth);
        Assert.Equal(9, target.Attack); Assert.Equal(11, target.Health);
    }
    [Fact]
    public void Festeroot_has_two_generations_and_silence_removes_second_deathrattle()
    {
        var game = Start(); var root = game.PutOnBoard(game.P1(), C("GIL_616"));
        game.DealDamage(game.P2().Hero, root, 100); game.Settle(); Assert.Equal(2, game.P1().Board.Count);
        var saplings = game.P1().Board.ToArray(); game.Silence(saplings[0]);
        foreach (var sapling in saplings) { game.DealDamage(game.P2().Hero, sapling, 100); game.Settle(); }
        Assert.Equal(2, game.P1().Board.Count); Assert.All(game.P1().Board, m => Assert.Equal("GIL_616t2", m.Definition.Id));
    }
    [Fact]
    public void Coffin_crasher_summons_deathrattle_card_from_hand_without_battlecry()
    {
        var game = Start(); var chosen = game.Give(game.P1(), C("GIL_616"));
        var crasher = game.PutOnBoard(game.P1(), C("GIL_805")); game.DealDamage(game.P2().Hero, crasher, 100); game.Settle();
        Assert.DoesNotContain(chosen, game.P1().Hand); Assert.Equal("GIL_616", game.P1().Board.Single().Definition.Id);
    }
    [Fact]
    public void Witching_hour_resurrects_only_own_beasts_and_reuses_graveyard()
    {
        var game = Start();
        var enemy = game.PutOnBoard(game.P2(), TestCards.Brute with { Race = Race.Beast });
        var nonBeast = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.DealDamage(game.P1().Hero, enemy, 100); game.DealDamage(game.P2().Hero, nonBeast, 100); game.Settle();
        var beast = game.PutOnBoard(game.P1(), C("GIL_681")); // All races includes Beast.
        game.DealDamage(game.P2().Hero, beast, 100); game.Settle();
        game.Play(C("GIL_571")).AssertOk(); game.Play(C("GIL_571")).AssertOk();
        Assert.Equal(2, game.P1().Board.Count); Assert.All(game.P1().Board, m => Assert.Equal("GIL_681", m.Definition.Id));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Damage_and_attack_auras_track_current_stats_and_silence(bool paragon)
    {
        var game = Start(); var minion = game.PutOnBoard(game.P1(), C(paragon ? "GIL_685" : "GIL_156"));
        if (paragon)
        {
            Assert.False(minion.HasTaunt); game.Buff(minion, 1, 0); game.Settle(); Assert.True(minion.HasTaunt); Assert.True(minion.HasKeyword(Keyword.Lifesteal));
        }
        else
        {
            Assert.True(minion.CanAttack); game.DealDamage(game.P2().Hero, minion, 1); game.Settle(); Assert.False(minion.CanAttack);
            game.Heal(game.P1().Hero, minion, 1); game.Settle(); Assert.True(minion.CanAttack);
        }
        game.Silence(minion); Assert.False(minion.HasTaunt);
    }
    [Fact]
    public void Ashmore_draws_sequentially_and_a_single_multi_keyword_card_is_drawn_once()
    {
        var game = Start(); game.P1().Deck.Clear();
        var multi = TestCards.Brute with { Keywords = Keyword.Rush | Keyword.Lifesteal };
        game.ShuffleIntoDeck(game.P1(), multi); game.ShuffleIntoDeck(game.P1(), C("GIL_616"));
        var before = game.P1().Hand.Count; game.Play(C("GIL_578")).AssertOk();
        Assert.Equal(before + 2, game.P1().Hand.Count); Assert.Empty(game.P1().Deck);
    }
    [Fact]
    public void Thug_triggers_after_friendly_hero_attacks_and_cauldron_after_ally_dies()
    {
        var game = Start(); var thug = game.PutOnBoard(game.P1(), C("GIL_534")); game.PutOnBoard(game.P1(), C("GIL_819"));
        game.EquipWeapon(game.P1(), TestCards.Database.Get("T_GREATAXE")); game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(C("GIL_534").Attack + 1, thug.Attack);
        var ally = game.PutOnBoard(game.P1(), TestCards.Mote); var before = game.P1().Hand.Count;
        game.DealDamage(game.P2().Hero, ally, 1); game.Settle(); Assert.Equal(before + 1, game.P1().Hand.Count);
        Assert.Equal(CardClass.Shaman, game.P1().Hand.Last().Definition.Class);
    }
    [Fact]
    public void Gunspire_cannot_attack_and_returns_three_damage_per_hit()
    {
        var game = Start(); var spire = game.PutOnBoard(game.P1(), C("GIL_152")); Assert.False(spire.CanAttack);
        game.DealDamage(game.P2().Hero, spire, 1); game.Settle(); Assert.Equal(27, game.P2().Hero.Health);
    }
    [Fact]
    public void Dark_possession_targets_friendly_character_and_discovers_even_if_it_dies()
    {
        var game = Start(); var target = game.PutOnBoard(game.P1(), TestCards.Mote); var before = game.P1().Hand.Count;
        game.Play(C("GIL_543"), target).AssertOk(); Assert.Empty(game.P1().Board); Assert.Equal(before + 1, game.P1().Hand.Count);
        Assert.Equal(Race.Demon, game.P1().Hand.Last().Definition.Race);
        game.Play(C("GIL_543"), game.P2().Hero).AssertFails();
    }
}
