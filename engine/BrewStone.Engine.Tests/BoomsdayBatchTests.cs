using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayBatchTests
{
    private static readonly string[] Formats = { "standard-boomsday-release", "standard-boomsday-final" };
    private static readonly Dictionary<string, CardDatabase> Databases = Formats.ToDictionary(id => id, Load);

    private static CardDatabase Load(string id)
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(BoomsdayBatchTests).Assembly.GetManifestResourceStream(
            $"BrewStone.Engine.Tests.BoomsdayBatch{format.Build}.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("boomsday-fixture.json", data.Json)).Database);
    }

    private static Game Start(string formatId, CardDefinition? hero = null) =>
        TestGame.Start(cards: Databases[formatId], format: GameFormat.Get(formatId), firstHero: hero);

    private static IEnumerable<object[]> Both(params object[][] cases) =>
        from format in Formats from row in cases select new object[] { format }.Concat(row).ToArray();

    public static IEnumerable<object[]> SnapshotCases => Both(new object[] { });

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Fixtures_resolve_all_batch_behaviors_and_required_tokens(string formatId)
    {
        var cards = Databases[formatId];
        var implemented = cards.All.Where(c => c.Set == "BOOMSDAY" && !c.IsAwaitingData).ToList();
        Assert.NotEmpty(implemented);
        Assert.All(implemented, c => Assert.True(c.IsImplemented, c.Id));
        Assert.Equal(formatId.EndsWith("release") ? 5 : 7, cards.Get("BOT_270").Cost);
        Assert.Equal(3, cards.Get("BOT_219").Cost);
        Assert.Equal(3, cards.Get("BOT_219t").Cost);
        Assert.Equal(1, cards.Get("BOT_102t").Attack);
        Assert.Equal(Race.Elemental, cards.Get("BOT_102t").Race);
        Assert.Equal(Keyword.Rush, cards.Get("BOT_102t").Keywords);
        Assert.Equal(1, cards.Get("BOT_312t").Attack);
        Assert.Equal(1, cards.Get("BOT_312t").Health);
        Assert.Equal(Race.Mechanical, cards.Get("BOT_312t").Race);
        Assert.DoesNotContain(Start(formatId).RandomCardPool(null), c => !c.Collectible);
    }

    public static IEnumerable<object[]> DeathrattleSummons => Both(
        new object[] { "BOT_445", "BOT_445t", 1 },
        new object[] { "BOT_066", "BOT_066t", 1 },
        new object[] { "BOT_312", "BOT_312t", 3 },
        new object[] { "BOT_537", "BOT_537t", 1 });

    [Theory]
    [MemberData(nameof(DeathrattleSummons))]
    public void Deathrattles_summon_the_historical_token(string formatId, string id, string tokenId, int count)
    {
        var game = Start(formatId);
        var minion = game.PutOnBoard(game.P1(), game.Cards.Get(id));
        game.Destroy(minion);
        game.Settle();
        Assert.Equal(count, game.P1().Board.Count);
        Assert.All(game.P1().Board, m =>
        {
            Assert.Equal(tokenId, m.Definition.Id);
            Assert.Equal(game.Cards.Get(tokenId).Attack, m.Attack);
            Assert.Equal(game.Cards.Get(tokenId).Health, m.Health);
        });
    }

    public static IEnumerable<object[]> SummonPlays => Both(
        new object[] { "BOT_034", "BOT_031", 4 },
        new object[] { "BOT_431", "BOT_031", 1 },
        new object[] { "BOT_532", "BOT_031", 2 },
        new object[] { "BOT_535", "BOT_312t", 2 },
        new object[] { "BOT_270", "BOT_270t", 2 },
        new object[] { "BOT_420", "EX1_158t", 2 },
        new object[] { "BOT_451", "BOT_102t", 2 });

    [Theory]
    [MemberData(nameof(SummonPlays))]
    public void Battlecries_and_spells_summon_their_tokens(string formatId, string id, string tokenId, int count)
    {
        var game = Start(formatId);
        game.Play(game.Cards.Get(id)).AssertOk();
        var summoned = game.P1().Board.Where(m => m.Definition.Id == tokenId).ToList();
        Assert.Equal(count, summoned.Count);
        Assert.All(summoned, m => Assert.Equal(game.Cards.Get(tokenId).Keywords, m.AllKeywords));
        if (id == "BOT_451") Assert.Equal(1, game.P1().Overload);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Summons_stop_at_the_board_limit_and_bombs_keep_their_deathrattle(string formatId)
    {
        var game = Start(formatId);
        for (var i = 0; i < 5; i++) game.PutOnBoard(game.P1(), TestCards.Mote);
        game.Play(game.Cards.Get("BOT_034")).AssertOk();
        Assert.Equal(Player.MaxBoardSize, game.P1().Board.Count);
        var bomb = Assert.Single(game.P1().Board, m => m.Definition.Id == "BOT_031");
        game.PutOnBoard(game.P1().Opponent, TestCards.Apprentice);
        game.Destroy(bomb);
        game.Settle();
        Assert.Equal(28, game.P2().Hero.Health);
    }

    public static IEnumerable<object[]> MagneticDeaths => Both(new object[] { "BOT_312" }, new object[] { "BOT_251" });

    [Theory]
    [MemberData(nameof(MagneticDeaths))]
    public void Real_magnetic_cards_transfer_their_deathrattles(string formatId, string id)
    {
        var game = Start(formatId);
        var player = game.P1();
        var host = game.PutOnBoard(player, game.Cards.Get("BOT_309"));
        game.PutOnBoard(game.P2(), TestCards.Brute);
        var card = game.Give(player, game.Cards.Get(id));
        player.SetMana(10);
        game.PlayCard(card.Id, position: 0, magnetize: true).AssertOk();
        Assert.Same(host, Assert.Single(player.Board));
        game.Destroy(host);
        game.Settle();
        if (id == "BOT_251") Assert.Empty(game.P2().Board);
        else Assert.Equal(3, player.Board.Count(m => m.Definition.Id == "BOT_312t"));
    }

    public static IEnumerable<object[]> MechTargets => Both(new object[] { "BOT_079" }, new object[] { "BOT_038" }, new object[] { "BOT_540" });

    [Theory]
    [MemberData(nameof(MechTargets))]
    public void Targeted_mech_battlecries_validate_race_and_side_before_spending_mana(string formatId, string id)
    {
        var game = Start(formatId);
        var player = game.P1();
        var host = game.PutOnBoard(player, game.Cards.Get("BOT_309"));
        var other = game.PutOnBoard(game.P2(), TestCards.Brute);
        var card = game.Give(player, game.Cards.Get(id));
        player.SetMana(10);
        var before = game.Log.Count;
        game.PlayCard(card.Id, other.Id).AssertFails();
        Assert.Equal(10, player.Mana);
        Assert.Equal(before, game.Log.Count);
        game.PlayCard(card.Id, host.Id).AssertOk();
        if (id == "BOT_540") Assert.DoesNotContain(host, player.Board);
        else
        {
            Assert.Equal(2, host.Attack);
            Assert.Equal(6, host.Health);
        }
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Fireworks_tech_buffs_before_triggering_the_deathrattle_without_killing_the_mech(string formatId)
    {
        var game = Start(formatId);
        var host = game.PutOnBoard(game.P1(), game.Cards.Get("BOT_445"));
        game.Play(game.Cards.Get("BOT_038"), host).AssertOk();
        Assert.Contains(host, game.P1().Board);
        Assert.Equal(2, host.Attack);
        Assert.Equal(2, host.Health);
        Assert.Single(game.P1().Board, m => m.Definition.Id == "BOT_445t");
    }

    public static IEnumerable<object[]> OmegaCases => Both(
        new object[] { "BOT_296", 9 }, new object[] { "BOT_296", 10 },
        new object[] { "BOT_216", 9 }, new object[] { "BOT_216", 10 },
        new object[] { "BOT_536", 9 }, new object[] { "BOT_536", 10 });

    [Theory]
    [MemberData(nameof(OmegaCases))]
    public void Omega_battlecries_count_total_crystals_including_spent_ones(string formatId, string id, int crystals)
    {
        var game = Start(formatId);
        var player = game.P1();
        player.SetMana(crystals);
        player.Mana = game.Cards.Get(id).Cost;
        game.DealDamage(null, player.Hero, 15);
        game.Play(game.Cards.Get(id)).AssertOk();
        Assert.Equal(0, player.Mana);
        var board = player.Board;
        if (id == "BOT_296") Assert.Equal(crystals == 10 ? 12 : 2, Assert.Single(board).Attack);
        if (id == "BOT_216") Assert.Equal(crystals == 10 ? 25 : 15, player.Hero.Health);
        if (id == "BOT_536") Assert.Equal(crystals == 10 ? 3 : 1, board.Count);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Doubling_imp_copies_hand_buffs_without_sharing_enchantments(string formatId)
    {
        var game = Start(formatId);
        var card = game.Give(game.P1(), game.Cards.Get("BOT_224"));
        game.BuffInHand(card, 2, 3);
        card.Enchantments.Add(new Enchantment { SourceCardId = "T_BUFF", Attack = 2, Health = 3 });
        game.P1().SetMana(3);
        game.PlayCard(card.Id).AssertOk();
        var original = game.P1().Board[0];
        var copy = game.P1().Board[1];
        Assert.Equal(4, copy.Attack);
        Assert.Equal(5, copy.Health);
        Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]);
        game.Silence(original);
        Assert.Equal(4, copy.Attack);
        Assert.Equal(5, copy.Health);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Hand_buffs_respect_minion_and_demon_filters(string formatId)
    {
        var game = Start(formatId);
        var player = game.P1();
        var demon = game.Give(player, game.Cards.Get("BOT_224"));
        var mech = game.Give(player, game.Cards.Get("BOT_309"));
        var spell = game.Give(player, TestCards.Coin);
        var deckCard = game.ShuffleCardIntoDeck(player, game.Cards.Get("BOT_224"));
        game.Play(game.Cards.Get("BOT_910")).AssertOk();
        var analyst = game.PutOnBoard(player, game.Cards.Get("BOT_443"));
        game.Destroy(analyst);
        game.Settle();
        Assert.Equal(3, demon.BuffAttack);
        Assert.Equal(3, demon.BuffHealth);
        Assert.Equal(2, mech.BuffAttack);
        Assert.Equal(2, mech.BuffHealth);
        Assert.Equal(0, spell.BuffAttack);
        Assert.Equal(0, deckCard.BuffAttack);
    }

    public static IEnumerable<object[]> ArmorCases => Both(new object[] { 0 }, new object[] { 8 });

    [Theory]
    [MemberData(nameof(ArmorCases))]
    public void Crystallizer_deals_damage_then_gains_armor(string formatId, int armor)
    {
        var game = Start(formatId);
        game.GainArmor(game.P1(), armor);
        var before = game.Log.Count;
        game.Play(game.Cards.Get("BOT_447")).AssertOk();
        Assert.Equal(armor == 0 ? 25 : 30, game.P1().Hero.Health);
        Assert.Equal(armor == 0 ? 5 : 8, game.P1().Hero.Armor);
        var events = game.Log.Skip(before).ToList();
        Assert.True(events.FindIndex(e => e is DamageDealt) < events.FindIndex(e => e is ArmorGained));
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Damage_spells_scale_both_targets_but_battlecries_do_not_get_spell_damage(string formatId)
    {
        var game = Start(formatId);
        game.PutOnBoard(game.P1(), TestCards.Apprentice);
        var target = game.PutOnBoard(game.P2(), TestCards.Brute with { Health = 20 });
        game.Play(game.Cards.Get("BOT_033"), target).AssertOk();
        Assert.Equal(3, target.Damage);
        Assert.Single(game.P1().Board, m => m.Definition.Id == "BOT_031");
        game.Play(game.Cards.Get("BOT_222"), target).AssertOk();
        Assert.Equal(8, target.Damage);
        Assert.Equal(25, game.P1().Hero.Health);
        game.Play(game.Cards.Get("BOT_308"), target).AssertOk();
        Assert.Equal(10, target.Damage);
        game.Play(game.Cards.Get("BOT_448")).AssertOk();
        Assert.Equal(6, game.P1().Board.Last().Damage);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Spirit_bomb_hits_the_minion_and_hero_before_damage_triggers_resolve(string formatId)
    {
        var game = Start(formatId);
        var smith = game.PutOnBoard(game.P1(), TestCards.Smith);
        game.Play(game.Cards.Get("BOT_222"), smith).AssertOk();
        // Armor from the minion's damage trigger must not absorb this spell's hero damage.
        Assert.Equal(26, game.P1().Hero.Health);
        Assert.Equal(1, game.P1().Hero.Armor);
    }

    [Fact]
    public void New_cards_stay_out_of_previous_standard_formats()
    {
        var cards = Databases[Formats[0]].All.Where(c => c.Set == "BOOMSDAY" && c.Collectible && !c.IsAwaitingData);
        foreach (var id in new[] { "standard-witchwood-release", "standard-witchwood-final", "standard-2018-03" })
            Assert.All(cards, card => Assert.False(GameFormat.Get(id).Allows(card), card.Id));
        Assert.All(Formats, id => Assert.False(GameFormat.Get(id).IsInDevelopment));
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Shrink_ray_sets_both_boards_to_one_and_clears_prior_stat_buffs(string formatId)
    {
        var game = Start(formatId);
        var first = game.PutOnBoard(game.P1(), TestCards.Brute);
        var second = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Buff(first, 2, 3);
        game.DealDamage(null, second, 3);
        game.Play(game.Cards.Get("BOT_234")).AssertOk();
        Assert.All(new[] { first, second }, m =>
        {
            Assert.Equal(1, m.Attack);
            Assert.Equal(1, m.Health);
            Assert.False(m.IsDamaged);
        });
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Rocket_boots_grants_rush_and_draws_without_allowing_a_hero_attack(string formatId)
    {
        var game = Start(formatId);
        game.Play(game.Cards.Get("BOT_309")).AssertOk();
        var minion = Assert.Single(game.P1().Board);
        var from = game.Log.Count;
        game.Play(game.Cards.Get("BOT_067"), minion).AssertOk();
        Assert.True(minion.HasKeyword(Keyword.Rush));
        Assert.Single(game.Log.Skip(from).OfType<CardDrawn>());
        game.Attack(minion.Id, game.P2().Hero.Id).AssertFails();
        var enemy = game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Attack(minion.Id, enemy.Id).AssertOk();
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Damage_listeners_react_to_each_hit_including_the_fatal_hit(string formatId)
    {
        var game = Start(formatId);
        var rover = game.PutOnBoard(game.P1(), game.Cards.Get("BOT_059"));
        var security = game.PutOnBoard(game.P1(), game.Cards.Get("BOT_218"));
        game.DealDamage(null, rover, 1); game.Settle();
        game.DealDamage(null, rover, 100); game.Settle();
        game.DealDamage(null, security, 1); game.Settle();
        game.DealDamage(null, security, 100); game.Settle();
        Assert.Equal(4, game.P1().Hero.Armor);
        Assert.Equal(2, game.P1().Board.Count(m => m.Definition.Id == "BOT_218t"));
        Assert.All(game.P1().Board, m => Assert.True(m.HasTaunt));
    }

    public static IEnumerable<object[]> SparkCards => Both(new object[] { "BOT_538", 1 }, new object[] { "BOT_102", 2 });

    [Theory]
    [MemberData(nameof(SparkCards))]
    public void Spark_generators_add_the_correct_rush_elemental_to_hand(string formatId, string id, int count)
    {
        var game = Start(formatId);
        var before = game.P1().Hand.Count;
        game.Play(game.Cards.Get(id)).AssertOk();
        if (id == "BOT_102") { game.Destroy(game.P1().Board.Last()); game.Settle(); }
        Assert.Equal(before + count, game.P1().Hand.Count);
        Assert.Equal(count, game.P1().Hand.Count(c => c.Definition.Id == "BOT_102t"));
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Extra_arms_adds_more_arms_once_and_both_buffs_stack(string formatId)
    {
        var game = Start(formatId);
        var target = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(game.Cards.Get("BOT_219"), target).AssertOk();
        var more = Assert.Single(game.P1().Hand, c => c.Definition.Id == "BOT_219t");
        game.P1().SetMana(3);
        game.PlayCard(more.Id, target.Id).AssertOk();
        Assert.Equal(8, target.Attack);
        Assert.Equal(9, target.Health);
        Assert.DoesNotContain(game.P1().Hand, c => c.Definition.Id == "BOT_219t");
    }

    public static IEnumerable<object[]> FilteredDraws => Both(new object[] { "BOT_291", false }, new object[] { "BOT_509", true });

    [Theory]
    [MemberData(nameof(FilteredDraws))]
    public void Filtered_draws_take_the_matching_card_and_leave_other_cards_alone(string formatId, string id, bool deathrattle)
    {
        var game = Start(formatId);
        game.P1().Deck.Clear();
        var matching = deathrattle
            ? TestCards.Brute with { Deathrattle = new[] { new DrawEffect() } }
            : TestCards.Coin with { Cost = 5 };
        var chosen = game.ShuffleCardIntoDeck(game.P1(), matching);
        game.ShuffleCardIntoDeck(game.P1(), TestCards.Mote);
        var from = game.Log.Count;
        game.Play(game.Cards.Get(id)).AssertOk();
        if (deathrattle) { game.Destroy(game.P1().Board.Last()); game.Settle(); }
        Assert.Contains(chosen, game.P1().Hand);
        Assert.Single(game.Log.Skip(from).OfType<CardDrawn>());
        Assert.Same(TestCards.Mote, Assert.Single(game.P1().Deck).Definition);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Biology_and_research_projects_affect_both_players_and_respect_the_mana_cap(string formatId)
    {
        var game = Start(formatId);
        game.P1().SetMana(9);
        game.P2().SetMana(8);
        game.P2().Mana = 1;
        game.Play(game.Cards.Get("BOT_054")).AssertOk();
        Assert.Equal(10, game.P1().MaxMana);
        Assert.Equal(10, game.P1().Mana); // 9 - 1 + 2, even though only one new crystal fits.
        Assert.Equal(10, game.P2().MaxMana);
        Assert.Equal(3, game.P2().Mana);
        var before = game.Log.Count;
        game.Play(game.Cards.Get("BOT_600")).AssertOk();
        Assert.Equal(2, game.Log.Skip(before).OfType<CardDrawn>().Count(e => e.PlayerIndex == 0));
        Assert.Equal(2, game.Log.Skip(before).OfType<CardDrawn>().Count(e => e.PlayerIndex == 1));
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Beakered_lightning_damages_both_sides_and_records_overload(string formatId)
    {
        var game = Start(formatId);
        var first = game.PutOnBoard(game.P1(), TestCards.Brute);
        var second = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Play(game.Cards.Get("BOT_246")).AssertOk();
        Assert.Equal(1, first.Damage);
        Assert.Equal(1, second.Damage);
        Assert.Equal(2, game.P1().Overload);
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Lab_recruiter_shuffles_fresh_copies_without_buffs_and_necrium_triggers_twice(string formatId)
    {
        var game = Start(formatId);
        game.P1().Deck.Clear();
        var bomb = game.PutOnBoard(game.P1(), game.Cards.Get("BOT_031"));
        game.Buff(bomb, 2, 3);
        game.Play(game.Cards.Get("BOT_288"), bomb).AssertOk();
        Assert.Equal(3, game.P1().Deck.Count);
        Assert.All(game.P1().Deck, c =>
        {
            Assert.Equal("BOT_031", c.Definition.Id);
            Assert.Equal(0, c.BuffAttack);
            Assert.Equal(0, c.BuffHealth);
            Assert.False(c.StartedInDeck);
        });
        game.Play(game.Cards.Get("BOT_508"), bomb).AssertOk();
        Assert.Contains(bomb, game.P1().Board);
        Assert.Equal(26, game.P2().Hero.Health);
    }

    public static IEnumerable<object[]> GenerationCases => Both(
        new object[] { "BOT_533" }, new object[] { "BOT_401" }, new object[] { "BOT_101" },
        new object[] { "BOT_539" }, new object[] { "BOT_402" });

    [Theory]
    [MemberData(nameof(GenerationCases))]
    public void Generation_and_discover_respect_the_filter_and_format(string formatId, string id)
    {
        var game = Start(formatId, id == "BOT_402" ? TestCards.HunterHero : null);
        var before = game.P1().Hand.Count;
        game.Play(game.Cards.Get(id)).AssertOk();
        if (id == "BOT_401") { game.Destroy(game.P1().Board.Last()); game.Settle(); }
        var generated = game.P1().Hand.Skip(before).ToList();
        Assert.Equal(id == "BOT_101" ? 2 : 1, generated.Count);
        Assert.All(generated, c =>
        {
            Assert.True(game.Format!.Allows(c.Definition));
            Assert.True(c.Definition.IsImplemented);
            if (id == "BOT_533") Assert.Equal(Race.Elemental, c.Definition.Race);
            if (id == "BOT_401") Assert.Equal(Rarity.Legendary, c.Definition.Rarity);
            if (id == "BOT_539") { Assert.Equal(CardType.Spell, c.Definition.Type); Assert.True(c.Cost >= 5); }
            if (id == "BOT_402") Assert.True(c.Definition.HasKeyword(Keyword.Secret));
        });
    }

    [Theory]
    [MemberData(nameof(SnapshotCases))]
    public void Toxicologist_buffs_only_the_weapon_and_does_nothing_without_one(string formatId)
    {
        var game = Start(formatId);
        game.Play(game.Cards.Get("BOT_083")).AssertOk();
        Assert.Null(game.P1().Weapon);
        game.Play(TestCards.Dagger).AssertOk();
        game.Play(game.Cards.Get("BOT_083")).AssertOk();
        Assert.Equal(2, game.P1().Weapon!.Attack);
        Assert.Equal(2, game.P1().Weapon!.Durability);
    }
}
