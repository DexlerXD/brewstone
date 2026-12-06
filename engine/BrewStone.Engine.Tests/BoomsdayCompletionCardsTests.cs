using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using static BrewStone.Engine.Tests.BoomsdayCompletionFixture;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayCompletionCardsTests
{
    public static IEnumerable<object[]> Snapshots => Formats.Select(f => new object[] { f });

    [Theory, MemberData(nameof(Snapshots))]
    public void Holomancer_summons_a_friendly_one_one_copy_after_the_enemy_battlecry(string format)
    {
        var g = Start(format); g.Board("BOT_280"); g.EndTurn().AssertOk();
        var card = g.Give(g.P2(), g.C("C_BATTLECRY")); g.BuffInHand(card, 4, 4); g.P2().SetMana(10); g.PlayCard(card.Id).AssertOk();
        var copy = g.P1().Board.Last(); Assert.Equal("C_BATTLECRY", copy.Definition.Id);
        Assert.Equal((1, 1), (copy.Attack, copy.Health)); Assert.Equal(0, g.P1().Hero.Armor); Assert.Equal(5, g.P2().Hero.Armor);
        g.Silence(copy); Assert.Equal((2, 3), (copy.Attack, copy.Health));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Holomancer_does_not_answer_effect_summons_or_magnetic_attachments(string format)
    {
        var g = Start(format); g.Board("BOT_280"); g.Board("BOT_309", g.P2()); Assert.Single(g.P1().Board);
        g.EndTurn().AssertOk(); var card = g.Give(g.P2(), g.C("BOT_020")); g.P2().SetMana(10);
        g.PlayCard(card.Id, position: 0, magnetize: true).AssertOk(); Assert.Single(g.P1().Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Replicate_sets_five_five_before_summon_listeners_and_preserves_non_stat_enchantments(string format)
    {
        var g = Start(format); g.Board("C_FIVE_WATCH"); var original = g.Board("T_BRUTE");
        g.Buff(original, 4, 5); g.GiveKeywords(original, Keyword.Taunt); g.DealDamage(null, original, 3);
        g.GiveDeathrattle(original, new[] { new GainArmorEffect { Amount = 2 } });
        g.Cast("BOT_529", original); var copy = g.P1().Board.Last();
        Assert.Equal((5, 5, 0), (copy.Attack, copy.Health, copy.Damage)); Assert.True(copy.HasTaunt);
        Assert.Equal(1, g.P1().Hero.Armor); Assert.Single(copy.ExtraDeathrattles);
        Assert.Equal(8, original.Attack); g.Silence(copy); Assert.Equal((4, 5), (copy.Attack, copy.Health));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Gloop_sprayer_copies_both_original_neighbours_including_damage_without_battlecries(string format)
    {
        var g = Start(format); var left = g.Board("C_BATTLECRY"); var right = g.Board("T_BRUTE");
        g.Buff(left, 2, 2); g.DealDamage(null, right, 1);
        g.Play(g.C("BOT_507"), position: 1).AssertOk();
        Assert.Equal(5, g.P1().Board.Count); Assert.Equal(2, g.P1().Board.Count(m => m.Definition.Id == "C_BATTLECRY"));
        Assert.Equal(2, g.P1().Board.Count(m => m.Definition.Id == "T_BRUTE"));
        Assert.All(g.P1().Board.Where(m => m.Definition.Id == "T_BRUTE"), m => Assert.Equal(1, m.Damage));
        Assert.Equal(0, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Dendrologist_requires_a_real_treant_and_mulchmuncher_counts_friendly_treant_deaths(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var cost = g.Give(p, g.C("BOT_523"));
        g.Cast("BOT_419"); Assert.Single(p.Hand); Assert.Equal(10, g.GetCost(cost));
        var manaTreant = g.Board("UNG_111t1"); g.Kill(manaTreant); Assert.Equal(10, g.GetCost(cost));
        var treant = g.Board("EX1_158t"); g.Cast("BOT_419"); Assert.Equal(2, p.Hand.Count);
        Assert.Equal(CardType.Spell, p.Hand.Last().Definition.Type); Assert.True(p.Hand.Last().Definition.IsUsableBy(CardClass.Mage));
        g.Kill(treant); Assert.Equal(9, g.GetCost(cost));
        var enemy = g.Board("GIL_663t", g.P2()); g.Kill(enemy); Assert.Equal(9, g.GetCost(cost));
        treant = g.Board("EX1_573t"); g.Kill(treant); Assert.Equal(8, g.GetCost(cost));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Glorious_gloop_counts_deaths_on_both_sides_and_temporary_crystals_expire(string format)
    {
        var g = Start(format); var p = g.P1(); p.SetMana(4); g.Cast("BOT_444"); var mana = p.Mana;
        var a = g.Board("T_MOTE"); var b = g.Board("T_MOTE", g.P2()); g.Destroy(a); g.Destroy(b); g.Settle();
        Assert.Equal(6, p.MaxMana); Assert.Equal(mana + 2, p.Mana);
        g.EndTurn().AssertOk(); Assert.Equal(4, p.MaxMana);
        g.Kill(g.Board("T_MOTE", g.P2())); Assert.Equal(4, p.MaxMana);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Glorious_gloop_refreshes_spent_mana_at_ten_crystals_and_multiple_casts_stack(string format)
    {
        var g = Start(format); g.P1().SetMana(10); g.Cast("BOT_444"); g.Cast("BOT_444"); g.P1().Mana = 0;
        g.Kill(g.Board("T_MOTE")); Assert.Equal(2, g.P1().Mana); Assert.Equal(10, g.P1().MaxMana);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Temporary_gloop_crystals_never_reduce_floating_mana_or_produce_negative_maximum_mana(string format)
    {
        var g = Start(format); g.P1().SetMana(2); g.Cast("BOT_444"); g.GainMana(g.P1(), 4);
        var mana = g.P1().Mana; g.Kill(g.Board("T_MOTE")); Assert.Equal(mana + 1, g.P1().Mana);
        g.P1().MaxMana = 0; g.P1().Mana = 0; g.EndTurn().AssertOk(); Assert.Equal(0, g.P1().MaxMana);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Florist_excludes_spells_and_zero_cost_minions_and_uses_the_reduced_cost_on_next_trigger(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var zero = g.Give(p, TestCards.Mote);
        var big = g.Give(p, TestCards.Giant); var spell = g.Give(p, g.C("C_DRAW"));
        g.Board("BOT_423"); g.Board("BOT_423"); g.EndTurn().AssertOk();
        Assert.Equal(0, zero.CostChange); Assert.Equal(-7, big.CostChange); Assert.Equal(0, spell.CostChange);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Goblin_prank_grants_rush_and_an_end_turn_death_that_can_be_silenced(string format)
    {
        var g = Start(format); var a = g.Board("T_MOTE"); var b = g.Board("T_MOTE");
        g.Cast("BOT_437", a); g.Cast("BOT_437", b); Assert.True(a.HasKeyword(Keyword.Rush)); Assert.Equal(4, a.Attack);
        g.Silence(b); g.EndTurn().AssertOk(); Assert.DoesNotContain(a, g.P1().Board); Assert.Contains(b, g.P1().Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Reckless_experimenter_allows_zero_cost_deathrattles_and_doom_survives_removing_the_aura(string format)
    {
        var g = Start(format); var experimenter = g.Board("BOT_566"); var card = g.Give(g.P1(), g.C("C_ARMOR"));
        var other = g.Give(g.P1(), g.C("C_BATTLECRY")); Assert.Equal(0, g.GetCost(card)); Assert.Equal(3, g.GetCost(other));
        g.P1().SetMana(0); g.PlayCard(card.Id).AssertOk(); var doomed = g.P1().Board.Last(); g.Kill(experimenter);
        g.EndTurn().AssertOk(); Assert.DoesNotContain(doomed, g.P1().Board); Assert.Equal(1, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Reckless_experimenter_does_not_doom_effect_summons_and_silence_removes_the_given_death(string format)
    {
        var g = Start(format); g.Board("BOT_566"); var summon = g.Board("C_ARMOR"); g.Cast("C_ARMOR");
        var played = g.P1().Board.Last(); g.Silence(played); g.EndTurn().AssertOk();
        Assert.Contains(summon, g.P1().Board); Assert.Contains(played, g.P1().Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Reckless_experimenter_also_discounts_and_dooms_a_minion_given_a_deathrattle_in_hand(string format)
    {
        var g = Start(format); g.Board("BOT_566"); var card = g.Give(g.P1(), TestCards.Brute);
        g.GiveDeathrattle(card, new[] { new GainArmorEffect { Amount = 2 } }); Assert.Equal(1, g.GetCost(card));
        g.P1().SetMana(1); g.PlayCard(card.Id).AssertOk(); var minion = g.P1().Board.Last(); g.EndTurn().AssertOk();
        Assert.DoesNotContain(minion, g.P1().Board); Assert.Equal(2, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Unexpected_results_uses_spell_damage_as_mana_cost_for_both_summons(string format)
    {
        var g = Start(format); g.Cast("BOT_531"); var before = g.P1().Board.Count; g.Cast("BOT_254");
        var summoned = g.P1().Board.Skip(before).ToList(); Assert.Equal(2, summoned.Count);
        Assert.All(summoned, m => Assert.Equal(4, m.Definition.Cost));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Autodefense_matrix_grants_divine_shield_only_to_an_unshielded_friendly_defender(string format)
    {
        var g = Start(format); var target = g.Board("T_BRUTE"); var attacker = g.Board("T_BRUTE", g.P2());
        g.Cast("BOT_908"); g.EndTurn().AssertOk(); g.Attack(attacker.Id, target.Id).AssertOk();
        Assert.Equal(0, target.Damage); Assert.Empty(g.P1().Secrets); Assert.False(target.HasKeyword(Keyword.DivineShield));
        g.EndTurn().AssertOk(); g.GiveKeywords(target, Keyword.DivineShield); g.Cast("BOT_908"); g.EndTurn().AssertOk();
        g.Attack(attacker.Id, target.Id).AssertOk(); Assert.Single(g.P1().Secrets);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Prismatic_lens_draws_minion_then_spell_and_swaps_their_individual_costs(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear();
        var minion = g.ShuffleCardIntoDeck(p, TestCards.Giant); var spell = g.ShuffleCardIntoDeck(p, g.C("C_HIT"));
        g.ChangeCost(minion, -2); g.Settle(); var from = g.Log.Count; g.Cast("BOT_436");
        Assert.Equal(new[] { minion.Id, spell.Id }, g.Log.Skip(from).OfType<CardDrawn>().Select(e => e.CardId));
        Assert.Equal(1, g.GetCost(minion)); Assert.Equal(4, g.GetCost(spell));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Prismatic_lens_does_not_swap_if_the_spell_burns_or_is_missing_and_never_fatigues(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear();
        for (var i = 0; i < 9; i++) g.Give(p, TestCards.Mote);
        var lens = g.Give(p, g.C("BOT_436")); var minion = g.ShuffleCardIntoDeck(p, TestCards.Giant);
        g.ShuffleIntoDeck(p, g.C("C_HIT")); g.Settle(); p.SetMana(10); g.PlayCard(lens.Id).AssertOk();
        Assert.Equal(6, g.GetCost(minion)); Assert.Single(g.Log.OfType<CardBurned>());
        p.Hand.Clear(); g.Cast("BOT_436"); Assert.Equal(0, p.Fatigue);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Prismatic_lens_swaps_a_zero_cost_with_reductions_below_the_zero_floor(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear();
        var minion = g.ShuffleCardIntoDeck(p, TestCards.Giant); var spell = g.ShuffleCardIntoDeck(p, g.C("C_HIT"));
        g.ChangeCost(minion, -9); g.Settle(); g.Cast("BOT_436");
        Assert.Equal(1, g.GetCost(minion)); Assert.Equal(0, g.GetCost(spell));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Test_subject_returns_own_targeted_spells_in_order_and_silence_clears_the_history(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var subject = g.Board("BOT_558");
        g.Cast("C_BUFF", subject); g.Cast("C_BUFF", subject); g.Cast("C_HIT", subject);
        g.Kill(subject); Assert.Equal(new[] { "C_BUFF", "C_BUFF", "C_HIT" }, p.Hand.Select(c => c.Definition.Id));
        p.Hand.Clear(); subject = g.Board("BOT_558"); g.Cast("C_BUFF", subject); g.Silence(subject); g.Kill(subject); Assert.Empty(p.Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Test_subject_does_not_record_an_opponents_spell_and_exact_copies_retain_spell_history(string format)
    {
        var g = Start(format); var subject = g.Board("BOT_558"); g.Cast("C_BUFF", subject);
        g.EndTurn().AssertOk(); g.Cast("C_HIT", subject); g.EndTurn().AssertOk();
        var copy = g.SummonMinionCopy(g.P1(), subject)!; g.Settle(); g.P1().Hand.Clear(); g.Kill(copy);
        Assert.Equal("C_BUFF", g.P1().Hand.Single().Definition.Id);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Spellbender_redirected_and_countered_spells_are_not_remembered_by_the_original_target(string format)
    {
        var g = Start(format); var subject = g.Board("BOT_558");
        g.EndTurn().AssertOk(); g.Cast("tt_010"); g.EndTurn().AssertOk();
        g.Cast("C_BUFF", subject); Assert.Empty(subject.SpellsCastOnThis);
        Assert.NotEmpty(g.P2().Board); Assert.Equal(0, subject.BuffAttack);
        g.EndTurn().AssertOk(); g.Cast("EX1_287"); g.EndTurn().AssertOk();
        g.Cast("C_BUFF", subject); Assert.Empty(subject.SpellsCastOnThis); g.P1().Hand.Clear(); g.Kill(subject); Assert.Empty(g.P1().Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_spell_cast_by_an_effect_is_recorded_and_a_lethal_owned_spell_can_activate_zerek(string format)
    {
        var g = Start(format); var subject = g.Board("BOT_558");
        g.CastSpell(g.P1(), g.C("C_BUFF"), null, subject); g.Settle();
        Assert.Single(subject.SpellsCastOnThis); g.P1().Hand.Clear(); g.Kill(subject); Assert.Equal("C_BUFF", g.P1().Hand.Single().Definition.Id);
        var zerek = g.Board("BOT_258"); g.DealDamage(null, zerek, 4); g.Cast("C_HIT", zerek);
        Assert.Equal(5, g.P1().Board.Single().Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Zerek_resummons_fresh_only_after_an_owned_spell_was_cast_on_him(string format)
    {
        var g = Start(format); var zerek = g.Board("BOT_258"); g.Kill(zerek); Assert.Empty(g.P1().Board);
        zerek = g.Board("BOT_258"); g.Cast("C_BUFF", zerek); g.Kill(zerek); var fresh = g.P1().Board.Single();
        Assert.Equal("BOT_258", fresh.Definition.Id); Assert.Equal((5, 5), (fresh.Attack, fresh.Health)); Assert.Empty(fresh.SpellsCastOnThis);
        g.Kill(fresh); Assert.Empty(g.P1().Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Myra_adds_the_discovered_card_and_gains_its_deathrattle_even_if_the_hand_is_full(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.Cast("BOT_243"); var myra = p.Board.Single();
        var discovered = p.Hand.Single().Definition; Assert.NotEmpty(discovered.Deathrattle);
        Assert.Same(discovered.Deathrattle, myra.ExtraDeathrattles.Single().Effects);
        g.RemoveFromBoard(myra); p.Hand.Clear(); for (var i = 0; i < 9; i++) g.Give(p, TestCards.Mote);
        g.Cast("BOT_243"); Assert.NotEmpty(p.Board.Last().Deathrattle);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Elementary_reaction_copies_only_after_an_elemental_last_turn_and_retains_deck_buffs(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); p.Deck.Clear(); p.CardsPlayedLastTurn.Add(TestCards.Mote with { Race = Race.Elemental });
        var original = g.ShuffleCardIntoDeck(p, TestCards.Brute); g.BuffInHand(original, 2, 3); g.ChangeCost(original, -1); g.Settle();
        g.Cast("BOT_093"); Assert.Equal(2, p.Hand.Count); Assert.All(p.Hand, c => Assert.Equal((2, 3, -1), (c.BuffAttack, c.BuffHealth, c.CostChange)));
        p.Hand.Clear(); p.CardsPlayedLastTurn.Clear(); g.ShuffleIntoDeck(p, TestCards.Brute); g.Settle(); g.Cast("BOT_093"); Assert.Single(p.Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Soularium_discards_only_the_drawn_cards_and_their_copies_at_the_owners_end_turn(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var retained = g.Give(p, TestCards.Mote); g.Cast("BOT_568");
        var drawn = p.Hand.Where(c => c != retained).ToList(); Assert.Equal(3, drawn.Count);
        var copy = g.CopyCardToHand(p, drawn[0])!; var played = drawn[1]; p.SetMana(10); g.PlayCard(played.Id).AssertOk();
        var from = g.Log.Count; g.EndTurn().AssertOk(); Assert.Same(retained, p.Hand.Single());
        Assert.Equal(3, g.Log.Skip(from).OfType<CardDiscarded>().Count()); Assert.Contains(played.Id, g.P1().Board.Select(m => m.Id));
        Assert.DoesNotContain(copy, p.Hand);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Soularium_fatigues_on_an_empty_deck_without_adding_discard_placeholders(string format)
    {
        var g = Start(format); g.P1().Hand.Clear(); g.P1().Deck.Clear(); g.Cast("BOT_568");
        Assert.Equal(3, g.P1().Fatigue); Assert.Equal(24, g.P1().Hero.Health); g.EndTurn().AssertOk(); Assert.Empty(g.P1().Discarded);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Nethersoul_buster_counts_armor_damage_without_subtracting_later_healing(string format)
    {
        var g = Start(format); g.GainArmor(g.P1(), 5); g.DealDamage(null, g.P1().Hero, 8); g.Heal(g.P1().Hero, g.P1().Hero, 3);
        g.Cast("BOT_226"); Assert.Equal(9, g.P1().Board.Last().Attack);
        g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); g.Cast("BOT_226"); Assert.Equal(1, g.P1().Board.Last().Attack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Morrigan_swaps_with_a_deck_minion_without_its_battlecry_and_does_nothing_without_one(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear(); var card = g.ShuffleCardIntoDeck(p, g.C("C_BATTLECRY"));
        g.BuffInHand(card, 2, 3); g.Settle(); var morrigan = g.Board("BOT_433"); g.Kill(morrigan);
        Assert.Equal("BOT_433", p.Deck.Single().Definition.Id); Assert.Equal("C_BATTLECRY", p.Board.Single().Definition.Id);
        Assert.Equal((4, 6), (p.Board.Single().Attack, p.Board.Single().Health)); Assert.Equal(0, p.Hero.Armor);
        g.RemoveFromBoard(p.Board.Single()); p.Deck.Clear(); morrigan = g.Board("BOT_433"); g.Kill(morrigan); Assert.Empty(p.Deck); Assert.Empty(p.Board);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Deliberately_triggering_a_live_morrigan_swaps_her_out_without_a_death_and_cancels_her_queued_repeat(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear(); g.Board("BOT_039"); var morrigan = g.Board("BOT_433");
        g.ShuffleIntoDeck(p, g.C("C_BATTLECRY")); g.Settle(); var from = g.Log.Count;
        g.TriggerDeathrattle(morrigan); g.Settle(); Assert.Equal("BOT_433", p.Deck.Single().Definition.Id);
        Assert.DoesNotContain(morrigan, p.Board); Assert.Single(p.Board, m => m.Definition.Id == "C_BATTLECRY");
        Assert.Empty(g.Log.Skip(from).OfType<MinionDied>()); Assert.Equal(0, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Weapons_project_equips_both_players_then_gives_six_armor_each(string format)
    {
        var g = Start(format); g.Cast("BOT_042");
        Assert.All(g.Players, p => { Assert.Equal(6, p.Hero.Armor); Assert.Equal((2, 3), (p.Weapon!.Attack, p.Weapon.Durability)); });
        var events = g.Log.ToList(); Assert.True(events.FindLastIndex(e => e is WeaponEquipped) < events.FindIndex(e => e is ArmorGained));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Supercollider_forces_the_surviving_target_to_attack_a_neighbor_even_when_frozen(string format)
    {
        var g = Start(format); var target = g.Board("T_BRUTE", g.P2()); var neighbor = g.Board("T_BRUTE", g.P2());
        g.Freeze(target); g.Cast("BOT_406"); g.Attack(g.P1().Hero.Id, target.Id).AssertOk();
        Assert.Equal(4, neighbor.Damage); Assert.DoesNotContain(target, g.P2().Board);
        Assert.Equal(2, g.Log.OfType<AttackDeclared>().Count());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Forced_attacks_run_attack_triggers_without_requiring_normal_attack_permissions(string format)
    {
        var g = Start(format); var attacker = g.Board("C_ATTACK_WATCH"); var target = g.Board("T_BRUTE", g.P2());
        g.Freeze(attacker); Assert.False(attacker.CanAttack); g.ForceAttack(attacker, target); g.Settle();
        Assert.Equal(1, target.Damage); Assert.Equal(1, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Boom_zooka_recruits_without_battlecries_and_destroys_all_survivors_before_their_rattles(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear();
        g.ShuffleIntoDeck(p, g.C("C_LARGE_DEATH")); g.ShuffleIntoDeck(p, g.C("C_BATTLECRY")); g.ShuffleIntoDeck(p, TestCards.Brute); g.Settle();
        g.Cast("BOT_429"); Assert.Empty(p.Deck); Assert.Equal(7, p.Board.Count); Assert.All(p.Board, m => Assert.Equal("T_MOTE", m.Definition.Id));
        Assert.Equal(0, p.Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Boom_zooka_defers_combat_deaths_until_all_recruited_minions_have_attacked(string format)
    {
        var g = Start(format); var p = g.P1(); p.Deck.Clear();
        g.ShuffleIntoDeck(p, g.C("C_LARGE_DEATH")); g.ShuffleIntoDeck(p, g.C("C_BATTLECRY")); g.ShuffleIntoDeck(p, TestCards.Brute); g.Settle();
        g.PutOnBoard(g.P2(), TestCards.Brute with { Attack = 30, Health = 100 }); var from = g.Log.Count;
        g.Cast("BOT_429"); Assert.Equal(3, g.Log.Skip(from).OfType<AttackDeclared>().Count());
        Assert.Equal(7, p.Board.Count); Assert.All(p.Board, m => Assert.Equal("T_MOTE", m.Definition.Id));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Boomship_preserves_hand_buffs_grants_rush_before_summon_listeners_and_skips_battlecries(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.Board("C_RUSH_WATCH");
        foreach (var id in new[] { "C_BATTLECRY", "T_BRUTE", "T_MOTE" })
        { var card = g.Give(p, g.C(id)); g.BuffInHand(card, 2, 2); }
        var spell = g.Give(p, g.C("C_HIT")); g.Cast("BOT_069");
        Assert.Equal(4, p.Board.Count); Assert.Equal(3, p.Hero.Armor); Assert.Same(spell, p.Hand.Single());
        Assert.All(p.Board.Skip(1), m => { Assert.True(m.HasKeyword(Keyword.Rush)); Assert.Equal(2, m.BuffAttack); });
    }
}
