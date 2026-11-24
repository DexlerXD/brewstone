using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using static BrewStone.Engine.Tests.BoomsdayCompletionFixture;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayHeroesTests
{
    public static IEnumerable<object[]> Snapshots => Formats.Select(f => new object[] { f });
    private static readonly string[] Powers = { "BOT_238p1", "BOT_238p2", "BOT_238p3", "BOT_238p4", "BOT_238p6" };

    [Theory, MemberData(nameof(Snapshots))]
    public void Boom_grants_rush_to_existing_and_future_mechs_and_chooses_a_real_power_immediately(string format)
    {
        var g = Start(format); var mech = g.Board("BOT_309"); g.Cast("BOT_238");
        Assert.Equal(7, g.P1().Hero.Armor); Assert.True(mech.HasKeyword(Keyword.Rush));
        Assert.Contains(g.P1().HeroPower.Id, Powers);
        var future = g.Board("BOT_309"); Assert.True(future.HasKeyword(Keyword.Rush));
        var nonMech = g.Board("T_BRUTE"); Assert.False(nonMech.HasKeyword(Keyword.Rush));
        Assert.Equal(g.P1().HeroPower.Id, GameView.Build(g, 0).Me.HeroPower.Card.Id);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Boom_power_changes_each_owners_turn_without_immediate_repeats(string format)
    {
        var g = Start(format); g.Cast("BOT_238");
        for (var i = 0; i < 6; i++)
        {
            var before = g.P1().HeroPower.Id; g.EndTurn().AssertOk(); Assert.Equal(before, g.P1().HeroPower.Id);
            g.EndTurn().AssertOk(); Assert.NotEqual(before, g.P1().HeroPower.Id); Assert.Contains(g.P1().HeroPower.Id, Powers);
        }
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Boom_powers_damage_gain_armor_discover_and_summon_rush_microbots(string format)
    {
        var g = Start(format); var p = g.P1(); g.Cast("BOT_238");
        g.ReplaceHeroPower(p, g.C("BOT_238p1")); p.SetMana(10); g.UseHeroPower(g.P2().Hero.Id).AssertOk(); Assert.Equal(27, g.P2().Hero.Health);
        g.ReplaceHeroPower(p, g.C("BOT_238p2")); p.SetMana(10); g.UseHeroPower().AssertOk(); Assert.Equal(14, p.Hero.Armor);
        var minion = g.Board("T_BRUTE", g.P2()); g.ReplaceHeroPower(p, g.C("BOT_238p3")); p.SetMana(10); g.UseHeroPower().AssertOk();
        Assert.Equal(26, g.P2().Hero.Health); Assert.Equal(1, minion.Damage);
        p.Hand.Clear(); g.ReplaceHeroPower(p, g.C("BOT_238p4")); p.SetMana(10); g.UseHeroPower().AssertOk();
        Assert.Equal(Race.Mechanical, p.Hand.Single().Definition.Race);
        g.ReplaceHeroPower(p, g.C("BOT_238p6")); p.SetMana(10); g.UseHeroPower().AssertOk(); Assert.Equal(3, p.Board.Count);
        Assert.All(p.Board, m => { Assert.Equal((1, 1), (m.Attack, m.Health)); Assert.True(m.HasKeyword(Keyword.Rush)); });
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Replacing_booms_power_stops_its_rotation_but_keeps_the_permanent_rush_grant(string format)
    {
        var g = Start(format); g.Cast("BOT_238"); g.ReplaceHeroPower(g.P1(), TestCards.MageHero.HeroPowerId is { } id ? g.C(id) : throw new Exception());
        g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); Assert.Equal(TestCards.MageHero.HeroPowerId, g.P1().HeroPower.Id);
        Assert.True(g.Board("BOT_309").HasKeyword(Keyword.Rush));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Whizbangs_eighteen_historical_recipes_are_complete_legal_and_available(string format)
    {
        var pool = StartingDeckPool.Get("whizbang-boomsday"); var cards = Databases[format];
        Assert.Equal(18, pool.Decks.Count);
        Assert.Equal(9, pool.Decks.Select(d => d.Hero).Distinct().Count());
        Assert.All(pool.Decks.GroupBy(d => d.Hero), group => Assert.Equal(2, group.Count()));
        foreach (var recipe in pool.Decks)
        {
            Assert.Equal(30, recipe.Cards.Count);
            Assert.Empty(DeckRules.Validate(cards.Get(recipe.Hero), recipe.Cards.Select(cards.Get).ToArray(), GameFormat.Get(format)));
            Assert.DoesNotContain("BOT_914", recipe.Cards);
        }
    }

    private static Game WhizbangGame(string format, ulong seed)
    {
        var cards = Databases[format];
        return new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "Whizbang", Hero = cards.Get("HERO_08"), Deck = new[] { cards.Get("BOT_914") } },
            Second = new PlayerSetup { Name = "Other", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToArray() },
            Cards = cards, Format = GameFormat.Get(format), CoinId = TestCards.CoinId,
            Seed = seed, ShuffleDecks = true, DominantPlayer = 0,
        });
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Whizbang_replaces_the_deck_and_standard_hero_before_mulligan_with_deterministic_randomness(string format)
    {
        var a = WhizbangGame(format, 42); var b = WhizbangGame(format, 42);
        Assert.Equal(30, a.P1().Deck.Count); Assert.Equal(30, a.P1().StartingDeck.Count);
        Assert.Equal(a.P1().Hero.Definition.Id, b.P1().Hero.Definition.Id);
        Assert.Equal(a.P1().Deck.Select(c => c.Definition.Id), b.P1().Deck.Select(c => c.Definition.Id));
        Assert.DoesNotContain(a.P1().Deck, c => c.Definition.Id == "BOT_914");
        Assert.All(a.P1().Deck, c => Assert.True(c.Definition.IsUsableBy(a.P1().Hero.Definition.Class)));
        a.Start(); Assert.Equal(GamePhase.Playing, a.Phase); Assert.NotEmpty(a.P1().Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Whizbang_is_a_legal_one_card_deck_and_cannot_share_a_deck_with_other_cards(string format)
    {
        var cards = Databases[format]; var hero = cards.Get("HERO_08"); var whizbang = cards.Get("BOT_914"); var f = GameFormat.Get(format);
        Assert.Empty(DeckRules.Validate(hero, new[] { whizbang }, f));
        Assert.NotEmpty(DeckRules.Validate(hero, new[] { whizbang, cards.Get("BOT_098") }, f));
        var setup = new PlayerSetup { Name = "W", Hero = hero, Deck = new[] { whizbang } };
        var code = DeckCode.FromSetup(setup); var restored = DeckCode.ToPlayerSetup(code, cards, "Restored");
        Assert.Equal("BOT_914", restored.Deck.Single().Id); Assert.Empty(DeckRules.Validate(restored.Hero, restored.Deck, f));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Generated_whizbang_in_hand_is_an_ordinary_four_five_minion(string format)
    {
        var g = Start(format); var deck = g.P1().Deck.Select(c => c.Id).ToArray(); g.Cast("BOT_914");
        Assert.Equal(deck, g.P1().Deck.Select(c => c.Id)); Assert.Equal((4, 5), (g.P1().Board.Single().Attack, g.P1().Board.Single().Health));
    }
}
