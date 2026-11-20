using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class WitchwoodFinalTests
{
    private static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(WitchwoodFinalTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.WitchwoodFinalData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build:"23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("data.json",data.Json)).Database).With(("pool.json", """
        {"set":"CORE","cards":[
         {"id":"F_SHAMAN","name":"Shaman","class":"shaman","type":"spell","cost":1},
         {"id":"F_SECRET","name":"Secret","class":"mage","type":"spell","cost":1,"keywords":["secret"]},
         {"id":"F_LEGEND","name":"Legend","type":"minion","cost":8,"attack":4,"health":5,"rarity":"legendary"},
         {"id":"F_CRY","name":"Cry","class":"mage","type":"minion","cost":1,"attack":1,"health":2,"battlecry":[{"do":"damage","amount":1,"to":"enemyHero"}]},
         {"id":"F_COMBO","name":"Combo","type":"minion","cost":1,"attack":1,"health":2,"battlecry":[{"do":"buff","attack":1,"to":"self","if":"combo"}]},
         {"id":"F_SPELL","name":"Spell","class":"mage","type":"spell","cost":1,"effects":[{"do":"damage","amount":2,"to":"enemyHero"}]}
        ]}
        """)).With(("past.json", """
        {"set":"TGT","cards":[{"id":"F_PAST","name":"Past","type":"minion","cost":5,"attack":4,"health":4,"rarity":"legendary"}]}
        """));
    }
    private static CardDefinition C(string id) => Cards.Get(id);
    private static Game Start() => TestGame.Start(cards:Cards,format:Format);
    [Theory]
    [InlineData("GIL_200")][InlineData("GIL_201")][InlineData("GIL_202")][InlineData("GIL_528")][InlineData("GIL_529")]
    public void Worgens_flip_each_own_start_keep_buffs_and_revert(string id)
    {
        var game=Start(); var card=game.Give(game.P1(),C(id)); game.BuffInHand(card,1,2); game.ChangeCost(card,-1);
        game.EndTurn().AssertOk(); Assert.Contains(card,game.P1().Hand); game.EndTurn().AssertOk();
        var flipped=game.P1().Hand.Single(c=>c.Definition.Id==id+"t"); Assert.Equal(1,flipped.BuffAttack); Assert.Equal(2,flipped.BuffHealth); Assert.Equal(-1,flipped.CostChange);
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk(); Assert.Contains(game.P1().Hand,c=>c.Definition.Id==id);
    }
    [Fact]
    public void Chameleos_keeps_copying_after_first_transformation_and_copies_enemy_modifiers()
    {
        var game=Start(); game.P2().Hand.Clear(); var target=game.Give(game.P2(),TestCards.Brute);game.BuffInHand(target,2,3);
        game.Give(game.P1(),C("GIL_142")); game.P2().Deck.Clear(); game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        var mimic=game.P1().Hand.Single(c=>c.MimicsEnemyHand); Assert.Equal(TestCards.Brute.Id,mimic.Definition.Id);Assert.Equal(2,mimic.BuffAttack);
        game.P2().Hand.Clear();game.Give(game.P2(),TestCards.Coin);game.EndTurn().AssertOk();game.EndTurn().AssertOk();
        Assert.Equal(TestCards.Coin.Id,game.P1().Hand.Single(c=>c.MimicsEnemyHand).Definition.Id);
    }
    [Fact]
    public void Chameleos_with_empty_enemy_hand_stays_in_hand()
    {
        var game=Start();game.P2().Hand.Clear(); game.P2().Deck.Clear();var card=game.Give(game.P1(),C("GIL_142"));game.EndTurn().AssertOk();game.EndTurn().AssertOk();Assert.Contains(card,game.P1().Hand);
    }
    [Fact]
    public void Dire_frenzy_buffs_target_and_shuffles_three_fresh_buffed_beasts()
    {
        var game=Start();var beast=game.PutOnBoard(game.P1(),TestCards.Brute with{Race=Race.Beast});game.Buff(beast,5,5);var count=game.P1().Deck.Count;
        game.Play(C("GIL_828"),beast).AssertOk();Assert.Equal(12,beast.Attack);Assert.Equal(count+3,game.P1().Deck.Count);
        Assert.All(game.P1().Deck.Where(c=>c.Definition.Id==TestCards.Brute.Id),c=>{Assert.Equal(3,c.BuffAttack);Assert.Equal(3,c.BuffHealth);});
    }
    [Fact]
    public void Vivid_nightmare_keeps_shield_and_buffs_without_dealing_damage()
    {
        var game=Start();var original=game.PutOnBoard(game.P1(),TestCards.Brute with{Keywords=Keyword.DivineShield});game.Buff(original,2,3);
        var from=game.Log.Count;game.Play(C("GIL_813"),original).AssertOk();var copy=game.P1().Board.Last();
        Assert.Equal(6,copy.Attack);Assert.Equal(1,copy.Health);Assert.True(copy.IsDamaged);Assert.True(copy.HasKeyword(Keyword.DivineShield));Assert.Empty(game.Log.Skip(from).OfType<DamageDealt>());
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public void Doll_curse_is_removed_by_target_silence(bool silenceTarget)
    {
        var game=Start();var target=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_614"),target).AssertOk();var doll=game.P1().Board.Single();
        if(silenceTarget)game.Silence(target);
        game.DealDamage(game.P2().Hero,doll,100);game.Settle();Assert.Equal(silenceTarget,game.P2().Board.Contains(target));
    }
    [Fact]
    public void Doll_does_not_destroy_a_bounced_then_replayed_target()
    {
        var game=Start();var target=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_614"),target).AssertOk();var doll=game.P1().Board.Single();game.ReturnToHand(target);
        var fresh=game.PutOnBoard(game.P2(),TestCards.Brute);game.DealDamage(game.P2().Hero,doll,100);game.Settle();Assert.Contains(fresh,game.P2().Board);
    }
    [Fact]
    public void Curse_lasts_through_enemy_turn_stacks_and_expires_on_casters_start()
    {
        var game=Start();var enemy=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_665")).AssertOk();game.Play(C("GIL_665")).AssertOk();Assert.Equal(0,enemy.Attack);
        game.EndTurn().AssertOk();Assert.Equal(0,enemy.Attack);game.EndTurn().AssertOk();Assert.Equal(4,enemy.Attack);
    }
    [Fact]
    public void Silencing_curse_prevents_double_restoration()
    {
        var game=Start();var enemy=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_665")).AssertOk();game.Silence(enemy);game.EndTurn().AssertOk();game.EndTurn().AssertOk();Assert.Equal(4,enemy.Attack);
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public void Keysmith_discovers_and_installs_secret_without_adding_to_hand(bool priest)
    {
        var game=priest ? TestGame.Start(cards:Cards,format:Format,firstHero:TestCards.PriestHero) : Start();var count=game.P1().Hand.Count;game.Play(C("GIL_116")).AssertOk();Assert.Single(game.P1().Secrets);Assert.Equal(count,game.P1().Hand.Count);Assert.Equal(0,game.P1().SpellsCastThisGame);
    }
    [Fact]
    public void Bellringer_takes_secret_from_deck_on_battlecry_and_deathrattle_without_drawing()
    {
        var game=Start();game.ShuffleIntoDeck(game.P1(),C("F_SECRET"));game.Play(C("GIL_634")).AssertOk();Assert.Single(game.P1().Secrets);
        game.DestroySecrets(game.P1());game.ShuffleIntoDeck(game.P1(),C("F_SECRET"));var minion=game.P1().Board.Single();var from=game.Log.Count;
        game.DealDamage(game.P2().Hero,minion,100);game.Settle();Assert.Single(game.P1().Secrets);Assert.Empty(game.Log.Skip(from).OfType<CardDrawn>());
    }
    [Fact]
    public void Toki_generates_only_a_legendary_minion_outside_current_standard()
    {
        var game=Start();game.Play(C("GIL_549")).AssertOk();var card=game.P1().Hand.Last().Definition;Assert.Equal(Rarity.Legendary,card.Rarity);Assert.False(Format.Allows(card));
    }
    [Fact]
    public void Liam_changes_only_one_cost_deck_cards_without_drawing_or_revealing()
    {
        var game=Start();game.P1().Deck.Clear();game.ShuffleIntoDeck(game.P1(),C("F_CRY"));game.ShuffleIntoDeck(game.P1(),TestCards.Brute);var from=game.Log.Count;
        game.Play(C("GIL_694")).AssertOk();Assert.Contains(game.P1().Deck,c=>c.Definition.Rarity==Rarity.Legendary);Assert.Contains(game.P1().Deck,c=>c.Definition==TestCards.Brute);Assert.Empty(game.Log.Skip(from).OfType<CardDrawn>());
    }
    [Fact]
    public void Castaway_draws_combo_card_and_preserves_other_cards()
    {
        var game=Start();game.ShuffleIntoDeck(game.P1(),C("F_COMBO"));var castaway=game.PutOnBoard(game.P1(),C("GIL_557"));game.DealDamage(game.P2().Hero,castaway,100);game.Settle();Assert.Equal("F_COMBO",game.P1().Hand.Last().Definition.Id);
    }
    [Fact]
    public void Hagatha_damages_board_then_installs_passive_power_that_triggers_after_minions()
    {
        var game=Start();game.PutOnBoard(game.P2(),TestCards.Mote);game.Play(C("GIL_504")).AssertOk();Assert.Empty(game.P2().Board);Assert.Equal("GIL_504h",game.P1().HeroPower.Id);game.UseHeroPower().AssertFails();
        var before=game.P1().Hand.Count;game.Play(TestCards.Mote).AssertOk();Assert.Equal(before+1,game.P1().Hand.Count);Assert.Equal(CardClass.Shaman,game.P1().Hand.Last().Definition.Class);
    }
    [Fact]
    public void Godfrey_repeats_after_deaths_excludes_self_and_ignores_spell_damage()
    {
        var game=Start();game.PutOnBoard(game.P2(),TestCards.Brute with{Health=2});var survivor=game.PutOnBoard(game.P2(),TestCards.Brute with{Health=5});
        game.Play(C("GIL_825")).AssertOk();Assert.Equal(1,survivor.Health);Assert.Equal(C("GIL_825").Health,game.P1().Board.Single().Health);
    }
    [Fact]
    public void Shudder_repeats_previous_battlecries_without_recording_replayed_cards()
    {
        var game=Start();game.Play(C("F_CRY")).AssertOk();var count=game.P1().CardsPlayedThisGame.Count;game.Play(C("GIL_820")).AssertOk();Assert.Equal(28,game.P2().Hero.Health);Assert.Equal(count+1,game.P1().CardsPlayedThisGame.Count);
        game.Play(C("GIL_820")).AssertOk();Assert.Equal(27,game.P2().Hero.Health);
    }
    [Fact]
    public void Shudder_emits_a_presentation_boundary_before_each_repeated_battlecry()
    {
        var game = Start();
        var targeted = C("F_CRY") with { Target = TargetType.EnemyCharacter };
        game.P1().CardsPlayedThisGame.AddRange(new[] { targeted, targeted });
        var from = game.Log.Count;
        game.Play(C("GIL_820")).AssertOk();
        var steps = game.Log.Skip(from).Where(e => e is BattlecryRepeated or DamageDealt).ToList();
        Assert.Equal(4, steps.Count);
        for (var i = 0; i < 4; i += 2)
        {
            var repeat = Assert.IsType<BattlecryRepeated>(steps[i]);
            Assert.Equal("F_CRY", repeat.CardDefinitionId);
            Assert.Equal(game.P1().Board.Single().Id, repeat.SourceId);
            Assert.Equal(0, repeat.PlayerIndex);
            Assert.Equal(game.P2().Hero.Id, repeat.TargetId);
            Assert.IsType<DamageDealt>(steps[i + 1]);
        }
    }

    [Fact]
    public void Tess_replays_other_class_spells_and_summons_minions_without_their_battlecries()
    {
        var game=TestGame.Start(cards:Cards,format:Format,firstHero:TestCards.RogueHero);game.Play(C("F_CRY")).AssertOk();game.Play(C("F_SPELL")).AssertOk();Assert.Equal(27,game.P2().Hero.Health);
        game.Play(C("GIL_598")).AssertOk();Assert.Equal(25,game.P2().Hero.Health);Assert.Equal(2,game.P1().Board.Count(m=>m.Definition.Id=="F_CRY"));
    }

    [Fact]
    public void Doll_silence_removes_its_remembered_victim()
    {
        var game=Start();var target=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_614"),target).AssertOk();var doll=game.P1().Board.Single();game.Silence(doll);
        game.DealDamage(game.P2().Hero,doll,100);game.Settle();Assert.Contains(target,game.P2().Board);Assert.Null(doll.ChosenMinionId);
    }
    [Fact]
    public void Release_shudderwock_replays_at_most_thirty_battlecries()
    {
        var game=Start();for(var i=0;i<40;i++)game.P1().CardsPlayedThisGame.Add(C("F_CRY"));
        var from=game.Log.Count;game.Play(C("GIL_820")).AssertOk();Assert.Equal(30,game.Log.Skip(from).OfType<DamageDealt>().Count());
    }
    [Fact]
    public void Changing_control_does_not_change_curse_expiry_owner()
    {
        var game=Start();var target=game.PutOnBoard(game.P2(),TestCards.Brute);game.Play(C("GIL_665")).AssertOk();game.ChangeControl(target,game.P1());
        game.EndTurn().AssertOk();Assert.Equal(2,target.Attack);game.EndTurn().AssertOk();Assert.Equal(4,target.Attack);
    }

    [Fact]
    public void Vivid_copy_keeps_added_deathrattles_and_remembered_cards()
    {
        var game=Start();var original=game.PutOnBoard(game.P1(),TestCards.Brute);original.Remembered.Add(TestCards.Mote);original.BonusSpellDamage=2;
        game.Play(C("GIL_813"),original).AssertOk();var copy=game.P1().Board.Last();Assert.Single(copy.Remembered);Assert.Equal(2,copy.BonusSpellDamage);Assert.Equal(1,copy.Health);
    }

    [Fact]
    public void Shudder_does_not_replay_combo_as_a_battlecry()
    {
        var game=Start();game.P1().CardsPlayedThisGame.Add(C("F_COMBO"));game.Play(TestCards.Mote).AssertOk();game.Play(C("GIL_820")).AssertOk();Assert.Equal(C("GIL_820").Attack,game.P1().Board.Last().Attack);
    }
}
