using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public class WitchwoodCopyTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(WitchwoodCopyTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.WitchwoodCopyData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("fixture.json", data.Json)).Database).With(("extra.json", """
        { "set": "CORE", "cards": [
          { "id": "COPY_DISCARD", "name": "Discard", "type": "spell", "cost": 1, "onDiscard": [{"do":"gainArmor","amount":1}] },
          { "id": "COPY_DRAW", "name": "Draw", "type": "spell", "cost": 0, "effects": [{"do":"draw"}] },
          { "id": "COPY_CRY", "name": "Cry", "type": "minion", "cost": 1, "attack": 1, "health": 2, "target": "anyCharacter", "battlecry": [{"do":"damage", "amount":1,"to":"target"}] },
          { "id": "COPY_WATCH", "name": "Watch", "type": "minion", "cost": 1, "attack": 1, "health": 2,
            "triggers": [{"on":"minionSummoned","scope":"otherFriendlyMinion","where":{"attack":1},"effects":[{"do":"buff","attack":1,"to":"self"}]}] }
        ] }
        """));
    }
    private static CardDefinition C(string id) => Cards.Get(id);
    private static Game Start() => TestGame.Start(cards: Cards, format: Format);
    private static void Deck(Game game, params CardDefinition[] cards)
    {
        game.P1().Deck.Clear(); foreach (var card in cards.Reverse()) game.ShuffleIntoDeck(game.P1(), card);
        // ShuffleIntoDeck chooses positions; force the requested order for draw tests.
        game.P1().Deck.Sort((a, b) => Array.IndexOf(cards, a.Definition).CompareTo(Array.IndexOf(cards, b.Definition)));
    }

    [Fact]
    public void Emeriss_doubles_current_minion_stats_in_hand_and_can_double_again()
    {
        var game = Start(); var card = game.Give(game.P1(), TestCards.Brute); game.BuffInHand(card, 2, 3);
        var spell = game.Give(game.P1(), TestCards.Coin); var board = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(C("GIL_128")).AssertOk();
        Assert.Equal(12, card.Definition.Attack + card.BuffAttack); Assert.Equal(16, card.Definition.Health + card.BuffHealth);
        game.Play(C("GIL_128")).AssertOk(); Assert.Equal(24, card.Definition.Attack + card.BuffAttack);
        Assert.Equal(0, spell.BuffAttack); Assert.Equal(4, board.Attack);
    }
    [Fact]
    public void Azalina_replaces_without_discard_and_copies_enchantments_with_new_identity()
    {
        var game = Start(); var original = game.Give(game.P2(), TestCards.Brute);
        game.BuffInHand(original, 2, 3); game.ChangeCost(original, -2);
        original.Enchantments.Add(new Enchantment { SourceCardId = "GIL_128", Attack = 2, Health = 3 });
        original.ExtraKeywords = Keyword.Taunt; original.Progress = 2; original.StartedInDeck = true;
        var discarded = game.P1().Discarded.Count; var count = game.P2().Hand.Count;
        game.Play(C("GIL_198")).AssertOk();
        Assert.Equal(count, game.P1().Hand.Count); Assert.Equal(count, game.P2().Hand.Count); Assert.Equal(discarded, game.P1().Discarded.Count);
        var copy = game.P1().Hand.Single(c => c.Definition == TestCards.Brute);
        Assert.NotEqual(original.Id, copy.Id); Assert.Same(game.P1(), copy.Owner); Assert.False(copy.StartedInDeck);
        Assert.Equal(original.BuffAttack, copy.BuffAttack); Assert.Equal(original.BuffHealth, copy.BuffHealth);
        Assert.Equal(original.CostChange, copy.CostChange); Assert.Equal(Keyword.Taunt, copy.ExtraKeywords); Assert.Equal(2, copy.Progress);
        Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]);
        game.BuffInHand(copy, 1, 0); Assert.Equal(2, original.BuffAttack);
    }
    [Fact]
    public void Azalina_with_empty_enemy_hand_leaves_own_hand_empty()
    {
        var game = Start(); game.P2().Hand.Clear(); game.Play(C("GIL_198")).AssertOk(); Assert.Empty(game.P1().Hand);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Arugal_copies_a_drawn_minion_with_buffs_but_does_not_draw_the_copy(bool filtered)
    {
        var game = Start(); game.PutOnBoard(game.P1(), C("GIL_691")); Deck(game, TestCards.Brute);
        var original = game.P1().Deck.Single(); game.BuffInHand(original, 2, 1); game.ChangeCost(original, -1);
        var from = game.Log.Count; var before = game.P1().Hand.Count;
        if (filtered) game.DrawMatching(game.P1(), new Filter { Type = CardType.Minion }); else game.DrawCard(game.P1());
        game.Settle(); Assert.Equal(before + 2, game.P1().Hand.Count);
        var copy = game.P1().Hand.Last(); Assert.NotSame(original, copy); Assert.Equal(2, copy.BuffAttack); Assert.Equal(-1, copy.CostChange);
        Assert.Single(game.Log.Skip(from).OfType<CardDrawn>()); Assert.Empty(game.P1().Deck);
    }
    [Fact]
    public void Arugal_does_not_copy_created_cards_or_enemy_draws_and_silence_disables_it()
    {
        var game = Start(); var arugal = game.PutOnBoard(game.P1(), C("GIL_691")); var before = game.P1().Hand.Count;
        game.Give(game.P1(), TestCards.Brute); game.DrawCard(game.P2()); game.Settle(); Assert.Equal(before + 1, game.P1().Hand.Count);
        game.Silence(arugal); game.DrawCard(game.P1()); game.Settle(); Assert.Equal(before + 2, game.P1().Hand.Count);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dorian_summons_one_one_before_summon_triggers_without_battlecry(bool fullBoard)
    {
        var game = Start(); game.PutOnBoard(game.P1(), C("GIL_620")); var watch = game.PutOnBoard(game.P1(), C("COPY_WATCH"));
        if (fullBoard) while (!game.P1().IsBoardFull) game.PutOnBoard(game.P1(), TestCards.Mote);
        var attack = watch.Attack; Deck(game, C("COPY_CRY"));
        var drawn = game.P1().Deck.Single(); game.BuffInHand(drawn, 5, 6); drawn.ExtraKeywords = Keyword.Taunt;
        game.DrawCard(game.P1()); game.Settle();
        Assert.Contains(drawn, game.P1().Hand); Assert.Equal(30, game.P2().Hero.Health);
        if (fullBoard) { Assert.Equal(7, game.P1().Board.Count); Assert.Equal(attack, watch.Attack); }
        else
        {
            var copy = game.P1().Board.Last(); Assert.Equal(1, copy.Attack); Assert.Equal(1, copy.Health); Assert.True(copy.HasTaunt);
            Assert.Equal(attack + 1, watch.Attack); game.Silence(copy); Assert.Equal(C("COPY_CRY").Health, copy.Health);
        }
    }
    [Fact]
    public void Dorian_and_arugal_do_not_trigger_for_burned_cards()
    {
        var game = Start(); game.PutOnBoard(game.P1(), C("GIL_620")); game.PutOnBoard(game.P1(), C("GIL_691"));
        while (!game.P1().IsHandFull) game.Give(game.P1(), TestCards.Mote);
        Deck(game, TestCards.Brute); game.DrawCard(game.P1()); game.Settle();
        Assert.Equal(2, game.P1().Board.Count); Assert.Equal(10, game.P1().Hand.Count);
    }
    [Fact]
    public void Book_draws_three_discards_only_drawn_spells_and_keeps_prior_spells()
    {
        var game = Start(); Deck(game, TestCards.Coin, TestCards.Brute, C("COPY_DRAW")); var held = game.Give(game.P1(), TestCards.Coin);
        var before = game.P1().Hand.Count; var from = game.Log.Count;
        game.Play(C("GIL_548")).AssertOk();
        Assert.Equal(before + 1, game.P1().Hand.Count); Assert.Contains(held, game.P1().Hand);
        Assert.Equal(2, game.P1().Discarded.Count); Assert.Equal(3, game.Log.Skip(from).OfType<CardDrawn>().Count());
    }
    [Fact]
    public void Book_discards_between_draws_and_does_not_discard_burned_spells()
    {
        var game = Start(); while (game.P1().Hand.Count < 9) game.Give(game.P1(), TestCards.Mote);
        Deck(game, TestCards.Coin, TestCards.Brute, C("COPY_DRAW")); game.Play(C("GIL_548")).AssertOk();
        Assert.Equal(10, game.P1().Hand.Count); Assert.Single(game.P1().Discarded);
        Assert.Contains(game.Log, e => e is CardBurned { CardDefinitionId: "COPY_DRAW" });
    }
    [Fact]
    public void Book_on_empty_deck_takes_three_fatigue_hits()
    {
        var game = Start(); game.P1().Deck.Clear(); game.Play(C("GIL_548")).AssertOk(); Assert.Equal(24, game.P1().Hero.Health);
    }
    [Fact]
    public void Piper_uses_modified_deck_cost_and_ignores_spells()
    {
        var game = Start(); Deck(game, TestCards.Coin, TestCards.Mote, TestCards.Brute);
        var brute = game.P1().Deck.Single(c => c.Definition == TestCards.Brute); game.ChangeCost(brute, -TestCards.Brute.Cost);
        game.Play(C("GIL_584")).AssertOk(); Assert.Same(brute, game.P1().Hand.Last()); Assert.Equal(2, game.P1().Deck.Count);
    }
    [Fact]
    public void Piper_with_no_minions_does_not_draw_or_fatigue()
    {
        var game = Start(); Deck(game, TestCards.Coin); var before = game.P1().Hand.Count;
        game.Play(C("GIL_584")).AssertOk(); Assert.Equal(before, game.P1().Hand.Count); Assert.Equal(30, game.P1().Hero.Health);
    }
    [Fact]
    public void Lady_in_white_sets_attack_to_buffed_health_only_in_deck()
    {
        var game = Start(); Deck(game, TestCards.Brute, TestCards.Coin); var card = game.P1().Deck.Single(c => c.Definition == TestCards.Brute);
        game.BuffInHand(card, 7, 2); var held = game.Give(game.P1(), TestCards.Brute);
        game.Play(C("GIL_840")).AssertOk(); Assert.Equal(7, card.Definition.Attack + card.BuffAttack); Assert.Equal(2, card.BuffHealth);
        Assert.Equal(0, held.BuffAttack); game.DrawMatching(game.P1(), new Filter { Type = CardType.Minion });
        game.P1().SetMana(10); game.PlayCard(card.Id).AssertOk(); Assert.Equal(7, game.P1().Board.Last().Attack);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hatter_can_put_all_three_hats_on_the_same_other_minion(bool enemy)
    {
        var game = Start(); var target = game.PutOnBoard(enemy ? game.P2() : game.P1(), TestCards.Brute);
        game.Play(C("GIL_125")).AssertOk(); Assert.Equal(7, target.Attack); Assert.Equal(8, target.Health);
        Assert.Equal(C("GIL_125").Attack, game.P1().Board.Last().Attack);
    }
    [Fact]
    public void Ratcatcher_gains_current_attack_and_remaining_health_then_deathrattles_resolve()
    {
        var game = Start(); var victim = game.PutOnBoard(game.P1(), TestCards.Brute); game.Buff(victim, 2, 3); game.DealDamage(game.P2().Hero, victim, 2);
        game.Play(C("GIL_515"), victim).AssertOk(); var rat = game.P1().Board.Single();
        Assert.Equal(C("GIL_515").Attack + 6, rat.Attack); Assert.Equal(C("GIL_515").Health + 6, rat.Health);
        Assert.DoesNotContain(victim, game.P1().Board);
    }
    [Fact]
    public void Cruncher_eats_only_friendly_totems_including_all_races()
    {
        var game = Start(); game.PutOnBoard(game.P1(), TestCards.Mote with { Race = Race.Totem }); game.PutOnBoard(game.P1(), TestCards.Mote with { Race = Race.All });
        var other = game.PutOnBoard(game.P1(), TestCards.Brute); var enemy = game.PutOnBoard(game.P2(), TestCards.Mote with { Race = Race.Totem });
        game.Play(C("GIL_583")).AssertOk(); var cruncher = game.P1().Board.Last();
        Assert.Equal(C("GIL_583").Attack + 4, cruncher.Attack); Assert.Contains(other, game.P1().Board); Assert.Contains(enemy, game.P2().Board);
    }
    [Fact]
    public void Arsenal_reveals_without_drawing_and_hits_all_minions_with_spell_damage()
    {
        var game = Start(); Deck(game, TestCards.Database.Get("T_GREATAXE")); var weapon = game.P1().Deck.Single();
        var own = game.PutOnBoard(game.P1(), TestCards.Brute with { Health = 10, SpellDamage = 1 }); var enemy = game.PutOnBoard(game.P2(), TestCards.Brute with { Health = 10 });
        game.Play(C("GIL_537")).AssertOk(); Assert.Equal(4, own.Health); Assert.Equal(4, enemy.Health);
        Assert.Contains(weapon, game.P1().Deck); Assert.Contains(game.Log, e => e is CardRevealed r && r.CardId == weapon.Id); Assert.Equal(30, game.P2().Hero.Health);
    }
    [Fact]
    public void Arsenal_without_weapon_does_nothing()
    {
        var game = Start(); var minion = game.PutOnBoard(game.P2(), TestCards.Brute); game.Play(C("GIL_537")).AssertOk(); Assert.Equal(5, minion.Health);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Glass_knight_requires_actual_healing_by_its_owner_not_a_friendly_target(bool friendlyHealer)
    {
        var game = Start(); var knight = game.PutOnBoard(game.P1(), C("GIL_817")); game.DealDamage(game.P2().Hero, knight, 1); game.Settle(); Assert.False(knight.HasKeyword(Keyword.DivineShield));
        game.DealDamage(game.P1().Hero, game.P2().Hero, 3);
        game.Heal(friendlyHealer ? game.P1().Hero : game.P2().Hero, game.P2().Hero, 1); game.Settle();
        Assert.Equal(friendlyHealer, knight.HasKeyword(Keyword.DivineShield));
    }
    [Fact]
    public void Toxmonger_grants_poisonous_before_a_one_cost_minions_battlecry()
    {
        var game = Start(); game.PutOnBoard(game.P1(), C("GIL_607")); var enemy = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Play(C("COPY_CRY"), enemy).AssertOk(); Assert.Empty(game.P2().Board); Assert.True(game.P1().Board.Last().HasKeyword(Keyword.Poisonous));
        var summoned = game.PutOnBoard(game.P1(), TestCards.Mote); Assert.False(summoned.HasKeyword(Keyword.Poisonous));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Concealed_hand_replacement_hides_removed_card_names_and_events_only_from_opponent(bool reveal)
    {
        var game = Start(); var removed = game.P1().Hand[0];
        var update = new EventsUpdate(new GameEvent[] { new CardDestroyed(0, removed.Id, removed.Definition.Id, true) { Reveal = reveal } },
            new Dictionary<int, string> { [removed.Id] = removed.Definition.Name })
        { Views = new[] { GameView.Build(game, 0), GameView.Build(game, 1) } };
        var owner = (EventsUpdate)Visibility.ForPlayer(update, 0)!;
        var opponent = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.Equal(removed.Definition.Id, Assert.IsType<CardDestroyed>(owner.Events.Single()).CardDefinitionId);
        Assert.Equal(reveal ? removed.Definition.Id : "", Assert.IsType<CardDestroyed>(opponent.Events.Single()).CardDefinitionId);
        Assert.Equal(reveal, opponent.Names.ContainsKey(removed.Id));
    }

    [Fact]
    public void Copy_added_event_already_observes_copied_stats_and_cost()
    {
        var game = Start(); var original = game.Give(game.P2(), TestCards.Brute);
        game.BuffInHand(original, 3, 4); game.ChangeCost(original, -2);
        Card? observed = null;
        game.EventRaised += e =>
        {
            if (e is CardAddedToHand added && added.PlayerIndex == 0)
            {
                observed = game.GetEntity<Card>(added.CardId);
                Assert.Equal(3, observed!.BuffAttack); Assert.Equal(4, observed.BuffHealth); Assert.Equal(-2, observed.CostChange);
            }
        };
        Assert.Same(game.CopyCardToHand(game.P1(), original), observed);
    }

    [Fact]
    public void Hatter_ignores_dormant_minions_and_never_buffs_itself()
    {
        var game = Start(); var dormant = game.PutOnBoard(game.P2(), TestCards.Mote); dormant.IsDormant = true;
        game.Play(C("GIL_125")).AssertOk(); Assert.Equal(1, dormant.Attack); Assert.Equal(1, dormant.Health);
        Assert.Equal(C("GIL_125").Attack, game.P1().Board.Single().Attack);
    }
    [Fact]
    public void Summoned_card_copy_keeps_granted_keywords_and_deathrattles_without_removing_original()
    {
        var game = Start(); var original = game.Give(game.P1(), TestCards.Brute);
        original.ExtraKeywords = Keyword.Taunt;
        original.ExtraDeathrattles.Add(new EffectSpec[] { new HealEffect { Amount = 2, To = Selector.FriendlyHero } });
        var copy = game.SummonCardCopy(game.P1(), original, 1, 1)!;
        Assert.True(copy.HasTaunt); Assert.Contains(original, game.P1().Hand);
        game.DealDamage(game.P2().Hero, game.P1().Hero, 3); game.DealDamage(game.P2().Hero, copy, 1); game.Settle();
        Assert.Equal(29, game.P1().Hero.Health); Assert.Single(original.ExtraDeathrattles);
    }

    [Fact]
    public void Book_resolves_discard_triggers_before_the_next_draw()
    {
        var game = Start(); Deck(game, C("COPY_DISCARD"), TestCards.Brute, TestCards.Coin);
        var from = game.Log.Count; game.Play(C("GIL_548")).AssertOk(); var events = game.Log.Skip(from).ToList();
        var armor = events.FindIndex(e => e is ArmorGained);
        var minionDraw = events.FindIndex(e => e is CardDrawn d && d.CardDefinitionId == TestCards.Brute.Id);
        Assert.True(armor >= 0 && minionDraw > armor); Assert.Equal(1, game.P1().Hero.Armor);
    }
}
