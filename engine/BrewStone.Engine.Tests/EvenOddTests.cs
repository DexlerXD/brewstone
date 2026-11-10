using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public class EvenOddTests
{
    private static readonly CardDatabase Cards = EvenOddTestCards.Load();
    private static CardDefinition Filler(int cost) => TestCards.Mote with { Cost = cost };
    private static Game Start(string source, int fillerCost, int hero = 1,
        IEnumerable<CardDefinition>? extra = null, ScriptedChoices? choices = null, bool sourceLast = false)
    {
        var deck = new[] { Cards.Get(source) }.Concat(Enumerable.Repeat(Filler(fillerCost), 20)).ToList();
        if (sourceLast) { deck.RemoveAt(0); deck.Add(Cards.Get(source)); }
        if (extra is not null) deck.InsertRange(0, extra);
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "A", Hero = Cards.Get($"HERO_{hero:00}"), Deck = deck },
            Second = new PlayerSetup { Name = "B", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            Cards = Cards, Format = EvenOddTestCards.Format, CoinId = TestCards.CoinId, ShuffleDecks = false,
            Choices = choices ?? new ScriptedChoices(),
        });
        game.Start();
        return game;
    }

    [Theory]
    [InlineData("GIL_692", 0, true)]
    [InlineData("GIL_692", 2, true)]
    [InlineData("GIL_692", 1, false)]
    [InlineData("GIL_826", 1, true)]
    [InlineData("GIL_826", 3, true)]
    [InlineData("GIL_826", 0, false)]
    [InlineData("GIL_826", 2, false)]
    public void Starting_effect_checks_printed_costs_including_zero(string id, int cost, bool enabled)
    {
        var game = Start(id, cost);
        if (id == "GIL_692") Assert.Equal(enabled ? 1 : 2, game.GetHeroPowerCost(game.P1()));
        else Assert.Equal(enabled ? "AT_132_WARRIOR" : "CS2_102", game.P1().HeroPower.Id);
        Assert.Equal(2, game.GetHeroPowerCost(game.P2()));
        Assert.Equal(enabled ? 1 : 0, game.Log.OfType<StartingHeroPowerChanged>().Count());
    }

    [Theory]
    [InlineData("GIL_826", false)]
    [InlineData("GIL_826", true)]
    [InlineData("GIL_692", false)]
    [InlineData("GIL_692", true)]
    public void Starting_effect_works_from_opening_hand_or_remaining_deck(string id, bool sourceLast)
    {
        var game = Start(id, id == "GIL_826" ? 1 : 2, sourceLast: sourceLast,
            choices: new ScriptedChoices { OnMulligan = (_, hand) => hand.Select(c => c.Id) });
        if (id == "GIL_826") Assert.Equal("AT_132_WARRIOR", game.P1().HeroPower.Id);
        else Assert.Equal(1, game.GetHeroPowerCost(game.P1()));
        // Playing the minion later is not another upgrade; nor is drawing it required.
        game.ReplaceHeroPower(game.P1(), Cards.Get("CS2_034"));
        game.P1().Hand.Clear();
        game.Play(Cards.Get(id)).AssertOk();
        Assert.Equal("CS2_034", game.P1().HeroPower.Id);
        Assert.Equal(2, game.GetHeroPowerCost(game.P1()));
    }

    [Fact]
    public void Both_leaders_in_a_mixed_deck_are_legal_but_neither_effect_activates()
    {
        var deck = new[] { Cards.Get("GIL_826"), Cards.Get("GIL_692") }.Concat(
            Enumerable.Range(0, 14).SelectMany(i => Enumerable.Repeat(Filler(2) with { Id = $"P_{i}", Set = "CORE" }, 2))).ToList();
        Assert.Empty(DeckRules.Validate(Cards.Get("HERO_01"), deck, EvenOddTestCards.Format));
        var game = TestGame.Start(cards: Cards, format: EvenOddTestCards.Format, firstHero: Cards.Get("HERO_01"), firstDeck: deck);
        Assert.Equal("CS2_102", game.P1().HeroPower.Id);
        Assert.Equal(2, game.GetHeroPowerCost(game.P1()));
    }

    [Fact]
    public void Drawing_an_ineligible_card_does_not_make_the_starting_deck_eligible()
    {
        var wrong = Filler(1) with { Id = "WRONG" };
        var game = Start("GIL_692", 2, extra: new[] { wrong });
        Assert.Contains(game.P1().Hand, c => c.Definition.Id == "WRONG");
        Assert.DoesNotContain(game.P1().Deck, c => c.Definition.Id == "WRONG");
        Assert.Equal(2, game.GetHeroPowerCost(game.P1()));
        var context = new EffectContext(game, game.P1(), game.P1().Hero, null);
        Assert.True(new DeckCostParityCondition { Parity = CostParity.Even }.IsMet(context));
        Assert.False(new DeckCostParityCondition { Parity = CostParity.Even, Starting = true }.IsMet(context));
    }

    [Fact]
    public void Starting_deck_parity_ignores_cards_added_by_an_earlier_start_effect()
    {
        var cards = Cards.With(("start.json", """
            { "cards": [
              { "id": "P_ADD", "name": "Add", "type": "minion", "cost": 1, "attack": 1, "health": 1,
                "startOfGame": [ { "do": "shuffleIntoDeck", "card": "P_EVEN", "count": 5 } ] },
              { "id": "P_EVEN", "name": "Even", "type": "minion", "cost": 2, "attack": 1, "health": 1 }
            ] }
            """));
        var game = TestGame.Start(cards: cards, format: EvenOddTestCards.Format, firstHero: cards.Get("HERO_01"),
            firstDeck: new[] { cards.Get("P_ADD"), cards.Get("GIL_826") }.Concat(Enumerable.Repeat(Filler(1), 20)));
        Assert.Equal("AT_132_WARRIOR", game.P1().HeroPower.Id);
        Assert.Contains(game.P1().Deck.Concat(game.P1().Hand), c => c.Definition.Id == "P_EVEN");
        Assert.DoesNotContain(game.P1().StartingDeck, c => c.Id == "P_EVEN");
    }

    [Fact]
    public void Individual_cost_changes_do_not_change_printed_deck_parity()
    {
        var game = Start("GIL_692", 2);
        foreach (var card in game.P1().Deck) game.ChangeCost(card, -1);
        var context = new EffectContext(game, game.P1(), game.P1().Hero, null);
        Assert.All(game.P1().Deck, c => Assert.Equal(1, game.GetCost(c)));
        Assert.True(new DeckCostParityCondition { Parity = CostParity.Even }.IsMet(context));
    }

    [Theory]
    [InlineData(1, "AT_132_WARRIOR")]
    [InlineData(2, "AT_132_SHAMAN")]
    [InlineData(3, "AT_132_ROGUE")]
    [InlineData(4, "AT_132_PALADIN")]
    [InlineData(5, "AT_132_HUNTER")]
    [InlineData(6, "AT_132_DRUID")]
    [InlineData(7, "AT_132_WARLOCK")]
    [InlineData(8, "AT_132_MAGE")]
    [InlineData(9, "AT_132_PRIEST")]
    public void Baku_upgrades_and_executes_each_basic_hero_power(int hero, string expected)
    {
        var game = Start("GIL_826", 1, hero);
        Assert.Equal(expected, game.P1().HeroPower.Id);
        Assert.Equal(2, game.GetHeroPowerCost(game.P1()));
        var view = GameView.Build(game, 0).Me.HeroPower;
        Assert.Equal(expected, view.Card.Id);
        Assert.Equal(2, view.Cost);
        game.P1().SetMana(10);
        if (hero == 9) game.DealDamage(game.P2().Hero, game.P1().Hero, 6);
        var hand = game.P1().Hand.Count;
        var health = game.P1().Hero.Health;
        game.UseHeroPower(hero == 8 ? game.P2().Hero.Id : hero == 9 ? game.P1().Hero.Id : null).AssertOk();
        Assert.Equal(8, game.P1().Mana);
        game.UseHeroPower().AssertFails();
        switch (hero)
        {
            case 1: Assert.Equal(4, game.P1().Hero.Armor); break;
            case 2: Assert.Single(game.P1().Board); break;
            case 3:
                Assert.Equal(2, game.P1().Weapon!.Attack);
                Assert.Equal(2, game.P1().Weapon!.Durability); break;
            case 4: Assert.Equal(2, game.P1().Board.Count); break;
            case 5: Assert.Equal(27, game.P2().Hero.Health); break;
            case 6:
                Assert.Equal(2, game.P1().Hero.Attack);
                Assert.Equal(2, game.P1().Hero.Armor);
                game.EndTurn().AssertOk(); Assert.Equal(0, game.P1().Hero.Attack); break;
            case 7:
                Assert.Equal(hand + 1, game.P1().Hand.Count);
                Assert.Equal(health, game.P1().Hero.Health); break;
            case 8: Assert.Equal(28, game.P2().Hero.Health); break;
            case 9: Assert.Equal(health + 4, game.P1().Hero.Health); break;
        }
    }

    [Fact]
    public void Totemic_slam_offers_all_four_totems_and_allows_duplicates_but_not_a_full_board()
    {
        var picks = 0;
        var game = Start("GIL_826", 1, hero: 2, choices: new ScriptedChoices
        {
            OnChoose = (_, request) =>
            {
                Assert.Equal(new[] { "CS2_050", "CS2_051", "NEW1_009", "CS2_052" }, request.Options.Select(c => c.Id));
                picks++; return 0;
            },
        });
        for (var i = 0; i < 2; i++)
        {
            game.P1().SetMana(10);
            game.UseHeroPower().AssertOk();
            game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        }
        Assert.Equal(2, picks);
        Assert.All(game.P1().Board, m => Assert.Equal("CS2_050", m.Definition.Id));
        while (!game.P1().IsBoardFull) game.PutOnBoard(game.P1(), TestCards.Mote);
        game.P1().SetMana(10);
        Assert.False(GameView.Build(game, 0).Me.HeroPower.Usable);
        game.UseHeroPower().AssertFails("full");
        Assert.Equal(10, game.P1().Mana);
        Assert.Equal(2, picks);
    }

    [Fact]
    public void Upgraded_paladin_power_summons_one_recruit_if_only_one_space_is_free()
    {
        var game = Start("GIL_826", 1, hero: 4);
        for (var i = 0; i < 6; i++) game.PutOnBoard(game.P1(), TestCards.Mote);
        game.P1().SetMana(2);
        game.UseHeroPower().AssertOk();
        Assert.Equal(7, game.P1().Board.Count);
        Assert.Equal("CS2_101t", game.P1().Board.Last().Definition.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Genn_discount_is_lost_when_the_power_is_replaced(bool replaceHero)
    {
        var game = Start("GIL_692", 2);
        Assert.Equal(1, game.GetHeroPowerCost(game.P1()));
        if (replaceHero) game.ReplaceHero(game.P1(), Cards.Get("HERO_08"), setHealth: false);
        else game.ReplaceHeroPower(game.P1(), Cards.Get("CS2_034"));
        Assert.Equal(2, game.GetHeroPowerCost(game.P1()));
        // Raza's existing game-wide override still survives replacements.
        new SetHeroPowerCostEffect { Cost = 0 }.Execute(new EffectContext(game, game.P1(), game.P1().Hero, null));
        game.ReplaceHeroPower(game.P1(), Cards.Get("CS2_056"));
        Assert.Equal(0, game.GetHeroPowerCost(game.P1()));
    }

    [Fact]
    public void Baku_does_not_upgrade_a_custom_or_replacement_power()
    {
        var hero = TestCards.MageHero;
        var game = TestGame.Start(firstHero: hero, cards: Cards, format: EvenOddTestCards.Format,
            firstDeck: new[] { Cards.Get("GIL_826") });
        Assert.Equal(hero.HeroPowerId, game.P1().HeroPower.Id);
    }

    [Fact]
    public void Missing_upgraded_power_data_disables_Baku_instead_of_creating_a_free_power()
    {
        var cards = EvenOddTestCards.Load(omit: "AT_132_MAGE");
        Assert.False(cards.Get("GIL_826").IsImplemented);
        Assert.True(cards.Get("GIL_692").IsImplemented);
    }

    [Theory]
    [InlineData("""{ "do": "draw", "if": { "deckCostParity": { "parity": "maybe" } } }""", "unknown value 'maybe'")]
    [InlineData("""{ "do": "draw", "if": { "deckCostParity": { "parity": "odd", "strting": true } } }""", "unknown field 'strting'")]
    [InlineData("""{ "do": "upgradeHeroPower", "upgrades": [] }""", "needs at least one")]
    [InlineData("""{ "do": "upgradeHeroPower", "upgrades": [{"from":"T_HP_PING","to":"T_MOTE"}] }""", "must be a HeroPower")]
    public void Invalid_parity_or_upgrade_configuration_is_rejected(string effect, string error)
    {
        var exception = Assert.Throws<CardDataException>(() => TestCards.With($$"""
            { "id": "P_BAD", "name": "Bad", "type": "spell", "effects": [ {{effect}} ] }
            """));
        Assert.Contains(exception.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Power_changes_are_presented_only_after_both_mulligans()
    {
        using var session = new GameSession(new GameSetup
        {
            First = new PlayerSetup { Name = "Odd", Hero = Cards.Get("HERO_08"),
                Deck = new[] { Cards.Get("GIL_826") }.Concat(Enumerable.Repeat(Filler(1), 20)).ToList() },
            Second = new PlayerSetup { Name = "Even", Hero = Cards.Get("HERO_01"),
                Deck = new[] { Cards.Get("GIL_692") }.Concat(Enumerable.Repeat(Filler(2), 20)).ToList() },
            Cards = Cards, Format = EvenOddTestCards.Format, CoinId = TestCards.CoinId,
        });
        session.Start();
        while (true)
        {
            var update = session.WaitForUpdate(TimeSpan.FromSeconds(10)) ?? throw new TimeoutException();
            Assert.IsNotType<SessionCrashed>(update);
            if (update is not PromptUpdate prompt) continue;
            Assert.Equal("CS2_034", prompt.Views[0].Me.HeroPower.Card.Id);
            Assert.Equal(2, prompt.Views[0].Me.HeroPower.Cost);
            Assert.Equal("CS2_102", prompt.Views[1].Me.HeroPower.Card.Id);
            Assert.Equal(2, prompt.Views[1].Me.HeroPower.Cost);
            session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 0 });
            session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 1 });
            break;
        }
        while (true)
        {
            var update = session.WaitForUpdate(TimeSpan.FromSeconds(10)) ?? throw new TimeoutException();
            Assert.IsNotType<SessionCrashed>(update);
            if (update is not EventsUpdate events || !events.Events.OfType<StartingHeroPowerChanged>().Any()) continue;
            var changes = events.Events.OfType<StartingHeroPowerChanged>().ToList();
            Assert.Equal(2, changes.Count);
            Assert.Equal("GIL_826", changes[0].SourceCardId); Assert.Equal("GIL_692", changes[1].SourceCardId);
            var list = events.Events.ToList();
            Assert.True(list.FindLastIndex(e => e is MulliganDone) < list.FindIndex(e => e is StartingHeroPowerChanged));
            Assert.True(list.FindLastIndex(e => e is StartingHeroPowerChanged) < list.FindIndex(e => e is TurnStarted));
            Assert.Equal("AT_132_MAGE", events.Views[0].Me.HeroPower.Card.Id); Assert.Equal(1, events.Views[1].Me.HeroPower.Cost);
            session.Send(new RefreshCommand { Player = 0 });
            var refresh = session.WaitForUpdate(TimeSpan.FromSeconds(10));
            Assert.IsType<EventsUpdate>(refresh); Assert.Empty(((EventsUpdate)refresh!).Events.OfType<StartingHeroPowerChanged>());
            break;
        }
    }
}
