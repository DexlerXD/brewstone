using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class RastakhanBatchTests
{
    private static readonly Dictionary<string, CardDatabase> Databases = new[] {
        "standard-rastakhan-release", "standard-rastakhan-final"
    }.ToDictionary(id => id, id =>
    {
        var format = GameFormat.Get(id);
        using var stream = typeof(RastakhanBatchTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.RastakhanBatch.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        return TestCards.On(CardDatabase.ForFormat(format).WithCardData(("batch.json", data.Json)).Database)
            .With(("pool.json", """
            {"set":"CORE","cards":[
              {"id":"POOL_TEN","name":"Ten","type":"minion","cost":10,"attack":5,"health":5},
              {"id":"POOL_BOTH","name":"Both","type":"minion","cost":1,"attack":1,"health":2,"playerAuras":["chooseBoth"]},
              {"id":"POOL_D","name":"D","type":"minion","race":"demon","cost":1,"attack":1,"health":1},
              {"id":"OUT_D","name":"X","type":"minion","race":"demon","set":"OG","cost":1,"attack":1,"health":1}
            ]}
            """));
    });

    public static IEnumerable<object[]> Formats => Databases.Keys.Select(id => new object[] { id });
    private static Game Start(string id, IEnumerable<CardDefinition>? deck = null) =>
        TestGame.Start(deck, cards: Databases[id], format: GameFormat.Get(id));

    [Theory, MemberData(nameof(Formats))]
    public void Batch_is_implemented_and_earlier_builds_have_no_new_classic_cards(string id)
    {
        var cards = Databases[id].All.Where(c => c.HasImportedData && c.Collectible).ToList();
        Assert.Equal(122, cards.Count);
        Assert.All(cards, c => Assert.True(c.IsImplemented, c.Id));
        var old = CardDatabase.ForFormat(GameFormat.Get("standard-boomsday-final"));
        foreach (var card in cards)
            Assert.False(DeckRules.IsDeckable(old.Get(card.Id)));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Icicle_checks_frozen_status_even_on_lethal_damage(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var spell = g.Cards.Get("EX1_179");
        var before = p.Hand.Count;
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(spell, target).AssertOk();
        Assert.Equal(2, target.Damage);
        Assert.Equal(before, p.Hand.Count);
        var frozen = g.PutOnBoard(g.P2(), TestCards.Mote);
        g.Freeze(frozen);
        g.Play(spell, frozen).AssertOk();
        Assert.DoesNotContain(frozen, g.P2().Board);
        Assert.Equal(before + 1, p.Hand.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Generation_respects_class_tribe_and_rotation(string id)
    {
        var g = Start(id);
        var p = g.P1();
        CardDefinition Generate(string spell)
        {
            var n = p.Hand.Count;
            g.Play(g.Cards.Get(spell)).AssertOk();
            Assert.Equal(n + 1, p.Hand.Count);
            return p.Hand.Last().Definition;
        }
        var mage = Generate("EX1_180");
        Assert.Equal((CardClass.Mage, CardType.Spell), (mage.Class, mage.Type));
        Assert.Equal("POOL_D", Generate("EX1_181").Id);
        Assert.Equal(CardClass.Warlock, Generate("EX1_182").Class);
        var dragons = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_362")).AssertOk();
        Assert.Equal(dragons + 2, p.Hand.Count);
        Assert.All(p.Hand.Skip(dragons), c => Assert.Equal(Race.Dragon, c.Definition.Race));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Token_summons_and_overload(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_151")).AssertOk();
        Assert.Equal("TRL_151t", p.Board.Last().Definition.Id);
        g.Play(g.Cards.Get("TRL_351")).AssertOk();
        Assert.Equal(3, p.Overload);
        Assert.Equal(3, p.Board.Count(m => m.Definition.Id == "TRL_351t" && m.HasKeyword(Keyword.Taunt)));
        var egg = g.PutOnBoard(p, g.Cards.Get("TRL_503"));
        g.Destroy(egg);
        g.Settle();
        Assert.Equal(2, p.Board.Count(m => m.Definition.Id == "TRL_503t"));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Healing_damage_and_target_filters(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_546")).AssertOk();
        g.Play(g.Cards.Get("TRL_543")).AssertOk();
        Assert.Equal(20, p.Hero.Health);
        g.Play(g.Cards.Get("TRL_128"), p.Hero).AssertOk();
        var before = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_307"), p.Hero).AssertOk();
        Assert.Equal(27, p.Hero.Health);
        Assert.Equal(before + 1, p.Hand.Count);
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_321"), target).AssertFails();
        g.Play(g.Cards.Get("TRL_512"), target).AssertOk();
        Assert.Equal(28, p.Hero.Health);
        g.Play(g.Cards.Get("TRL_157"), target).AssertFails();
        g.Play(g.Cards.Get("TRL_321"), target).AssertOk();
        Assert.Empty(g.P2().Board);
        g.Play(g.Cards.Get("TRL_157"), g.PutOnBoard(g.P2(), TestCards.Brute)).AssertOk();
        Assert.Empty(g.P2().Board);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hand_buffs_bananas_and_copy(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_509")).AssertOk();
        var bananas = p.Hand.Where(c => c.Definition.Id == "TRL_509t").ToList();
        Assert.Equal(2, bananas.Count);
        p.SetMana(1);
        g.PlayCard(bananas[0].Id, p.Board[0].Id).AssertOk();
        Assert.Equal(3, p.Board[0].Attack);
        g.Play(g.Cards.Get("TRL_097"), p.Board[0]).AssertOk();
        var copy = p.Hand.Last();
        Assert.Equal("TRL_509", copy.Definition.Id);
        g.Play(g.Cards.Get("TRL_517")).AssertOk();
        Assert.Equal((1, 1), (copy.BuffAttack, copy.BuffHealth));
        Assert.Equal(0, bananas[1].BuffAttack);
        g.Play(g.Cards.Get("TRL_504")).AssertOk();
        Assert.Equal("GAME_005", g.P2().Hand.Last().Definition.Id);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Start_and_end_triggers(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var thug = g.PutOnBoard(p, g.Cards.Get("TRL_508"));
        g.DealDamage(null, thug, 3);
        g.PutOnBoard(p, g.Cards.Get("TRL_057"));
        var offering = g.PutOnBoard(p, g.Cards.Get("TRL_516"));
        g.EndTurn().AssertOk();
        Assert.Equal(28, g.P2().Hero.Health);
        g.EndTurn().AssertOk();
        Assert.Equal(1, thug.Damage);
        Assert.DoesNotContain(offering, p.Board);
        Assert.Equal(8, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hero_attack_and_weapon_break(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_507")).AssertOk();
        g.Play(g.Cards.Get("TRL_243")).AssertOk();
        g.Attack(p.Hero.Id, g.P2().Hero.Id).AssertOk();
        Assert.Equal("TRL_507t", p.Board.Last().Definition.Id);
        g.EquipWeapon(p, g.Cards.Get("TRL_074"));
        g.DestroyWeapon(p);
        g.Settle();
        Assert.All(p.Board, m => Assert.True(m.HasKeyword(Keyword.Rush)));
        g.EndTurn().AssertOk();
        Assert.Equal(0, p.Hero.Attack);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Raiding_party_draws_a_weapon_only_with_combo(string id)
    {
        foreach (var combo in new[] { false, true })
        {
            var pirate = TestCards.Brute with { Race = Race.Pirate };
            var g = Start(id, TestGame.Motes(12).Concat(new[] { pirate, pirate, TestCards.Greataxe }));
            if (combo)
                g.Play(g.Cards.Get("TRL_243")).AssertOk();
            g.Play(g.Cards.Get("TRL_124")).AssertOk();
            Assert.Equal(2, g.P1().Hand.Count(c => c.Definition.Race == Race.Pirate));
            Assert.Equal(combo, g.P1().Hand.Any(c => c.Definition.Type == CardType.Weapon));
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Deathrattles_draw_from_the_correct_pool_and_summon_the_breaker(string id)
    {
        var g = Start(id, TestGame.Motes(12).Append(Databases[id].Get("TRL_520")));
        var p = g.P1();
        var before = p.Hand.Count;
        foreach (var card in new[] { "TRL_520", "TRL_525", "TRL_531" })
        {
            g.Destroy(g.PutOnBoard(p, g.Cards.Get(card)));
            g.Settle();
        }
        Assert.Equal(before + 3, p.Hand.Count);
        Assert.Single(p.Hand, c => c.Definition.Race == Race.Murloc);
        Assert.Equal("TRL_531t", Assert.Single(p.Board).Definition.Id);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Dragon_battlecries_and_board_dependent_costs(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var bouncer = g.Give(p, g.Cards.Get("TRL_515"));
        var bolt = g.Give(p, g.Cards.Get("TRL_555"));
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Give(p, g.Cards.Get("TRL_526"));
        g.Play(g.Cards.Get("TRL_323")).AssertOk();
        Assert.Equal(5, p.Hero.Armor);
        g.Play(g.Cards.Get("TRL_526")).AssertOk();
        Assert.Equal(1, enemy.Damage);
        Assert.Equal(1, p.Board[0].Damage);
        Assert.Equal(0, p.Board[1].Damage);
        Assert.Equal(6, g.GetCost(bouncer));
        Assert.Equal(6, g.GetCost(bolt));
        p.SetMana(6);
        g.PlayCard(bolt.Id, enemy.Id).AssertOk();
        Assert.Empty(g.P2().Board);
        Assert.Equal(7, g.GetCost(bouncer));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Whip_only_hits_played_minions_and_damage_bonuses_expire(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_360")).AssertOk();
        var marksman = g.PutOnBoard(p, g.Cards.Get("TRL_406"));
        Assert.Equal(0, marksman.Damage);
        g.Play(g.Cards.Get("TRL_312")).AssertOk();
        var caster = p.Board.Last();
        Assert.Equal(1, caster.Damage);
        Assert.Equal(2, p.SpellDamage);
        g.Play(g.Cards.Get("EX1_179"), marksman).AssertOk();
        Assert.DoesNotContain(marksman, p.Board);
        g.Heal(null, caster, 1);
        Assert.Equal(0, p.SpellDamage);
        g.DealDamage(null, caster, 1);
        g.Silence(caster);
        Assert.Equal(0, p.SpellDamage);
        g.Play(g.Cards.Get("TRL_406")).AssertOk();
        var second = p.Board.Last();
        Assert.Equal(4, second.Attack);
        g.Heal(null, second, 1);
        g.Settle();
        Assert.Equal(0, second.Attack);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Likkim_counts_both_pending_and_locked_mana(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_352")).AssertOk();
        Assert.Equal(1, p.Hero.Attack);
        p.SetMana(6);
        g.Play(g.Cards.Get("TRL_351")).AssertOk();
        Assert.Equal(3, p.Hero.Attack);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(3, p.LockedMana);
        Assert.Equal(3, p.Hero.Attack);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(1, p.Hero.Attack);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Beastmaster_buffs_only_drawn_beasts_and_bat_copies_hand_buffs(string id)
    {
        var g = Start(id, TestGame.Motes(4).Append(Databases[id].Get("TRL_253")).Concat(TestGame.Motes(5)));
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_405"));
        var added = g.Give(p, g.Cards.Get("TRL_253"));
        Assert.Equal(0, added.BuffAttack);
        var bat = g.DrawMatching(p, new BrewStone.Engine.Cards.Effects.Filter { Race = Race.Beast })!;
        Assert.Equal((2, 2), (bat.BuffAttack, bat.BuffHealth));
        Assert.Equal(0, g.DrawCard(p)!.BuffAttack);
        p.SetMana(8);
        g.PlayCard(bat.Id).AssertOk();
        Assert.Equal(7, p.Board.Count);
        Assert.All(p.Board.Skip(1), m => Assert.Equal(("TRL_253", 3, 3), (m.Definition.Id, m.Attack, m.Health)));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Taskmaster_summons_for_opponent_and_sapper_only_counts_friendly_deaths(string id)
    {
        var g = Start(id);
        g.PutOnBoard(g.P1(), g.Cards.Get("TRL_257"));
        g.Destroy(g.PutOnBoard(g.P1(), g.Cards.Get("TRL_363")));
        g.Settle();
        var token = Assert.Single(g.P2().Board);
        Assert.Equal("TRL_363t", token.Definition.Id);
        Assert.True(token.HasKeyword(Keyword.Taunt));
        Assert.Equal(28, g.P2().Hero.Health);
        g.Destroy(token);
        g.Settle();
        Assert.Equal(28, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Treespeaker_only_transforms_friendly_treants(string id)
    {
        var g = Start(id);
        var tree = g.Cards.Get("EX1_158t");
        g.PutOnBoard(g.P1(), tree);
        g.PutOnBoard(g.P1(), TestCards.Brute);
        g.PutOnBoard(g.P1(), tree);
        g.PutOnBoard(g.P2(), tree);
        g.Play(g.Cards.Get("TRL_341")).AssertOk();
        Assert.Equal(new[] { "TRL_341t", TestCards.Brute.Id, "TRL_341t", "TRL_341" },
            g.P1().Board.Select(m => m.Definition.Id));
        Assert.Same(tree, Assert.Single(g.P2().Board).Definition);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Gnome_checks_enemy_count_and_shieldbreaker_requires_enemy_taunt(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_514")).AssertOk();
        Assert.Equal(1, p.Board[0].Attack);
        var taunt = g.PutOnBoard(g.P2(), g.Cards.Get("TRL_514"));
        g.Play(g.Cards.Get("TRL_514")).AssertOk();
        Assert.Equal(2, p.Board[1].Attack);
        g.Play(g.Cards.Get("TRL_524"), enemy).AssertFails();
        g.Play(g.Cards.Get("TRL_524"), p.Board[0]).AssertFails();
        g.Play(g.Cards.Get("TRL_524"), taunt).AssertOk();
        Assert.True(taunt.IsSilenced);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Witchdoctor_requires_a_dragon_in_hand(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var count = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_523")).AssertOk();
        Assert.Equal(count, p.Hand.Count);
        g.Give(p, g.Cards.Get("TRL_323"));
        g.Play(g.Cards.Get("TRL_523")).AssertOk();
        Assert.Equal(count + 2, p.Hand.Count);
        Assert.Equal(CardType.Spell, p.Hand.Last().Definition.Type);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Discard_uses_current_cost_and_soulwarden_returns_each_discard_once(string id)
    {
        var g = Start(id, Enumerable.Repeat(TestCards.Brute, 20));
        var p = g.P1();
        var cheap = g.Give(p, g.Cards.Get("TRL_345"));
        g.ChangeCost(cheap, -5);
        var other = g.Give(p, g.Cards.Get("TRL_551"));
        g.Play(g.Cards.Get("TRL_551")).AssertOk();
        Assert.DoesNotContain(cheap, p.Hand);
        Assert.Contains(other, p.Hand);
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_245")).AssertOk();
        Assert.Equal(2, enemy.Damage);
        Assert.Equal(2, p.Board[0].Damage);
        Assert.Equal(new[] { "TRL_345", "TRL_551" }, p.Discarded.Select(c => c.Id));
        g.Play(g.Cards.Get("TRL_247")).AssertOk();
        Assert.Equal(6, g.GetCost(Assert.Single(p.Hand, c => c.Definition.Id == "TRL_345")));
        Assert.Single(p.Hand, c => c.Definition.Id == "TRL_551");
        Assert.Equal(2, p.Discarded.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Lowest_cost_ties_are_repeatable_and_empty_hand_does_not_stop_shriek(string id)
    {
        int Run()
        {
            var g = Start(id);
            var p = g.P1();
            var before = p.Hand.ToList();
            g.Play(g.Cards.Get("TRL_245")).AssertOk();
            return Assert.Single(before, c => !p.Hand.Contains(c)).Id;
        }
        Assert.Equal(Run(), Run());
        var game = Start(id);
        game.P1().Hand.Clear();
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Play(game.Cards.Get("TRL_245")).AssertOk();
        Assert.Equal(2, target.Damage);
        Assert.Empty(game.P1().Discarded);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Drawn_beast_doubles_buffed_health_and_can_rush_from_hand(string id)
    {
        var beast = Databases[id].Get("TRL_345");
        var g = Start(id, TestGame.Motes(12).Append(beast));
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_405"));
        g.Play(g.Cards.Get("TRL_244")).AssertOk();
        var drawn = Assert.Single(p.Hand, c => c.Definition == beast);
        Assert.Equal(16, beast.Health + drawn.BuffHealth);
        g.Destroy(g.PutOnBoard(p, g.Cards.Get("TRL_505")));
        g.Settle();
        Assert.Equal(5, g.GetCost(drawn));
        g.Play(g.Cards.Get("TRL_255")).AssertOk();
        var summoned = Assert.Single(p.Board, m => m.Definition == beast);
        Assert.Equal(16, summoned.Health);
        Assert.True(summoned.HasKeyword(Keyword.Rush));
        g.Attack(summoned.Id, g.P2().Hero.Id).AssertFails();
        g.Attack(summoned.Id, g.PutOnBoard(g.P2(), TestCards.Brute).Id).AssertOk();
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_244")).AssertOk();
        Assert.Equal(n, p.Hand.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Voone_copies_only_original_dragons_with_buffs_in_order(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var first = g.Give(p, g.Cards.Get("TRL_323"));
        g.BuffInHand(first, 2, 1);
        g.Give(p, g.Cards.Get("TRL_526"));
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_328")).AssertOk();
        Assert.Equal(new[] { "TRL_323", "TRL_526" }, p.Hand.Skip(n).Select(c => c.Definition.Id));
        Assert.NotSame(first, p.Hand[n]);
        Assert.Equal((2, 1), (p.Hand[n].BuffAttack, p.Hand[n].BuffHealth));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Kragwa_returns_previous_turn_spells_including_duplicates(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_348")).AssertOk();
        var lynx = Assert.Single(p.Hand, c => c.Definition.Id == "TRL_348t");
        Assert.True(lynx.Definition.HasKeyword(Keyword.Rush));
        for (var i = 0; i < 2; i++)
            g.Play(g.Cards.Get("TRL_243")).AssertOk();
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        g.Play(g.Cards.Get("TRL_128"), p.Hero).AssertOk();
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_345")).AssertOk();
        Assert.Equal(new[] { "TRL_243", "TRL_243" }, p.Hand.Skip(n).Select(c => c.Definition.Id));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Healing_conversion_survives_source_death_and_expires_at_turn_end(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_501")).AssertOk();
        g.Destroy(Assert.Single(p.Board));
        g.Settle();
        g.Play(g.Cards.Get("TRL_128"), p.Hero).AssertOk();
        Assert.Equal(27, p.Hero.Health);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        g.Play(g.Cards.Get("TRL_128"), p.Hero).AssertOk();
        Assert.Equal(30, p.Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Elemental_last_turn_activates_scorch_and_arcanosaur(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var scorch = g.Give(p, g.Cards.Get("TRL_313"));
        var original = g.PutOnBoard(p, TestCards.Brute);
        g.Play(g.Cards.Get("TRL_059"), original).AssertOk();
        var returned = Assert.Single(p.Hand, c => c.Definition.Id == TestCards.Brute.Id);
        Assert.Equal((2, 2), (returned.BuffAttack, returned.BuffHealth));
        Assert.Equal(4, g.GetCost(scorch));
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(1, g.GetCost(scorch));
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_311")).AssertOk();
        Assert.Equal(3, target.Damage);
        Assert.Equal("TRL_311", Assert.Single(p.Board).Definition.Id);
        p.SetMana(1);
        g.PlayCard(scorch.Id, target.Id).AssertOk();
        Assert.Empty(g.P2().Board);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Spell_history_and_hero_attack_are_independent(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var horror = g.Give(p, g.Cards.Get("TRL_408"));
        g.Play(g.Cards.Get("TRL_131")).AssertOk();
        g.Play(g.Cards.Get("TRL_243")).AssertOk();
        g.Play(g.Cards.Get("TRL_522")).AssertOk();
        g.Play(g.Cards.Get("TRL_243")).AssertOk();
        Assert.Equal(10, g.GetCost(horror));
        Assert.Equal(2, p.Board.Count(m => m.Definition.Id == "TRL_131t" && m.HasKeyword(Keyword.Taunt)));
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_240"), target).AssertOk();
        Assert.Equal(4, target.Damage);
        g.Play(g.Cards.Get("TRL_522"), g.P2().Hero).AssertOk();
        Assert.Equal(28, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Fill_hand_stops_before_burning_and_only_draws_one_cost_minions(string id)
    {
        var cards = Databases[id];
        var g = Start(id, TestGame.Motes(12).Append(cards.Get("TRL_128"))
            .Concat(Enumerable.Repeat(cards.Get("TRL_348"), 9)));
        var p = g.P1();
        var n = p.Hand.Count;
        g.Play(cards.Get("TRL_260")).AssertOk();
        Assert.True(p.IsHandFull);
        Assert.All(p.Hand.Skip(n), c => Assert.Equal("TRL_348", c.Definition.Id));
        Assert.Equal(9 - (10 - n), p.Deck.Count(c => c.Definition.Id == "TRL_348"));
        Assert.Contains(p.Deck, c => c.Definition.Id == "TRL_128");
        g = Start(id);
        p = g.P1();
        n = p.Hand.Count;
        g.Play(cards.Get("TRL_900")).AssertOk();
        Assert.True(p.IsHandFull);
        Assert.All(p.Hand.Skip(n), c => Assert.Equal("TRL_348t", c.Definition.Id));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Trickster_copies_in_both_directions_without_drawing(string id)
    {
        var g = Start(id, Enumerable.Repeat(TestCards.Brute, 20));
        var sizes = (g.P1().Deck.Count, g.P2().Deck.Count);
        g.Play(g.Cards.Get("TRL_527")).AssertOk();
        Assert.Equal(TestCards.Mote.Id, g.P1().Hand.Last().Definition.Id);
        Assert.Equal(TestCards.Brute.Id, g.P2().Hand.Last().Definition.Id);
        Assert.Equal(sizes, (g.P1().Deck.Count, g.P2().Deck.Count));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Contender_skips_active_secrets_and_requires_one_in_play(string id)
    {
        var first = TestCards.Coin with { Id = "SECRET_A", Keywords = Keyword.Secret };
        var other = first with { Id = "SECRET_B" };
        var g = Start(id, TestGame.Motes(12).Append(first).Append(other));
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_530")).AssertOk();
        Assert.Empty(p.Secrets);
        g.PutSecret(p, first);
        g.Play(g.Cards.Get("TRL_530")).AssertOk();
        Assert.Equal(new[] { first.Id, other.Id }, p.Secrets.Select(c => c.Definition.Id));
        Assert.Contains(p.Deck, c => c.Definition.Id == first.Id);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Beast_attacks_immediately_and_howler_only_counts_other_friendly_pirates(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var beast = g.PutOnBoard(p, TestCards.Brute with { Race = Race.Beast });
        var pirate = g.Cards.Get("TRL_071");
        g.PutOnBoard(g.P2(), pirate);
        g.Play(g.Cards.Get("TRL_071")).AssertOk();
        Assert.Equal(1, p.Board.Last().Attack);
        g.Play(pirate).AssertOk();
        Assert.Equal((2, 2), (p.Board.Last().Attack, p.Board.Last().Health));
        g.Play(g.Cards.Get("TRL_119"), beast).AssertOk();
        Assert.Empty(g.P2().Board);
        Assert.Equal((5, 6, 1), (beast.Attack, beast.MaxHealth, beast.Damage));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Conditional_battlecries_use_the_correct_zone(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Freeze(enemy);
        g.Play(g.Cards.Get("TRL_533")).AssertOk();
        Assert.Equal(0, p.Hero.Armor);
        g.Freeze(p.Board[0]);
        g.Play(g.Cards.Get("TRL_533")).AssertOk();
        Assert.Equal(8, p.Hero.Armor);
        g.Give(p, g.Cards.Get("TRL_323"));
        g.DealDamage(null, enemy, 1);
        g.Play(g.Cards.Get("TRL_326"), enemy).AssertOk();
        Assert.Empty(g.P2().Board);
        var before = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_349")).AssertOk();
        Assert.Equal(before, p.Hand.Count);
        g.EquipWeapon(p, TestCards.Greataxe);
        g.Play(g.Cards.Get("TRL_349")).AssertOk();
        Assert.Equal(before + 1, p.Hand.Count);
        Assert.Equal(CardType.Spell, p.Hand.Last().Definition.Type);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hero_power_bonuses_survive_invalid_targets_and_only_power_kills_draw(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_315")).AssertOk();
        g.Play(g.Cards.Get("TRL_407")).AssertOk();
        g.Play(g.Cards.Get("TRL_390")).AssertOk();
        var before = p.Hand.Count;
        var enemy = g.PutOnBoard(g.P2(), TestCards.Mote);
        g.EquipWeapon(p, TestCards.Greataxe);
        g.Attack(p.Hero.Id, enemy.Id).AssertOk();
        Assert.Equal(before, p.Hand.Count);
        Assert.Equal(0, p.HeroPowerDamageThisGame);
        g.UseHeroPower().AssertFails();
        Assert.Equal(0, g.GetHeroPowerCost(p));
        var friendly = g.PutOnBoard(p, TestCards.Mote);
        g.UseHeroPower(friendly.Id).AssertOk();
        Assert.Equal(3, p.HeroPowerDamageThisGame);
        Assert.Equal(before + 1, p.Hand.Count);
        Assert.Equal(2, g.GetHeroPowerCost(p));
        Assert.Equal(0, p.NextHeroPowerDamage);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Unused_power_bonuses_expire_and_Janalai_counts_damage_across_turns(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_407")).AssertOk();
        g.Play(g.Cards.Get("TRL_390")).AssertOk();
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(2, g.GetHeroPowerCost(p));
        for (var i = 0; i < 7; i++)
        {
            p.HeroPowerUsedThisTurn = false;
            p.SetMana(2);
            g.UseHeroPower(g.P2().Hero.Id).AssertOk();
        }
        var jan = g.Cards.Get("TRL_316");
        g.Play(jan).AssertOk();
        Assert.DoesNotContain(p.Board, m => m.Definition.Id == "TRL_316t");
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        g.UseHeroPower(g.P2().Hero.Id).AssertOk();
        g.Play(jan).AssertOk();
        var rag = Assert.Single(p.Board, m => m.Definition.Id == "TRL_316t");
        Assert.True(rag.HasKeyword(Keyword.CantAttack));
        g.EndTurn().AssertOk();
        Assert.Equal(14, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hooktusk_recruits_three_and_barrage_counts_the_captain_too(string id)
    {
        var g = Start(id, TestGame.Motes(12).Concat(Enumerable.Repeat(Databases[id].Get("TRL_507"), 4)));
        g.Play(g.Cards.Get("TRL_126")).AssertOk();
        var pirates = g.P1().Board.Where(m => m.Definition.Id == "TRL_507").ToList();
        Assert.Equal(3, pirates.Count);
        Assert.All(pirates, m => Assert.True(m.HasKeyword(Keyword.Rush)));
        g.Play(g.Cards.Get("TRL_127")).AssertOk();
        Assert.Equal(15, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Heavy_metal_caps_cost_without_spending_armor(string id)
    {
        var g = Start(id);
        g.GainArmor(g.P1(), 14);
        g.Play(g.Cards.Get("TRL_324")).AssertOk();
        Assert.Equal(10, Assert.Single(g.P1().Board).Definition.Cost);
        Assert.Equal(14, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Gonk_grants_another_hero_attack_after_a_kill(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_241")).AssertOk();
        g.EquipWeapon(p, TestCards.Greataxe);
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Attack(p.Hero.Id, enemy.Id).AssertOk();
        g.Attack(p.Hero.Id, g.P2().Hero.Id).AssertOk();
        Assert.Equal(25, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Discounts_apply_only_to_the_next_matching_card(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var elemental = g.Give(p, g.Cards.Get("TRL_311"));
        var spell = g.Give(p, g.Cards.Get("TRL_313"));
        g.Play(g.Cards.Get("TRL_310")).AssertOk();
        Assert.Equal(4, g.GetCost(elemental));
        Assert.Equal(4, g.GetCost(spell));
        var before = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_058")).AssertOk();
        Assert.Equal(before + 1, p.Hand.Count);
        Assert.Equal(CardType.Spell, p.Hand.Last().Definition.Type);
        Assert.Equal(1, g.GetCost(spell));
        Assert.Equal(4, g.GetCost(elemental));
        g.Play(elemental.Definition).AssertOk();
        Assert.Equal(6, g.GetCost(elemental));
        g.Play(TestCards.Mote).AssertOk();
        Assert.Equal(1, g.GetCost(spell));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Surrender_destroys_crystals_and_buffs_only_deck_minions(string id)
    {
        var g = Start(id);
        var p = g.P1();
        p.SetMana(8);
        g.Play(g.Cards.Get("TRL_500")).AssertOk();
        Assert.Equal(5, p.MaxMana);
        Assert.All(p.Deck, c => Assert.Equal((2, 2), (c.BuffAttack, c.BuffHealth)));
        Assert.All(p.Hand, c => Assert.Equal(0, c.BuffAttack));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hatchet_buffs_the_incoming_weapon_only_with_a_beast(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var axe = g.Cards.Get("TRL_111");
        g.Play(axe).AssertOk();
        var old = p.Weapon!;
        Assert.Equal(2, old.Durability);
        g.PutOnBoard(p, g.Cards.Get("TRL_546"));
        g.Play(axe).AssertOk();
        Assert.Equal(2, old.Durability);
        Assert.Equal(3, p.Weapon!.Durability);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Roaster_requires_another_dragon_and_rally_buffs_survivors(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var target = g.PutOnBoard(g.P2(), TestCards.Brute);
        var roaster = g.Cards.Get("TRL_569");
        g.Play(roaster).AssertOk();
        Assert.Equal(0, target.Damage);
        g.Give(p, g.Cards.Get("TRL_323"));
        g.Play(roaster, target).AssertOk();
        Assert.Empty(g.P2().Board);
        var sacrifice = g.PutOnBoard(p, TestCards.Mote);
        g.Play(g.Cards.Get("TRL_249"), sacrifice).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.All(p.Board, m => Assert.Equal((8, 5), (m.Attack, m.Health)));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Thekal_converts_current_health_and_vendor_checks_each_actual_heal(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.DealDamage(null, p.Hero, 5);
        g.GainArmor(p, 2);
        g.Play(g.Cards.Get("TRL_308")).AssertOk();
        Assert.Equal((1, 26), (p.Hero.Health, p.Hero.Armor));
        var vendor = g.PutOnBoard(p, g.Cards.Get("TRL_570"));
        var n = p.Hand.Count;
        g.Heal(vendor, p.Hero, 2);
        g.Settle();
        g.Heal(vendor, p.Hero, 2);
        g.Settle();
        Assert.Equal(n, p.Hand.Count);
        g.Heal(vendor, p.Hero, 3);
        g.Settle();
        Assert.Equal(n + 1, p.Hand.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Revenge_reuses_only_friendly_beast_deaths_from_this_turn(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var beast = g.Cards.Get("TRL_546");
        var spell = g.Cards.Get("TRL_566");
        g.Destroy(g.PutOnBoard(g.P2(), beast));
        g.Destroy(g.PutOnBoard(p, TestCards.Mote));
        g.Destroy(g.PutOnBoard(p, beast));
        g.Settle();
        g.Play(spell).AssertOk();
        g.Play(spell).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.All(p.Board, m => Assert.Equal(beast.Id, m.Definition.Id));
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        g.Play(spell).AssertOk();
        Assert.Equal(2, p.Board.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Talanji_preserves_buffs_and_leaves_original_cards_and_spells_in_hand(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var original = p.Hand.ToList();
        var generated = g.Give(p, TestCards.Mote);
        g.BuffInHand(generated, 2, 3);
        var spell = g.Give(p, g.Cards.Get("TRL_566"));
        g.Play(g.Cards.Get("TRL_259")).AssertOk();
        Assert.Equal(original.Append(spell), p.Hand);
        Assert.Equal(2, p.Board.Count);
        Assert.Equal((3, 4), (p.Board[1].Attack, p.Board[1].Health));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Void_contract_halves_each_deck_independently_without_drawing(string id)
    {
        var g = Start(id, TestGame.Motes(11));
        var p = g.P1();
        var q = g.P2();
        var before = (p.Hand.Count, q.Hand.Count);
        var expected = ((p.Deck.Count + 1) / 2, (q.Deck.Count + 1) / 2);
        g.Play(g.Cards.Get("TRL_246")).AssertOk();
        Assert.Equal(expected, (p.Deck.Count, q.Deck.Count));
        Assert.Equal(before, (p.Hand.Count, q.Hand.Count));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Spirits_lose_stealth_on_the_owners_turn_and_lynx_keeps_buffing_beasts(string id)
    {
        var g = Start(id);
        var p = g.P1();
        foreach (var spirit in new[] { "TRL_901", "TRL_223", "TRL_060", "TRL_502", "TRL_251" })
            g.Play(g.Cards.Get(spirit)).AssertOk();
        Assert.All(p.Board, m => Assert.True(m.HasStealth));
        g.EndTurn().AssertOk();
        Assert.All(p.Board, m => Assert.True(m.HasStealth));
        g.EndTurn().AssertOk();
        Assert.All(p.Board, m => Assert.False(m.HasStealth));
        var beast = g.PutOnBoard(p, g.Cards.Get("TRL_546"));
        Assert.Equal((4, 6), (beast.Attack, beast.Health));
        Assert.Equal(1, g.PutOnBoard(p, TestCards.Mote).Attack);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Bat_and_dead_respond_only_to_friendly_deaths(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_251"));
        g.PutOnBoard(p, g.Cards.Get("TRL_502"));
        var n = p.Deck.Count;
        g.Destroy(g.PutOnBoard(g.P2(), TestCards.Brute));
        g.Settle();
        Assert.Equal(n, p.Deck.Count);
        g.Destroy(g.PutOnBoard(p, TestCards.Brute));
        g.Settle();
        Assert.Equal(n + 1, p.Deck.Count);
        var copy = Assert.Single(p.Deck, c => c.Definition.Id == TestCards.Brute.Id);
        Assert.Equal(1, g.GetCost(copy));
        Assert.Equal(1, Assert.Single(p.Hand, c => c.BuffAttack == 1).BuffHealth);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Raptor_draws_after_a_hero_kill_and_frog_draws_the_next_spell_cost(string id)
    {
        var g = Start(id, TestGame.Motes(12).Append(Databases[id].Get("TRL_249")));
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_223"));
        g.PutOnBoard(p, g.Cards.Get("TRL_060"));
        g.EquipWeapon(p, TestCards.Greataxe);
        var enemy = g.PutOnBoard(g.P2(), TestCards.Brute);
        var n = p.Hand.Count;
        g.Attack(p.Hero.Id, enemy.Id).AssertOk();
        Assert.Equal(n + 1, p.Hand.Count);
        g.Play(g.Cards.Get("TRL_310")).AssertOk();
        Assert.Equal(n + 2, p.Hand.Count);
        Assert.Equal("TRL_249", p.Hand.Last().Definition.Id);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Spirit_copies_preserve_the_remaining_stealth_duration(string id)
    {
        var g = Start(id);
        var original = g.PutOnBoard(g.P1(), g.Cards.Get("TRL_901"));
        var copy = g.SummonCopy(original)!;
        Assert.True(copy.HasStealth);
        Assert.Single(copy.Enchantments, e => e.Keywords == Keyword.Stealth);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.False(copy.HasStealth);
        var revealed = g.SummonCopy(copy)!;
        Assert.False(revealed.HasStealth);
        Assert.DoesNotContain(revealed.Enchantments, e => e.Keywords == Keyword.Stealth);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Dragonhawk_hits_both_neighbours_once_even_when_the_target_dies(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_319"));
        var outside = g.PutOnBoard(g.P2(), TestCards.Brute);
        var left = g.PutOnBoard(g.P2(), TestCards.Brute);
        var victim = g.PutOnBoard(g.P2(), TestCards.Mote);
        var right = g.PutOnBoard(g.P2(), TestCards.Brute);
        g.Play(g.Cards.Get("TRL_390")).AssertOk();
        p.SetMana(2);
        g.UseHeroPower(victim.Id).AssertOk();
        Assert.DoesNotContain(victim, g.P2().Board);
        Assert.Equal((0, 3, 3), (outside.Damage, left.Damage, right.Damage));
        Assert.Equal(0, p.Mana);
        Assert.Equal(9, p.HeroPowerDamageThisGame);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Shark_doubles_minion_battlecries_without_stacking(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_092"));
        g.PutOnBoard(p, g.Cards.Get("TRL_092"));
        g.Give(p, g.Cards.Get("TRL_569"));
        g.Play(g.Cards.Get("TRL_323")).AssertOk();
        Assert.Equal(10, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Tiger_uses_spell_cost_and_a_zero_health_tiger_dies(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_309"));
        g.Play(g.Cards.Get("TRL_307"), p.Hero).AssertOk();
        var tiger = Assert.Single(p.Board, m => m.Definition.Id == "TRL_309t");
        Assert.Equal((2, 2), (tiger.Attack, tiger.Health));
        g.Play(g.Cards.Get("TRL_310")).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.Contains(p.Graveyard, c => c.Id == "TRL_309t");
    }

    [Theory, MemberData(nameof(Formats))]
    public void Shirvallah_counts_mana_paid_for_spells_before_and_after_entering_hand(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_302")).AssertOk();
        var tiger = g.Give(p, g.Cards.Get("TRL_300"));
        Assert.Equal(22, g.GetCost(tiger));
        g.Play(TestCards.Mote).AssertOk();
        var flash = g.Give(p, g.Cards.Get("TRL_307"));
        g.ChangeCost(flash, -1);
        p.SetMana(1);
        g.PlayCard(flash.Id, p.Hero.Id).AssertOk();
        Assert.Equal(21, g.GetCost(tiger));
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        Assert.Equal(21, g.GetCost(tiger));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Time_out_prevents_damage_through_the_opposing_turn_only(string id)
    {
        var g = Start(id);
        var hero = g.P1().Hero;
        g.Play(g.Cards.Get("TRL_302")).AssertOk();
        Assert.True(hero.IsImmune);
        g.DealDamage(null, hero, 4);
        g.EndTurn().AssertOk();
        Assert.True(hero.IsImmune);
        g.DealDamage(null, hero, 5);
        Assert.Equal(30, hero.Health);
        g.EndTurn().AssertOk();
        Assert.False(hero.IsImmune);
        g.DealDamage(null, hero, 3);
        Assert.Equal(27, hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Templar_counts_actual_healing_by_its_controller_across_characters(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var templar = g.Cards.Get("TRL_545");
        var ally = g.PutOnBoard(p, TestCards.Brute);
        g.DealDamage(null, p.Hero, 10);
        g.Heal(g.P2().Hero, p.Hero, 1);
        g.Heal(ally, p.Hero, 12);
        g.Play(templar).AssertOk();
        Assert.False(p.Board.Last().HasTaunt);
        g.DealDamage(null, ally, 1);
        g.Heal(p.Hero, ally, 1);
        g.Play(templar).AssertOk();
        var ready = p.Board.Last();
        Assert.True(ready.HasTaunt);
        Assert.Equal((8, 8), (ready.Attack, ready.Health));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Loti_transforms_into_each_beast_or_the_combined_form(string id)
    {
        var forms = new[] { ("at2", 1, 6), ("bt2", 4, 2), ("ct2", 1, 4), ("dt2", 1, 2), ("et1", 4, 6) };
        for (var i = 0; i < forms.Length; i++)
        {
            var g = Start(id);
            var p = g.P1();
            if (i == 4) g.PutOnBoard(p, g.Cards.Get("POOL_BOTH"));
            var loti = g.Give(p, g.Cards.Get("TRL_343"));
            p.SetMana(3);
            g.PlayCard(loti.Id, option: i == 4 ? null : i).AssertOk();
            var m = p.Board.Last();
            Assert.Equal(forms[i], (m.Definition.Id["TRL_343".Length..], m.Attack, m.Health));
            Assert.Equal(Race.Beast, m.Definition.Race);
            Assert.Equal(i is 0 or 4, m.HasTaunt);
            Assert.Equal(i is 1 or 4, m.HasKeyword(Keyword.Rush));
            Assert.Equal(i is 2 or 4 ? 1 : 0, p.SpellDamage);
            Assert.Equal(i is 3 or 4, m.HasStealth);
            Assert.Equal(i is 3 or 4, m.HasKeyword(Keyword.Poisonous));
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Mark_of_the_Loa_requires_a_target_only_for_the_buff(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var mark = g.Cards.Get("TRL_254");
        var first = g.Give(p, mark);
        p.SetMana(8);
        g.PlayCard(first.Id, option: 0).AssertFails();
        g.PlayCard(first.Id, option: 1).AssertOk();
        Assert.Equal(2, p.Board.Count);
        Assert.All(p.Board, m => Assert.Equal(("TRL_254t", 3, 2), (m.Definition.Id, m.Attack, m.Health)));
        var target = p.Board[0];
        g.PlayCard(g.Give(p, mark).Id, target.Id, option: 0).AssertOk();
        Assert.Equal((5, 6, true), (target.Attack, target.Health, target.HasTaunt));
        Assert.Equal(2, p.Board.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Jeklik_discard_creates_independent_buffed_copies(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var original = g.Give(p, g.Cards.Get("TRL_252"));
        g.BuffInHand(original, 2, 1);
        g.DiscardCard(original);
        g.Settle();
        var copies = p.Hand.Where(c => c.Definition.Id == "TRL_252").ToList();
        Assert.Equal(2, copies.Count);
        Assert.DoesNotContain(original, copies);
        Assert.All(copies, c => Assert.Equal((2, 1), (c.BuffAttack, c.BuffHealth)));
        g.BuffInHand(copies[0], 1, 1);
        Assert.Equal(2, copies[1].BuffAttack);
        Assert.Single(p.Discarded);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hysteria_forces_friendly_combat_and_skips_dead_attackers(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var large = g.PutOnBoard(p, TestCards.Brute);
        g.PutOnBoard(p, TestCards.Mote);
        var spell = g.Cards.Get("TRL_258");
        g.Play(spell).AssertOk();
        Assert.Same(large, Assert.Single(p.Board));
        Assert.Equal(1, large.Damage);
        g.Play(spell).AssertOk();
        Assert.Equal(1, large.Damage);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Splitting_image_copies_before_combat_and_stays_hidden_on_a_full_board(string id)
    {
        foreach (var full in new[] { false, true })
        {
            var g = Start(id);
            var p = g.P1();
            var defender = g.PutOnBoard(p, TestCards.Brute);
            if (full)
                while (!p.IsBoardFull) g.PutOnBoard(p, TestCards.Mote);
            g.Play(g.Cards.Get("TRL_400")).AssertOk();
            g.EndTurn().AssertOk();
            var attacker = g.PutOnBoard(g.P2(), TestCards.Mote);
            g.Attack(attacker.Id, defender.Id).AssertOk();
            Assert.Equal(1, defender.Damage);
            Assert.Equal(full ? 1 : 0, p.Secrets.Count);
            Assert.Equal(full ? 7 : 2, p.Board.Count);
            if (!full) Assert.Equal(0, p.Board.Single(m => m != defender).Damage);
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Stolen_steel_offers_only_other_class_weapons(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_156")).AssertOk();
        Assert.Equal(n + 1, p.Hand.Count);
        var weapon = p.Hand.Last().Definition;
        Assert.Equal(CardType.Weapon, weapon.Type);
        Assert.False(weapon.IsUsableBy(p.Hero.Definition.Class));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hypemon_preserves_the_battlecry_on_a_one_cost_one_one(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_077")).AssertOk();
        var copy = p.Hand.Last();
        Assert.NotEmpty(copy.Definition.OnPlay);
        Assert.Equal(CardType.Minion, copy.Definition.Type);
        Assert.Equal(1, g.GetCost(copy));
        Assert.Equal(1, copy.Definition.Attack + copy.BuffAttack);
        Assert.Equal(1, copy.Definition.Health + copy.BuffHealth);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Challenger_summons_a_protected_six_drop_without_adding_it_to_hand(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_305")).AssertOk();
        var defender = Assert.Single(p.Board);
        Assert.Equal(6, defender.Definition.Cost);
        Assert.True(defender.HasTaunt);
        Assert.True(defender.HasKeyword(Keyword.DivineShield));
        Assert.Equal(n, p.Hand.Count);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Griftah_gives_one_card_from_the_casters_pool_to_each_player(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var q = g.P2();
        var counts = (p.Hand.Count + 1, q.Hand.Count + 1);
        g.Play(g.Cards.Get("TRL_096")).AssertOk();
        Assert.Equal(counts, (p.Hand.Count, q.Hand.Count));
        foreach (var owner in g.Players)
        {
            var gift = owner.Hand.Last();
            Assert.Same(owner, gift.Owner);
            Assert.True(gift.Definition.IsUsableBy(p.Hero.Definition.Class));
            Assert.False(gift.StartedInDeck);
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Masters_call_draws_three_beasts_including_duplicates_but_only_one_from_mixed_options(string id)
    {
        var beast = Databases[id].Get("TRL_546");
        var spell = Databases[id].Get("TRL_339");
        foreach (var allBeasts in new[] { true, false })
        {
            var g = Start(id, TestGame.Motes(4).Concat(new[] { beast, spell, beast, allBeasts ? beast : TestCards.Brute }));
            var p = g.P1();
            var before = p.Hand.Count;
            g.Play(spell).AssertOk();
            Assert.Equal(before + (allBeasts ? 3 : 1), p.Hand.Count);
            Assert.All(p.Hand.Skip(before), c => Assert.Equal(CardType.Minion, c.Definition.Type));
            Assert.Contains(p.Deck, c => c.Definition == spell);
            Assert.Equal(allBeasts ? 1 : 3, p.Deck.Count);
        }
    }

    [Theory, MemberData(nameof(Formats))]
    public void Voodoo_summons_a_minion_one_cost_higher_only_on_death(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var target = g.PutOnBoard(p, TestCards.Mote);
        g.Play(g.Cards.Get("TRL_082"), target).AssertOk();
        Assert.Single(p.Board);
        g.Destroy(target);
        g.Settle();
        Assert.Equal(target.Definition.Cost + 1, Assert.Single(p.Board).Definition.Cost);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Undatakah_inherits_separate_friendly_deaths_and_triggers_them(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var egg = g.Cards.Get("TRL_503");
        foreach (var owner in new[] { p, p, g.P2() })
        {
            var donor = g.PutOnBoard(owner, egg);
            g.Silence(donor);
            g.Destroy(donor);
            g.Settle();
        }
        g.Play(g.Cards.Get("TRL_537")).AssertOk();
        var undertaker = Assert.Single(p.Board);
        Assert.Equal(2, undertaker.ExtraDeathrattles.Count);
        g.Destroy(undertaker);
        g.Settle();
        Assert.Equal(6, p.Board.Count);
        Assert.All(p.Board, m => Assert.Equal("TRL_503t", m.Definition.Id));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Hakkar_shuffles_for_both_players_and_blood_waits_for_the_replacement_draw(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Destroy(g.PutOnBoard(p, g.Cards.Get("TRL_541")));
        g.Settle();
        foreach (var owner in g.Players)
            Assert.Single(owner.Deck, c => c.Definition.Id == "TRL_541t");
        g.PutOnBoard(p, g.Cards.Get("TRL_343ct2"));
        var blood = p.Deck.Single(c => c.Definition.Id == "TRL_541t");
        p.Deck.Remove(blood);
        p.Deck.Insert(0, blood);
        var second = g.ShuffleCardIntoDeck(p, blood.Definition);
        p.Deck.Remove(second);
        p.Deck.Insert(0, second);
        var n = p.Hand.Count;
        g.DrawCard(p);
        g.Settle();
        Assert.Equal(n + 1, p.Hand.Count);
        Assert.Equal(id.EndsWith("release") ? 22 : 24, p.Hero.Health);
        Assert.Equal(4, p.Deck.Count(c => c.Definition.Id == "TRL_541t"));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Gral_eats_the_only_minion_and_returns_it_on_death(string id)
    {
        var g = Start(id, TestGame.Motes(4).Append(TestCards.Brute).Append(Databases[id].Get("TRL_307")));
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_409")).AssertOk();
        var gral = Assert.Single(p.Board);
        Assert.Equal((6, 7), (gral.Attack, gral.Health));
        Assert.Equal("TRL_307", Assert.Single(p.Deck).Definition.Id);
        g.Destroy(gral);
        g.Settle();
        Assert.Equal(TestCards.Brute.Id, p.Hand.Last().Definition.Id);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Prelate_returns_with_permanent_buffs_keywords_and_extra_deathrattles(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var prelate = g.PutOnBoard(p, g.Cards.Get("TRL_306"));
        g.Buff(prelate, 2, 4);
        g.GiveKeywords(prelate, Keyword.Taunt);
        g.GiveKeywords(prelate, Keyword.Stealth, expiresAtStartOf: p.Index);
        g.Buff(prelate, 5, 0, thisTurn: true);
        prelate.BonusSpellDamage = 1;
        prelate.ExtraTriggers.Add((new TriggerSpec { Event = TriggerEvent.TurnEnd,
            Effects = new EffectSpec[] { new DrawEffect() }
        }, p, g.NextOrder()));
        g.Play(g.Cards.Get("TRL_082"), prelate).AssertOk();
        g.Destroy(prelate);
        g.Settle();
        var shuffled = Assert.Single(p.Deck, c => c.Definition.Id == "TRL_306");
        g.DrawSpecific(p, shuffled);
        p.SetMana(2);
        g.PlayCard(shuffled.Id).AssertOk();
        var returned = p.Board.Last();
        Assert.Equal((3, 7), (returned.Attack, returned.Health));
        Assert.True(returned.HasTaunt);
        Assert.Single(returned.ExtraDeathrattles);
        Assert.False(returned.HasStealth);
        Assert.Equal(1, returned.SpellDamage);
        Assert.Same(p, Assert.Single(returned.ExtraTriggers).Owner);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Malacrass_uses_opening_hand_without_itself_or_the_first_turn_draw(string id)
    {
        var malacrass = Databases[id].Get("TRL_318");
        var g = Start(id, new[] { malacrass, TestCards.Mote, TestCards.Brute, TestCards.Greataxe });
        var p = g.P1();
        p.SetMana(8);
        g.PlayCard(p.Hand[0].Id).AssertOk();
        Assert.Equal(new[] { TestCards.Mote.Id, TestCards.Brute.Id }, p.Hand.Skip(3).Select(c => c.Definition.Id));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Zihi_caps_both_mana_pools_and_does_not_refill_spent_mana(string id)
    {
        var g = Start(id);
        g.P1().SetMana(10);
        g.P2().SetMana(3);
        g.Play(g.Cards.Get("TRL_564")).AssertOk();
        Assert.Equal((5, 4), (g.P1().MaxMana, g.P1().Mana));
        Assert.Equal((5, 3), (g.P2().MaxMana, g.P2().Mana));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Rhino_protects_only_current_turn_rush_minions_while_active(string id)
    {
        var g = Start(id);
        var p = g.P1();
        var rush = TestCards.Brute with { Keywords = Keyword.Rush };
        var old = g.PutOnBoard(p, rush);
        g.EndTurn().AssertOk();
        g.EndTurn().AssertOk();
        var fresh = g.PutOnBoard(p, rush);
        var spirit = g.PutOnBoard(p, g.Cards.Get("TRL_327"));
        Assert.False(old.IsImmune);
        Assert.True(fresh.IsImmune);
        g.DealDamage(null, fresh, 3);
        Assert.Equal(0, fresh.Damage);
        g.Silence(spirit);
        g.Settle();
        Assert.False(fresh.IsImmune);
        g.PutOnBoard(p, g.Cards.Get("TRL_327"));
        Assert.True(fresh.IsImmune);
        g.EndTurn().AssertOk();
        Assert.False(fresh.IsImmune);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Zentimo_recasts_only_on_neighbours_without_recursive_spread(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.PutOnBoard(p, g.Cards.Get("TRL_085"));
        var victims = Enumerable.Range(0, 4).Select(_ => g.PutOnBoard(g.P2(), TestCards.Brute)).ToList();
        g.Play(g.Cards.Get("TRL_313"), victims[1]).AssertOk();
        Assert.Equal(new[] { 4, 4, 4, 0 }, victims.Select(m => m.Damage));
        Assert.Equal(3, p.SpellsCastThisGame);
        Assert.Single(p.CardsPlayedThisGame);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Zuljin_replays_played_spells_only_and_replaces_the_power(string id)
    {
        var g = Start(id);
        var p = g.P1();
        g.Play(g.Cards.Get("TRL_302")).AssertOk();
        g.CastSpellRandomly(p, g.Cards.Get("TRL_310"));
        var n = p.SpellsCastThisGame;
        g.Play(g.Cards.Get("TRL_065")).AssertOk();
        Assert.Equal(n + 1, p.SpellsCastThisGame);
        Assert.Equal(5, p.Hero.Armor);
        Assert.Equal("TRL_065h", p.HeroPower.Id);
        p.SetMana(2);
        g.UseHeroPower(g.P2().Hero.Id).AssertOk();
        Assert.Equal(28, g.P2().Hero.Health);
    }

    [Theory, MemberData(nameof(Formats))]
    public void Announcer_can_redirect_or_receive_an_attack_across_seeds(string id)
    {
        var outcomes = new HashSet<int>();
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var g = TestGame.Start(seed: seed, cards: Databases[id], format: GameFormat.Get(id));
            var attacker = g.PutOnBoard(g.P1(), TestCards.Mote);
            var defender = g.PutOnBoard(g.P2(), g.Cards.Get("TRL_532"));
            g.Attack(attacker.Id, defender.Id).AssertOk();
            outcomes.Add(defender.Damage);
            Assert.Equal(1, g.P1().Hero.Damage + g.P2().Hero.Damage + defender.Damage);
        }
        Assert.True(outcomes.SetEquals(new[] { 0, 1 }));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Last_blood_drawn_by_filter_causes_fatigue_before_adding_copies(string id)
    {
        var g = Start(id, TestGame.Motes(4).Append(Databases[id].Get("TRL_541t")));
        var p = g.P1();
        g.DrawMatching(p, new Filter { Type = CardType.Spell });
        g.Settle();
        Assert.Equal(26, p.Hero.Health);
        Assert.Equal(1, p.Fatigue);
        Assert.Equal(2, p.Deck.Count);
        Assert.All(p.Deck, c => Assert.Equal("TRL_541t", c.Definition.Id));
    }

    [Theory, MemberData(nameof(Formats))]
    public void Malacrass_does_not_duplicate_the_coin_for_the_second_player(string id)
    {
        var g = Start(id);
        g.EndTurn().AssertOk();
        var p = g.P2();
        var n = p.Hand.Count;
        g.Play(g.Cards.Get("TRL_318")).AssertOk();
        Assert.Equal(n + 4, p.Hand.Count);
        Assert.Single(p.Hand, c => c.Definition.Id == TestCards.CoinId);
    }
}
