using System.Text.Json;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class WitchwoodCardEffectsTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(WitchwoodCardEffectsTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.WitchwoodBatchData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("fixture.json", data.Json)).Database)
            .With(("pool.json", """
            { "set": "CORE", "cards": [
              { "id": "POOL_DRAGON", "name": "Dragon", "type": "minion", "cost": 1, "attack": 1, "health": 2, "race": "dragon", "rarity": "legendary" },
              { "id": "POOL_SECRET", "name": "Secret", "type": "spell", "cost": 1, "keywords": ["secret"] },
              { "id": "POOL_TWO", "name": "Two", "type": "minion", "cost": 2, "attack": 2, "health": 2 },
              { "id": "POOL_SHAMAN", "name": "Shaman spell", "class": "shaman", "type": "spell", "cost": 1 },
              { "id": "POOL_WARLOCK", "name": "Warlock spell", "class": "warlock", "type": "spell", "cost": 1 }
            ] }
            """));
    }
    private static Game Start(int cost = 1) => TestGame.Start(cards: Cards, format: Format,
        firstDeck: Enumerable.Repeat(TestCards.Mote with { Cost = cost }, 30));
    private static CardDefinition C(string id) => Cards.Get(id);

    [Theory]
    [InlineData("GIL_118", 8)]
    [InlineData("GIL_667", 4)]
    public void Healing_deathrattles_heal_only_the_owner(string id, int amount)
    {
        var game = Start();
        game.DealDamage(game.P2().Hero, game.P1().Hero, 10);
        var minion = game.PutOnBoard(game.P1(), C(id));
        game.DealDamage(game.P2().Hero, minion, 100); game.Settle();
        Assert.Equal(20 + amount, game.P1().Hero.Health);
        Assert.Equal(30, game.P2().Hero.Health);
    }
    [Theory]
    [InlineData("GIL_191", "GIL_191t", 4, false)]
    [InlineData("GIL_682", "GIL_682t", 2, true)]
    [InlineData("GIL_683", "GIL_683t", 1, true)]
    public void Summoners_use_the_printed_tokens_and_correct_side(string id, string token, int count, bool enemy)
    {
        var game = Start(); game.Play(C(id)).AssertOk();
        var board = enemy ? game.P2().Board : game.P1().Board;
        Assert.Equal(count, board.Count(m => m.Definition.Id == token));
        Assert.All(board.Where(m => m.Definition.Id == token), m => Assert.True(m.Definition.IsImplemented && !m.Definition.IsAwaitingData));
        if (enemy) Assert.Single(game.P1().Board);
    }
    [Theory]
    [InlineData("GIL_526", Keyword.Taunt)]
    [InlineData("GIL_601", Keyword.Rush)]
    [InlineData("GIL_635", Keyword.DivineShield)]
    public void Dragon_battlecries_require_a_dragon_in_hand(string id, Keyword keyword)
    {
        var game = Start(); game.Play(C(id)).AssertOk();
        var first = game.P1().Board.Single();
        Assert.False(first.HasKeyword(keyword));
        game.Give(game.P1(), C("POOL_DRAGON")); game.Play(C(id)).AssertOk();
        Assert.True(game.P1().Board.Last().HasKeyword(keyword));
        if (id != "GIL_635") Assert.Equal(first.Attack + 1, game.P1().Board.Last().Attack);
        else Assert.True(game.P1().Board.Last().HasKeyword(Keyword.Taunt));
    }
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Odd_battlecries_check_remaining_deck(int cost, bool odd)
    {
        var game = Start(cost); var ally = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(C("GIL_837")).AssertOk();
        Assert.Equal(odd ? 10 : 5, ally.Health);
        game.Play(C("GIL_130")).AssertOk();
        var stag = game.P1().Board.Last();
        Assert.Equal(C("GIL_130").Attack + (odd ? 2 : 0), stag.Attack);
        Assert.Equal(C("GIL_130").Health + (odd ? 2 : 0), stag.Health);
    }
    [Fact]
    public void Mossy_horror_excludes_itself_and_destroys_both_sides_by_current_attack()
    {
        var game = Start(); game.PutOnBoard(game.P1(), TestCards.Mote); game.PutOnBoard(game.P2(), TestCards.Mote);
        var survivor = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Play(C("GIL_124")).AssertOk();
        Assert.Equal("GIL_124", Assert.Single(game.P1().Board).Definition.Id);
        Assert.Same(survivor, Assert.Single(game.P2().Board));
    }
    [Fact]
    public void Auras_exclude_source_filter_race_and_disappear_on_silence()
    {
        var game = Start(); var elemental = game.PutOnBoard(game.P1(), TestCards.Mote with { Race = Race.Elemental });
        var other = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.Play(C("GIL_119")).AssertOk(); var cauldron = game.P1().Board.Last();
        Assert.Equal(3, elemental.Attack); Assert.Equal(1, other.Attack); Assert.Equal(C("GIL_119").Attack, cauldron.Attack);
        game.Silence(cauldron); Assert.Equal(1, elemental.Attack);
        game.Play(C("GIL_650")).AssertOk(); var shaw = game.P1().Board.Last();
        Assert.True(other.HasKeyword(Keyword.Rush)); Assert.False(shaw.HasKeyword(Keyword.Rush));
        game.Silence(shaw); Assert.False(other.HasKeyword(Keyword.Rush));
    }
    [Fact]
    public void Wasp_attack_tracks_damage_and_healing()
    {
        var game = Start(); var wasp = game.PutOnBoard(game.P1(), C("GIL_155"));
        game.DealDamage(game.P2().Hero, wasp, 1); game.Settle(); Assert.Equal(4, wasp.Attack);
        game.Heal(game.P1().Hero, wasp, 1); game.Settle(); Assert.Equal(1, wasp.Attack);
    }
    [Fact]
    public void Abomination_hits_only_other_damaged_minions_on_own_turn_end()
    {
        var game = Start(); var source = game.PutOnBoard(game.P1(), C("GIL_117"));
        var damaged = game.PutOnBoard(game.P2(), TestCards.Brute); var healthy = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.DealDamage(game.P1().Hero, damaged, 1); game.DealDamage(game.P2().Hero, source, 1);
        var health = source.Health; game.EndTurn().AssertOk();
        Assert.Equal(2, damaged.Health); Assert.Equal(5, healthy.Health); Assert.Equal(health, source.Health);
    }
    [Theory]
    [InlineData("GIL_212", 2)]
    [InlineData("GIL_213", 1)]
    [InlineData("GIL_531", 1)]
    [InlineData("GIL_677", 1)]
    [InlineData("GIL_827", 1)]
    [InlineData("GIL_696", 1)]
    [InlineData("GIL_663", 3)]
    public void Generation_respects_card_filters_and_recipient(string id, int count)
    {
        var game = Start(); var before = game.P1().Hand.Count; var enemy = game.P2().Hand.Count;
        game.Play(C(id)).AssertOk();
        // Pick Pocket's Echo adds a separate expiring copy.
        Assert.Equal(before + count + (id is "GIL_696" or "GIL_677" ? 1 : 0), game.P1().Hand.Count);
        var added = game.P1().Hand.Skip(before).Where(c => !c.ExpiresAtTurnEnd).ToList();
        Assert.Equal(count, added.Count);
        foreach (var c in added)
        {
            if (id == "GIL_212") Assert.Equal(1, c.Definition.Cost);
            if (id == "GIL_213") Assert.Equal(2, c.Definition.Cost);
            if (id == "GIL_531") { Assert.Equal(CardType.Spell, c.Definition.Type); Assert.Equal(CardClass.Shaman, c.Definition.Class); }
            if (id == "GIL_677") Assert.Equal(Rarity.Legendary, c.Definition.Rarity);
            if (id is "GIL_827" or "GIL_696") Assert.Equal(CardClass.Warlock, c.Definition.Class);
            if (id == "GIL_663") Assert.Equal("GIL_663t", c.Definition.Id);
        }
        Assert.Equal(enemy + (id == "GIL_213" ? 1 : 0), game.P2().Hand.Count);
    }
    [Theory]
    [InlineData("GIL_580", Keyword.Rush, Race.None)]
    [InlineData("GIL_581", Keyword.None, Race.Elemental)]
    public void Tutors_skip_nonmatching_top_cards(string id, Keyword keyword, Race race)
    {
        var match = TestCards.Brute with { Keywords = keyword, Race = race };
        var deck = TestGame.Motes(10).Concat(new[] { match }).Concat(TestGame.Motes(10));
        var game = TestGame.Start(cards: Cards, format: Format, firstDeck: deck);
        game.Play(C(id)).AssertOk(); Assert.Same(match, game.P1().Hand.Last().Definition);
    }
    [Fact]
    public void Matriarch_requires_actual_healing_of_a_friendly_minion()
    {
        var game = Start(); game.Play(C("GIL_190")).AssertOk();
        var ally = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Heal(game.P1().Hero, ally, 2); game.Settle(); Assert.Equal(2, game.P1().Board.Count);
        game.DealDamage(game.P2().Hero, ally, 1); game.Heal(game.P1().Hero, ally, 2); game.Settle();
        Assert.Single(game.P1().Board, m => m.Definition.Id == "GIL_190t");
    }
    [Fact]
    public void Draw_and_spell_triggers_use_own_events()
    {
        var game = Start(); var collector = game.PutOnBoard(game.P1(), C("GIL_640"));
        game.PutOnBoard(game.P1(), C("GIL_807"));
        var before = game.P1().Hand.Count; game.Play(TestCards.Coin).AssertOk();
        Assert.Equal(before + 1, game.P1().Hand.Count); Assert.Equal(C("GIL_640").Attack + 1, collector.Attack);
        game.EndTurn().AssertOk(); Assert.Equal(C("GIL_640").Attack + 1, collector.Attack);
    }
    [Fact]
    public void Forest_guide_draws_for_both_and_blood_witch_damages_only_on_own_start()
    {
        var game = Start(); game.Play(C("GIL_833")).AssertOk(); game.Play(C("GIL_693")).AssertOk();
        var first = game.P1().Hand.Count; var second = game.P2().Hand.Count;
        game.EndTurn().AssertOk(); Assert.Equal(first + 1, game.P1().Hand.Count); Assert.Equal(second + 2, game.P2().Hand.Count);
        Assert.Equal(30, game.P1().Hero.Health); game.EndTurn().AssertOk(); Assert.Equal(29, game.P1().Hero.Health);
    }
    [Fact]
    public void Lost_spirit_and_imp_buff_only_surviving_friendly_minions()
    {
        var game = Start(); var ally = game.PutOnBoard(game.P1(), TestCards.Brute); var enemy = game.PutOnBoard(game.P2(), TestCards.Brute);
        foreach (var id in new[] { "GIL_513", "GIL_608" })
        { var minion = game.PutOnBoard(game.P1(), C(id)); game.DealDamage(game.P2().Hero, minion, 100); game.Settle(); }
        Assert.Equal(5, ally.Attack); Assert.Equal(7, ally.Health); Assert.Equal(4, enemy.Attack); Assert.Equal(5, enemy.Health);
    }
    [Fact]
    public void Egg_adds_dragon_on_death_and_silence_prevents_it()
    {
        var game = Start(); var before = game.P1().Hand.Count;
        var egg = game.PutOnBoard(game.P1(), C("GIL_816")); game.DealDamage(game.P2().Hero, egg, 100); game.Settle();
        Assert.Equal(before + 1, game.P1().Hand.Count); Assert.Equal(Race.Dragon, game.P1().Hand.Last().Definition.Race);
        egg = game.PutOnBoard(game.P1(), C("GIL_816")); game.Silence(egg); game.DealDamage(game.P2().Hero, egg, 100); game.Settle();
        Assert.Equal(before + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void Pixie_refreshes_a_used_hero_power()
    {
        var game = Start(); game.P1().SetMana(10);
        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        game.UseHeroPower(game.P2().Hero.Id).AssertFails();
        game.Play(C("GIL_561")).AssertOk();
        game.P1().SetMana(10); game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        Assert.Equal(28, game.P2().Hero.Health);
    }
    [Fact]
    public void Woodcutters_axe_buffs_only_a_friendly_rush_minion()
    {
        var game = Start(); var rush = game.PutOnBoard(game.P1(), TestCards.Brute with { Keywords = Keyword.Rush });
        var other = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(C("GIL_653")).AssertOk();
        game.DestroyWeapon(game.P1()); game.Settle();
        Assert.Equal(6, rush.Attack); Assert.Equal(6, rush.Health); Assert.Equal(4, other.Attack);
    }
    [Fact]
    public void Silver_sword_buffs_after_hero_attack_and_buccaneer_requires_combo()
    {
        var game = Start(); game.Play(C("GIL_596")).AssertOk();
        var ally = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Attack(game.P1().Hero.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(5, ally.Attack); Assert.Equal(6, ally.Health);
        game.Play(C("GIL_902")).AssertOk(); Assert.Equal(C("GIL_596").Attack + 1, game.P1().Weapon!.Attack);
        var fresh = Start(); fresh.EquipWeapon(fresh.P1(), C("GIL_596"));
        fresh.Play(C("GIL_902")).AssertOk(); Assert.Equal(C("GIL_596").Attack, fresh.P1().Weapon!.Attack);
    }
    [Fact]
    public void Festeroot_hulk_counts_friendly_minion_attacks_and_crowley_requires_a_kill()
    {
        var game = Start(); var hulk = game.PutOnBoard(game.P1(), C("GIL_655"));
        var crowley = game.PutOnBoard(game.P1(), C("GIL_547"));
        var enemy = game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Attack(crowley.Id, enemy.Id).AssertOk();
        Assert.Equal(C("GIL_547").Attack + 2, crowley.Attack); Assert.Equal(C("GIL_655").Attack + 1, hulk.Attack);
        game.Attack(hulk.Id, game.P2().Hero.Id).AssertOk(); Assert.Equal(C("GIL_655").Attack + 2, hulk.Attack);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Bonfire_requires_an_elemental_played_on_previous_own_turn(bool elemental)
    {
        var game = Start(); if (elemental) game.Play(TestCards.Mote with { Race = Race.Elemental }).AssertOk();
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        var before = game.P1().Hand.Count; game.Play(C("GIL_645")).AssertOk();
        Assert.Equal(before + (elemental ? 1 : 0), game.P1().Hand.Count);
    }
    [Theory]
    [InlineData("GIL_661", 6)]
    [InlineData("GIL_835", 2)]
    public void Healing_spells_and_squashling_restore_printed_amount(string id, int amount)
    {
        var game = Start(); game.DealDamage(game.P2().Hero, game.P1().Hero, 8);
        var ally = game.PutOnBoard(game.P1(), TestCards.Brute); game.DealDamage(game.P2().Hero, ally, 2);
        game.Play(C(id), id == "GIL_835" ? game.P1().Hero : null).AssertOk();
        Assert.Equal(22 + amount, game.P1().Hero.Health); Assert.Equal(id == "GIL_661" ? 5 : 3, ally.Health);
        Assert.Equal(30, game.P2().Hero.Health);
    }
    [Fact]
    public void Invocation_discovers_a_battlecry_minion_and_inspector_removes_enemy_secrets()
    {
        var game = Start(); var before = game.P1().Hand.Count;
        game.Play(C("GIL_836")).AssertOk();
        Assert.Equal(before + 1, game.P1().Hand.Count);
        Assert.Equal(CardType.Minion, game.P1().Hand.Last().Definition.Type);
        Assert.NotEmpty(game.P1().Hand.Last().Definition.OnPlay);
        game.EndTurn().AssertOk(); game.Play(C("POOL_SECRET")).AssertOk();
        game.EndTurn().AssertOk(); game.Play(C("GIL_648")).AssertOk(); Assert.Empty(game.P2().Secrets);
    }
    [Fact]
    public void Filtered_draw_does_not_fire_for_no_match_or_burned_card()
    {
        var game = Start(); var collector = game.PutOnBoard(game.P1(), C("GIL_640"));
        game.Play(C("GIL_581")).AssertOk(); Assert.Equal(C("GIL_640").Attack, collector.Attack);
        while (!game.P1().IsHandFull) game.Give(game.P1(), TestCards.Mote);
        game.DrawMatching(game.P1(), new BrewStone.Engine.Cards.Effects.Filter { Type = CardType.Minion }); game.Settle();
        Assert.Equal(C("GIL_640").Attack, collector.Attack);
    }
}
