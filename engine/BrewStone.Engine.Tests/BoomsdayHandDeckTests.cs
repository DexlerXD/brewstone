using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayHandDeckTests
{
    private static readonly string[] Formats = { "standard-boomsday-release", "standard-boomsday-final" };
    private static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, id =>
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(BoomsdayHandDeckTests).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("fixture.json", data.Json)).Database).With(("hand-deck.json", """
        {"set":"CORE","cards":[
          {"id":"H_DRAW","name":"Draw","type":"spell","cost":0,"effects":[{"do":"draw"}]},
          {"id":"H_SUMMON_LUNA","name":"Summon Luna","type":"spell","cost":0,"effects":[{"do":"summon","card":"BOT_103"}]},
          {"id":"H_SUMMON_AFTER","name":"Summon After","type":"spell","cost":0,"effects":[{"do":"summon","card":"H_AFTER"}]},
          {"id":"H_AFTER","name":"After","type":"minion","cost":0,"attack":1,"health":3,"triggers":[{"on":"afterCardPlayed","scope":"friendly","effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"H_AFTER_SPELL","name":"After Spell","type":"minion","cost":0,"attack":1,"health":3,"triggers":[{"on":"afterSpellCast","scope":"friendly","effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"H_SUMMON_DAMAGE","name":"Summon Damage","type":"minion","cost":0,"attack":1,"health":10,"triggers":[{"on":"minionSummoned","scope":"otherFriendlyMinion","effects":[{"do":"damage","amount":4,"to":"otherFriendlyMinions"}]}]},
          {"id":"H_FILL","name":"Fill","type":"minion","cost":0,"attack":1,"health":2,"battlecry":[{"do":"addToHand","card":"T_MOTE","count":10}]},
          {"id":"H_DISCARD","name":"Discard","type":"spell","cost":0,"effects":[{"do":"discard","count":10}]},
          {"id":"H_BATTLECRY","name":"Growth","type":"minion","cost":0,"attack":1,"health":3,"battlecry":[{"do":"buff","attack":2,"health":2,"to":"self"}]},
          {"id":"H_SECRET1","name":"Secret One","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_SECRET2","name":"Secret Two","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_SECRET3","name":"Secret Three","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_SECRET4","name":"Secret Four","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_SECRET5","name":"Secret Five","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_SECRET6","name":"Secret Six","type":"spell","cost":0,"keywords":["secret"]},
          {"id":"H_DRAW_WATCH","name":"Draw Watch","type":"minion","cost":0,"attack":1,"health":3,"triggers":[{"on":"cardDrawn","scope":"friendly","effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"H_POOL_HERO","set":"POOL","name":"Hero","type":"hero","cost":8,"class":"warlock","health":30,"heroPower":"T_HP_PACT"},
          {"id":"H_POOL_ZERO","set":"POOL","name":"Zero","type":"spell","cost":0,"class":"warlock"},
          {"id":"H_POOL_NEUTRAL","set":"POOL","name":"Neutral","type":"minion","cost":9,"attack":1,"health":1,"race":"demon"},
          {"id":"H_POOL_DEMON","set":"POOL","name":"Demon","type":"minion","cost":3,"attack":2,"health":4,"race":"demon","class":"warlock"},
          {"id":"H_POOL_OTHER","set":"POOL","name":"Other Demon","type":"minion","cost":4,"attack":3,"health":4,"race":"demon","class":"hunter"},
          {"id":"H_POOL_BANNED","set":"POOL","name":"Banned","type":"minion","cost":1,"attack":1,"health":1,"race":"demon","class":"warlock"},
          {"id":"H_POOL_FUTURE","set":"FUTURE","name":"Future","type":"minion","cost":1,"attack":1,"health":1,"race":"demon","class":"warlock"}
        ]}
        """));
    });
    private static Game Start(string format, ulong seed = 1, bool poolOnly = false)
    {
        var f = GameFormat.Get(format);
        if (poolOnly) f = f with { Sets = new[] { "POOL" }, Banned = new[] { "H_POOL_BANNED" } };
        return TestGame.Start(cards: Databases[format], format: f, seed: seed);
    }
    public static IEnumerable<object[]> Snapshots => Formats.Select(f => new object[] { f });
    private static CardDefinition Card(Game g, string id) => g.Cards.Get(id);
    private static void Luna(Game g) => g.PutOnBoard(g.P1(), Card(g, "BOT_103"));
    private static void Elekk(Game g, Player? player = null) => g.PutOnBoard(player ?? g.P1(), Card(g, "BOT_559"));
    private static void PlayCard(Game g, Card card) { card.Owner.SetMana(10); g.PlayCard(card.Id).AssertOk(); }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_does_not_draw_for_herself_or_a_non_rightmost_card(string format)
    {
        var g = Start(format); var p = g.P1(); var deck = p.Deck.Count;
        g.Play(Card(g, "BOT_103")).AssertOk(); Assert.Equal(deck, p.Deck.Count);
        p.Hand.Clear(); var left = g.Give(p, TestCards.Mote); g.Give(p, TestCards.Mote);
        PlayCard(g, left); Assert.Equal(deck, p.Deck.Count);
        PlayCard(g, p.Hand.Single()); Assert.Equal(deck - 1, p.Deck.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_summoned_during_a_spell_does_not_answer_that_spell(string format)
    {
        var g = Start(format); var deck = g.P1().Deck.Count;
        g.Play(Card(g, "H_SUMMON_LUNA")).AssertOk(); Assert.Single(g.P1().Board); Assert.Equal(deck, g.P1().Deck.Count);
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(deck - 2, g.P1().Deck.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Post_sequence_triggers_also_keep_the_original_listener_cutoff(string format)
    {
        var g = Start(format); g.Play(Card(g, "H_SUMMON_AFTER")).AssertOk(); Assert.Equal(0, g.P1().Hero.Armor);
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(1, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_draws_before_after_summon_triggers_can_kill_her(string format)
    {
        var g = Start(format); var luna = g.PutOnBoard(g.P1(), Card(g, "BOT_103"));
        g.PutOnBoard(g.P1(), Card(g, "H_SUMMON_DAMAGE")); var from = g.Log.Count;
        g.Play(TestCards.Mote).AssertOk(); var events = g.Log.Skip(from).ToList();
        Assert.DoesNotContain(luna, g.P1().Board);
        Assert.True(events.FindIndex(e => e is CardDrawn) < events.FindIndex(e => e is DamageDealt d && d.TargetId == luna.Id));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_and_after_spell_listeners_share_one_queue_in_play_order(string format)
    {
        foreach (var lunaFirst in new[] { false, true })
        {
            var g = Start(format);
            foreach (var id in lunaFirst ? new[] { "BOT_103", "H_AFTER_SPELL" } : new[] { "H_AFTER_SPELL", "BOT_103" })
                g.PutOnBoard(g.P1(), Card(g, id));
            var from = g.Log.Count; g.Play(Card(g, "H_DRAW")).AssertOk(); var events = g.Log.Skip(from).ToList();
            Assert.Equal(2, events.OfType<CardDrawn>().Count());
            var lastDraw = events.FindLastIndex(e => e is CardDrawn); var armor = events.FindIndex(e => e is ArmorGained);
            Assert.Equal(lunaFirst, lastDraw < armor);
        }
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Imported_cards_use_2018_stats_and_elekk_and_subject_nine_are_only_beasts(string format)
    {
        var g = Start(format);
        Assert.Equal((3, 2, 4), (Card(g, "BOT_103").Cost, Card(g, "BOT_103").Attack, Card(g, "BOT_103").Health));
        Assert.Equal(Race.Beast, Card(g, "BOT_559").Race); Assert.Equal(Race.Beast, Card(g, "BOT_573").Race);
        Assert.True(Card(g, "BOT_555").HasKeyword(Keyword.Stealth));
        Assert.Equal((4, 2, 2), (Card(g, "BOT_087").Cost, Card(g, "BOT_913").Cost, Card(g, "BOT_435").Cost));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_remembers_the_slot_before_a_spell_draws_or_discards_the_hand(string format)
    {
        var g = Start(format); var p = g.P1(); Luna(g); p.Hand.Clear(); var deck = p.Deck.Count;
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(deck - 2, p.Deck.Count);
        g.Play(Card(g, "H_DISCARD")).AssertOk(); Assert.Equal(deck - 3, p.Deck.Count); Assert.Single(p.Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_does_not_treat_the_new_rightmost_card_as_the_played_card(string format)
    {
        var g = Start(format); var p = g.P1(); Luna(g); p.Hand.Clear();
        var spell = g.Give(p, Card(g, "H_DISCARD")); g.Give(p, TestCards.Mote); var deck = p.Deck.Count;
        PlayCard(g, spell); Assert.Empty(p.Hand); Assert.Equal(deck, p.Deck.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_draws_after_a_battlecry_fills_the_hand_and_burns_the_card(string format)
    {
        var g = Start(format); Luna(g); g.P1().Hand.Clear(); var from = g.Log.Count;
        g.Play(Card(g, "H_FILL")).AssertOk(); Assert.Equal(10, g.P1().Hand.Count);
        Assert.Single(g.Log.Skip(from).OfType<CardBurned>());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_reacts_to_countered_spells_and_empty_deck_fatigue(string format)
    {
        var g = Start(format); Luna(g); g.P1().Hand.Clear(); g.P1().Deck.Clear();
        g.EndTurn().AssertOk(); g.Play(Card(g, "EX1_287")).AssertOk(); g.EndTurn().AssertOk();
        var before = g.P1().Hero.Health; var fatigue = g.P1().Fatigue;
        g.Play(Card(g, "H_DRAW")).AssertOk();
        Assert.Equal(fatigue + 1, g.P1().Fatigue); Assert.Equal(before - fatigue - 1, g.P1().Hero.Health);
        Assert.Single(g.Log.OfType<SpellCountered>());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_follows_control_and_silence_and_ignores_autocasts(string format)
    {
        var g = Start(format); var luna = g.PutOnBoard(g.P1(), Card(g, "BOT_103")); var deck = g.P1().Deck.Count;
        g.CastSpell(g.P1(), Card(g, "H_DRAW"), null, null); g.Settle(); Assert.Equal(deck - 1, g.P1().Deck.Count);
        g.ChangeControl(luna, g.P2()); deck = g.P1().Deck.Count;
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(deck - 1, g.P1().Deck.Count);
        g.EndTurn().AssertOk(); deck = g.P2().Deck.Count;
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(deck - 2, g.P2().Deck.Count);
        g.Silence(luna); deck = g.P2().Deck.Count;
        g.Play(Card(g, "H_DRAW")).AssertOk(); Assert.Equal(deck - 1, g.P2().Deck.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Luna_reacts_to_a_rightmost_magnetic_play(string format)
    {
        var g = Start(format); Luna(g); g.PutOnBoard(g.P1(), Card(g, "BOT_309")); var deck = g.P1().Deck.Count;
        var card = g.Give(g.P1(), Card(g, "BOT_020")); g.P1().SetMana(10);
        g.PlayCard(card.Id, position: 1, magnetize: true).AssertOk();
        Assert.Equal(deck - 1, g.P1().Deck.Count); Assert.Equal(2, g.P1().Board.Count);
        Assert.False(g.CopyCardToHand(g.P1(), card)!.WasRightmostWhenPlayed);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Elekk_copies_into_the_destination_deck_only_for_the_shuffling_player(string format)
    {
        var g = Start(format); Elekk(g); Elekk(g, g.P2()); var a = g.P1().Deck.Count; var b = g.P2().Deck.Count;
        g.Play(Card(g, "BOT_511")).AssertOk();
        Assert.Equal(a, g.P1().Deck.Count); Assert.Equal(b + 2, g.P2().Deck.Count);
        Assert.Equal(2, g.P2().Deck.Count(c => c.Definition.Id == "BOT_511t"));
        Assert.Equal(1, g.Log.OfType<EffectTriggered>().Count(e => e.SourceId == g.P1().Board[0].Id));
        Assert.DoesNotContain(g.Log.OfType<EffectTriggered>(), e => e.SourceId == g.P2().Board[0].Id);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Multiple_elekks_add_one_copy_each_without_recursive_shuffling(string format)
    {
        var g = Start(format); Elekk(g); Elekk(g); Elekk(g, g.P2()); var deck = g.P1().Deck.Count;
        g.ShuffleIntoDeck(g.P1(), TestCards.Brute); g.Settle();
        Assert.Equal(deck + 3, g.P1().Deck.Count);
        Assert.Equal(3, g.Log.OfType<CardShuffledIntoDeck>().Count());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Elekk_preserves_deck_enchantments_in_independent_copies(string format)
    {
        var g = Start(format); Elekk(g);
        var original = g.ShuffleCardIntoDeck(g.P1(), TestCards.Brute);
        g.BuffInHand(original, 2, 3); g.ChangeCost(original, -2); original.ExtraKeywords = Keyword.Taunt;
        original.Enchantments.Add(new Enchantment { SourceCardId = "H_BUFF", Attack = 2, Health = 3 });
        g.GiveDeathrattle(original, new[] { new GainArmorEffect { Amount = 2 } }); g.Settle();
        var copy = Assert.Single(g.P1().Deck, c => c.Definition == original.Definition && c != original);
        Assert.Equal(original.BuffAttack, copy.BuffAttack); Assert.Equal(original.BuffHealth, copy.BuffHealth);
        Assert.Equal(original.CostChange, copy.CostChange); Assert.Equal(original.ExtraKeywords, copy.ExtraKeywords);
        Assert.Single(copy.ExtraDeathrattles); Assert.False(copy.StartedInDeck);
        Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]);
        copy.Enchantments[0].Attack = 99; Assert.NotEqual(99, original.Enchantments[0].Attack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_silenced_elekk_and_the_opponents_elekk_do_not_duplicate_a_shuffle(string format)
    {
        var g = Start(format); var elekk = g.PutOnBoard(g.P1(), Card(g, "BOT_559")); Elekk(g, g.P2()); g.Silence(elekk);
        var before = g.P1().Deck.Count; g.Play(Card(g, "BOT_511")).AssertOk();
        Assert.Equal(before, g.P1().Deck.Count); Assert.Single(g.P2().Deck, c => c.Definition.Id == "BOT_511t");
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Academic_espionage_uses_only_legal_opponent_class_cards_including_heroes(string format)
    {
        var g = Start(format, poolOnly: true); g.P1().Deck.Clear();
        g.Play(Card(g, "BOT_087")).AssertOk(); Assert.Equal(10, g.P1().Deck.Count);
        Assert.All(g.P1().Deck, c => { Assert.Equal(CardClass.Warlock, c.Definition.Class); Assert.Equal(1, c.Cost + c.CostChange); });
        Assert.Contains(g.P1().Deck, c => c.Definition.Type == CardType.Hero);
        Assert.Contains(g.P1().Deck, c => c.Definition.Cost == 0);
        Assert.DoesNotContain(g.P1().Deck, c => c.Definition.Id is "H_POOL_BANNED" or "H_POOL_FUTURE");
        Assert.Equal(8, Card(g, "H_POOL_HERO").Cost); Assert.Equal(0, Card(g, "H_POOL_ZERO").Cost);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Academic_espionage_and_two_elekks_make_thirty_cards_all_costing_one(string format)
    {
        var g = Start(format); Elekk(g); Elekk(g); g.P1().Deck.Clear();
        g.Play(Card(g, "BOT_087")).AssertOk(); Assert.Equal(30, g.P1().Deck.Count);
        Assert.All(g.P1().Deck, c => Assert.Equal(1, c.Cost + c.CostChange));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Academic_espionage_checks_the_current_enemy_hero_class_and_handles_an_empty_pool(string format)
    {
        var g = Start(format, poolOnly: true); g.P1().Deck.Clear();
        g.P2().Hero.Definition = TestCards.MageHero;
        g.Play(Card(g, "BOT_087")).AssertOk(); Assert.Empty(g.P1().Deck);
        g.P2().Hero.Definition = TestCards.HunterHero;
        g.Play(Card(g, "BOT_087")).AssertOk();
        Assert.Equal(10, g.P1().Deck.Count); Assert.All(g.P1().Deck, c => Assert.Equal("H_POOL_OTHER", c.Definition.Id));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Demonic_project_transforms_one_minion_per_hand_in_place_and_clears_enchantments(string format)
    {
        var g = Start(format, poolOnly: true);
        foreach (var p in g.Players)
        {
            p.Hand.Clear(); g.Give(p, TestCards.Coin); var minion = g.Give(p, TestCards.Brute);
            g.BuffInHand(minion, 7, 9); g.ChangeCost(minion, -2); minion.ExtraKeywords = Keyword.Taunt;
            g.GiveDeathrattle(minion, new[] { new GainArmorEffect { Amount = 1 } }); g.Give(p, TestCards.Coin);
        }
        var from = g.Log.Count; g.Play(Card(g, "BOT_913")).AssertOk();
        foreach (var p in g.Players)
        {
            Assert.Equal(3, p.Hand.Count); var demon = p.Hand[1]; Assert.Equal(Race.Demon, demon.Definition.Race);
            Assert.Equal(0, demon.BuffAttack); Assert.Equal(0, demon.BuffHealth); Assert.Equal(0, demon.CostChange);
            Assert.Equal(Keyword.None, demon.ExtraKeywords); Assert.Empty(demon.Enchantments); Assert.Empty(demon.ExtraDeathrattles);
            Assert.Equal(TestCards.Coin.Id, p.Hand[0].Definition.Id); Assert.Equal(TestCards.Coin.Id, p.Hand[2].Definition.Id);
        }
        Assert.Equal(4, g.Log.Skip(from).OfType<CardRevealed>().Count());
        Assert.Empty(g.Log.Skip(from).OfType<CardDiscarded>()); Assert.Empty(g.Log.Skip(from).OfType<CardDrawn>());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Demonic_project_uses_all_classes_but_obeys_format_bans(string format)
    {
        var generated = new HashSet<string>();
        for (ulong seed = 0; seed < 12; seed++)
        {
            var g = Start(format, seed, poolOnly: true); g.P1().Hand.Clear(); g.P2().Hand.Clear(); g.Give(g.P2(), TestCards.Mote);
            g.Play(Card(g, "BOT_913")).AssertOk(); Assert.Empty(g.P1().Hand); generated.Add(g.P2().Hand.Single().Definition.Id);
        }
        Assert.Equal(new[] { "H_POOL_DEMON", "H_POOL_NEUTRAL", "H_POOL_OTHER" }, generated.OrderBy(id => id));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Subject_nine_draws_at_most_five_different_secrets_without_removing_duplicates(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear();
        for (var i = 1; i <= 6; i++) for (var j = 0; j < 2; j++) g.ShuffleIntoDeck(p, Card(g, $"H_SECRET{i}"));
        g.ShuffleIntoDeck(p, TestCards.Brute); g.Settle();
        g.Play(Card(g, "BOT_573")).AssertOk(); Assert.Equal(5, p.Hand.Count); Assert.Equal(8, p.Deck.Count);
        Assert.Equal(5, p.Hand.Select(c => c.Definition.Id).Distinct().Count());
        Assert.All(p.Hand, c => Assert.Contains(p.Deck, d => d.Definition == c.Definition));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Subject_nine_burns_each_different_secret_once_at_full_hand_and_never_fatigues(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear();
        for (var i = 1; i <= 3; i++) for (var j = 0; j < 2; j++) g.ShuffleIntoDeck(p, Card(g, $"H_SECRET{i}"));
        g.Settle(); for (var i = 0; i < 9; i++) g.Give(p, TestCards.Mote);
        var subject = g.Give(p, Card(g, "BOT_573")); var from = g.Log.Count; PlayCard(g, subject);
        Assert.Equal(10, p.Hand.Count); Assert.Equal(3, p.Deck.Count); Assert.Equal(2, g.Log.Skip(from).OfType<CardBurned>().Count());
        Assert.Equal(0, p.Fatigue); p.Deck.Clear(); g.Destroy(p.Board.Single()); g.Settle(); p.Hand.Clear();
        g.Play(Card(g, "BOT_573")).AssertOk(); Assert.Empty(p.Hand); Assert.Equal(0, p.Fatigue);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Subject_nine_uses_the_draw_pipeline_and_retains_individual_card_properties(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear(); g.PutOnBoard(p, Card(g, "H_DRAW_WATCH"));
        var secret = g.ShuffleCardIntoDeck(p, Card(g, "H_SECRET1")); g.ChangeCost(secret, 3); g.Settle();
        g.Play(Card(g, "BOT_573")).AssertOk(); Assert.Same(secret, p.Hand.Single());
        Assert.Equal(3, secret.CostChange); Assert.Equal(1, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Cloning_device_discovers_distinct_minions_and_preserves_deck_enchantments(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.P2().Deck.Clear();
        var original = g.ShuffleCardIntoDeck(g.P2(), TestCards.Brute); g.BuffInHand(original, 2, 3); g.ChangeCost(original, -2);
        original.ExtraKeywords = Keyword.Taunt; original.Enchantments.Add(new Enchantment { SourceCardId = "H_BUFF", Attack = 2 });
        g.ShuffleIntoDeck(g.P2(), TestCards.Coin); g.Settle(); var from = g.Log.Count;
        g.Play(Card(g, "BOT_435")).AssertOk(); var copy = Assert.Single(p.Hand);
        Assert.Equal(original.Definition, copy.Definition); Assert.Equal(2, copy.BuffAttack); Assert.Equal(3, copy.BuffHealth);
        Assert.Equal(-2, copy.CostChange); Assert.Equal(Keyword.Taunt, copy.ExtraKeywords);
        Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]); Assert.Contains(original, g.P2().Deck);
        Assert.Equal("BOT_435", copy.CreatedBy); Assert.False(copy.StartedInDeck);
        Assert.Empty(g.Log.Skip(from).OfType<ChoiceMade>()); // One candidate needs no prompt.
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Cloning_device_offers_three_different_names_and_only_copies_the_chosen_one(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); g.P2().Deck.Clear();
        foreach (var id in new[] { "T_MOTE", "T_BRUTE", "H_BATTLECRY", "BOT_103" })
            for (var i = 0; i < 2; i++) g.ShuffleIntoDeck(g.P2(), Card(g, id));
        g.Settle(); var from = g.Log.Count; g.Play(Card(g, "BOT_435")).AssertOk();
        var choice = Assert.Single(g.Log.Skip(from).OfType<ChoiceMade>());
        Assert.Equal(3, choice.Options.Count); Assert.Equal(3, choice.Options.Distinct().Count());
        Assert.Equal(choice.Options[choice.Chosen], g.P1().Hand.Single().Definition.Id); Assert.Equal(8, g.P2().Deck.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Cloning_device_handles_no_minions_and_a_full_hand_after_the_spell_is_removed(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); g.P2().Deck.Clear(); var from = g.Log.Count;
        g.Play(Card(g, "BOT_435")).AssertOk(); Assert.Empty(g.P1().Hand); Assert.Empty(g.Log.Skip(from).OfType<ChoiceMade>());
        g.ShuffleIntoDeck(g.P2(), TestCards.Brute); g.Settle(); for (var i = 0; i < 9; i++) g.Give(g.P1(), TestCards.Mote);
        var spell = g.Give(g.P1(), Card(g, "BOT_435")); PlayCard(g, spell);
        Assert.Equal(10, g.P1().Hand.Count); Assert.Equal(TestCards.Brute.Id, g.P1().Hand.Last().Definition.Id);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Celestia_copies_the_enemy_after_its_battlecry_and_loses_her_own_stealth_and_trigger(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), Card(g, "BOT_555"));
        g.Play(Card(g, "H_BATTLECRY")).AssertOk(); Assert.Equal("BOT_555", g.P1().Board[0].Definition.Id);
        g.EndTurn().AssertOk(); g.Play(Card(g, "H_BATTLECRY")).AssertOk(); var copy = g.P1().Board[0];
        Assert.Equal("H_BATTLECRY", copy.Definition.Id); Assert.Equal(3, copy.Attack); Assert.Equal(5, copy.Health);
        Assert.False(copy.HasStealth); Assert.Empty(copy.Triggers);
        g.Play(TestCards.Brute).AssertOk(); Assert.Same(copy, g.P1().Board[0]);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Celestia_ignores_summons_and_magnetic_attachments_and_respects_silence(string format)
    {
        var g = Start(format); var celestia = g.PutOnBoard(g.P1(), Card(g, "BOT_555"));
        g.PutOnBoard(g.P2(), Card(g, "BOT_309")); Assert.Same(celestia, g.P1().Board.Single());
        g.EndTurn().AssertOk(); var magnetic = g.Give(g.P2(), Card(g, "BOT_020")); g.P2().SetMana(10);
        g.PlayCard(magnetic.Id, position: 0, magnetize: true).AssertOk(); Assert.Same(celestia, g.P1().Board.Single());
        g.Silence(celestia); g.Play(TestCards.Brute).AssertOk(); Assert.Same(celestia, g.P1().Board.Single());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void New_hand_and_deck_effects_are_deterministic_for_the_same_seed(string format)
    {
        Game Run()
        {
            var g = Start(format, seed: 48); Elekk(g); g.Play(Card(g, "BOT_087")).AssertOk();
            g.Play(Card(g, "BOT_913")).AssertOk(); g.Play(Card(g, "BOT_435")).AssertOk(); return g;
        }
        var a = Run(); var b = Run(); Assert.Equal(a.Log, b.Log);
        Assert.Equal(a.P1().Deck.Select(c => (c.Definition.Id, c.CostChange)), b.P1().Deck.Select(c => (c.Definition.Id, c.CostChange)));
    }
}
