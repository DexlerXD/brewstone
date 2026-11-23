using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayAdvancedTests
{
    private static readonly string[] Formats = { "standard-boomsday-release", "standard-boomsday-final" };
    private static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, id =>
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(BoomsdayAdvancedTests).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        var imported = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("fixture.json", imported.Json)).Database).With(("both.json", """
        {"set":"CORE","cards":[{"id":"A_BOTH","name":"Both","type":"minion","cost":0,"attack":1,"health":2,"playerAuras":["chooseBoth"]}]}
        """));
    });
    private static Game Start(string format) => TestGame.Start(cards: Databases[format], format: GameFormat.Get(format));
    private static IEnumerable<object[]> Both(params object[][] rows) => from format in Formats from row in rows select new object[] { format }.Concat(row).ToArray();
    public static IEnumerable<object[]> Snapshots => Both(Array.Empty<object>());

    [Theory, MemberData(nameof(Snapshots))]
    public void Galvanizer_discounts_only_mechs_in_hand_and_stacks(string format)
    {
        var g = Start(format); var p = g.P1();
        var mech = g.Give(p, g.Cards.Get("BOT_309")); var other = g.Give(p, TestCards.Brute);
        var spell = g.Give(p, TestCards.Coin); var deck = g.ShuffleCardIntoDeck(p, mech.Definition);
        g.Play(g.Cards.Get("BOT_907")).AssertOk(); g.Play(g.Cards.Get("BOT_907")).AssertOk();
        Assert.Equal(0, g.GetCost(mech)); Assert.Equal(-2, mech.CostChange);
        Assert.Equal(0, other.CostChange); Assert.Equal(0, spell.CostChange); Assert.Equal(0, deck.CostChange);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Kaboom_bot_and_blightnozzle_crawler_use_their_real_deathrattles(string format)
    {
        var g = Start(format); var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        var bot = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_606")); g.Destroy(bot); g.Settle();
        Assert.Equal(4, enemy.Damage); Assert.Equal(30, g.P2().Hero.Health);
        var crawler = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_565")); g.Destroy(crawler); g.Settle();
        var ooze = Assert.Single(g.P1().Board); Assert.Equal("BOT_565t", ooze.Definition.Id);
        Assert.Equal(1, ooze.Attack); Assert.Equal(1, ooze.Health);
        Assert.True(ooze.HasKeyword(Keyword.Poisonous)); Assert.True(ooze.HasKeyword(Keyword.Rush));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Loose_specimen_splits_six_damage_among_other_friendly_minions_only(string format)
    {
        var g = Start(format); var a = g.PutOnBoard(g.P1(), TestCards.Brute with { Health = 20 });
        var b = g.PutOnBoard(g.P1(), TestCards.Brute with { Health = 20 }); var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("BOT_544")).AssertOk();
        Assert.Equal(6, a.Damage + b.Damage); Assert.Equal(0, g.P1().Board.Last().Damage); Assert.Equal(0, enemy.Damage);
    }

    public static IEnumerable<object[]> Aligners => Both(new object[] { 1 }, new object[] { 2 });
    [Theory, MemberData(nameof(Aligners))]
    public void Star_aligner_counts_itself_and_requires_exactly_seven_current_health(string format, int others)
    {
        var g = Start(format);
        for (var i = 0; i < others; i++) g.PutOnBoard(g.P1(), TestCards.Brute with { Health = 7 });
        g.PutOnBoard(g.P1(), TestCards.Brute with { Health = 8 });
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute with { Health = 20 });
        g.Play(g.Cards.Get("BOT_552")).AssertOk();
        Assert.Equal(others == 2 ? 23 : 30, g.P2().Hero.Health); Assert.Equal(others == 2 ? 7 : 0, enemy.Damage);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Brainstormer_counts_spells_in_hand_after_the_source_left_it(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); g.Give(g.P1(), TestCards.Coin); g.Give(g.P1(), TestCards.Coin);
        g.Give(g.P1(), TestCards.Brute); g.Play(g.Cards.Get("BOT_413")).AssertOk();
        Assert.Equal(g.Cards.Get("BOT_413").Health + 2, Assert.Single(g.P1().Board).Health);
    }

    public static IEnumerable<object[]> Electro => Both(new object[] { -1, false }, new object[] { 0, true }, new object[] { 1, true });
    [Theory, MemberData(nameof(Electro))]
    public void Electrowright_checks_current_cost_instead_of_printed_cost(string format, int change, bool buff)
    {
        var g = Start(format); g.P1().Hand.Clear(); var spell = g.Give(g.P1(), TestCards.Coin with { Cost = 5 });
        g.ChangeCost(spell, change); g.Play(g.Cards.Get("BOT_550")).AssertOk();
        Assert.Equal(g.Cards.Get("BOT_550").Attack + (buff ? 1 : 0), Assert.Single(g.P1().Board).Attack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Piloted_reaper_summons_a_discounted_hand_minion_with_its_buffs_without_playing_it(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear();
        var card = g.Give(p, TestCards.Brute); g.ChangeCost(card, -2); g.BuffInHand(card, 2, 3);
        g.Give(p, TestCards.Coin); g.Play(g.Cards.Get("BOT_267")).AssertOk(); var reaper = Assert.Single(p.Board);
        var from = g.Log.Count; g.Destroy(reaper); g.Settle(); var summoned = Assert.Single(p.Board);
        Assert.Equal(card.Id, summoned.Id); Assert.Equal(6, summoned.Attack); Assert.Equal(8, summoned.Health);
        Assert.DoesNotContain(card, p.Hand); Assert.DoesNotContain(g.Log.Skip(from), e => e is CardPlayed);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Crystology_uses_current_attack_and_excludes_spells_and_buffed_two_attack_minions(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear();
        var reduced = g.ShuffleCardIntoDeck(p, TestCards.Mote with { Attack = 2 }); g.BuffInHand(reduced, -1, 0);
        var increased = g.ShuffleCardIntoDeck(p, TestCards.Mote); g.BuffInHand(increased, 1, 0);
        var natural = g.ShuffleCardIntoDeck(p, g.Cards.Get("BOT_309"));
        var spell = g.ShuffleCardIntoDeck(p, TestCards.Coin with { Attack = 1 });
        g.Play(g.Cards.Get("BOT_909")).AssertOk();
        Assert.Contains(reduced, p.Hand); Assert.Contains(natural, p.Hand); Assert.Contains(increased, p.Deck); Assert.Contains(spell, p.Deck);
        Assert.Equal(2, p.Deck.Count); Assert.Equal(2, g.Cards.Get("BOT_909").Cost);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Psychmelon_draws_seven_eight_nine_ten_in_order_using_modified_deck_costs(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear(); var expected = new List<Card>();
        for (var cost = 7; cost <= 10; cost++)
        {
            var c = g.ShuffleCardIntoDeck(p, TestCards.Brute with { Cost = cost + 1 }); g.ChangeCost(c, -1); expected.Add(c);
        }
        var spell = g.ShuffleCardIntoDeck(p, TestCards.Coin with { Cost = 9 }); var from = g.Log.Count;
        g.Play(g.Cards.Get("BOT_404")).AssertOk();
        Assert.Equal(expected.Select(c => c.Id), g.Log.Skip(from).OfType<CardDrawn>().Select(e => e.CardId));
        Assert.Same(spell, Assert.Single(p.Deck));
    }

    public static IEnumerable<object[]> MyraHands => Both(new object[] { false }, new object[] { true });
    [Theory, MemberData(nameof(MyraHands))]
    public void Myra_empties_the_deck_even_when_the_hand_fills_and_does_not_add_fatigue(string format, bool empty)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear();
        while (p.Hand.Count < 8) g.Give(p, TestCards.Mote);
        if (!empty) for (var i = 0; i < 5; i++) g.ShuffleCardIntoDeck(p, TestCards.Mote);
        var from = g.Log.Count; g.Play(g.Cards.Get("BOT_242")).AssertOk();
        Assert.Empty(p.Deck); Assert.Equal(empty ? 8 : 10, p.Hand.Count); Assert.Equal(0, p.Fatigue);
        Assert.Equal(empty ? 0 : 3, g.Log.Skip(from).OfType<CardBurned>().Count());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Pogo_hopper_counts_only_previous_plays_including_previous_turns(string format)
    {
        var g = Start(format); var p = g.P1(); var pogo = g.Cards.Get("BOT_283");
        g.Give(p, pogo); g.ShuffleCardIntoDeck(p, pogo); g.ShuffleCardIntoDeck(p, pogo);
        g.Play(pogo).AssertOk(); var first = Assert.Single(p.Board); Assert.Equal(1, first.Attack);
        g.SummonCopy(first); g.ReturnToHand(first); g.Play(pogo).AssertOk(); Assert.Equal(3, p.Board.Last().Attack);
        g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); g.Play(pogo).AssertOk(); Assert.Equal(5, p.Board.Last().Attack);
    }

    public static IEnumerable<object[]> CopyBoards => Both(new object[] { false }, new object[] { true });
    [Theory, MemberData(nameof(CopyBoards))]
    public void Eureka_preserves_the_hand_card_and_copies_enchantments_unless_the_board_is_full(string format, bool full)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var original = g.Give(p, TestCards.Brute);
        g.BuffInHand(original, 2, 3); original.ExtraKeywords = Keyword.Taunt;
        g.GiveDeathrattle(original, new[] { new DrawEffect() });
        if (full) for (var i = 0; i < Player.MaxBoardSize; i++) g.PutOnBoard(p, TestCards.Mote);
        g.Play(g.Cards.Get("BOT_099")).AssertOk(); Assert.Contains(original, p.Hand);
        if (full) Assert.Equal(Player.MaxBoardSize, p.Board.Count);
        else
        {
            var copy = Assert.Single(p.Board); Assert.NotEqual(original.Id, copy.Id);
            Assert.Equal(6, copy.Attack); Assert.Equal(8, copy.Health); Assert.True(copy.HasTaunt); Assert.Single(copy.ExtraDeathrattles);
        }
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Ectomancy_copies_each_original_demon_once_including_damage_and_buffs(string format)
    {
        var g = Start(format); var a = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_224")); g.Buff(a, 2, 3); g.DealDamage(null, a, 1);
        g.PutOnBoard(g.P1(), g.Cards.Get("BOT_443")); g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309"));
        g.Play(g.Cards.Get("BOT_521")).AssertOk(); Assert.Equal(5, g.P1().Board.Count);
        var copies = g.P1().Board.Where(m => m.Definition.Id == a.Definition.Id).ToList();
        Assert.Equal(2, copies.Count); Assert.All(copies, m => { Assert.Equal(4, m.Attack); Assert.Equal(4, m.Health); });
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Storm_bringer_transforms_only_friendly_minions_without_triggering_deathrattles(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), g.Cards.Get("BOT_031")); g.PutOnBoard(g.P1(), TestCards.Mote);
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute); g.Play(g.Cards.Get("BOT_245")).AssertOk();
        Assert.Equal(2, g.P1().Board.Count); Assert.All(g.P1().Board, m => Assert.Equal(Rarity.Legendary, m.Definition.Rarity));
        Assert.Same(enemy, Assert.Single(g.P2().Board)); Assert.Equal(30, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Soul_infusion_buffs_the_leftmost_minion_and_topsy_turvy_uses_current_health(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.Give(p, TestCards.Coin);
        var left = g.Give(p, TestCards.Brute); var right = g.Give(p, TestCards.Mote);
        g.Play(g.Cards.Get("BOT_263")).AssertOk(); Assert.Equal(2, left.BuffAttack); Assert.Equal(2, left.BuffHealth); Assert.Equal(0, right.BuffAttack);
        var target = g.PutOnBoard(p, TestCards.Brute); g.DealDamage(null, target, 2);
        g.Play(g.Cards.Get("BOT_517"), target).AssertOk(); Assert.Equal(3, target.Attack); Assert.Equal(4, target.Health);
    }

    public static IEnumerable<object[]> Taurens => Both(new object[] { 0, false }, new object[] { 1, false }, new object[] { 0, true });
    [Theory, MemberData(nameof(Taurens))]
    public void Tending_tauren_applies_the_selected_effect_or_both_without_buffing_new_treants(string format, int choice, bool both)
    {
        var g = Start(format); var target = g.PutOnBoard(g.P1(), TestCards.Mote);
        if (both) g.PutOnBoard(g.P1(), g.Cards.Get("A_BOTH"));
        var card = g.Give(g.P1(), g.Cards.Get("BOT_422")); g.P1().SetMana(6);
        g.PlayCard(card.Id, option: both ? null : choice).AssertOk();
        Assert.Equal(choice == 0 || both ? 2 : 1, target.Attack);
        var trees = g.P1().Board.Where(m => m.Definition.Id == "EX1_158t").ToList();
        Assert.Equal(choice == 1 || both ? 2 : 0, trees.Count); Assert.All(trees, m => { Assert.Equal(2, m.Attack); Assert.Equal(2, m.Health); });
        Assert.Equal(3, g.P1().Board.Single(m => m.Id == card.Id).Attack);
    }

    public static IEnumerable<object[]> Chemists => Both(new object[] { false }, new object[] { true });
    [Theory, MemberData(nameof(Chemists))]
    public void Crazed_chemist_requires_a_target_only_during_combo(string format, bool combo)
    {
        var g = Start(format); var target = g.PutOnBoard(g.P1(), TestCards.Mote);
        if (combo) g.Play(TestCards.Coin).AssertOk();
        g.Play(g.Cards.Get("BOT_576"), combo ? target : null).AssertOk(); Assert.Equal(combo ? 5 : 1, target.Attack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Shooting_star_hits_the_target_and_its_two_neighbors_with_spell_damage(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), TestCards.Apprentice);
        var targets = Enumerable.Range(0, 4).Select(_ => g.PutOnBoard(g.P2(), TestCards.Brute)).ToList();
        g.Play(g.Cards.Get("BOT_453"), targets[1]).AssertOk();
        Assert.Equal(new[] { 2, 2, 2, 0 }, targets.Select(m => m.Damage)); Assert.Equal(30, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Thunderhead_summons_sparks_after_the_overload_spell_resolves(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), g.Cards.Get("BOT_407"));
        g.Play(g.Cards.Get("BOT_246")).AssertOk(); var sparks = g.P1().Board.Where(m => m.Definition.Id == "BOT_102t").ToList();
        Assert.Equal(2, sparks.Count); Assert.All(sparks, m => { Assert.Equal(0, m.Damage); Assert.True(m.HasKeyword(Keyword.Rush)); });
        g.Play(TestCards.Coin).AssertOk(); Assert.Equal(3, g.P1().Board.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Meteorologist_counts_the_remaining_hand_and_ignores_spell_damage(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.PutOnBoard(p, TestCards.Apprentice);
        for (var i = 0; i < 3; i++) g.Give(p, TestCards.Coin);
        g.Play(g.Cards.Get("BOT_601")).AssertOk(); Assert.Equal(27, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Astromancer_summons_a_minion_of_the_remaining_hand_size(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); for (var i = 0; i < 3; i++) g.Give(g.P1(), TestCards.Mote);
        g.Play(g.Cards.Get("BOT_256")).AssertOk(); Assert.Equal(2, g.P1().Board.Count); Assert.Equal(3, g.P1().Board.Last().Definition.Cost);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Violet_haze_and_cybertech_chip_use_filtered_generation(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); g.Play(g.Cards.Get("BOT_084")).AssertOk();
        Assert.Equal(2, g.P1().Hand.Count); Assert.All(g.P1().Hand, c => Assert.NotEmpty(c.Definition.Deathrattle));
        g.PutOnBoard(g.P1(), TestCards.Mote); g.PutOnBoard(g.P1(), TestCards.Mote);
        g.Play(g.Cards.Get("BOT_438")).AssertOk(); var from = g.P1().Hand.Count;
        foreach (var m in g.P1().Board.ToList()) g.Destroy(m); g.Settle();
        Assert.Equal(from + 2, g.P1().Hand.Count);
        Assert.All(g.P1().Hand.Skip(from), c => Assert.True(c.Definition.Race is Race.Mechanical or Race.All));
    }

    public static IEnumerable<object[]> MechaThuns => Both(new object[] { "none" }, new object[] { "hand" }, new object[] { "deck" }, new object[] { "board" });
    [Theory, MemberData(nameof(MechaThuns))]
    public void Mechathun_requires_empty_hand_deck_and_battlefield(string format, string blocker)
    {
        var g = Start(format); var p = g.P1(); var mecha = g.PutOnBoard(p, g.Cards.Get("BOT_424")); p.Hand.Clear(); p.Deck.Clear();
        if (blocker == "hand") g.Give(p, TestCards.Mote);
        if (blocker == "deck") g.ShuffleCardIntoDeck(p, TestCards.Mote);
        if (blocker == "board") g.PutOnBoard(p, TestCards.Mote);
        g.Destroy(mecha); g.Settle(); Assert.Equal(blocker == "none" ? GamePhase.Over : GamePhase.Playing, g.Phase);
    }
}
