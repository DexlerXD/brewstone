using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;
using static BrewStone.Engine.Tests.BoomsdayCompletionFixture;

namespace BrewStone.Engine.Tests;

public sealed class BoomsdayCompletionMechanicsTests
{
    public static IEnumerable<object[]> Snapshots => Formats.Select(f => new object[] { f });

    [Theory, MemberData(nameof(Snapshots))]
    public void Full_set_has_all_135_collectible_cards_with_historical_data(string format)
    {
        var cards = Databases[format]; var set = cards.All.Where(c => c.Set == "BOOMSDAY" && c.Collectible).ToList();
        Assert.Equal(135, set.Count); Assert.All(set, c => Assert.True(c.IsImplemented && !c.IsAwaitingData, c.Id));
        Assert.False(GameFormat.Get(format).IsInDevelopment); Assert.Equal(new Version(13, 0), RuleSet.ModelledBefore);
        Assert.Equal(8, cards.Get("BOT_433").Cost); Assert.Equal(7, cards.Get("BOT_238").Cost);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Unpowered_mauler_requires_a_successful_spell_cast_this_turn_and_silence_removes_the_rule(string format)
    {
        var g = Start(format); var minion = g.Board("BOT_098"); Assert.False(minion.CanAttack);
        g.Cast("C_HIT", minion); Assert.True(minion.CanAttack);
        g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); Assert.False(minion.CanAttack);
        g.Silence(minion); Assert.True(minion.CanAttack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Mauler_ignores_countered_spells_but_counts_a_spell_cast_by_an_effect(string format)
    {
        var g = Start(format); var minion = g.Board("BOT_098");
        g.EndTurn().AssertOk(); g.Cast("EX1_287"); g.EndTurn().AssertOk();
        g.Cast("C_DRAW"); Assert.False(minion.CanAttack);
        g.CastSpell(g.P1(), g.C("C_DRAW"), null, null); g.Settle(); Assert.True(minion.CanAttack);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Coppertail_stealth_expires_at_the_next_owners_turn_and_copies_keep_the_expiry(string format)
    {
        var g = Start(format); g.Cast("BOT_562"); var minion = g.P1().Board.Single(); Assert.True(minion.HasStealth);
        var copy = g.SummonMinionCopy(g.P1(), minion)!; g.Settle(); Assert.True(copy.HasStealth);
        g.EndTurn().AssertOk(); Assert.True(minion.HasStealth); g.EndTurn().AssertOk();
        Assert.False(minion.HasStealth); Assert.False(copy.HasStealth);
        Assert.DoesNotContain(minion.Enchantments, e => e.Keywords.HasFlag(Keyword.Stealth));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Floop_copies_only_minions_seen_in_hand_and_resets_to_four_mana_three_four(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var floop = g.Give(p, g.C("BOT_434"));
        g.ChangeCost(floop, -3); g.BuffInHand(floop, 6, 7); g.Cast("C_BATTLECRY");
        var changed = Assert.Single(p.Hand); Assert.Equal("C_BATTLECRY", changed.Definition.Id);
        Assert.Equal(4, g.GetCost(changed)); Assert.Equal(3, changed.Definition.Attack + changed.BuffAttack);
        Assert.Equal(4, changed.Definition.Health + changed.BuffHealth); Assert.Equal(5, p.Hero.Armor);
        g.Cast("C_HIT", p.Board.Single()); Assert.Same(changed, p.Hand.Single());
        p.SetMana(10); g.PlayCard(changed.Id).AssertOk(); Assert.Equal(10, p.Hero.Armor);
        var played = p.Board.Last(); Assert.Equal((3, 4), (played.Attack, played.Health)); g.Silence(played);
        Assert.Equal((2, 3), (played.Attack, played.Health));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_new_floop_from_the_current_battlecry_waits_for_the_next_minion_and_copying_continues(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.Cast("C_DRAW_FLOOP");
        Assert.Equal("BOT_434", p.Hand.Single().Definition.Id);
        g.Cast("C_BATTLECRY"); var first = p.Hand.Single(); var copy = g.CopyCardToHand(p, first)!;
        g.Cast("T_BRUTE"); Assert.All(p.Hand, c => Assert.Equal("T_BRUTE", c.Definition.Id));
        Assert.Equal(2, p.Hand.Count); Assert.NotSame(first, p.Hand[0]); Assert.NotSame(copy, p.Hand[1]);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Floop_keeps_the_played_definition_instead_of_battlecry_buffs_or_hand_discounts(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); g.Give(p, g.C("BOT_434"));
        var minion = g.Give(p, g.C("BOT_296")); g.BuffInHand(minion, 8, 8); g.ChangeCost(minion, -3);
        p.SetMana(10); g.PlayCard(minion.Id).AssertOk(); var copy = p.Hand.Single();
        Assert.Equal(4, g.GetCost(copy)); Assert.Equal(3, copy.Definition.Attack + copy.BuffAttack);
        Assert.Equal(4, copy.Definition.Health + copy.BuffHealth);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Floop_ignores_summons_and_enemy_plays_but_observes_magnetic_plays(string format)
    {
        var g = Start(format); var p = g.P1(); p.Hand.Clear(); var floop = g.Give(p, g.C("BOT_434"));
        g.Board("BOT_309"); Assert.Same(floop, p.Hand.Single());
        g.EndTurn().AssertOk(); g.Cast("C_BATTLECRY"); g.EndTurn().AssertOk(); Assert.Contains(floop, p.Hand);
        var magnet = g.Give(p, g.C("BOT_020")); p.SetMana(10); g.PlayCard(magnet.Id, position: 0, magnetize: true).AssertOk();
        Assert.Equal("BOT_020", g.CurrentInHand(floop)!.Definition.Id);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Celestial_emissary_stacks_for_one_spell_and_expires_at_turn_end(string format)
    {
        var g = Start(format); var target = g.PutOnBoard(g.P2(), TestCards.Brute with { Health = 30 });
        g.Cast("BOT_531"); g.Cast("BOT_531"); g.Cast("C_HIT", target); Assert.Equal(5, target.Damage);
        g.Cast("C_HIT", target); Assert.Equal(6, target.Damage);
        g.Cast("BOT_531"); g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); g.Cast("C_HIT", target); Assert.Equal(7, target.Damage);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void A_countered_spell_consumes_celestial_emissarys_bonus(string format)
    {
        var g = Start(format); var target = g.Board("T_BRUTE", g.P2()); g.Cast("BOT_531");
        g.EndTurn().AssertOk(); g.Cast("EX1_287"); g.EndTurn().AssertOk();
        g.Cast("BOT_531"); g.Cast("C_HIT", target); g.Cast("C_HIT", target); Assert.Equal(1, target.Damage);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void An_effect_spell_that_cannot_target_its_forced_target_does_not_consume_the_next_spell_bonus(string format)
    {
        var g = Start(format); var target = g.Board("T_BRUTE", g.P2()); g.DealDamage(null, target, 1); g.Cast("BOT_531");
        g.CastSpell(g.P1(), g.C("C_BACKSTAB"), null, target); g.Settle();
        g.Cast("C_HIT", target); Assert.Equal(4, target.Damage);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Electra_repeats_the_same_target_even_after_a_damage_condition_becomes_invalid(string format)
    {
        var g = Start(format); var target = g.Board("T_BRUTE", g.P2()); g.Cast("BOT_411"); g.Cast("C_BACKSTAB", target);
        Assert.Equal(4, target.Damage); Assert.Single(g.Log.OfType<SpellCastByEffect>());
        Assert.Equal(2, g.P1().SpellsCastThisGame); Assert.Equal(2, g.P1().SpellsCastThisTurn);
        Assert.Equal(1, g.P1().CardsPlayedThisGame.Count(c => c.Id == "C_BACKSTAB"));
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Electra_overloads_twice_and_does_not_repeat_subsequent_spells(string format)
    {
        var g = Start(format); g.Cast("BOT_411"); g.Cast("C_OVERLOAD"); Assert.Equal(4, g.P1().Overload);
        Assert.Equal(2, g.P1().Hero.Armor); g.Cast("C_OVERLOAD"); Assert.Equal(6, g.P1().Overload); Assert.Equal(3, g.P1().Hero.Armor);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Electra_and_emissary_expire_and_do_not_repeat_a_countered_spell(string format)
    {
        var g = Start(format); g.Cast("BOT_411"); g.EndTurn().AssertOk(); g.EndTurn().AssertOk();
        g.Cast("C_OVERLOAD"); Assert.Equal(2, g.P1().Overload);
        g.EndTurn().AssertOk(); g.Cast("EX1_287"); g.EndTurn().AssertOk(); g.Cast("BOT_411");
        g.Cast("C_DRAW"); Assert.Empty(g.Log.OfType<SpellCastByEffect>()); g.Cast("C_DRAW"); Assert.Empty(g.Log.OfType<SpellCastByEffect>());
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Omega_mind_needs_ten_crystals_and_its_2018_bonus_does_not_apply_to_electras_extra_cast(string format)
    {
        var g = Start(format); var p = g.P1(); g.DealDamage(null, p.Hero, 20);
        var target = g.PutOnBoard(g.P2(), TestCards.Brute with { Health = 30 });
        p.SetMana(9); g.Cast("BOT_543"); g.Cast("C_HIT", target); Assert.Equal(10, p.Hero.Health);
        p.SetMana(10); g.Cast("BOT_543"); g.Cast("BOT_411"); g.Cast("C_HIT", target);
        Assert.Equal(11, p.Hero.Health); Assert.Equal(3, target.Damage);
        g.EndTurn().AssertOk(); g.EndTurn().AssertOk(); g.Cast("C_HIT", target); Assert.Equal(11, p.Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Kangor_doubles_all_healing_including_lifesteal_and_stacks_multiplicatively(string format)
    {
        var g = Start(format); var a = g.Board("BOT_236"); g.Board("BOT_236"); g.DealDamage(null, g.P1().Hero, 20);
        g.Heal(a, g.P1().Hero, 2); Assert.Equal(18, g.P1().Hero.Health);
        var enemy = g.Board("T_BRUTE", g.P2()); g.DealDamage(a, enemy, 1); Assert.Equal(22, g.P1().Hero.Health);
        g.Silence(a); g.Heal(a, g.P1().Hero, 1); Assert.Equal(24, g.P1().Hero.Health);
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Necromechanic_doubles_minion_weapon_and_deliberately_triggered_deathrattles_without_stacking(string format)
    {
        var g = Start(format); g.Board("BOT_039"); g.Board("BOT_039"); var rattler = g.Board("C_ARMOR");
        g.TriggerDeathrattle(rattler); g.Settle(); Assert.Equal(2, g.P1().Hero.Armor);
        g.Kill(rattler); Assert.Equal(4, g.P1().Hero.Armor);
        rattler = g.Board("C_ARMOR"); g.Cast("BOT_286"); g.DestroyWeapon(g.P1()); g.Settle();
        Assert.Equal(8, g.P1().Hero.Armor); // Two Blade rattles, each triggers two minion rattles.
    }

    [Theory, MemberData(nameof(Snapshots))]
    public void Necromechanic_removed_in_the_same_death_batch_cannot_double_the_other_deathrattle(string format)
    {
        var g = Start(format); var necro = g.Board("BOT_039"); var rattler = g.Board("C_ARMOR");
        g.Destroy(necro); g.Destroy(rattler); g.Settle(); Assert.Equal(1, g.P1().Hero.Armor);
    }
}
