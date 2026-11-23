using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayMagneticTests
{
    private static readonly string[] Formats = { "standard-boomsday-release", "standard-boomsday-final" };
    private static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, id =>
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(BoomsdayMagneticTests).Assembly.GetManifestResourceStream($"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("fixture.json", data.Json)).Database).With(("listeners.json", """
        {"set":"CORE","cards":[
          {"id":"M_WATCH","name":"Watch","type":"minion","cost":0,"attack":2,"health":3,
           "triggers":[
             {"on":"minionPlayed","scope":"friendlyMinion","where":{"attack":1},"effects":[{"do":"gainArmor","amount":1}]},
             {"on":"minionSummoned","scope":"otherFriendlyMinion","effects":[{"do":"gainArmor","amount":10}]}]},
          {"id":"M_STATS","name":"Stats","type":"minion","cost":0,"attack":1,"health":2,
           "triggers":[{"on":"minionSummoned","scope":"otherFriendlyMinion","where":{"attack":6},"effects":[{"do":"gainArmor","amount":1}]}]},
          {"id":"M_SECRET","name":"Mirror","type":"spell","cost":0,"keywords":["secret"],
           "triggers":[{"on":"minionPlayed","scope":"enemyMinion","effects":[{"do":"summonCopy","to":"eventSubject"}]}]},
          {"id":"M_DRED","name":"Dred","type":"minion","cost":0,"attack":4,"health":7,
           "triggers":[{"on":"minionPlayed","scope":"enemyMinion","effects":[{"do":"attack","to":"eventSubject"}]}]}
        ]}
        """));
    });
    private static Game Start(string format) => TestGame.Start(cards: Databases[format], format: GameFormat.Get(format));
    private static IEnumerable<object[]> Both(params object[][] rows) => from f in Formats from row in rows select new object[] { f }.Concat(row).ToArray();
    public static IEnumerable<object[]> Snapshots => Both(Array.Empty<object>());
    private static void Attach(Game g, string id, int position = 0)
    {
        var card = g.Give(g.P1(), g.Cards.Get(id)); g.P1().SetMana(10);
        g.PlayCard(card.Id, position: position, magnetize: true).AssertOk();
    }
    private static void Kill(Game g, Minion m) { g.Destroy(m); g.Settle(); }

    [Theory, MemberData(nameof(Snapshots))]
    public void Magnetic_counts_as_playing_a_minion_with_its_hand_stats_but_never_as_summoning(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), g.Cards.Get("M_WATCH"));
        var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309")); g.Buff(host, 10, 0);
        var armor = g.P1().Hero.Armor; var last = g.LastSummoned; var before = g.Log.Count;
        Attach(g, "BOT_020", 1);
        Assert.Equal(armor + 1, g.P1().Hero.Armor); Assert.Equal(2, g.P1().Board.Count);
        Assert.Same(last, g.LastSummoned); Assert.DoesNotContain(g.Log.Skip(before), e => e is MinionSummoned);
        Assert.Single(g.Log.Skip(before).OfType<CardPlayed>());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_play_secret_cannot_copy_an_attachment_that_is_not_in_play(string format)
    {
        var g = Start(format); g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309"));
        g.EndTurn().AssertOk(); g.Play(g.Cards.Get("M_SECRET")).AssertOk(); g.EndTurn().AssertOk();
        Attach(g, "BOT_020"); Assert.Single(g.P2().Secrets); Assert.Empty(g.P2().Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_minion_cannot_attack_the_magnetic_attachment_after_it_merged(string format)
    {
        var g = Start(format); var dred = g.PutOnBoard(g.P2(), g.Cards.Get("M_DRED"));
        var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309")); var before = g.Log.Count;
        Attach(g, "BOT_020"); Assert.Equal(0, dred.Damage); Assert.Equal(0, host.Damage);
        Assert.DoesNotContain(g.Log.Skip(before), e => e is AttackDeclared or DamageDealt);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Missile_launcher_uses_the_host_as_its_damage_source_including_poisonous(string format)
    {
        var g = Start(format); var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309"));
        var ally = g.PutOnBoard(g.P1(), TestCards.Brute); g.PutOnBoard(g.P2(), TestCards.Brute);
        var shield = g.PutOnBoard(g.P2(), TestCards.Brute with { Keywords = Keyword.DivineShield });
        Attach(g, "BOT_107"); Attach(g, "BOT_035"); var before = g.Log.Count;
        Assert.True(GameView.Build(g, 0).Me.Board.Single(m => m.Id == host.Id).HasTrigger);
        g.EndTurn().AssertOk();
        Assert.Same(host, Assert.Single(g.P1().Board)); Assert.DoesNotContain(ally, g.P1().Board);
        Assert.Same(shield, Assert.Single(g.P2().Board)); Assert.False(shield.HasKeyword(Keyword.DivineShield));
        Assert.All(g.Log.Skip(before).OfType<DamageDealt>(), e => Assert.Equal(host.Id, e.SourceId));
        Assert.Equal(29, g.P1().Hero.Health); Assert.Equal(29, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Magnetic_triggers_stack_and_follow_the_current_controller(string format)
    {
        var g = Start(format); var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309"));
        Attach(g, "BOT_107"); Attach(g, "BOT_107"); g.ChangeControl(host, g.P2());
        var from = g.Log.Count; g.EndTurn().AssertOk(); Assert.Empty(g.Log.Skip(from).OfType<DamageDealt>());
        g.EndTurn().AssertOk(); Assert.Equal(28, g.P1().Hero.Health); Assert.Equal(28, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Silence_removes_magnetic_triggers_and_new_attachments_can_grant_them_again(string format)
    {
        var g = Start(format); var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309")); Attach(g, "BOT_107");
        g.Silence(host); g.EndTurn().AssertOk(); Assert.Equal(30, g.P2().Hero.Health);
        g.EndTurn().AssertOk(); Attach(g, "BOT_107"); g.EndTurn().AssertOk(); Assert.Equal(29, g.P2().Hero.Health);
    }

    public static IEnumerable<object[]> CopyKinds => Both(new object[] { false }, new object[] { true });
    [Theory, MemberData(nameof(CopyKinds))]
    public void Exact_copies_retain_magnetic_history_but_kangor_discards_other_buffs(string format, bool become)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309"));
        var card = g.Give(p, g.Cards.Get("BOT_563")); g.BuffInHand(card, 2, 3);
        card.Enchantments.Add(new Enchantment { SourceCardId = "M_HAND_BUFF", Attack = 2, Health = 3 });
        card.ExtraKeywords = Keyword.Taunt; g.GiveDeathrattle(card, new[] { new GainArmorEffect { Amount = 2 } });
        p.SetMana(10); g.PlayCard(card.Id, position: 0, magnetize: true).AssertOk(); g.Buff(host, 9, 9);
        var copy = become ? g.BecomeCopy(g.PutOnBoard(p, TestCards.Mote), host) : g.SummonCopy(host)!;
        Assert.NotSame(host.MagneticUpgrades[0].Enchantments[0], copy.MagneticUpgrades[0].Enchantments[0]);
        g.Silence(host); Kill(g, copy); Kill(g, host);
        Assert.Equal(2, p.MechDeaths.Count); Assert.Single(p.MechDeaths[0].Upgrades); Assert.Empty(p.MechDeaths[1].Upgrades);
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(2, p.Board.Count);
        var restored = p.Board.Single(m => m.HasTaunt);
        Assert.Equal(8, restored.Attack); Assert.Equal(13, restored.Health); Assert.Equal(0, restored.Damage);
        Assert.Single(restored.ExtraDeathrattles); Assert.Equal(1, p.Board.Single(m => !m.HasTaunt).Attack);
        Kill(g, restored); Assert.Equal(4, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Kangor_restores_keywords_triggers_and_deathrattles_before_summon_listeners(string format)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309"));
        Attach(g, "BOT_563"); Attach(g, "BOT_312"); Attach(g, "BOT_107"); Kill(g, host);
        // The Microbots from the original death are also legitimate Mech death candidates if killed.
        foreach (var bot in p.Board.ToList()) g.RemoveFromBoard(bot);
        g.PutOnBoard(p, g.Cards.Get("M_STATS"));
        g.Play(g.Cards.Get("BOT_912")).AssertOk();
        var restored = p.Board.Single(m => m.Definition.Id == "BOT_309");
        Assert.Equal(13, restored.Attack); Assert.Equal(15, restored.Health);
        Assert.Single(restored.ExtraDeathrattles); Assert.Single(restored.Triggers);
        g.EndTurn().AssertOk(); Assert.Equal(29, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Magnetic_stats_are_visible_before_resurrection_summon_triggers(string format)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309")); Attach(g, "BOT_563"); Kill(g, host);
        g.PutOnBoard(p, g.Cards.Get("M_STATS")); var armor = p.Hero.Armor;
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(armor + 1, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Repeated_resurrection_does_not_duplicate_upgrades_or_mutate_death_records(string format)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309")); Attach(g, "BOT_563"); Kill(g, host);
        host.MagneticUpgrades.Clear(); // The death has its own immutable snapshot.
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); var first = Assert.Single(p.Board); Assert.Equal(6, first.Attack); Kill(g, first);
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(2, p.Board.Count);
        Assert.All(p.Board, m => { Assert.Equal(6, m.Attack); Assert.Equal(10, m.Health); Assert.Single(m.MagneticUpgrades); });
        Assert.Equal(2, p.MechDeaths.Count);
    }

    public static IEnumerable<object[]> ResetKinds => Both(new object[] { "silence" }, new object[] { "transform" }, new object[] { "bounce" });
    [Theory, MemberData(nameof(ResetKinds))]
    public void Resetting_a_mech_does_not_leave_stale_magnetic_history(string format, string reset)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309")); Attach(g, "BOT_563");
        if (reset == "silence") g.Silence(host);
        if (reset == "transform") host = g.Transform(host, TestCards.Mote);
        if (reset == "bounce") { var card = g.ReturnToHand(host)!; p.SetMana(10); g.PlayCard(card.Id).AssertOk(); host = Assert.Single(p.Board); }
        Kill(g, host); g.Play(g.Cards.Get("BOT_912")).AssertOk();
        if (reset == "transform") Assert.Empty(p.Board);
        else { var revived = Assert.Single(p.Board); Assert.Equal(1, revived.Attack); Assert.Equal(5, revived.Health); Assert.Empty(revived.MagneticUpgrades); }
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Kangor_uses_death_events_not_distinct_names_and_stops_at_three_or_a_full_board(string format)
    {
        var g = Start(format); var p = g.P1();
        for (var i = 0; i < 4; i++) Kill(g, g.PutOnBoard(p, g.Cards.Get("BOT_309")));
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(3, p.Board.Count); Assert.Equal(4, p.MechDeaths.Count);
        for (var i = 0; i < 2; i++) g.PutOnBoard(p, TestCards.Mote);
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(7, p.Board.Count); Assert.Equal(4, p.MechDeaths.Count);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Ordinary_resurrection_still_loses_magnetic_upgrades(string format)
    {
        var g = Start(format); var p = g.P1(); var host = g.PutOnBoard(p, g.Cards.Get("BOT_309")); Attach(g, "BOT_563"); Kill(g, host);
        g.Play(TestCards.Coin with { OnPlay = new[] { new ResurrectEffect { Where = new Filter { Race = Race.Mechanical }, Random = 1 } } }).AssertOk();
        var plain = Assert.Single(p.Board); Assert.Equal(1, plain.Attack); Assert.Equal(5, plain.Health); Assert.Empty(plain.MagneticUpgrades);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Dynomatic_damages_only_non_mechs_including_excluding_all_type_minions(string format)
    {
        var g = Start(format); var nonMech = g.PutOnBoard(g.P2(), TestCards.Brute with { Health = 20 });
        var mech = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309")); var amalgam = g.PutOnBoard(g.P2(), g.Cards.Get("GIL_681"));
        g.Play(g.Cards.Get("BOT_104")).AssertOk(); Assert.Equal(5, nonMech.Damage); Assert.Equal(0, mech.Damage); Assert.Equal(0, amalgam.Damage);
        Assert.Equal(0, g.P1().Board.Last().Damage);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Bomber_shuffles_into_a_full_opposing_hand_without_drawing_or_revealing_the_bomb(string format)
    {
        var g = Start(format); var enemy = g.P2(); enemy.Deck.Clear(); while (!enemy.IsHandFull) g.Give(enemy, TestCards.Mote);
        var bomber = g.Give(g.P1(), g.Cards.Get("BOT_511")); g.P1().SetMana(5);
        var before = g.Log.Count; g.PlayCard(bomber.Id).AssertOk(); var bomb = Assert.Single(enemy.Deck);
        Assert.Equal("BOT_511t", bomb.Definition.Id); Assert.Equal(0, enemy.Fatigue);
        Assert.DoesNotContain(g.Log.Skip(before), e => e is CardDrawn or CardAddedToHand or CardRevealed);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Bomb_casts_then_replaces_once_in_both_snapshots_using_the_right_version(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear(); var bomb = g.ShuffleCardIntoDeck(p, g.Cards.Get("BOT_511t"));
        var next = g.ShuffleCardIntoDeck(p, TestCards.Brute); p.Deck.Remove(bomb); p.Deck.Insert(0, bomb);
        var before = g.Log.Count; Assert.Same(bomb, g.DrawCard(p)); Assert.Contains(next, p.Hand);
        Assert.Equal(25, p.Hero.Health); Assert.Empty(p.Deck); Assert.Equal(0, p.Fatigue);
        Assert.Equal(2, g.Log.Skip(before).OfType<CardDrawn>().Count());
        Assert.Equal(format.EndsWith("release") ? 1 : 0, bomb.Definition.OnPlay.OfType<DrawEffect>().Count());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Pocket_galaxy_sets_only_minions_in_the_deck_to_one_without_changing_base_data(string format)
    {
        var g = Start(format); var p = g.P1(); var deck = g.ShuffleCardIntoDeck(p, TestCards.Brute); g.ChangeCost(deck, -2);
        var spell = g.ShuffleCardIntoDeck(p, TestCards.Insight); var hand = g.Give(p, TestCards.Brute);
        g.Play(g.Cards.Get("BOT_257")).AssertOk(); Assert.Equal(1, deck.Cost + deck.CostChange);
        Assert.Equal(0, spell.CostChange); Assert.Equal(0, hand.CostChange); Assert.Equal(4, deck.Definition.Cost);
        Assert.Equal(7, g.Cards.Get("BOT_257").Cost);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Cloning_gallery_summons_one_one_copies_in_deck_order_without_battlecries_or_removing_originals(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear();
        var original = g.ShuffleCardIntoDeck(p, g.Cards.Get("BOT_224")); g.BuffInHand(original, 5, 5); original.ExtraKeywords = Keyword.Taunt;
        g.GiveDeathrattle(original, new[] { new DrawEffect() }); g.ShuffleCardIntoDeck(p, TestCards.Coin);
        g.ShuffleCardIntoDeck(p, g.Cards.Get("BOT_309")); var expected = p.Deck.Where(c => c.Definition.Type == CardType.Minion).Select(c => c.Definition.Id).ToArray();
        g.Play(g.Cards.Get("BOT_567")).AssertOk(); Assert.Equal(expected, p.Board.Select(m => m.Definition.Id));
        Assert.Equal(3, p.Deck.Count); Assert.All(p.Board, m => { Assert.Equal(1, m.Attack); Assert.Equal(1, m.Health); });
        Assert.True(p.Board.Single(m => m.Definition.Id == original.Definition.Id).HasTaunt);
        Assert.Single(p.Board.Single(m => m.Definition.Id == original.Definition.Id).ExtraDeathrattles);
    }

    public static IEnumerable<object[]> Omegas => Both(new object[] { 9, 1 }, new object[] { 10, 3 });
    [Theory, MemberData(nameof(Omegas))]
    public void Omega_assembly_keeps_all_three_only_with_ten_total_crystals(string format, int mana, int count)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.SetMana(mana); p.Mana = 1;
        g.Play(g.Cards.Get("BOT_299")).AssertOk(); Assert.Equal(count, p.Hand.Count);
        Assert.All(p.Hand, c => { Assert.True(c.Definition.Race is Race.Mechanical or Race.All); Assert.True(g.Format!.Allows(c.Definition)); });
        Assert.Equal(count, p.Hand.Select(c => c.Definition.Id).Distinct().Count());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Mech_deaths_belong_to_the_controller_at_death_and_all_type_minions_are_eligible(string format)
    {
        var g = Start(format); var host = g.PutOnBoard(g.P1(), g.Cards.Get("BOT_309")); Attach(g, "BOT_563");
        g.ChangeControl(host, g.P2()); Kill(g, host);
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Empty(g.P1().Board);
        g.EndTurn().AssertOk(); g.Play(g.Cards.Get("BOT_912")).AssertOk();
        Assert.Equal(6, Assert.Single(g.P2().Board).Attack);
        g.EndTurn().AssertOk(); Kill(g, g.PutOnBoard(g.P1(), g.Cards.Get("GIL_681")));
        g.Play(g.Cards.Get("BOT_912")).AssertOk(); Assert.Equal(Race.All, Assert.Single(g.P1().Board).Definition.Race);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Omega_assembly_favours_class_cards_in_the_historical_discover_pool(string format)
    {
        var cards = TestCards.Database.With(("weighted.json", """
        {"set":"CORE","cards":[
          {"id":"N1","name":"N1","type":"minion","cost":1,"attack":1,"health":1,"race":"mechanical"},
          {"id":"N2","name":"N2","type":"minion","cost":1,"attack":1,"health":1,"race":"mechanical"},
          {"id":"W","name":"W","class":"warrior","type":"minion","cost":1,"attack":1,"health":1,"race":"mechanical"}
        ]}
        """));
        var classPicks = 0;
        // Fixed seeds make this reproducible. Without the historical class bonus the class
        // card would occupy about one third of first offers, rather than two thirds.
        for (ulong seed = 1; seed <= 120; seed++)
        {
            var g = new Game(new GameSetup
            {
                First = new PlayerSetup { Name = "A", Hero = TestCards.WarriorHero, Deck = TestGame.Motes(30).ToList() },
                Second = new PlayerSetup { Name = "B", Hero = TestCards.MageHero, Deck = TestGame.Motes(30).ToList() },
                Cards = cards, Format = GameFormat.Get(format), Seed = seed, ShuffleDecks = false,
                CoinId = TestCards.CoinId, Choices = new ScriptedChoices { OnChoose = (_, _) => 0 },
            });
            g.Start();
            g.P1().Hand.Clear();
            g.Play(TestCards.Coin with { OnPlay = Databases[format].Get("BOT_299").OnPlay }).AssertOk();
            if (Assert.Single(g.P1().Hand).Definition.Class == CardClass.Warrior) classPicks++;
        }
        Assert.True(classPicks > 60 && classPicks < 105, $"Class card appeared in {classPicks}/120 first offers.");
    }
}
